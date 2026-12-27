namespace Grousy.Compiler.Tests;

/// <summary>
/// The target a test runs on when it names none, and the source a platform needs (review code-quality-tests
/// 5 and 6). The default is the C64, or the platform named by <c>GROUSY_TARGET</c> (<c>atari</c>, <c>apple2</c>,
/// <c>nes</c>; or <c>vic20</c>, the sample package with a 24 KB expansion, since the suite's programs do not fit in the
/// unexpanded machine's 3.5 KB), read in this one place. A test that has a C64 fact written into it (an address, the C64's
/// encoding or memory map, its modules) is marked <c>[Trait("Platform", "c64")]</c>, so the suite passes on
/// every target with <c>--filter "Platform!=c64"</c> (R8).
/// </summary>
public static class TestTarget
{
    public static Platform Default { get; } = Environment.GetEnvironmentVariable("GROUSY_TARGET") is { Length: > 0 } name
        ? Targets.ByName(name) ?? (name == "vic20" ? Targets.Vic20.WithVariants(["24k"]) : null) ?? throw new InvalidOperationException($"GROUSY_TARGET is '{name}', which is no target: use {Targets.Choices}")
        : Targets.C64;

    /// <summary>
    /// The board that <c>GROUSY_BOARD</c> names (<c>standard</c>), on the default target: a test's source with no build of its own is
    /// then built as a cartridge, so the suite's programs run from ROM (roadmap "Cartridges 1"). Tests of a program file's own
    /// facts (its header, its load address, a binary, code placed in RAM) fail that way; docs/status.md lists them.
    /// </summary>
    private static Board? DefaultBoard { get; } = Environment.GetEnvironmentVariable("GROUSY_BOARD") is { Length: > 0 } name
        ? Default.Boards.FirstOrDefault(b => b.Name == name) ?? throw new InvalidOperationException($"GROUSY_BOARD is '{name}', which is no board of the {Default.Title}")
        : null;

    /// <summary>
    /// RAM that a test's small program leaves free, for a variable it places with '@' (review code-quality-tests
    /// 6): the C64's $C000, page 6 on the Atari, page 3 on the Apple II, the top page of the NES's RAM, the VIC-20's 3 KB expansion. Not a
    /// volatile area, not zero page, not where the compiler puts code or variables.
    /// </summary>
    public static int ScratchRam(Platform platform) => ScratchPages[platform.Name] << 8;

    private static readonly Dictionary<string, int> ScratchPages = new() { ["c64"] = 0xC0, ["atari"] = 0x06, ["apple2"] = 0x03, ["nes"] = 0x07, ["vic20"] = 0x04 };

    /// <summary>Every platform's name, for a theory that runs on each.</summary>
    public static TheoryData<string> All => [.. Targets.All.Select(p => p.Name)];

    /// <summary>
    /// The build a test's source is compiled as (spec 12.4): <paramref name="build"/>, a build's object with its
    /// <c>memory</c> and <c>cartridge</c> as a project file writes them; with none, on a platform where every program
    /// is a cartridge, a build that names the first board, unless the source has a memory block; otherwise null, a
    /// source alone with its platform's map.
    /// </summary>
    internal static Projects.ProjectBuild? Build(string source, Platform platform, string? build = null, string? sourcePath = null)
    {
        if (build is not null) return Projects.Project.ForSource(platform, build, sourcePath ?? "");
        if (DefaultBoard is { } board && platform.Name == Default.Name && source.Contains("fn main("))
            return Projects.Project.ForSource(platform, Cartridge(platform, board), sourcePath ?? "");
        if (!platform.CartridgeRequired) return null;
        return Projects.Project.ForSource(platform, Cartridge(platform), sourcePath ?? "");
    }

    /// <summary>
    /// The options that compile a program file (an example, a validation program) as its project's build (spec 12.4):
    /// the build in the nearest <c>grousy.json</c> whose main file it is, for <paramref name="platform"/> when given.
    /// Fails the test when there is no such build, or several and no platform to choose.
    /// </summary>
    internal static CompileOptions Program(string path, Platform? platform = null)
    {
        string project = Projects.Project.Find(path) ?? throw new InvalidOperationException($"No grousy.json above {path}");
        var builds = Projects.Project.Read(project).BuildsOf(path).Where(b => platform is null || b.Platform.Name == platform.Name).ToList();
        if (builds.Count != 1)
            throw new InvalidOperationException($"{project} has {builds.Count} builds of {path}{(platform is null ? "" : $" for the {platform.Name}")}");
        return new() { Platform = builds[0].Platform, SourcePath = path, Build = builds[0] };
    }

    /// <summary>
    /// A program file's build in its project (<see cref="Program"/>) as a build description for <c>build:</c>: its
    /// <c>memory</c> and <c>cartridge</c> as the project file writes them, or <c>{ }</c>. For a test that runs the program
    /// with <see cref="Run.Program"/>, or compiles a copy of it elsewhere.
    /// </summary>
    internal static string BuildOf(string path, Platform? platform = null)
    {
        var options = Program(path, platform);
        var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Projects.Project.Find(path)!), null,
            new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip })!;
        var build = root["builds"]![options.Build!.Name]!.AsObject();
        var description = new System.Text.Json.Nodes.JsonObject();
        foreach (var field in new[] { "memory", "cartridge" })
            if (build[field] is { } value) description[field] = value.DeepClone();
        return description.ToJsonString();
    }

    /// <summary>The build of a program on <paramref name="board"/>, or <paramref name="platform"/>'s first, with the first option of each group it requires (vertical mirroring): <c>{ "cartridge": ... }</c>.</summary>
    public static string Cartridge(Platform platform, Board? board = null)
    {
        board ??= platform.Boards[0];
        return $$"""{ "cartridge": { "board": "{{board.Name}}", "options": [ {{string.Join(", ", board.Options.Where(g => g.Required).Select(g => $"\"{g.Options[0].Name}\""))}} ] } }""";
    }
}
