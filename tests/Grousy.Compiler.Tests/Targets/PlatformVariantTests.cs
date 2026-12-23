using System.Text.Json.Nodes;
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
          "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/platform-1.json",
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
        // A package that does not read is no target either, which is E0794 in grousy.json.
        e = Assert.Single(e.All, x => x.Parts.Code != "E0794");
        Assert.EndsWith(PlatformFile.FileName, e.Pos.File);
        Assert.Equal(("E0946", "The parameter 'LINE_CYCLES' of the module 'vic20' is u8 (0 to 255), and 300 does not fit. Write a value that fits, or give the parameter another type in the module's header"),
            (e.Parts.Code, e.Description));
    }

    /// <summary>Every value that does not fit is reported, with a missing title: none stops the reading of the others.</summary>
    [Fact]
    public void Every_wrong_value_of_a_variant_is_reported()
    {
        var e = Assert.Throws<CompileError>(() => PlatformFile.Read(WritePackage(Package
            .Replace("\"title\": \"NTSC\", ", "").Replace("\"LINE_CYCLES\": 65, \"NTSC\": true", "\"LINE_CYCLES\": 300, \"NTSC\": 1"))));
        Assert.Equal(["E0945", "E0946", "E0946"], e.All.Select(x => x.Parts.Code));
    }

    /// <summary>
    /// Every variant gives its own title (decision 2026-12-21, question 249 (a)): the default variant, another, and one whose
    /// base has a title. A missing one is an error at the variant, and the schema refuses it too.
    /// </summary>
    [Theory]
    [InlineData("\"unexpanded\": { \"title\": \"5 KB\" }", "\"unexpanded\": { }", "unexpanded")]
    [InlineData("\"ntsc\": { \"title\": \"NTSC\", ", "\"ntsc\": { ", "ntsc")]
    [InlineData("\"title\": \"16 KB\", ", "", "16k")]
    public void Every_variant_gives_a_title(string find, string replace, string variant)
    {
        string valid = WithMemory("\"16k\": { \"title\": \"16 KB\", \"base\": \"8k\" }"), description = valid.Replace(find, replace);
        Assert.NotEqual(valid, description);
        PlatformFile.Read(WritePackage(valid));
        var e = Assert.Throws<CompileError>(() => PlatformFile.Read(WritePackage(description)));
        Assert.Equal(("E0945", $"The variant '{variant}' has no title."), (Assert.Single(e.All).Parts.Code, e.Parts.Problem));
        Assert.EndsWith(PlatformFile.FileName, e.Pos.File);
        Assert.StartsWith($"\"{variant}\"", description.ReplaceLineEndings("\n").Split('\n')[e.Pos.Line - 1][(e.Pos.Column - 1)..]);

        var schema = new JsonSchema(JsonNode.Parse(File.ReadAllText(Path.Combine(ProjectSchemaTests.Root(), "schema", "platform-1.json")))!.AsObject());
        Assert.True(schema.Accepts(JsonNode.Parse(valid)));
        Assert.False(schema.Accepts(JsonNode.Parse(description)));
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
    [InlineData("\"pal\": { \"title\": \"PAL\" }", "\"pal\": { \"title\": \"PAL\" }, \"pal8k\": { \"title\": \"PAL\", \"memory\": { \"program\": [ \"$1201..=$1DFF\" ] }, \"load\": \"$1201\" }", "E0897")]
    [InlineData("\"vic20\": { \"LINE_CYCLES\"", "\"vic21\": { \"LINE_CYCLES\"", "E0898")]
    [InlineData("\"LINE_CYCLES\": 65", "\"LINE_RATE\": 65", "E0899")]
    [InlineData("\"LINE_CYCLES\": 65", "\"LINE_CYCLES\": \"65\"", "E0900")]
    [InlineData("\"pal\": { \"title\": \"PAL\" }", "\"pal\": { \"title\": \"PAL\" }, \"8k\": { \"title\": \"PAL\" }", "E0903")]
    [InlineData("\"8k\": { \"title\": \"8 KB expansion\", \"load\": \"$1201\",", "\"8k\": { \"title\": \"8 KB expansion\", \"load\": \"$1301\",", "E0844")]
    public void Each_error_of_the_packages_variants_has_its_code(string find, string replace, string code)
    {
        Assert.Contains(find, Package);
        var e = Assert.Throws<CompileError>(() => PlatformFile.Read(WritePackage(Package.Replace(find, replace))));
        Assert.Equal(code, e.Parts.Code);
        Assert.EndsWith(PlatformFile.FileName, e.Pos.File);
    }

    /// <summary>The package with more variants in the group "memory", and <paramref name="run"/> as 8k's run section.</summary>
    private static string WithMemory(string more, string? eightK = null) => Package.Replace(
        "\"8k\": { \"title\": \"8 KB expansion\", \"load\": \"$1201\", \"memory\": { \"program\": [ \"$1201..=$3DFF\" ] } }",
        (eightK ?? "\"8k\": { \"title\": \"8 KB expansion\", \"load\": \"$1201\", \"memory\": { \"program\": [ \"$1201..=$3DFF\" ] } }") + ", " + more);

    /// <summary>
    /// A variant's <c>base</c> (decision 2026-12-20, question 247 (f)): it starts from that variant's changes and gives only what
    /// differs, through a chain, wherever the file gives the base.
    /// </summary>
    [Fact]
    public void A_variant_starts_from_its_bases_changes()
    {
        string description = WithMemory("""
            "24k": { "base": "16k", "title": "24 KB", "memory": { "program": [ "$1201..=$7FFF" ] }, "parameters": { "vic20": { "PAGES": 24 } } },
            "16k": { "base": "8k", "title": "16 KB", "memory": { "program": [ "$1201..=$5FFF" ] }, "run": { "idle": { "$C5": "$41" } } }
            """, """
            "8k": {
              "title": "8 KB expansion", "load": "$1201",
              "memory": { "program": [ "$1201..=$3DFF" ], "volatile": [ "$9000..=$9FFF" ] },
              "parameters": { "vic20": { "SCREEN": 4096, "PAGES": 8 } },
              "run": { "start": { "$D6": "$07" }, "idle": { "$C5": "$40" } }
            }
            """);
        var platform = PlatformFile.Read(WritePackage(description, "module vic20(LINE_CYCLES: u8 = 71, NTSC: bool = false, SCREEN: u16 = $1E00, PAGES: u8 = 4)\n"));
        string Facts(string variant)
        {
            var p = platform.WithVariants([variant]);
            var set = p.Parameters["vic20"];
            return $"{p.LoadAddress:X4} {p.RamEnd:X4} {p.VolatileAreas.Length} {set["SCREEN"].Value} {set["PAGES"].Value} {p.Run.Start.Count} {p.Run.Idle.Single().Bytes.Single():X2}";
        }
        Assert.Equal("1201 3DFF 1 4096 8 1 40", Facts("8k"));
        Assert.Equal("1201 5FFF 1 4096 8 1 41", Facts("16k"));
        Assert.Equal("1201 7FFF 1 4096 24 1 41", Facts("24k"));
        // The title says what the variant is, so each gives its own.
        Assert.Equal(["5 KB", "8 KB expansion", "24 KB", "16 KB"], platform.Variants[0].Variants.Select(v => v.Title));
        Assert.Equal(["24k"], platform.WithVariants(["24k"]).ChosenVariants);
    }

    /// <summary>Each error of a variant's <c>base</c>, at the <c>base</c> or the variant that is wrong.</summary>
    [Theory]
    [InlineData("\"16k\": { \"title\": \"16 KB\", \"base\": \"12k\" }", "E0941", "The variant '16k' has the base '12k', and the group 'memory' has no variant '12k'. Use one of: 'unexpanded' or '8k'")]
    [InlineData("\"16k\": { \"title\": \"16 KB\", \"base\": \"ntsc\" }", "E0942", "The variant '16k' of the group 'memory' has the base 'ntsc', a variant of the group 'video'. Name a variant of the group 'memory', or remove \"base\"")]
    [InlineData("\"16k\": { \"title\": \"16 KB\", \"base\": \"16k\" }", "E0943", "The variant '16k' has itself as its base. Name another variant of the group, or remove \"base\"")]
    [InlineData("\"16k\": { \"title\": \"16 KB\", \"base\": \"24k\" }, \"24k\": { \"title\": \"24 KB\", \"base\": \"32k\" }, \"32k\": { \"title\": \"32 KB\", \"base\": \"16k\" }", "E0943", "The bases of the variant '16k' lead back to it: '16k', '24k', '32k', '16k'. Remove \"base\" from one of them")]
    [InlineData("\"16k\": { \"title\": \"16 KB\", \"base\": 8 }", "E0846", "")]
    public void Each_error_of_a_variants_base_has_its_code(string more, string code, string message)
    {
        var e = Assert.Throws<CompileError>(() => PlatformFile.Read(WritePackage(WithMemory(more))));
        Assert.Equal(code, e.Parts.Code);
        Assert.Single(e.All);
        if (message != "") Assert.Equal(message, e.Description);
        Assert.EndsWith(PlatformFile.FileName, e.Pos.File);
    }

    [Fact]
    public void A_groups_first_variant_has_no_base()
    {
        var e = Assert.Throws<CompileError>(() => PlatformFile.Read(WritePackage(Package.Replace("\"unexpanded\": { \"title\": \"5 KB\" }", "\"unexpanded\": { \"title\": \"5 KB\", \"base\": \"8k\" }"))));
        Assert.Equal(("E0896", "'unexpanded' is the group 'memory''s first variant, the default variant, which is the description as written and changes nothing. Remove its fields but 'title', or put a variant with no changes first"),
            (e.Parts.Code, e.Description));
    }

    /// <summary>
    /// Two groups may not change the same field, checked on the resolved variants: what a variant takes from its base counts too.
    /// A change that conflicts is reported once, and not again for each variant that takes it.
    /// </summary>
    [Fact]
    public void A_field_a_base_changes_conflicts_with_another_groups()
    {
        // 8k changes load, and so does ntsc; 16k has 8k's change, and a parameter of its own that ntsc sets.
        string description = WithMemory("\"16k\": { \"title\": \"16 KB\", \"base\": \"8k\", \"parameters\": { \"vic20\": { \"NTSC\": false } } }")
            .Replace("\"title\": \"NTSC\",", "\"title\": \"NTSC\", \"load\": \"$1001\",");
        var e = Assert.Throws<CompileError>(() => PlatformFile.Read(WritePackage(description)));
        Assert.Equal(["The variants '8k' and 'ntsc' both change 'load'", "The variants '16k' and 'ntsc' both change 'parameters.vic20.NTSC'"],
            e.All.Where(x => x.Parts.Code == "E0897").Select(x => x.Description.Split(',')[0]));
    }

    /// <summary>
    /// A board's option sets the parameters of a parent's module and of a parent's startup file (decision 2026-12-20, question
    /// 248 (g)), and a parameter the parent's module takes from its own default stays when nothing sets it.
    /// </summary>
    [Fact]
    public void A_boards_option_sets_the_parameters_of_a_parents_files()
    {
        string parent = WritePackage();
        File.WriteAllText(Path.Combine(parent, "start.grousy"), "module start(SPEED: u8 = 1)\nasm fn reset() {\n    ldx #SPEED\n    jmp build.setup\n}\n");
        string child = Directory.CreateDirectory(Path.Combine(_dir.FullName, "box")).FullName;
        File.WriteAllText(Path.Combine(child, PlatformFile.FileName), """
            {
              "name": "box", "title": "Box", "description": "A made-up machine", "cpu": "nmos6502", "load": "$8000", "extends": "vic20",
              "memory": { "ram": [ "$0200..=$07FF" ], "zeropage": [ "$02..=$8F" ] },
              "startup": "start.grousy", "labels": "vice",
              "boards": { "rom": { "rom": [ "$8000..=$9FFF" ], "file": { "writer": "raw", "extension": ".bin" }, "options": { "speed": {
                "slow": { }, "fast": { "parameters": { "vic20": { "LINE_CYCLES": 60 }, "start": { "SPEED": 9 } } } } } } }
            }
            """);
        var platform = PlatformFile.Read(child);
        var catalog = PlatformCatalog.BuiltIn.WithProject([PlatformFile.Read(parent), platform]);
        Assert.Null(catalog.ErrorOf("box"));
        string main = Path.Combine(_dir.FullName, "main.grousy");
        const string source = "import vic20\ndata d: [u8; 2] = [vic20.LINE_CYCLES, vic20.NTSC as u8]\nfn main() { }\n";
        foreach (var (option, cycles, speed) in new[] { ("slow", 71, 1), ("fast", 60, 9) })
        {
            var build = Projects.Project.ForSource(platform, $$"""{ "cartridge": { "board": "rom", "options": [ "{{option}}" ] } }""", main);
            var r = GrousyCompiler.Compile(source, new() { Platform = platform, Platforms = catalog, SourcePath = main, Build = build });
            Assert.Equal((cycles, 0), (Facts(r).Cycles, Facts(r).Ntsc));
            Assert.Equal([0xA2, (byte)speed], r.Image[(r.Symbols["start.reset"] - 0x8000)..][..2]);
        }
    }
}
