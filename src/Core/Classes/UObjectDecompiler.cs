using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UELib.UnrealScript;

namespace UELib.Core
{
    public partial class UObject : IUnrealDecompilable
    {
        /// <summary>
        /// Decompiles this Object into human-readable code
        /// </summary>
        public virtual string Decompile()
        {
            if (ShouldDeserializeOnDemand)
            {
                Load();
            }

            string output = $"// Reference: {GetReferencePath()}\r\n";

            if ((int)this <= 0)
            {
                return output + $"\r\n{UDecompilingState.Tabs}// Cannot decompile a non-export object";
            }

            // FIXME: Won't be detected, an UnknownObject might be a UComponent.
            if (this is UComponent uComponent)
            {
                if (uComponent.TemplateOwnerClass != null)
                {
                    output += $"{UDecompilingState.Tabs}// TemplateOwnerClass: {PropertyDisplay.FormatLiteral(uComponent.TemplateOwnerClass)}\r\n";
                }

                output += $"{UDecompilingState.Tabs}// TemplateOwnerName: {PropertyDisplay.FormatLiteral(uComponent.TemplateName)}\r\n";
            }

            if (Archetype != null)
            {
                output += $"{UDecompilingState.Tabs}// Archetype: {PropertyDisplay.FormatLiteral(Archetype)}\r\n";
            }

            output += UDecompilingState.Tabs;
            output += $"begin object name=\"{Name}\"";
            // If null then we have a new sub-object (not an override)
            if (Archetype == null)
            {
                Debug.Assert(Class != null);
                // ! UE2 compiler does not properly parse a typed reference path, so instead output the qualified identifier loosely.
                output += $" class={Class.GetPath()}";
            }
            output += "\r\n";

            UDecompilingState.AddTabs(1);
            try
            {
                output += DecompileProperties();
            }
            finally
            {
                UDecompilingState.RemoveTabs(1);
            }

            return $"{output}" +
                   $"{UDecompilingState.Tabs}end object";
        }

        public virtual string FormatHeader()
        {
            return GetReferencePath();
        }

        protected string DecompileProperties()
        {
            if (Properties == null || Properties.Count == 0)
                return string.Empty;

            string output = string.Empty;
            
            // HACK: Start with a fresh scope.
            var oldState = UDecompilingState.s_inlinedSubObjects;
            UDecompilingState.s_inlinedSubObjects = new Dictionary<UObject, bool>();

            try
            {
                string propertiesText = string.Empty;
                for (int i = 0; i < Properties.Count; ++i)
                {
                    //output += $"{UDecompilingState.Tabs}// {Properties[i].Type}\r\n";
                    string propertyText = Properties[i].Decompile();

                    // This is the first element of a static array
                    if (i + 1 < Properties.Count
                        // UName equality compares name table indexes, but the name may be of a property in another package.
                        && Properties[i + 1].Name.CompareTo(Properties[i].Name) == 0
                        && Properties[i].ArrayIndex <= 0
                        && Properties[i + 1].ArrayIndex > 0)
                    {
                        // The declaration of an inlined object precedes the name.
                        string nameText = $"{Properties[i].Name}=";
                        int nameIndex = propertyText.StartsWith(nameText, StringComparison.Ordinal) ? 0 : propertyText.LastIndexOf(nameText, StringComparison.Ordinal);
                        if (nameIndex != -1)
                        {
                            propertyText = propertyText.Insert(nameIndex + Properties[i].Name.Length, PropertyDisplay.FormatT3DElementAccess("0", Package.Version));
                        }
                    }

                    propertiesText += $"{UDecompilingState.Tabs}{propertyText}\r\n";
                }

                // HACK: Inline sub-objects that we could not inline directly, such as in an array or struct.
                // This will still miss sub-objects that have no reference.
                var missingSubObjects = UDecompilingState.s_inlinedSubObjects
                    .Where((k, v) => k.Value == false)
                    .Select(k => k.Key)
                    .ToList();
                foreach (var obj in missingSubObjects)
                {
                    obj.Load();

                    string objectText = obj.Decompile();
                    output += $"{UDecompilingState.Tabs}{objectText}\r\n";
                }

                output += propertiesText;
            }
            finally
            {
                UDecompilingState.s_inlinedSubObjects = oldState;
            }

            return output;
        }
    }
}
