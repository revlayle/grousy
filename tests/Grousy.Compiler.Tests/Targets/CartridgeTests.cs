using System.Buffers.Binary;
using System.Text;
using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;
using Grousy.Compiler.Tools;
using Grousy.Cpu;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The board <c>standard</c> of the C64 and the Atari (spec 12.2, "Cartridges"; roadmap "Cartridges 1"): the images' headers
/// byte for byte, the startup files, the size that follows from the program, variables in RAM, <c>data</c> copied to RAM, the
/// run in the emulator, and each error.
/// </summary>
public class CartridgeTests : TempFolderTest
{
    private const int CrtHeader = 0x40, ChipHeader = 0x10, CarHeader = 0x10;

    /// <summary>A build for the board <c>standard</c>, with <paramref name="memory"/>'s fields as its map.</summary>
    private static string Standard(string memory = "") =>
        """{ "cartridge": { "board": "standard" }""" + (memory == "" ? "" : $", \"memory\": {{ {memory} }}") + " }";

    private static CompileResult Compile(string source, Platform platform, string memory = "", string? build = null) =>
        GrousyCompiler.Compile(source, new() { Platform = platform, Build = Project.ForSource(platform, build ?? Standard(memory), "main.grousy") });

    private static CompileError Error(string source, Platform platform, string memory = "", string? build = null) =>
        Assert.Throws<CompileError>(() => Compile(source, platform, memory, build));

    private static Run RunCart(string source, Platform platform, string memory = "") => Run.Program(source, platform: platform, build: Standard(memory));

    /// <summary>A program whose <c>data</c> makes the image 16 KB: two tables of 4,500 bytes of 7, the last of which main reads.</summary>
    private const string Padding = "data pad1: [u8; 4500] = repeat(7, 4500)\ndata pad: [u8; 4500] = repeat(7, 4500)\nvar from_pad: u8\nfn read_pad() {\n    asm {\n        lda pad+4499\n        sta from_pad\n    }\n}\n";
    private const string Small = "var a: u8\nfn main() { a = 1 }";
    private const string Large = Padding + "fn main() { read_pad() }";

