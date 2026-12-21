using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Plugins;

namespace Grousy.Compiler.Tests;

/// <summary>
/// A board with several bank windows, and the vectors a board requires (decision 2026-12-20, questions 240 and 245; spec 12.2,
/// "Banks in a board" and "Vectors and headers in ROM"): a test package, the NES's with UxROM given two windows of different sizes.
/// </summary>
public class BankWindowTests : TempFolderTest
{
    private const string OneWindow = "\"banks\": { \"area\": \"$8000..=$BFFF\", \"max\": 16 },\n      \"module\": \"uxrom\"";
    private const string TwoWindows = "\"banks\": [ { \"area\": \"$8000..=$9FFF\", \"max\": 32 }, { \"area\": \"$B000..=$BFFF\", \"max\": 64 } ],\n      \"module\": \"uxrom\"";

    /// <summary>The NES's package with <paramref name="edits"/> made in its platform.json.</summary>
    private Platform Package(params (string From, string To)[] edits)
    {
        string root = Path.Combine(_dir.FullName, "packages");
        Targets.In(root);
        string file = Path.Combine(root, "nes", Projects.PlatformFile.FileName);
        string text = File.ReadAllText(file).ReplaceLineEndings("\n");
        foreach (var (from, to) in edits)
        {
            Assert.Contains(from, text);
            text = text.Replace(from, to);
        }
        File.WriteAllText(file, text);
        return PlatformCatalog.From(root).ByName("nes")!;
    }

    private const string Banks = "\"levels\": \"$8000..=$9FFF\", \"music\": \"$B000..=$BFFF\"";
    private static string Build(string banks = Banks) =>
        $$"""{ "cartridge": { "board": "uxrom", "options": [ "vertical" ] }, "memory": { "banks": { {{banks}} } } }""";

    /// <summary>Two modules in each window, each with a run() that returns its own number, at the numbers given.</summary>
    private string Main(int level2 = 1, int tune1 = 4, int tune2 = 5)
    {
        foreach (var (name, value) in new[] { ("level1", 11), ("level2", 22), ("tune1", 33), ("tune2", 44) })
            File.WriteAllText(Path.Combine(_dir.FullName, name + ".grousy"), $"fn run() -> u8 using A {{ return {value} }}\n");
        return $$"""
            import level1 @ levels[0]
            import level2 @ levels[{{level2}}]
            import tune1 @ music[{{tune1}}]
            import tune2 @ music[{{tune2}}]
            var a: u8
            var b: u8
            var c: u8
            var d: u8
            asm fn select(n: u8 using A) {
                sta $E000
                rts
            }
            fn main() {
                select({{level2}})
                b = level2.run()
                select(0)
                a = level1.run()
                select({{tune2}})
                d = tune2.run()
                select({{tune1}})
                c = tune1.run()
            }
            """;
    }

    private string MainPath => Path.Combine(_dir.FullName, "main.grousy");

    private CompileError Error(string main, Platform nes, string build) =>
        Assert.Throws<CompileError>(() => GrousyCompiler.Compile(main, new() { Platform = nes, SourcePath = MainPath, Build = TestTarget.Build(main, nes, build) }));

