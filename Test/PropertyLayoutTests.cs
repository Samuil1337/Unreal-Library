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
            new UStrProperty { Name = new UName("Str") }); // 40

        AssertProperty("Int", 4, PropertyType.IntProperty);
        AssertProperty("Name", 16, PropertyType.NameProperty);
        AssertProperty("Floats", 32, PropertyType.FloatProperty);
        AssertProperty("Floats", 36, PropertyType.FloatProperty, 1);
        AssertProperty("Str", 40, PropertyType.StrProperty);

        // Wrong type, between two elements, and past the end.
        AssertProperty(null, 16, PropertyType.IntProperty);
        AssertProperty(null, 34, PropertyType.FloatProperty);
        AssertProperty(null, 52, PropertyType.StrProperty);

        void AssertProperty(string? expectedName, int offset, PropertyType type, int expectedIndex = 0)
        {
            var property = PropertyLayout.FindProperty(derivedStruct, offset, type, out int arrayIndex);
            Assert.AreEqual(expectedName, (string?)property?.Name);
            Assert.AreEqual(expectedIndex, arrayIndex);
        }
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
