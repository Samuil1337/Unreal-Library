using System.Linq;
using Eliot.UELib.Test.Builds;
using UELib.Core;
using UELib.Flags;

namespace Eliot.UELib.Test;

[TestClass]
public class PropertyModifierTests
{
    /// <summary>
    ///     Some modifiers are only in the upper half of the 64-bit flags.
    /// </summary>
    [TestMethod]
    public void TestModifierInUpperHalf()
    {
        Assert.AreEqual("interp ", FormatFlags(PropertyFlag.Interp));
    }

    /// <summary>
    ///     Games such as Batman: Arkham City have moved the flags.
    /// </summary>
    [TestMethod]
    public void TestMovedEditInline()
    {
        const ulong moved = 1UL << 60, movedUse = 1UL << 61;
        Assert.AreEqual("editinline ", FormatFlags(PropertyFlag.EditInline, moved, movedUse));
        Assert.AreEqual("const ", FormatFlags(PropertyFlag.Const, moved, movedUse, (ulong)PropertyFlagsLO.EditInline));
    }

    /// <summary>
    ///     Only Rocksteady's games have this modifier.
    /// </summary>
    [TestMethod]
    public void TestAutoExpand()
    {
        using var package = PackageTestsUDK.GetScriptPackageLinker();
        package.InitializePackage();

        const ulong autoExpand = 1UL << 60;
        var flagsMap = package.Branch.EnumFlagsMap[typeof(PropertyFlag)];
        var property = package.Objects.OfType<UIntProperty>().First(p => p.ExportTable != null && p.Outer is UClass);
        property.Load();
        property.PropertyFlags = new UnrealFlags<PropertyFlag>(autoExpand, flagsMap);
        Assert.IsFalse(property.FormatFlags().Contains("autoexpand"));
        flagsMap[(int)PropertyFlag.AutoExpand] = autoExpand;
        Assert.AreEqual("autoexpand ", property.FormatFlags());
    }

    /// <summary>
    ///     The compiler copies most modifiers of an array to its inner property.
    /// </summary>
    [TestMethod]
    public void TestModifiersOfArray()
    {
        using var package = PackageTestsUDK.GetScriptPackageLinker();
        package.InitializePackage();

        var array = package.Objects.OfType<UArrayProperty>().First(p => p.ExportTable != null && p.Outer is UClass);
        array.Load();
        array.InnerProperty.Load();
        string type = array.InnerProperty.GetFriendlyType();
        array.PropertyFlags = Flags(PropertyFlag.Config);
        array.InnerProperty.PropertyFlags = Flags(PropertyFlag.Config);
        Assert.AreEqual($"array<{type}>", array.GetFriendlyType());
        array.InnerProperty.PropertyFlags = Flags(PropertyFlag.Config, PropertyFlag.Const);
        Assert.AreEqual($"array<const {type}>", array.GetFriendlyType());

        UnrealFlags<PropertyFlag> Flags(params PropertyFlag[] flags) =>
            new(package.Branch.EnumFlagsMap[typeof(PropertyFlag)], flags);
    }

    /// <summary>
    ///     The compiler adds modifiers to locals, where they aren't allowed.
    /// </summary>
    [TestMethod]
    public void TestModifiersOfLocal()
    {
        using var package = PackageTestsUDK.GetScriptPackageLinker();
        package.InitializePackage();

        var local = package.Objects.OfType<UProperty>().First(p => p.ExportTable != null && p.Outer is UFunction);
        local.PropertyFlags = new UnrealFlags<PropertyFlag>(
            package.Branch.EnumFlagsMap[typeof(PropertyFlag)], PropertyFlag.EditInline);
        Assert.AreEqual(string.Empty, local.FormatFlags());
    }

    private static string FormatFlags(PropertyFlag flag, ulong? editInline = null, ulong? editInlineUse = null, ulong net = 0)
    {
        using var package = PackageTestsUDK.GetScriptPackageLinker();
        package.InitializePackage();

        var flagsMap = package.Branch.EnumFlagsMap[typeof(PropertyFlag)];
        flagsMap[(int)PropertyFlag.EditInline] = editInline ?? flagsMap[(int)PropertyFlag.EditInline];
        flagsMap[(int)PropertyFlag.EditInlineUse] = editInlineUse ?? flagsMap[(int)PropertyFlag.EditInlineUse];
        if (net != 0)
            flagsMap[(int)PropertyFlag.Net] = net;

        var property = package.Objects.OfType<UIntProperty>().First(p => p.ExportTable != null && p.Outer is UClass);
        property.Load();
        property.PropertyFlags = new UnrealFlags<PropertyFlag>(flagsMap[(int)flag] | net, flagsMap);
        return property.FormatFlags();
    }
}
