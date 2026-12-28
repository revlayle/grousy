using Grousy.Compiler.Syntax;
using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The C64's board <c>ultimax</c> (spec 12.2, "Cartridges"; roadmap "ultimax"): ROM in place of the KERNAL, with the CPU's vectors in
/// it, RAM at $0000-$0FFF only, a startup file that sets up the chips, and an error for each thing that needs the KERNAL.
/// </summary>
[Trait("Platform", "c64")]
public class UltimaxTests
{
    private const int CrtHeader = 0x40, ChipHeader = 0x10, Chip = 0x2000;

    private static string Build(string memory = "") =>
        """{ "cartridge": { "board": "ultimax" }""" + (memory == "" ? "" : $", \"memory\": {{ {memory} }}") + " }";

    private static CompileResult Compile(string source, string memory = "") => Run.Compile(source, platform: Targets.C64, build: Build(memory));

    private static Run RunCart(string source, string memory = "", long irqEvery = 0) =>
        Run.Program(source, platform: Targets.C64, build: Build(memory), irqEvery: irqEvery);

    private static CompileError Error(string source, string memory = "") => Assert.Throws<CompileError>(() => Compile(source, memory));

    /// <summary>Data that makes the image 16 KB, and a function that reads its end.</summary>
    private const string Padding = "data pad1: [u8; 4500] = repeat(7, 4500)\ndata pad: [u8; 4500] = repeat(7, 4500)\nvar from_pad: u8\nfn read_pad() {\n    asm {\n        lda pad+4499\n        sta from_pad\n    }\n}\n";
    private const string Small = "var a: u8\nfn main() { a = 1 }";
    private const string Large = Padding + "fn main() { read_pad() }";

    private static int Word(byte[] bytes, int at) => bytes[at] | bytes[at + 1] << 8;

    // ---------- The image ----------

    [Theory]
    [InlineData(Small, new[] { 0xE000 })]
    [InlineData(Large, new[] { 0x8000, 0xE000 })]
    public void The_file_is_a_crt_with_exrom_1_and_game_0_and_a_packet_for_each_8_kb(string source, int[] chips)
    {
        var f = Compile(source).File;
        Assert.Equal(CrtHeader + chips.Length * (ChipHeader + Chip), f.Length);
        Assert.Equal([0, 0, 1, 0], f[0x16..0x1A]);                  // type 0, EXROM 1, GAME 0
        for (int i = 0; i < chips.Length; i++)
        {
            int at = CrtHeader + i * (ChipHeader + Chip);
            Assert.Equal([0x43, 0x48, 0x49, 0x50, 0, 0, 0x20, 0x10, 0, 0, 0, 0, (byte)(chips[i] >> 8), 0, 0x20, 0], f[at..(at + ChipHeader)]);
        }
    }

    [Fact]
    public void The_vectors_are_in_rom()
    {
        var plain = Compile(Small);
        Assert.Equal(plain.Entry, Word(plain.File, plain.File.Length - 4));
        Assert.Equal(0xE000, plain.Entry);
        int ignore = Word(plain.File, plain.File.Length - 6);
        Assert.Equal(ignore, Word(plain.File, plain.File.Length - 2));
        Assert.Equal(0x40, plain.File[CrtHeader + ChipHeader + ignore - 0xE000]);        // rti

        var set = Compile("interrupt fn frame() { }\ninterrupt fn key() { }\ndata irq_vector: u16 @ $FFFE = addr(frame)\ndata nmi_vector: u16 @ $FFFA = addr(key)\nfn main() { }");
        Assert.Equal((set.Symbols["key"], set.Symbols["frame"]), (Word(set.File, set.File.Length - 6), Word(set.File, set.File.Length - 2)));
    }

