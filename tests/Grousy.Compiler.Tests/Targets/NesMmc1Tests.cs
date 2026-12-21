using Grousy.Compiler.Syntax;
using Grousy.Compiler.Tools;
using Grousy.Cpu;
using Grousy.Plugins.Nes;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The MMC1 board (spec 12.2, roadmap MMC1): the variables in two memories, the image with a reset stub in
/// every bank, the startup code, <c>mmc1.select</c> and the emulator's model. The emulator's MMC1 starts with bank 0
/// at $C000, the RAM off and bits in its shift register, so every run here needs the stub and the whole setup.
/// </summary>
public class NesMmc1Tests : TempFolderTest
{
    /// <summary>A build on MMC1 (spec 12.4), with no bank area unless <paramref name="banks"/>.</summary>
    private static string Mmc1(string mirroring = "vertical", bool banks = false) =>
        $$"""{ "cartridge": { "board": "mmc1", "options": [ "{{mirroring}}" ] }{{(banks ? ", \"memory\": { \"banks\": { \"levels\": \"$8000..=$BFFF\" } }" : "")}} }""";

    private static readonly string Banks = Mmc1(banks: true);

    private string Write(string name, string source)
    {
        var path = Path.Combine(_dir.FullName, name + ".grousy");
        File.WriteAllText(path, source);
        return path;
    }

    /// <param name="build">The build's description; MMC1 with vertical mirroring if null.</param>
    private static CompileResult Compile(string source, string? path = null, string? build = null) =>
        GrousyCompiler.Compile(source, new() { Platform = Targets.Nes, SourcePath = path, Build = TestTarget.Build(source, Targets.Nes, build ?? Mmc1(), path) });

    private static Run RunNes(string source, string? path = null, string? build = null) =>
        Run.Program(source, platform: Targets.Nes, sourcePath: path, build: build ?? Mmc1());

    private static CompileError Error(string source, string? path = null, string? build = null) => Assert.Throws<CompileError>(() => Compile(source, path, build));

    private string WriteTwoBanks()
    {
        Write("level1", "data MARK: [u8; 3] = [10, 20, 30]\nfn run() -> u8 using A { return MARK[1] + 6 }\n");
        Write("level2", "data MARK: [u8; 2] = [100, 7]\nfn run() -> u8 using A { return MARK[1] + 40 }\n");
        return """
            import mmc1
            import level1 @ levels[0]
            import level2 @ levels[4]
            var map: [u8; 2000]
            var a: u8
            var b: u8
            var c: u8
            fn main() {
                var p: ptr u8 = addr(map) + 1990
                mmc1.select(4)
                p[9] = level2.run()
                mmc1.select(0)
                a = level1.run()
                b = p[9]
                mmc1.select(4)
                c = level2.run()
            }
            """;
    }

    // ---------- The image and the startup code ----------

    [Fact]
    public void Code_in_two_banks_and_variables_past_0800_run()
    {
        var main = WriteTwoBanks();
        var r = RunNes(main, Write("main", main), build: Banks);
        Assert.Equal(26, r.U8("a"));
        Assert.Equal(47, r.U8("b"));
        Assert.Equal(47, r.U8("c"));
        Assert.Equal(4, r.Nes!.SelectedBank);
        Assert.InRange(r.Address("map"), 0x6000, 0x7FFF - 1999);
        Assert.Equal(47, r.U8("map", 1999));
        Assert.InRange(r.Address("level1.run"), 0x8000, 0xBFEF);
        Assert.InRange(r.Address("level2.run"), 0x8000, 0xBFEF);
    }

    [Fact]
    public void Every_bank_ends_with_the_reset_stub_and_vectors_to_it()
    {
        var main = WriteTwoBanks();
        var r = Compile(main, Write("main", main), build: Banks);
        Assert.Equal(8, r.File[4]);             // banks 0 to 4 and the fixed one: 6, so 8
        Assert.Equal(0, r.File[5]);             // CHR RAM
        Assert.Equal(0x11, r.File[6]);          // mapper 1, vertical mirroring
        Assert.Equal(new byte[9], r.File[7..16]);
        Assert.Equal(16 + 8 * 0x4000, r.File.Length);
        byte[] Bank(int n) => r.File[(16 + n * 0x4000)..(16 + (n + 1) * 0x4000)];
        // sei; ldx #$FF; stx $8000; jmp $C000; rti, then NMI and IRQ to the rti and reset to the stub.
        byte[] tail = [0x78, 0xA2, 0xFF, 0x8E, 0x00, 0x80, 0x4C, 0x00, 0xC0, 0x40, 0xF9, 0xFF, 0xF0, 0xFF, 0xF9, 0xFF];
        for (int n = 0; n < 8; n++) Assert.Equal(tail, Bank(n)[0x3FF0..]);
        Assert.Equal(0x78, Bank(7)[0]);         // the startup code
        Assert.Equal(0xFFF0, r.Entry);
        Assert.Equal([100, 7], Bank(4)[(r.Symbols["level2.MARK"] - 0x8000)..][..2]);
        Assert.All(Bank(1)[..0x3FF0], b => Assert.Equal(0xFF, b));
        Assert.Contains("Cartridge: mmc1 (mapper 1), vertical mirroring, 128 KB of PRG ROM in 8 banks of 16 KB, the last fixed at $C000-$FFFF, CHR RAM, 8 KB of PRG RAM at $6000-$7FFF", r.Report);
        // Mesen labels: the board's RAM by its offset.
        var lines = r.Labels.Split('\n', StringSplitOptions.TrimEntries);
        Assert.Contains($"NesWorkRam:{r.Symbols["map"] - 0x6000:X4}:map", lines);
        Assert.Contains($"NesPrgRom:{4 * 0x4000 + r.Symbols["level2.run"] - 0x8000:X4}:level2_run", lines);
        Assert.Contains($"NesPrgRom:{7 * 0x4000 + r.Symbols["main"] - 0xC000:X4}:main", lines);
    }

