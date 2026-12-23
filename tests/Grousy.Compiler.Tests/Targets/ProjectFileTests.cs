using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The project file, <c>grousy.json</c> (spec 12.4; decision 2026-12-14, "Project files"): its fields, the build's
/// <c>memory</c> object (8.4) and <c>cartridge</c>, each error at its line and column in the project file, and
/// compiles that use a build's target and map.
/// Spec 12.4 (project files).
/// </summary>
[Trait("EveryOs", "true")]
public sealed class ProjectFileTests : TempFolderTest
{
    private const string Body = "var out: u8\nfn main() { out = 1 }\n";

    /// <summary>Writes the project file and <c>main.grousy</c> (<see cref="Body"/>) into the test's folder and reads it.</summary>
    private Project Read(string json, string main = Body)
    {
        File.WriteAllText(Path.Combine(_dir.FullName, "main.grousy"), main);
        string path = Path.Combine(_dir.FullName, Project.FileName);
        File.WriteAllText(path, json);
        return Project.Read(path);
    }

    /// <summary>The first error the project file gives, checked whole, and every error's text.</summary>
    private List<string> Error(string json, int line, int column, string message)
    {
        var e = Assert.Throws<CompileError>(() => Read(json));
        Expect.Message(e, line, column, message);
        Assert.Equal(Path.Combine(_dir.FullName, Project.FileName), e.Pos.File);
        return e.All.Select(x => x.Description).ToList();
    }

    /// <summary>Compiles the project's build <paramref name="name"/> (the default with none), as the command line does.</summary>
    private CompileResult Build(Project project, string? name = null)
    {
        var build = name is null ? project.Default! : project.Builds.Single(b => b.Name == name);
        return GrousyCompiler.Compile(File.ReadAllText(build.Main), new() { SourcePath = build.Main, Build = build });
    }

    // ---------- The fields ----------

    [Fact]
    public void Every_field_is_read()
    {
        var project = Read("""
            {
              // The project's comment.
              "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/project-1.json",
              "description": "A test program",
              "default": "atari",
              "warnings": "off",
              "builds": {
                "c64": { "target": "c64", "main": "main.grousy", /* a comment */ "memory": { "reserved": [ "$2000..=$3FFF" ] } },
                "atari": { "target": "atari", "main": "main.grousy", "output": "main_atari", "warnings": "errors",
                           "description": "For the Atari 800" }
              }
            }
            """);
        Assert.Equal("A test program", project.Description);
        Assert.Equal(["c64", "atari"], project.Builds.Select(b => b.Name));
        Assert.Equal("atari", project.Default!.Name);
        var (c64, atari) = (project.Builds[0], project.Builds[1]);
        Assert.Same(Targets.C64, c64.Platform);
        Assert.Same(Targets.Atari, atari.Platform);
        Assert.Equal(Path.Combine(_dir.FullName, "main.grousy"), c64.Main);
        Assert.Equal(WarningMode.Off, project.WarningsOf(c64));
        Assert.Equal(WarningMode.AsErrors, project.WarningsOf(atari));
        Assert.Equal("For the Atari 800", atari.Description);
        Assert.Null(c64.Description);
        Assert.Equal(Path.Combine(_dir.FullName, "build", "c64", "main"), c64.OutputBase);
        Assert.Equal(Path.Combine(_dir.FullName, "build", "atari", "main_atari"), atari.OutputBase);
        Assert.Null(atari.Memory);
        var line = Assert.Single(c64.Memory!.Lines);
        Assert.Equal((MemoryKind.Reserved, 8, 96), (line.Kind, line.Pos.Line, line.Pos.Column));
    }

    [Fact]
    public void Without_default_one_build_is_the_default_and_two_have_none()
    {
        Assert.Equal("only", Read("""{ "builds": { "only": { "target": "c64", "main": "main.grousy" } } }""").Default!.Name);
        Assert.Null(Read("""
            { "builds": { "a": { "target": "c64", "main": "main.grousy" },
                          "b": { "target": "atari", "main": "main.grousy", "output": "b" } } }
            """).Default);
    }

    [Fact]
    public void Without_warnings_they_are_reported()
    {
        var project = Read("""{ "builds": { "a": { "target": "c64", "main": "main.grousy" } } }""");
        Assert.Equal(WarningMode.Report, project.WarningsOf(project.Builds[0]));
    }

