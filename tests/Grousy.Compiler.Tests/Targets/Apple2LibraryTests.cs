using Grousy.Compiler.Tools;
using Grousy.Cpu;

namespace Grousy.Compiler.Tests;

/// <summary>lib/apple2 (spec 12.2, M26): text through COUT, hi-res graphics, keyboard, speaker, soft switches, the MLI; numbers in apple2 codes.</summary>
public class Apple2LibraryTests
{
    private static Run RunApple2(string source, Action<Ram>? setup = null, string? build = null) => Run.Program(source, setup: setup, platform: Targets.Apple2, build: build);

    private static RunResult RunTool(string source) => Runner.Run(GrousyCompiler.Compile(source, new() { Platform = Targets.Apple2 }));

    /// <summary>The build of a program below and above the hi-res pages, so that plot and clear draw on free memory.</summary>
    private const string OffTheHiresPages = """{ "memory": { "program": [ "$0800..=$1FFF", "$6000..=$BEFF" ] } }""";

    /// <summary>Hi-res row y's offset from the page's start.</summary>
    private static int HiresRow(int y) => 1024 * (y % 8) + 128 * (y / 8 % 8) + 40 * (y / 64);

    [Fact]
    public void Put_print_cursor_and_inverse_write_through_cout()
    {
        var run = RunTool("""
            import apple2
            data HELLO = "Hello"
            fn main() {
                apple2.print(addr(HELLO), len(HELLO))
                apple2.put('!')
                apple2.put('\n')
                apple2.cursor(9, 3)
                apple2.inverse()
                apple2.put('X')
                apple2.flashing()
                apple2.put('Y')
                apple2.normal()
                apple2.put('Z')
            }
            """);
        Assert.True(run.Returned, run.Stop);
        Assert.Equal("Hello!\nXYZ", run.Output);
        var screen = Runner.ScreenText(run);
        Assert.Equal("Hello!", screen[0]);
        Assert.Equal("   XYZ", screen[9]);
        // Row 9 is at $04A8; inverse X is $18, flashing Y $59, normal Z $DA.
        Assert.Equal([0x18, 0x59, 0xDA], run.Ram.Bytes[0x04AB..0x04AE]);
    }

