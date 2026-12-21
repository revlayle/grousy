using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The sample platform package, the VIC-20's (<c>examples/packages/</c>), written from the guide's chapter 15 alone (roadmap P1):
/// installed with <c>grousy platform install</c>, built as a project's package, its variants, its plug-in, and the machine
/// itself in VICE. The portable suite runs on it with <c>GROUSY_TARGET=vic20</c> (<see cref="TestTarget.Default"/>).
/// </summary>
[Trait("EveryOs", "true")]
public sealed class SamplePackageTests : TempFolderTest
{
    private static string Hello => Path.Combine(ValidationTests.FindRepositoryFolder("examples"), "packages", "hello");

    /// <summary>The CLI with a user folder of the test's own (<c>GROUSY_HOME</c>).</summary>
    private (int Code, string Output, string Error) Grousy(params string[] args)
    {
        var (output, error) = (new StringWriter(), new StringWriter());
        int code = Cli.Run(args, output, error, Path.Combine(_dir.FullName, "home"));
        return (code, output.ToString().ReplaceLineEndings("\n"), error.ToString());
    }

    /// <summary>The sample program and a project file in the test's folder, with <paramref name="platforms"/> as the project's packages.</summary>
    private string Project(string platforms = "")
    {
        string folder = Directory.CreateDirectory(Path.Combine(_dir.FullName, "hello")).FullName;
        File.Copy(Path.Combine(Hello, "hello.grousy"), Path.Combine(folder, "hello.grousy"));
        string file = Path.Combine(folder, "grousy.json");
        File.WriteAllText(file, $$"""
            { {{platforms}} "target": "vic20", "main": "hello.grousy",
              "builds": { "unexpanded": { }, "expanded": { "variants": [ "8k", "ntsc" ] } } }
            """);
        return file;
    }

    /// <summary>The program's screen in <c>grousy run</c>, from a build: the title, the machine's video standard.</summary>
    private void ExpectScreen(string project, string build, string standard)
    {
        var (code, output, error) = Grousy("run", "--screen", project, build);
        Assert.True(code == 0, error);
        Assert.Contains($"  |{"HELLO, VIC-20",-22}|\n  |{standard,-22}|\n", output);
    }

    [Fact]
    public void The_package_installs_and_builds_for_two_variants()
    {
        var (code, output, error) = Grousy("platform", "install", Targets.SampleFolder);
        Assert.True(code == 0, error);
        Assert.Contains("Installed vic20 1.0.0 (VIC-20)", output);
        Assert.Contains("vic20 carries a DLL", output);

        string project = Project();
        (code, _, error) = Grousy(project);
        Assert.True(code == 0, error);
        string folder = Path.Combine(Path.GetDirectoryName(project)!, "build");
        // Each build's load address and BASIC line: "10 SYS 4109" at $1001, "10 SYS 4621" at $1201.
        Assert.Equal(new byte[] { 0x01, 0x10, 0x0B, 0x10, 0x0A, 0x00, 0x9E, (byte)'4', (byte)'1', (byte)'0', (byte)'9' }, File.ReadAllBytes(Path.Combine(folder, "unexpanded", "hello.prg"))[..11]);
        Assert.Equal(new byte[] { 0x01, 0x12, 0x0B, 0x12, 0x0A, 0x00, 0x9E, (byte)'4', (byte)'6', (byte)'2', (byte)'1' }, File.ReadAllBytes(Path.Combine(folder, "expanded", "hello.prg"))[..11]);
        ExpectScreen(project, "unexpanded", "PAL");
        ExpectScreen(project, "expanded", "NTSC");
        Assert.Equal(0, Grousy("platform", "uninstall", "vic20").Code);
        Assert.NotEqual(0, Grousy(project).Code);
    }

    [Fact]
    public void The_package_builds_as_a_projects_package()
    {
        string project = Project($"\"platforms\": [ {System.Text.Json.JsonSerializer.Serialize(Targets.SampleFolder.Replace('\\', '/'))} ],");
        ExpectScreen(project, "unexpanded", "PAL");
        ExpectScreen(project, "expanded", "NTSC");
    }

    [Theory]
    [InlineData("", 0x1001, 0x1DFF, 0x1E00, 0x9600)]
    [InlineData("3k", 0x0401, 0x1DFF, 0x1E00, 0x9600)]
    [InlineData("8k", 0x1201, 0x3FFF, 0x1000, 0x9400)]
    [InlineData("16k", 0x1201, 0x5FFF, 0x1000, 0x9400)]
    [InlineData("24k", 0x1201, 0x7FFF, 0x1000, 0x9400)]
    public void Each_expansion_moves_the_program_the_screen_and_the_color_ram(string variant, int first, int last, int screen, int color)
    {
        var platform = Targets.Vic20.WithVariants(variant == "" ? [] : [variant]);
        Assert.Equal((first, last), (platform.LoadAddress, platform.RamEnd));
        // The BASIC line's SYS is the address after it.
        Assert.Equal((first + 12).ToString(), System.Text.Encoding.ASCII.GetString([.. platform.Header!.Skip(5).Take(4)]));

        var r = Run.Program("""
            import vic20
            var screen: u16
            var color: u16
            fn main() {
                screen = vic20.SCREEN
                color = vic20.COLOR
                vic20.cursor(2, 3)
                vic20.chrout(65)
            }
            """, platform: platform, standIns: true);
        Assert.Equal((screen, color), ((int)r.U16("screen"), (int)r.U16("color")));
        // CHROUT writes the character and its color where the machine has them.
        Assert.Equal((1, 6), ((int)r.Ram.Bytes[screen + 2 * 22 + 3], (int)r.Ram.Bytes[color + 2 * 22 + 3]));
    }

