using Eliot.UELib.Test.Builds;
using UELib.Core;
using static UELib.Core.UStruct.UByteCodeDecompiler;

namespace Eliot.UELib.Test;

[TestClass]
public class ContextTokenTests
{
    /// <summary>
    ///     "Self.Constant" is compiled to the value of the constant.
    /// </summary>
    [TestMethod]
    public void TestConstantInContext()
    {
        Assert.AreEqual("16", Decompile(new ContextToken(), new SelfToken(), new IntConstByteToken { Value = 16 }));
        Assert.AreEqual("0.5000000", Decompile(new ContextToken(), new SelfToken(), new FloatConstToken { Value = 0.5f }));
    }

    [TestMethod]
    public void TestConstantAfterDebugInfo()
    {
        Assert.AreEqual("16", Decompile(new ContextToken(), new SelfToken(), new DebugInfoToken(), new IntConstByteToken { Value = 16 }));
    }

    [TestMethod]
    public void TestNoneInContext()
    {
        Assert.AreEqual("none", Decompile(new ContextToken(), new SelfToken(), new NoObjectToken()));
    }

    /// <summary>
    ///     A constant of the outer class is stored with its value, which must not be decompiled as the next expression.
    /// </summary>
    [TestMethod]
    public void TestConstantOfOuter()
    {
        var constant = new UConst { Name = new UName("TRACEFLAG_Blocking"), Value = "8" };
        Assert.AreEqual("self.TRACEFLAG_Blocking", Decompile(new ContextToken { Property = constant }, new SelfToken(), new IntConstByteToken { Value = 8 }, new EndFunctionParmsToken()));
    }

    [TestMethod]
    public void TestMemberInContext()
    {
        Assert.AreEqual("self.self", Decompile(new ContextToken(), new SelfToken(), new SelfToken()));
    }

    private static string Decompile(params Token[] tokens)
    {
        using var package = PackageTestsUDK.GetScriptPackageLinker();
        package.InitializePackage();

        var decompiler = package.FindObject<UFunction>("AllCasts").ByteCodeManager;
        decompiler.Deserialize();
        decompiler.InitDecompile();
        decompiler.DeserializedTokens.Clear();
        decompiler.DeserializedTokens.AddRange(tokens);
        foreach (var token in tokens)
        {
            token.Decompiler = decompiler;
        }

        string output = decompiler.NextToken.Decompile();
        // Every token but a trailing EndFunctionParms must have been consumed.
        Assert.AreEqual(tokens.Length - (tokens[^1] is EndFunctionParmsToken ? 2 : 1), decompiler.CurrentTokenIndex);
        return output;
    }
}
