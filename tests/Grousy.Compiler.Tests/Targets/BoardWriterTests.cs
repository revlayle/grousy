using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// A board with a writer that is not the NES's (spec 12.2; review P1, finding 1): the ROM in the board's order, its banks, its
/// per-bank file, its vectors and its settings reach any writer, here the test plug-in's <c>sample.cart</c> ("CART", the first
/// address, the settings <c>type</c> and <c>line</c>, then the ROM). The machine is made up: RAM at $0200, cartridges only.
/// </summary>
public sealed class BoardWriterTests : TempFolderTest
{
    private const int Header = 8;

    private const string Startup = """
        //! The machine's part of the start.
        asm fn reset() {
            sei
            jmp build.setup
        }
        asm fn ignore() {
            rti
        }
        """;
    private const string ResetVector = "\ndata reset_vector: u16 @ $FFFC = addr(reset)\n";

    /// <summary>A package with one board, <c>bank</c>, of the fields <paramref name="board"/>, and the files a board may name.</summary>
    private Platform Package(string board, string startup = Startup + ResetVector, string eachBank = "")
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.FullName, "box"));
        File.WriteAllText(Path.Combine(dir.FullName, PlatformFile.FileName), $$"""
            {
              "name": "box", "title": "Box", "description": "A made-up machine", "cpu": "nmos6502", "load": "$8000",
              "memory": { "ram": [ "$0200..=$07FF" ], "zeropage": [ "$00..=$FF" ] },
              "boards": { "bank": { {{board}} } },
              "startup": "start.grousy", "labels": "mesen", "plugin": "Grousy.TestPlugin.dll", "run": { }
            }
            """);
        File.WriteAllText(Path.Combine(dir.FullName, "start.grousy"), startup);
        File.WriteAllText(Path.Combine(dir.FullName, "each.grousy"), eachBank);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "test-plugin", "Grousy.TestPlugin.dll"), Path.Combine(dir.FullName, "Grousy.TestPlugin.dll"), overwrite: true);
        return PlatformFile.Read(dir.FullName);
    }

    /// <summary>The board's file, with the setting <c>type</c>, and an option that gives the setting <c>line</c>.</summary>
    private static string Writer(string name = "sample.cart") => $$"""
        "file": { "writer": "{{name}}", "extension": ".crt", "settings": { "type": 19 } }, "options": { "line": { "on": { "settings": { "line": 7 } } } }
        """;

    private const string Banked = "\"rom\": [ \"$E000..=$FFFF\" ], \"banks\": { \"area\": \"$8000..=$9FFF\", \"max\": 8 }, ";
    private const string Vectors = "\"vectors\": { \"default\": \"ignore\" }, ";
    private const string RequiredReset = "\"vectors\": { \"default\": \"ignore\", \"required\": [ \"reset\" ] }, ";
    private const string EachBank = "\"eachBank\": { \"last\": 16, \"file\": \"each.grousy\" }, ";

    private CompileResult Compile(string main, Platform platform, bool banks = false)
    {
        string memory = banks ? """, "memory": { "banks": { "lv": "$8000..=$9FFF" } }""" : "";
        string build = """{ "cartridge": { "board": "bank", "options": [ "on" ] }""" + memory + " }";
        string path = Path.Combine(_dir.FullName, "main.grousy");
        return GrousyCompiler.Compile(main, new() { Platform = platform, SourcePath = path, Build = Project.ForSource(platform, build, path) });
    }

    /// <summary>A main file with modules in banks 0 and 1 (each a run() that returns 11 or 22), and an NMI handler.</summary>
    private string TwoBanks()
    {
        foreach (var (name, value) in new[] { ("l1", 11), ("l2", 22) })
            File.WriteAllText(Path.Combine(_dir.FullName, name + ".grousy"), $"fn run() -> u8 using A {{ return {value} }}\n");
        return "import l1 @ lv[0]\nimport l2 @ lv[1]\nvar a: u8\ninterrupt fn frame() { }\ndata nmi_vector: u16 @ $FFFA = addr(frame)\nfn main() { a = l1.run(); a = l2.run() }\n";
    }

    private static int Word(byte[] bytes, int at) => bytes[at] | bytes[at + 1] << 8;

    /// <summary>The address of <paramref name="name"/>, a function of a startup or per-bank file as "start.reset".</summary>
    private static int At(CompileResult r, string name) => r.Symbols[name];

    [Fact]
    public void A_boards_banks_and_settings_reach_a_plugins_writer()
    {
        var r = Compile(TwoBanks(), Package(Banked + RequiredReset + Writer()), banks: true);
        // Two banks and the fixed one, which the writer makes four: 32 KB.
        Assert.Equal(Header + 4 * 0x2000, r.File.Length);
        Assert.Equal([(byte)'C', (byte)'A', (byte)'R', (byte)'T', 0x00, 0xE0, 19, 7], r.File[..Header]);
        var rom = r.File[Header..];
        Assert.Equal([0xA9, 11, 0x60, 0xFF], rom[..4]);
        Assert.Equal([0xA9, 22, 0x60, 0xFF], rom[0x2000..0x2004]);
        Assert.All(rom[0x4000..0x6000], b => Assert.Equal(0xFF, b));       // the bank the writer added
        // The fixed bank last: the resident program, and the vectors: the program's, the startup's, the board's default.
        Assert.Equal(0x78, rom[0x6000 + At(r, "start.reset") - 0xE000]);
        Assert.Equal((At(r, "frame"), At(r, "start.reset"), At(r, "start.ignore")), (Word(rom, 0x7FFA), Word(rom, 0x7FFC), Word(rom, 0x7FFE)));
        Assert.Contains("Cartridge: bank, 32 KB of ROM in 4 banks of 8 KB, the last fixed at $E000-$FFFF", r.Report);
        Assert.Contains(":2000:l2_run", r.Labels);
        Assert.Contains($":{0x6000 + At(r, "main") - 0xE000:X}:main", r.Labels);
    }

    [Fact]
    public void Every_bank_ends_with_the_boards_per_bank_file()
    {
        const string Each = """
            //! The end of every bank.
            asm fn stub() {
                sei
                jmp build.start
            }
            asm fn ignore() {
                rti
            }
            data mark: u16 @ $FFF8 = $1234
            data reset_vector: u16 @ $FFFC = addr(stub)
            """;
        var platform = Package(Banked + EachBank + RequiredReset + Writer(), "asm fn reset() {\n    jmp build.setup\n}\n", Each);
        var r = Compile(TwoBanks(), platform, banks: true);
        var rom = r.File[Header..];
        Assert.Equal(0x8000, rom.Length);
        Assert.Equal(0xFFF0, r.Entry);
        int start = At(r, "start.reset");
        for (int bank = 0; bank < 4; bank++)
        {
            var tail = rom[(bank * 0x2000 + 0x1FF0)..((bank + 1) * 0x2000)];
            Assert.Equal([0x78, 0x4C, (byte)start, (byte)(start >> 8), 0x40], tail[..5]);
            Assert.Equal((0x1234, 0xFFF0), (Word(tail, 8), Word(tail, 12)));
            // The program's NMI handler is in the fixed bank only.
            Assert.Equal((bank == 3 ? At(r, "frame") : 0xFFF4, 0xFFF4), (Word(tail, 10), Word(tail, 14)));
        }
    }

    /// <summary>A fixed area larger than a bank: the per-bank file does not overwrite the resident program in its first bank.</summary>
    [Fact]
    public void A_fixed_area_of_two_banks_keeps_the_program_where_a_bank_would_end()
    {
        const string Each = "asm fn stub() {\n    jmp build.start\n}\nasm fn ignore() {\n    rti\n}\ndata reset_vector: u16 @ $FFFC = addr(stub)\n";
        var platform = Package(Banked.Replace("$E000", "$C000") + EachBank + RequiredReset + Writer(), "asm fn reset() {\n    jmp build.setup\n}\n", Each);
        var r = Compile(TwoBanks() + "data table: [u8; 16] @ $DFF0 = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16]\n", platform, banks: true);
        var rom = r.File[Header..];
        Assert.Equal(0x8000, rom.Length);
        Assert.Equal(Enumerable.Range(1, 16).Select(i => (byte)i), rom[0x5FF0..0x6000]);
        Assert.Equal(0x4C, rom[0x3FF0]);
    }

    [Fact]
    public void A_vector_the_board_requires_is_checked_and_one_no_data_sets_gets_the_default()
    {
        var e = Assert.Throws<CompileError>(() => Compile("fn main() { }", Package(Banked + RequiredReset + Writer(), Startup)));
        Assert.Equal("E0925", e.Parts.Code);
        Assert.StartsWith("The board 'bank' requires the reset vector ($FFFC), and no data sets it.", e.Description);
        // Not required: the default fills reset as it does the others.
        var r = Compile("fn main() { }", Package(Banked + Vectors + Writer(), Startup));
        Assert.All(new[] { 6, 4, 2 }, back => Assert.Equal(At(r, "start.ignore"), Word(r.File, r.File.Length - back)));
    }

    /// <summary>ROM areas that do not end at $FFFF, filled from the lowest: the image grows upwards, and has no vectors.</summary>
    [Theory]
    [InlineData(1, 0x2000, "8 KB of ROM at $8000-$9FFF")]
    [InlineData(4, 0x4000, "16 KB of ROM at $8000-$9FFF, $C000-$DFFF")]
    public void A_board_without_banks_gives_the_areas_the_program_needs(int tables, int length, string report)
    {
        var platform = Package("\"rom\": [ \"$8000..=$9FFF\", \"$C000..=$DFFF\" ], " + Vectors + Writer(), Startup);
        var numbers = Enumerable.Range(1, tables).ToList();
        string main = string.Concat(numbers.Select(i => $"data t{i}: [u8; 3000] = repeat({i}, 3000)\n")) + "fn main() {\n    asm {\n" + string.Concat(numbers.Select(i => $"        lda t{i}\n")) + "    }\n}\n";
        var r = Compile(main, platform);
        var rom = r.File[Header..];
        Assert.Equal((0x8000, length), (Word(r.File, 4), rom.Length));
        Assert.Equal(0x78, rom[At(r, "start.reset") - 0x8000]);
        foreach (int i in numbers)
        {
            int at = At(r, $"t{i}"), offset = at < 0xA000 ? at - 0x8000 : at - 0xC000 + 0x2000;
            Assert.All(rom[offset..(offset + 3000)], b => Assert.Equal(i, b));
        }
        Assert.Contains(report, r.Report);
    }

    [Fact]
    public void A_built_in_writer_gets_the_banks_too()
    {
        var r = Compile(TwoBanks(), Package(Banked + Vectors + Writer("raw")), banks: true);
        Assert.Equal(3 * 0x2000, r.File.Length);
        Assert.Equal([0xA9, 22, 0x60], r.File[0x2000..0x2003]);
    }

    /// <summary>The NES's boards with <c>raw</c>: the ines writer's PRG ROM (review P1, finding 1's third case, MMC1's per-bank file).</summary>
    [Theory]
    [InlineData("nrom")]
    [InlineData("uxrom")]
    [InlineData("mmc1")]
    public void The_nes_boards_work_with_another_writer(string board)
    {
        string root = Path.Combine(_dir.FullName, "packages");
        Targets.In(root);
        string file = Path.Combine(root, "nes", PlatformFile.FileName);
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"writer\": \"ines\"", "\"writer\": \"raw\""));
        byte[] Build(Platform p) => GrousyCompiler.Compile("fn main() { }", new()
        {
            Platform = p, Build = TestTarget.Build("", p, """{ "cartridge": { "board": "BOARD", "options": [ "vertical" ] } }""".Replace("BOARD", board)),
        }).File;
        var raw = Build(PlatformFile.Read(Path.Combine(root, "nes")));
        Assert.Equal(Build(Targets.Nes)[16..(16 + raw.Length)], raw);
    }

    [Fact]
    public void Resident_data_in_a_bank_window_is_an_error()
    {
        string path = Path.Combine(_dir.FullName, "main.grousy");
        const string Reserved = """{ "cartridge": { "board": "uxrom", "options": [ "vertical" ] }, "memory": { "reserved": [ "$8000..=$80FF" ] } }""";
        var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile("data d: [u8; 2] @ $8000 = [1, 2]\nfn main() { }",
            new() { Platform = Targets.Nes, SourcePath = path, Build = Project.ForSource(Targets.Nes, Reserved, path) }));
        Assert.Equal("E0935", e.Parts.Code);
        Assert.Equal("'d' at $8000-$8001 is in the bank window $8000-$BFFF, and its module is in the board's fixed ROM. Place it in $C000-$FFFF, or put its module in a bank with 'import m @ area[n]'", e.Description);
    }

    [Fact]
    public void A_board_with_an_empty_rom_is_an_error()
    {
        var e = Assert.Throws<CompileError>(() => Package("\"rom\": [ ], " + Writer()));
        Assert.Equal("E0934", e.Parts.Code);
        Assert.Equal("'boards.bank.rom' lists no range: the compiler has nowhere to put the program. Add \"first..=last\", the ROM the program fills", e.Description);
    }
}
