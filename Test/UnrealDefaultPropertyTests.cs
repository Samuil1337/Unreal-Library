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

            // struct sStruct2 { var byte Byte; } extended with three more bytes.
            var immutableStruct = package.FindObject<UScriptStruct>("sStruct2");
            immutableStruct.Load();
            immutableStruct.StructFlags = new UnrealFlags<StructFlag>(
                package.Branch.EnumFlagsMap[typeof(StructFlag)], StructFlag.Immutable);
            var field = immutableStruct.EnumerateFields().Single();
            field.Load();
            foreach (string name in new[] { "G", "R", "A" })
            {
                field = field.NextField = new UByteProperty
                {
                    Name = new UName(name),
                    PropertyFlags = ((UProperty)field).PropertyFlags
                };
            }

            UnrealConfig.ExternalStructs = new Dictionary<string, UStruct> { ["Core.Object.Color"] = immutableStruct };
            AssertPropertyTagFormat(AssertDefaultPropertiesClass(package), "Color", "(Byte=20,G=40,R=80,A=160)");
        }
        finally
        {
            UnrealConfig.ExternalStructs = null;
            File.Delete(tempPath);
        }
    }
}
