using System.Globalization;
using UELib.UnrealScript;

namespace Eliot.UELib.Test;

[TestClass]
public class PropertyDisplayTests
{
    [TestMethod]
    [DataRow(0f, "0.0")]
    [DataRow(-3f, "-3.0")]
    [DataRow(0.25f, "0.25")]
    [DataRow(0.1f, "0.1")]
    [DataRow(1e10f, "10000000000.0")]
    [DataRow(1e-7f, "0.0000001")]
    [DataRow(0.005493164f, "0.005493164")]
    [DataRow(1e-30f, "1E-30")]
    public void TestFloatLiteral(float value, string expected)
    {
        Assert.AreEqual(expected, PropertyDisplay.FormatLiteral(value));
        Assert.AreEqual(value, float.Parse(expected, CultureInfo.InvariantCulture));
    }
}
