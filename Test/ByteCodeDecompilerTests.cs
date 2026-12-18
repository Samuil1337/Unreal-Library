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
        LocalVariable = 0x00,
        Return = 0x04,
        Switch = 0x05,
        Jump = 0x06,
        JumpIfNot = 0x07,
        Case = 0x0A,
        LabelTable = 0x0C,
        Nothing = 0x0B,
        Let = 0x0F,
        Zero = 0x25,
        One = 0x26,
        True = 0x27,
        False = 0x28,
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
            "if(true) { switch(0) { case 0: break; default: return 1; break; } 0 = 1; } return 0;",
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
    public void TestWhile()
    {
        var script = new ScriptWriter();
        script.Label("loop");
        script.Emit(JumpIfNot, "end", True);
        script.Emit(JumpIfNot, "endIf", True);
        script.Emit(Jump, "continue");
        script.Label("endIf");
        script.Emit(JumpIfNot, "next", True);
        script.Emit(Jump, "end");
        script.Label("next");
        script.Emit(Let, Zero, One);
        script.Label("continue");
        script.Emit(Jump, "loop");
        script.Label("end");
        script.Emit(Return, Zero);

        AssertDecompile("while(true) { if(true) { continue; } if(true) { break; } 0 = 1; } return 0;", script);
    }

    [TestMethod]
    public void TestNestedContinueInWhile()
    {
        var script = new ScriptWriter();
        script.Label("loop");
        script.Emit(JumpIfNot, "end", True);
        script.Emit(JumpIfNot, "endOuterIf", True);
        script.Emit(JumpIfNot, "endInnerIf", True);
        script.Emit(Let, Zero, Zero);
        script.Emit(Jump, "continue");
        script.Label("endInnerIf");
        script.Emit(Let, One, Zero);
        script.Label("endOuterIf");
        script.Emit(Let, Zero, One);
        script.Label("continue");
        script.Emit(Jump, "loop");
        script.Label("end");
        script.Emit(Return, Zero);

        AssertDecompile(
            "while(true) { if(true) { if(true) { 0 = 0; continue; } 1 = 0; } 0 = 1; } return 0;",
            script);
    }

    [TestMethod]
    public void TestIfElseAtEndOfWhile()
    {
        var script = new ScriptWriter();
        script.Label("loop");
        script.Emit(JumpIfNot, "end", True);
        script.Emit(JumpIfNot, "else", True);
        script.Emit(Let, Zero, One);
        script.Emit(Jump, "endIf");
        script.Label("else");
        script.Emit(Let, One, Zero);
        script.Label("endIf");
        script.Emit(Jump, "loop");
        script.Label("end");
        script.Emit(Return, Zero);

        AssertDecompile("while(true) { if(true) { 0 = 1; } else { 1 = 0; } } return 0;", script);
    }

    [TestMethod]
    public void TestContinueInSwitchWithinWhile()
    {
        var script = new ScriptWriter();
        script.Label("loop");
        script.Emit(JumpIfNot, "end", True);
        script.Emit(Switch, 0, (byte)0, Zero);
        script.Emit(Case, "case2", Zero);
        script.Emit(Jump, "continue");
        script.Label("case2");
        script.Emit(Case, "default", One);
        script.Emit(Let, Zero, Zero);
        script.Emit(Jump, "endSwitch");
        script.Label("default");
        script.Emit(Case, (byte)0xFF, (byte)0xFF);
        script.Label("endSwitch");
        script.Emit(Let, Zero, One);
        script.Label("continue");
        script.Emit(Jump, "loop");
        script.Label("end");
        script.Emit(Return, Zero);

        AssertDecompile(
            "while(true) { switch(0) { case 0: continue; case 1: 0 = 0; break; default: break; } 0 = 1; } return 0;",
            script);
    }

    [TestMethod]
    public void TestContinueInSwitchWithinFor()
    {
        int local = GetObjectIndex("localInt");

        var script = new ScriptWriter();
        script.Emit(Let, LocalVariable, local, Zero);
        script.Label("loop");
        script.Emit(JumpIfNot, "end", True);
        script.Emit(Switch, 0, (byte)0, Zero);
        script.Emit(Case, "case2", Zero);
        script.Emit(JumpIfNot, "case2", True);
        script.Emit(Jump, "continue");
        script.Label("case2");
        script.Emit(Case, "default", One);
        script.Emit(Let, Zero, Zero);
        script.Emit(Jump, "endSwitch");
        script.Label("default");
        script.Emit(Case, (byte)0xFF, (byte)0xFF);
        script.Label("endSwitch");
        script.Emit(Let, Zero, One);
        script.Label("continue");
        script.Emit(Let, LocalVariable, local, One);
        script.Emit(Jump, "loop");
        script.Label("end");
        script.Emit(Return, Zero);

        AssertDecompile(
            "for(localInt = 0; true; localInt = 1) { switch(0) { case 0: if(true) { continue; } case 1: 0 = 0; break; default: break; } 0 = 1; } return 0;",
            script);
    }

    [TestMethod]
    public void TestFor()
    {
        int local = GetObjectIndex("localInt");

        var script = new ScriptWriter();
        script.Emit(Let, LocalVariable, local, Zero);
        script.Label("loop");
        script.Emit(JumpIfNot, "end", True);
        script.Emit(JumpIfNot, "endIf", True);
        script.Emit(Jump, "increment");
        script.Label("endIf");
        script.Emit(Let, Zero, One);
        script.Label("increment");
        script.Emit(Let, LocalVariable, local, One);
        script.Emit(Jump, "loop");
        script.Label("end");
        script.Emit(Return, Zero);

        AssertDecompile(
            "for(localInt = 0; true; localInt = 1) { if(true) { continue; } 0 = 1; } return 0;",
            script);
    }

    [TestMethod]
    public void TestDoUntil()
    {
        var script = new ScriptWriter();
        script.Label("loop");
        script.Emit(JumpIfNot, "else", True);
        script.Emit(Let, Zero, One);
        script.Emit(Jump, "endIf");
        script.Label("else");
        script.Emit(Let, One, Zero);
        script.Label("endIf");
        script.Emit(JumpIfNot, "endBreak", True);
        script.Emit(Jump, "end");
        script.Label("endBreak");
        script.Emit(JumpIfNot, "endContinue", True);
        script.Emit(Jump, "until");
        script.Label("endContinue");
        script.Emit(Let, One, One);
        script.Label("until");
        script.Emit(JumpIfNot, "loop", True);
        script.Label("end");
        script.Emit(Return, Zero);

        AssertDecompile(
            "do { if(true) { 0 = 1; } else { 1 = 0; } if(true) { break; } if(true) { continue; } 1 = 1; } until(true); return 0;",
            script);
    }

    [TestMethod]
    public void TestNestedDoUntil()
    {
        int local = GetObjectIndex("localInt");

        var script = new ScriptWriter();
        script.Emit(Let, LocalVariable, local, Zero);
        script.Label("outer");
        script.Label("inner");
        script.Label("while");
        script.Emit(JumpIfNot, "endWhile", True);
        script.Emit(Let, LocalVariable, local, One);
        script.Emit(Jump, "while");
        script.Label("endWhile");
        script.Emit(JumpIfNot, "inner", True);
        script.Label("empty");
        script.Emit(JumpIfNot, "empty", True);
        script.Emit(JumpIfNot, "outer", True);
        script.Emit(Return, Zero);

        AssertDecompile(
            "localInt = 0; do { do { while(true) { localInt = 1; } } until(true); do { } until(true); } until(true); return 0;",
            script);
    }

    [TestMethod]
    public void TestSwitchAtEndOfDoUntil()
    {
        var script = new ScriptWriter();
        script.Label("loop");
        script.Emit(Switch, 0, (byte)0, Zero);
        script.Emit(Case, "default", Zero);
        script.Emit(Let, Zero, One);
        script.Emit(Jump, "until");
        script.Label("default");
        script.Emit(Case, (byte)0xFF, (byte)0xFF);
        script.Label("until");
        script.Emit(JumpIfNot, "loop", True);
        script.Emit(Return, Zero);

        AssertDecompile("do { switch(0) { case 0: 0 = 1; break; default: break; } } until(true); return 0;", script);
    }

    [TestMethod]
    public void TestBreakAtEndOfNestedIfInSwitch()
    {
        var script = new ScriptWriter();
        script.Emit(Switch, 0, (byte)0, Zero);
        script.Emit(Case, "default", Zero);
        script.Emit(JumpIfNot, "endIf", True);
        script.Emit(Let, Zero, One);
        script.Emit(JumpIfNot, "endIf", True);
        script.Emit(Let, One, Zero);
        script.Emit(Jump, "endSwitch");
        script.Label("endIf");
        script.Emit(Let, Zero, Zero);
        script.Emit(Jump, "endSwitch");
        script.Label("default");
        script.Emit(Case, (byte)0xFF, (byte)0xFF);
        script.Label("endSwitch");
        script.Emit(Return, Zero);

        AssertDecompile(
            "switch(0) { case 0: if(true) { 0 = 1; if(true) { 1 = 0; break; } } 0 = 0; break; default: break; } return 0;",
            script);
    }

    [TestMethod]
    public void TestElseWithAdjacentSwitches()
    {
        var script = new ScriptWriter();
        script.Emit(JumpIfNot, "else", True);
        script.Emit(Let, Zero, One);
        script.Emit(Jump, "endIf");
        script.Label("else");
        foreach (string name in new[] { "first", "second" })
        {
            script.Emit(Switch, 0, (byte)0, Zero);
            script.Emit(Case, $"{name}Default", Zero);
            script.Emit(Let, One, Zero);
            script.Emit(Jump, $"{name}End");
            script.Label($"{name}Default");
            script.Emit(Case, (byte)0xFF, (byte)0xFF);
            script.Label($"{name}End");
        }

        script.Emit(Let, Zero, Zero);
        script.Label("endIf");
        script.Emit(Return, Zero);

        const string expectedSwitch = "switch(0) { case 0: 1 = 0; break; default: break; }";
        AssertDecompile(
            $"if(true) {{ 0 = 1; }} else {{ {expectedSwitch} {expectedSwitch} 0 = 0; }} return 0;",
            script);
    }

    /// <summary>
    ///     A break would only leave the switch.
    /// </summary>
    [TestMethod]
    public void TestLoopExitWithinSwitch()
    {
        var script = new ScriptWriter();
        script.Label("loop");
        script.Emit(JumpIfNot, "end", True);
        script.Emit(Switch, 0, (byte)0, Zero);
        script.Emit(Case, "default", Zero);
        script.Emit(JumpIfNot, "endIf", True);
        script.Emit(Jump, "end");
        script.Label("endIf");
        script.Emit(Jump, "endSwitch");
        script.Label("default");
        script.Emit(Case, (byte)0xFF, (byte)0xFF);
        script.Label("endSwitch");
        script.Emit(Jump, "loop");
        script.Label("end");
        script.Emit(Return, Zero);

        string output = Regex.Replace(Decompile(script), @"\s+", " ");
        StringAssert.Contains(output, "goto J0x");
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

    /// <summary>
    ///     A goto to a condition, written by the developer, is no loop.
    /// </summary>
    [TestMethod]
    public void TestGotoToCondition()
    {
        var script = new ScriptWriter();
        script.Label("loop");
        script.Emit(JumpIfNot, "end", True);
        script.Emit(JumpIfNot, "end", True);
        script.Emit(Let, Zero, One);
        script.Emit(Jump, "loop");
        script.Label("end");
        script.Emit(Return, Zero);

        AssertDecompile("J0x00: if(true) { if(true) { 0 = 1; goto J0x00; } } return 0;", script);
    }

    [TestMethod]
    public void TestBreakOfInnerLoopAtEndOfFor()
    {
        int local = GetObjectIndex("localInt");

        var script = new ScriptWriter();
        script.Emit(Let, LocalVariable, local, Zero);
        script.Label("outer");
        script.Emit(JumpIfNot, "outerEnd", True);
        script.Label("inner");
        script.Emit(JumpIfNot, "innerEnd", True);
        script.Emit(JumpIfNot, "endIf", True);
        script.Emit(Jump, "innerEnd");
        script.Label("endIf");
        script.Emit(Let, Zero, One);
        script.Emit(Jump, "inner");
        script.Label("innerEnd");
        script.Emit(Let, LocalVariable, local, One);
        script.Emit(Jump, "outer");
        script.Label("outerEnd");
        script.Emit(Return, Zero);

        AssertDecompile(
            "for(localInt = 0; true; localInt = 1) { while(true) { if(true) { break; } 0 = 1; } } return 0;",
            script);
    }

    /// <summary>
    ///     A 'for' has no place for the label of a state on its condition.
    /// </summary>
    [TestMethod]
    public void TestStateLabelOnCondition()
    {
        int local = GetObjectIndex("localInt");

        var script = new ScriptWriter();
        script.Emit(Let, LocalVariable, local, Zero);
        script.Label("loop");
        script.Emit(JumpIfNot, "end", True);
        script.Emit(Let, Zero, One);
        script.Emit(Let, LocalVariable, local, One);
        script.Emit(Jump, "loop");
        script.Label("end");
        script.Emit(Return, Zero);
        script.Emit(LabelTable);
        EmitName(script, "localInt");
        script.Emit("loop", (byte)0, (byte)0);
        EmitName(script, "None");
        script.Emit((byte)0xFF, (byte)0xFF, (byte)0xFF, (byte)0xFF);

        AssertDecompile("localInt = 0; localInt: while(true) { 0 = 1; localInt = 1; } return 0;", script);
    }

    /// <summary>
    ///     A continue in a switch whose only break is in the default case.
    /// </summary>
    [TestMethod]
    public void TestContinueBeforeDefaultWithBreak()
    {
        var script = new ScriptWriter();
        script.Label("loop");
        script.Emit(JumpIfNot, "end", True);
        script.Emit(Switch, 0, (byte)0, Zero);
        script.Emit(Case, "default", Zero);
        script.Emit(Jump, "continue");
        script.Label("default");
        script.Emit(Case, (byte)0xFF, (byte)0xFF);
        script.Emit(Let, Zero, One);
        script.Emit(Jump, "endSwitch");
        script.Label("endSwitch");
        script.Emit(Let, One, Zero);
        script.Label("continue");
        script.Emit(Jump, "loop");
        script.Label("end");
        script.Emit(Return, Zero);

        AssertDecompile(
            "while(true) { switch(0) { case 0: continue; default: 0 = 1; break; } 1 = 0; } return 0;",
            script);
    }

    /// <summary>
    ///     A break within the loop would only leave the loop, not the switch around it.
    /// </summary>
    [TestMethod]
    public void TestGotoOutOfSwitchFromLoop()
    {
        var script = new ScriptWriter();
        script.Emit(Switch, 0, (byte)0, Zero);
        script.Emit(Case, "default", Zero);
        script.Label("loop");
        script.Emit(JumpIfNot, "loopEnd", True);
        script.Emit(Jump, "endSwitch");
        script.Emit(Jump, "loop");
        script.Label("loopEnd");
        script.Emit(Jump, "endSwitch");
        script.Label("default");
        script.Emit(Case, (byte)0xFF, (byte)0xFF);
        script.Emit(Let, Zero, One);
        script.Label("endSwitch");
        script.Emit(Return, Zero);

        AssertDecompile(
            "switch(0) { case 0: while(true) { goto J0x22; } break; default: 0 = 1; break; } J0x22: return 0;",
            script);
    }

    private static void EmitName(ScriptWriter script, string name)
    {
        using var package = PackageTestsUDK.GetScriptPackageLinker();
        int index = package.Names.FindIndex(n => n.Name == name);
        Assert.AreNotEqual(-1, index, name);
        foreach (byte b in BitConverter.GetBytes((long)index)) script.Emit(b);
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

    [TestMethod]
    public void TestElseIf()
    {
        var script = new ScriptWriter();
        script.Emit(JumpIfNot, "second", True);
        script.Emit(Let, Zero, One);
        script.Emit(Jump, "end");
        script.Label("second");
        script.Emit(JumpIfNot, "third", False);
        script.Emit(Let, One, Zero);
        script.Emit(Jump, "end");
        script.Label("third");
        script.Emit(JumpIfNot, "else", True);
        script.Emit(Let, Zero, Zero);
        script.Emit(Jump, "end");
        script.Label("else");
        script.Emit(Let, One, One);
        script.Label("end");
        script.Emit(Return, Zero);

        AssertDecompileWithoutComments(
            "if(true) { 0 = 1; } else if(false) { 1 = 0; } else if(true) { 0 = 0; } else { 1 = 1; } return 0;",
            script);
    }

    [TestMethod]
    public void TestElseWithStatementAfterIf()
    {
        var script = new ScriptWriter();
        script.Emit(JumpIfNot, "else", True);
        script.Emit(Let, Zero, One);
        script.Emit(Jump, "end");
        script.Label("else");
        script.Emit(JumpIfNot, "after", False);
        script.Emit(Let, One, Zero);
        script.Label("after");
        script.Emit(Let, One, One);
        script.Label("end");
        script.Emit(Return, Zero);

        AssertDecompileWithoutComments(
            "if(true) { 0 = 1; } else { if(false) { 1 = 0; } 1 = 1; } return 0;",
            script);
    }

    private static void AssertDecompileWithoutComments(string expected, ScriptWriter script)
    {
        bool suppressComments = UnrealConfig.SuppressComments;
        UnrealConfig.SuppressComments = true;
        try
        {
            AssertDecompile(expected, script);
        }
        finally
        {
            UnrealConfig.SuppressComments = suppressComments;
        }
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

    private static int GetObjectIndex(string name)
    {
        using var package = PackageTestsUDK.GetScriptPackageLinker();
        package.InitializePackage();
        return (int)package.FindObject<UIntProperty>(name);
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
