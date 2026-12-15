using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using UELib.Types;
using UELib.UnrealScript;

namespace UELib
{
    [SuppressMessage("ReSharper", "MemberCanBePrivate.Global")]
    [SuppressMessage("ReSharper", "UnassignedField.Global")]
    [SuppressMessage("ReSharper", "FieldCanBeMadeReadOnly.Global")]
    [SuppressMessage("ReSharper", "ConvertToConstant.Global")]
    public static class UnrealConfig
    {
        #region Config

        public static bool SuppressComments;
        public static bool SuppressSignature;

        public static string PreBeginBracket = "\r\n{0}";
        public static string PreEndBracket = "\r\n{0}";
        public static string Indention = "\t";

        [Obsolete]
        public enum CookedPlatform
        {
            PC,
            Console
        }

        [Obsolete]
        public static CookedPlatform Platform;
        public static Dictionary<string, Tuple<string, PropertyType>> VariableTypes;

        /// <summary>
        /// Classes and structs by object path (e.g. "Core.Object.Color"), used to resolve those that are imported from another package.
        /// The structs, their fields, and the inner properties of arrays must be loaded, and their packages must not be disposed.
        /// </summary>
        public static Dictionary<string, Core.UStruct>? ExternalStructs;

        #endregion

        public static string PrintBeginBracket()
        {
            return $"{string.Format(PreBeginBracket, UDecompilingState.Tabs)}{ScriptConstants.BeginBracket}";
        }

        public static string PrintEndBracket()
        {
            return $"{string.Format(PreEndBracket, UDecompilingState.Tabs)}{ScriptConstants.EndBracket}";
        }
    }
}
