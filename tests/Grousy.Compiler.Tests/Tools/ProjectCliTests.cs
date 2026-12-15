using System.Text.Json;
using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The command line with a project file (spec 12.4): <c>grousy grousy.json [build...]</c>, <c>--target</c>, a source
/// file that finds its project, <c>--json</c>'s list of results, and <c>grousy run</c> and <c>--check</c> with a project.
/// Spec 12.4 (project files) and 13 (the tools).
/// </summary>
[Trait("EveryOs", "true")]
public sealed class ProjectCliTests : TempFolderTest
{
    private const string Program = "var out: u8\nfn main() { out = 1 }\n";

    /// <summary>Two builds of one main file: the C64's with a region, and the Atari's, with descriptions.</summary>
    private const string TwoBuilds = """
        {
          "description": "A test",
          "builds": {
            "c64":   { "target": "c64", "main": "main.grousy", "description": "For the C64",
                       "memory": { "regions": { "buffers": "$C000..=$C0FF" } } },
            "atari": { "target": "atari", "main": "main.grousy", "output": "main_atari" }
          }
        }
        """;

    private string Write(string name, string text = Program)
    {
        var path = Path.Combine(_dir.FullName, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private string Project(string json = TwoBuilds, string main = Program)
    {
        Write("main.grousy", main);
        return Write("grousy.json", json);
    }

    private string In(string name) => Path.Combine(_dir.FullName, name);

    private static (int Code, string Output, string Error) Grousy(params string[] args)
    {
        var (code, output, error) = Command.Grousy(args);
        return (code, output, error.Trim());
    }

    // ---------- grousy grousy.json ----------

    [Fact]
    public void A_project_builds_every_build_in_order_under_headings()
    {
        var (code, output, error) = Grousy(Project());
        Assert.Equal((0, ""), (code, error));
        Assert.True(File.Exists(In("build/c64/main.prg")));
        Assert.True(File.Exists(In("build/atari/main_atari.xex")));
        Assert.False(File.Exists(In("main.prg")));
        var headings = output.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l is "c64: For the C64" or "atari:").ToList();
        Assert.Equal(["c64: For the C64", "atari:"], headings);
        Assert.True(output.IndexOf("Wrote " + In(Path.Combine("build", "c64", "main.prg")), StringComparison.Ordinal) < output.IndexOf("atari:", StringComparison.Ordinal));
    }

    [Fact]
    public void Two_builds_of_one_main_file_write_into_their_own_folders()
    {
        var (code, output, error) = Grousy(Project("""
            { "builds": { "prg": { "target": "c64", "main": "main.grousy" }, "other": { "target": "c64", "main": "main.grousy" } } }
            """));
        Assert.Equal((0, ""), (code, error));
        foreach (string file in new[] { "main.prg", "main.lst", "main.vs", "main.lines" })
        {
            Assert.True(File.Exists(In(Path.Combine("build", "prg", file))), file);
            Assert.True(File.Exists(In(Path.Combine("build", "other", file))), file);
        }
        Assert.Contains("Wrote " + In(Path.Combine("build", "other", "main.prg")), output);
    }

    [Fact]
    public void A_build_with_an_output_name_writes_its_files_under_it()
    {
        var (code, _, _) = Grousy(Project("""
            { "builds": { "prg": { "target": "c64", "main": "main.grousy" }, "other": { "target": "c64", "main": "main.grousy", "output": "other" } } }
            """));
        Assert.Equal(0, code);
        Assert.True(File.Exists(In("build/prg/main.prg")));
        Assert.True(File.Exists(In("build/other/other.prg")));
        Assert.True(File.Exists(In("build/other/other.lst")));
    }

    [Fact]
    public void Defaults_at_the_top_give_each_build_its_main_file_and_output_name()
    {
        var (code, _, error) = Grousy(Project("""
            { "main": "main.grousy", "output": "game", "builds": { "c64": { "target": "c64" }, "atari": { "target": "atari" } } }
            """));
        Assert.Equal((0, ""), (code, error));
        Assert.True(File.Exists(In("build/c64/game.prg")));
        Assert.True(File.Exists(In("build/atari/game.xex")));
    }

    [Fact]
    public void A_file_given_relative_writes_into_its_build_folder_named_relative()
    {
        Write("grousy.json", """{ "builds": { "atari": { "target": "atari", "main": "src/main.grousy" } } }""");
        string main = Path.GetRelativePath(Environment.CurrentDirectory, Write(Path.Combine("src", "main.grousy")));
        var (code, output, error) = Grousy(main);
        Assert.Equal((0, ""), (code, error));
        Assert.Contains("Wrote " + Path.GetRelativePath(Environment.CurrentDirectory, In(Path.Combine("build", "atari", "main.xex"))) + Environment.NewLine, output);
    }

    [Fact]
    public void Named_builds_are_the_only_ones_built()
    {
        var (code, output, _) = Grousy(Project(), "atari");
        Assert.Equal(0, code);
        Assert.False(File.Exists(In("build/c64/main.prg")));
        Assert.True(File.Exists(In("build/atari/main_atari.xex")));
        Assert.DoesNotContain("c64:", output);
    }

    [Fact]
    public void Target_builds_the_builds_for_that_machine()
    {
        var (code, _, _) = Grousy(Project(), "--target", "c64");
        Assert.Equal(0, code);
        Assert.True(File.Exists(In("build/c64/main.prg")));
        Assert.False(File.Exists(In("build/atari/main_atari.xex")));
    }

    [Fact]
    public void A_build_the_project_does_not_have_is_an_error()
    {
        var (code, _, error) = Grousy(Project(), "nes");
        Assert.Equal((1, "The project has no build 'nes'. Use one of: c64, atari"), (code, error));
    }

    [Fact]
    public void A_target_no_build_has_is_an_error()
    {
        var (code, _, error) = Grousy(Project(), "--target", "apple2");
        Assert.Equal((1, "The project has no build for the apple2. Use one of: c64 (c64), atari (atari)"), (code, error));
    }

    [Fact]
    public void O_is_an_error_with_a_project()
    {
        var (code, _, error) = Grousy(Project(), "-o", In("x.prg"));
        Assert.Equal((1, "-o names one program's file, and a project names its builds' files. Give the build an \"output\" in the project file. Run 'grousy --help' for the options."), (code, error));
    }

    [Fact]
    public void A_build_that_fails_fails_the_command_and_the_others_are_built()
    {
        Write("bad.grousy", "fn main() { nosuch = 1 }\n");
        var (code, _, error) = Grousy(Project("""
            { "builds": { "bad": { "target": "c64", "main": "bad.grousy" }, "good": { "target": "atari", "main": "main.grousy" } } }
            """));
        Assert.Equal(1, code);
        Assert.Contains("'nosuch' is not declared", error);
        Assert.True(File.Exists(In("build/good/main.xex")));
    }

    [Fact]
    public void An_error_in_the_project_file_is_at_its_place()
    {
        var (code, _, error) = Grousy(Project("""{ "builds": { "c64": { "target": "c46", "main": "main.grousy" } } }"""));
        Assert.Equal(1, code);
        Assert.Equal($"{In("grousy.json")}:1:34: error: Unknown target 'c46'. Use c64, atari, apple2 or nes\n1 error", error.Replace("\r", ""));
    }

    [Fact]
    public void An_error_in_a_range_is_at_its_place_in_the_project_file()
    {
        var (code, _, error) = Grousy(Project("""{ "builds": { "c64": { "target": "c64", "main": "main.grousy", "memory": { "reserved": [ "$C000..=LAST" ] } } } }"""));
        Assert.Equal(1, code);
        Assert.StartsWith($"{In("grousy.json")}:1:99: error: 'LAST' is not declared", error);
    }

    [Fact]
    public void Json_gives_a_list_of_results_with_each_builds_name_and_description()
    {
        var (code, output, _) = Grousy(Project(), "--json");
        Assert.Equal(0, code);
        var json = JsonDocument.Parse(output).RootElement;
        Assert.True(json.GetProperty("ok").GetBoolean());
        var builds = json.GetProperty("builds").EnumerateArray().ToList();
        Assert.Equal(["c64", "atari"], builds.Select(b => b.GetProperty("build").GetString()));
        Assert.Equal("For the C64", builds[0].GetProperty("description").GetString());
        Assert.Equal(JsonValueKind.Null, builds[1].GetProperty("description").ValueKind);
        Assert.Contains(In(Path.Combine("build", "atari", "main_atari.xex")), builds[1].GetProperty("files").EnumerateArray().Select(f => f.GetString()));
        Assert.True(builds[1].GetProperty("ok").GetBoolean());
    }

    [Fact]
    public void Json_gives_the_project_files_errors_as_its_diagnostics()
    {
        var (code, output, _) = Grousy(Project("""{ "builds": { "c64": { "target": "c46", "main": "main.grousy" } } }"""), "--json");
        Assert.Equal(1, code);
        var json = JsonDocument.Parse(output).RootElement;
        Assert.False(json.GetProperty("ok").GetBoolean());
        Assert.Empty(json.GetProperty("builds").EnumerateArray());
        var d = Assert.Single(json.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal((In("grousy.json"), 1, 34, "E0794"), (d.GetProperty("file").GetString(), d.GetProperty("line").GetInt32(), d.GetProperty("column").GetInt32(), d.GetProperty("code").GetString()));
    }

    [Fact]
    public void Warnings_come_from_the_build_and_the_options_override_them()
    {
        const string unused = "fn main() {\n var spare: u8 = 1\n}\n";
        string project = Project("""{ "warnings": "errors", "builds": { "c64": { "target": "c64", "main": "main.grousy" } } }""", unused);
        Assert.Equal(1, Grousy(project).Code);
        Assert.Equal(0, Grousy(project, "--no-warnings").Code);
    }

    /// <summary>
    /// A binary without main and its host as two builds of one project (spec 12.3): the player is built first and
    /// writes player_api.grousy, whose constants the host's map then uses.
    /// </summary>
    [Fact]
    public void A_binary_and_its_host_are_two_builds_of_one_project()
    {
        Write("player.grousy", "export init, play\nvar tick: u8\nfn init() { tick = 0 }\nfn play() { tick += 1 }\n");
        Write("host.grousy", """
            import player_api
            data player @ player_api.CODE_FIRST - 2 = include_bytes("build/player/player.prg")
            var out: u8
            fn main() {
                player_api.setup()
                player_api.init()
                player_api.play()
                out = 1
            }
            """);
        string project = Write("grousy.json", """
            {
              "builds": {
                "player": { "target": "c64", "main": "player.grousy", "memory": { "program": [ "$C000..=$CFFF" ] } },
                "host":   { "target": "c64", "main": "host.grousy",
                            "memory": { "reserved": [ "player_api.CODE_FIRST - 2..=player_api.CODE_LAST" ] } }
              }
            }
            """);
        var (code, _, error) = Grousy(project);
        Assert.Equal((0, ""), (code, error));
        Assert.True(File.Exists(In("player_api.grousy")));
        Assert.True(File.Exists(In("build/player/player.prg")));
        Assert.False(File.Exists(In("build/player/player_api.grousy")));
        var (ran, output, _) = Grousy("run", project, "host", "--dump", "out");
        Assert.Equal(0, ran);
        Assert.Contains("out", output);
    }

    [Fact]
    public void Two_builds_that_would_write_the_same_interface_module_are_an_error()
    {
        Write("player.grousy", "export init\nvar tick: u8\nfn init() { tick = 0 }\n");
        string project = Write("grousy.json", """
            {
              "main": "player.grousy",
              "builds": {
                "c64":   { "target": "c64",   "memory": { "program": [ "$C000..=$CFFF" ] } },
                "atari": { "target": "atari", "memory": { "program": [ "$5000..=$5FFF" ] } }
              }
            }
            """);
        var (code, _, error) = Grousy(project);
        Assert.Equal(1, code);
        Assert.Equal($"""
            {In("grousy.json")}:4:5: error: The builds 'c64' and 'atari' would write the same interface module, player_api.grousy, next to their main file player.grousy. Give the binary a main file for each target
            1 error
            {In("grousy.json")}:5:5: error: The builds 'c64' and 'atari' would write the same interface module, player_api.grousy, next to their main file player.grousy. Give the binary a main file for each target
            1 error
            """.Replace("\r", ""), error.Replace("\r", ""));
        Assert.False(File.Exists(In("player_api.grousy")));
        Assert.False(Directory.Exists(In("build")));
    }

    // ---------- grousy file.grousy ----------

    [Fact]
    public void A_file_builds_as_the_build_whose_main_file_it_is()
    {
        Write("grousy.json", """{ "builds": { "atari": { "target": "atari", "main": "src/main.grousy" } } }""");
        string main = Write(Path.Combine("src", "main.grousy"));
        var (code, _, error) = Grousy(main);
        Assert.Equal((0, ""), (code, error));
        Assert.True(File.Exists(In(Path.Combine("build", "atari", "main.xex"))));
    }

    [Fact]
    public void A_file_that_is_the_main_file_at_the_top_builds_as_that_build()
    {
        Write("grousy.json", """{ "main": "src/main.grousy", "builds": { "atari": { "target": "atari" } } }""");
        string main = Write(Path.Combine("src", "main.grousy"));
        var (code, _, error) = Grousy(main);
        Assert.Equal((0, ""), (code, error));
        Assert.True(File.Exists(In(Path.Combine("build", "atari", "main.xex"))));
    }

    [Fact]
    public void A_file_uses_its_builds_map()
    {
        Project(main: "var buf: [u8; 4] @ buffers\nfn main() { buf[0] = 1 }\n");
        var (code, _, error) = Grousy(In("main.grousy"), "--target", "c64");
        Assert.Equal((0, ""), (code, error));
        Assert.Contains("al C:c000 .buf", File.ReadAllText(In("build/c64/main.vs")));
    }

    [Fact]
    public void A_file_of_several_builds_needs_a_target_or_a_build_name()
    {
        var (code, _, error) = Grousy(In("main.grousy").Also(_ => Project()));
        Assert.Equal(1, code);
        Assert.Equal($"{In("main.grousy")} is the main file of 2 builds in {In("grousy.json")}: c64, atari. Name one: grousy {In("grousy.json")} <build>", error);
        Assert.Equal(0, Grousy(In("main.grousy"), "--target", "atari").Code);
        Assert.True(File.Exists(In("build/atari/main_atari.xex")));
    }

    [Fact]
    public void A_file_of_no_build_for_the_target_is_an_error()
    {
        Project();
        var (code, _, error) = Grousy(In("main.grousy"), "--target", "nes");
        Assert.Equal((1, $"{In("main.grousy")} is the main file of builds in {In("grousy.json")}, and none is for the nes. Use one of: c64 (c64), atari (atari), or add a build for the nes"), (code, error));
    }

    [Fact]
    public void A_file_no_build_names_builds_alone_with_its_target()
    {
        Project();
        string other = Write("other.grousy");
        Assert.Equal(1, Grousy(other).Code);
        Assert.Equal(0, Grousy(other, "--target", "c64").Code);
        Assert.True(File.Exists(In("other.prg")));
        Assert.False(Directory.Exists(In("build")));
    }

    [Fact]
    public void A_file_whose_project_has_errors_is_not_built()
    {
        Write("grousy.json", "{ \"builds\": 1 }");
        string main = Write("main.grousy");
        var (code, _, error) = Grousy(main, "--target", "c64");
        Assert.Equal(1, code);
        Assert.StartsWith($"{In("grousy.json")}:1:13: error: 'builds' is a number", error);
    }

    [Fact]
    public void A_project_file_found_from_a_relative_path_is_named_relative_to_the_current_folder()
    {
        Write("grousy.json", "{ \"builds\": 1 }");
        string main = Path.GetRelativePath(Environment.CurrentDirectory, Write(Path.Combine("src", "main.grousy")));
        var (code, _, error) = Grousy(main, "--target", "c64");
        Assert.Equal(1, code);
        Assert.StartsWith($"{Path.GetRelativePath(Environment.CurrentDirectory, In("grousy.json"))}:1:13: error: 'builds' is a number", error);
    }

    [Fact]
    public void A_project_file_given_as_a_relative_path_keeps_it_in_its_errors()
    {
        string project = Path.GetRelativePath(Environment.CurrentDirectory, Write("grousy.json", "{ \"builds\": 1 }"));
        var (code, _, error) = Grousy(project);
        Assert.Equal(1, code);
        Assert.StartsWith($"{project}:1:13: error: 'builds' is a number", error);
    }

    // ---------- grousy run and --check ----------

    [Fact]
    public void Run_runs_the_default_build()
    {
        string project = Project(TwoBuilds.Replace("\"description\": \"A test\",", "\"default\": \"atari\","));
        var (code, output, _) = Grousy("run", project, "--dump", "out");
        Assert.Equal(0, code);
        Assert.Contains("out", output);
    }

    [Fact]
    public void Run_without_a_default_needs_a_build_name()
    {
        var (code, _, error) = Grousy("run", Project());
        Assert.Equal((1, "The project has 2 builds and no 'default'. Name one after the project file: c64, atari"), (code, error));
        Assert.Equal(0, Grousy("run", Project(), "c64").Code);
    }

    [Fact]
    public void Run_takes_one_build()
    {
        var (code, _, error) = Grousy("run", Project(), "c64", "atari");
        Assert.Equal((1, "grousy run builds one program, and more than one build is named. Name one build after the project file. Run 'grousy --help' for the options."), (code, error));
    }

    [Fact]
    public void Check_checks_one_build_of_a_project()
    {
        string project = Project(main: "var buf: [u8; 4] @ buffers\nfn main() { buf[0] = 1 }\n");
        Assert.Equal(0, Grousy(project, "c64", "--check").Code);
        var (code, _, error) = Grousy(project, "atari", "--check");
        Assert.Equal(1, code);
        Assert.Contains("buf", error);
        Assert.False(File.Exists(In("main.prg")));
        Assert.False(Directory.Exists(In("build")));
    }
}

internal static class TestExtensions
{
    /// <summary>Runs <paramref name="first"/>, then gives <paramref name="value"/>: for a setup that must come before an argument is used.</summary>
    public static T Also<T>(this T value, Action<T> first)
    {
        first(value);
        return value;
    }
}
