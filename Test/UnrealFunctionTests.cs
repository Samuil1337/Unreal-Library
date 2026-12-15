using System.Linq;
using Eliot.UELib.Test.Builds;
using UELib;
using UELib.Core;

namespace Eliot.UELib.Test;

[TestClass]
public class UnrealFunctionTests
{
    [TestMethod]
    public void TestPreOperator()
    {
        using var package = PackageTestsUDK.GetScriptPackageLinker();
        package.InitializePackage();

        var caller = package.FindObject<UFunction>("AllCasts");
        caller.Load();
        // static final preoperator bool \ ( string v )
        var function = ((UClass)caller.Outer).EnumerateFields<UFunction>().Single(f => f.FriendlyName == "\\");
        function.Load();

        Assert.IsTrue(function.IsPre());
        Assert.IsFalse(function.IsPost());
        Assert.AreEqual(FunctionType.PreOperator, new NativeTableItem(function).Type);
        StringAssert.Contains(caller.ByteCodeManager.Decompile(), "\\\"ByteToInt\"");
    }
}
