using Grousy.Cpu;

namespace Grousy.Compiler.Tests;

/// <summary>
/// <c>c64.stable()</c> (spec 10.1, roadmap "C64 stable raster"): a raster handler that calls it first stores on the same
/// cycle of its line in every frame, wherever the routine is placed, with bad lines around it and main code whose
/// instructions take up to 7 cycles. Runs on <see cref="C64Chips"/> with <c>exact</c> timing.
/// </summary>
public class StableRasterTests
{
    private const int Frames = 24;

    /// <summary>
    /// A program whose handler, at <paramref name="line"/>, stores 2 then 0 to the background colour, with or
    /// without <c>stable()</c> first. Main runs instructions of 2 to 7 cycles in a loop whose length depends on the
    /// memory it changes, so the interrupt finds it at a different point each frame. <paramref name="pad"/> nops in a
    /// function of the main file move the library's code. The screen is on with vertical scroll 3: bad lines are
    /// those whose low 3 bits are 3.
    /// </summary>
    private static string Source(int line, bool stable, int pad) => $$"""
        import c64
        var frames: u8
        var table: [u8; 256]
        interrupt fn bars() {
            {{(stable ? "c64.stable()" : "c64.vic.irq_status = 1")}}
            c64.vic.background = 2
            c64.vic.background = 0
            frames += 1
        }
        asm fn pad() {
        {{string.Concat(Enumerable.Repeat("    nop\n", pad))}}    rts
        }
        fn main() {
            pad()
            c64.kernal_off()
            c64.vic.control1 = {{(line >= 256 ? "$9B" : "$1B")}}
            c64.vic.raster = {{line & 0xFF}}
            c64.vic.irq_status = $FF
            c64.vic.irq_enable = 1
            c64.set_irq(addr(bars))
            c64.interrupts_on()
            while frames != {{Frames}} {
                asm {
                    inx
                    inc table,x
                    lda table,x
                    and #7
                    tay
                .wait:
                    dey
                    bpl .wait
                    jsr pad
                    bit $00
                }
            }
            c64.interrupts_off()
        }
        """;

    /// <summary>The line and cycle of each frame's first store to the background colour (<c>$D021</c>).</summary>
    private static List<(int Line, int Cycle)> Stores(int line, bool stable, int pad, out CompileResult result, int value = 2)
    {
        result = Run.Compile(Source(line, stable, pad), platform: Platform.C64);
        return Stores(result, value);
    }

