using System.IO.Compression;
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
    private string Package(string folder = "vic20", string name = "vic20", string version = "1.0.0", string module = "const SCREEN = $1E00")
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.FullName, folder));
        File.WriteAllText(Path.Combine(dir.FullName, "platform.json"), $$"""
            {
              "$schema": "https://grousy.dev/schema/platform-1.json",
              "name": "{{name}}", "version": "{{version}}", "title": "VIC-20", "description": "Commodore VIC-20, unexpanded",
              "cpu": "nmos6502", "load": "$1001",
              "memory": { "program": [ "$1001..=$1DFF" ], "zeropage": [ "$02..=$8F" ], "volatile": [ "$9000..=$9FFF" ] },
              "encoding": "petscii", "file": { "writer": "prg", "extension": ".prg" }, "labels": "vice"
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
        string package = Package();
        File.WriteAllBytes(Path.Combine(package, "Vic20.Devices.dll"), [0]);
        var (code, output, _) = Grousy("platform", "install", package);
        Assert.Equal(0, code);
        Assert.Contains("vic20 carries a DLL, which runs inside the compiler when you build for it", output);
        Assert.Contains("installed, carries a DLL", Grousy("platform", "list").Output);
    }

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

        // A package broken after its install: every command that reads the packages names its error.
        Assert.Equal(0, Grousy("platform", "install", Package()).Code);
        File.WriteAllText(Path.Combine(Home, "platforms", "vic20", "platform.json"), """{ "name": "vic20" }""");
        (code, _, error) = Grousy("--target", "c64", Path.Combine(_dir.FullName, "x.grousy"));
        Assert.Equal(1, code);
        Assert.Contains("platform.json:1:1: error: platform.json has no 'title'.", error);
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
