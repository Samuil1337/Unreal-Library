using UELib.Core;

namespace Eliot.UELib.Test;

[TestClass]
public class UnrealPropertyTests
{
    [DataTestMethod]
    [DataRow(3, "Property[EColor]")]
    [DataRow(2, "Property[EColor.Color_Count]")]
    public void TestArraySizedByEnum(int arrayDim, string expected)
    {
        var property = new UIntProperty
        {
            Name = new UName("Property"),
            ArrayDim = arrayDim,
            ArrayEnum = new UEnum
            {
                Name = new UName("EColor"),
                Names =
                [
                    new UName("Color_Red"),
                    new UName("Color_Blue"),
                    new UName("Color_Count"),
                    new UName("Color_MAX")
                ]
            }
        };

        StringAssert.EndsWith(property.Decompile(), expected);
    }
}