    [Fact]
    public void The_size_follows_from_the_program()
    {
        string Source(int n) => $"data pad: [u8; {n}] = repeat(7, {n})\nvar a: u8\nfn main() {{\n    asm {{\n        lda pad\n        sta a\n    }}\n}}";
        int full = Chip - (Compile(Source(1000)).Segments.Sum(s => s.Bytes.Length) - 1000);
        // No word of the RAM: both pieces are the C64's own.
        Assert.Contains("Cartridge: ultimax, 8 KB of ROM at $E000-$FFFF\n", Compile(Source(full)).Report.ReplaceLineEndings("\n"));
        Assert.Contains("16 KB of ROM at $8000-$9FFF, $E000-$FFFF", Compile(Source(full + 1)).Report);
        string Two(int n) => Source(full).Replace("fn main", $"data more: [u8; {n}] = repeat(7, {n})\nfn main");
        Assert.Contains("16 KB of ROM", Compile(Two(Chip)).Report);
        var e = Error(Two(Chip + 1));
        Assert.Equal("E1012", e.Parts.Code);
        Assert.EndsWith(" The board 'ultimax' holds at most 16 KB of the program ($8000-$9FFF, $E000-$FFFF). Make the program smaller, or use a board with banks: magicdesk", e.Description);
    }

    // ---------- Memory ----------

    /// <summary>Variables in both pieces of RAM and in zero page, initial values, data copied to RAM and data left in ROM, at 8 and at 16 KB.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_program_runs_with_its_variables_in_both_pieces_of_ram(bool large)
    {
        string source = """
            data CHARS: [u8; 8] @ $FE00 = [1, 2, 3, 4, 5, 6, 7, 8]
            data SHIP: [u8; 63] @ $0F80 = repeat($A5, 63)
            var first: [u8; 1900]
            var second: [u8; 256]
            var start: [u8; 100] = repeat(9, 100)
            var sum: u8
            fn main() {
                for i in 0..8 { sum += CHARS[i] }
                for i in 0..100 { sum += start[i] }
                second[255] += 1
                asm {
                    lda #3
                    sta first+1899
                    lda first+1899
                    clc
                    adc sum
                    adc second+254
                    sta sum
                }
                sum += SHIP[62]
            }
            """;
        var r = RunCart(large ? source.Replace("fn main() {", Padding + "fn main() {\n    read_pad()") : source);
        Assert.Contains($"{(large ? 16 : 8)} KB of ROM", r.Result.Report);
        Assert.Equal(unchecked((byte)(36 + 900 + 3 + 0xA5)), r.U8("sum"));
        Assert.All(new[] { "first", "second", "start" }, name => Assert.True(r.Address(name) is >= 0x0200 and < 0x0400 or >= 0x0800 and < 0x0F80, $"{name} at {r.Address(name):X4}"));
        Assert.Contains(new[] { "second", "start" }, name => r.Address(name) < 0x0400);
        Assert.Equal((0, 1), (r.U8("second", 254), r.U8("second", 255)));
        if (large) Assert.Equal(7, r.U8("from_pad"));
        Assert.All(r.Ram.Bytes[0x0400..0x07E8], b => Assert.Equal(0x20, b));
    }

    /// <summary>The first piece taken by the build's map leaves the second, at both sizes of the image.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_piece_of_ram_is_enough(bool large)
    {
        var r = Compile((large ? Padding : "") + $"noinit var buffer: [u8; 200]\nfn main() {{ {(large ? "read_pad() " : "")}\n    asm {{ sta buffer }}\n}}", "\"reserved\": [ \"$0800..=$0FFF\" ]");
        Assert.InRange(r.Symbols["buffer"], 0x0200, 0x0400 - 200);
        var e = Error((large ? Padding : "") + $"noinit var buffer: [u8; 600]\nfn main() {{ {(large ? "read_pad() " : "")}\n    asm {{ sta buffer }}\n}}", "\"reserved\": [ \"$0800..=$0FFF\" ]");
        Assert.Equal("E0714", e.Parts.Code);
    }

