using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Eliot.UELib.Test.Builds;
using UELib;
using UELib.Core;
using UELib.Flags;
using static UELib.Core.UStruct.UByteCodeDecompiler;

namespace Eliot.UELib.Test;

/// <summary>
///     Enum arguments are stored as bytes, so their names come from the declaration of the called function.
/// </summary>
[TestClass]
public class EnumConstantTests
{
    [TestMethod]
    public void TestArgumentOfInterfaceCall()
    {
        Assert.AreEqual("Target.Other(EEnum2)", Decompile(callee =>
            [new InterfaceContextToken(), Variable(new UInterfaceProperty { InterfaceClass = callee })]));
    }

    [TestMethod]
    public void TestArgumentOfCallOnCast()
    {
        Assert.AreEqual("Callee(self).Other(EEnum2)", Decompile(callee =>
            [new DynamicCastToken { CastClass = callee }, new SelfToken()]));
    }

    [TestMethod]
    public void TestArgumentOfObjectCall()
    {
        Assert.AreEqual("Target.Other(EEnum2)", Decompile(callee => [Variable(new UObjectProperty { Object = callee })]));
    }

    /// <summary>
    ///     Rocksteady's compiler accepts functions that only a subclass declares.
    /// </summary>
    [TestMethod]
    public void TestArgumentOfSubclassCall()
    {
        Assert.AreEqual("Target.Other(EEnum2)", Decompile(callee =>
        {
            var baseClass = new UClass { Name = new UName("Base") };
            Set(baseClass, "Package", callee.Package);
            Set(callee, "Super", baseClass);
            callee.Package.ExternalStructs = new Dictionary<string, UStruct> { ["Callee"] = callee };
            return [Variable(new UObjectProperty { Object = baseClass })];
        }));
    }

    [TestMethod]
    public void TestArgumentOfStateFunctionCall()
    {
        Assert.AreEqual("self.Other(EEnum2)", Decompile(callee =>
        {
            var caller = callee.Package.FindObject<UFunction>("AllCasts");
            var state = new UState { Name = new UName("State"), Outer = caller.Outer };
            Set(state, "Children", callee.EnumerateFields().First());
            caller.Outer = state;
            return [new SelfToken()];
        }));
    }

    private static InstanceVariableToken Variable(UProperty property)
    {
        property.Name = new UName("Target");
        var token = new InstanceVariableToken();
        Set(token, nameof(FieldToken.Object), property);
        return token;
    }

    // The setters aren't public.
    private static void Set(object target, string property, object value)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var type = target.GetType().GetProperty(property, any)!.DeclaringType!;
        type.GetProperty(property, any)!.SetValue(target, value);
    }

    /// <summary>
    ///     Decompiles a call of "Other(EEnum Parm)" on the given object.
    /// </summary>
    private static string Decompile(Func<UClass, Token[]> getObject)
    {
        using var package = PackageTestsUDK.GetScriptPackageLinker();
        package.InitializePackage();

        var parm = new UByteProperty
        {
            Name = new UName("Parm"),
            Enum = package.FindObject<UEnum>("EEnum"),
            PropertyFlags = new UnrealFlags<PropertyFlag>(
                package.Branch.EnumFlagsMap[typeof(PropertyFlag)], PropertyFlag.Parm)
        };
        var function = new UFunction { Name = new UName("Other") };
        var callee = new UClass { Name = new UName("Callee") };
        Set(function, "Children", parm);
        Set(callee, "Children", function);
        Set(callee, "Package", package);
        Set(parm, "Package", package);

        var decompiler = package.FindObject<UFunction>("AllCasts").ByteCodeManager;
        decompiler.Deserialize();
        decompiler.InitDecompile();

        Token[] tokens =
        [
            new ContextToken(), ..getObject(callee),
            new VirtualFunctionToken { FunctionName = function.Name }, new ByteConstToken { Value = 1 },
            new EndFunctionParmsToken()
        ];
        for (var i = 0; i < tokens.Length; ++i)
        {
            tokens[i].Decompiler = decompiler;
            tokens[i].Position = i;
            tokens[i].Size = 1;
        }

        // Both end with the arguments.
        tokens[0].Size = (short)tokens.Length;
        tokens[^3].Size = 3;
        decompiler.DeserializedTokens.Clear();
        decompiler.DeserializedTokens.AddRange(tokens);

        return decompiler.NextToken.Decompile();
    }
}
