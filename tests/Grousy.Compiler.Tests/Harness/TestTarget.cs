namespace Grousy.Compiler.Tests;

/// <summary>
/// The target a test runs on when it names none, and the source a platform needs (review code-quality-tests
/// 5 and 6). The default is the C64, or the platform named by <c>GROUSY_TARGET</c> (<c>atari</c>, <c>apple2</c>,
/// <c>nes</c>), read in this one place. A test that has a C64 fact written into it (an address, the C64's
/// encoding or memory map, its modules) is marked <c>[Trait("Platform", "c64")]</c>, so the suite passes on
/// every target with <c>--filter "Platform!=c64"</c> (R8).
/// </summary>
public static class TestTarget
{
    public static Platform Default { get; } = Environment.GetEnvironmentVariable("GROUSY_TARGET") is { Length: > 0 } name
        ? Platform.ByName(name) ?? throw new InvalidOperationException($"GROUSY_TARGET is '{name}', which is no target: use {Platform.Choices}")
        : Platform.C64;

    /// <summary>
    /// RAM that a test's small program leaves free, for a variable it places with '@' (review code-quality-tests
    /// 6): the C64's $C000, page 6 on the Atari, page 3 on the Apple II, the top page of the NES's RAM. Not a
    /// volatile area, not zero page, not where the compiler puts code or variables.
    /// </summary>
    public static int ScratchRam(Platform platform) => ScratchPages[platform.Name] << 8;

    private static readonly Dictionary<string, int> ScratchPages = new() { ["c64"] = 0xC0, ["atari"] = 0x06, ["apple2"] = 0x03, ["nes"] = 0x07 };

    /// <summary>Every platform's name, for a theory that runs on each.</summary>
    public static TheoryData<string> All => [.. Platform.All.Select(p => p.Name)];

    /// <summary>
    /// The build a test's source is compiled as (spec 12.4): <paramref name="build"/>, a build's object with its
    /// <c>memory</c> and <c>cartridge</c> as a project file writes them; with none, on a platform where every program
    /// is a cartridge, a build that names the first board, unless the source has a memory block; otherwise null, a
    /// source alone with its platform's map.
    /// </summary>
    internal static Projects.ProjectBuild? Build(string source, Platform platform, string? build = null, string? sourcePath = null)
    {
        if (build is not null) return Projects.Project.ForSource(platform, build, sourcePath ?? "");
        if (!platform.CartridgeRequired || source.Contains("memory {")) return null;
        return Projects.Project.ForSource(platform, Cartridge(platform), sourcePath ?? "");
    }

    /// <summary>The build of a program on <paramref name="platform"/>'s first board, with vertical mirroring: <c>{ "cartridge": ... }</c>.</summary>
    public static string Cartridge(Platform platform) =>
        $$"""{ "cartridge": { "board": "{{platform.Boards[0].Name}}", "options": [ "vertical" ] } }""";
}
