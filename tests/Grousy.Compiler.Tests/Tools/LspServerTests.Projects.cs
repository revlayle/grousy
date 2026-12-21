using System.Text.Json.Nodes;
using Grousy.Compiler.Server;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The language server and the project file (spec 13; decision 2026-12-14, "Project files"): the builds of the
/// nearest <c>grousy.json</c> give a program its target and map, the status-bar menu lists them, a change to the file
/// checks the open files again, its own errors are reported in it, placement names after <c>@</c> have hover, go to
/// definition and completion, and names in modules that platform folders replace have Go to Implementations and
/// hover's "Also in" line.
/// </summary>
public sealed partial class LspServerTests
{
    private const string TwoBuilds = """
        {
          "default": "atari",
          "builds": {
            "c64":   { "target": "c64",   "main": "main.grousy" },
            "atari": { "target": "atari", "main": "main.grousy", "output": "main-atari",
                       "memory": { "regions": { "hi": "$4000..=$40FF" }, "overlays": { "extra": "$5000..=$5FFF" } } }
          }
        }
        """;

    private const string InRegion = "var x: u8 @ hi\nfn main() { x = 1 }\n";

    [Fact]
    public void A_program_is_checked_for_its_projects_default_build_with_the_builds_map()
    {
        WriteProject(TwoBuilds);
        string uri = Open("main.grousy", InRegion);
        Assert.Empty(Diagnostics(uri));
        var status = Status(uri);
        Assert.Equal("atari", (string)status["target"]!);
        Assert.Equal("atari", (string)status["build"]!);
    }

