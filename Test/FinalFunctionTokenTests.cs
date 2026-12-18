using System;
using System.Collections.Generic;
using Eliot.UELib.Test.Builds;
using UELib;
using UELib.Core;
using UELib.Flags;
using static UELib.Core.UStruct.UByteCodeDecompiler;

namespace Eliot.UELib.Test;

/// <summary>
///     The compiler binds a call to a function if it is final or called through super.
/// </summary>
[TestClass]
public class FinalFunctionTokenTests
{
    private static readonly UName OtherName = new("Other");

    [TestMethod]
    public void TestSuperCall()
    {
        Assert.AreEqual("super.AllCasts()",
            Decompile(caller => [Call(caller, caller.Name, SuperOf(caller))]));
        Assert.AreEqual("super(Ancestor).AllCasts()",
            Decompile(caller => [Call(caller, caller.Name, new UClass { Name = new UName("Ancestor") })]));
    }

    [TestMethod]
    public void TestCallOnAnotherObject()
    {
        Assert.AreEqual("self.AllCasts()",
            Decompile(caller => [new ContextToken(), new SelfToken(), Call(caller, caller.Name, SuperOf(caller))]));
    }

    [TestMethod]
    public void TestRecursiveCall()
    {
        Assert.AreEqual("AllCasts()", Decompile(caller => [new FinalFunctionToken { Function = caller }]));
    }

    [TestMethod]
    public void TestCallOfAnotherFunction()
    {
        Assert.AreEqual("super.Other()", Decompile(caller => [Call(caller, OtherName, SuperOf(caller))]));
        Assert.AreEqual("Other()",
            Decompile(caller => [Call(caller, OtherName, SuperOf(caller), FunctionFlag.Final)]));
    }

    [TestMethod]
    public void TestSkippedArguments()
    {
        Assert.AreEqual("Other(, true)",
            Decompile(caller => [CallOther(caller), new EmptyParmToken(), new TrueToken()]));
        Assert.AreEqual("Other(,, true)",
            Decompile(caller => [CallOther(caller), new EmptyParmToken(), new EmptyParmToken(), new TrueToken()]));
        Assert.AreEqual("Other(true,, true)",
            Decompile(caller => [CallOther(caller), new TrueToken(), new EmptyParmToken(), new TrueToken()]));
        Assert.AreEqual("Other(true)",
            Decompile(caller => [CallOther(caller), new TrueToken(), new EmptyParmToken()]));
    }

    /// <summary>
    ///     Only the declaration of an imported function tells that it is an operator.
    /// </summary>
    [TestMethod]
    public void TestImportedOperator()
    {
        Assert.AreEqual("self != none", Decompile(caller =>
        {
            var call = Call(caller, OtherName, SuperOf(caller), FunctionFlag.Operator);
            var declaration = call.Function;
            Set(declaration, nameof(UFunction.FriendlyName), new UName("!="));
            Set(declaration, nameof(UFunction.OperPrecedence), (byte)26);
            call.Function = new UFunction { Name = OtherName, Outer = declaration.Outer };
            Set(call.Function, nameof(UObject.Package), caller.Package);
            Set(call.Function, nameof(UObject.Table), new UImportTableItem());
            caller.Package.ExternalStructs = new Dictionary<string, UStruct> { [declaration.GetPath()] = declaration };
            return [call, new SelfToken(), new InterfaceCastToken(), new NoObjectToken()];
        }));
    }

    [TestMethod]
    public void TestDelegateProperty()
    {
        Assert.AreEqual("OnDone", Decompile(caller =>
        {
            var variable = new InstanceVariableToken();
            Set(variable, nameof(FieldToken.Object), new UDelegateProperty { Name = new UName("__OnDone__Delegate") });
            return [variable];
        }));
    }

    // The setters aren't public.
    private static void Set(object target, string property, object value)
    {
        var type = target.GetType().GetProperty(property)!.DeclaringType!;
        type.GetProperty(property)!.SetValue(target, value);
    }

    private static FinalFunctionToken CallOther(UFunction caller) =>
        Call(caller, OtherName, SuperOf(caller), FunctionFlag.Final);

    private static UStruct SuperOf(UFunction function) => ((UClass)function.Outer).Super;

    private static FinalFunctionToken Call(UFunction caller, UName name, UObject outer, params FunctionFlag[] flags)
    {
        var flagsMap = caller.Package.Branch.EnumFlagsMap[typeof(FunctionFlag)];
        return new FinalFunctionToken
        {
            Function = new UFunction
            {
                Name = name,
                Outer = outer,
                FunctionFlags = new UnrealFlags<FunctionFlag>(flagsMap, flags)
            }
        };
    }

    private static string Decompile(Func<UFunction, Token[]> getCall)
    {
        using var package = PackageTestsUDK.GetScriptPackageLinker();
        package.InitializePackage();

        var caller = package.FindObject<UFunction>("AllCasts");
        var decompiler = caller.ByteCodeManager;
        decompiler.Deserialize();
        decompiler.InitDecompile();
        Token[] tokens = [..getCall(caller), new EndFunctionParmsToken()];
        decompiler.DeserializedTokens.Clear();
        decompiler.DeserializedTokens.AddRange(tokens);
        foreach (var token in tokens)
        {
            token.Decompiler = decompiler;
        }

        return decompiler.NextToken.Decompile();
    }
}
