using Grousy.Compiler.Syntax;
using Grousy.Compiler.Projects;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Platform variants (decision 2026-12-15, "platform variants"; spec 12.4; P1 item 13): groups in platform.json, a build's
/// <c>variants</c>, a variant's fields replacing the description's (memory member by member), and the module parameters a
/// variant sets, which programs read as constants and cannot set in their own imports.
/// </summary>
public sealed class PlatformVariantTests : TempFolderTest
{
    /// <summary>A VIC-20-like package: its memory expansion and its video standard as two groups of variants.</summary>
    private const string Package = """
        {
          "$schema": "https://grousy.dev/schema/platform-1.json",
          "name": "vic20", "title": "VIC-20", "description": "Commodore VIC-20", "cpu": "nmos6502", "load": "$1001",
          "memory": { "program": [ "$1001..=$1DFF" ], "zeropage": [ "$02..=$8F" ] },
          "file": { "writer": "prg", "extension": ".prg" }, "labels": "vice",
          "variants": {
            "memory": {
              "unexpanded": { "title": "5 KB" },
              "8k": { "title": "8 KB expansion", "load": "$1201", "memory": { "program": [ "$1201..=$3DFF" ] } }
            },
            "video": {
              "pal": { "title": "PAL" },
              "ntsc": { "title": "NTSC", "parameters": { "vic20": { "LINE_CYCLES": 65, "NTSC": true } } }
            }
          }
        }
        """;

    private const string Module = "module vic20(LINE_CYCLES: u8 = 71, NTSC: bool = false)\n";