    /// <summary>
    /// The board's zero page is $02-$FF. A variable that the compiler puts where the platform's map has the KERNAL's volatile bytes ($A0-$A2,
    /// $C5) is a plain one: the code is that of the same function with its variable elsewhere.
    /// </summary>
    [Fact]
    public void Zero_page_is_the_programs()
    {
        string Source(int before) => $$"""
            noinit var before: [u8; {{before}}] @ zp
            var x: u8 @ zp
            var y: u8
            fn step() {
                x = 1
                x = 2
                y = x
                x = x + 1
                y += x
            }
            fn main() {
                asm { sta before }
                step()
                step()
            }
            """;
        var clock = Compile(Source(0xA0 - 2));
        Assert.Equal(0xA0, clock.Symbols["x"]);
        var low = Compile(Source(4));
        Assert.True(low.Symbols["x"] < 0x90);
        Assert.Equal(Listing.Code(low, "step"), Listing.Code(clock, "step"));
        Assert.Equal(10, RunCart(Source(0xA0 - 2)).U8("y") * 2);
        Assert.Contains("254 are free", Error(Source(255)).Description);
        Assert.Contains("146 are free", Assert.Throws<CompileError>(() => Run.Compile(Source(150), platform: Targets.C64)).Description);
    }

    [Fact]
    public void The_startup_sets_up_the_chips()
    {
        var ram = RunCart(Small).Ram.Bytes;
        Assert.Equal((0x1B, 0x08, 0x1C), (ram[0xD011], ram[0xD016], ram[0xD018]));
        Assert.Equal((14, 6), (ram[0xD020], ram[0xD021]));
        Assert.Equal((0, 0), (ram[0xD015], ram[0xD01A]));
        Assert.All(ram[0xD400..0xD419], b => Assert.Equal(0, b));
        Assert.All(ram[0xD800..0xDC00], b => Assert.Equal(14, b));
        Assert.Equal((0x7F, 0xFF, 0x00), (ram[0xDC00], ram[0xDC02], ram[0xDC03]));
        Assert.Equal((0x07, 0x3F), (ram[0xDD00], ram[0xDD02]));
        Assert.Equal((0x2F, 0x37), (ram[0x00], ram[0x01]));
    }

    // ---------- Running ----------

    /// <summary>The program's own handler, named by the vector in ROM, with the multiplexer's and the scroller's raster code in it.</summary>
    [Fact]
    public void Sprites_and_scroll_run_from_the_programs_own_handler()
    {
        const string Source = """
            import c64
            import scroll(SCREEN_A = $0400, SCREEN_B = $0800)
            import sprites(COUNT = 9, SCREEN = $0400, SCREEN2 = $0800)
            const fn cells() -> [int; _] {
                var m = repeat(0, 2000)
                for i in 0..2000 { m[i] = i % 251 }
                return m
            }
            data MAP: [u8; 2000] = cells()
            data irq_vector: u16 @ $FFFE = addr(frame)
            interrupt fn frame() {
                if sprites.raster() { scroll.top() }
            }
            fn main() {
                scroll.set_map(addr(MAP), 50)
                scroll.draw(0, 0)
                sprites.init()
                for i in 0..9 {
                    sprites.xpos[i] = 100
                    sprites.ypos[i] = 50 + (i << 2)
                    sprites.frame[i] = 192 + i
                    sprites.flags[i] = sprites.VISIBLE
                }
                sprites.ypos[8] = 150
                sprites.update()
                c64.vic.control1 &= $7F
                c64.vic.raster = sprites.TOP_LINE
                c64.vic.irq_enable = 1
                c64.interrupts_on()
                for _ in 0..20 {
                    scroll.wait_frame()
                    scroll.move(1, 0)
                }
                while c64.vic.raster < 160 { }          // the ninth sprite is written
            }
            """;
        var result = Compile(Source, "\"reserved\": [ \"$0800..=$0BFF\" ]");
        C64Chips? chips = null;
        var r = Run.Of(result, bus: b => chips = new C64Chips(b, _ => 0));
        Assert.True(r.U8("sprites.frames") >= 20);
        Assert.Equal(2, r.U16("scroll.cell_x"));
        int screen = r.U8("scroll.front") == 0 ? 0x0400 : 0x0800;
        for (int row = 0; row < 25; row++)
            for (int col = 0; col < 40; col++)
                if ((row * 50 + 2 + col) % 251 != r.Ram.Bytes[screen + row * 40 + col]) Assert.Fail($"row {row}, column {col}: {r.Ram.Bytes[screen + row * 40 + col]}");
        Assert.Equal(200, r.Ram.Bytes[screen + 0x3F8]);          // the ninth sprite, on the first one's hardware sprite
        Assert.Equal(193, r.Ram.Bytes[screen + 0x3F9]);
    }