    /// <summary>The line and cycle of each store of <paramref name="value"/> to the background colour.</summary>
    private static List<(int Line, int Cycle)> Stores(CompileResult result, int value)
    {
        C64Chips? chips = null;
        Run.Of(result, maxCycles: (Frames + 2) * (long)C64Chips.FrameCycles,
            bus: b => chips = new C64Chips(b, _ => 0, exact: true));
        return [.. chips!.Stores.Where(s => s.Address == 0xD021 && s.Value == value).Select(s => C64Chips.Beam(s.Cycle))];
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Without_stable_the_handler_stores_on_cycles_that_vary()
    {
        var stores = Stores(100, stable: false, pad: 0, out _);
        Assert.Equal(Frames, stores.Count);
        Assert.True(stores.Select(s => s.Cycle).Distinct().Count() >= 4, string.Join(", ", stores));
    }

    [Trait("Platform", "c64")]
    [Theory]
    [InlineData(100)]           // no bad line near ($63 and $6B are)
    [InlineData(0x3C)]          // the line before is a bad line
    [InlineData(0x40)]          // the line after the stores' blank is a bad line
    [InlineData(0x10)]          // above the text area
    [InlineData(300)]           // below it, with bit 8 of the line
    public void With_stable_the_handler_stores_in_the_horizontal_blank_two_lines_down(int line)
    {
        // The handler's two stores, lda # / sta each, both land in the horizontal blank after line + 2: the first after
        // its last visible pixel, the second before line + 3's first. Even on a bad line, the CPU is stopped only from
        // cycle 11.
        var stores = Stores(line, stable: true, pad: 0, out var result, value: 2);
        var seconds = Stores(result, value: 0);
        Assert.Equal(Frames, stores.Count);
        Assert.All(stores, s => Assert.Equal((line + 2, FirstStore), s));
        Assert.All(seconds, s => Assert.Equal((line + 3, FirstStore + 6 - 63), s));
        Assert.True(Visible(FirstStore) > LastVisible && Visible(FirstStore + 6 - 63) < FirstVisible);
    }

    /// <summary>
    /// The cycle of the first store: <c>stable()</c> returns on cycle 56 of the line two after the interrupt's, and
    /// <c>lda #2</c> / <c>sta $D021</c> writes 5 cycles later.
    /// </summary>
    private const int FirstStore = 61;

    /// <summary>
    /// Where a colour register written on <paramref name="cycle"/> changes the picture, in the pixels of VICE's
    /// 384 x 272 shot (x 32 is the text area's first): the VIC-II's light grey dot is there and the new colour from
    /// the next pixel, measured in VICE (a store on cycle 35 shows its dot at x 184). The VIC-II's visible pixels,
    /// from the 6569's first visible X ($1E0) to its last ($17C), are x -16 to 388 here; VICE's shot shows 0 to 383.
    /// </summary>
    private static int Visible(int cycle) => 8 * cycle - 96;
    private const int FirstVisible = -16, LastVisible = 388;

    [Trait("Platform", "c64")]
    [Fact]
    public void With_stable_the_cycle_does_not_depend_on_where_the_routine_is()
    {
        // Pads that put a page boundary at every byte of stable() and of its second stage, which follow each other.
        Stores(100, stable: true, pad: 0, out var first);
        int start = first.Symbols["c64.stable"], end = first.Symbols["c64.stable_second"] + 56;
        var seen = new List<string>();
        for (int boundary = start; boundary <= end; boundary++)
        {
            int pad = (0x100 - (boundary & 0xFF)) & 0xFF;
            var stores = Stores(100, stable: true, pad, out var result);
            Assert.All(stores, s => Assert.Equal((102, FirstStore), s));
            seen.Add($"{result.Symbols["c64.stable"]:X4}");
        }
        Assert.True(seen.Distinct().Count() > 30);
    }

    [Trait("Platform", "c64")]
    [Theory]
    [InlineData(0x1B, 0x33)]    // screen on, vertical scroll 3
    [InlineData(0x1C, 0x34)]    // vertical scroll 4
    [InlineData(0x0B, -1)]      // screen off: no bad lines
    [InlineData(0x1F, -1)]      // vertical scroll 7: $37 is, after the stores
    public void C64Chips_stops_the_cpu_on_bad_lines(int control, int badLine)
    {
        // Twenty border stores, 11 cycles apart, from line $32 to $35: on a bad line the CPU stops at the first
        // read from cycle 11 until cycle 54, so one gap is about 40 cycles longer.
        var result = Run.Compile($$"""
            import c64
            fn main() {
                c64.interrupts_off()
                c64.vic.control1 = {{control}}
                while c64.vic.raster != $32 { }
                for _ in 0..20 using X { c64.vic.border = 1 }
            }
            """, platform: Platform.C64);
        C64Chips? chips = null;
        Run.Of(result, maxCycles: 2 * C64Chips.FrameCycles, bus: b => chips = new C64Chips(b, _ => 0, exact: true));
        var stores = chips!.Stores.Where(s => s.Address == 0xD020).Select(s => s.Cycle).ToList();
        Assert.Equal(20, stores.Count);
        var gaps = stores.Zip(stores.Skip(1), (a, b) => b - a).ToList();
        if (badLine < 0)
        {
            Assert.All(gaps, g => Assert.Equal(11, g));
            return;
        }
        Assert.Single(gaps, g => g > 40);
        Assert.Contains(stores, c => C64Chips.Beam(c) is var (line, cycle) && line == badLine && cycle >= 54);
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void The_stable_example_starts_every_bar_on_the_same_cycle()
    {
        // examples/c64/stable.grousy: 24 bars from line 55, 8 lines apart, then black on line 247, in every frame, each
        // colour written in the horizontal blank before its first line: on cycle 62 of the line before.
        var path = AsmTests.FindExample("stable.grousy");
        var result = GrousyCompiler.Compile(File.ReadAllText(path), new() { SourcePath = path });
        C64Chips? chips = null;
        Run.Of(result, maxCycles: 6 * (long)C64Chips.FrameCycles, until: r => r.Cpu.Cycles > 5 * (long)C64Chips.FrameCycles,
            bus: b => chips = new C64Chips(b, _ => 0, exact: true));
        var stores = chips!.Stores.Where(s => s.Address == 0xD021 && s.Cycle > C64Chips.FrameCycles)
            .Select(s => C64Chips.Beam(s.Cycle)).ToList();
        Assert.True(stores.Count >= 4 * 25, $"{stores.Count} stores");
        for (int k = 0; k < stores.Count; k++) Assert.Equal((54 + 8 * (k % 25), 62), stores[k]);
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void The_skills_example_writes_on_the_cycle_the_skill_gives()
    {
        // raster.md's bars.grousy: "back on line 102, cycle 56" and the store "cycle 62".
        string page = File.ReadAllText(Path.Combine(SkillTests.SkillDirectory, "raster.md"));
        int start = page.IndexOf("// bars.grousy"), end = page.IndexOf("```", start);
        var result = Run.Compile(page[start..end], platform: Platform.C64);
        C64Chips? chips = null;
        Run.Of(result, maxCycles: 6 * (long)C64Chips.FrameCycles, until: r => r.Cpu.Cycles > 5 * (long)C64Chips.FrameCycles,
            bus: b => chips = new C64Chips(b, _ => 0, exact: true));
        var stores = chips!.Stores.Where(s => s.Address == 0xD021).Select(s => C64Chips.Beam(s.Cycle)).ToList();
        Assert.True(stores.Count >= 4);
        Assert.All(stores, s => Assert.Equal((102, 62), s));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void The_second_stage_reads_the_handler_in_4_cycles_wherever_it_is()
    {
        // irq_handler goes in zero page when there is room; lda zp would be 3 cycles and lda abs 4, which would move
        // the line-boundary read. lda abs,y (no zero-page,y form for lda) with y = 0 is 4 cycles either way.
        Stores(100, stable: true, pad: 0, out var result);
        var loads = result.Listing.Split((char)10).Where(l => l.Contains("lda c64.irq_handler")).ToList();
        Assert.Equal(2, loads.Count);
        Assert.All(loads, l => Assert.Matches(@"\$[0-9A-F]{4}  B9 .. 00  lda c64\.irq_handler(\+1)?,y", l));
    }
}
