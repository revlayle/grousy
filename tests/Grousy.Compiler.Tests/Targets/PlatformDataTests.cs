using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Platform facts as data (R6; review code-quality-semantics 16, syntax 6): each rule follows a property
/// of the platform's description, not its name or whether it has boards. The tests make platforms
/// that differ from the four in one property, as a new platform (a C64 with cartridges, the C128) would.
/// Spec 12 (targets).
/// </summary>
public class PlatformDataTests
{
    private static readonly PluginName Ines = new("file.writer", "ines", default);

    /// <summary>A copy of <paramref name="p"/> with another name, boards and cartridge rule, and without its machine in grousy run if <paramref name="machine"/> is false.</summary>
    internal static Platform Like(Platform p, string name, IReadOnlyList<Board>? boards = null, bool cartridgeRequired = false,
        bool machine = true, PluginName? writer = null) => new()
    {
        Name = name, Title = name.ToUpperInvariant(), Description = p.Description, Cpu = p.Cpu, LoadAddress = p.LoadAddress, Header = p.Header, HeaderName = p.HeaderName, ZeroPage = p.ZeroPage,
        RamEnd = p.RamEnd, VolatileAreas = p.VolatileAreas, DefaultEncoding = p.DefaultEncoding, Labels = p.Labels,
        // A platform without a writer of its own requires a board (question 242 (c)).
        Writer = cartridgeRequired ? null : writer ?? p.Writer ?? Ines, FileExtension = cartridgeRequired ? null : p.FileExtension ?? ".nes",
        PlainWriter = cartridgeRequired ? null : p.PlainWriter ?? Ines, BinaryExtension = cartridgeRequired ? null : p.BinaryExtension ?? ".nes", Folder = p.Folder,
        Rom = p.Rom, Boards = boards ?? p.Boards, VariableRam = p.VariableRam, Plugin = machine ? p.Plugin : null, Run = machine ? p.Run : RunSection.None,
    };

    /// <summary>Boards do not make every program a cartridge: before R6 a platform with boards needed a 'cartridge' line.</summary>
    [Fact]
    public void A_platform_with_boards_does_not_require_a_cartridge_line()
    {
        var withBoards = Like(Targets.C64, "c64crt", [Targets.Nes.Boards[0]]);
        var run = Run.Program("var x: u8\nfn main() { x = 7 }", platform: withBoards);
        Assert.Equal(7, run.U8("x"));
    }

    /// <summary>A board's own writer and extension (P1 item 12, the board's <c>file</c>) make a cartridge's file in place of the platform's.</summary>
    [Fact]
    public void A_board_with_its_own_writer_writes_the_cartridge_file()
    {
        var nrom = Targets.Nes.Boards[0];
        var board = new Board
        {
            Name = "nrom", CodeAreas = nrom.CodeAreas, Options = nrom.Options, FileSettings = nrom.FileSettings,
            Writer = new PluginName("boards.nrom.file.writer", "ines", default), FileExtension = ".unf",
        };
        var platform = Like(Targets.Nes, "nesraw", [board], writer: new PluginName("file.writer", "raw", default));
        const string source = "fn main() { }";
        var result = GrousyCompiler.Compile(source, new()
        {
            Platform = platform, Build = TestTarget.Build(source, platform, """{ "cartridge": { "board": "nrom", "options": [ "vertical" ] } }""", null),
        });
        Assert.Equal(".unf", result.FileExtension);
        Assert.Equal("NES\u001A"u8.ToArray(), result.File[..4]);
    }

    /// <summary>The NES's NROM as a board of another package, with other rules.</summary>
    private static Platform NesWithRules(BoardRules rules)
    {
        var nrom = Targets.Nes.Boards[0];
        var board = new Board { Name = "nrom", CodeAreas = nrom.CodeAreas, Options = nrom.Options, FileSettings = nrom.FileSettings, Rules = rules };
        return Like(Targets.Nes, "nesrules", [board], cartridgeRequired: true);
    }

