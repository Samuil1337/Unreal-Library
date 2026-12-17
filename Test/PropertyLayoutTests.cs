using System.Linq;
using UELib.Branch.UE3.RSS;
using UELib.Core;
using UELib.Types;

namespace Eliot.UELib.Test;

[TestClass]
public class PropertyLayoutTests
{
    [TestMethod]
    public void TestFindProperty()
    {
        var baseStruct = new TestStruct("Base", null,
            new UByteProperty { Name = new UName("Byte") }, // 0
            new UIntProperty { Name = new UName("Int") }); // 4
        var derivedStruct = new TestStruct("Derived", baseStruct,
            new UBoolProperty { Name = new UName("Bool1") }, // 8
            new UBoolProperty { Name = new UName("Bool2") }, // 8
            new UByteProperty { Name = new UName("Bytes"), ArrayDim = 2 }, // 12
            new UNameProperty { Name = new UName("Name") }, // 16
            new UStructProperty { Name = new UName("Struct"), Struct = baseStruct }, // 24
            new UFloatProperty { Name = new UName("Floats"), ArrayDim = 2 }, // 32
            new UStrProperty { Name = new UName("Str") }, // 40
            new UByteProperty { Name = new UName("LastByte") }); // 52
        var paddedStruct = new TestStruct("Padded", derivedStruct,
            new UByteProperty { Name = new UName("PaddedBytes"), ArrayDim = 2 }, // 56
            new UIntProperty { Name = new UName("PaddedInt") }); // 60

        AssertProperty("Int", 4, PropertyType.IntProperty);
        AssertProperty("Name", 16, PropertyType.NameProperty);
        AssertProperty("Floats", 32, PropertyType.FloatProperty);
        AssertProperty("Floats", 36, PropertyType.FloatProperty, 1);
        AssertProperty("Str", 40, PropertyType.StrProperty);

        // Wrong type, between two elements, and past the end.
        AssertProperty(null, 16, PropertyType.IntProperty);
        AssertProperty(null, 34, PropertyType.FloatProperty);
        AssertProperty(null, 52, PropertyType.StrProperty);

        // The size of the super is padded.
        Assert.AreEqual("PaddedInt",
            (string?)PropertyLayout.FindProperty(paddedStruct, 60, PropertyType.IntProperty, out _)?.Name);

        void AssertProperty(string? expectedName, int offset, PropertyType type, int expectedIndex = 0)
        {
            var property = PropertyLayout.FindProperty(derivedStruct, offset, type, out int arrayIndex);
            Assert.AreEqual(expectedName, (string?)property?.Name);
            Assert.AreEqual(expectedIndex, arrayIndex);
        }
    }

    /// <summary>
    ///     Each layout is checked through the offset of an int that follows it.
    /// </summary>
    [TestMethod]
    public void TestLayoutRules()
    {
        // 16-byte aligned in C++
        var plane = new TestStruct("Plane", null,
            new UFloatProperty { Name = new UName("X") }, new UFloatProperty { Name = new UName("Y") },
            new UFloatProperty { Name = new UName("Z") }, new UFloatProperty { Name = new UName("W") });
        AssertIntAt(32, new UByteProperty { Name = new UName("Byte") }, new UStructProperty { Name = new UName("Plane"), Struct = plane });

        // The 33rd bool begins another 32 bits.
        var bools = Enumerable.Range(0, 33).Select(i => (UField)new UBoolProperty { Name = new UName($"Bool{i}") });
        AssertIntAt(8, bools.ToArray());

        AssertIntAt(80,
            new UInterfaceProperty { Name = new UName("Interface") }, // 0
            new UDelegateProperty { Name = new UName("Delegate") }, // 8
            new UMapProperty { Name = new UName("Map") }); // 20

        void AssertIntAt(int offset, params UField[] fields)
        {
            var testStruct = new TestStruct("Test", null, [..fields, new UIntProperty { Name = new UName("Int") }]);
            Assert.AreEqual("Int", (string?)PropertyLayout.FindProperty(testStruct, offset, PropertyType.IntProperty, out _)?.Name);
        }
    }

    [TestMethod]
    public void TestUnresolvedType()
    {
        var testStruct = new TestStruct("Test", null,
            new UIntProperty { Name = new UName("Int") },
            new UStructProperty { Name = new UName("Unresolved") });
        Assert.IsNull(PropertyLayout.FindProperty(testStruct, 0, PropertyType.IntProperty, out _));
    }

    private class TestStruct : UScriptStruct
    {
        public TestStruct(string name, UStruct? super, params UField[] fields)
        {
            Name = new UName(name);
            Super = super;
            Children = fields.First();
            for (var i = 1; i < fields.Length; ++i)
            {
                fields[i - 1].NextField = fields[i];
            }
        }
    }
}