    [Fact]
    public void The_programs_vectors_are_only_in_the_fixed_bank()
    {
        Write("level1", "fn run() { }\n");
        var main = "import level1 @ levels[0]\n" + """
            var frames: u8
            interrupt fn frame() { frames += 1 }
            data nmi: u16 @ $FFFA = addr(frame)
            fn main() { }
            """;
        var r = Compile(main, Write("main", main), build: Banks);
        int frame = r.Symbols["frame"];
        Assert.Equal([(byte)frame, (byte)(frame >> 8), 0xF0, 0xFF, 0xF9, 0xFF], r.File[^6..]);
        Assert.Equal([0xF9, 0xFF, 0xF0, 0xFF, 0xF9, 0xFF], r.File[(16 + 0x3FFA)..(16 + 0x4000)]);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 4)]
    [InlineData(14, 16)]
    public void The_size_follows_the_highest_bank(int bank, int banks)
    {
        Write("level1", "fn run() -> u8 using A { return 9 }\n");
        var main = $"import mmc1\nimport level1 @ levels[{bank}]\n" + $"var a: u8\nfn main() {{\n    mmc1.select({bank})\n    a = level1.run()\n}}\n";
        var r = RunNes(main, Write("main", main), build: Banks);
        Assert.Equal(9, r.U8("a"));
        Assert.Equal(bank, r.Nes!.SelectedBank);
        Assert.Equal(banks, r.Result.File[4]);
        Assert.Equal(16 + banks * 0x4000, r.Result.File.Length);
    }

    [Fact]
    public void Without_banks_the_image_is_one_bank()
    {
        var r = RunNes("var x: u8\nfn main() { x = 3 }");
        Assert.Equal(3, r.U8("x"));
        Assert.Equal(1, r.Result.File[4]);
    }

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("vertical", "lda #$0E", 0x11, 0x2000, 0x2400)]
    [InlineData("horizontal", "lda #$0F", 0x10, 0x2000, 0x2000)]
    public void The_startup_code_sets_the_board_up(string mirroring, string control, int header, int first, int second)
    {
        var r = RunNes("var x: u8\nfn main() { x = 1 }", build: Mmc1(mirroring));
        Assert.Equal(header, r.Result.File[6]);
        Assert.Equal((first, second), (r.Nes!.Map(0x2000), r.Nes.Map(0x2400)));
        Assert.Equal(0, r.Nes.SelectedBank);
        Assert.Equal(
            "sei|cld|ldx #$40|stx $4017|ldx #$FF|txs|inx|stx $2000|stx $2001|stx $4010|" +
            control + "|ldy #$05|sta $8000|lsr a|dey|bne control|" +
            "lda #$00|ldy #$05|sta $A000|lsr a|dey|bne chr|" +
            "lda #$00|ldy #$05|sta $E000|lsr a|dey|bne prg|" +
            "bit $2002|bit $2002|bpl vblank|txa|" +
            "sta $00,x|sta $0100,x|sta $0200,x|sta $0300,x|sta $0400,x|sta $0500,x|sta $0600,x|sta $0700,x|inx|bne clear_ram|" +
            "tay|ldx #$60|stx $01|sta ($00),y|iny|bne clear_work_ram|inx|stx $01|bpl clear_work_ram|sta $01|" +
            "bit $2002|bpl vblank|jmp setup_values|jsr main|jmp halt",
            // The package's startup file (spec 12.2): its local labels without their digits (vblank1 and vblank2 are both vblank).
            System.Text.RegularExpressions.Regex.Replace(Listing.Code(r, Listing.Startup), @"mmc1_startup\.reset\.([a-z_]+)\d+\b", "$1"));
    }

    [Fact]
    public void The_startup_code_clears_both_memories_and_its_pointer()
    {
        var r = RunNes("fn main() { }");
        Assert.All(r.Ram.Bytes[0x6000..0x8000], b => Assert.Equal(0, b));
        Assert.All(r.Ram.Bytes[..0x0100], b => Assert.Equal(0, b));
        Assert.All(r.Ram.Bytes[0x0200..0x0800], b => Assert.Equal(0, b));
    }

    [Fact]
    public void The_nmi_and_the_ppu_work_as_on_the_other_boards()
    {
        var r = RunNes("import nes\n" + """
            interrupt fn frame() { nes.vblank() }
            data nmi_vector: u16 @ $FFFA = addr(frame)
            data TILES: [u8; 16] = [i + 1 for i in 0..16]
            var big: [u8; 1600]
            var n: u8
            fn main() {
                nes.ppu_copy(addr(TILES), $0010, len(TILES))
                nes.ppu.ctrl = nes.NMI_ON
                nes.wait_frame()
                nes.wait_frame()
                n = nes.frames
            }
            """);
        Assert.Equal(2, r.U8("n"));
        Assert.Equal(Enumerable.Range(1, 16).Select(i => (byte)i), r.Nes!.Ppu[0x10..0x20]);
        Assert.Equal(0, r.Address("nes.oam") & 0xFF);
    }

    [Fact]
    public void A_reset_from_any_state_of_the_board_starts_the_program_again()
    {
        // Run in Mesen too. The first run leaves bank 1 at $C000 (PRG mode 2 keeps bank 0, where the code is, at $8000),
        // the RAM off and two bits in the shift register, so the reset goes through bank 1's vector and stub.
        Write("trash", """
            asm fn reset() {
                lda #$08
                ldy #5
            .control:
                sta $8000
                lsr a
                dey
                bne .control
                lda #$1F
                ldy #5
            .chr:
                sta $A000
                lsr a
                dey
                bne .chr
                lda #$11
                ldy #5
            .prg:
                sta $E000
                lsr a
                dey
                bne .prg
                lda #1
                sta $8000
                sta $8000
                jmp ($FFFC)
            }
            """);
        var main = """
            import nes
            import mmc1
            import trash @ levels[0]
            import other @ levels[1]
            var big: [u8; 1537]
            var runs: u8
            var cleared: u8
            fn main() {
                // CHR RAM keeps its bytes through the reset. The first read of ppu.value gives its old buffer.
                nes.ppu_address($1FF0)
                runs = nes.ppu.value
                runs = nes.ppu.value
                var p: ptr u8 = addr(big) + 1530
                cleared = p[6]
                p[6] = 99
                if runs != 3 {
                    nes.ppu_fill($1FF0, 3, 1)
                    mmc1.select(0)
                    trash.reset()
                }
            }
            """;
        Write("other", "data MARK: [u8; 4] = [1, 2, 3, 4]\n");
        var r = RunNes(main, Write("main", main), Mmc1("horizontal", banks: true));
        Assert.Equal((3, 0, 99), (r.U8("runs"), r.U8("cleared"), r.U8("big", 1536)));
        Assert.Equal(4, r.Result.File[4]);      // bank 1 is not the fixed one
        Assert.Equal((0x2000, 0x2400), (r.Nes!.Map(0x2400), r.Nes.Map(0x2800)));
    }

    [Fact]
    public void The_caves_example_makes_the_same_cave_as_in_mesen()
    {
        // The done-when example of MMC1: code in two banks, and 3,840 bytes of variables past $0800.
        var path = AsmTests.FindExample("caves.grousy", "nes");
        var program = GrousyCompiler.Compile(File.ReadAllText(path), TestTarget.Program(path, Targets.Nes));
        Assert.InRange(program.Symbols["cavegen.make"], 0x8000, 0xBFEF);
        Assert.InRange(program.Symbols["cavedraw.draw"], 0x8000, 0xBFEF);
        int cells = program.Symbols["cavemap.cells"];
        Assert.InRange(cells, 0x6000, 0x7FFF);
        var run = Runner.Run(program, new RunOptions { MaxCycles = 120 * NesBus.FrameCycles });
        Assert.Empty(run.IndexErrors);
        Assert.Equal(1, run.Chips<NesBus>()!.SelectedBank);
        Assert.Equal(0x1E, run.Chips<NesBus>()!.Mask);
        // Mesen's hash of both maps ($6000-$6EFF).
        Assert.Equal(358562, run.Ram.Bytes[0x6000..0x6F00].Aggregate(0, (hash, b) => (hash * 31 + b) % 1000003));
        // The map is on the two nametables, 32 columns each.
        for (int row = 0; row < 30; row++)
            Assert.Equal(run.Ram.Bytes[(cells + row * 64)..][..64], run.Chips<NesBus>()!.Nametable(0)[row].Concat(run.Chips<NesBus>()!.Nametable(1)[row]));
    }

    [Fact]
    public void The_caves_example_sets_its_ppu_addresses_away_from_the_nmi()
    {
        // The handler's read of $2002 between the two writes of an address would break it. A is pressed
        // every 150 frames, and after each cave is made comes a longer delay (an eighth of a frame more), so
        // that the caves are ready at different times in the frame.
        const int caves = 9, every = 150;
        var path = AsmTests.FindExample("caves.grousy", "nes");
        var program = Run.Compile(File.ReadAllText(path), path, platform: Targets.Nes, build: TestTarget.BuildOf(path));
        int make = program.Symbols["cavegen.make"], select = program.Symbols["mmc1.select"], setAddress = program.Symbols["nes.ppu_address"];
        int made = 0;
        bool delay = false;
        var set = new List<int>();          // cycles after the start of the frame
        Run.Of(program, maxCycles: (caves + 1L) * every * NesBus.FrameCycles, buttons: (frame, _) => (byte)(frame % every == 0 ? 0x80 : 0), until: run =>
        {
            if ((run.Nes!.Control & 0x80) == 0) return false;
            if (run.Cpu.PC == make && run.Nes.SelectedBank == 0) delay = true;
            if (run.Cpu.PC == select && delay)
            {
                run.Cpu.Stall(made++ * NesBus.FrameCycles / 8);
                delay = false;
            }
            if (run.Cpu.PC == setAddress) set.Add((int)(run.Cpu.Cycles % NesBus.FrameCycles));
            return set.Count == 2 * caves;
        });
        Assert.Equal(caves, made);
        for (int i = 0; i < caves; i++)
        {
            Assert.InRange(set[2 * i], 0, 2_000);               // just after the handler
            Assert.InRange(set[2 * i + 1], 10_000, 25_000);     // and long before the next one
        }
    }

    // ---------- Variables ----------

    [Fact]
    public void Variables_fill_the_nes_ram_then_the_boards()
    {
        // In order, each where it still fits: a and c in the NES's RAM, b after them in the board's.
        var r = Compile("var a: [u8; 1000]\nvar b: [u8; 600]\nvar c: [u8; 500]\nfn main() { }");
        Assert.InRange(r.Symbols["a"], 0x0200, 0x07FF);
        Assert.InRange(r.Symbols["c"], 0x0200, 0x07FF);
        Assert.Equal(0x6000, r.Symbols["b"]);
        Assert.Contains("Variables in RAM: 1500 bytes, up to $07DB", r.Report);
        Assert.Contains("Variables in RAM: 600 bytes, up to $6257", r.Report);
        Assert.DoesNotContain("Program areas:", r.Report);
    }

    [Theory]
    [InlineData(1536, 0x0200)]
    [InlineData(1537, 0x6000)]
    [InlineData(8192, 0x6000)]
    public void A_variable_goes_in_the_nes_ram_if_it_fits(int size, int address) =>
        Assert.Equal(address, Compile($"var a: [u8; {size}]\nfn main() {{ }}").Symbols["a"]);

    [Fact]
    public void Both_memories_can_be_full()
    {
        var r = Compile("var a: [u8; 8192]\nvar b: [u8; 1536]\nfn main() { }");
        Assert.Equal((0x6000, 0x0200), (r.Symbols["a"], r.Symbols["b"]));
        Assert.Contains("up to $07FF", r.Report);
        Assert.Contains("up to $7FFF", r.Report);
    }

    [Theory]
    [InlineData("var a: [u8; 8193]\n", 8193)]
    [InlineData("var a: [u8; 8192]\nvar b: [u8; 1537]\n", 8192 + 1537)]
    [InlineData("var a: [u8; 1536]\nvar b: [u8; 8000]\nvar c: [u8; 200] @ align(256)\n", 8200)]     // the alignment changes nothing
    public void Running_out_of_both_memories_is_an_error(string variables, int rest)
    {
        var e = Error(variables + "fn main() { }");
        Assert.StartsWith($"The variables that do not fit in $0200-$07FF need {rest} bytes, but the board's RAM, $6000-$7FFF (8192 bytes), has room for 8192. Make arrays smaller", e.Description);
    }

    [Fact]
    public void Initial_values_are_copied_to_both_memories()
    {
        // 300 values in the board's RAM: one whole page and a rest. The addresses in them are filled in.
        var r = RunNes("""
            var first: [u8; 4] = [1, 2, 3, 4]
            var big: [u8; 1500]
            var small: [u8; 40]
            var table: [u8; 200] = [i + 1 for i in 0..200]
            var more: [u16; 50] = [i * 1000 for i in 0..50]
            var p: ptr u8 = addr(table) + 5
            var word: u16
            var got: u8
            fn main() {
                got = p[0]
                word = more[49]
            }
            """);
        Assert.InRange(r.Address("first"), 0x0200, 0x07FF);
        Assert.InRange(r.Address("table"), 0x6000, 0x7FFF);
        Assert.InRange(r.Address("more"), 0x6000, 0x7FFF);
        Assert.Equal([1, 2, 3, 4], r.Ram.Bytes[r.Address("first")..][..4]);
        Assert.Equal(Enumerable.Range(1, 200).Select(i => (byte)i), r.Ram.Bytes[r.Address("table")..][..200]);
        for (int i = 0; i < 50; i++) Assert.Equal(i * 1000, r.U16At("more", i, 50));
        Assert.Equal(6, r.U8("got"));
        Assert.Equal(49_000, r.U16("word"));
        Assert.Contains("the startup code copies 304 bytes of initial values to RAM", r.Result.Report);
    }

    [Fact]
    public void Aligned_noinit_and_indexed_variables_keep_their_rules_in_both_memories()
    {
        var source = """
            var fill: [u8; 1300]
            noinit var buffer: [u8; 256] @ align(256)
            var table: [u8; 200]
            var page: [u8; 100] @ align(128)
            noinit var rest: [u8; 700]
            var other: [u8; 250]
            var sum: u8
            fn main() {
                for i in 0..100 {
                    table[i] = i
                    page[i] = 2
                    other[i] = table[i] + page[i]
                }
                for i in 0..100 { sum += other[i] }
            }
            """;
        var r = Run.Program(source, platform: Targets.Nes, build: Mmc1());
        Assert.Equal((byte)(Enumerable.Range(0, 100).Sum() + 200), r.U8("sum"));
        Assert.Equal(0, r.Address("buffer") & 0xFF);
        Assert.Equal(0, r.Address("page") & 0x7F);
        // Each indexed array lies in one page (F12), in whichever memory.
        foreach (var (name, size) in new[] { ("table", 200), ("page", 100), ("other", 250) })
            Assert.Equal(r.Address(name) >> 8, (r.Address(name) + size - 1) >> 8);
        NoOverlap(r.Result);
    }

    [Fact]
    public void Whether_the_variables_fit_in_the_nes_ram_counts_the_placing_by_page()
    {
        // Seven arrays of 200 bytes are 1,400 of the NES RAM's 1,536. Indexed, each takes a page of its own (F12), so
        // only six fit and the last is in the board's RAM. Without indexed reads, all seven fit.
        static string Source(string main) => $$"""
            {{string.Join("\n", "abcdefg".Select(v => $"var {v}: [u8; 200]"))}}
            var s: u8
            fn main() { {{main}} }
            """;
        var indexed = RunNes(Source("for i in 0..200 { g[i] = i\n s += a[i] + b[i] + c[i] + d[i] + e[i] + f[i] + g[i] }"));
        Assert.Equal(unchecked((byte)Enumerable.Range(0, 200).Sum()), indexed.U8("s"));
        Assert.Equal([0x0200, 0x0300, 0x0400, 0x0500, 0x0600, 0x0700, 0x6000], "abcdefg".Select(v => indexed.Address($"{v}")));
        var plain = Compile(Source("g[199] = 1"));
        Assert.All("abcdefg", v => Assert.InRange(plain.Symbols[$"{v}"], 0x0200, 0x07FF - 199));
    }

    [Fact]
    public void When_the_placing_by_page_does_not_fit_in_both_memories_it_is_left_out()
    {
        // 38 pages (6 and 32) hold one array of 200 bytes each; one after another, all 39 fit.
        var names = Enumerable.Range(0, 39).Select(i => $"v{i}").ToList();
        var r = RunNes($$"""
            {{string.Join("\n", names.Select(v => $"var {v}: [u8; 200]"))}}
            var s: u8
            fn main() {
                for i in 0..200 {
                    {{string.Join("\n        ", names.Select(v => $"{v}[i] = i"))}}
                    {{string.Join("\n        ", names.Select(v => $"s += {v}[i]"))}}
                }
            }
            """);
        Assert.Equal(unchecked((byte)(39 * Enumerable.Range(0, 200).Sum())), r.U8("s"));
        Assert.Equal(0x0200 + 200, r.Address("v1"));
        NoOverlap(r.Result);
    }

    /// <summary>The globals lie in the two memories, and no two share a byte.</summary>
    private static void NoOverlap(CompileResult result)
    {
        var placed = result.Variables.Values.Where(v => v.Function is null && !v.IsData && v.Address >= 0x100).OrderBy(v => v.Address).ToList();
        Assert.All(placed, v => Assert.True(
            v.Address >= 0x0200 && v.Address + v.Size <= 0x0800 || v.Address >= 0x6000 && v.Address + v.Size <= 0x8000, $"{v.Name} at ${v.Address:X4}"));
        foreach (var (a, b) in placed.Zip(placed.Skip(1))) Assert.True(a.Address + a.Size <= b.Address, $"{a.Name} and {b.Name} overlap");
    }

    [Fact]
    public void Frames_go_in_the_nes_ram_or_when_they_do_not_fit_in_the_boards()
    {
        // One local array for each letter, each 256 bytes.
        static string Source(string locals) => $$"""
            var big: [u8; 1500]
            var got: u8
            fn work(n: u8) -> u8 {
                {{string.Join("\n    ", locals.Select(v => $"var {v}: [u8; 256]"))}}
                for i in 0..200 {
                    {{string.Join("\n        ", locals.Select(v => $"{v}[i] = i + n"))}}
                }
                return {{string.Join(" + ", locals.Select(v => v + "[100]"))}}
            }
            fn main() { got = work(3) }
            """;
        var small = RunNes(Source("ab"));
        Assert.Equal(206, small.U8("got"));
        Assert.InRange(small.Address("work.a"), 0x0200, 0x07FF);
        Assert.InRange(small.Address("work.b"), 0x0200, 0x07FF);
        Assert.InRange(small.Address("big"), 0x6000, 0x7FFF);    // the frames come first
        var large = RunNes(Source("abcdefg"));
        Assert.Equal(unchecked((byte)(7 * 103)), large.U8("got"));
        foreach (char v in "abcdefg") Assert.InRange(large.Address($"work.{v}"), 0x6000, 0x7FFF);
        Assert.InRange(large.Address("big"), 0x0200, 0x07FF);
        NoOverlap(large.Result);
    }

    [Fact]
    public void A_jump_vector_in_the_boards_ram_does_not_end_a_page()
    {
        // The vector would be at $60FF: the block moves by a byte, as in the NES's RAM.
        var r = RunNes("""
            var fill: [u8; 1536]
            var before: [u8; 255]
            var vector: [u8; 2]
            var got: u8
            asm fn jump() { jmp (vector) }
            fn target() { got = 7 }
            fn main() {
                vector[0] = addr(target).lo
                vector[1] = addr(target).hi
                jump()
            }
            """);
        Assert.Equal(7, r.U8("got"));
        Assert.Equal(0x6001, r.Address("before"));
        Assert.Equal(0x6100, r.Address("vector"));
    }

    [Fact]
    public void Regions_and_reserved_ranges_may_be_in_the_boards_ram()
    {
        var r = RunNes("""
            var a: [u8; 4] @ low
            var b: [u8; 2000]
            var got: u8
            fn main() {
                got = a[3]
                a[0] = 5
            }
            """, build: """{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "reserved": [ "$0200..=$07FF", "$7000..=$77FF" ], "regions": { "low": "$6000..=$60FF" } } }""");
        Assert.Equal(0x6000, r.Address("a"));
        Assert.Equal(5, r.U8("a"));
        Assert.Equal(0, r.U8("got"));               // cleared with the rest
        Assert.Equal(0x6100, r.Address("b"));       // all of the NES's RAM is reserved
        // One block in each memory, in the first part with room.
        var e = Error("var a: [u8; 4097]\nfn main() { }", build: """{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "reserved": [ "$7000..=$77FF" ] } }""");
        Assert.StartsWith("The variables that do not fit in $0200-$07FF need 4097 bytes, but the board's RAM, $6000-$6FFF, $7800-$7FFF (6144 bytes), has room for 4096.", e.Description);
    }

    // ---------- mmc1.select ----------

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void Select_is_five_writes()
    {
        var r = Compile("import mmc1\n" + "fn main() { mmc1.select(0) }");
        Assert.Equal("sta $E000|lsr a|sta $E000|lsr a|sta $E000|lsr a|sta $E000|lsr a|sta $E000|rts", Listing.Code(r, "mmc1.select"));
    }

    [Fact]
    public void Every_bank_number_is_selected_and_the_ram_stays_on()
    {
        Write("last", "data MARK: [u8; 1] = [14]\nfn mark() -> u8 using A { return MARK[0] }\n");
        var main = """
            import mmc1
            import last @ levels[14]
            var probe: [u8; 30] @ work
            noinit var seen: [u8; 15]
            fn main() {
                for n in 0..15 {
                    mmc1.select(n)
                    probe[n] = n + 1
                    seen[n] = probe[n]
                }
                mmc1.select(14)
                probe[20] = last.mark()
            }
            """;
        var r = RunNes(main, Write("main", main),
            """{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "banks": { "levels": "$8000..=$BFFF" }, "regions": { "work": "$6000..=$60FF" } } }""");
        Assert.Equal(Enumerable.Range(1, 15).Select(n => (byte)n), r.Ram.Bytes[r.Address("seen")..][..15]);
        Assert.Equal(14, r.U8("probe", 20));
        Assert.Equal(14, r.Nes!.SelectedBank);
    }

    private const string Tail = "data nmi: u16 @ $FFFA = addr(frame)\nfn main() { mmc1.select(1) }\n";

    [Theory]
    [InlineData("interrupt fn frame() { mmc1.select(0) }\n", "frame", "frame -> mmc1.select")]
    [InlineData("interrupt fn frame() { tick() }\nfn tick() { show(2) }\nfn show(n: u8) { mmc1.select(n) }\n", "frame", "frame -> tick -> show -> mmc1.select")]
    [InlineData("interrupt fn frame() { tick() }\ninline fn tick() { mmc1.select(0) }\n", "frame", "frame -> tick -> mmc1.select")]
    [InlineData("interrupt fn frame() { part() }\ninterrupt fn part() { mmc1.select(0) }\n", "frame", "frame -> part -> mmc1.select")]
    [InlineData("interrupt fn frame() {\n    asm {\n        lda #0\n        jsr mmc1.select\n    }\n}\n", "frame", "frame -> mmc1.select")]
    // An asm fn in a vector is a handler too.
    [InlineData("asm fn frame() {\n    pha\n    lda #0\n    jsr mmc1.select\n    pla\n    rti\n}\n", "frame", "frame -> mmc1.select")]
    // Every interrupt fn of the main file is a root (spec 8.1), installed or not.
    [InlineData("interrupt fn frame() { }\ninterrupt fn other() { mmc1.select(0) }\n", "other", "other -> mmc1.select")]
    public void Selecting_a_bank_from_an_interrupt_handler_is_an_error(string handler, string name, string path)
    {
        var e = Error("import mmc1\n" + handler + Tail);
        Assert.Equal($"The interrupt handler '{name}' reaches 'mmc1.select' ({path}), and an interrupt between the five writes of a bank switch in main would break the switch. Select banks in main only", e.Description);
        Assert.Equal(name == "other" ? 3 : 2, e.Pos.Line);
        Assert.Equal("Select banks in main only", Diagnostic.From(e, "main.grousy").Suggestion);
    }

    [Fact]
    public void Selecting_a_bank_from_an_irq_handler_or_a_modules_handler_is_an_error()
    {
        Write("music", "import mmc1\ninterrupt fn play() { mmc1.select(3) }\n");
        var main = "import music\n" + "data irq: u16 @ $FFFE = addr(music.play)\nfn main() { }\n";
        var e = Error(main, Write("main", main));
        Assert.StartsWith("The interrupt handler 'music.play' reaches 'mmc1.select' (music.play -> mmc1.select), ", e.Description);
        Assert.Equal((2, "music.grousy"), (e.Pos.Line, Path.GetFileName(e.Pos.File)));
    }

    // The library's file is not the programmer's, so the error is at the vector (decision 2026-11-30, question 201).
    [Theory]
    [InlineData("data irq_vector: u16 @ $FFFE = addr(mmc1.select)", "irq_vector", 3)]
    [InlineData("data irq: [u16; 1] @ $FFFE = [\n    addr(mmc1.select)\n]", "irq", 3)]
    [InlineData("data irq: u16 @ $FFFE = addr(frame)\ndata nmi: u16 @ $FFFA = addr(mmc1.select)", "nmi", 4)]
    public void A_vector_that_names_select_gets_the_error_at_its_data_line(string vectors, string name, int line)
    {
        string message = $"The vector '{name}' names 'mmc1.select', and an interrupt between the five writes of a bank switch in main would break the switch. Select banks in main only";
        var declarations = "interrupt fn frame() { }\n" + vectors + "\n";
        var main = "import mmc1\n" + declarations + "fn main() { mmc1.select(1) }\n";
        var path = Write("main", main);
        var e = Error(main, path);
        Expect.Message(e, line, 1, message);
        Assert.NotEqual("mmc1.grousy", Path.GetFileName(e.Pos.File));
        Assert.Equal("Select banks in main only", Diagnostic.From(e, path).Suggestion);

        // The vector may be in a module of the program: the name is still the one its data line declares.
        Write("music", "import mmc1\n" + declarations);
        main = "import music\n" + "fn main() { }\n";
        e = Error(main, Write("main", main));
        Expect.Message(e, line, 1, message);
        Assert.Equal("music.grousy", Path.GetFileName(e.Pos.File));
    }

    [Fact]
    public void Main_selects_banks_while_a_handler_runs()
    {
        // The NMIs come at all places in the switches, and the handler uses the board's RAM.
        var r = RunNes("import mmc1\nimport nes\n" + """
            var big: [u8; 1536]
            var count: [u8; 2]
            var n: u16
            interrupt fn frame() {
                nes.vblank()
                count[1] += 1
            }
            data nmi_vector: u16 @ $FFFA = addr(frame)
            fn main() {
                nes.ppu.ctrl = nes.NMI_ON
                while nes.frames < 20 {
                    mmc1.select(0)
                    n += 1
                }
            }
            """);
        Assert.Equal(20, r.U8("count", 1));
        Assert.Equal(0, r.Nes!.SelectedBank);
    }

    // ---------- Errors ----------

    [Theory]
    [InlineData("""{ "cartridge": { "board": "mmc1" } }""", "The board 'mmc1' has no default mirroring, so the build's options name one: vertical or horizontal. Write \"options\": [ \"vertical\" ] or \"options\": [ \"horizontal\" ]", 1, 27)]
    [InlineData("""{ "cartridge": { "board": "mmc1", "options": [ "battery" ] } }""", "The board 'mmc1' has no option 'battery'. Use one of: vertical, horizontal", 1, 48)]
    [InlineData("""{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "chr": { "tiles": "$0000..=$1FFF" } } }""", "The board 'mmc1' has CHR RAM, empty at power-on, not CHR ROM. Remove the range, make the tiles ordinary data and copy them to the PPU with nes.ppu_copy", 1, 94)]
    [InlineData("""{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "banks": { "levels": "$8000..=$BFEF" } } }""", "The board 'mmc1' switches banks at $8000-$BFFF, not at $8000-$BFEF. Write '$8000..=$BFFF bank levels'", 1, 97)]
    [InlineData("""{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "program": [ "$6000..=$7FFF" ] } }""", "A \"program\" range has no meaning on the NES: the board 'mmc1' gives the code areas ($C000-$FFFF), and the variables are in RAM, $0000-$07FF and $6000-$7FFF. Remove the range, or use \"reserved\" or \"regions\" to take a range out of ROM or RAM", 1, 89)]
    [InlineData("""{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "overlays": { "lv": "$6000..=$7FFF" } } }""", "A cartridge has no disk to load an overlay from. Remove the range, and place modules in banks: \"banks\": { \"lv\": \"$8000..=$BFFF\" } and 'import m @ lv[0]'", 1, 96)]
    [InlineData("""{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "overlays": { "lv": "$5000..=$5FFF" } } }""", "A cartridge has no disk to load an overlay from, and the board 'mmc1' no RAM at $5000-$5FFF to load it into. Remove the range, and place modules in banks: \"banks\": { \"lv\": \"$8000..=$BFFF\" } and 'import m @ lv[0]'", 1, 96)]
    [InlineData("""{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "regions": { "r": "$5F00..=$60FF" } } }""", "A region must lie in RAM, $0000-$07FF, or in the board's RAM, $6000-$7FFF; $5F00-$60FF does not. Use addresses in one of them", 1, 94)]
    [InlineData("""{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "reserved": [ "$7F00..=$80FF" ] } }""", "A reserved range must lie in RAM, $0000-$07FF, or in the board's RAM, $6000-$7FFF, or in the board's ROM, $8000-$FFFF; $7F00-$80FF does not. Use addresses in one of them", 1, 90)]
    [InlineData("""{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "reserved": [ "$0200..=$07FF", "$6000..=$7FFF" ] } }""", "No RAM is left for variables: the build's ranges cover all of $0200-$07FF, $6000-$7FFF. Leave room for the variables", 1, 74)]
    public void Memory_block_errors(string build, string message, int line, int column) =>
        Expect.Error(() => Compile("fn main() { }", build: build), line, column, message);

    [Theory]
    [InlineData("@ levels[15]", "Bank 15 is the fixed bank when the image has 16 banks, and it holds the resident program at $C000-$FFFF. Use a bank from 0 to 14")]
    [InlineData("@ levels[16]", "The board 'mmc1' has at most 16 banks, the last one fixed, so a module goes in bank 0 to 14, not 16. Use a number in that range")]
    public void Bank_number_errors(string placement, string message)
    {
        Write("level1", "fn run() { }\n");
        var main = $"import level1 {placement}\n" + "fn main() { }";
        Assert.Equal(message, Error(main, Write("main", main), build: Banks).Description);
    }

    [Theory]
    [InlineData("uxrom", "mmc1")]
    [InlineData("mmc1", "uxrom")]
    public void Another_boards_module_is_an_error(string module, string board) =>
        Expect.Error(() => Compile($"import {module}\nfn main() {{ {module}.select(1) }}", build: $$"""{ "cartridge": { "board": "{{board}}", "options": [ "vertical" ] } }"""), 1, 8,
            $"'{module}' selects banks on the board '{module}', but the build names '{board}'. Remove the import, or give the build \"cartridge\": {{ \"board\": \"{module}\", ... }}");

    [Theory]
    [InlineData("data x: u8 @ $FFF0 = 1", "$FFF0")]
    [InlineData("data x: [u8; 4] @ $FFED = [1, 2, 3, 4]", "$FFED-$FFF0")]
    [InlineData("data x: u8 @ $FFF9 = 1", "$FFF9")]
    public void Data_on_the_reset_stub_is_an_error(string data, string range) =>
        Expect.Error(() => Compile(data + "\nfn main() { }"), 1, 1,
            $"'x' at {range} covers the reset stub ($FFF0-$FFF9), which the board 'mmc1' needs at the end of every bank. Move the data below it");

    [Fact]
    public void Data_may_end_just_below_the_reset_stub()
    {
        Write("level1", "data y: u8 @ $BFEF = 4\nfn run() { }\n");
        var main = "import level1 @ levels[0]\n" + "data x: u8 @ $FFEF = 3\nfn main() { }";
        var r = Compile(main, Write("main", main), build: Banks);
        Assert.Equal((4, 3), (r.File[16 + 0x3FEF], r.File[16 + 0x7FEF]));
    }

    [Fact]
    public void A_banks_modules_stay_below_its_reset_stub()
    {
        Write("level1", "data x: u8 @ $BFF0 = 1\nfn run() { }\n");
        var main = "import level1 @ levels[0]\n" + "fn main() { level1.run() }";
        var e = Error(main, Write("main", main), build: Banks);
        Assert.StartsWith("'level1.x' at $BFF0 is outside the bank area levels ($8000-$BFEF)", e.Description);

        // A bank holds 16,368 bytes: here a function of 5 bytes (lda #, ldx #, rts) and data.
        main = "import level1 @ levels[0]\n" + "var w: u16\nfn main() { w = level1.run() }";
        Write("level1", "data BIG: [u8; 16363] = repeat(1, 16363)\nfn run() -> u16 { return addr(BIG) as u16 }\n");
        Assert.DoesNotContain((byte)0xFF, Compile(main, Write("main", main), build: Banks).File[16..(16 + 0x3FF0)]);
        Write("level1", "data BIG: [u8; 16364] = repeat(1, 16364)\nfn run() -> u16 { return addr(BIG) as u16 }\n");
        Expect.Message(Error(main, Write("main", main), build: Banks), 1, 8,
            "Bank 0 of 'levels' needs 16369 bytes, but a bank has 16368: level1 (16369 bytes). Move a module to another bank, or make one smaller");
    }

    // ---------- The emulator's MMC1 ----------

    /// <summary>A bus for an MMC1 image with four banks, each filled with its number plus 10 and with no CPU.</summary>
    private static (NesBus Bus, Ram Ram) Bus()
    {
        var image = new byte[16 + 4 * 0x4000];
        image[4] = 4;
        image[6] = 0x10;
        for (int i = 0; i < 4 * 0x4000; i++) image[16 + i] = (byte)(10 + i / 0x4000);
        var ram = new Ram();
        return (new NesBus(ram.Bytes, image, new NesPlugin().BankModels[0], [new Grousy.Plugins.BankWindow(0x8000, 0xBFFF)]), ram);
    }

    private static void Set(NesBus bus, ushort register, int value)
    {
        for (int bit = 0; bit < 5; bit++) bus.Write(register, (byte)(value >> bit & 1));
    }

    private static (int, int) Shown(NesBus bus) => (bus.Read(0x8000) - 10, bus.Read(0xFFFF) - 10);

    [Fact]
    public void At_power_on_the_fixed_bank_is_not_there_and_the_ram_is_off()
    {
        var (bus, _) = Bus();
        Assert.Equal((0, 0), Shown(bus));
        bus.Write(0x6000, 5);
        Assert.Equal(0, bus.Read(0x6000));
        // A reset fixes the last bank; it does not turn the RAM on.
        bus.Write(0x8000, 0x80);
        Assert.Equal((0, 3), Shown(bus));
        bus.Write(0x6000, 5);
        Assert.Equal(0, bus.Read(0x6000));
    }

    [Theory]
    [InlineData(0x00, 1, 0, 1)]     // 32 KB at once: the bank's low bit does not count
    [InlineData(0x04, 2, 2, 3)]
    [InlineData(0x08, 2, 0, 2)]     // the first bank fixed at $8000
    [InlineData(0x0C, 2, 2, 3)]     // the last one fixed at $C000
    [InlineData(0x0C, 5, 1, 3)]     // a number past the ROM wraps around
    public void The_prg_modes_show_their_banks(int control, int bank, int low, int high)
    {
        var (bus, _) = Bus();
        bus.Write(0xFFFF, 0xFF);
        Set(bus, 0x9FFF, control);
        Set(bus, 0xE000, bank);
        Assert.Equal((low, high), Shown(bus));
        Assert.Equal(low, bus.SelectedBank);
    }

    [Fact]
    public void Only_the_fifth_write_sets_a_register_at_its_own_address()
    {
        var (bus, _) = Bus();
        bus.Write(0x8000, 0x80);
        foreach (var (address, bit) in new (ushort, byte)[] { (0x8000, 0), (0xA000, 1), (0xC000, 0), (0x8000, 0) }) bus.Write(address, bit);
        Assert.Equal((0, 3), Shown(bus));
        bus.Write(0xE000, 0);
        Assert.Equal((2, 3), Shown(bus));
        // A reset between the writes starts again.
        bus.Write(0xE000, 1);
        bus.Write(0xE000, 1);
        bus.Write(0xE000, 0x80);
        Set(bus, 0xE000, 1);
        Assert.Equal((1, 3), Shown(bus));
    }

    [Fact]
    public void Bit_4_of_the_prg_and_chr_registers_turns_the_ram_off()
    {
        var (bus, _) = Bus();
        bus.Write(0x8000, 0x80);
        foreach (var (chr, prg, on) in new[] { (0, 0, true), (0x10, 0, false), (0, 0x10, false), (0x0F, 0x0F, true) })
        {
            Set(bus, 0xA000, 0);
            Set(bus, 0xE000, 0);
            bus.Write(0x7FFF, 1);
            Set(bus, 0xA000, chr);
            Set(bus, 0xE000, prg);
            Assert.Equal(on ? 1 : 0, bus.Read(0x7FFF));
            bus.Write(0x7FFF, 2);
            Set(bus, 0xA000, 0);
            Set(bus, 0xE000, 0);
            Assert.Equal(on ? 2 : 1, bus.Read(0x7FFF));
        }
        // Nothing answers below it.
        bus.Write(0x5FFF, 9);
        Assert.Equal(0, bus.Read(0x5FFF));
    }

    [Theory]
    [InlineData(0, 0x2000, 0x2000, 0x2000)]
    [InlineData(1, 0x2400, 0x2400, 0x2400)]
    [InlineData(2, 0x2400, 0x2000, 0x2400)]
    [InlineData(3, 0x2000, 0x2400, 0x2400)]
    public void The_control_register_sets_the_mirroring(int mirroring, int at2400, int at2800, int at2C00)
    {
        var (bus, _) = Bus();
        bus.Write(0x8000, 0x80);
        Set(bus, 0x8000, 0x0C | mirroring);
        Assert.Equal((at2400 + 5, at2800 + 5, at2C00 + 5), (bus.Map(0x2405), bus.Map(0x2805), bus.Map(0x2C05)));
        Assert.Equal(bus.Map(0x2C05), bus.Map(0x3C05));
    }

    [Fact]
    public void Of_the_two_writes_of_one_instruction_the_first_counts()
    {
        // inc $E000 writes the old value (10: bit 0 is 0), then the new one (11), one cycle later.
        var (bus, ram) = Bus();
        bus.Write(0x8000, 0x80);
        Set(bus, 0xE000, 0);
        var cpu = new Cpu6502(new DeviceBus(bus), Targets.Nes.Cpu) { PC = 0x0200 };
        for (int i = 0; i < 5; i++) new byte[] { 0xEE, 0x00, 0x80 }.CopyTo(ram.Bytes, 0x0200 + 3 * i);
        for (int i = 0; i < 4; i++) cpu.Step();
        Assert.Equal((0, 3), Shown(bus));       // four writes, not eight
        cpu.Step();
        Assert.Equal((0, 1), Shown(bus));       // control is now 0: 32 KB at once
    }
}