    private static int Word(byte[] bytes, int at) => bytes[at] | bytes[at + 1] << 8;
    private static uint Big32(byte[] bytes, int at) => BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at));

    // ---------- The image files ----------

    [Theory]
    [InlineData(Small, 0x2000, 1)]
    [InlineData(Large, 0x4000, 0)]
    public void The_c64s_file_is_a_crt_of_type_0_with_one_chip_packet(string source, int size, byte game)
    {
        var r = Compile(source, Targets.C64);
        Assert.Equal(".crt", r.FileExtension);
        var f = r.File;
        Assert.Equal(CrtHeader + ChipHeader + size, f.Length);
        Assert.Equal("C64 CARTRIDGE   ", Encoding.ASCII.GetString(f, 0, 16));
        byte[] header =
        [
            0x00, 0x00, 0x00, 0x40,     // the header's length
            0x01, 0x00,                 // version 1.0
            0x00, 0x00,                 // hardware type 0, a generic cartridge
            0x00, game,                 // EXROM and GAME
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        ];
        Assert.Equal(header, f[0x10..0x20]);
        Assert.All(f[0x20..0x40], b => Assert.True(b is 0 or >= 0x20 and < 0x7F));    // the name
        byte[] chip =
        [
            0x43, 0x48, 0x49, 0x50,                 // CHIP
            0x00, 0x00, (byte)(size >> 8), 0x10,    // the packet's length, with this header
            0x00, 0x00,                             // ROM
            0x00, 0x00,                             // bank 0
            0x80, 0x00,                             // at $8000
            (byte)(size >> 8), 0x00,
        ];
        Assert.Equal(chip, f[0x40..0x50]);
    }

    [Theory]
    [InlineData(Small, 0x2000, 1)]
    [InlineData(Large, 0x4000, 2)]
    public void The_ataris_file_is_a_car_with_its_type_and_checksum(string source, int size, uint type)
    {
        var r = Compile(source, Targets.Atari);
        Assert.Equal(".car", r.FileExtension);
        var f = r.File;
        Assert.Equal(CarHeader + size, f.Length);
        Assert.Equal("CART", Encoding.ASCII.GetString(f, 0, 4));
        Assert.Equal(type, Big32(f, 4));
        Assert.Equal((uint)f[CarHeader..].Sum(b => b), Big32(f, 8));
        Assert.Equal(0u, Big32(f, 12));
    }

    [Fact]
    public void The_c64s_rom_starts_with_the_vectors_and_cbm80()
    {
        var r = Compile(Small, Targets.C64);
        var rom = r.File[(CrtHeader + ChipHeader)..];
        Assert.Equal(r.Entry, Word(rom, 0));
        Assert.Equal(0x8009, r.Entry);          // reset follows the header, with no BASIC line
        Assert.Equal(0xFEBC, Word(rom, 2));     // RESTORE: the KERNAL's exit
        Assert.Equal([0xC3, 0xC2, 0xCD, 0x38, 0x30], rom[4..9]);
        Assert.Equal(0xFF, rom[^1]);            // erased ROM
        Assert.DoesNotContain("BASIC line", r.Listing);
    }

    [Theory]
    [InlineData(Small)]
    [InlineData(Large)]
    public void The_ataris_rom_ends_with_its_header(string source)
    {
        var r = Compile(source, Targets.Atari);
        var header = r.File[^6..];
        Assert.Equal(r.Entry, Word(header, 0));
        Assert.Equal([0x00, 0x04], header[2..4]);       // a cartridge is present; start it, boot no disk
        int init = Word(header, 4), first = 0xC000 - (r.File.Length - CarHeader);
        Assert.Equal(0x60, r.File[CarHeader + init - first]);
    }

    /// <summary>A program that fills the 8 KB to the last byte, and one byte more.</summary>
    [Theory]
    [InlineData("c64")]
    [InlineData("atari")]
    public void The_size_follows_from_the_program(string target)
    {
        var platform = Targets.ByName(target)!;
        string Source(int n) => $"data pad: [u8; {n}] = repeat(7, {n})\nvar a: u8\nfn main() {{\n    asm {{\n        lda pad\n        sta a\n    }}\n}}";
        int used = Compile(Source(1000), platform).Segments.Sum(s => s.Bytes.Length) - 1000;
        int full = 0x2000 - used;
        Assert.Contains("8 KB of ROM", Compile(Source(full), platform).Report);
        Assert.Contains("16 KB of ROM", Compile(Source(full + 1), platform).Report);
        // One table more: to the last byte on the C64; on the Atari it does not cross the byte at $9FFC, so it fills $9FFD-$BFF9.
        string Two(int n) => Source(full).Replace("fn main", $"data more: [u8; {n}] = repeat(7, {n})\nfn main");
        int room = target == "c64" ? 0x2000 : 0xBFFA - 0x9FFD;
        Assert.Contains("16 KB of ROM", Compile(Two(room), platform).Report);
        // The Atari's $8000-$9FFB then has two bytes left, so one or two bytes more would still fit if the table were split.
        if (target == "atari") Assert.Equal("E1023", Error(Two(room + 2), platform).Parts.Code);
        var e = Error(Two(room + (target == "atari" ? 3 : 1)), platform);
        Assert.Equal("E1012", e.Parts.Code);
        Assert.EndsWith($" The board 'standard' holds at most 16 KB of the program ($8000-$BFFF). Make the program smaller, or use a board with banks: {(target == "c64" ? "magicdesk" : "atarimax")}", e.Description);
    }

    /// <summary>
    /// On a 400 or 800, a 0 at $9FFC is a cartridge in the right slot, and the OS starts that one too: a black screen in Altirra. The startup
    /// file has the byte, in a 16 KB image only: an 8 KB one does not grow for it.
    /// </summary>
    [Fact]
    public void A_16_kb_atari_image_says_that_there_is_no_right_cartridge()
    {
        const int At = 0x9FFC - 0x8000 + CarHeader;
        var large = Compile("data before: [u8; 4] @ $9FF8 = [0, 0, 0, 0]\ndata after: [u8; 3] @ $9FFD = [0, 0, 0]\nfn main() { }", Targets.Atari);
        Assert.Equal(CarHeader + 0x4000, large.File.Length);
        Assert.Equal((0, 0xFF, 0), (large.File[At - 1], large.File[At], large.File[At + 1]));
        var small = Compile(Small, Targets.Atari);
        Assert.Equal(CarHeader + 0x2000, small.File.Length);
        Assert.All(small.Segments, s => Assert.True(s.Address >= 0xA000));
        Assert.Equal("E0011", Error("data mine: [u8; 2] @ $9FFB = [1, 0]\nfn main() { }", Targets.Atari).Parts.Code);
    }

    // ---------- Running ----------

    private const string Copies = """
        data NUMBERS: [u8; 4] = [1, 2, 3, 4]
        data SHIP: [u8; 63] @ $2000 = repeat($A5, 63)
        data NEXT: [u8; _] @ $203F = [9, 8, 7]
        data BIG: [u8; 600] @ $3000 = repeat($3C, 600)
        var start: [u8; 3] = [10, 20, 30]
        var cleared: u16
        var sum: u8
        fn main() {
            for i in 0..4 { sum += NUMBERS[i] }
            for i in 0..3 { sum += start[i] }
            start[0] = 99
            sum += SHIP[62]
        }
        """;

    [Theory]
    [InlineData("c64", false)]
    [InlineData("c64", true)]
    [InlineData("atari", false)]
    [InlineData("atari", true)]
    public void A_program_runs_from_rom_with_its_variables_and_placed_data_in_ram(string target, bool large)
    {
        var platform = Targets.ByName(target)!;
        var r = RunCart(large ? Copies.Replace("fn main() {", Padding + "fn main() {\n    read_pad()") : Copies, platform);
        Assert.Equal((byte)(10 + 60 + 0xA5), r.U8("sum"));
        Assert.Equal((99, 20, 30), (r.U8("start"), r.U8("start", 1), r.U8("start", 2)));
        Assert.Equal(0, r.U16("cleared"));
        Assert.Equal((0x2000, 0x203F, 0x3000), (r.Address("SHIP"), r.Address("NEXT"), r.Address("BIG")));
        Assert.All(r.Ram.Bytes[0x2000..0x203F], b => Assert.Equal(0xA5, b));
        Assert.Equal([9, 8, 7], r.Ram.Bytes[0x203F..0x2042]);
        Assert.Equal(Seeded.At(0x2042), r.Ram.Bytes[0x2042]);
        Assert.Equal(Seeded.At(0x2FFF), r.Ram.Bytes[0x2FFF]);
        Assert.All(r.Ram.Bytes[0x3000..0x3258], b => Assert.Equal(0x3C, b));
        Assert.Equal(Seeded.At(0x3258), r.Ram.Bytes[0x3258]);
        if (large) Assert.Equal(7, r.U8("from_pad"));
        Assert.Contains("666 bytes of data", r.Result.Report);
        Assert.Contains("in RAM", r.Result.Report);
        // The bytes are in the image once, in ROM, and SHIP and NEXT are one copy.
        Assert.All(r.Result.Segments, s => Assert.True(s.Address >= (target == "c64" ? 0x8000 : large ? 0x8000 : 0xA000)));
        Assert.Contains("copy_data_2000", r.Result.Listing);
        Assert.DoesNotContain("copy_data_203F", r.Result.Listing);
    }

    [Theory]
    [InlineData("c64")]
    [InlineData("atari")]
    public void A_store_does_not_change_rom(string target)
    {
        var r = RunCart("data T: [u8; 2] = [5, 6]\nvar seen: u8\nfn main() {\n    asm {\n        lda #1\n        sta T\n        lda T\n        sta seen\n    }\n}", Targets.ByName(target)!);
        Assert.Equal(5, r.U8("seen"));
    }

    [Fact]
    public void The_c64s_startup_sets_what_the_kernal_reads()
    {
        var r = RunCart("import c64\ndata HI = \"A\"\nfn main() {\n    c64.print(addr(HI), 1)\n}", Targets.C64);
        var ram = r.Ram.Bytes;
        Assert.Equal((0x3C, 0x03), (ram[0xB2], ram[0xB3]));              // the tape buffer
        Assert.Equal((0x00, 0x08), (ram[0x0281], ram[0x0282]));          // the start of memory
        Assert.Equal((0x00, 0x80), (ram[0x0283], ram[0x0284]));          // the end: the cartridge
        Assert.Equal(0x04, ram[0x0288]);                                 // the screen's page
        Assert.Equal(0xEA31, Word(ram, 0x0314));                         // RESTOR's interrupt vector
        Assert.Equal(0x0E, ram[0x0286]);
        Assert.False(r.Cpu.I);
        Assert.Equal(1, ram[0x0400]);
        Assert.Equal(0, ram[0x03F0]);
    }

    /// <summary>
    /// The C64's memory at $8000-$BFFF with a cartridge in: a store goes to the RAM under the ROM, which the CPU reads once $01 has
    /// switched the KERNAL off, and the cartridge's ROM with it. The RAM starts with $02, which stops the CPU.
    /// </summary>
    private sealed class C64Ram(IBus inner, int started) : IBus
    {
        private readonly byte[] _under = [.. Enumerable.Repeat((byte)0x02, 0x4000)];
        private int _port = 0x37;

        /// <summary>The RAM under the ROM when the program first wrote to its variable <c>started</c>.</summary>
        public byte[]? AtStart { get; private set; }

        private static bool Covered(ushort address) => address is >= 0x8000 and < 0xC000;

        public byte Read(ushort address) => Covered(address) && (_port & 3) != 3 ? _under[address - 0x8000] : inner.Read(address);

        public void Write(ushort address, byte value)
        {
            if (Covered(address)) _under[address - 0x8000] = value;
            if (address == 1) _port = value;
            if (address == started && value == 1) AtStart ??= [.. _under];
            inner.Write(address, value);
        }
    }

    /// <summary>
    /// The CPU loses the cartridge's ROM with the KERNAL's, so the startup code copies it to the RAM under it, and the program goes on
    /// there (decision 2026-12-27): code, tables and an interrupt handler, with the image at 8 and at 16 KB.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_c64_cartridge_goes_on_in_its_copy_with_the_kernal_off(bool large)
    {
        string source = $$"""
            import c64
            {{Padding}}
            data NUMBERS: [u8; 4] = [1, 2, 3, 4]
            var started: u8 @ $C000
            var n: u8
            var sum: u8
            interrupt fn tick() { n += 1 }
            fn main() {
                started = 1
                c64.kernal_off()
                c64.set_irq(addr(tick))
                c64.interrupts_on()
                while n < 5 { }
                for i in 0..4 { sum += NUMBERS[i] }
                {{(large ? "read_pad()" : "")}}
            }
            """;
        if (!large) source = source.Replace(Padding, "");
        var result = Compile(source, Targets.C64);
        C64Ram? ram = null;
        var r = Run.Of(result, irqEvery: 500, bus: inner => ram = new C64Ram(inner, 0xC000));
        Assert.Equal((5, 10), (r.U8("n"), r.U8("sum")));
        if (large) Assert.Equal(7, r.U8("from_pad"));
        byte[] rom = result.File[(CrtHeader + ChipHeader)..];
        Assert.Equal(large ? 0x4000 : 0x2000, rom.Length);
        Assert.Equal(rom, ram!.AtStart![..rom.Length]);
    }

    [Theory]
    [InlineData("c64", "")]
    [InlineData("atari", "")]
    [InlineData("atari", Padding)]
    public void Grousy_run_shows_the_text_a_cartridge_prints(string target, string more)
    {
        var platform = Targets.ByName(target)!;
        var run = Runner.Run(Compile($"import {target}\n{more}data HI = \"HELLO\"\nfn main() {{\n    {target}.print(addr(HI), len(HI))\n}}", platform));
        Assert.True(run.Returned, run.Stop);
        Assert.Contains("HELLO", run.Output);
        Assert.Contains(Runner.ScreenText(run), l => l.Contains("HELLO"));
        if (target == "atari") Assert.Equal(more == "" ? 0x9C40 : 0x7C40, Runner.Screen(run).Address);
    }

    /// <summary>The startup turns interrupts on for the KERNAL: until the program sets the vector, <c>--irq</c> raises none.</summary>
    [Fact]
    public void Grousy_run_raises_an_irq_once_the_program_has_its_handler()
    {
        const string Source = """
            import c64
            var n: u8
            interrupt fn tick() { n += 1 }
            fn main() {
                for i in 0..200 { c64.vic.border = i }
                c64.set_irq(addr(tick))
                asm { cli }
                while n < 5 { }
            }
            """;
        var run = Runner.Run(Compile(Source, Targets.C64), new RunOptions { IrqEvery = 500, MaxCycles = 500_000 });
        Assert.True(run.Returned, run.Stop);
        Assert.Equal(5, run.Interrupts);
    }

    // ---------- Where things go ----------

    [Fact]
    public void Variables_go_in_the_boards_ram()
    {
        var c64 = Compile("noinit var big: [u8; 30000]\nfn main() { asm { sta big } }", Targets.C64);
        Assert.Equal(0x0800, c64.Symbols["big"]);
        Assert.Equal("E0714", Error("noinit var big: [u8; 30800]\nfn main() { asm { sta big } }", Targets.C64).Parts.Code);
        var atari = Compile("noinit var big: [u8; 38000]\nfn main() { asm { sta big } }", Targets.Atari);
        Assert.Equal(0x0700, atari.Symbols["big"]);
    }

    /// <summary>The OS's screen moves down with a 16 KB cartridge, so the variables end at $7C1F, not $9C1F.</summary>
    [Fact]
    public void The_ataris_ram_is_smaller_with_a_16_kb_cartridge()
    {
        string With(int n) => $"noinit var big: [u8; {n}]\n" + Padding + "fn main() {\n    read_pad()\n    asm { sta big }\n}";
        const int Room = 0x7C20 - 0x0700;
        Assert.Contains("16 KB of ROM at $8000-$BFFF", Compile(With(Room - 10), Targets.Atari).Report);
        Assert.Contains("$0700-$7C1F", Error(With(Room + 1), Targets.Atari).Description);
    }

    [Fact]
    public void Variables_go_around_data_copied_to_ram()
    {
        var r = Compile("data FONT: [u8; 256] @ $0800 = repeat(1, 256)\nnoinit var v: [u8; 200]\nfn main() { asm { sta v } }", Targets.C64);
        Assert.Equal(0x0900, r.Symbols["v"]);
    }

    /// <summary>Zeroed variables with an alignment come first in the RAM's block, and are cleared like the others.</summary>
    [Theory]
    [InlineData("c64")]
    [InlineData("atari")]
    public void Aligned_variables_are_cleared(string target)
    {
        var r = RunCart("var one: u8 @ align(2)\nvar page: [u8; 300] @ align(256)\nvar start: u16 = 500\nvar plain: [u8; 5]\nfn main() {\n    one += 1\n    plain[4] += 1\n    start += 1\n}", Targets.ByName(target)!);
        Assert.Equal((1, 1, 501), (r.U8("one"), r.U8("plain", 4), r.U16("start")));
        Assert.All(r.Ram.Bytes[r.Address("page")..(r.Address("page") + 300)], b => Assert.Equal(0, b));
    }

    [Fact]
    public void Data_goes_to_ram_by_region_and_reserved_range_too()
    {
        var r = RunCart("data A1: [u8; _] @ gfx = [1, 2]\ndata B1: [u8; _] @ $C000 = [3, 4]\nfn main() { }", Targets.C64, "\"regions\": { \"gfx\": \"$3000..=$30FF\" }, \"reserved\": [ \"$C000..=$C0FF\" ]");
        Assert.Equal([1, 2], r.Ram.Bytes[0x3000..0x3002]);
        Assert.Equal([3, 4], r.Ram.Bytes[0xC000..0xC002]);
    }

    /// <summary>ANTIC and GTIA read ROM, so placed data may stay there: it makes the image 16 KB when it is below $A000.</summary>
    [Fact]
    public void Data_placed_in_the_boards_rom_stays_there()
    {
        var high = Compile("data FONT: [u8; _] @ $B000 = [1, 2]\nfn main() { }", Targets.Atari);
        Assert.Equal([1, 2], high.File[(CarHeader + 0x1000)..(CarHeader + 0x1002)]);
        var low = Compile("data FONT: [u8; _] @ $9000 = [1, 2]\nvar big: [u8; 200]\nfn main() { big[1] = 1 }", Targets.Atari);
        Assert.Equal(CarHeader + 0x4000, low.File.Length);
        Assert.Equal([1, 2], low.File[(CarHeader + 0x1000)..(CarHeader + 0x1002)]);
    }

    // ---------- Errors ----------

    /// <summary>What a board holds comes from its ROM areas, on every board: with banks, the fixed part, and without, the package's boards that have them.</summary>
    [Theory]
    [InlineData("c64", "standard", "holds at most 16 KB of the program ($8000-$BFFF). Make the program smaller, or use a board with banks: magicdesk")]
    [InlineData("atari", "standard", "holds at most 16 KB of the program ($8000-$BFFF). Make the program smaller, or use a board with banks: atarimax")]
    [InlineData("nes", "nrom", "holds at most 32 KB of the program ($8000-$FFFF). Make the program smaller, or use a board with banks: uxrom, mmc1")]
    [InlineData("nes", "uxrom", "holds at most 16 KB of the program outside its banks ($C000-$FFFF). Make the program smaller, or put modules in banks with 'import m @ area[n]'")]
    [InlineData("nes", "mmc1", "holds at most 16 KB of the program outside its banks ($C000-$FFFF). Make the program smaller, or put modules in banks with 'import m @ area[n]'")]
    public void A_program_too_large_for_its_board_is_told_what_the_board_holds(string target, string board, string text)
    {
        var platform = Targets.ByName(target)!;
        string source = string.Concat(Enumerable.Range(0, 5).Select(i => $"data t{i}: [u8; 7000] = repeat({i}, 7000)\n")) +
            "fn main() {\n    asm {\n" + string.Concat(Enumerable.Range(0, 5).Select(i => $"        lda t{i}\n")) + "    }\n}";
        var e = Error(source, platform, build: TestTarget.Cartridge(platform, platform.Boards.Single(b => b.Name == board)));
        Assert.Equal("E1012", e.Parts.Code);
        Assert.Matches("^'t[0-4]' needs 7000 bytes, and no program area has room", e.Description);
        Assert.EndsWith($" The board '{board}' {text}", e.Description);
    }

    /// <summary>
    /// The board would hold the program, but fixed data divides the ROM, and one table fits in no part of it (review cartridges-1-copy,
    /// suggestion 1): to make the program smaller, or to use a board with banks, is the wrong fix. The Atari's ROM is divided by the startup
    /// file's byte at $9FFC, which a program cannot move, so moving data is a fix only for a table that would then fit.
    /// </summary>
    [Theory]
    [InlineData("nes", "nrom", "$C100", 17000, true)]
    [InlineData("nes", "uxrom", "$E000", 9000, true)]
    [InlineData("nes", "mmc1", "$E000", 9000, true)]
    [InlineData("c64", "standard", "$A000", 9000, true)]
    [InlineData("atari", "standard", null, 9000, false)]
    [InlineData("atari", "standard", "$B000", 9000, false)]
    [InlineData("atari", "standard", "$B000", 8189, true)]
    public void A_table_too_large_for_the_parts_of_a_divided_rom_is_told_so(string target, string board, string? divider, int size, bool move)
    {
        var platform = Targets.ByName(target)!;
        string build = TestTarget.Cartridge(platform, platform.Boards.Single(b => b.Name == board));
        string Source(int tables) => (divider is null ? "" : $"data h: [u8; 1] @ {divider} = [1]\n") +
            string.Concat(Enumerable.Range(0, tables).Select(i => $"data t{i}: [u8; {size}] = repeat({i}, {size})\n")) +
            "fn main() {\n    asm {\n" + string.Concat(Enumerable.Range(0, tables).Select(i => $"        lda t{i}\n")) + "    }\n}";
        var e = Error(Source(1), platform, build: build);
        Assert.Equal("E1023", e.Parts.Code);
        Assert.StartsWith($"'t0' needs {size} bytes, and no program area has room", e.Description);
        Assert.EndsWith($" The free ROM of the board '{board}' would hold the rest of the program, but not in one piece. Make this piece smaller (split a table or a function in two)" +
            (move ? ", or move the data placed with '@' that divides the ROM" : ""), e.Description);
        // More than the board holds, divided or not.
        Assert.Equal("E1012", Error(Source(4), platform, build: build).Parts.Code);
    }

    [Theory]
    [InlineData("c64", "\"program\": [ \"$0801..=$7FFF\" ]", "E0581", "the board 'standard' gives the code areas ($8000-$9FFF, $A000-$BFFF), and the variables are in RAM, $0800-$7FFF.")]
    [InlineData("atari", "\"program\": [ \"$2000..=$7FFF\" ]", "E0581", "the board 'standard' gives the code areas ($A000-$BFFF, $8000-$9FFF), and the variables are in RAM, $0700-$9C1F.")]
    [InlineData("c64", "\"overlays\": { \"levels\": \"$6000..=$7FFF\" }", "E0577", "The board 'standard' loads no overlays: a cartridge build has no files beside its image.")]
    [InlineData("atari", "\"overlays\": { \"levels\": \"$6000..=$7FFF\" }", "E0577", "The board 'standard' loads no overlays")]
    [InlineData("c64", "\"banks\": { \"levels\": \"$8000..=$9FFF\" }", "E0577", "The board 'standard' has no banks")]
    [InlineData("atari", "\"banks\": { \"levels\": \"$A000..=$BFFF\" }", "E0577", "The board 'standard' has no banks")]
    [InlineData("c64", "\"chr\": { \"tiles\": \"$0000..=$1FFF\" }", "E0577", "The board 'standard' has no CHR ROM")]
    [InlineData("atari", "\"chr\": { \"tiles\": \"$0000..=$1FFF\" }", "E0577", "The board 'standard' has no CHR ROM")]
    public void A_kind_of_memory_the_board_does_not_take_is_an_error(string target, string memory, string code, string text)
    {
        var e = Error("fn main() { }", Targets.ByName(target)!, memory);
        Assert.Equal(code, e.Parts.Code);
        Assert.Contains(text, e.Description);
        Assert.DoesNotContain("uxrom", e.Description);
    }

    [Theory]
    [InlineData("c64", "$8000", "$8000-$9FFF", "$0800-$7FFF")]
    [InlineData("c64", "$9FFF", "$8000-$9FFF", "$0800-$7FFF")]
    [InlineData("atari", "$A123", "$A000-$BFFF", "$0700-$9C1F")]
    public void A_variable_at_an_address_in_rom_is_an_error(string target, string at, string rom, string ram)
    {
        var e = Error($"var x: u8 @ {at}\nfn main() {{ x = 1 }}", Targets.ByName(target)!);
        Assert.Equal("E1013", e.Parts.Code);
        Assert.Equal($"'x' at {at} is in the cartridge's ROM ({rom}), which a program cannot change. Move it to RAM, {ram}", e.Description);
    }

    [Fact]
    public void A_variable_at_an_address_the_image_does_not_reach_is_no_error()
    {
        Compile("var x: u8 @ $9000\nfn main() { x = 1 }", Targets.Atari);
        Assert.Equal("E1013", Error("var x: u8 @ $9000\n" + Large, Targets.Atari).Parts.Code);
        Assert.Equal("E1013", Error("var x: u8 @ $B000\n" + Large, Targets.C64).Parts.Code);
        Compile("var x: u8 @ $C000\n" + Large, Targets.C64);
        // A region in ROM holds no variables either.
        Assert.Equal("E1013", Error("var x: u8 @ low\nfn main() { x = 1 }", Targets.C64, "\"regions\": { \"low\": \"$9000..=$90FF\" }").Parts.Code);
    }

    [Theory]
    [InlineData("c64")]
    [InlineData("atari")]
    public void A_cartridge_needs_main(string target)
    {
        var platform = Targets.ByName(target)!;
        Assert.Contains("main", Error("fn helper() { }", platform).Description);
        var e = Error("export f\nfn f() { }", platform);
        Assert.Contains("main", e.Description);
        Assert.DoesNotContain("NES", e.Description);
    }

    [Theory]
    [InlineData("""{ "cartridge": { "board": "easyflash" } }""", "E0564", "has no board 'easyflash'. Use one of: {boards}")]
    [InlineData("""{ "cartridge": { "board": "standard", "options": [ "16k" ] } }""", "E0565", "The board 'standard' has no option '16k'. Remove the build's \"options\"")]
    public void An_unknown_board_or_an_option_is_an_error(string build, string code, string text)
    {
        foreach (var platform in new[] { Targets.C64, Targets.Atari })
        {
            var e = Error("fn main() { }", platform, build: build);
            Assert.Equal(code, e.Parts.Code);
            Assert.EndsWith(text.Replace("{boards}", string.Join(", ", platform.Boards.Select(b => b.Name))), e.Description);
        }
    }

    [Fact]
    public void The_ataris_io_is_an_error_and_the_c64s_is_not()
    {
        const string Source = "import io\nfn main() { }";
        var e = Error(Source, Targets.Atari);
        Assert.Equal("E0893", e.Parts.Code);
        Assert.StartsWith("The board 'standard' boots no disk, so there is no DOS and no D: device for io.", e.Description);
        Compile(Source, Targets.C64);
    }

    [Fact]
    public void Data_copied_to_ram_overlaps_nothing_and_is_read_only()
    {
        Assert.Equal("E0011", Error("data a: [u8; 4] @ $2000 = [1, 2, 3, 4]\ndata b: [u8; 2] @ $2003 = [1, 2]\nfn main() { }", Targets.C64).Parts.Code);
        Assert.Equal("E0110", Error("data a: [u8; 4] @ $2000 = [1, 2, 3, 4]\nvar b: u8 @ $2003\nfn main() { b = 1 }", Targets.C64).Parts.Code);
        Assert.Equal("E0156", Error("data a: [u8; 4] @ $2000 = [1, 2, 3, 4]\nfn main() { asm { sta a } }", Targets.C64).Parts.Code);
        var outside = Error("data a: [u8; 2] @ $C000 = [1, 2]\nfn main() { }", Targets.C64);
        Assert.Equal("E1018", outside.Parts.Code);
        Assert.Contains("$0800-$7FFF", outside.Description);
        Assert.Equal("E1021", Error("data a: [u8; 2] @ $7FFF = [1, 2]\nfn main() { }", Targets.C64).Parts.Code);
    }

    /// <summary>The startup code copies data that is wholly in RAM; what is partly in the ROM's range is neither (review cartridges-1, finding 2).</summary>
    [Fact]
    public void Data_partly_in_ram_and_partly_in_rom_is_an_error()
    {
        var data = Error("data A1: [u8; 512] @ $7F00 = repeat(1, 512)\nfn main() { }", Targets.C64, "\"reserved\": [ \"$7F00..=$80FF\" ]");
        Assert.Equal("E1021", data.Parts.Code);
        Assert.Equal("'A1' at $7F00-$80FF is partly in the cartridge's ROM ($8000-$BFFF) and partly in RAM, and the startup code copies only data that is wholly in RAM. Move it wholly to RAM or wholly to ROM", data.Description);
        var region = Error("data A1: [u8; 2] @ gfx = [1, 2]\nfn main() { }", Targets.Atari, "\"regions\": { \"gfx\": \"$7000..=$8FFF\" }");
        Assert.Equal("E1022", region.Parts.Code);
        Assert.Equal("'A1' is in the region 'gfx' ($7000-$8FFF), which is partly in the cartridge's ROM ($8000-$BFFF) and partly in RAM, and the startup code copies only data that is wholly in RAM. Move the region wholly to RAM or wholly to ROM", region.Description);
    }

    /// <summary>The user did not write the startup file's data, so the error is at the range that covers it (review cartridges-1, finding 3).</summary>
    [Theory]
    [InlineData("c64", "\"regions\": { \"gfx\": \"$7000..=$8FFF\" }", "$7000-$8FFF (region gfx) overlaps $8000-$8001, where the startup file places 'standard_startup.cold_start'.")]
    [InlineData("c64", "\"reserved\": [ \"$7000..=$8002\" ]", "$7000-$8002 (reserved) overlaps $8002-$8003, where the startup file places 'standard_startup.warm_start'.")]
    [InlineData("atari", "\"regions\": { \"gfx\": \"$BE00..=$BFFF\" }", "$BE00-$BFFF (region gfx) overlaps $BFFA-$BFFB, where the startup file places 'standard_startup.start_address'.")]
    public void A_range_over_the_startup_files_data_is_an_error_at_the_range(string target, string memory, string text)
    {
        var e = Error("fn main() { }", Targets.ByName(target)!, memory);
        Assert.Equal("E1020", e.Parts.Code);
        Assert.Equal(text + " Move the range, or make it smaller", e.Description);
        Assert.EndsWith("grousy.json", e.Pos.File);
    }

    /// <summary>The Atari's byte at $9FFC is not in an 8 KB image, so a range may cover it there.</summary>
    [Fact]
    public void A_range_over_startup_data_that_the_image_does_not_hold_is_no_error()
    {
        const string Region = "\"regions\": { \"top\": \"$9F00..=$9FFF\" }";
        Compile("var x: u8 @ top\nfn main() { x = 1 }", Targets.Atari, Region);
        Assert.Equal("E1020", Error(Large, Targets.Atari, Region).Parts.Code);
    }

    /// <summary>The error names the program's data, not the label of its bytes in ROM (review cartridges-1, finding 4).</summary>
    [Fact]
    public void Copied_data_that_does_not_fit_in_rom_is_named()
    {
        var e = Error("data A1: [u8; 10000] @ $1000 = repeat(1, 10000)\ndata B1: [u8; 10000] @ $3710 = repeat(2, 10000)\nfn main() { }", Targets.C64);
        Assert.Equal("E1012", e.Parts.Code);
        Assert.StartsWith("'A1, B1' needs 20000 bytes, and no program area has room for them in one piece", e.Description);
    }

    [Fact]
    public void Data_that_fills_the_ram_for_variables_is_an_error()
    {
        var e = Error("data a: [u8; 256] @ $7F00 = repeat(1, 256)\nfn main() { }", Targets.C64, "\"reserved\": [ \"$0800..=$7EFF\" ]");
        Assert.Equal("E1017", e.Parts.Code);
        Assert.Equal("No RAM is left for variables: the data placed with '@' fills $7F00-$7FFF. Move some of the data, or make a reserved range smaller", e.Description);
    }

    // ---------- The package's fields ----------

    /// <summary>The C64's <c>platform.json</c> with <paramref name="change"/> made to its text.</summary>
    private static CompileError PackageError(Func<string, string> change)
    {
        string path = Path.Combine(Targets.C64.Folder, PlatformFile.FileName), text = File.ReadAllText(path), changed = change(text);
        Assert.NotEqual(text, changed);
        return Assert.Throws<CompileError>(() => PlatformFile.Parse(changed, path));
    }

    private const string C64Variables = "\"variables\": \"$0800..=$7FFF\"";

    [Fact]
    public void A_board_of_a_platform_with_program_files_gives_its_ram_for_variables()
    {
        var none = PackageError(t => t.Replace(C64Variables + ",", ""));
        Assert.Equal("E1014", none.Parts.Code);
        Assert.StartsWith("The board 'standard' has no 'variables'", none.Description);
        var many = PackageError(t => t.Replace(C64Variables, "\"variables\": [ \"$0800..=$7FFF\", \"$0800..=$7FFF\", \"$0800..=$7FFF\" ]"));
        Assert.Equal("E1015", many.Parts.Code);
        Assert.Equal("E1015", PackageError(t => t.Replace(C64Variables, "\"variables\": [ ]")).Parts.Code);
    }
}