    /// <summary>Writes the package (with <paramref name="description"/> in place of <see cref="Package"/>) and its module.</summary>
    private string WritePackage(string description = Package, string module = Module)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.FullName, "vic20"));
        File.WriteAllText(Path.Combine(dir.FullName, PlatformFile.FileName), description);
        File.WriteAllText(Path.Combine(dir.FullName, "vic20.grousy"), module);
        return dir.FullName;
    }

    /// <summary>A project with the package and <paramref name="builds"/>, read; its main file reads the parameters into data.</summary>
    private Project Project(string builds, string main = "import vic20\ndata d: [u8; 2] = [vic20.LINE_CYCLES, vic20.NTSC as u8]\nfn main() { }\n")
    {
        WritePackage();
        File.WriteAllText(Path.Combine(_dir.FullName, "main.grousy"), main);
        string path = Path.Combine(_dir.FullName, "grousy.json");
        File.WriteAllText(path, $$"""{ "platforms": [ "vic20" ], "target": "vic20", "main": "main.grousy", "builds": {{builds}} }""");
        return Projects.Project.Read(path);
    }

    private static CompileResult Compile(ProjectBuild build) =>
        GrousyCompiler.Compile(File.ReadAllText(build.Main), new() { SourcePath = build.Main, Build = build });

    /// <summary>The two bytes of <c>d</c> and its address.</summary>
    private static (int Address, int Cycles, int Ntsc) Facts(CompileResult r)
    {
        int at = r.Symbols["d"];
        return (at, r.Image[at - r.LoadAddress], r.Image[at - r.LoadAddress + 1]);
    }

    [Fact]
    public void Two_builds_of_different_variants_differ_in_their_map_and_in_a_parameter_the_program_reads()
    {
        var project = Project("""{ "base": { }, "big": { "variants": [ "8k", "ntsc" ] }, "pal8k": { "variants": [ "8k" ] } }""");
        var builds = project.Builds.ToDictionary(b => b.Name);
        var plain = Compile(builds["base"]);
        var big = Compile(builds["big"]);
        var pal8k = Compile(builds["pal8k"]);
        Assert.Equal((0x1001, 0x1201, 0x1201), (plain.LoadAddress, big.LoadAddress, pal8k.LoadAddress));
        Assert.InRange(Facts(plain).Address, 0x1001, 0x1DFF);
        Assert.InRange(Facts(big).Address, 0x1201, 0x3DFF);
        Assert.Equal((71, 0), (Facts(plain).Cycles, Facts(plain).Ntsc));
        Assert.Equal((65, 1), (Facts(big).Cycles, Facts(big).Ntsc));
        Assert.Equal((71, 0), (Facts(pal8k).Cycles, Facts(pal8k).Ntsc));
        Assert.Equal(["8k", "ntsc"], builds["big"].Platform.ChosenVariants);
        Assert.Empty(builds["base"].Platform.ChosenVariants);
    }

    [Fact]
    public void The_tops_variants_are_the_default_for_every_build()
    {
        string path = Path.Combine(_dir.FullName, "grousy.json");
        Project("""{ "a": { } }""");
        File.WriteAllText(path, """{ "platforms": [ "vic20" ], "target": "vic20", "main": "main.grousy", "variants": [ "ntsc" ], "builds": { "a": { }, "b": { "variants": [ ] } } }""");
        var builds = Projects.Project.Read(path).Builds.ToDictionary(b => b.Name);
        Assert.Equal(65, Facts(Compile(builds["a"])).Cycles);
        Assert.Equal(71, Facts(Compile(builds["b"])).Cycles);
    }

    [Fact]
    public void The_package_lists_its_variants_by_group()
    {
        var platform = PlatformFile.Read(WritePackage());
        Assert.Equal("memory: unexpanded (5 KB), 8k (8 KB expansion); video: pal (PAL), ntsc (NTSC)",
            string.Join("; ", platform.Variants.Select(g => $"{g.Name}: " + string.Join(", ", g.Variants.Select(v => $"{v.Name} ({v.Title})")))));
    }

    /// <summary>A program's own import cannot set a parameter the build's variant sets; it can set it when the variant does not.</summary>
    [Fact]
    public void An_import_cannot_set_a_parameter_the_variant_sets()
    {
        const string main = "import vic20(LINE_CYCLES = 60)\ndata d: [u8; 2] = [vic20.LINE_CYCLES, 0]\nfn main() { }\n";
        var builds = Project("""{ "pal": { }, "ntsc": { "variants": [ "ntsc" ] } }""", main).Builds.ToDictionary(b => b.Name);
        Assert.Equal(60, Facts(Compile(builds["pal"])).Cycles);
        var e = Assert.Throws<CompileError>(() => Compile(builds["ntsc"]));
        Assert.Equal(("E0901", "'vic20.LINE_CYCLES' is set by the build's variant 'ntsc', so an import cannot set it. Remove the argument, or name another variant in the build's \"variants\""),
            (e.Parts.Code, e.Description));
    }

    /// <summary>A variant's value that does not fit the parameter's type is an error at its place in platform.json.</summary>
    [Fact]
    public void A_parameter_value_is_checked_against_its_type_where_the_package_gives_it()
    {
        WritePackage(Package.Replace("\"LINE_CYCLES\": 65", "\"LINE_CYCLES\": 300"));
        File.WriteAllText(Path.Combine(_dir.FullName, "main.grousy"), "import vic20\ndata d: [u8; 2] = [vic20.LINE_CYCLES, 0]\nfn main() { }\n");
        string path = Path.Combine(_dir.FullName, "grousy.json");
        File.WriteAllText(path, """{ "platforms": [ "vic20" ], "target": "vic20", "main": "main.grousy", "builds": { "a": { "variants": [ "ntsc" ] } } }""");
        var e = Assert.Throws<CompileError>(() => Compile(Projects.Project.Read(path).Builds[0]));
        Assert.EndsWith(PlatformFile.FileName, e.Pos.File);
    }

    /// <summary>Each error of a build's variants, at its place in the project file.</summary>
    [Theory]
    [InlineData("""{ "a": { "variants": [ "16k" ] } }""", "E0800", "The VIC-20 has no variant '16k'. Use one of: unexpanded, 8k, pal, ntsc")]
    [InlineData("""{ "a": { "variants": [ "pal", "ntsc" ] } }""", "E0902", "The variants 'pal' and 'ntsc' are both of the group 'video', and a build names one variant of each group. Remove 'ntsc' or 'pal'")]
    [InlineData("""{ "a": { "variants": "ntsc" } }""", "E0904", "")]
    public void Each_error_of_a_builds_variants_has_its_code(string builds, string code, string message)
    {
        var e = Assert.Throws<CompileError>(() => Project(builds));
        Assert.Equal(code, e.Parts.Code);
        if (message != "") Assert.Equal(message, e.Description);
        Assert.EndsWith("grousy.json", e.Pos.File);
    }

    [Fact]
    public void A_platform_without_variants_takes_none()
    {
        string path = Path.Combine(_dir.FullName, "grousy.json");
        File.WriteAllText(Path.Combine(_dir.FullName, "main.grousy"), "fn main() { }\n");
        File.WriteAllText(path, """{ "builds": { "a": { "target": "c64", "main": "main.grousy", "variants": [ "ntsc" ] } } }""");
        var e = Assert.Throws<CompileError>(() => Projects.Project.Read(path));
        Assert.Equal(("E0905", "The C64 has no variants, so a build names none. Remove \"variants\""), (e.Parts.Code, e.Description));
    }

    /// <summary>Each error of platform.json's variants, found when the package is read.</summary>
    [Theory]
    [InlineData("\"8k\": { \"title\": \"8 KB expansion\", \"load\"", "\"8k\": { \"title\": \"8 KB expansion\", \"name\": \"x\", \"load\"", "E0895")]
    [InlineData("\"8k\": { \"title\": \"8 KB expansion\", \"load\"", "\"8k\": { \"title\": \"8 KB expansion\", \"colour\": 1, \"load\"", "E0895")]
    [InlineData("\"unexpanded\": { \"title\": \"5 KB\" }", "\"unexpanded\": { \"title\": \"5 KB\", \"load\": \"$1001\" }", "E0896")]
    [InlineData("\"pal\": { \"title\": \"PAL\" }", "\"pal\": { \"title\": \"PAL\" }, \"pal8k\": { \"memory\": { \"program\": [ \"$1201..=$1DFF\" ] }, \"load\": \"$1201\" }", "E0897")]
    [InlineData("\"vic20\": { \"LINE_CYCLES\"", "\"vic21\": { \"LINE_CYCLES\"", "E0898")]
    [InlineData("\"LINE_CYCLES\": 65", "\"LINE_RATE\": 65", "E0899")]
    [InlineData("\"LINE_CYCLES\": 65", "\"LINE_CYCLES\": \"65\"", "E0900")]
    [InlineData("\"pal\": { \"title\": \"PAL\" }", "\"pal\": { \"title\": \"PAL\" }, \"8k\": { }", "E0903")]
    [InlineData("\"8k\": { \"title\": \"8 KB expansion\", \"load\": \"$1201\",", "\"8k\": { \"title\": \"8 KB expansion\", \"load\": \"$1301\",", "E0844")]
    public void Each_error_of_the_packages_variants_has_its_code(string find, string replace, string code)
    {
        Assert.Contains(find, Package);
        var e = Assert.Throws<CompileError>(() => PlatformFile.Read(WritePackage(Package.Replace(find, replace))));
        Assert.Equal(code, e.Parts.Code);
        Assert.EndsWith(PlatformFile.FileName, e.Pos.File);
    }
}
