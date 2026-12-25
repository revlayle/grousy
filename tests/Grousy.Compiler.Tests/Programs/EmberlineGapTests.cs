namespace Grousy.Compiler.Tests;

/// <summary>
/// The six gaps found by writing a whole C64 game, Emberline (decision 2026-12-25; roadmap "Game fixes 1"): each program of its gap file, as the
/// spec and the decision correct it, builds and does what the game needed. The parts have their own tests (<see cref="TwoIndexesTests"/>,
/// <see cref="StructFileTests"/>, <see cref="ExcludesTests"/>, <see cref="SharedAddressTests"/>, <see cref="OverlayModulesTests"/>, <see cref="HighByteStepTests"/>).
/// </summary>
[Trait("Platform", "c64")]
public class EmberlineGapTests : TempFolderTest
{
    private string Write(params (string Name, string Text)[] files)
    {
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(_dir.FullName, name), text);
        return Path.Combine(_dir.FullName, "main.grousy");
    }

    private const string Stage = """{ "memory": { "program": [ "$0801..=$7FFF" ], "overlays": { "stage": "$8000..=$BFFF" } } }""";

    /// <summary>Gap 1: one table indexed with one variable and another with a second, for every line. It cost 4 x 15 cycles a pass.</summary>
    [Fact]
    public void Gap_1_two_indexes()
    {
        const string source = """
            var l_x: [u8; 40]
            var l_y: [u8; 40]
            var l_s: [u8; 40]
            var l_c: [u8; 40]
            var vx: [u8; 40]
            var vy: [u8; 40]
            var vs: [u8; 40]
            var vc: [u8; 40]
            var e: u8 = 3
            var v: u8 = 5
            fn copy_all() {
                for _ in 0..18 {
                    l_x[e] = vx[v]
                    l_y[e] = vy[v]
                    l_s[e] = vs[v]
                    l_c[e] = vc[v]
                    e += 1
                    v += 1
                }
            }
            fn main() {
                for k in 0..40 { vx[k] = k; vy[k] = k + 50; vs[k] = k + 100; vc[k] = k + 150 }
                copy_all()
            }
            """;
        var r = Run.Program(source, platform: Targets.C64);
        for (int k = 0; k < 18; k++)
            Assert.Equal((k + 5, k + 55, k + 105, k + 155), (r.U8("l_x", k + 3), r.U8("l_y", k + 3), r.U8("l_s", k + 3), r.U8("l_c", k + 3)));
        var code = Listing.Instructions(r, "copy_all");
        Assert.Equal((1, 1), (code.Count(i => i is "ldx e" or "ldy e"), code.Count(i => i is "ldx v" or "ldy v")));
    }

    /// <summary>Gap 2: data that a tool made for a struct.</summary>
    [Fact]
    public void Gap_2_a_struct_from_a_file()
    {
        File.WriteAllBytes(Path.Combine(_dir.FullName, "head.bin"), [.. Enumerable.Range(1, 29).Select(b => (byte)b)]);
        var r = Run.Program("""
            struct Head { width: u16, height: u8, colors: [u8; 3], starts: [u16; 8], song: u16, tail: [u8; 5] }
            data head: Head = include_bytes("head.bin")
            var w: u16
            var s: u16
            var t: u8
            fn main() { w = head.width; s = head.starts[1]; t = head.tail[4] }
            """, sourcePath: Write(), platform: Targets.C64);
        Assert.Equal((0x0201, 0x1008, 29), (r.U16("w"), r.U16("s"), r.U8("t")));
    }

    /// <summary>Gap 3: two handlers, one installed at a time, that use one sound module.</summary>
    [Fact]
    public void Gap_3_handlers_that_exclude_each_other()
    {
        var r = Run.Program("""
            import c64
            import sound
            var games: u8
            var pages: u8
            interrupt fn game_irq() { sound.tick(); games += 1 }
            interrupt fn page_irq() excludes game_irq { sound.tick(); pages += 1 }
            fn main() {
                c64.kernal_off()
                c64.set_irq(addr(game_irq))
                c64.interrupts_on()
                while games < 3 { }
                c64.set_irq(addr(page_irq))
                while pages < 4 { }
                asm { sei }
            }
            """, irqEvery: 900, sourcePath: Write(("sound.grousy", "private var playing: u8\nfn tick() { playing += 1 }")), platform: Targets.C64);
        Assert.Equal(r.U8("games") + r.U8("pages"), r.U8("sound.playing"));
    }

    /// <summary>Gap 4: an overlay with 'implements', and both c64.load and io.load, two routines declared at $FFD5: an internal error before.</summary>
    [Fact]
    public void Gap_4_two_loads_and_implements()
    {
        const string main = """
            import c64
            import io
            import ov_api
            import ov @ stage implements ov_api
            data NAME = "OV"
            var a: bool
            var b: bool
            fn main() {
                a = c64.load(addr(NAME), 2, 8)
                ov_api.go()
                b = io.load(addr(NAME), 2, 8, $8000)
                ov_api.go()
            }
            """;
        string path = Write(("ov_api.grousy", "fn go() @ $8000"), ("ov.grousy", "var n: u8 = 5\nfn go() { n += 1 }"));
        // The run's stand-ins load the build's overlay files, as grousy run does; true would be a failed load. Each load sets n again.
        var r = Run.Program(main, sourcePath: path, platform: Targets.C64, build: Stage, standIns: true);
        Assert.Equal((0, 0, 6), (r.U8("a"), r.U8("b"), r.U8("ov.n")));
    }

    /// <summary>Gap 5: a song that only one stage plays goes in the stage's overlay, and the report says so when it does not.</summary>
    [Fact]
    public void Gap_5_a_module_in_the_overlay_that_uses_it()
    {
        string path = Write(("song1.grousy", "data v1: [u8; _] = [1, 2, 3, 4, 5, 6]\ndata SONG: [u8; _] = [6, addr(v1).lo, addr(v1).hi]"),
            ("sound.grousy", "var at: ptr u8\nvar first: u8\nfn song(s: ptr u8) { at = s; first = at[0] }"),
            ("stage1.grousy", "import sound\nimport song1\nfn enter() { sound.song(addr(song1.SONG)) }"));
        const string main = "import c64\nimport sound\nimport stage1 @ stage\nPLACE\ndata NAME = \"STAGE1\"\nvar failed: bool\nvar n: u8\nfn main() { failed = c64.load(addr(NAME), 6, 8); stage1.enter(); n = sound.first }";
        var before = Run.Program(main.Replace("PLACE\n", ""), sourcePath: path, platform: Targets.C64, build: Stage, standIns: true);
        Assert.Contains("Used only by the overlay 'stage1', but resident: song1, 9 bytes", before.Result.Report);
        var r = Run.Program(main.Replace("PLACE", "import song1 @ stage1"), sourcePath: path, platform: Targets.C64, build: Stage, standIns: true);
        Assert.DoesNotContain("Used only by", r.Result.Report);
        Assert.Equal((0, 6, 6), (r.U8("failed"), r.U8("n"), before.U8("n")));
        Assert.InRange(r.Address("song1.v1"), 0x8000, 0xBFFF);
        Assert.InRange(before.Address("song1.v1"), 0x0801, 0x7FFF);
    }

    /// <summary>Gap 6: a signed speed added to a 16-bit position, in the way the game did and in the one the spec gives.</summary>
    [Fact]
    public void Gap_6_the_high_byte_of_an_element()
    {
        var r = Run.Program("""
            struct Object { x: u16, dx: i8 }
            var o: [Object; 18]
            var q: [Object; 18]
            var i: u8 = 7
            fn move() {
                var v: u8 = o[i].dx as u8
                o[i].x += v as u16
                if v >= 128 { o[i].x -= 256 }
            }
            fn step() { q[i].x += q[i].dx as u16 }
            fn main() {
                o[7].x = 260; o[7].dx = -10; q[7].x = 260; q[7].dx = -10
                move(); step(); step()
                o[7].dx = 20; q[7].dx = 20
                move(); step()
            }
            """, platform: Targets.C64);
        Assert.Equal((270, 260), (r.U16At("o", 7, 18), r.U16At("q", 7, 18)));
        Assert.Contains(Listing.Instructions(r, "move"), l => l.StartsWith("dec o+18,x"));
        Assert.DoesNotContain("_t", Listing.Text(r, "step"));
    }
}
