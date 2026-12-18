using Eliot.UELib.Test.Builds;
using UELib.Core;

namespace Eliot.UELib.Test;

[TestClass]
public class StateTests
{
    /// <summary>
    ///     A state can consist of nothing but code.
    /// </summary>
    [TestMethod]
    public void TestStateWithOnlyCode()
    {
        using var package = PackageTestsUT2004.GetScriptPackageLinker();
        package.InitializePackage();

        var state = package.FindObject<UState>("State1");
        state.Load();
        StringAssert.Contains(state.Decompile(), "{\r\nbegin:", System.StringComparison.OrdinalIgnoreCase);
    }
}
