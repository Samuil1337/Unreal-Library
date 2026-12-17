using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Eliot.UELib.Test.Builds;
using UELib;
using UELib.Core;

namespace Eliot.UELib.Test;

/// <summary>
///     Tests the decompilation of control flow using hand-assembled UE3 byte-code.
/// </summary>
[TestClass]
// UDecompilingState.Tabs is shared by all threads.
[DoNotParallelize]
public class ByteCodeDecompilerTests
{
    private const byte
        Return = 0x04,
        Switch = 0x05,
        Jump = 0x06,
        JumpIfNot = 0x07,
        Case = 0x0A,
        Nothing = 0x0B,
        Let = 0x0F,
        Zero = 0x25,
        One = 0x26,
        True = 0x27,
        IteratorPop = 0x30,
        IteratorNext = 0x31,
        DebugInfo = 0x41,
        EndOfScript = 0x53,
        DynArrayIterator = 0x58;

    [TestMethod]
    public void TestBreakInDynamicArrayForEach()
    {
        var script = new ScriptWriter();
        script.Emit(DynArrayIterator, True, True, (byte)0, Nothing, "end");
        script.Emit(JumpIfNot, "next", True);
        script.Emit(Jump, "end");
        script.Label("next");
        script.Emit(IteratorNext);
        script.Label("end");
        script.Emit(IteratorPop);
        script.Emit(Let, Zero, One);

        AssertDecompile("foreach true(true) { if(true) { break; } } 0 = 1;", script);
    }

    [TestMethod]
    public void TestReturnInNestedForEach()
    {
        var script = new ScriptWriter();
        script.Emit(DynArrayIterator, True, True, (byte)0, Nothing, "outerEnd");
        script.Emit(DynArrayIterator, True, True, (byte)0, Nothing, "innerEnd");
        script.Emit(IteratorPop, IteratorPop);
        script.Emit(Return, One);
        script.Emit(IteratorNext);
        script.Label("innerEnd");
        script.Emit(IteratorPop);
        script.Emit(IteratorNext);
        script.Label("outerEnd");
        script.Emit(IteratorPop);
        script.Emit(Let, Zero, One);

        AssertDecompile("foreach true(true) { foreach true(true) { return 1; } } 0 = 1;", script);
    }

    [TestMethod]
    public void TestBreakAfterReturnInDefault()
    {
        var script = new ScriptWriter();
        script.Emit(JumpIfNot, "endIf", True);
        script.Emit(Switch, 0, (byte)0, Zero);
        script.Emit(Case, "default", Zero);
        script.Emit(Jump, "endSwitch");
        script.Label("default");
        script.Emit(Case, (byte)0xFF, (byte)0xFF);
        script.Emit(Return, One);
        script.Emit(Jump, "endSwitch");
        script.Label("endSwitch");
        script.Emit(Let, Zero, One);
        script.Label("endIf");
        script.Emit(Return, Zero);

        AssertDecompile(
            "if(true) { switch(0) { case 0: break; default: return 1; break; break; } 0 = 1; } return 0;",
            script);
    }

    [TestMethod]
    public void TestElseAfterDefaultWithoutBreak()
    {
        var script = new ScriptWriter();
        script.Emit(JumpIfNot, "else", True);
        script.Emit(Switch, 0, (byte)0, Zero);
        script.Emit(Case, "default", Zero);
        script.Emit(Return, One);
        script.Label("default");
        script.Emit(Case, (byte)0xFF, (byte)0xFF);
        script.Emit(Let, Zero, One);
        script.Emit(Jump, "endIf");
        script.Label("else");
        script.Emit(Let, One, Zero);
        script.Label("endIf");
        script.Emit(Return, Zero);

        AssertDecompile(
            "if(true) { switch(0) { case 0: return 1; default: 0 = 1; break; } } else { 1 = 0; } return 0;",
            script);
    }

    [TestMethod]
    public void TestElseInDynamicArrayForEach()
    {
        var script = new ScriptWriter();
        script.Emit(DynArrayIterator, True, True, (byte)0, Nothing, "end");
        script.Emit(JumpIfNot, "else", True);
        script.Emit(Let, Zero, One);
        script.Emit(Jump, "next");
        script.Label("else");
        script.Emit(Let, One, Zero);
        script.Label("next");
        script.Emit(IteratorNext);
        script.Label("end");
        script.Emit(IteratorPop);
        script.Emit(Return, Zero);

        AssertDecompile("foreach true(true) { if(true) { 0 = 1; } else { 1 = 0; } } return 0;", script);
    }

    [TestMethod]
    public void TestReturnInForEachWithDebugInfo()
    {
        var script = new ScriptWriter();
        script.Emit(DynArrayIterator, True, True, (byte)0, Nothing, "end");
        script.Emit(IteratorPop);
        EmitDebugInfo(script);
        script.Emit(Return, One);
        script.Emit(IteratorNext);
        script.Label("end");
        script.Emit(IteratorPop);
        script.Emit(Let, Zero, One);

        AssertDecompile("foreach true(true) { return 1; } 0 = 1;", script);
    }

