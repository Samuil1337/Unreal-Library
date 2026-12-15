using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Eliot.UELib.Test.Builds;
using UELib;
using UELib.Core;
using UELib.Flags;
using static Eliot.UELib.Test.UnrealPackageTests;

namespace Eliot.UELib.Test;

[TestClass]
public class UnrealDefaultPropertyTests
{
    /// <summary>
    ///     The test package imports "Core.Object.Color", so register another struct in its place.
    /// </summary>
    [TestMethod]
    public void TestImportedImmutableStruct()
    {
        string packagePath;
        byte[] source, replacement;
        using (var sourcePackage = PackageTestsUDK.GetScriptPackageLinker())
        {
            byte[] GetName(string name) => BitConverter.GetBytes((long)sourcePackage.Names.FindIndex(n => n.Name == name));
            byte[] GetTag(string structName) =>
            [
                ..GetName("Color"), ..GetName("StructProperty"),
                ..BitConverter.GetBytes(4), ..BitConverter.GetBytes(0),
                ..GetName(structName)
            ];

            packagePath = sourcePackage.FullPackageName;
            source = GetTag("Color");
            // Any name that isn't of a hardcoded struct
            replacement = GetTag("StructProperty");
        }

        byte[] data = File.ReadAllBytes(packagePath);
        int tagPosition = data.AsSpan().IndexOf(source);
        Assert.AreNotEqual(-1, tagPosition);
        replacement.CopyTo(data, tagPosition);

        string tempPath = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(tempPath, data);
            using var package = UnrealLoader.LoadPackage(tempPath);
            package.InitializePackage();

            // struct sStruct2 { var byte Byte; } with another byte, and a super with two bytes.
            var immutableStruct = package.FindObject<UScriptStruct>("sStruct2");
            immutableStruct.Load();
            immutableStruct.StructFlags = new UnrealFlags<StructFlag>(
                package.Branch.EnumFlagsMap[typeof(StructFlag)], StructFlag.Immutable);
            var field = immutableStruct.EnumerateFields().Single();
            field.Load();
            field.NextField = CreateByte("G", PropertyFlag.Transient);
            var superField = CreateByte("R");
            superField.NextField = CreateByte("A");
            immutableStruct.Super = new TestStruct(superField);

            UByteProperty CreateByte(string name, params PropertyFlag[] flags) => new()
            {
                Name = new UName(name),
                PropertyFlags = new UnrealFlags<PropertyFlag>(package.Branch.EnumFlagsMap[typeof(PropertyFlag)], flags)
            };

            UnrealConfig.ExternalStructs = new Dictionary<string, UStruct> { ["Core.Object.Color"] = immutableStruct };
            var defaults = AssertDefaultPropertiesClass(package);
            AssertPropertyTagFormat(defaults, "Color", "(Byte=20,G=40,R=80,A=160)");

            // Any other object doesn't store its transient properties.
            defaults.ObjectFlags = new UnrealFlags<ObjectFlag>(package.Branch.EnumFlagsMap[typeof(ObjectFlag)]);
            AssertPropertyTagFormat(defaults, "Color", "(Byte=20,R=40,A=80)");
        }
        finally
        {
            UnrealConfig.ExternalStructs = null;
            File.Delete(tempPath);
        }
    }

    private class TestStruct : UScriptStruct
    {
        public TestStruct(UField children) => Children = children;
    }
}