    private static CompileError CompileError(Platform platform, string source) => Assert.Throws<CompileError>(() => GrousyCompiler.Compile(source, new()
    {
        Platform = platform, Build = TestTarget.Build(source, platform, """{ "cartridge": { "board": "nrom", "options": [ "vertical" ] } }""", null),
    }));

    /// <summary>A board's <c>rules.forbid</c> names a library module a program for the board may not import, with the reason and fix the message gives.</summary>
    [Fact]
    public void A_board_forbids_an_import_with_its_reason()
    {
        var platform = NesWithRules(new BoardRules { Forbid = [new BoardForbid(null, "nes", "has no PPU", "Remove the import")] });
        var e = CompileError(platform, "import nes\nfn main() { nes.wait_frame() }");
        Assert.Equal(("E0893", "The board 'nrom' has no PPU. Remove the import", 1), (e.Parts.Code, e.Description, e.Pos.Line));
    }

    /// <summary>
    /// A board's <c>rules.needsMain</c> decides whether a program without main may be a binary instead: the NES's boards say
    /// so, and the error's fix then offers only main (before, the platform's <c>cartridgeRequired</c> decided).
    /// </summary>
    [Fact]
    public void A_boards_needs_main_rule_decides_the_fix_for_a_missing_main()
    {
        const string binary = ", or an 'export' line for a binary that another program calls";
        Assert.DoesNotContain(binary, CompileError(NesWithRules(new BoardRules { NeedsMain = true }), "var x: u8").Description);
        Assert.Contains(binary, CompileError(NesWithRules(new BoardRules()), "var x: u8").Description);
    }

    /// <summary>Data is ROM only in a cartridge: before R6 an asm store to data was allowed on any platform with boards.</summary>
    [Fact]
    public void Data_is_read_only_without_a_cartridge_on_a_platform_with_boards()
    {
        var withBoards = Like(Targets.C64, "c64crt", [Targets.Nes.Boards[0]]);
        var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile("data d: [u8; 2] = [1, 2]\nfn main() { asm {\n inc d\n } }", new() { Platform = withBoards }));
        Assert.Equal("'d' is data, which is read-only. Declare it with 'var' to change it", e.Description);
    }

    /// <summary>
    /// The startup section names the platform's header (review code-quality-backend 13): before R6 every
    /// platform's message named "the BASIC line and startup code", read from the section's name.
    /// </summary>
    [Theory]
    [InlineData("c64", 1, 1, "'first' at $0801-$0803 overlaps the BASIC line and startup code at $0801-$0813, which must be at the start of the first program area. Move the data, or start the program area lower")]
    [InlineData("atari", 1, 1, "'first' at $2000-$2002 overlaps the startup code at $2000-$2006, which must be at the start of the first program area. Move the data, or start the program area lower")]
    public void Data_over_the_startup_code_names_what_is_there(string target, int line, int column, string expected)
    {
        var platform = Targets.ByName(target)!;
        Expect.Error(() => GrousyCompiler.Compile($"data first: [u8; 3] @ ${platform.LoadAddress:X4} = [1, 2, 3]\nfn main() {{ }}", new() { Platform = platform }), line, column, expected);
    }

    /// <summary>The cartridge rule is the platform's, whatever its name.</summary>
    [Fact]
    public void A_platform_that_requires_a_cartridge_says_so_by_its_title()
    {
        var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile("fn main() { }", new() { Platform = Like(Targets.Nes, "famicom", cartridgeRequired: true) }));
        Expect.Message(e, 1, 1, "A FAMICOM program is a cartridge image, so its build in grousy.json names the board. Add \"cartridge\": { \"board\": \"nrom\", \"options\": [ \"vertical\" ] } to the build (boards: nrom, uxrom, mmc1; mirroring: vertical or horizontal)");
    }
}
