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

        return decompiler.NextToken.Decompile();
    }
}
