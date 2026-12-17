using System;
using System.IO;
using System.Linq;
using Eliot.UELib.Test.Builds;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UELib;
using static Eliot.UELib.Test.UnrealPackageTests;

namespace Eliot.UELib.Test;

[TestClass]
[DoNotParallelize] // UDecompilingState is static.
public class StaticArrayIndexTests
{
    /// <summary>Turns the tags of "IntFixedArray" into references to objects of the same container.</summary>
    [DataTestMethod]
    [DataRow(0, 1, true, "IntFixedArray[0]=Default__Test", "IntFixedArray[1]=Default__ExprTokens")]
    [DataRow(1, 2, true, "IntFixedArray[1]=Default__Test", "IntFixedArray[2]=Default__ExprTokens")]
    [DataRow(0, 2, true, "IntFixedArray[0]=Default__Test", "IntFixedArray[2]=Default__ExprTokens")]
    [DataRow(0, 1, false, "IntFixedArray[0]=1", "IntFixedArray[1]=2")]
    public void TestInlinedItems(int firstIndex, int secondIndex, bool inline, string first, string second)
    {
        string packagePath;
        byte[] data;
        string[] objects = ["Default__Test", "Default__ExprTokens"];
        using (var source = PackageTestsUDK.GetScriptPackageLinker())
        {
            packagePath = source.FullPackageName;
            data = File.ReadAllBytes(packagePath);
            byte[] GetName(string name) => BitConverter.GetBytes((long)source.Names.FindIndex(n => n.Name == name));
            int[] indexes = [firstIndex, secondIndex];
            for (int i = 0; i < 2; ++i)
            {
                byte[] tag =
                [
                    ..GetName("IntFixedArray"), ..GetName("IntProperty"),
                    ..BitConverter.GetBytes(4), ..BitConverter.GetBytes(i)
                ];
                int position = data.AsSpan().IndexOf(tag);
                Assert.AreNotEqual(-1, position);
                BitConverter.GetBytes(indexes[i]).CopyTo(data, position + 20);
                if (!inline) continue;
                GetName("ObjectProperty").CopyTo(data, position + 8);
                int export = source.Exports.FindIndex(e => e.ObjectName == objects[i]);
                Assert.AreNotEqual(-1, export, objects[i]);
                BitConverter.GetBytes(export + 1).CopyTo(data, position + 24);
            }
        }

        string tempPath = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(tempPath, data);
            using var package = UnrealLoader.LoadPackage(tempPath);
            package.InitializePackage();
            var defaults = AssertDefaultPropertiesClass(package);
            foreach (string name in objects) package.Objects.Single(o => o.Name == name).Outer = defaults;

            string text = defaults.Decompile();
            Console.WriteLine(text);
            string[] lines = text.Split("\r\n").Select(l => l.Trim()).ToArray();
            CollectionAssert.Contains(lines, first);
            CollectionAssert.Contains(lines, second);
            if (inline) CollectionAssert.Contains(lines, "// Reference: " + package.Objects.Single(o => o.Name == objects[0]).GetReferencePath());
        }
        finally
        {
            File.Delete(tempPath);
        }
    }
}
