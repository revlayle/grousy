namespace Grousy.Compiler.Tests;

/// <summary>
/// <c>default target name</c> in the main file (spec 12; M28a): a build with no target builds for it, a
/// given target overrides it, and its three errors.
/// Spec 12 (platforms).
/// </summary>
[Trait("EveryOs", "true")]
public sealed class DefaultTargetTests : TempFolderTest
{
    private const string Body = "var out: u8\nfn main() { out = 1 }\n";

    [Theory]
    [InlineData("c64")]
    [InlineData("atari")]
    [InlineData("apple2")]
    public void A_build_with_no_target_builds_for_the_default_target(string name)
    {
        var result = GrousyCompiler.Compile($"default target {name}\n" + Body);
        Assert.Same(Platform.ByName(name), result.Platform);
    }

    [Fact]
    public void A_given_target_overrides_the_default_target()
    {
        var result = GrousyCompiler.Compile("default target atari\n" + Body, new() { Platform = Platform.Apple2 });
        Assert.Same(Platform.Apple2, result.Platform);
    }

    [Fact]
    public void Without_the_line_a_build_with_no_target_is_for_the_c64() =>
        Assert.Same(Platform.C64, GrousyCompiler.Compile(Body).Platform);

    [Fact]
    public void The_line_goes_anywhere_at_the_top_level() =>
        Assert.Same(Platform.Atari, GrousyCompiler.Compile(Body + "// the machine\ndefault target atari\n").Platform);

    [Fact]
    public void Target_is_still_a_name()
    {
        var r = Run.Program("var target: u8\nfn main() {\n var default: u8 = 2\n target = default + 1\n}");
        Assert.Equal(3, r.U8("target"));
    }

    [Fact]
    public void A_second_line_is_an_error() =>
        Expect.Error("default target c64\ndefault target atari\n" + Body, 2, 1, "The program has one 'default target' line, at line 1. Remove one");

    [Fact]
    public void An_unknown_platform_is_an_error() =>
        Expect.Error("default target zx81\n" + Body, 1, 16, "Unknown target 'zx81'. Write c64, atari, apple2 or nes");

    [Fact]
    public void An_unknown_platform_is_an_error_with_no_target_given()
    {
        var e = Assert.Throws<Syntax.CompileError>(() => GrousyCompiler.Compile("default target zx81\n" + Body));
        Expect.Message(e, 1, 16, "Unknown target 'zx81'. Write c64, atari, apple2 or nes");
    }

    [Fact]
    public void The_line_needs_a_name() =>
        Expect.Error("default target\n" + Body, 1, 15, "Expected the name of a platform after 'default target', found end of line");

    [Fact]
    public void The_line_in_a_module_is_an_error()
    {
        File.WriteAllText(Path.Combine(_dir.FullName, "parts.grousy"), "default target atari\nconst N = 1\n");
        string main = Path.Combine(_dir.FullName, "main.grousy");
        var e = Assert.Throws<Syntax.CompileError>(() => GrousyCompiler.Compile("import parts\n" + Body, new() { Platform = TestTarget.Default, SourcePath = main, Build = TestTarget.Build(Body, TestTarget.Default, null, main) }));
        Expect.Message(e, 1, 1, "Only the main file can name the default target. Move the line to the main file");
        Assert.EndsWith("parts.grousy", e.Pos.File);
    }

    // ---------- The command line ----------

    private string Write(string source)
    {
        var path = Path.Combine(_dir.FullName, "game.grousy");
        File.WriteAllText(path, source);
        return path;
    }

    [Fact]
    public void Grousy_builds_for_the_default_target()
    {
        string path = Write("default target atari\n" + Body);
        var (code, _, error) = Command.Grousy(path);
        Assert.Equal("", error);
        Assert.Equal(0, code);
        Assert.True(File.Exists(Path.ChangeExtension(path, ".xex")));
    }

    [Fact]
    public void Grousy_with_a_target_overrides_the_default_target()
    {
        string path = Write("default target atari\n" + Body);
        var (code, _, _) = Command.Grousy("--target", "c64", path);
        Assert.Equal(0, code);
        Assert.True(File.Exists(Path.ChangeExtension(path, ".prg")));
        Assert.False(File.Exists(Path.ChangeExtension(path, ".xex")));
    }

    [Fact]
    public void Grousy_run_uses_the_default_target()
    {
        string path = Write("default target apple2\n" + Body);
        var (code, output, _) = Command.Grousy("run", path, "--dump", "out");
        Assert.Equal(0, code);
        Assert.Contains("out", output);
    }

    [Fact]
    public void Grousy_with_neither_is_an_error_as_before()
    {
        var (code, _, error) = Command.Grousy(Write(Body));
        Assert.Equal(1, code);
        Assert.Equal($"No target given. Write {Platform.Choices}. Run 'grousy --help' for the options.", error.Trim());
    }

    [Fact]
    public void Grousy_reports_an_unknown_default_target()
    {
        string path = Write("default target zx81\n" + Body);
        var (code, _, error) = Command.Grousy(path);
        Assert.Equal(1, code);
        Assert.Equal($"{path}:1:16: error: Unknown target 'zx81'. Write c64, atari, apple2 or nes{Environment.NewLine}1 error", error.Trim());
    }
}