    [Fact]
    public void Two_windows_of_different_sizes_each_show_the_bank_selected()
    {
        var nes = Package((OneWindow, TwoWindows));
        var r = Run.Program(Main(), sourcePath: MainPath, platform: nes, build: Build());
        Assert.Equal((11, 22, 33, 44), (r.U8("a"), r.U8("b"), r.U8("c"), r.U8("d")));

        // Bank n of a window is at n times the window's size; 24 KB of banks and the 16 KB fixed are five 8 KB banks, eight in a file.
        var file = r.Result.File;
        Assert.Equal((4, 16 + 0x10000), (file[4], file.Length));
        foreach (var (at, value) in new[] { (0x0000, 11), (0x2000, 22), (0x4000, 33), (0x5000, 44) })
            Assert.Equal(new byte[] { 0xA9, (byte)value, 0x60 }, file[(16 + at)..(16 + at + 3)]);
        Assert.Equal(0xFF, file[16 + 0x6000]);   // no module's
        Assert.Contains("Bank area levels $8000-$9FFF:\n  bank 0: level1, 3 of 8192 bytes\n  bank 1: level2, 3 of 8192 bytes\nBank area music $B000-$BFFF:\n  bank 4: tune1, 3 of 4096 bytes",
            r.Result.Report.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Labels_in_each_window_are_at_their_place_in_the_file()
    {
        var nes = Package((OneWindow, TwoWindows));
        string main = Main();
        var r = GrousyCompiler.Compile(main, new() { Platform = nes, SourcePath = MainPath, Build = TestTarget.Build(main, nes, Build()) });
        Assert.Contains("NesPrgRom:2000:level2_run", r.Labels);
        Assert.Contains("NesPrgRom:5000:tune2_run", r.Labels);
    }

    [Fact]
    public void Two_modules_in_different_windows_cannot_share_rom()
    {
        var nes = Package((OneWindow, TwoWindows));
        var e = Error(Main(level2: 2), nes, Build());
        Assert.Equal("E0929", e.Parts.Code);
        Assert.Equal("Bank 4 of 'music' (tune1) and bank 2 of 'levels' (level2) are the same part of the board's ROM: a bank starts at its number times its window's size. Use another bank for one of them", e.Description);
        Assert.Equal(3, e.Pos.Line);
    }

    [Theory]
    [InlineData("\"levels\": \"$8000..=$BFFF\"", "E0574", "The board 'uxrom' switches banks at $8000-$9FFF and $B000-$BFFF, not at $8000-$BFFF. Write '$8000..=$9FFF bank levels'")]
    [InlineData("\"levels\": \"$8000..=$9FFF\", \"more\": \"$8000..=$9FFF\"", "E0575", "The board 'uxrom' has one bank area at $8000-$9FFF, and the map already declares it as 'levels'. Remove the range")]
    public void A_map_names_each_window_once(string banks, string code, string message)
    {
        var e = Error("fn main() { }", Package((OneWindow, TwoWindows)), Build(banks));
        Assert.Equal((code, message), (e.Parts.Code, e.Description));
    }

    [Fact]
    public void A_banks_number_counts_in_its_own_window()
    {
        var nes = Package((OneWindow, TwoWindows));
        // The fixed 16 KB are the last four of 64 banks of 4 KB, and the last two of 32 of 8 KB.
        Assert.Equal("E0160", Error(Main(tune2: 60), nes, Build()).Parts.Code);
        Assert.Equal("E0161", Error(Main(tune2: 64), nes, Build()).Parts.Code);
        Assert.Equal("E0160", Error(Main(level2: 30), nes, Build()).Parts.Code);
    }

    [Fact]
    public void A_register_gets_the_windows_and_wraps_in_each()
    {
        var model = new BankRun { Write = new AddressRange(0xE000, 0xE000), Mask = 0xFF }.DataModel()!;
        var start = new BankStart(4, [new BankWindow(0x8000, 0x9FFF), new BankWindow(0xB000, 0xBFFF)]);
        Assert.Equal((4, 8), (start.BanksOf(start.Windows[0]), start.BanksOf(start.Windows[1])));
        var register = model.Start(start);
        Assert.True(register.Write(0xE000, 5, -1));
        Assert.Equal((1, 5, -1), (register.BankAt(0x8000), register.BankAt(0xBFFF), register.BankAt(0xA000)));
    }

    [Theory]
    [InlineData("\"banks\": [ ],", "E0933")]
    [InlineData("\"banks\": [ { \"area\": \"$8000..=$9FFF\" } ],", "E0885")]
    [InlineData("\"banks\": [ { \"area\": \"$8000..=$9FFF\", \"max\": 4 }, { \"area\": \"$9000..=$AFFF\", \"max\": 4 } ],", "E0930")]
    [InlineData("\"banks\": [ { \"area\": \"$8000..=$9FFF\", \"max\": 4 }, { \"area\": \"$A000..=$BFFF\", \"max\": 4 } ], \"eachBank\": { \"last\": 16 },", "E0931")]
    [InlineData("\"banks\": \"$8000..=$9FFF\",", "E0846")]
    public void Banks_errors_in_platform_json(string banks, string code)
    {
        var e = Assert.Throws<CompileError>(() => Package((OneWindow, banks + " \"module\": \"uxrom\"")));
        Assert.Equal(code, e.Parts.Code);
    }

    // ---------- Vectors a board requires ----------

    private const string Vectors = "\"vectors\": { \"default\": \"ignore\", \"required\": [ \"reset\" ] }";

    [Fact]
    public void The_nes_boards_require_the_reset_vector() =>
        Assert.All(Targets.Nes.Boards, b => Assert.Equal(["reset"], b.RequiredVectors));

    [Fact]
    public void A_required_vector_no_data_sets_is_the_boards_error_and_the_default_does_not_fill_it()
    {
        var nes = Package((Vectors, "\"vectors\": { \"default\": \"ignore\", \"required\": [ \"reset\", \"nmi\" ] }"));
        const string Nrom = """{ "cartridge": { "board": "nrom", "options": [ "vertical" ] } }""";
        var e = Error("fn main() { }", nes, Nrom);
        Assert.Equal("E0925", e.Parts.Code);
        Assert.Equal("The board 'nrom' requires the NMI vector ($FFFA), and no data sets it. Write data nmi_vector: u16 @ $FFFA = addr(nmi), with your function", e.Description);

        string main = "interrupt fn frame() { }\ndata nmi_vector: u16 @ $FFFA = addr(frame)\nfn main() { }";
        Assert.NotEmpty(GrousyCompiler.Compile(main, new() { Platform = nes, SourcePath = MainPath, Build = TestTarget.Build(main, nes, Nrom) }).File);
    }

    [Theory]
    [InlineData("[ \"brk\" ]", "E0932")]
    [InlineData("\"reset\"", "E0846")]
    public void Required_vectors_in_platform_json_are_checked(string required, string code)
    {
        var e = Assert.Throws<CompileError>(() => Package((Vectors, $"\"vectors\": {{ \"default\": \"ignore\", \"required\": {required} }}")));
        Assert.Equal(code, e.Parts.Code);
    }
}