    /// <summary>
    /// The program's own code at an address where the KERNAL has a routine with a stand-in ($FFD2) runs, and a function declared at an address
    /// in the program's own data is no call of the KERNAL.
    /// </summary>
    [Fact]
    public void The_programs_own_code_runs_where_the_kernals_routines_are()
    {
        const string Source = "data CODE: [u8; 4] @ $FFD2 = [$EE, $00, $0C, $60]\nfn bump() @ $FFD2\nvar n: u8 @ $0C00\nfn main() {\n    n = 5\n    bump()\n    bump()\n}";
        Assert.Equal(7, RunCart(Source).Ram.Bytes[0x0C00]);
        var run = Runner.Run(Compile(Source));
        Assert.True(run.Returned, run.Stop);
        Assert.Equal(7, run.Ram.Bytes[0x0C00]);
    }

    [Theory]
    [InlineData(true, 5)]
    [InlineData(false, 0)]
    public void Grousy_run_raises_an_irq_when_the_program_sets_the_vector(bool set, int interrupts)
    {
        string source = $"import c64\nvar n: u8\ninterrupt fn tick() {{ n += 1 }}\n{(set ? "data irq_vector: u16 @ $FFFE = addr(tick)\n" : "")}fn main() {{\n    c64.interrupts_on()\n    {(set ? "while n < 5 { }" : "for _ in 0..250 { c64.vic.border = 1 }")}\n}}";
        var run = Runner.Run(Compile(source), new RunOptions { IrqEvery = 500, MaxCycles = 100_000 });
        Assert.True(run.Returned, run.Stop);
        Assert.Equal(interrupts, run.Interrupts);
    }

    // ---------- Errors ----------

    /// <summary>What sets a vector at run time, by the shortest way from the program's own code; the fix is the vector as data.</summary>
    [Theory]
    [InlineData("c64.set_irq(addr(tick))", "irq", "main -> c64.set_irq")]
    [InlineData("c64.set_nmi(addr(tick))", "nmi", "main -> c64.set_nmi")]
    [InlineData("c64.kernal_off()", "nmi", "main -> c64.kernal_off")]
    [InlineData("sprites.start()", "irq", "main -> sprites.start -> c64.set_irq")]
    [InlineData("scroll.start()", "irq", "main -> scroll.start -> c64.set_irq")]
    [InlineData("other()", "irq", "other -> c64.set_irq")]
    [InlineData("addr(late)", "irq", "late -> c64.stable")]
    [InlineData("w = addr(c64.kernal_off)", "nmi", "main -> c64.kernal_off")]
    [InlineData("w = OFF[0]", "nmi", "main -> c64.kernal_off")]
    public void Changing_a_vector_is_an_error(string statement, string vector, string way)
    {
        string body = statement == "addr(late)" ? "w = addr(late)" : statement;
        var e = Error("import c64\nimport sprites\nimport scroll(SCREEN_A = $0400, SCREEN_B = $0800)\nvar w: u16\ninterrupt fn tick() { }\nfn other() { c64.set_irq(addr(tick)) }\n" +
            (statement.Contains("OFF") ? "data OFF: [u16; 1] = [addr(c64.kernal_off)]" : "") +
            (statement == "addr(late)" ? "interrupt fn late() { c64.stable() }" : "") + $"\nfn main() {{\n    {body}\n}}");
        int at = vector == "irq" ? 0xFFFE : 0xFFFA;
        string own = way[..way.IndexOf(' ')];
        Assert.Equal("E1013", e.Parts.Code);
        Assert.Equal($"'c64.cpu_{vector}_vector' at ${at:X4}-${at + 1:X4} is in the cartridge's ROM ($E000-$FFFF), which a program cannot change, and '{own}' uses it ({way}). " +
            $"Write data {vector}_vector: u16 @ ${at:X4} = addr({vector}), with your interrupt fn, and do not change it at run time", e.Description);
        Assert.Equal(own switch { "other" => 6, "late" => 7, _ => 8 }, e.Pos.Line);
    }

