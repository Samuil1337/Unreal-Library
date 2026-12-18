using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Eliot.UELib.Test.Builds;
using UELib;
using UELib.Core;
using UELib.Flags;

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

    private const byte
        InstanceVariable = 0x01,
        Return = 0x04,
        Nothing = 0x0B,
        EndParmValue = 0x15,
        EndFunctionParms = 0x16,
        Skip = 0x18,
        IntConst = 0x1D,
        Zero = 0x25,
        One = 0x26,
        ByteConst = 0x24,
        True = 0x27,
        False = 0x28,
        StructCmpEq = 0x32,
        StructMember = 0x35,
        Conditional = 0x45,
        DefaultParmValue = 0x49,
        EndOfScript = 0x53,
        PrimitiveCast = 0x38,
        ByteToInt = 0x3A,
        ByteToFloat = 0x3C,
        IntToFloat = 0x3F,
        FloatConst = 0x1E,
        FloatToInt = 0x44,
        IntToString = 0x53,
        FloatToString = 0x55,
        Concat = 112,
        At = 168,
        Not = 129,
        And = 130,
        Or = 132,
        Complement = 141,
        Negate = 143,
        Divide = 145,
        Add = 146,
        Subtract = 147,
        Equal = 154,
        NotEqual = 155,
        Increment = 165,
        Abs = 186,
        Dot = 219;

    [TestMethod]
    // The right operand of && and || is wrapped in a skip token.
    [DataRow("true && (false || true)", new byte[] { And, True, Skip, 0, 0, Or, False, Skip, 0, 0, True, EndFunctionParms, EndFunctionParms })]
    [DataRow("true || (false && true)", new byte[] { Or, True, Skip, 0, 0, And, False, Skip, 0, 0, True, EndFunctionParms, EndFunctionParms })]
    // Operators of the same precedence are evaluated from left to right.
    [DataRow("1 - (0 + 1)", new byte[] { Subtract, One, Add, Zero, One, EndFunctionParms, EndFunctionParms })]
    [DataRow("1 - 0 + 1", new byte[] { Add, Subtract, One, Zero, EndFunctionParms, One, EndFunctionParms })]
    [DataRow("1 - 0 / 1", new byte[] { Subtract, One, Divide, Zero, One, EndFunctionParms, EndFunctionParms })]
    [DataRow("(1 - 0) / 1", new byte[] { Divide, Subtract, One, Zero, EndFunctionParms, One, EndFunctionParms })]
    // Would be read as a decrement.
    [DataRow("-(-1)", new byte[] { Negate, IntConst, 0xFF, 0xFF, 0xFF, 0xFF, EndFunctionParms })]
    [DataRow("-(-1)", new byte[] { Negate, Negate, One, EndFunctionParms, EndFunctionParms })]
    [DataRow("-(~1)", new byte[] { Negate, Complement, One, EndFunctionParms, EndFunctionParms })]
    [DataRow("-(1++)", new byte[] { Negate, Increment, One, EndFunctionParms, EndFunctionParms })]
    [DataRow("1 - ~1", new byte[] { Subtract, One, Complement, One, EndFunctionParms, EndFunctionParms })]
    // Would be read as a typo.
    [DataRow("1 - (-1)", new byte[] { Subtract, One, Negate, One, EndFunctionParms, EndFunctionParms })]
    [DataRow("1 + (-1)", new byte[] { Add, One, IntConst, 0xFF, 0xFF, 0xFF, 0xFF, EndFunctionParms })]
    // Readers can't be expected to know the precedence of the operators that C lacks.
    [DataRow("(1 Dot 0) + 1", new byte[] { Add, Dot, One, Zero, EndFunctionParms, One, EndFunctionParms })]
    [DataRow("1 $ (0 + 1)", new byte[] { Concat, One, Add, Zero, One, EndFunctionParms, EndFunctionParms })]
    [DataRow("1 $ 0 @ 1", new byte[] { At, Concat, One, Zero, EndFunctionParms, One, EndFunctionParms })]
    // A call is no operation.
    [DataRow("-Abs(1)", new byte[] { Negate, Abs, One, EndFunctionParms, EndFunctionParms })]
    public void TestParentheses(string expected, byte[] expression)
    {
        Assert.AreEqual($"return {expected};", Decompile(_ => expression, 0));
    }

    [TestMethod]
    public void TestEnumConstantName()
    {
        byte[] IntOf(params byte[] expression) => [PrimitiveCast, ByteToInt, ..expression];
        byte[] Enum(UFunction function) =>
            [InstanceVariable, ..BitConverter.GetBytes((int)function.Package.FindObject<UByteProperty>("Enum"))];

        // References take up 8 bytes in memory.
        const int padding = sizeof(int);
        Assert.AreEqual("return Enum == EEnum2;",
            Decompile(f => [Equal, ..IntOf(Enum(f)), ..IntOf(ByteConst, 1), EndFunctionParms], padding));
        Assert.AreEqual("return EEnum3 != Enum;",
            Decompile(f => [NotEqual, ..IntOf(ByteConst, 2), ..IntOf(Enum(f)), EndFunctionParms], padding));
        Assert.AreEqual("return Enum == 9;",
            Decompile(f => [Equal, ..IntOf(Enum(f)), ..IntOf(ByteConst, 9), EndFunctionParms], padding));
        Assert.AreEqual("return Enum == 1;",
            Decompile(f => [Equal, ..IntOf(Enum(f)), One, EndFunctionParms], padding));
        Assert.AreEqual("return 2 == 9;",
            Decompile(_ => [Equal, ..IntOf(ByteConst, 2), ..IntOf(ByteConst, 9), EndFunctionParms], 0));

        // The size of each branch precedes it.
        byte[] conditional = [Conditional, True, 2, 0, ByteConst, 1, 2, 0, ByteConst, 2];
        Assert.AreEqual("return Enum == ((true) ? EEnum2 : EEnum3);",
            Decompile(f => [Equal, ..IntOf(Enum(f)), ..IntOf(conditional), EndFunctionParms], padding));
    }

    [TestMethod]
    public void TestEnumConstantOfOptionalParameter()
    {
        string header = DecompileScript(
            _ => [DefaultParmValue, 3, 0, ByteConst, 1, EndParmValue, Return, Nothing, EndOfScript], 0,
            function =>
            {
                var flagsMap = function.Package.Branch.EnumFlagsMap[typeof(PropertyFlag)];
                var parm = function.Package.FindObject<UByteProperty>("Enum");
                parm.Load();
                parm.NextField = null;
                parm.PropertyFlags =
                    new UnrealFlags<PropertyFlag>(flagsMap, PropertyFlag.Parm, PropertyFlag.OptionalParm);
                typeof(UStruct).GetProperty("Children", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(function, parm);
                return function.FormatHeader();
            });
        StringAssert.Contains(header, " Enum = EEnum2)");
    }

    [TestMethod]
    // FloatConst 2.0
    [DataRow("2.0 - 1", new byte[] { Subtract, FloatConst, 0, 0, 0, 0x40, PrimitiveCast, IntToFloat, One, EndFunctionParms })]
    [DataRow("1 - 2.0", new byte[] { Subtract, PrimitiveCast, IntToFloat, One, FloatConst, 0, 0, 0, 0x40, EndFunctionParms })]
    [DataRow("2.0 / 9", new byte[] { Divide, FloatConst, 0, 0, 0, 0x40, PrimitiveCast, ByteToFloat, ByteConst, 9, EndFunctionParms })]
    [DataRow("3 + 1", new byte[] { Add, PrimitiveCast, ByteToInt, ByteConst, 3, One, EndFunctionParms })]
    // The hidden cast no longer separates the operators.
    [DataRow("2.0 / (1 + 0)", new byte[] { Divide, FloatConst, 0, 0, 0, 0x40, PrimitiveCast, IntToFloat, Add, One, Zero, EndFunctionParms, EndFunctionParms })]
    [DataRow("2.0 - (1 - 0)", new byte[] { Subtract, FloatConst, 0, 0, 0, 0x40, PrimitiveCast, IntToFloat, Subtract, One, Zero, EndFunctionParms, EndFunctionParms })]
    // Would be a division of integers.
    [DataRow("float(1) / float(0)", new byte[] { Divide, PrimitiveCast, IntToFloat, One, PrimitiveCast, IntToFloat, Zero, EndFunctionParms })]
    [DataRow("Abs(1)", new byte[] { Abs, PrimitiveCast, IntToFloat, One, EndFunctionParms })]
    [DataRow("1", new byte[] { PrimitiveCast, IntToFloat, One })]
    [DataRow("-float(1)", new byte[] { Negate, PrimitiveCast, IntToFloat, One, EndFunctionParms })]
    [DataRow("1 $ 2.0", new byte[] { Concat, PrimitiveCast, IntToString, One, PrimitiveCast, FloatToString, FloatConst, 0, 0, 0, 0x40, EndFunctionParms })]
    [DataRow("(1 - 0) @ 1", new byte[] { At, PrimitiveCast, IntToString, Subtract, One, Zero, EndFunctionParms, PrimitiveCast, IntToString, One, EndFunctionParms })]
    // Only the operands of $ and @ are coerced.
    [DataRow("string(1) == string(0)", new byte[] { Equal, PrimitiveCast, IntToString, One, PrimitiveCast, IntToString, Zero, EndFunctionParms })]
    // Loses precision.
    [DataRow("int(2.0)", new byte[] { PrimitiveCast, FloatToInt, FloatConst, 0, 0, 0, 0x40 })]
    public void TestImplicitCasts(string expected, byte[] expression)
    {
        Assert.AreEqual($"return {expected};", Decompile(_ => expression, 0));
    }

    [TestMethod]
    public void TestParenthesesOfStructComparison()
    {
        byte[] Compare(UFunction function) => [StructCmpEq, ..BitConverter.GetBytes((int)function), One, Zero];

        // References take up 8 bytes in memory.
        const int padding = sizeof(int);
        Assert.AreEqual("return !(1 == 0);", Decompile(f => [Not, ..Compare(f), EndFunctionParms], padding));
        Assert.AreEqual("return true == (1 == 0);",
            Decompile(f => [Equal, True, ..Compare(f), EndFunctionParms], padding));
        Assert.AreEqual("return 1 == 0 && true;",
            Decompile(f => [And, ..Compare(f), Skip, 0, 0, True, EndFunctionParms], padding));
    }

    [TestMethod]
    public void TestParenthesesOfStructMember()
    {
        byte[] MemberOf(UFunction function, params byte[] expression)
        {
            int property = (int)function.Package.FindObject<UIntProperty>("InstanceInt");
            return [StructMember, ..BitConverter.GetBytes(property), ..BitConverter.GetBytes((int)function), 0, 0, ..expression];
        }

        // References take up 8 bytes in memory.
        const int padding = 2 * sizeof(int);
        Assert.AreEqual("return (1 - 0).InstanceInt;",
            Decompile(f => MemberOf(f, Subtract, One, Zero, EndFunctionParms), padding));
        Assert.AreEqual("return 1.InstanceInt;", Decompile(f => MemberOf(f, One), padding));
    }

    /// <summary>
    ///     Decompiles a return of the expression in place of the script of a function in a copy of the UDK test package.
    /// </summary>
    private static string Decompile(Func<UFunction, byte[]> getExpression, int memoryPadding) =>
        DecompileScript(function => [Return, ..getExpression(function), EndOfScript], memoryPadding,
            function => function.ByteCodeManager.Decompile().Trim());

    private static string DecompileScript(
        Func<UFunction, byte[]> getScript, int memoryPadding, Func<UFunction, string> decompile)
    {
        byte[] data, script;
        long scriptPosition;
        using (var sourcePackage = PackageTestsUDK.GetScriptPackageLinker())
        {
            sourcePackage.InitializePackage();
            var source = sourcePackage.FindObject<UFunction>("AllCasts");
            source.Load();
            script = getScript(source);
            scriptPosition = source.ExportTable.SerialOffset + source.ScriptOffset;
            data = File.ReadAllBytes(sourcePackage.FullPackageName);
        }

        script.CopyTo(data, (int)scriptPosition);
        // Preceded by the size in memory, and the size in storage which has to remain the same.
        BitConverter.GetBytes(script.Length + memoryPadding).CopyTo(data, scriptPosition - 2 * sizeof(int));

        string tempPath = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(tempPath, data);
            using var package = UnrealLoader.LoadPackage(tempPath);
            package.NTLPackage = CreateNatives();
            package.InitializePackage();
            var function = package.FindObject<UFunction>("AllCasts");
            function.Load();

            return decompile(function);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }

    private static NativesTablePackage CreateNatives()
    {
        List<NativeTableItem> natives =
        [
            new() { ByteToken = And, Name = "&&", Type = FunctionType.Operator, OperPrecedence = 30 },
            new() { ByteToken = Or, Name = "||", Type = FunctionType.Operator, OperPrecedence = 32 },
            new() { ByteToken = Not, Name = "!", Type = FunctionType.PreOperator },
            new() { ByteToken = Complement, Name = "~", Type = FunctionType.PreOperator },
            new() { ByteToken = Negate, Name = "-", Type = FunctionType.PreOperator },
            new() { ByteToken = Increment, Name = "++", Type = FunctionType.PostOperator },
            new() { ByteToken = Equal, Name = "==", Type = FunctionType.Operator, OperPrecedence = 24 },
            new() { ByteToken = NotEqual, Name = "!=", Type = FunctionType.Operator, OperPrecedence = 26 },
            new() { ByteToken = Divide, Name = "/", Type = FunctionType.Operator, OperPrecedence = 16 },
            new() { ByteToken = Add, Name = "+", Type = FunctionType.Operator, OperPrecedence = 20 },
            new() { ByteToken = Subtract, Name = "-", Type = FunctionType.Operator, OperPrecedence = 20 },
            new() { ByteToken = Abs, Name = "Abs", Type = FunctionType.Function },
            new() { ByteToken = Dot, Name = "Dot", Type = FunctionType.Operator, OperPrecedence = 16 },
            new() { ByteToken = Concat, Name = "$", Type = FunctionType.Operator, OperPrecedence = 40 },
            new() { ByteToken = At, Name = "@", Type = FunctionType.Operator, OperPrecedence = 40 }
        ];

        return new NativesTablePackage
        {
            NativeTableList = natives,
            NativeTokenMap = natives.ToDictionary(item => (ushort)item.ByteToken)
        };
    }
}