    [Fact]
    public void The_video_standard_sets_the_timing_a_program_reads()
    {
        const string source = """
            import vic20
            var cycles: u16
            var ntsc: bool
            fn main() {
                cycles = vic20.FRAME_CYCLES
                ntsc = vic20.NTSC
            }
            """;
        var pal = Run.Program(source, platform: Targets.Vic20);
        var ntsc = Run.Program(source, platform: Targets.Vic20.WithVariants(["ntsc"]));
        Assert.Equal((71 * 312, 0), ((int)pal.U16("cycles"), (int)pal.U8("ntsc")));
        Assert.Equal((65 * 261, 1), ((int)ntsc.U16("cycles"), (int)ntsc.U8("ntsc")));
    }

    [Fact]
    public void The_plug_ins_clock_goes_on_at_each_call()
    {
        // Set to $01FFFE as RDTIM returns it, then read twice; a wait of 200 ticks ends.
        var r = Run.Program("""
            import vic20
            fn settim(low: u8 using A, mid: u8 using X, high: u8 using Y) @ $FFDB
            var a: u16
            var b: u16
            fn main() {
                settim($FE, $FF, $01)
                a = vic20.ticks()
                b = vic20.ticks()
                vic20.wait(200)
            }
            """, platform: Targets.Vic20, standIns: true);
        Assert.Equal((0xFFFF, 0x0000), ((int)r.U16("a"), (int)r.U16("b")));
        Assert.Equal(2, r.Ram.Bytes[0xA0]);
    }

    [Theory]
    [InlineData(0xFF, 0xFF, 0x00)]
    [InlineData(0xFB, 0xFF, 0x04)]      // up
    [InlineData(0xD7, 0xFF, 0x28)]      // down and fire
    [InlineData(0xEF, 0x7F, 0x90)]      // left and right
    [InlineData(0x03, 0x00, 0xBC)]      // everything, and bits of the ports that are not the joystick's
    public void Joystick_reads_both_ports(int portA, int portB, int expected)
    {
        var r = Run.Program("import vic20\nvar j: u8\nfn main() { j = vic20.joystick() }", platform: Targets.Vic20,
            setup: ram => (ram.Bytes[0x9111], ram.Bytes[0x9120]) = ((byte)portA, (byte)portB));
        Assert.Equal(expected, r.U8("j"));
        Assert.Equal(0xFF, r.Ram.Bytes[0x9122]);    // the keyboard's columns are outputs again
    }

    [Theory]
    [InlineData("\"variants\": [ \"8k\", \"16k\" ]", "E0902")]
    [InlineData("\"variants\": [ \"32k\" ]", "E0800")]
    public void A_build_names_one_expansion_the_package_has(string variants, string code)
    {
        string project = Project($"\"platforms\": [ {System.Text.Json.JsonSerializer.Serialize(Targets.SampleFolder.Replace('\\', '/'))} ], {variants},");
        var e = Assert.Throws<CompileError>(() => Projects.Project.Read(project));
        Assert.Contains(code, e.All.Select(x => x.Parts.Code));
    }

    [FactWhen("GROUSY_REAL", "it runs the sample package's program in VICE's xvic")]
    public void The_program_shows_its_screen_on_both_machines_in_vice()
    {
        foreach (var (build, standard, machine) in new[] { ("unexpanded", "pal", new[] { "-pal" }), ("expanded", "ntsc", new[] { "-ntsc", "-memory", "8k" }) })
        {
            var made = Projects.Project.Read(Path.Combine(Hello, "grousy.json")).Builds.Single(b => b.Name == build);
            string prg = Path.Combine(_dir.FullName, build + ".prg"), shot = Path.Combine(_dir.FullName, build + ".png");
            File.WriteAllBytes(prg, GrousyCompiler.Compile(File.ReadAllText(made.Main), new() { Platform = made.Platform, SourcePath = made.Main, Build = made }).File);
            ValidationTests.RunVice(prg, 12_000_000, shot, "C:/Vice/bin/xvic.exe", machine);
            ValidationTests.ExpectScreenshot(shot, Path.Combine(Hello, "expected", $"vice-{standard}.png"));
        }
    }
}