    [Fact]
    public void A_variable_in_the_rom_is_an_error()
    {
        var vector = Error("var irq: u16 @ $FFFE\nfn main() { irq = 1 }");
        Assert.Equal("'irq' at $FFFE-$FFFF is in the cartridge's ROM ($E000-$FFFF), which a program cannot change. " +
            "Write data irq_vector: u16 @ $FFFE = addr(irq), with your interrupt fn, and do not change it at run time", vector.Description);
        var plain = Error("var v: u8 @ $E800\nfn main() { v = 1 }");
        Assert.Equal("'v' at $E800 is in the cartridge's ROM ($E000-$FFFF), which a program cannot change. Move it to RAM, $0800-$0FFF", plain.Description);
        Assert.Equal((1, 1), (plain.Pos.Line, plain.Pos.Column));
        // More than the vector: a buffer that reaches the end of the ROM is not meant as one.
        var buffer = Error("var buf: [u8; 200] @ $FF38\nfn main() { buf[1] = 3 }");
        Assert.Equal("'buf' at $FF38-$FFFF is in the cartridge's ROM ($E000-$FFFF), which a program cannot change. Move it to RAM, $0800-$0FFF", buffer.Description);
        Assert.Contains("Write data nmi_vector", Error("var high: u8 @ $FFFB\nfn main() { high = 1 }").Description);
    }

    [Theory]
    [InlineData("c64.chrout(65)", "'main' uses 'c64.chrout' at $FFD2, a")]
    [InlineData("w = c64.getin()", "'main' uses 'c64.getin' at $FFE4, a")]
    [InlineData("c64.warm_start()", "'main' uses 'c64.warm_start' at $E37B, a")]
    [InlineData("c64.print(addr(T), 1)", "'main' uses 'c64.chrout' at $FFD2 (main -> c64.print -> c64.chrout), a")]
    [InlineData("say()", "'say' uses 'c64.chrout' at $FFD2 (say -> c64.print -> c64.chrout), a")]
    [InlineData("w = c64.load(addr(T), 1, 8) as u8", "'main' uses 'io.setnam' at $FFBD (main -> c64.load -> io.setnam), a")]
    [InlineData("asm { jsr c64.chrout }", "'main' uses 'c64.chrout' at $FFD2, a")]
    [InlineData("mine()", "'main' uses 'mine' at $E544, a")]
    public void Calling_the_kernal_is_an_error(string statement, string start)
    {
        var e = Error($"import c64\ndata T = \"A\"\nvar w: u8\nfn mine() @ $E544\nfn say() {{ c64.print(addr(T), 1) }}\nfn main() {{\n    {statement}\n}}");
        Assert.Equal("E1024", e.Parts.Code);
        Assert.Equal(start + " routine of the machine's ROM, and the cartridge's ROM ($E000-$FFFF) is in its place. Remove the call, or the addr() of it, or use a board that leaves the machine's ROM there", e.Description);
        Assert.Equal(statement == "say()" ? 5 : 6, e.Pos.Line);
    }