    /// <summary>
    ///     The default case of a switch without a break is no jump over an else.
    /// </summary>
    [TestMethod]
    public void TestSwitchWithoutBreakAtEndOfIf()
    {
        var script = new ScriptWriter();
        script.Emit(JumpIfNot, "endIf", True);
        script.Emit(Switch, 0, (byte)0, Zero);
        script.Emit(Case, "case1", Zero);
        script.Emit(Let, Zero, One);
        script.Label("case1");
        script.Emit(Case, "default", One);
        script.Emit(Let, One, Zero);
        script.Label("default");
        script.Emit(Case, (byte)0xFF, (byte)0xFF);
        script.Label("endIf");
        script.Emit(Let, Zero, Zero);
        script.Emit(Return, Zero);

        AssertDecompile("if(true) { switch(0) { case 0: 0 = 1; case 1: 1 = 0; default: break; } } 0 = 0; return 0;", script);
    }

    private static void EmitDebugInfo(ScriptWriter script)
    {
        script.Emit(DebugInfo, (byte)100, (byte)0, (byte)0, (byte)0);
        script.Emit((byte)1, (byte)0, (byte)0, (byte)0, (byte)0, (byte)0, (byte)0, (byte)0, (byte)0);
    }

    [TestMethod]
    public void TestContinueInSwitchWithinForEach()
    {
        var script = new ScriptWriter();
        script.Emit(DynArrayIterator, True, True, (byte)0, Nothing, "end");
        script.Emit(Switch, 0, (byte)0, Zero);
        script.Emit(Case, "case1", Zero);
        script.Emit(IteratorNext);
        script.Emit(Jump, "end");
        script.Label("case1");
        script.Emit(Case, "default", One);
        script.Emit(Let, Zero, Zero);
        script.Emit(Jump, "endSwitch");
        script.Label("default");
        script.Emit(Case, (byte)0xFF, (byte)0xFF);
        script.Label("endSwitch");
        script.Emit(Let, Zero, One);
        script.Emit(IteratorNext);
        script.Label("end");
        script.Emit(IteratorPop);
        script.Emit(Return, Zero);

        AssertDecompile(
            "foreach true(true) { switch(0) { case 0: continue; case 1: 0 = 0; break; default: break; } 0 = 1; } return 0;",
            script);
    }

    // The decompiler ends every default with a break, regardless of whether it has one already.
    private static void AssertDecompile(string expected, ScriptWriter script)
    {
        script.Emit(EndOfScript);
        string output = Regex.Replace(Decompile(script), "//.*", string.Empty);
        Assert.AreEqual(expected, Regex.Replace(output, @"\s+", " ").Trim());
    }

    /// <summary>
    ///     Decompiles the script in place of that of a function in a copy of the UDK test package.
    /// </summary>
    private static string Decompile(ScriptWriter script)
    {
        const string functionName = "AllCasts";

        string packagePath;
        long scriptPosition;
        using (var sourcePackage = PackageTestsUDK.GetScriptPackageLinker())
        {
            sourcePackage.InitializePackage();
            var source = sourcePackage.FindObject<UFunction>(functionName);
            source.Load();
            Assert.IsTrue(script.Bytes.Count <= source.ScriptSize);

            packagePath = sourcePackage.FullPackageName;
            scriptPosition = source.ExportTable.SerialOffset + source.ScriptOffset;
        }

        byte[] data = File.ReadAllBytes(packagePath);
        script.Bytes.CopyTo(data, (int)scriptPosition);
        // Preceded by the size in memory, and the size in storage which has to remain the same.
        BitConverter.GetBytes(script.Position).CopyTo(data, scriptPosition - 2 * sizeof(int));

        string tempPath = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(tempPath, data);
            using var package = UnrealLoader.LoadPackage(tempPath);
            package.InitializePackage();
            var function = package.FindObject<UFunction>(functionName);
            function.Load();

            return function.ByteCodeManager.Decompile();
        }
        finally
        {
            File.Delete(tempPath);
        }
    }

    private class ScriptWriter
    {
        private readonly Dictionary<string, ushort> _Labels = new();
        private readonly List<(int Index, string Label)> _Jumps = [];
        private readonly List<byte> _Bytes = [];

        /// <summary>
        ///     The position in memory, where objects are larger than in storage.
        /// </summary>
        public int Position { get; private set; }

        public List<byte> Bytes
        {
            get
            {
                foreach (var (index, label) in _Jumps)
                {
                    _Bytes[index] = (byte)_Labels[label];
                    _Bytes[index + 1] = (byte)(_Labels[label] >> 8);
                }

                return _Bytes;
            }
        }

        public void Label(string name) => _Labels.Add(name, (ushort)Position);

        /// <param name="values">Bytes, the labels to jump to, and the indexes of objects.</param>
        public void Emit(params object[] values)
        {
            foreach (object value in values)
            {
                switch (value)
                {
                    case byte code:
                        _Bytes.Add(code);
                        Position += sizeof(byte);
                        break;

                    case string label:
                        _Jumps.Add((_Bytes.Count, label));
                        _Bytes.AddRange(new byte[sizeof(ushort)]);
                        Position += sizeof(ushort);
                        break;

                    case int objectIndex:
                        _Bytes.AddRange(BitConverter.GetBytes(objectIndex));
                        Position += sizeof(long);
                        break;

                    default:
                        throw new ArgumentException($"Unsupported value {value}");
                }
            }
        }
    }
}