    [Fact]
    public void A_main_file_is_relative_to_the_project_file()
    {
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "src", "nes"));
        File.WriteAllText(Path.Combine(_dir.FullName, "src", "nes", "main.grousy"), Body);
        var project = Read("""{ "builds": { "nes": { "target": "nes", "main": "src/nes/main.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }""");
        Assert.Equal(Path.Combine(_dir.FullName, "src", "nes", "main.grousy"), project.Builds[0].Main);
        Assert.Equal(Path.Combine(_dir.FullName, "build", "nes", "main"), project.Builds[0].OutputBase);
    }

    // ---------- Errors in the file ----------

    [Fact]
    public void Json_that_does_not_parse_is_an_error_at_its_place() =>
        Error("{\n  \"builds\": {\n    \"a\" { }\n  }\n}", 3, 9, "grousy.json is not valid JSON: '{' is invalid after a property name. Expected a ':'. Check the JSON at this place: a missing comma, colon, quote or bracket");

    [Theory]
    [InlineData("{\n  \"builds\": { \"a\": { \"target\": \"c64\", \"main\": \"main.grousy\", } }\n}", 2, 60)]
    [InlineData("{ \"builds\": { \"a\": { \"target\": \"c64\", \"main\": \"main.grousy\", \"memory\": { \"reserved\": [ \"$2000..=$2FFF\", ] } } } }", 1, 103)]
    public void A_trailing_comma_is_an_error_that_says_to_remove_it(string json, int line, int column)
    {
        var e = Assert.Throws<CompileError>(() => Read(json));
        Expect.Message(e, line, column, "grousy.json has a comma after its last field or item, and JSON allows none there. Remove the comma");
        Assert.Equal("E0823", e.Parts.Code);
    }

    [Fact]
    public void Errors_name_the_project_file_as_its_path_is_given()
    {
        File.WriteAllText(Path.Combine(_dir.FullName, Project.FileName), "{ \"builds\": 1 }");
        string given = Path.GetRelativePath(Environment.CurrentDirectory, Path.Combine(_dir.FullName, Project.FileName));
        var e = Assert.Throws<CompileError>(() => Project.Read(given));
        Assert.Equal(given, e.Pos.File);
    }

    [Fact]
    public void An_empty_file_is_an_error() =>
        Error("", 1, 1, "grousy.json is empty. Write an object with 'builds'");

    [Fact]
    public void An_unknown_field_is_an_error_that_names_it()
    {
        var all = Error("""
            {
              "build": { },
              "builds": { "a": { "target": "c64", "main": "main.grousy", "mian": "x" } }
            }
            """, 2, 3, "A project file has no field 'build'. Use '$schema', 'description', 'default', 'platforms', 'target', 'main', 'variants', 'output', 'warnings' or 'builds'");
        Assert.Contains("A build has no field 'mian'. Use 'target', 'main', 'variants', 'memory', 'cartridge', 'startup', 'output', 'warnings' or 'description'", all);
    }

    [Fact]
    public void A_field_given_twice_is_an_error() =>
        Error("""{ "builds": { }, "builds": { } }""", 1, 18, "The field 'builds' is given twice in this object. Remove one of them");

    [Fact]
    public void A_schema_of_another_version_is_an_error_that_names_both() =>
        Error("""{ "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/project-2.json", "builds": { "a": { "target": "c64", "main": "main.grousy" } } }""", 1, 14,
            "The project file is version 2 of the format, and this compiler reads version 1. Use a compiler that reads version 2, or write the file in version 1");

    [Fact]
    public void A_schema_without_a_version_is_an_error() =>
        Error("""{ "$schema": "https://example.com/project.json", "builds": { "a": { "target": "c64", "main": "main.grousy" } } }""", 1, 14,
            "The '$schema' address does not end in the format's version, as in 'project-1.json'. Write the address of the project format's schema, which ends in 'project-1.json'");

    [Fact]
    public void A_project_without_builds_is_an_error() =>
        Error("""{ "description": "nothing" }""", 1, 1, "The project file has no 'builds'. Add 'builds', an object from each build's name to its target and main file");

    [Fact]
    public void A_value_of_the_wrong_type_is_an_error() =>
        Error("""{ "builds": { "a": { "target": 64, "main": "main.grousy" } } }""", 1, 32, "'target' is a number, and it must be a string. Write it in quotes");

    private const string BuildStart = """{ "builds": { "a": { "target": "c64", "main": "main.grousy",""";

    [Theory]
    [InlineData("E0784", "[]", 1, "The project file holds a list, and it must hold an object. Write an object with 'builds'")]
    [InlineData("E0790", """{ "builds": [] }""", 13,
        """'builds' is a list, and it must be an object from each build's name to the build. Write it as { "c64": { "target": "c64", "main": "main.grousy" } }""")]
    [InlineData("E0793", """{ "builds": { "a": "x" } }""", 20,
        """The build 'a' is a string, and it must be an object. Write it as { "target": "c64", "main": "main.grousy" }""")]
    [InlineData("E0802", BuildStart + """ "cartridge": "nrom" } } }""", 75,
        """'cartridge' is a string, and it must be an object. Write it as { "board": "uxrom", "options": [ "vertical" ] }""")]
    [InlineData("E0803", BuildStart + """ "cartridge": { "board": "nrom", "options": "vertical" } } } }""", 105,
        """'options' is a string, and it must be a list of the board's options. Write it as [ "vertical" ]""")]
    [InlineData("E0777", BuildStart + """ "memory": [] } } }""", 72,
        """'memory' is a list, and it must be an object from each kind of memory to its ranges. Write it as { "program": [ "$0801..=$9FFF" ] }""")]
    [InlineData("E0782", BuildStart + """ "memory": { "program": "$0801..=$9FFF" } } } }""", 85,
        """'program' is a string, and it must be a list of ranges. Write it as [ "$C000..=$CFFF" ]""")]
    public void A_value_of_the_wrong_shape_is_an_error(string code, string json, int column, string message)
    {
        var e = Assert.Throws<CompileError>(() => Read(json));
        Expect.Message(e, 1, column, message);
        Assert.Equal(code, e.Parts.Code);
    }

    [Fact]
    public void Empty_builds_are_an_error() =>
        Error("""{ "builds": {} }""", 1, 13, """'builds' is empty. Add a build, as in "c64": { "target": "c64", "main": "main.grousy" }""");

    [Fact]
    public void A_description_with_a_line_break_is_an_error() =>
        Error("""{ "description": "a\nb", "builds": { "a": { "target": "c64", "main": "main.grousy" } } }""", 1, 18,
            "'description' is one line, and this one has a line break. Write it on one line");

    [Fact]
    public void A_build_given_with_its_source_that_is_not_an_object_is_an_error()
    {
        var e = Assert.Throws<CompileError>(() => Project.ForSource(Targets.C64, "[]", "main.grousy"));
        Expect.Message(e, 1, 1, """The build is a list, and it must be an object. Write it as { "memory": { ... } }""");
        Assert.Equal("E0819", e.Parts.Code);
    }

    [Fact]
    public void A_build_given_with_its_source_has_only_memory_and_cartridge()
    {
        var e = Assert.Throws<CompileError>(() => Project.ForSource(Targets.C64, """{ "target": "c64" }""", "main.grousy"));
        Expect.Message(e, 1, 3, "A build given with its source has no field 'target'. Use 'memory', 'cartridge' or 'startup'");
        Assert.Equal("E0820", e.Parts.Code);
    }

    [Fact]
    public void An_unknown_target_is_an_error() =>
        Error("""{ "builds": { "a": { "target": "zx81", "main": "main.grousy" } } }""", 1, 32, "Unknown target 'zx81'. Use c64, atari, apple2 or nes");

    [Fact]
    public void A_variant_is_an_error_while_no_target_has_one() =>
        Error("""{ "builds": { "a": { "target": "c64", "variants": [ "pal" ], "main": "main.grousy" } } }""", 1, 53, "The C64 has no variants, so a build names none. Remove \"variants\"");

    [Fact]
    public void A_main_file_that_does_not_exist_is_an_error()
    {
        var all = Error("""{ "builds": { "a": { "target": "c64", "main": "mian.grousy" } } }""", 1, 47,
            $"The main file 'mian.grousy' does not exist ({Path.Combine(_dir.FullName, "mian.grousy")}). Give the main file's path relative to the project file's folder");
        Assert.Single(all);
    }

    [Fact]
    public void A_build_without_target_or_main_is_an_error()
    {
        var all = Error("""{ "builds": { "a": { } } }""", 1, 15,
            "The build 'a' has no 'target', and the project gives none at the top. Add \"target\" to the build or to the top of the project: one of c64, atari, apple2 or nes");
        Assert.Contains("The build 'a' has no 'main', and the project gives none at the top. Add \"main\" to the build or to the top of the project: the program's main file, relative to the project file", all);
    }

    [Fact]
    public void A_bad_build_name_is_an_error() =>
        Error("""{ "builds": { "c 64": { "target": "c64", "main": "main.grousy" } } }""", 1, 15, "'c 64' is not a build name. Use letters, digits, '-' and '_'");

    [Fact]
    public void Build_names_that_differ_only_in_case_are_an_error() =>
        Error("""{ "builds": { "c64": { "target": "c64", "main": "main.grousy" }, "C64": { "target": "c64", "main": "main.grousy" } } }""", 1, 66,
            "The builds 'c64' and 'C64' differ only in case, and would share one folder on Windows and macOS. Rename one of them");

    [Fact]
    public void A_default_that_names_no_build_is_an_error() =>
        Error("""{ "default": "c46", "builds": { "c64": { "target": "c64", "main": "main.grousy" } } }""", 1, 14,
            "'default' names the build 'c46', which the project does not have. Use one of: c64");

    [Fact]
    public void Two_builds_of_one_main_file_write_into_their_own_folders()
    {
        var project = Read("""
            { "builds": { "prg": { "target": "c64", "main": "main.grousy" },
                          "cart": { "target": "c64", "main": "main.grousy" } } }
            """);
        Assert.Equal(Path.Combine(_dir.FullName, "build", "prg", "main"), project.Builds[0].OutputBase);
        Assert.Equal(Path.Combine(_dir.FullName, "build", "cart", "main"), project.Builds[1].OutputBase);
        Assert.Equal(Path.Combine(_dir.FullName, "build", "cart"), project.Builds[1].Folder);
    }

    // ---------- Defaults for the builds (decision 2026-12-15) ----------

    [Fact]
    public void Defaults_at_the_top_are_used_by_every_build_that_does_not_give_its_own()
    {
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "nes"));
        File.WriteAllText(Path.Combine(_dir.FullName, "nes", "main.grousy"), Body);
        // The defaults come after "builds" too: the file's order does not matter.
        var project = Read("""
            {
              "target": "atari",
              "builds": {
                "c64":   { "target": "c64" },
                "atari": { "warnings": "report" },
                "nes":   { "target": "nes", "main": "nes/main.grousy", "output": "cart",
                           "cartridge": { "board": "nrom", "options": [ "vertical" ] } }
              },
              "main": "main.grousy",
              "output": "game",
              "warnings": "errors"
            }
            """);
        var (c64, atari, nes) = (project.Builds[0], project.Builds[1], project.Builds[2]);
        Assert.Equal([Targets.C64, Targets.Atari, Targets.Nes], project.Builds.Select(b => b.Platform));
        Assert.Equal(Path.Combine(_dir.FullName, "main.grousy"), c64.Main);
        Assert.Equal(Path.Combine(_dir.FullName, "main.grousy"), atari.Main);
        Assert.Equal(Path.Combine(_dir.FullName, "nes", "main.grousy"), nes.Main);
        Assert.Equal(Path.Combine(_dir.FullName, "build", "c64", "game"), c64.OutputBase);
        Assert.Equal(Path.Combine(_dir.FullName, "build", "nes", "cart"), nes.OutputBase);
        Assert.Equal(WarningMode.AsErrors, project.WarningsOf(c64));
        Assert.Equal(WarningMode.Report, project.WarningsOf(atari));
        Assert.Equal([c64, atari], project.BuildsOf(Path.Combine(_dir.FullName, "main.grousy")));
    }

    [Fact]
    public void A_build_given_its_target_and_main_at_the_top_compiles()
    {
        var project = Read("""{ "target": "atari", "main": "main.grousy", "builds": { "only": { } } }""");
        var result = Build(project);
        Assert.Same(Targets.Atari, result.Platform);
    }

    [Fact]
    public void An_unknown_target_at_the_top_is_an_error_at_its_place() =>
        Error("""{ "target": "zx81", "builds": { "a": { "main": "main.grousy" } } }""", 1, 13, "Unknown target 'zx81'. Use c64, atari, apple2 or nes");

    [Fact]
    public void A_main_file_at_the_top_that_does_not_exist_is_an_error_at_its_place() =>
        Error("""{ "main": "mian.grousy", "builds": { "a": { "target": "c64" } } }""", 1, 11,
            $"The main file 'mian.grousy' does not exist ({Path.Combine(_dir.FullName, "mian.grousy")}). Give the main file's path relative to the project file's folder");

    [Fact]
    public void An_output_at_the_top_with_an_extension_is_an_error_at_its_place() =>
        Error("""{ "output": "game.prg", "builds": { "a": { "target": "c64", "main": "main.grousy" } } }""", 1, 13,
            "'output' is the name of the build's files, without a folder or an extension, and 'game.prg' is not. Write a name such as \"game_cart\"");

    [Fact]
    public void An_output_with_a_folder_or_extension_is_an_error() =>
        Error("""{ "builds": { "a": { "target": "c64", "main": "main.grousy", "output": "out/game.prg" } } }""", 1, 72,
            "'output' is the name of the build's files, without a folder or an extension, and 'out/game.prg' is not. Write a name such as \"game_cart\"");

    [Fact]
    public void Unknown_warnings_are_an_error() =>
        Error("""{ "warnings": "all", "builds": { "a": { "target": "c64", "main": "main.grousy" } } }""", 1, 15, "'warnings' is 'all'. Use \"report\", \"off\" or \"errors\"");

    [Fact]
    public void A_nes_build_without_a_cartridge_is_an_error() =>
        Error("""{ "builds": { "nes": { "target": "nes", "main": "main.grousy" } } }""", 1, 15,
            "A NES program is a cartridge image, so the build names its board. Add \"cartridge\": { \"board\": \"nrom\", \"options\": [ \"vertical\" ] } (boards: nrom, uxrom, mmc1; mirroring: vertical or horizontal)");

    [Fact]
    public void A_cartridge_without_a_board_is_an_error() =>
        Error("""{ "builds": { "nes": { "target": "nes", "main": "main.grousy", "cartridge": { "options": [ "vertical" ] } } } }""", 1, 77,
            "'cartridge' has no 'board'. Add \"board\": the name of the cartridge's board");

    // ---------- The memory object ----------

    [Fact]
    public void An_unknown_kind_of_memory_is_an_error() =>
        Error("""{ "builds": { "a": { "target": "c64", "main": "main.grousy", "memory": { "region": { "buf": "$C000..=$CFFF" } } } } }""", 1, 74,
            "The memory map has no kind 'region'. Use 'program', 'zeropage', 'reserved', 'regions', 'volatile', 'overlays', 'banks' or 'chr'");

    [Fact]
    public void A_platform_kind_in_a_build_is_an_error() =>
        Error("""{ "builds": { "a": { "target": "c64", "main": "main.grousy", "memory": { "rom": [ "$A000..=$BFFF" ] } } } }""", 1, 74,
            "'rom' is a kind only a platform's own map has. Use 'program', 'zeropage', 'reserved', 'regions', 'volatile', 'overlays', 'banks' or 'chr'");

    [Fact]
    public void A_named_kind_needs_an_object() =>
        Error("""{ "builds": { "a": { "target": "c64", "main": "main.grousy", "memory": { "regions": [ "$C000..=$CFFF" ] } } } }""", 1, 85,
            "'regions' is a list, and it must be an object from each name to its range. Write it as { \"name\": \"$C000..=$CFFF\" }");

    [Fact]
    public void A_region_name_must_be_a_name() =>
        Error("""{ "builds": { "a": { "target": "c64", "main": "main.grousy", "memory": { "regions": { "2buf": "$C000..=$CFFF" } } } } }""", 1, 87,
            "'2buf' is not a name a program can write after '@'. Use letters, digits and '_', starting with a letter or '_'");

    [Fact]
    public void A_range_must_be_a_string() =>
        Error("""{ "builds": { "a": { "target": "c64", "main": "main.grousy", "memory": { "reserved": [ 49152 ] } } } }""", 1, 88,
            "A range is a string, \"first..=last\", and this is a number. Write it in quotes, as in \"$C000..=$CFFF\"");

    [Fact]
    public void A_range_with_dot_dot_is_an_error_at_its_place() =>
        Error("""{ "builds": { "a": { "target": "c64", "main": "main.grousy", "memory": { "reserved": [ "$C000..$CFFF" ] } } } }""", 1, 94,
            "A memory range includes its last address, so it is written with '..='. Write first..=last");

    [Fact]
    public void A_range_that_goes_on_is_an_error() =>
        Error("""{ "builds": { "a": { "target": "c64", "main": "main.grousy", "memory": { "reserved": [ "$C000..=$CFFF $D000" ] } } } }""", 1, 103,
            "The range goes on after its last address, at '$D000'. Remove what follows the last address");

    [Fact]
    public void An_empty_range_is_an_error() =>
        Error("""{ "builds": { "a": { "target": "c64", "main": "main.grousy", "memory": { "reserved": [ "" ] } } } }""", 1, 89,
            "The range is empty. Write first..=last, as in \"$C000..=$CFFF\"");

    // ---------- Compiles with a build ----------

    [Fact]
    public void A_build_compiles_for_its_target()
    {
        var project = Read("""{ "builds": { "atari": { "target": "atari", "main": "main.grousy" } } }""");
        Assert.Same(Targets.Atari, Build(project).Platform);
    }

    [Fact]
    public void The_build_map_places_the_program_and_its_regions()
    {
        var project = Read("""
            { "builds": { "c64": { "target": "c64", "main": "main.grousy",
                "memory": { "program": [ "$0801..=$1FFF" ], "regions": { "buffers": "$C000..=$CFFF" } } } } }
            """, "var buf: [u8; 16] @ buffers\nvar out: u8\nfn main() {\n buf[3] = 7\n out = buf[3]\n}\n");
        var result = Build(project);
        Assert.Equal(0xC000, result.Symbols["buf"]);
        Assert.Equal([new Semantics.AddressRange(0x0801, 0x1FFF)], result.Areas.Select(a => a.Free));
        Assert.Equal(7, Run.Of(result).U8("out"));
    }

    [Fact]
    public void A_range_uses_the_main_files_constants_and_modules_constants()
    {
        File.WriteAllText(Path.Combine(_dir.FullName, "player_api.grousy"), "const CODE_FIRST: u16 = $C000\nconst CODE_LAST: u16 = $C3FF\n");
        var project = Read("""
            { "builds": { "c64": { "target": "c64", "main": "main.grousy",
                "memory": { "reserved": [ "player_api.CODE_FIRST..=player_api.CODE_LAST" ], "regions": { "buf": "BUF..=BUF + 255" } } } } }
            """, "import player_api\nconst BUF: u16 = $C400\nvar b: [u8; 4] @ buf\nvar out: u8\nfn main() { out = 1 }\n");
        var result = Build(project);
        Assert.Equal(0xC400, result.Symbols["b"]);
    }

    [Fact]
    public void A_name_in_a_range_the_program_does_not_declare_is_an_error_in_the_project_file()
    {
        var project = Read("""
            { "builds": { "c64": { "target": "c64", "main": "main.grousy",
                "memory": { "reserved": [ "$C000..=LAST" ] } } } }
            """);
        var e = Assert.Throws<CompileError>(() => Build(project));
        Assert.Equal((Path.Combine(_dir.FullName, Project.FileName), 2, 40), (e.Pos.File, e.Pos.Line, e.Pos.Column));
        Assert.StartsWith("'LAST' is not declared", e.Description);
    }

    [Fact]
    public void Overlapping_ranges_are_an_error_at_the_second()
    {
        var project = Read("""
            { "builds": { "c64": { "target": "c64", "main": "main.grousy",
                "memory": { "reserved": [ "$C000..=$CFFF" ],
                            "regions": { "buf": "$C800..=$C8FF" } } } } }
            """);
        var e = Assert.Throws<CompileError>(() => Build(project));
        Expect.Message(e, 3, 37, "$C800-$C8FF (region buf) overlaps $C000-$CFFF (reserved, line 2). Ranges may not overlap, except volatile ones. Move one of them");
        Assert.Equal(Path.Combine(_dir.FullName, Project.FileName), e.Pos.File);
    }

    [Fact]
    public void A_nes_build_is_a_cartridge_for_its_board()
    {
        var project = Read("""
            { "builds": { "nes": { "target": "nes", "main": "main.grousy",
                "cartridge": { "board": "uxrom", "options": [ "horizontal" ] },
                "memory": { "banks": { "levels": "$8000..=$BFFF" } } } } }
            """);
        var result = Build(project);
        Assert.Same(Targets.Nes, result.Platform);
        Assert.Equal(new Semantics.AddressRange(0x8000, 0xBFFF), Assert.Single(result.Run.BankWindows));
    }

    [Fact]
    public void An_unknown_board_option_is_an_error_in_the_project_file()
    {
        var project = Read("""
            { "builds": { "nes": { "target": "nes", "main": "main.grousy",
                "cartridge": { "board": "nrom", "options": [ "diagonal" ] } } } }
            """);
        var e = Assert.Throws<CompileError>(() => Build(project));
        Expect.Message(e, 2, 50, "The board 'nrom' has no option 'diagonal'. Use one of: vertical, horizontal");
    }

}