    /// <summary>A jump through the address would go into the cartridge's ROM, as a call does.</summary>
    [Theory]
    [InlineData("w = addr(c64.chrout)")]
    [InlineData("w = TABLE[0]")]
    public void The_address_of_a_kernal_routine_is_an_error(string statement)
    {
        var e = Error($"import c64\nvar w: u16\n{(statement.Contains("TABLE") ? "data TABLE: [u16; 1] = [addr(c64.chrout)]" : "")}\nfn main() {{\n    {statement}\n}}");
        Assert.Equal("E1024", e.Parts.Code);
        Assert.Equal($"'main' uses 'c64.chrout' at $FFD2, a routine of the machine's ROM, and the cartridge's ROM ($E000-$FFFF) is in its place. " +
            "Remove the call, or the addr() of it, or use a board that leaves the machine's ROM there", e.Description);
        Assert.Equal(4, e.Pos.Line);
    }

    /// <summary>On the board `standard` the KERNAL stays, and 16 KB take the place of BASIC's ROM.</summary>
    [Fact]
    public void A_routine_of_basic_is_an_error_under_a_16_kb_cartridge()
    {
        CompileResult Standard(string more) => Run.Compile($"import c64\n{more}fn list() @ $A69C\nfn main() {{\n    {(more == "" ? "" : "read_pad()")}\n    c64.chrout(65)\n    list()\n}}", platform: Targets.C64, build: TestTarget.Cartridge(Targets.C64));
        Assert.Contains("8 KB of ROM", Standard("").Report);
        Assert.StartsWith("'main' uses 'list' at $A69C, a routine", Assert.Throws<CompileError>(() => Standard(Padding)).Description);
    }

    [Fact]
    public void Importing_io_is_an_error()
    {
        var e = Error("import c64\nimport io\nfn main() { io.close(1) }");
        Assert.Equal(("E0893", 2), (e.Parts.Code, e.Pos.Line));
        Assert.Equal("The board 'ultimax' has no KERNAL, which io calls. Remove the import", e.Description);
        Compile("import c64\nfn main() { c64.vic.border = 1 }");           // c64 imports io itself
    }

    /// <summary>Documented, and no error (decision 2026-12-27): nothing reads $0314 here.</summary>
    [Fact]
    public void Set_kernal_irq_compiles() => Compile("import c64\ninterrupt fn tick() { }\nfn main() { c64.set_kernal_irq(addr(tick)) }");

    /// <summary>The machine has no RAM at $2000 with the board in it. At $0400, the screen, the build's map reserves the place.</summary>
    [Fact]
    public void Data_goes_only_where_there_is_ram()
    {
        Assert.Equal("E1018", Error("data D: [u8; 2] @ $2000 = [1, 2]\nfn main() { }").Parts.Code);
        const string Screen = "data D: [u8; 2] @ $0400 = [1, 2]\nfn main() { }";
        Assert.Equal("E1018", Error(Screen).Parts.Code);
        Assert.Equal([1, 2, 0x20], RunCart(Screen, "\"reserved\": [ \"$0400..=$07FF\" ]").Ram.Bytes[0x0400..0x0403]);
    }

    [Theory]
    [InlineData("\"overlays\": { \"levels\": \"$0800..=$0BFF\" }", "loads no overlays")]
    [InlineData("\"banks\": { \"levels\": \"$8000..=$9FFF\" }", "has no banks")]
    [InlineData("\"program\": [ \"$E000..=$EFFF\" ]", "$0800-$0FFF and $0200-$03FF")]
    public void The_builds_map_has_no_place_for_these(string memory, string text) => Assert.Contains(text, Error(Small, memory).Description);
}
