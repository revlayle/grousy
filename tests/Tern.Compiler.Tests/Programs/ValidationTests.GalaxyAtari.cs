using Tern.Compiler;

namespace Tern.Compiler.Tests;

/// <summary>
/// Roadmap V1, Galaxy Stars on the Atari: the shared logic in <c>validation/all/galaxy-stars/src/</c> with the Atari
/// front end in <c>src/atari/</c>.
/// </summary>
public partial class ValidationTests
{
    private static CompileResult CompileGalaxyStars(Platform platform)
    {
        string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "main.tern");
        return TernCompiler.Compile(File.ReadAllText(path), platform, sourcePath: path);
    }

    [Fact]
    public void Galaxy_stars_builds_for_the_atari()
    {
        // Step 1: no warning, and the front end's aligned memory is where ANTIC can read it: the character sets on a
        // 1 KB boundary, the playfield's 24 rows inside one 4 KB block, the display list inside one 1 KB block.
        var result = CompileGalaxyStars(Platform.Atari);
        Assert.Empty(result.Warnings);
        foreach (string set in new[] { "video.set_a", "video.set_b", "video.hud_font" })
            Assert.Equal(0, result.Symbols[set] % 1024);
        int screen = result.Symbols["video.screen"], dlist = result.Symbols["video.dlist"];
        Assert.Equal(screen / 4096, (screen + 959) / 4096);
        Assert.Equal(dlist / 1024, (dlist + 39) / 1024);
    }

    [Fact]
    public void Galaxy_stars_on_the_atari_switches_message_rows_to_the_font_set()
    {
        // Set A holds each different explosion character once (70 of the art's 108, and blank), after the stars,
        // swells and specks: 116 of 128. A message's row switches to set B through the DLI at the end of the row
        // above, and back at its own end. In the title (step 1's placeholder), rows 8, 19 and 22 hold text.
        var result = CompileGalaxyStars(Platform.Atari);
        AtariChips? chips = null;
        var r = Run.Of(result, maxCycles: 60 * (long)AtariChips.FrameCycles, setup: AtariChips.Os, standIns: true,
            until: _ => chips!.Frames >= 50, bus: b => chips = new AtariChips(b, _ => 0));
        int a = result.Symbols["video.set_a"] >> 8, b = result.Symbols["video.set_b"] >> 8;
        var sets = Enumerable.Range(1, 24).Select(row => r.U8("video.row_set", row)).ToArray();
        for (int row = 1; row <= 24; row++)
            Assert.Equal(row is 8 or 19 or 22 ? b : a, sets[row - 1]);
        // the rows whose DLI switches: the ones above and the text rows themselves
        Assert.Equal(6, r.U8("video.set_count"));
        Assert.Equal(new[] { 7, 8, 18, 19, 21, 22 }, Enumerable.Range(0, 6).Select(i => (int)r.U8("video.set_rows", i)));
        var expChars = Enumerable.Range(0, 108).Select(i => r.U8("video.exp_char", i)).Where(c => c != 0).Distinct().ToList();
        Assert.Equal(70, expChars.Count);
        Assert.Equal(116, expChars.Max() + 1);
    }

    [Fact]
    public void Galaxy_stars_plays_its_demo_on_the_atari()
    {
        // Idle input: the title (a placeholder so far), then the demo, with the VBI, the DLIs, VCOUNT and the joystick
        // from AtariChips and the OS's NMI handling from its stub. The frame's timing is the harness's (no ANTIC DMA),
        // so this is the harness's known result, not a real Atari's frame for frame.
        var result = CompileGalaxyStars(Platform.Atari);
        const int frames = 1200;
        AtariChips? chips = null;
        var r = Run.Of(result, maxCycles: (frames + 10) * (long)AtariChips.FrameCycles, setup: AtariChips.Os, standIns: true,
            until: _ => chips!.Frames >= frames, bus: b => chips = new AtariChips(b, _ => 0));
        string state = $"score {r.U8("score.points_hi"):X2}{r.U8("score.points_mid"):X2}{r.U8("score.points_lo"):X2}00, "
            + $"time {r.U8("score.time"):X2}, galaxy {r.U8("score.galaxy")}, lives {r.U8("score.lives")}, "
            + $"stars left {r.U8("stars.left")}, demo {r.U8("demo.on")}";
        string sprites = "shown " + Convert.ToString(r.U8("sprites.ena"), 2).PadLeft(8, '0') + "; "
            + string.Join(", ", Enumerable.Range(0, 8).Select(n =>
                $"{n}: x {r.U8("sprites.hpos", n)} line {r.U8("sprites.line", n)} frame {r.U8("sprites.img", n)} colour ${r.U8("sprites.color", n):X2}"));
        Expect(Path.Combine(FindValidation("all", "galaxy-stars"), "expected", $"atari-frame-{frames}.txt"),
            $"Galaxy Stars on the Atari after {frames} frames in the emulator",
            ("state", [state]),
            ("sprites (shadows)", [sprites]),
            ("HUD (video.hud, internal codes)", Rows(r.Ram, r.Address("video.hud"), 40, 40, 0xFF)),
            ("playfield (video.screen, ANTIC's codes)", Rows(r.Ram, r.Address("video.screen"), 960, 40, 0xFF)));
    }

    [Fact]
    public void Galaxy_stars_on_the_atari_shows_no_sprite_below_the_playfield()
    {
        // Step 2's bug: a hostile below the playfield (hurled off it) got a DLI group past the last row, so render()
        // read video.row_set out of bounds and set a DLI bit past the display list's rows. Objects whose top is below
        // the playfield are now not shown. A scripted game: fire on the title, then each direction for 40 frames,
        // without and with fire (a boost hurls hostiles); the emulator's index check fails the run on a bad index.
        // No slot ever holds two objects on overlapping rows.
        var result = CompileGalaxyStars(Platform.Atari);
        byte[] play = [1, 1 | 16, 8, 8 | 16, 2, 2 | 16, 4, 4 | 16];
        byte Joystick(long f) => f < 100 ? (byte)0 : f < 104 ? (byte)16 : play[f / 40 % play.Length];
        AtariChips? chips = null;
        long last = -1;
        int overlaps = 0;
        Run.Of(result, maxCycles: 5010 * (long)AtariChips.FrameCycles, setup: AtariChips.Os, standIns: true,
            until: run =>
            {
                if (chips!.Frames != last)
                {
                    last = chips.Frames;
                    var placed = Enumerable.Range(0, 8)
                        .Where(k => (run.U8("sprites.ena") >> k & 1) != 0 && run.U8("sprites.slot_of", k) != 0xFF)
                        .Select(k => (Slot: run.U8("sprites.slot_of", k), From: run.U8("sprites.need_row", k), To: run.U8("sprites.last_row", k)))
                        .ToList();
                    overlaps += placed.Sum(x => placed.Count(y => !x.Equals(y) && x.Slot == y.Slot && x.From <= y.To && y.From <= x.To));
                }
                return chips.Frames >= 5000;
            }, bus: b => chips = new AtariChips(b, Joystick));
        Assert.Equal(0, overlaps);
    }
}