    [Fact]
    public void Print_of_0_characters_prints_nothing()
    {
        var run = RunTool("""
            import apple2
            data HELLO = "Hello"
            fn main() {
                apple2.print(addr(HELLO), 0)
            }
            """);
        Assert.True(run.Returned, run.Stop);
        Assert.Equal("", run.Output);
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void Put_is_cout_itself()
    {
        var r = GrousyCompiler.Compile("import apple2\nfn main() {\n    apple2.put('A')\n    apple2.put('B')\n}\n", new() { Platform = Targets.Apple2 });
        // COUT keeps A and Y, so nothing is saved around the calls.
        // One more is the startup's, which turns off the 80-column firmware.
        Assert.Equal(["lda #$C1", "jsr $FDED", "lda #$C2", "jmp $FDED"], Listing.Instructions(r));
        Assert.Contains("jsr $FDED", Listing.Instructions(r, Listing.Startup));
    }

    [Theory]
    [InlineData(0x0000)]
    [InlineData(0x09AF)]
    [InlineData(0xABCD)]
    [InlineData(0xFFFF)]
    public void Numbers_are_written_in_apple2_codes(int value)
    {
        var r = RunApple2($$"""
            import text
            import wide
            import bcd
            var h8: [u8; 2]
            var h16: [u8; 4]
            var h32: [u8; 8]
            var d: [u8; 6]
            var n: u8
            var w: wide.U32
            var dw: [u8; 10]
            var nw: u8
            var score: [u8; 2]
            var sd: [u8; 4]
            var ns: u8
            fn main() {
                text.hex8(addr(h8), {{value & 0xFF}})
                text.hex16(addr(h16), {{value}})
                w.lo = {{value}}
                w.hi = {{value ^ 0xFFFF}}
                wide.hex32(addr(h32), addr(w))
                n = text.dec16s(addr(d), {{(short)value}})
                nw = wide.dec32(addr(dw), addr(w))
                score[0] = $34
                score[1] = $02
                ns = bcd.text(addr(sd), addr(score), 2)
            }
            """);
        // ASCII with the high bit set.
        string Text(string name, int n) => new(r.Ram.Bytes.AsSpan(r.Address(name), n).ToArray().Select(c => c >= 0x80 ? (char)(c & 0x7F) : '?').ToArray());
        Assert.Equal((value & 0xFF).ToString("X2"), Text("h8", 2));
        Assert.Equal(value.ToString("X4"), Text("h16", 4));
        Assert.Equal((value ^ 0xFFFF).ToString("X4") + value.ToString("X4"), Text("h32", 8));
        Assert.Equal(((short)value).ToString(), Text("d", r.U8("n")));
        Assert.Equal(((uint)(value ^ 0xFFFF) << 16 | (uint)value).ToString(), Text("dw", r.U8("nw")));
        Assert.Equal("234", Text("sd", r.U8("ns")));
    }

    [Fact]
    public void Float_text_has_an_apple2_sign_and_point()
    {
        var r = RunApple2("""
            import float
            var x: float.F32 = float.F32 { bytes = float.of(-1.875) }
            var t: [u8; 12]
            var n: u8
            fn main() {
                n = float.dec(addr(t), addr(x), 3)
            }
            """);
        Assert.Equal([0xAD, 0xB1, 0xAE, 0xB8, 0xB7, 0xB5], r.Ram.Bytes[r.Address("t")..(r.Address("t") + r.U8("n"))]);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(6, 0)]
    [InlineData(7, 1)]
    [InlineData(255, 63)]
    [InlineData(256, 64)]
    [InlineData(262, 100)]
    [InlineData(263, 191)]
    [InlineData(279, 191)]
    public void Plot_sets_the_pixels_bit_on_the_draw_page(int x, int y)
    {
        foreach (int page in new[] { 0x20, 0x40 })
        {
            var r = RunApple2("import apple2\n" + $$"""
                fn main() {
                    apple2.draw_page = ${{page:X2}}
                    apple2.clear()
                    apple2.plot({{x}}, {{y}})
                    apple2.plot({{x}}, {{y}})
                }
                """, build: OffTheHiresPages);
            int at = page << 8 | HiresRow(y) + x / 7;
            Assert.Equal(1 << (x % 7), r.Ram.Bytes[at]);
            // The rest of the page is clear. (The system file stays at $2000 after the startup copied it, so a program clears page 1 before drawing.)
            Assert.Equal(1, r.Ram.Bytes.AsSpan(page << 8, 0x2000).ToArray().Count(b => b != 0));
        }
    }

    [Fact]
    public void Plot_leaves_the_other_pixels_of_the_byte()
    {
        var r = RunApple2("import apple2\n" + """
            fn main() {
                apple2.clear()
                apple2.plot(14, 5)
                apple2.plot(20, 5)
                apple2.plot(17, 5)
            }
            """, build: OffTheHiresPages);
        Assert.Equal(0b1001001, r.Ram.Bytes[0x2000 + HiresRow(5) + 2]);
    }

    [Fact]
    public void Clear_zeroes_the_draw_page_and_nothing_else()
    {
        var r = RunApple2("import apple2\n" + """
            fn main() {
                apple2.draw_page = $40
                apple2.clear()
            }
            """, ram => ram.Bytes.AsSpan(0x3F00, 0x2100).Fill(0xFF), build: OffTheHiresPages);
        Assert.All(r.Ram.Bytes[0x4000..0x6000], b => Assert.Equal(0, b));
        Assert.All(r.Ram.Bytes[0x3F00..0x4000], b => Assert.Equal(0xFF, b));
    }

    [Fact]
    public void The_hires_row_table_is_the_apple_iis_order()
    {
        var r = RunApple2("import apple2\nvar a: u16\nfn main() { a = apple2.HIRES_ROWS[0] }\n");
        int table = r.Address("apple2.HIRES_ROWS");
        for (int y = 0; y < 192; y++)
            Assert.Equal(HiresRow(y), r.Ram.Bytes[table + y] | r.Ram.Bytes[table + 192 + y] << 8);
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void Soft_switches_are_written()
    {
        var r = GrousyCompiler.Compile("""
            import apple2
            fn main() {
                apple2.show_graphics()
                apple2.show_text()
                apple2.show_full()
                apple2.show_mixed()
                apple2.show_page1()
                apple2.show_page2()
                apple2.show_lores()
                apple2.show_hires()
            }
            """, new() { Platform = Targets.Apple2 });
        string[] names = ["graphics", "text", "full", "mixed", "page1", "page2", "lores", "hires"];
        for (int k = 0; k < names.Length; k++)
        {
            Assert.Equal(0xC050 + k, r.Symbols[$"apple2.sw_{names[k]}"]);
        }
        // Each is one store in place of its call, whatever A holds (V2 fixes 4).
        Assert.Equal([.. names.Select(n => $"sta apple2.sw_{n}"), "rts"], Listing.Instructions(r));
    }

    /// <summary>V2 fixes 4: the strobe alone, keeping the registers; the arrow keys' codes are key()'s, bit 7 set.</summary>
    [Fact]
    public void Forget_key_and_the_arrow_keys()
    {
        var r = RunApple2("""
            import apple2
            var hits: [u8; 4]
            var k: u8
            fn main() {
                k = apple2.key()
                if k == apple2.KEY_LEFT { hits[0] = 1 }
                for i in 0..1 using X {
                    apple2.forget_key()
                    hits[1] = i
                }
            }
            """, ram => { ram.Bytes[0xC000] = 0x88; ram.Bytes[0xC010] = 0x55; });
        Assert.Equal((0x88, 1), (r.U8("k"), r.U8("hits")));
        Assert.Contains("sta apple2.kbdstrb", Listing.Instructions(r));
        Assert.DoesNotContain("jsr apple2.forget_key", r.Result.Listing);
        var codes = Run.Compile("import apple2\ndata C: [u8; 4] = [apple2.KEY_LEFT, apple2.KEY_RIGHT, apple2.KEY_UP, apple2.KEY_DOWN]\nfn main() { }", platform: Targets.Apple2);
        int at = codes.Symbols["C"] - codes.LoadAddress;
        Assert.Equal([0x88, 0x95, 0x8B, 0x8A], codes.Image[at..(at + 4)]);
    }

    /// <summary>The ROM's two lo-res clears, which leave X alone, so a loop may hold its counter there.</summary>
    [Fact]
    public void The_lo_res_clears_are_the_roms()
    {
        var calls = new List<int>();
        var r = Run.Program("""
            import apple2
            var n: u8
            fn main() {
                for i in 0..3 using X {
                    apple2.clear_lores()
                    n += i
                }
                apple2.clear_lores_mixed()
            }
            """, platform: Targets.Apple2, standIns: true, traps: new Dictionary<int, Action<Run>>
            {
                [0xF832] = run => { calls.Add(0xF832); Return(run); },
                [0xF836] = run => { calls.Add(0xF836); Return(run); },
            });
        Assert.Equal([0xF832, 0xF832, 0xF832, 0xF836], calls);
        Assert.Equal(3, r.U8("n"));

        // What both ROM routines leave in A and Y.
        static void Return(Run run)
        {
            (run.Cpu.A, run.Cpu.Y) = (0x2F, 0xFF);
        }
    }

    [Theory]
    [InlineData(0xC1, 0xC1)]
    [InlineData(0x41, 0)]
    public void Key_returns_the_waiting_key_and_takes_it(int kbd, int expected)
    {
        var r = RunApple2("""
            import apple2
            var k: u8
            fn main() {
                k = apple2.key()
            }
            """, ram => { ram.Bytes[0xC000] = (byte)kbd; ram.Bytes[0xC010] = 0x55; });
        Assert.Equal(expected, r.U8("k"));
        Assert.Equal(expected == 0 ? 0x55 : 0, r.Ram.Bytes[0xC010]);
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void Click_and_tone_read_the_speaker()
    {
        var r = RunApple2("""
            import apple2
            fn main() {
                apple2.click()
                apple2.tone(10, 3)
            }
            """);
        Assert.Single(Listing.Lines(r, "apple2.click"), l => l.Contains("2C 30 C0"));
        Assert.Single(Listing.Lines(r, "apple2.tone"), l => l.Contains("2C 30 C0"));
    }

    [Fact]
    public void Mli_writes_the_command_and_the_parameters_after_its_call()
    {
        var run = RunTool("""
            import apple2
            data CLOSE: [u8; 2] = [1, 0]
            var result: u8 = $FF
            fn main() {
                result = apple2.mli(apple2.MLI_CLOSE, addr(CLOSE))
            }
            """);
        Assert.True(run.Returned, run.Stop);
        var compiled = GrousyCompiler.Compile("import apple2\ndata CLOSE: [u8; 2] = [1, 0]\nvar result: u8 = $FF\nfn main() { result = apple2.mli(apple2.MLI_CLOSE, addr(CLOSE)) }\n", new() { Platform = Targets.Apple2 });
        Assert.Equal(0, run.Ram.Bytes[compiled.Symbols["result"]]);
        int call = compiled.Symbols["apple2.mli"] + 9;
        Assert.Equal([0x20, 0x00, 0xBF, 0xCC], run.Ram.Bytes[call..(call + 4)]);
        Assert.Equal(compiled.Symbols["CLOSE"], run.Ram.Bytes[call + 4] | run.Ram.Bytes[call + 5] << 8);
    }

    [Fact]
    public void Exit_closes_the_files_and_quits()
    {
        var run = RunTool("""
            import apple2
            var after: u8
            fn main() {
                apple2.exit()
                after = 1
            }
            """);
        Assert.False(run.Returned);
        Assert.Equal("the program quit (MLI QUIT)", run.Stop);
        // The power-up byte no longer matches the reset vector, so reset does not come back.
        Assert.NotEqual(run.Ram.Bytes[0x3F3] ^ 0xA5, run.Ram.Bytes[0x3F4]);
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void Exit_has_its_commands_after_its_calls_and_does_not_bring_in_mli()
    {
        // (Spec 9, "Bytes lines"; question 244 (a).)
        var r = GrousyCompiler.Compile("import apple2\nfn main() { apple2.exit() }\n", new() { Platform = Targets.Apple2 });
        Assert.DoesNotContain("apple2.mli", Listing.Sections(r));
        Assert.Equal("jsr $BF00|inc $03F4|jsr $BF00|rts", Listing.Code(r, "apple2.exit"));
        int at = r.Symbols["apple2.exit"] - r.LoadAddress, close = r.Symbols["apple2.CLOSE_ALL"], quit = r.Symbols["apple2.QUIT_STANDARD"];
        Assert.Equal([0x20, 0x00, 0xBF, 0xCC, (byte)close, (byte)(close >> 8), 0xEE, 0xF4, 0x03, 0x20, 0x00, 0xBF, 0x65, (byte)quit, (byte)(quit >> 8), 0x60],
            r.Image[at..(at + 16)]);
    }

    /// <summary>Every module that is not platform-specific (spec 10.1), used once; on the C64 and the Apple II the variables must agree, apart from text.</summary>
    private const string Modules = """
        import math
        import mem
        import text
        import wide
        import bcd
        import random
        import cpu
        import float
        var product: u16
        var quotient: u16
        var buf: [u8; 16]
        var copy: [u8; 16]
        var n: u8
        var a: wide.U24
        var b: wide.U24
        var score: [u8; 3]
        var add: [u8; 3]
        var r: u8
        var carry: bool
        var x: float.F32 = float.F32 { bytes = float.of(2.5) }
        var y: float.F32 = float.F32 { bytes = float.of(-0.75) }
        var f: u16
        var digits: [u8; 8]
        var ftext: [u8; 12]
        fn main() {
            product = math.mul8(200, 123)
            quotient = math.div16(60000, 7)
            mem.fill(addr(buf), $AA, 16)
            mem.copy(addr(copy), addr(buf), 16)
            n = text.dec16(addr(digits), 65535)
            wide.set24(addr(a), 50000)
            wide.set24(addr(b), 40000)
            wide.add24(addr(a), addr(b))
            add[2] = $99
            bcd.add(addr(score), addr(add), 3)
            random.seed(1234)
            r = random.next8()
            asm { sec }
            carry = cpu.carry()
            float.mul(addr(x), addr(y))
            f = float.to_u16(addr(x))
            n += float.dec(addr(ftext), addr(x), 3)
        }
        """;

    [Fact]
    public void Library_modules_that_are_not_platform_specific_work_unchanged()
    {
        var c64 = Run.Program(Modules);
        var apple = RunApple2(Modules);
        foreach (var v in c64.Result.Variables.Values.Where(v => v.Function is null && !v.IsData && !v.Name.Contains('.') && v.Name is not ("digits" or "ftext")))
            Assert.True(c64.Ram.Bytes.AsSpan(v.Address, v.Size).SequenceEqual(apple.Ram.Bytes.AsSpan(apple.Address(v.Name), v.Size)), v.Name);
        Assert.Equal(90000, apple.U16("a") | apple.U8("a", 2) << 16);
        // The same text, with the high bit set.
        Assert.Equal(c64.Ram.Bytes[c64.Address("digits")..(c64.Address("digits") + 5)].Select(c => (byte)(c | 0x80)), apple.Ram.Bytes[apple.Address("digits")..(apple.Address("digits") + 5)]);
        Assert.Equal("-1.875", string.Concat(apple.Ram.Bytes.AsSpan(apple.Address("ftext"), 6).ToArray().Select(c => (char)(c & 0x7F))));
    }

    [Fact]
    public void Hello_example_prints_squares_and_inverse_text()
    {
        var path = AsmTests.FindExample("hello.grousy", "apple2");
        var run = Runner.Run(GrousyCompiler.Compile(File.ReadAllText(path), TestTarget.Program(path, Targets.Apple2)));
        Assert.True(run.Returned, run.Stop);
        Assert.Equal(["HELLO FROM GROUSY!", "SQUARES: 1 4 9 16 25 36 49 64", "", "", "INVERSE"], Runner.ScreenText(run).Take(5));
        Assert.Equal(0x09, run.Ram.Bytes[0x0600]);   // row 4: inverse 'I'
    }

    [Fact]
    public void Hires_example_runs_above_the_hires_pages_and_draws_its_frame()
    {
        var path = AsmTests.FindExample("hires.grousy", "apple2");
        var result = GrousyCompiler.Compile(File.ReadAllText(path), TestTarget.Program(path, Targets.Apple2));
        // Done when (roadmap M26): the code is above the hi-res pages, placed there by the memory block.
        Assert.All(result.Segments, s => Assert.True(s.Address >= 0x6000, $"${s.Address:X4}"));
        var run = Runner.Run(result);
        Assert.True(run.Returned, run.Stop);
        // The frame's corners: (20, 8), (259, 8), (20, 151), (259, 151).
        foreach (var (x, y) in new[] { (20, 8), (259, 8), (20, 151), (259, 151) })
            Assert.NotEqual(0, run.Ram.Bytes[0x2000 + HiresRow(y) + x / 7] & (1 << (x % 7)));
        Assert.Equal(0, run.Ram.Bytes[0x2000 + HiresRow(160)]);
        var screen = Runner.ScreenText(run);
        Assert.Equal(" GROUSY ON THE APPLE II: HI-RES AND TEXT", screen[21]);
        Assert.StartsWith(" PIXELS PLOTTED: ", screen[22]);
    }
}
