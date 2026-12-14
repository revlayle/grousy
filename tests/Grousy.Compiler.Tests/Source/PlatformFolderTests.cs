using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Platform folders in a program (spec 2.2; V1 fixes 2): <c>import video</c> finds <c>&lt;folder&gt;/&lt;target&gt;/video.grousy</c>
/// before <c>&lt;folder&gt;/video.grousy</c>; a file in a platform folder imports as if it were in the folder above;
/// another platform's folder is never searched.
/// </summary>
[Trait("EveryOs", "true")]
public sealed class PlatformFolderTests : TempFolderTest
{
    private string Lib => Path.Combine(_dir.FullName, "lib");
    private string Game => Path.Combine(_dir.FullName, "game");

    public PlatformFolderTests() => Directory.CreateDirectory(Lib);

    private void Write(string relative, string text)
    {
        var path = Path.Combine(Game, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>Main's text: the imports, then the rest (on the NES, the harness builds it on NROM: <see cref="TestTarget.Build"/>).</summary>
    private static string MainText(Platform platform, string imports, string rest) => imports + "\n" + rest;

    private Run RunMain(Platform platform, string relative, string imports, string rest) =>
        Run.Program(MainText(platform, imports, rest), sourcePath: Path.Combine(Game, relative), libraryDirectory: Lib, platform: platform);

    private CompileError Fails(Platform platform, string relative, string imports, string rest) =>
        Assert.Throws<CompileError>(() => GrousyCompiler.Compile(MainText(platform, imports, rest), new()
        {
            Platform = platform, SourcePath = Path.Combine(Game, relative), LibraryDirectory = Lib,
            Build = TestTarget.Build(rest, platform, null, Path.Combine(Game, relative)),
        }));

    /// <summary>The shared modules and two platform folders of spec 2.2's example.</summary>
    private void WriteGame()
    {
        Write("score.grousy", "var points: u8\nfn add(n: u8) { points += n }");
        Write("sound.grousy", "fn kind() -> u8 { return 1 }");
        Write("c64/video.grousy", "import score\nimport tiles\nfn draw() -> u8 { score.add(10)\n return tiles.ID }");
        Write("c64/tiles.grousy", "const ID = 64");
        Write("nes/video.grousy", "import score\nimport tiles\nfn draw() -> u8 { score.add(20)\n return tiles.ID }");
        Write("nes/tiles.grousy", "const ID = 78");
        Write("nes/sound.grousy", "fn kind() -> u8 { return 2 }");
    }

    private const string Imports = "import video\nimport sound\nimport score";
    private const string Body = "var drawn: u8\nvar k: u8\nvar p: u8\nfn main() {\n drawn = video.draw()\n k = sound.kind()\n p = score.points\n}";

    [Theory]
    [InlineData("c64", 64, 1, 10)]
    [InlineData("nes", 78, 2, 20)]
    public void Each_target_finds_its_own_modules(string target, int drawn, int kind, int points)
    {
        WriteGame();
        var r = RunMain(Platform.ByName(target)!, "main.grousy", Imports, Body);
        Assert.Equal(drawn, r.U8("drawn"));
        // nes/sound.grousy replaces the shared sound.grousy on the NES only.
        Assert.Equal(kind, r.U8("k"));
        Assert.Equal(points, r.U8("p"));
        // The module's name is its file name, wherever it was found.
        Assert.Contains("video.draw", r.Result.Symbols.Keys);
    }

    [Fact]
    public void A_main_file_in_a_platform_folder_imports_as_if_from_the_folder_above()
    {
        WriteGame();
        var r = RunMain(Platform.Nes, "nes/main.grousy", Imports, Body);
        Assert.Equal(78, r.U8("drawn"));
        Assert.Equal(2, r.U8("k"));
        Assert.Equal(20, r.U8("p"));
    }

    [Fact]
    public void Another_platforms_folder_is_never_searched()
    {
        Write("atari/video.grousy", "fn draw() -> u8 { return 1 }");
        var e = Fails(Platform.Nes, "main.grousy", "import video", "fn main() { var d: u8 = video.draw() }");
        Expect.Message(e, 1, 8, $"'video' is a module for the atari platform ({Path.Combine(Game, "atari", "video.grousy")}); this program is compiled for nes. Add nes/video.grousy, or remove the import");
        Assert.Equal("Add nes/video.grousy, or remove the import", e.Parts.Fix);

        // A file in the atari folder does not reach it either, in another target's build.
        Write("nes/start.grousy", "import video\nfn go() { }");
        e = Fails(Platform.Nes, "main.grousy", "import start", "fn main() { start.go() }");
        Assert.StartsWith("'video' is a module for the atari platform", e.Description);
    }

    [Fact]
    public void A_main_file_in_another_platforms_folder_is_an_error()
    {
        var e = Fails(Platform.Nes, "c64/main.grousy", "", "fn main() { }");
        Expect.Message(e, 1, 1, $"This file is in the folder for the c64 platform ({Path.Combine(Game, "c64")}); this program is compiled for nes. Use --target c64 for it, or a main file outside c64/");
    }

    [Fact]
    public void A_platform_folders_module_may_not_have_a_library_modules_name()
    {
        Write(Path.Combine(Lib, "random.grousy"), "fn seed(s: u8) { }");
        Write("c64/random.grousy", "fn seed(s: u8) { }");
        var e = Fails(Platform.C64, "main.grousy", "import random", "fn main() { random.seed(1) }");
        Expect.Message(e, 1, 8, $"'random' is both a library module ({Path.Combine(Lib, "random.grousy")}) and your file {Path.Combine(Game, "c64", "random.grousy")}. Rename your file, e.g. to my_random.grousy, and import it by its new name");
    }
}