    [Fact]
    public void The_menu_lists_the_builds_whose_main_file_is_the_file_or_imports_it_and_its_choice_is_kept()
    {
        WriteProject("""
            {
              "builds": {
                "game": { "target": "c64", "main": "main.grousy", "description": "the game" },
                "tool": { "target": "c64", "main": "tool.grousy" },
                "nes":  { "target": "nes", "main": "nes/main.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } }
              }
            }
            """);
        Write("main.grousy", "import helper\nfn main() { helper.go() }\n");
        Write("tool.grousy", "fn main() { }\n");
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "nes"));
        Write(Path.Combine("nes", "main.grousy"), "import helper\nfn main() { helper.go() }\n");
        string uri = Open("helper.grousy", "fn go() { }\n");
        Assert.Empty(Diagnostics(uri));
        Assert.Equal("game", (string)Status(uri)["build"]!);

        var builds = Request("grousy/builds", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri } })!["builds"]!.AsArray();
        Assert.Equal(["game", "nes"], builds.Select(b => (string)b!["name"]!));
        Assert.Equal("nes", (string)builds[1]!["target"]!);
        Assert.Equal("the game", (string)builds[0]!["description"]!);

        Notify("grousy/setTarget", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri }, ["build"] = "nes" });
        var status = Status(uri);
        Assert.Equal("nes", (string)status["build"]!);
        Assert.Equal("nes", (string)status["target"]!);
        Assert.EndsWith(Path.Combine("nes", "main.grousy"), (string)status["main"]!);

        Notify("grousy/setTarget", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri }, ["build"] = null });
        Assert.Equal("game", (string)Status(uri)["build"]!);
    }

    [Fact]
    public void A_shared_module_keeps_its_own_programs_target_and_errors_when_another_build_that_uses_it_is_checked()
    {
        WriteProject("""
            {
              "builds": {
                "game": { "target": "c64", "main": "main.grousy" },
                "nes":  { "target": "nes", "main": "nes/main.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } }
              }
            }
            """);
        Write("main.grousy", "import helper\nfn main() { helper.go() }\n");
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "nes"));
        string nesMain = Write(Path.Combine("nes", "main.grousy"), "import helper\nfn main() { helper.go() }\n");
        // 'sed' is a warning on the NES only.
        const string helper = "fn go() {\n    asm {\n        sed\n    }\n}\n";
        string uri = Open("helper.grousy", helper);
        Assert.Empty(Diagnostics(uri));
        Open(Path.Combine("nes", "main.grousy"), File.ReadAllText(nesMain));
        _server.RunPendingChecks();
        Assert.Empty(Published(uri)[^1]);
        Assert.Equal("game", (string)Status(uri)["build"]!);
    }

    [Fact]
    public void A_file_with_no_build_is_checked_for_the_menus_target_then_the_setting_then_the_c64()
    {
        string uri = Open("main.grousy", Counter);
        Assert.Equal("c64", (string)Status(uri)["target"]!);
        Assert.Null((string?)Status(uri)["build"]);
        Assert.Empty(Request("grousy/builds", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri } })!["builds"]!.AsArray());

        Notify("workspace/didChangeConfiguration", new JsonObject { ["settings"] = new JsonObject { ["grousy"] = new JsonObject { ["target"] = "apple2" } } });
        Assert.Equal("apple2", (string)Status(uri)["target"]!);

        Notify("grousy/setTarget", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri }, ["target"] = "nes" });
        Assert.Equal("nes", (string)Status(uri)["target"]!);
        Assert.False((bool)Status(uri)["fixed"]!);

        Notify("grousy/setTarget", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri }, ["target"] = null });
        Assert.Equal("apple2", (string)Status(uri)["target"]!);
    }

    [Fact]
    public void A_change_to_the_project_file_checks_the_open_files_again()
    {
        string project = WriteProject(TwoBuilds);
        string uri = Open("main.grousy", InRegion);
        Assert.Empty(Diagnostics(uri));

        File.WriteAllText(project, TwoBuilds.Replace("\"hi\"", "\"high\""));
        ProjectChanged(project);
        var d = Assert.Single(Diagnostics(uri));
        Assert.Contains("'hi'", (string)d["message"]!);
        Assert.Equal(Range(InRegion, "hi").ToJsonString(), RangeOf(d));
    }

    [Fact]
    public void The_project_files_errors_are_reported_in_it_and_cleared_when_fixed()
    {
        string project = WriteProject(TwoBuilds.Replace("\"target\": \"atari\"", "\"target\": \"c65\""));
        string projectUri = Lsp.UriOf(project);
        string uri = Open("main.grousy", Counter);
        Diagnostics(uri);
        var d = Assert.Single(Published(projectUri)[^1]);
        Assert.Contains("c65", (string)d["message"]!);
        Assert.Equal(Range(File.ReadAllText(project), "\"c65\"")["start"]!.ToJsonString(), d["range"]!["start"]!.ToJsonString());
        Assert.Equal("c64", (string)Status(uri)["target"]!);

        File.WriteAllText(project, TwoBuilds);
        ProjectChanged(project);
        Diagnostics(uri);
        Assert.Empty(Published(projectUri)[^1]);
        Assert.Equal("atari", (string)Status(uri)["target"]!);
    }

    [Fact]
    public void A_project_whose_main_file_is_missing_is_read_again_when_a_file_is_opened()
    {
        string project = WriteProject("""{ "builds": { "tool": { "target": "atari", "main": "tool.grousy" } } }""");
        string main = Open("main.grousy", Counter);
        Diagnostics(main);
        Assert.Contains("tool.grousy", (string)Assert.Single(Published(Lsp.UriOf(project))[^1])["message"]!);

        string tool = Open("tool.grousy", Counter);
        Diagnostics(tool);
        Assert.Empty(Published(Lsp.UriOf(project))[^1]);
        Assert.Equal("atari", (string)Status(tool)["target"]!);
    }

    [Fact]
    public void A_name_in_a_range_that_the_program_does_not_declare_is_reported_in_the_project_file()
    {
        string project = WriteProject(TwoBuilds.Replace("$4000..=$40FF", "$4000..=$4000 + SIZE"));
        string uri = Open("main.grousy", InRegion);
        Diagnostics(uri);
        var d = Assert.Single(Published(Lsp.UriOf(project))[^1]);
        Assert.Contains("'SIZE'", (string)d["message"]!);
        Assert.Equal(Range(File.ReadAllText(project), "SIZE")["start"]!.ToJsonString(), d["range"]!["start"]!.ToJsonString());
    }

    [Fact]
    public void Hover_definition_and_completion_know_the_builds_placement_names()
    {
        string project = WriteProject(TwoBuilds);
        const string source = "import helper @ extra\nvar x: u8 @ hi\nfn main() { x = 1 }\n";
        Write("helper.grousy", "fn go() { }\n");
        string uri = Open("main.grousy", source);
        Assert.Empty(Diagnostics(uri));

        Assert.Contains("region, $4000–$40FF", Hover(uri, source, "hi\n"));
        Assert.Contains("overlay, $5000–$5FFF", Hover(uri, source, "extra"));

        var definition = Definition(uri, source, "hi\n")!;
        Assert.Equal(Lsp.UriOf(project), (string)definition["uri"]!);
        Assert.Equal(Place(File.ReadAllText(project), "\"hi\"").Line - 1, (int)definition["range"]!["start"]!["line"]!);

        var (line, column) = Place(source, "hi\n");
        var items = Request("textDocument/completion", At(uri, line, column))!.AsArray().Select(i => (string)i!["label"]!).ToList();
        Assert.Equal(["extra", "hi"], items);
    }

    private const string VideoProject = """
        {
          "builds": {
            "c64": { "target": "c64", "main": "main.grousy" },
            "nes": { "target": "nes", "main": "main.grousy", "output": "main-nes", "cartridge": { "board": "nrom", "options": [ "vertical" ] } }
          }
        }
        """;

    private const string VideoMain = "import video\nfn main() { video.draw_tile() }\n";

    /// <summary>Writes video.grousy in the shared folder and in each platform folder named, each with draw_tile after <paramref name="pad"/> lines.</summary>
    private void WriteVideos(params string[] folders)
    {
        foreach (string folder in folders)
        {
            if (folder != "") Directory.CreateDirectory(Path.Combine(_dir.FullName, folder));
            Write(Path.Combine(folder, "video.grousy"), $"// {(folder == "" ? "shared" : folder)}\nfn draw_tile() {{ }}\n");
        }
    }

    [Fact]
    public void Go_to_implementations_lists_every_version_of_a_name_in_a_module_that_platform_folders_replace()
    {
        WriteProject(VideoProject);
        WriteVideos("", "c64", "nes", "atari");
        string uri = Open("main.grousy", VideoMain);
        Assert.Empty(Diagnostics(uri));

        var (line, column) = Place(VideoMain, "draw_tile");
        var found = Request("textDocument/implementation", At(uri, line, column))!.AsArray();
        // The atari folder's version is left out: the project has no Atari build.
        Assert.Equal(
            new[] { Path.Combine("c64", "video.grousy"), Path.Combine("nes", "video.grousy"), "video.grousy" }.Select(f => Lsp.UriOf(Path.Combine(_dir.FullName, f))),
            found.Select(l => (string)l!["uri"]!));
        Assert.All(found, l => Assert.Equal(1, (int)l!["range"]!["start"]!["line"]!));

        // On the declaration in one platform's file: the others'.
        string c64 = Path.Combine("c64", "video.grousy");
        string c64Uri = Open(c64, File.ReadAllText(Path.Combine(_dir.FullName, c64)));
        found = Request("textDocument/implementation", At(c64Uri, 2, 4))!.AsArray();
        Assert.Equal(
            new[] { Path.Combine("nes", "video.grousy"), "video.grousy" }.Select(f => Lsp.UriOf(Path.Combine(_dir.FullName, f))),
            found.Select(l => (string)l!["uri"]!));
    }

    [Fact]
    public void Without_a_project_the_platforms_are_the_platform_folders_present()
    {
        WriteVideos("", "atari");
        string uri = Open("main.grousy", VideoMain);
        var (line, column) = Place(VideoMain, "draw_tile");
        var found = Request("textDocument/implementation", At(uri, line, column))!.AsArray();
        Assert.Equal(
            new[] { Path.Combine("atari", "video.grousy"), "video.grousy" }.Select(f => Lsp.UriOf(Path.Combine(_dir.FullName, f))),
            found.Select(l => (string)l!["uri"]!));
    }

    /// <summary>
    /// A project's package that extends another of the project's: the editor finds the parent's modules, and the parameters the
    /// build's variant sets of them, as the build does (decision 2026-12-20, question 248 (g)).
    /// </summary>
    [Fact]
    public void A_projects_package_finds_the_modules_of_another_it_extends()
    {
        const string more = """
            "version": "1.0.0", "description": "A machine", "cpu": "nmos6502", "load": "$1001",
            "memory": { "program": [ "$1001..=$1DFF" ], "zeropage": [ "$02..=$8F" ] },
            "file": { "writer": "prg", "extension": ".prg" }, "labels": "vice"
            """;
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "vendor", "vic20"));
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "vendor", "vicplus"));
        Write(Path.Combine("vendor", "vic20", "platform.json"), $$"""{ "name": "vic20", "title": "VIC-20", {{more}} }""");
        Write(Path.Combine("vendor", "vic20", "vic.grousy"), "module vic(PAGES: u8 = 4)\n");
        Write(Path.Combine("vendor", "vicplus", "platform.json"),
            $$"""{ "name": "vicplus", "title": "VIC+", "extends": "vic20", "variants": { "size": { "small": { "title": "Small" }, "big": { "title": "Big", "parameters": { "vic": { "PAGES": 8 } } } } }, {{more}} }""");
        WriteProject("""{ "platforms": [ "vendor/vic20", "vendor/vicplus" ], "builds": { "big": { "target": "vicplus", "main": "main.grousy", "variants": [ "big" ] } } }""");
        const string source = "import vic\nvar pages: u8\nfn main() { pages = vic.PAGES }\n";
        string uri = Open("main.grousy", source);
        Assert.Equal("", string.Join("\n", Diagnostics(uri).Select(d => (string)d["message"]!)));
        Assert.Contains("= 8", Hover(uri, source, "PAGES"));

        // A module of the package that no main file imports is checked alone, with the project's packages too (review p1-followup, finding 2).
        const string alone = "import vic\n/// The pages.\nconst COUNT = vic.PAGES\n";
        uri = Open(Path.Combine("vendor", "vicplus", "plus.grousy"), alone);
        Assert.Equal("", string.Join("\n", Diagnostics(uri).Select(d => (string)d["message"]!)));
        Assert.Contains("= 4", Hover(uri, alone, "PAGES"));
    }

    [Fact]
    public void Hover_on_a_name_in_a_replaced_module_names_the_other_platforms_that_have_it()
    {
        WriteProject(VideoProject);
        WriteVideos("", "c64", "nes");
        Write("util.grousy", "fn clear() { }\n");
        const string source = "import video\nimport util\nfn main() { video.draw_tile(); util.clear() }\n";
        string uri = Open("main.grousy", source);
        Assert.Empty(Diagnostics(uri));
        Assert.EndsWith("Also in: nes", Hover(uri, source, "draw_tile").TrimEnd());
        Assert.DoesNotContain("Also in", Hover(uri, source, "clear"));
    }

    private const string WithDefaults = """
        {
          "main": "main.grousy",
          "output": "game",
          "warnings": "errors",
          "builds": {
            "c64":   { "target": "c64", "description": "the C64 game" },
            "atari": { "target": "atari", "output": "game_atari", "warnings": "off" }
          }
        }
        """;

    [Fact]
    public void A_file_that_is_a_builds_main_file_through_the_top_is_checked_as_that_build()
    {
        WriteProject(WithDefaults);
        string uri = Open("main.grousy", "fn main() { }\n");
        Assert.Empty(Diagnostics(uri));
        Assert.Equal("c64", (string)Status(uri)["build"]!);
        var builds = Request("grousy/builds", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri } })!["builds"]!.AsArray();
        Assert.Equal(["c64", "atari"], builds.Select(b => (string)b!["name"]!));
    }

    [Fact]
    public void Hover_on_a_build_in_the_project_file_shows_its_values_with_the_defaults_applied()
    {
        Write("main.grousy", "fn main() { }\n");
        string uri = Open("grousy.json", WithDefaults);
        Assert.Equal("""
            build `c64`: the C64 game
            - target: c64
            - main: main.grousy
            - files: build/c64/game.prg
            - warnings: errors
            """.ReplaceLineEndings("\n"), Hover(uri, WithDefaults, "\"c64\":", 1).ReplaceLineEndings("\n"));
        Assert.Equal("""
            build `atari`
            - target: atari
            - main: main.grousy
            - files: build/atari/game_atari.xex
            - warnings: off
            """.ReplaceLineEndings("\n"), Hover(uri, WithDefaults, "\"atari\":", 1).ReplaceLineEndings("\n"));
        Assert.Null(Request("textDocument/hover", At(uri, 2, 4)));   // on "output", no build
    }

    private string WriteProject(string json) => Write("grousy.json", json);

    /// <summary>A project with one build of main.grousy for <paramref name="platform"/> (an NROM cartridge on the NES).</summary>
    private string WriteProjectFor(string platform) => WriteProject($$"""
        { "builds": { "{{platform}}": { "target": "{{platform}}", "main": "main.grousy"{{(platform == "nes" ? NromCartridge : "")}} } } }
        """);

    private const string NromCartridge = ", \"cartridge\": { \"board\": \"nrom\", \"options\": [ \"vertical\" ] }";

    private void ProjectChanged(string project) =>
        Notify("workspace/didChangeWatchedFiles", new JsonObject { ["changes"] = new JsonArray(new JsonObject { ["uri"] = Lsp.UriOf(project), ["type"] = 2 }) });
}
