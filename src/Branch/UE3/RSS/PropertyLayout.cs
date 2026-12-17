using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UELib.Core;
using UELib.Types;

namespace UELib.Branch.UE3.RSS
{
    /// <summary>
    ///     Recomputes the 32-bit memory layout that UStruct::Link gives to a struct.
    ///     Batman: Arkham City identifies most property tags by their offset in that layout instead of by name.
    /// </summary>
    public sealed class PropertyLayout
    {
        // Aligned to 16 bytes in C++, which isn't serialized. The engine only compares their names.
        private static readonly HashSet<string> s_simdStructs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Plane", "Quat", "Matrix", "Vector4", "SHVector"
        };

        private static readonly ConditionalWeakTable<UStruct, PropertyLayout> s_layouts = new ConditionalWeakTable<UStruct, PropertyLayout>();

        private readonly List<Slot> _Slots = new List<Slot>();
        private int _Size;
        private int _Alignment;

        private struct Slot
        {
            public UProperty Property;
            public int Offset;
            public int ElementSize;
        }

        /// <summary>
        ///     Finds the property of a tag by its offset.
        /// </summary>
        /// <param name="outer">The class or struct that the tag belongs to.</param>
        /// <param name="offset">The offset of the tag.</param>
        /// <param name="type">The type of the tag.</param>
        /// <param name="arrayIndex">The index if the property is a static array.</param>
        /// <returns>null if there is no such property, or if not all of the types in the layout could be resolved.</returns>
        public static UProperty? FindProperty(UStruct outer, int offset, PropertyType type, out int arrayIndex)
        {
            arrayIndex = 0;
            if (Get(outer) == null)
            {
                return null;
            }

            foreach (var slot in outer.EnumerateResolvedSupers().SelectMany(super => Get(super)!._Slots))
            {
                int position = offset - slot.Offset;
                if (position < 0
                    || position >= slot.ElementSize * GetArrayDim(slot.Property)
                    || position % slot.ElementSize != 0
                    || !IsOfType(slot.Property, type))
                {
                    continue;
                }

                arrayIndex = position / slot.ElementSize;
                return slot.Property;
            }

            return null;
        }

        private static bool IsOfType(UProperty property, PropertyType type)
        {
            switch (type)
            {
                case PropertyType.IntProperty: return property is UIntProperty;
                case PropertyType.FloatProperty: return property is UFloatProperty;
                case PropertyType.NameProperty: return property is UNameProperty;
                case PropertyType.StrProperty: return property is UStrProperty;
                case PropertyType.ComponentProperty: return property is UObjectProperty;
                case PropertyType.Vector: return IsOfStruct(property, "Vector");
                case PropertyType.Rotator: return IsOfStruct(property, "Rotator");
                default: return false;
            }
        }

        private static bool IsOfStruct(UProperty property, string structName)
        {
            return property is UStructProperty structProperty && (string)structProperty.Struct?.Name == structName;
        }

        private static PropertyLayout? Get(UStruct uStruct)
        {
            uStruct = uStruct.ResolveImport();
            if (uStruct.ImportTable != null)
            {
                return null;
            }

            // Must come first, the defaults of a struct depend on its own layout.
            if (!LoadOnce(uStruct))
            {
                return null;
            }

            if (s_layouts.TryGetValue(uStruct, out var layout))
            {
                return layout;
            }

            layout = new PropertyLayout();
            if (!layout.Link(uStruct))
            {
                return null;
            }

            return s_layouts.GetValue(uStruct, _ => layout);
        }

        /// <returns>false if the type of a super or property could not be resolved.</returns>
        private bool Link(UStruct uStruct)
        {
            _Alignment = 4;
            if (uStruct.Super != null)
            {
                var super = Get(uStruct.Super);
                if (super == null)
                {
                    return false;
                }

                // C++ pads a super, also before a byte that would fit into the padding.
                _Size = Align(super._Size, 4);
                _Alignment = Math.Max(_Alignment, super._Alignment);
            }

            var bitCount = 0;
            foreach (var field in uStruct.EnumerateFields())
            {
                // Also required to get to the next field.
                if (!LoadOnce(field))
                {
                    return false;
                }

                if (!(field is UProperty property))
                {
                    continue;
                }

                // Consecutive bools share 32 bits.
                bool isBit = property is UBoolProperty && GetArrayDim(property) == 1;
                bitCount = isBit ? bitCount % 32 + 1 : 0;
                if (bitCount > 1)
                {
                    _Slots.Add(new Slot { Property = property, Offset = _Size - 4, ElementSize = 4 });
                    continue;
                }

                int elementSize, alignment = 4;
                switch (property)
                {
                    case UByteProperty _:
                        elementSize = alignment = 1;
                        break;

                    case UNameProperty _:
                    case UInterfaceProperty _:
                        elementSize = 8;
                        break;

                    case UStrProperty _:
                    case UArrayProperty _:
                    case UDelegateProperty _:
                        elementSize = 12;
                        break;

                    case UMapProperty _:
                        elementSize = 60;
                        break;

                    case UStructProperty structProperty:
                        var layout = structProperty.Struct != null ? Get(structProperty.Struct) : null;
                        if (layout == null)
                        {
                            return false;
                        }

                        alignment = layout._Alignment;
                        elementSize = Align(layout._Size, alignment);
                        break;

                    default:
                        elementSize = 4;
                        break;
                }

                int offset = Align(_Size, alignment);
                _Slots.Add(new Slot { Property = property, Offset = offset, ElementSize = elementSize });
                _Size = offset + elementSize * GetArrayDim(property);
                _Alignment = Math.Max(_Alignment, alignment);
            }

            if (s_simdStructs.Contains(uStruct.Name))
            {
                _Alignment = 16;
            }

            return true;
        }

        // Tags are deserialized while the package is being loaded, possibly before their declarations.
        private static bool LoadOnce(UObject obj)
        {
            if (obj.DeserializationState == 0)
            {
                obj.Load();
            }

            return !obj.DeserializationState.HasFlag(UObject.ObjectState.Errorlized);
        }

        private static int GetArrayDim(UProperty property) => Math.Max(property.ArrayDim, 1);

        private static int Align(int value, int alignment) => (value + alignment - 1) / alignment * alignment;
    }
}
