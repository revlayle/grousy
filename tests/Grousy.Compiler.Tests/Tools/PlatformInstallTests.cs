using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using Grousy.Compiler.Syntax;
using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Installing platform packages (spec 13, "Platform packages"; decision 2026-12-15, "installing platform packages"):
/// <c>grousy platform install</c>, <c>uninstall</c> and <c>list</c> in a temporary user folder (the tests' own
/// <c>GROUSY_HOME</c>), and a project's own packages (<c>platforms</c>, spec 12.4).
/// </summary>
[Trait("EveryOs", "true")]
public sealed class PlatformInstallTests : TempFolderTest
{
    private string Home => Path.Combine(_dir.FullName, "home");

    /// <summary>A data-only package in <paramref name="folder"/>: a VIC-20 with a library module of its own.</summary>
    private string Package(string folder = "vic20", string name = "vic20", string version = "1.0.0", string module = "const SCREEN = $1E00", string writer = "prg", string more = "")
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.FullName, folder));
        File.WriteAllText(Path.Combine(dir.FullName, "platform.json"), $$"""
            {
              "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/platform-1.json",
              "name": "{{name}}", "version": "{{version}}", "title": "VIC-20", "description": "Commodore VIC-20, unexpanded",
              "cpu": "nmos6502", "load": "$1001",
              "memory": { "program": [ "$1001..=$1DFF" ], "zeropage": [ "$02..=$8F" ], "volatile": [ "$9000..=$9FFF" ] },
              "encoding": "petscii", "file": { "writer": "{{writer}}", "extension": ".prg" }, "labels": "vice"{{more}}
            }
            """);
        File.WriteAllText(Path.Combine(dir.FullName, "vic.grousy"), $"//! The VIC-20's screen.\n/// The screen's address.\n{module}\n");
        return dir.FullName;
    }

    private (int Code, string Output, string Error) Grousy(params string[] args)
    {
        var (output, error) = (new StringWriter(), new StringWriter());
        int code = Cli.Run(args, output, error, Home);
        return (code, output.ToString(), error.ToString());
    }

    [Fact]
    public void A_package_installs_builds_lists_and_uninstalls()
    {
        var (code, output, error) = Grousy("platform", "install", Package());
        Assert.True(code == 0, error);
        Assert.Contains("Installed vic20 1.0.0 (VIC-20)", output);
        Assert.True(File.Exists(Path.Combine(Home, "platforms", "vic20", "platform.json")));

        // The help lists it with the built-in platforms (spec 13: the help uses the same lookup).
        Assert.Contains("nes (NES; the build names the board) or vic20 (Commodore VIC-20, unexpanded)", System.Text.RegularExpressions.Regex.Replace(Grousy("--help").Output, @"\s+", " "));

        (_, output, _) = Grousy("platform", "list");
        Assert.Contains("c64", output);
        Assert.Matches(@"vic20\s+VIC-20\s+1\.0\.0\s+installed", output);

        // In a folder of its own: beside the package's folder, vic20/ would be the program's platform folder (spec 2.2).
        string source = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir.FullName, "src")).FullName, "hello.grousy");
        File.WriteAllText(source, "import vic\nvar at: u16\nfn main() { at = vic.SCREEN }\n");
        (code, _, error) = Grousy("--target", "vic20", source);
        Assert.True(code == 0, error);
        var prg = File.ReadAllBytes(Path.ChangeExtension(source, ".prg"));
        Assert.Equal([0x01, 0x10], prg[..2]);       // loaded at $1001

        (code, output, _) = Grousy("platform", "uninstall", "vic20");
        Assert.Equal(0, code);
        Assert.Contains("Uninstalled vic20 1.0.0", output);
        (code, _, error) = Grousy("--target", "vic20", source);
        Assert.Equal(1, code);
        Assert.Contains("Unknown target 'vic20'. Use --target c64, --target atari, --target apple2 or --target nes", error);
    }

    [Fact]
    public void Installing_over_an_installed_package_replaces_it_and_prints_both_versions()
    {
        Assert.Equal(0, Grousy("platform", "install", Package()).Code);
        var (code, output, _) = Grousy("platform", "install", Package("vic20-new", version: "1.1.0"));
        Assert.Equal(0, code);
        Assert.Contains("Replaced vic20 1.0.0 with 1.1.0", output);
        Assert.Equal("1.1.0", PlatformCatalog.Installed(Home).ByName("vic20")!.Version);
    }

    [Fact]
    public void A_zip_installs_and_list_json_gives_the_same_as_data()
    {
        string zip = Path.Combine(_dir.FullName, "vic20.zip");
        ZipFile.CreateFromDirectory(Package(), zip, CompressionLevel.Fastest, includeBaseDirectory: true);
        Assert.Equal(0, Grousy("platform", "install", zip).Code);
        var (code, output, _) = Grousy("platform", "list", "--json");
        Assert.Equal(0, code);
        var platforms = JsonDocument.Parse(output).RootElement.GetProperty("platforms").EnumerateArray().ToList();
        Assert.Equal(["c64", "atari", "apple2", "nes", "vic20"], platforms.Select(p => p.GetProperty("name").GetString()));
        var vic = platforms[^1];
        Assert.Equal(("installed", "1.0.0", false), (vic.GetProperty("source").GetString(), vic.GetProperty("version").GetString(), vic.GetProperty("dll").GetBoolean()));
        Assert.Equal("built-in", platforms[0].GetProperty("source").GetString());
    }

    [Fact]
    public void A_package_with_a_dll_is_installed_with_a_notice()
    {
        string package = WithSamplePlugin(Package(writer: "sample.tagged", more: Plugin));
        var (code, output, error) = Grousy("platform", "install", package);
        Assert.True(code == 0, error);
        Assert.Contains("vic20 carries a DLL, which runs inside the compiler when you build for it", output);
        Assert.Contains("installed, carries a DLL", Grousy("platform", "list").Output);
    }

    /// <summary>
    /// <c>extends</c> (decision 2026-12-15, "extends inherits the library only"): a program for the package finds the package's
    /// own modules first, then its parent's; install needs the parent installed, and uninstall keeps a parent while a package
    /// extends it.
    /// </summary>
    [Fact]
    public void A_package_extends_its_parents_library_and_install_and_uninstall_check_the_parent()
    {
        string parent = Package();
        File.WriteAllText(Path.Combine(parent, "colours.grousy"), "//! Colours.\n/// Black.\nconst BLACK = 6\n");
        string child = Package("vicplus", "vicplus", module: "const SCREEN = $1000", more: """, "extends": "vic20" """);
        var (code, output, _) = Grousy("platform", "install", child, "--json");
        Assert.Equal(1, code);
        Assert.Contains("E0907", output);

        Assert.Equal(0, Grousy("platform", "install", parent).Code);
        var (installed, _, error) = Grousy("platform", "install", child);
        Assert.True(installed == 0, error);
        var catalog = PlatformCatalog.Installed(Home);
        var result = GrousyCompiler.Compile("import vic\nimport colours\ndata d: [u8; 2] = [(vic.SCREEN >> 8) as u8, colours.BLACK]\nfn main() { }\n",
            new() { Platform = catalog.ByName("vicplus")!, Platforms = catalog });
        int at = result.Symbols["d"];
        var (start, bytes) = result.Segments.First(s => s.Address <= at && at < s.Address + s.Bytes.Length);
        // The package's own vic (SCREEN $1000, not the parent's $1E00), and the parent's colours.
        Assert.Equal((0x10, 6), ((int)bytes[at - start], (int)bytes[at - start + 1]));

        (code, output, _) = Grousy("platform", "uninstall", "vic20", "--json");
        Assert.Equal(1, code);
        Assert.Contains("E0909", output);
        Assert.Equal(0, Grousy("platform", "uninstall", "vicplus").Code);
        Assert.Equal(0, Grousy("platform", "uninstall", "vic20").Code);
    }

    /// <summary>A project's package that extends a package neither installed nor the project's is an error at its <c>extends</c>.</summary>
    [Fact]
    public void A_project_package_needs_its_parent()
    {
        Package("vicplus", "vicplus", more: """, "extends": "vic21" """);
        File.WriteAllText(Path.Combine(_dir.FullName, "main.grousy"), "fn main() { }\n");
        string path = Path.Combine(_dir.FullName, "grousy.json");
        File.WriteAllText(path, """{ "platforms": [ "vicplus" ], "builds": { "a": { "target": "vicplus", "main": "main.grousy" } } }""");
        var e = Assert.Throws<CompileError>(() => Projects.Project.Read(path));
        Assert.Equal("E0910", e.Parts.Code);
        Assert.EndsWith("platform.json", e.Pos.File);
    }

    /// <summary>
    /// A package further up the chain is missing (its folder deleted by hand): verify, install and a build give the error at the
    /// <c>extends</c> that names it, and so does a project (review p1-followup, finding 1).
    /// </summary>
    [Fact]
    public void A_package_whose_grandparent_is_missing_is_an_error()
    {
        const string sets = """, "extends": "mid", "variants": { "size": { "small": { "title": "Small" }, "big": { "title": "Big", "parameters": { "nope": { "P": 5 } } } } } """;
        Assert.Equal(0, Grousy("platform", "install", Package("vic20")).Code);
        Assert.Equal(0, Grousy("platform", "install", Package("mid", "mid", more: """, "extends": "vic20" """)).Code);
        Assert.Equal(0, Grousy("platform", "install", Package("kid", "kid", more: """, "extends": "mid" """)).Code);
        string kid = Package("kid", "kid", more: sets);
        Assert.Contains("E0898", Grousy("platform", "install", kid, "--json").Output);
        Directory.Delete(Path.Combine(Home, "platforms", "vic20"), recursive: true);

        const string problem = "The package mid extends 'vic20', which is not installed. Install vic20 first, then kid";
        var (code, output, _) = Trimmed(Grousy("platform", "verify", "kid"));
        Assert.Equal(1, code);
        Assert.Matches(@"\Akid  1\.0\.0  failed: .*mid.platform\.json:6:\d+: " + problem, output);
        foreach (string[] args in new[] { new[] { "platform", "install", kid }, ["--target", "kid", Source()] })
        {
            (code, _, var error) = Grousy(args);
            Assert.Equal(1, code);
            Assert.Contains(problem, error);
        }

        // In a project: one error, for the project's own packages and for one that extends an installed package.
        foreach (string platforms in new[] { """[ "kid", "mid" ]""", """[ "kid" ]""" })
        {
            string path = Path.Combine(_dir.FullName, "grousy.json");
            File.WriteAllText(Path.Combine(_dir.FullName, "main.grousy"), "fn main() { }\n");
            File.WriteAllText(path, $$"""{ "platforms": {{platforms}}, "builds": { "a": { "target": "kid", "main": "main.grousy" } } }""");
            var only = Assert.Single(Assert.Throws<CompileError>(() => Projects.Project.Read(path, PlatformCatalog.Installed(Home))).All);
            Assert.Equal(("E0910", "The package mid extends 'vic20', which is neither installed nor one of the project's packages. Install vic20, or add its folder to \"platforms\""), (only.Parts.Code, only.Description));
            Assert.EndsWith(Path.Combine("mid", "platform.json"), only.Pos.File);
        }
    }

    /// <summary>A project shows every error of a package's platform.json, as install does (review p1-followup, finding 3).</summary>
    [Theory]
    [InlineData(""", "extends": "vic20", "variants": { "size": { "small": { "title": "Small" }, "big": { "title": "Big", "parameters": { "nope": { "P": 5 }, "mem2": { "Z": 7, "W": 1 } } } } } """, "E0898 E0899 E0899")]
    [InlineData(""", "extends": "vic20", "nope": 1, "colour": 2 """, "E0827 E0827")]
    public void A_project_gives_every_error_of_its_packages(string more, string codes)
    {
        string parent = Package();
        File.WriteAllText(Path.Combine(parent, "mem2.grousy"), "module mem2(PAGES: u8 = 4)\n");
        Assert.Equal(0, Grousy("platform", "install", parent).Code);
        string child = Package("vicplus", "vicplus", more: more);
        var installed = JsonDocument.Parse(Grousy("platform", "install", child, "--json").Output).RootElement.GetProperty("diagnostics").EnumerateArray();
        Assert.Equal(codes, string.Join(" ", installed.Select(d => d.GetProperty("code").GetString())));

        File.WriteAllText(Path.Combine(_dir.FullName, "main.grousy"), "fn main() { }\n");
        string path = Path.Combine(_dir.FullName, "grousy.json");
        File.WriteAllText(path, """{ "platforms": [ "vicplus" ], "builds": { "a": { "target": "vicplus", "main": "main.grousy" } } }""");
        var errors = Assert.Throws<CompileError>(() => Projects.Project.Read(path, PlatformCatalog.Installed(Home))).All;
        // A package that does not read is no target either, which is E0794 in grousy.json.
        Assert.Equal(codes, string.Join(" ", errors.Where(e => e.Parts.Code != "E0794").Select(e => e.Parts.Code)));
    }

    private const string Plugin = """, "plugin": "Grousy.TestPlugin.dll" """;

    /// <summary>Copies PackagePluginTests' sample plug-in into <paramref name="package"/>, or <paramref name="dll"/> as its file when given.</summary>
    private static string WithSamplePlugin(string package, string? dll = null)
    {
        File.Copy(dll ?? Path.Combine(AppContext.BaseDirectory, "test-plugin", "Grousy.TestPlugin.dll"), Path.Combine(package, "Grousy.TestPlugin.dll"));
        return package;
    }

    /// <summary>
    /// Install loads the package's plug-in and checks each writer and routine the description names, with its settings, and the
    /// parts of .NET the plug-in uses (decision 2026-12-16, question 239 (b), (d)); a refused package is not copied.
    /// </summary>
    [Theory]
    [InlineData("tap", "", false, "E0877", "Unknown file.writer 'tap'.")]
    [InlineData("prg", """, "boards": { "md": { "rom": [ "$8000..=$9FFF" ], "variables": "$1200..=$1DFF", "file": { "writer": "tap", "extension": ".tap" } } }""", false, "E0877", "Unknown boards.md.file.writer 'tap'.")]
    [InlineData("prg", """, "run": { "routines": { "$FFD2": { "routine": "sample.beep" } } }""", true, "E0878", "Unknown run.routines.$FFD2.routine 'sample.beep'.")]
    [InlineData("prg", """, "run": { "routines": { "$FFD2": { "routine": "sample.answer", "message": "no" } } }""", true, "E0841", "")]
    [InlineData("prg", """, "run": { "routines": { "$FFD2": { "routine": "stop" } } }""", false, "E0874", "")]
    public void Install_checks_the_names_the_plugins_provide(string writer, string run, bool dll, string code, string problem)
    {
        string package = Package(writer: writer, more: run + (dll ? Plugin : ""));
        if (dll) WithSamplePlugin(package);
        var (exit, output, _) = Grousy("platform", "install", package, "--json");
        Assert.Equal(1, exit);
        var d = JsonDocument.Parse(output).RootElement.GetProperty("diagnostics").EnumerateArray().First();
        Assert.Equal(code, d.GetProperty("code").GetString());
        if (problem != "") Assert.StartsWith(problem, d.GetProperty("message").GetString());
        Assert.False(Directory.Exists(Path.Combine(Home, "platforms", "vic20")));
    }

    [Fact]
    public void Install_refuses_a_plugin_that_does_not_load_or_uses_parts_of_net_the_release_does_not_keep()
    {
        // The compiler's own DLL as a plug-in: it uses files, among much else; read, not run.
        string package = WithSamplePlugin(Package(more: Plugin), Path.Combine(AppContext.BaseDirectory, "Grousy.Compiler.dll"));
        var (code, _, error) = Grousy("platform", "install", package);
        Assert.Equal(1, code);
        Assert.Matches(@"platform\.json:6:\d+: error: The plug-in Grousy\.TestPlugin\.dll uses .+, which the released compiler does not keep\.", error);

        package = Package("broken", more: Plugin);
        File.WriteAllText(Path.Combine(package, "Grousy.TestPlugin.dll"), "not a DLL");
        (code, _, error) = Grousy("platform", "install", package);
        Assert.Equal(1, code);
        Assert.Contains("error: The plug-in Grousy.TestPlugin.dll in ", error);
        Assert.False(Directory.Exists(Path.Combine(Home, "platforms", "vic20")));
    }

    /// <summary>
    /// <c>grousy platform verify [name]</c> (decision 2026-12-20, "platform verify") runs install's checks again: every package that
    /// passes is ok, one that no longer does gives its first error and exit code 1, and nothing in the folders changes.
    /// </summary>
    [Fact]
    public void Verify_checks_the_installed_packages_again()
    {
        Assert.Equal((0, "No packages are installed.", ""), Trimmed(Grousy("platform", "verify")));
        Assert.Equal(0, Grousy("platform", "install", Package()).Code);
        Assert.Equal(0, Grousy("platform", "install", Package("vicplus", "vicplus", version: "2.0.0", more: """, "extends": "vic20" """)).Code);
        Assert.Equal((0, "vic20    1.0.0  ok\nvicplus  2.0.0  ok", ""), Trimmed(Grousy("platform", "verify")));
        Assert.Equal((0, "vicplus  2.0.0  ok", ""), Trimmed(Grousy("platform", "verify", "vicplus")));

        // Changed in its folder: its library no longer checks, with two errors, of which verify gives the first.
        string module = Path.Combine(Home, "platforms", "vicplus", "vic.grousy");
        File.WriteAllText(module, "const SCREEN = nope\nconst COLOR = nope\n");
        string problem = $"{module}:1:16: ";
        var (code, output, error) = Trimmed(Grousy("platform", "verify"));
        Assert.Equal((1, ""), (code, error));
        Assert.StartsWith($"vic20    1.0.0  ok\nvicplus  2.0.0  failed: {problem}", output);
        Assert.Equal(2, output.Split('\n').Length);
        Assert.Equal(1, Grousy("platform", "verify", "vicplus").Code);
        Assert.Equal(0, Grousy("platform", "verify", "vic20").Code);

        (code, output, _) = Grousy("platform", "verify", "--json");
        Assert.Equal(1, code);
        var json = JsonDocument.Parse(output).RootElement;
        Assert.False(json.GetProperty("ok").GetBoolean());
        var packages = json.GetProperty("platforms").EnumerateArray().ToList();
        Assert.Equal([("vic20", "1.0.0", true), ("vicplus", "2.0.0", false)],
            packages.Select(p => (p.GetProperty("name").GetString()!, p.GetProperty("version").GetString()!, p.GetProperty("ok").GetBoolean())));
        Assert.False(packages[0].TryGetProperty("error", out _));
        Assert.Equal(Path.Combine(Home, "platforms", "vicplus"), packages[1].GetProperty("folder").GetString());
        Assert.StartsWith(problem, packages[1].GetProperty("error").GetString());
        (code, output, _) = Grousy("platform", "verify", "vic20", "--json");
        Assert.True(code == 0 && JsonDocument.Parse(output).RootElement.GetProperty("ok").GetBoolean());
    }

    /// <summary>Each of install's other checks: the description, the parent, a name the plug-ins provide, and a parent's parameters.</summary>
    [Theory]
    [InlineData("vicplus", "\"cpu\": \"nmos6502\"", "\"cpu\": \"z80\"", "vicplus.*platform.json:\\d+:\\d+: .*'z80'")]
    [InlineData("vicplus", "platform-1.json", "platform-2.json", "this compiler reads version 1")]
    [InlineData("vicplus", "\"prg\"", "\"tap\"", "vicplus.*platform.json:\\d+:\\d+: .*'tap'")]
    [InlineData("vicplus", "\"extends\": \"vic20\"", "\"extends\": \"vic21\"", "vicplus.*platform.json:\\d+:\\d+: The package vicplus extends 'vic21', which is not installed")]
    [InlineData("vicplus", "\"PAGES\"", "\"PAGE\"", "vicplus.*platform.json:\\d+:\\d+: The module 'mem2' has no parameter 'PAGE'")]
    [InlineData("vic20", "\"cpu\": \"nmos6502\"", "\"cpu\": \"z80\"", "vic20.*platform.json:\\d+:\\d+: .*'z80'")]     // the parent's error, for both
    public void Verify_finds_what_install_would(string changed, string find, string replace, string problem)
    {
        string parent = Package();
        File.WriteAllText(Path.Combine(parent, "mem2.grousy"), "module mem2(PAGES: u8 = 4)\n");
        Assert.Equal(0, Grousy("platform", "install", parent).Code);
        var (code, _, error) = Grousy("platform", "install", Package("vicplus", "vicplus",
            more: """, "extends": "vic20", "variants": { "size": { "small": { "title": "Small" }, "big": { "title": "Big", "parameters": { "mem2": { "PAGES": 8 } } } } } """));
        Assert.True(code == 0, error);
        string file = Path.Combine(Home, "platforms", changed, "platform.json"), text = File.ReadAllText(file);
        Assert.Contains(find, text);
        File.WriteAllText(file, text.Replace(find, replace));
        (code, var output, _) = Trimmed(Grousy("platform", "verify", "vicplus"));
        Assert.Equal(1, code);
        Assert.Matches(@"\Avicplus\s.*failed: .*" + problem, output);
    }

    /// <summary>
    /// A parameter's value is checked against its type (decision 2026-12-21, question 249 (d)): given by a variant or by a
    /// board's option, for a module of the package or of its parent, at install and at verify, at the value's place.
    /// </summary>
    [Theory]
    [InlineData("PAGES", "300", "is u8 (0 to 255), and 300 does not fit.")]
    [InlineData("PAGES", "-1", "is u8 (0 to 255), and -1 does not fit.")]
    [InlineData("PAGES", "true", "is u8 (0 to 255), and true does not fit.")]
    [InlineData("SCREEN", "65536", "is u16 (0 to 65535), and 65536 does not fit.")]
    [InlineData("LOW", "128", "is i8 (-128 to 127), and 128 does not fit.")]
    [InlineData("OFFSET", "-32769", "is i16 (-32768 to 32767), and -32769 does not fit.")]
    [InlineData("FAST", "1", "is bool (true or false), and 1 does not fit.")]
    [InlineData("PAGES", "255", null)]
    [InlineData("SCREEN", "65535", null)]
    [InlineData("LOW", "-128", null)]
    [InlineData("OFFSET", "32767", null)]
    [InlineData("FAST", "true", null)]
    public void Install_and_verify_check_a_parameters_value_against_its_type(string parameter, string value, string? problem)
    {
        const string module = "module mem2(PAGES: u8 = 4, SCREEN: u16 = 0, LOW: i8 = 0, OFFSET: i16 = 0, FAST: bool = false)\n";
        string parent = Package();
        File.WriteAllText(Path.Combine(parent, "mem2.grousy"), module);
        Assert.Equal(0, Grousy("platform", "install", parent).Code);
        foreach (bool own in new[] { true, false })
            foreach (bool option in new[] { false, true })
            {
                string name = $"kid{(own ? "own" : "")}{(option ? "option" : "")}", sets = $$"""{ "parameters": { "mem2": { "{{parameter}}": @ } } }""";
                string more = (own ? "" : """, "extends": "vic20" """) + (option
                    ? $$""", "boards": { "md": { "rom": [ "$8000..=$9FFF" ], "variables": "$1200..=$1DFF", "file": { "writer": "raw", "extension": ".bin" }, "options": { "size": { "small": { }, "big": {{sets}} } } } }"""
                    : $$""", "variants": { "size": { "small": { "title": "Small" }, "big": {{sets.Replace("{ \"parameters\"", "{ \"title\": \"Big\", \"parameters\"")}} } }""");
                string WithValue(string v)
                {
                    string package = Package(name, name, more: more.Replace("@", v));
                    if (own) File.WriteAllText(Path.Combine(package, "mem2.grousy"), module);
                    return package;
                }
                string good = parameter == "FAST" ? "false" : "7";
                var (code, output, error) = Grousy("platform", "install", WithValue(good));
                Assert.True(code == 0, error);

                // The installed package, changed to the value; then install of a package that has it.
                string source = WithValue(value), text = File.ReadAllText(Path.Combine(source, "platform.json"));
                File.WriteAllText(Path.Combine(Home, "platforms", name, "platform.json"), text);
                var verify = Trimmed(Grousy("platform", "verify", name));
                (code, output, _) = Grousy("platform", "install", source, "--json");
                Assert.Equal(problem is null ? 0 : 1, code);
                Assert.Equal(problem is null ? 0 : 1, verify.Code);
                if (problem is null) continue;
                var d = Assert.Single(JsonDocument.Parse(output).RootElement.GetProperty("diagnostics").EnumerateArray());
                Assert.Equal("E0946", d.GetProperty("code").GetString());
                Assert.StartsWith($"The parameter '{parameter}' of the module 'mem2' {problem}", d.GetProperty("message").GetString());
                string line = text.ReplaceLineEndings("\n").Split('\n')[d.GetProperty("line").GetInt32() - 1];
                Assert.StartsWith(value, line[(d.GetProperty("column").GetInt32() - 1)..]);
                Assert.Contains($"platform.json:{d.GetProperty("line").GetInt32()}:{d.GetProperty("column").GetInt32()}: The parameter '{parameter}'", verify.Output);
            }
    }

    [Fact]
    public void Verify_names_an_installed_package()
    {
        Assert.Equal((1, "", "No platform 'pet' is installed. Write grousy platform list to see the installed platforms"), Trimmed(Grousy("platform", "verify", "pet")));
        Assert.Equal((1, "", "'c64' ships with Grousy, and verify checks installed packages. Name a package that grousy platform list shows as installed"), Trimmed(Grousy("platform", "verify", "c64")));
        Assert.Contains("E0860", Grousy("platform", "verify", "pet", "--json").Output);
        Assert.Contains("E0944", Grousy("platform", "verify", "c64", "--json").Output);
    }

    private static (int Code, string Output, string Error) Trimmed((int Code, string Output, string Error) r) =>
        (r.Code, r.Output.ReplaceLineEndings("\n").Trim(), r.Error.ReplaceLineEndings("\n").Trim());

    [Fact]
    public void Each_error_of_the_platform_command_has_its_code()
    {
        Assert.Contains("E0855", Grousy("platform", "upgrade", "--json").Output);
        Assert.Contains("E0856", Grousy("platform", "install", _dir.FullName, "--json").Output);
        Assert.Contains("E0857", Grousy("platform", "install", Package("c64copy", name: "c64"), "--json").Output);
        Assert.Contains("E0858", Grousy("platform", "install", Package("broken", module: "const SCREEN = nope"), "--json").Output);
        Assert.Contains("E0859", Grousy("platform", "uninstall", "nes", "--json").Output);
        Assert.Contains("E0860", Grousy("platform", "uninstall", "pet", "--json").Output);
        // A name that breaks the rule for platform names (spec 12.4, question 236) is the description's error.
        Assert.Contains("E0833", Grousy("platform", "install", Package("Vic", name: "Vic20"), "--json").Output);
        Assert.False(Directory.Exists(Path.Combine(Home, "platforms", "Vic20")));
    }

    [Fact]
    public void A_built_in_name_is_refused_and_a_broken_installed_package_is_reported()
    {
        var (code, _, error) = Grousy("platform", "install", Package("c64copy", name: "c64"));
        Assert.Equal(1, code);
        Assert.Equal("'c64' is a platform that ships with Grousy. Rename the package: a changed copy of a built-in platform is a package of its own name", error.Trim());

        // A package broken after its install: a build for it names its error.
        Break();
        (code, _, error) = Grousy("--target", "vic20", Source());
        Assert.Equal(1, code);
        Assert.Contains("platform.json:1:1: error: platform.json has no 'title'.", error);
    }

    // ---------- An installed package with errors (review P1, finding 5) ----------

    /// <summary>Installs vic20, then breaks its platform.json.</summary>
    private void Break()
    {
        Assert.Equal(0, Grousy("platform", "install", Package()).Code);
        File.WriteAllText(Path.Combine(Home, "platforms", "vic20", "platform.json"), """{ "name": "vic20" }""");
    }

    /// <summary>An empty program in a folder of its own.</summary>
    private string Source()
    {
        string source = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir.FullName, "src")).FullName, "hello.grousy");
        File.WriteAllText(source, "fn main() { }\n");
        return source;
    }

    [Fact]
    public void A_broken_installed_package_stops_only_the_builds_that_need_it()
    {
        Assert.Equal(0, Grousy("platform", "install", Package()).Code);
        Assert.Equal(0, Grousy("platform", "install", Package("vicplus", "vicplus", more: """, "extends": "vic20" """)).Code);
        Break();
        foreach (var args in new[] { new[] { "--target", "c64", Source() }, ["run", "--target", "c64", Source()] })
        {
            var (code, _, error) = Grousy(args);
            Assert.True(code == 0, error);
        }

        // Its own build, one for a package that extends it, a bench, and a project's.
        foreach (string target in new[] { "vic20", "vicplus" })
        {
            var (code, _, error) = Grousy("--target", target, Source());
            Assert.Equal(1, code);
            Assert.Contains("platform.json has no 'title'.", error);
        }
        Assert.Contains("E0828", Grousy("bench", "--target", "vic20", "--code", "", "--json").Output);
        string project = Path.Combine(_dir.FullName, "src", "grousy.json");
        File.WriteAllText(project, """{ "builds": { "a": { "target": "vic20", "main": "hello.grousy" } } }""");
        Assert.Contains("E0828", Grousy(project, "--json").Output);
        File.WriteAllText(project, """{ "builds": { "a": { "target": "c64", "main": "hello.grousy" } } }""");
        Assert.Equal(0, Grousy(project).Code);
    }

    [Fact]
    public void A_broken_installed_package_is_listed_and_can_be_uninstalled()
    {
        Break();
        var (code, output, _) = Grousy("platform", "list");
        Assert.Equal(0, code);
        Assert.Matches(@"vic20\s+installed, broken: .*platform\.json:1:1: platform\.json has no 'title'\.", output);
        var vic = JsonDocument.Parse(Grousy("platform", "list", "--json").Output).RootElement.GetProperty("platforms").EnumerateArray().Last();
        Assert.Equal(("vic20", "installed"), (vic.GetProperty("name").GetString(), vic.GetProperty("source").GetString()));
        Assert.Contains("platform.json has no 'title'.", vic.GetProperty("error").GetString());

        (code, output, _) = Grousy("platform", "uninstall", "vic20");
        Assert.Equal((0, "Uninstalled vic20"), (code, output.Trim()));
        Assert.False(Directory.Exists(Path.Combine(Home, "platforms", "vic20")));
    }

    [Fact]
    public void A_good_package_installs_over_a_broken_one_and_beside_it()
    {
        Break();
        var (code, output, error) = Grousy("platform", "install", Package("other", "pet"));
        Assert.True(code == 0, error);
        // A package that extends the broken one gives the broken one's errors.
        (code, _, error) = Grousy("platform", "install", Package("vicplus", "vicplus", more: """, "extends": "vic20" """));
        Assert.Equal(1, code);
        Assert.Contains("platform.json has no 'title'.", error);
        (code, output, error) = Grousy("platform", "install", Package("vic20-new", version: "1.1.0"));
        Assert.True(code == 0, error);
        Assert.StartsWith("Replaced vic20, whose platform.json had errors, with 1.1.0 in ", output);
        Assert.Equal("1.1.0", PlatformCatalog.Installed(Home).ByName("vic20")!.Version);
    }

    // ---------- Copying a package (review P1, findings 4 and 8) ----------

    [Fact]
    public void Installing_a_package_from_its_installed_folder_keeps_it()
    {
        Assert.Equal(0, Grousy("platform", "install", Package()).Code);
        string installed = Path.Combine(Home, "platforms", "vic20");
        File.WriteAllText(Path.Combine(installed, "vic.grousy"), "//! Edited.\n/// The screen's address.\nconst SCREEN = $1000\n");
        var (code, output, error) = Grousy("platform", "install", installed);
        Assert.True(code == 0, error);
        Assert.Contains("Replaced vic20 1.0.0 with 1.0.0", output);
        Assert.Contains("$1000", File.ReadAllText(Path.Combine(installed, "vic.grousy")));
        Assert.NotNull(PlatformCatalog.Installed(Home).ByName("vic20"));
        Assert.Equal(["platforms"], Directory.GetFileSystemEntries(Home).Select(Path.GetFileName));     // nothing of the copy is left
    }

    [Fact]
    public void A_copy_that_fails_keeps_the_old_package_and_is_no_internal_error()
    {
        Assert.Equal(0, Grousy("platform", "install", Package()).Code);
        string package = Package("vic20-new", version: "1.1.0"), locked = Path.Combine(package, "notes.txt");
        // A file that cannot be copied: open in another program on Windows, not readable elsewhere.
        using (new FileStream(locked, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(locked, UnixFileMode.None);
            var (code, output, _) = Grousy("platform", "install", package, "--json");
            Assert.Equal(1, code);
            Assert.Contains("E0937", output);
        }
        Assert.Equal("1.0.0", PlatformCatalog.Installed(Home).ByName("vic20")!.Version);
        Assert.Equal(["platforms"], Directory.GetFileSystemEntries(Home).Select(Path.GetFileName));
    }

    // ---------- Packages with read-only and open files (the follow-up review of P1, finding 1) ----------

    /// <summary>A package with a read-only file in a folder, as git makes its object files, is replaced and uninstalled whole.</summary>
    [Fact]
    public void A_package_with_a_read_only_file_installs_again_and_uninstalls()
    {
        string package = Package(), git = Path.Combine(Directory.CreateDirectory(Path.Combine(package, ".git", "objects")).FullName, "a1b2");
        File.WriteAllText(git, "object");
        File.SetAttributes(git, FileAttributes.ReadOnly);
        try
        {
            foreach (string expected in new[] { "Installed vic20 1.0.0", "Replaced vic20 1.0.0 with 1.0.0" })
            {
                var (code, output, error) = Grousy("platform", "install", package);
                Assert.Equal((0, ""), (code, error));
                Assert.StartsWith(expected, output);
                Assert.True(File.Exists(Path.Combine(Home, "platforms", "vic20", ".git", "objects", "a1b2")));
                Assert.Equal(["platforms"], Directory.GetFileSystemEntries(Home).Select(Path.GetFileName));
            }
            var (removed, _, problem) = Grousy("platform", "uninstall", "vic20");
            Assert.Equal((0, ""), (removed, problem));
            Assert.Equal(["platforms"], Directory.GetFileSystemEntries(Home).Select(Path.GetFileName));
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(Home, "platforms")));
        }
        finally { File.SetAttributes(git, FileAttributes.Normal); }
    }

    /// <summary>On Windows, where an open file keeps its folder in place: uninstall and install are errors, and the package stays whole.</summary>
    [Fact]
    public void A_package_with_an_open_file_stays_whole()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal(0, Grousy("platform", "install", Package()).Code);
        string installed = Path.Combine(Home, "platforms", "vic20");
        using (File.OpenRead(Path.Combine(installed, "vic.grousy")))
        {
            var (code, output, _) = Grousy("platform", "uninstall", "vic20", "--json");
            Assert.Equal(1, code);
            Assert.Contains("E0939", output);
            (code, output, _) = Grousy("platform", "install", Package("vic20-new", version: "1.1.0"), "--json");
            Assert.Equal(1, code);
            Assert.Contains("E0937", output);
            Assert.Equal("1.0.0", PlatformCatalog.Installed(Home).ByName("vic20")!.Version);
            Assert.Equal(["platform.json", "vic.grousy"], Directory.GetFileSystemEntries(installed).Select(Path.GetFileName).Order());
            Assert.Equal(["platforms"], Directory.GetFileSystemEntries(Home).Select(Path.GetFileName));
        }
        Assert.Equal(0, Grousy("platform", "uninstall", "vic20").Code);
    }

    /// <summary>
    /// On Windows, a loaded DLL lets its folder move and not be deleted: the install and the uninstall have succeeded, and a
    /// line names the folder that is left.
    /// </summary>
    [Theory]
    [InlineData("install", "Replaced vic20 1.0.0 with 1.1.0")]
    [InlineData("uninstall", "Uninstalled vic20 1.0.0")]
    public void An_old_folder_that_cannot_be_deleted_is_named_and_is_no_failure(string command, string expected)
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal(0, Grousy("platform", "install", WithSamplePlugin(Package())).Code);
        nint dll = NativeLibrary.Load(Path.Combine(Home, "platforms", "vic20", "Grousy.TestPlugin.dll"));
        try
        {
            var (code, output, error) = Grousy("platform", command, command == "install" ? Package("vic20-new", version: "1.1.0") : "vic20");
            Assert.Equal(0, code);
            Assert.StartsWith(expected, output);
            string left = Assert.Single(Directory.GetDirectories(Home), d => Path.GetFileName(d) != "platforms");
            Assert.StartsWith($"The folder {left} could not be deleted: ", error);
        }
        finally { NativeLibrary.Free(dll); }
        Assert.Equal(command == "install" ? "1.1.0" : null, PlatformCatalog.Installed(Home).ByName("vic20")?.Version);
    }

    // ---------- The second follow-up review of P1 (findings 1, 2 and 4) ----------

    /// <summary>A file of the current folder with a module's name is no file of the package's: the package installs, and is no program there.</summary>
    [Fact]
    public void Installing_a_package_ignores_the_files_of_the_current_folder()
    {
        string module = "vic_" + Guid.NewGuid().ToString("N")[..8], package = Package();
        File.WriteAllText(Path.Combine(package, module + ".grousy"), "//! Colours.\n/// Black.\nconst BLACK = 0\n");
        // In a folder named after another platform, which a program's folder may not be.
        string nes = Path.Combine(_dir.FullName, "nes"), here = Path.Combine(Environment.CurrentDirectory, module + ".grousy");
        Directory.Move(package, nes);
        File.WriteAllText(here, "const OTHER = nope\n");
        try
        {
            var (code, _, error) = Grousy("platform", "install", nes);
            Assert.Equal((0, ""), (code, error));
        }
        finally { File.Delete(here); }
    }

    /// <summary>A package folder that is read-only itself is deleted too. On Windows; elsewhere such a folder cannot be moved.</summary>
    [Fact]
    public void A_read_only_package_folder_is_replaced_and_uninstalled_whole()
    {
        if (!OperatingSystem.IsWindows()) return;
        string package = Package(), installed = Path.Combine(Home, "platforms", "vic20");
        Assert.Equal(0, Grousy("platform", "install", package).Code);
        foreach (string[] args in new[] { new[] { "platform", "install", package }, ["platform", "uninstall", "vic20"] })
        {
            File.SetAttributes(installed, FileAttributes.Directory | FileAttributes.ReadOnly);
            var (code, _, error) = Grousy(args);
            foreach (var left in Directory.GetDirectories(Home).SelectMany(d => new DirectoryInfo(d).EnumerateDirectories("*", SearchOption.AllDirectories).Append(new(d))))
                left.Attributes = FileAttributes.Directory;     // so that the test's folder can be deleted when this fails
            Assert.Equal((0, ""), (code, error));
            Assert.Equal(["platforms"], Directory.GetFileSystemEntries(Home).Select(Path.GetFileName));
        }
    }

    [Theory]
    [InlineData("", "platform.json is empty. Write an object with 'name', 'title' and the other fields of a platform")]
    [InlineData("{ \"name\" \"vic20\" }", "platform.json is not valid JSON: ")]
    [InlineData("{ \"name\": \"vic20\", }", "platform.json has a comma after its last field or item")]
    public void A_platform_json_that_is_no_json_is_named(string text, string expected)
    {
        string package = Package();
        File.WriteAllText(Path.Combine(package, "platform.json"), text);
        var (code, _, error) = Grousy("platform", "install", package);
        Assert.Equal(1, code);
        Assert.Contains("error: " + expected, error);
    }

    [Fact]
    public void A_file_that_is_not_a_zip_is_an_error()
    {
        string zip = Path.Combine(_dir.FullName, "bad.zip");
        File.WriteAllText(zip, "not a zip");
        var (code, _, error) = Grousy("platform", "install", zip);
        Assert.Equal(1, code);
        Assert.Equal($"'{zip}' is not a .zip file, or it is damaged. Name a platform package: a folder or a .zip with platform.json", error.Trim());
        Assert.Contains("E0936", Grousy("platform", "install", zip, "--json").Output);
    }

    /// <summary>
    /// A package whose every program is a cartridge installs (roadmap P1; decision 2026-12-15, question 238 (f)): each module
    /// is checked in a build for a board. Here a copy of the NES's.
    /// </summary>
    [Fact]
    public void A_package_whose_every_program_is_a_cartridge_installs()
    {
        string package = Directory.CreateDirectory(Path.Combine(_dir.FullName, "nes2")).FullName;
        foreach (var file in Directory.GetFiles(Targets.Nes.Folder)) File.Copy(file, Path.Combine(package, Path.GetFileName(file)));
        string json = Path.Combine(package, "platform.json");
        File.WriteAllText(json, File.ReadAllText(json).Replace("\"name\": \"nes\"", "\"name\": \"nes2\""));
        // A module that needs a board's module, which the first board does not have.
        File.WriteAllText(Path.Combine(package, "music.grousy"), "//! Music in a bank.\nimport mmc1\n/// Shows bank 1.\nfn show() { mmc1.select(1) }\n");
        var (code, output, error) = Grousy("platform", "install", package);
        Assert.True(code == 0, error);
        Assert.Contains("Installed nes2 1.0.0 (NES)", output);

        // A module with an error of its own is still refused, with that error once.
        File.WriteAllText(Path.Combine(package, "music.grousy"), "//! Music.\n/// A tune.\nconst TUNE = nope\n");
        (code, _, error) = Grousy("platform", "install", package);
        Assert.Equal(1, code);
        Assert.Matches(@"\A.*music\.grousy:3:14: error: 'nope' is not declared[^\n]*\n[^\n]*has errors in its modules", error);
    }

    // ---------- A project's own packages (spec 12.4, platforms) ----------

    private string Project(string platforms)
    {
        File.WriteAllText(Path.Combine(_dir.FullName, "main.grousy"), "import vic\nvar at: u16\nfn main() { at = vic.SCREEN }\n");
        string path = Path.Combine(_dir.FullName, "grousy.json");
        File.WriteAllText(path, $$"""{ "platforms": {{platforms}}, "builds": { "vic": { "target": "vic20", "main": "main.grousy" } } }""");
        return path;
    }

    [Fact]
    public void A_project_builds_for_its_own_package_without_installing_it()
    {
        Package(Path.Combine("vendor", "vic20"));
        var (code, _, error) = Grousy(Project("""[ "vendor/vic20" ]"""));
        Assert.True(code == 0, error);
        Assert.True(File.Exists(Path.Combine(_dir.FullName, "build", "vic", "main.prg")));
        var project = Projects.Project.Read(Path.Combine(_dir.FullName, "grousy.json"));
        Assert.Equal(PackageSource.Project, project.Builds[0].Platform.Source);
    }

    [Fact]
    public void A_project_package_wins_over_an_installed_one_of_its_name()
    {
        Assert.Equal(0, Grousy("platform", "install", Package("installed-vic20", module: "const SCREEN = $1000")).Code);
        Package(Path.Combine("vendor", "vic20"), module: "const SCREEN = $1E00");
        var project = Projects.Project.Read(Project("""[ "vendor/vic20" ]"""), PlatformCatalog.Installed(Home));
        var build = project.Builds[0];
        Assert.Equal(PackageSource.Project, build.Platform.Source);
        var result = GrousyCompiler.Compile(File.ReadAllText(build.Main), new() { SourcePath = build.Main, Build = build });
        Assert.Contains("lda #$1E", result.Listing);
        Assert.DoesNotContain("lda #$10", result.Listing);
    }

    /// <summary>Two project packages that extend each other: E0908, once, at the first one's extends.</summary>
    [Fact]
    public void Project_packages_that_extend_each_other_are_an_error()
    {
        Package(Path.Combine("vendor", "vic20"), more: """, "extends": "vicplus" """);
        Package(Path.Combine("vendor", "vicplus"), "vicplus", more: """, "extends": "vic20" """);
        string project = Project("""[ "vendor/vic20", "vendor/vicplus" ]""");
        var only = Assert.Single(Assert.Throws<CompileError>(() => Projects.Project.Read(project)).All);
        Assert.Equal("E0908", only.Parts.Code);
        Assert.Equal("The package vic20 extends 'vicplus', which leads back to vic20 through the packages it extends. Remove \"extends\" from one of them", only.Description);
        Assert.EndsWith(Path.Combine("vic20", "platform.json"), only.Pos.File);
        Assert.Equal(6, only.Pos.Line);
    }

    /// <summary>Each of a project's packages whose parent is missing has its error, not only the first (review p1-followup-followup, finding 1).</summary>
    [Fact]
    public void A_project_gives_each_package_with_a_missing_parent_its_error()
    {
        Package(Path.Combine("vendor", "a1"), "a1", more: """, "extends": "gone1" """);
        Package(Path.Combine("vendor", "b1"), "b1", more: """, "extends": "gone2" """);
        // Leads to b1's missing parent, which is still one error.
        Package(Path.Combine("vendor", "c1"), "c1", more: """, "extends": "b1" """);
        string project = Project("""[ "vendor/a1", "vendor/b1", "vendor/c1" ]""");
        File.WriteAllText(project, File.ReadAllText(project).Replace("\"vic20\"", "\"c64\""));
        var errors = Assert.Throws<CompileError>(() => Projects.Project.Read(project)).All;
        Assert.Equal(["E0910 The package a1 extends 'gone1'", "E0910 The package b1 extends 'gone2'"],
            errors.Select(e => $"{e.Parts.Code} {e.Description.Split(',')[0]}"));
    }

    /// <summary>A package that leads to a cycle it is not part of: the error names a package of the cycle.</summary>
    [Fact]
    public void A_package_that_leads_to_a_cycle_gives_the_cycles_error()
    {
        Package(Path.Combine("vendor", "kid"), "kid", more: """, "extends": "mid" """);
        Package(Path.Combine("vendor", "mid"), "mid", more: """, "extends": "vic20" """);
        Package(Path.Combine("vendor", "vic20"), more: """, "extends": "mid" """);
        string project = Project("""[ "vendor/kid", "vendor/vic20", "vendor/mid" ]""");
        var only = Assert.Single(Assert.Throws<CompileError>(() => Projects.Project.Read(project)).All);
        Assert.StartsWith("The package vic20 extends 'mid', which leads back to vic20 ", only.Description);
    }

    /// <summary>The same at install: a new version of the parent extends the package that extends it.</summary>
    [Fact]
    public void A_package_that_would_extend_itself_through_an_installed_one_is_refused()
    {
        Assert.Equal(0, Grousy("platform", "install", Package()).Code);
        Assert.Equal(0, Grousy("platform", "install", Package("vicplus", "vicplus", more: """, "extends": "vic20" """)).Code);
        var (code, output, _) = Grousy("platform", "install", Package("vic20-new", more: """, "extends": "vicplus" """), "--json");
        Assert.Equal(1, code);
        Assert.Contains("E0908", output);
    }

    // ---------- --target with a project's packages and variants (spec 12.4; review P1, finding 3) ----------

    private const string Variants = """, "run": { }, "variants": { "memory": { "unexpanded": { "title": "3.5 KB" }, "8k": { "title": "8 KB", "memory": { "program": [ "$1001..=$3FFF" ] } } } }""";

    /// <summary>A project of two builds of one main file, for two variants of its own package, or of the installed one.</summary>
    private string TwoVariants(bool installed)
    {
        string package = Package(Path.Combine("vendor", "vic20"), more: Variants);
        if (installed) Assert.Equal(0, Grousy("platform", "install", package).Code);
        string folder = Directory.CreateDirectory(Path.Combine(_dir.FullName, "game")).FullName;
        File.WriteAllText(Path.Combine(folder, "main.grousy"), "import vic\nvar at: u16\nfn main() { at = vic.SCREEN }\n");
        File.WriteAllText(Path.Combine(folder, "other.grousy"), "fn main() { }\n");
        string path = Path.Combine(folder, "grousy.json");
        File.WriteAllText(path, "{ " + (installed ? "" : """ "platforms": [ "../vendor/vic20" ], """) + """
            "target": "vic20", "main": "main.grousy",
              "builds": { "small": { }, "large": { "variants": [ "8k" ] }, "c64": { "target": "c64", "main": "other.grousy" } } }
            """);
        return path;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Target_chooses_a_projects_builds_for_every_variant(bool installed)
    {
        string project = TwoVariants(installed), main = Path.Combine(Path.GetDirectoryName(project)!, "main.grousy");
        var (code, output, error) = Grousy(project, "--target", "vic20");
        Assert.True(code == 0, error);
        Assert.Contains("small:", output);
        Assert.Contains("large:", output);
        Assert.DoesNotContain("c64:", output);

        // A file that two builds of different variants have as their main file: the error that lists them.
        (code, output, _) = Grousy("--target", "vic20", main, "--json");
        Assert.Equal(1, code);
        Assert.Contains("E0818", output);
        Assert.Contains("small, large", output);
        // grousy bench does not choose one of them either.
        (code, output, _) = Grousy("bench", "--target", "vic20", main, "--json");
        Assert.Equal(1, code);
        Assert.Contains("E0938", output);
        Assert.Contains("small, large", output);

        (code, output, _) = Grousy(project, "--target", "pet", "--json");
        Assert.Equal(1, code);
        Assert.Contains("E0752", output);
        Assert.Contains("--target vic20", output);
    }

    [Fact]
    public void Target_finds_a_projects_own_package_for_a_build_a_run_and_a_bench()
    {
        Package(Path.Combine("vendor", "vic20"), more: Variants);
        string main = Path.Combine(_dir.FullName, "main.grousy");
        File.WriteAllText(Project("""[ "vendor/vic20" ]"""),
            """{ "platforms": [ "vendor/vic20" ], "builds": { "vic": { "target": "vic20", "main": "main.grousy", "variants": [ "8k" ] } } }""");
        foreach (var args in new[] { new[] { "--target", "vic20", main }, ["run", "--target", "vic20", main], ["bench", "--target", "vic20", main] })
        {
            var (code, output, error) = Grousy(args);
            Assert.True(code == 0, string.Join(" ", args) + ": " + output + error);
        }
    }

    [Theory]
    [InlineData("\"vendor\"", "E0852")]
    [InlineData("""[ "vendor/none" ]""", "E0853")]
    [InlineData("""[ "vendor/c64" ]""", "E0854")]
    [InlineData("""[ "vendor/VIC" ]""", "E0833")]
    public void Each_error_of_a_projects_platforms_has_its_code(string platforms, string code)
    {
        Package(Path.Combine("vendor", "c64"), name: "c64");
        Package(Path.Combine("vendor", "VIC"), name: "VIC");
        var e = Assert.Throws<CompileError>(() => Projects.Project.Read(Project(platforms)));
        Assert.Contains(code, e.All.Select(x => x.Parts.Code));
    }
}
