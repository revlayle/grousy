using Tern.Compiler;

namespace Tern.Compiler.Tests;

/// <summary>
/// Roadmap V1, Galaxy Stars on the Apple II: the shared logic in <c>validation/all/galaxy-stars/src/</c> with the
/// Apple II front end in <c>src/apple2/</c>, run with <see cref="Apple2Chips"/>.
/// </summary>
public partial class ValidationTests
{
    private static CompileResult CompileGalaxyStarsForTheApple2()
    {
        // Its own main file, which has the memory block (src/apple2/main.tern).
        string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "apple2", "main.tern");
        return TernCompiler.Compile(File.ReadAllText(path), Platform.Apple2, sourcePath: path);
    }

    [Fact]
    public void Galaxy_stars_builds_for_the_apple2()
    {
        // Step 1: no warning, and nothing of the program reaches the tile map and explode.cover, which the front end
        // places at the top of the program's memory (video.TILES_AT, COVER_AT), or the hi-res pages.
        var result = CompileGalaxyStarsForTheApple2();
        Assert.Empty(result.Warnings);
        int tiles = result.Symbols["tilemap.tiles"], cover = result.Symbols["explode.cover"];
        Assert.Equal(0xBD00, tiles);
        Assert.Equal(0xBE00, cover);
        var inside = result.Symbols
            .Where(s => s.Key != "tilemap.tiles" && s.Key != "explode.cover" && s.Value is >= 0x2000 and < 0xC000)
            .Where(s => s.Value < 0x6000 || s.Value >= tiles)
            .Select(s => $"{s.Key} ${s.Value:X4}").ToList();
        Assert.True(inside.Count == 0, string.Join("\n", inside));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Galaxy_stars_plays_its_demo_on_the_apple2(bool iie)
    {
        // With no input, the title, HOW TO PLAY and SCORING run their time and the demo plays a galaxy: its stars
        // are placed and the demo's pilot moves the player. On a IIe the ticks follow the vertical blank: 50 a
        // second in the demo (the title loses some: it draws 8 sprites and recolours its logo).
        var result = CompileGalaxyStarsForTheApple2();
        const int frames = 3600;
        Apple2Chips? chips = null;
        int runAt = result.Symbols["demo.run"], ticksAt = result.Symbols["video.frames"];
        long demoFrame = -1;
        int ticks = 0;
        byte last = 0;
        bool Done(Run run)
        {
            if (demoFrame < 0 && run.Cpu.PC == runAt) demoFrame = chips!.Frame;
            byte now = run.Ram.Bytes[ticksAt];
            if (demoFrame >= 0 && chips!.Frame >= demoFrame + 300 && chips.Frame < demoFrame + 600) ticks += (byte)(now - last);
            last = now;
            return chips!.Frame >= frames;
        }
        var r = Run.Of(result, maxCycles: (frames + 10) * (long)Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie),
            standIns: true, until: Done, bus: b => chips = new Apple2Chips(b, iie, _ => 0, _ => false));
        output.WriteLine($"iie {iie}: demo from frame {demoFrame}, {ticks} ticks in its frames 300-600, stars {r.U8("stars.count")}, player x {r.U16("player.x")} y {r.U8("player.y")}");
        Assert.Empty(r.IndexErrors);
        Assert.InRange(demoFrame, 1800, 3400);     // a II+ is slower on the title: its 8 sprites are past MAX_SPENT
        Assert.True(r.U8("demo.on") != 0);
        Assert.True(r.U8("stars.count") > 0);
        if (iie)
            Assert.InRange(ticks, 247, 250);
    }

    [Fact]
    public void Galaxy_stars_plays_its_demo_on_the_apple2_to_its_known_result()
    {
        // Step 2: idle input on a IIe at 60 Hz: the title, the pages, then the demo (from about frame 2,200). The known result is
        // the shared logic's state, the sprites' shadows, the HUD and what each tile shows (video.look and tint);
        // not the picture, which depends on which ticks are drawn.
        var result = CompileGalaxyStarsForTheApple2();
        const int frames = 3600;
        Apple2Chips? chips = null;
        var r = Run.Of(result, maxCycles: (frames + 10) * (long)Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, true),
            standIns: true, until: _ => chips!.Frame >= frames, bus: b => chips = new Apple2Chips(b, true, _ => 0, _ => false));
        Assert.Empty(r.IndexErrors);
        Expect(Path.Combine(FindValidation("all", "galaxy-stars"), "expected", $"apple2-frame-{frames}.txt"),
            $"Galaxy Stars on the Apple II (an enhanced IIe at 60 Hz) after {frames} frames in the emulator", GalaxyApple2State(r));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Galaxy_stars_plays_a_scripted_game_on_the_apple2(bool iie)
    {
        // Step 2: fire on the title, then each direction of the joystick for 40 frames, without and with fire (a
        // boost hurls hostiles off the playfield, so objects reach its edges); the emulator's index check fails the
        // run on a bad index. The game is played (its galaxy is set and its time runs). Fire is held for 12 frames:
        // while the logo builds, the title reads the controls only every 7 to 9 frames (gaps.md, "The ticks").
        var result = CompileGalaxyStarsForTheApple2();
        const int frames = 3000;
        byte[] play = [1, 1 | 16, 8, 8 | 16, 2, 2 | 16, 4, 4 | 16];        // up, right, down, left (the C64's bits)
        byte Joystick(long f) => f < 100 ? (byte)0 : f < 112 ? (byte)16 : play[f / 40 % play.Length];
        byte Axis(long f, int low, int high) => (byte)((Joystick(f) & low) != 0 ? 0 : (Joystick(f) & high) != 0 ? 255 : 128);
        Apple2Chips? chips = null;
        var r = Run.Of(result, maxCycles: (frames + 10) * (long)Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie),
            standIns: true, until: _ => chips!.Frame >= frames,
            bus: b => chips = new Apple2Chips(b, iie, _ => 0, f => (Joystick(f) & 16) != 0, f => (Axis(f, 4, 8), Axis(f, 1, 2))));
        output.WriteLine(string.Join(" ", GalaxyApple2State(r)[0].Item2));
        Assert.Empty(r.IndexErrors);
        Assert.True(r.U8("input.has_stick") != 0);
        Assert.Equal(0, r.U8("demo.on"));
        Assert.InRange(r.U8("score.galaxy"), 1, 99);
        Assert.NotEqual(0x60, r.U8("score.time"));
    }

    private static string NameIn(CompileResult result, int address) =>
        result.Symbols.Where(s => s.Value <= address && !s.Key.Contains("._")).OrderByDescending(s => s.Value).Select(s => s.Key).FirstOrDefault() ?? "?";

    private static (string, IEnumerable<string>)[] GalaxyApple2State(Run r) =>
    [
        ("state", [$"score {r.U8("score.points_hi"):X2}{r.U8("score.points_mid"):X2}{r.U8("score.points_lo"):X2}00, "
            + $"time {r.U8("score.time"):X2}, galaxy {r.U8("score.galaxy")}, lives {r.U8("score.lives")}, "
            + $"stars left {r.U8("stars.left")}, demo {r.U8("demo.on")}"]),
        ("sprites (shadows)", [string.Join(", ", Enumerable.Range(0, 8).Select(n => r.U8("sprites.on", n) == 0 ? $"{n}: off"
            : $"{n}: col {r.U8("sprites.col", n)} shift {r.U8("sprites.shift", n)} y {r.U8("sprites.y", n)} "
                + $"frame {r.U8("sprites.frame", n)} tint {r.U8("sprites.tint", n)}"))]),
        ("HUD (video.hud_shown, glyphs)", Rows(r.Ram, r.Address("video.hud_shown"), 40, 40, 0xFF)),
        ("tiles (video.look: star shapes 0-9, explosions 10-36, FF empty)", Rows(r.Ram, r.Address("video.look"), 240, 20, 0xFF)),
        ("tiles (video.tint)", Rows(r.Ram, r.Address("video.tint"), 240, 20, 0xFF)),
    ];

    [Theory]
    [InlineData(262)]
    [InlineData(312)]
    public void Galaxy_stars_keeps_its_ticks_in_play_on_the_apple2(int lines)
    {
        // Step 3: in the scripted game of the test above (with fire held 4 frames, not 12), a IIe at 60 Hz loses at
        // most 3 ticks over 1,000 frames of play (poll() sees nearly every vertical blank): 50 ticks a second. Reports
        // how many ticks drew the sprites, the time from a drawing to the page shown (the wait for the tick
        // included), and the longest stretches without a poll() (between which callers).
        var result = CompileGalaxyStarsForTheApple2();
        const int from = 300, frames = 1000;
        byte[] play = [1, 1 | 16, 8, 8 | 16, 2, 2 | 16, 4, 4 | 16];
        byte Joystick(long f) => f < 100 ? (byte)0 : f < 104 ? (byte)16 : play[f / 40 % play.Length];
        byte Axis(long f, int low, int high) => (byte)((Joystick(f) & low) != 0 ? 0 : (Joystick(f) & high) != 0 ? 255 : 128);
        Apple2Chips? chips = null;
        int ticksAt = result.Symbols["video.frames"], renderAt = result.Symbols["sprites.render"], showAt = result.Symbols["video.show"];
        int ticks = 0, renders = 0;
        long renderStart = 0, renderMax = 0, renderSum = 0;
        byte last = 0;
        int pollAt = result.Symbols["video.poll"];
        long lastPoll = 0; int lastCaller = 0;
        string Name(int a) => NameIn(result, a);
        var gaps = new Dictionary<string, (int Count, long Max)>();
        bool Done(Run run)
        {
            long f = chips!.Frame;
            if (run.Cpu.PC == pollAt && f >= from)
            {
                int caller = (run.Ram.Bytes[0x101 + run.Cpu.SP] | run.Ram.Bytes[0x102 + run.Cpu.SP] << 8) - 2;
                long gap = run.Cpu.Cycles - lastPoll;
                if (gap > 4000 && lastPoll != 0)
                {
                    string key = $"{Name(lastCaller)} -> {Name(caller)}";
                    var g = gaps.GetValueOrDefault(key);
                    gaps[key] = (g.Count + 1, Math.Max(g.Max, gap));
                }
                lastPoll = run.Cpu.Cycles; lastCaller = caller;
            }
            byte now = run.Ram.Bytes[ticksAt];
            if (f >= from && f < from + frames)
            {
                ticks += (byte)(now - last);
                if (run.Cpu.PC == renderAt) { renders++; renderStart = run.Cpu.Cycles; }
                if (run.Cpu.PC == showAt && renderStart != 0)
                {
                    long c = run.Cpu.Cycles - renderStart;
                    renderSum += c;
                    renderMax = Math.Max(renderMax, c);
                    renderStart = 0;
                }
            }
            last = now;
            return f >= from + frames;
        }
        var r = Run.Of(result, maxCycles: (from + frames + 10) * (long)lines * Apple2Chips.LineCycles, setup: ram => Apple2Chips.Rom(ram, iie: true),
            standIns: true, until: Done,
            bus: b => chips = new Apple2Chips(b, iie: true, _ => 0, f => (Joystick(f) & 16) != 0, f => (Axis(f, 4, 8), Axis(f, 1, 2))) { FrameLines = lines });
        foreach (var (k, v) in gaps.OrderByDescending(g => g.Value.Max).Take(5)) output.WriteLine($"{k}: {v.Count} x, max {v.Max}");
        output.WriteLine($"{lines} lines: {ticks} ticks, {renders} drawings of the sprites, {renderSum / Math.Max(1, renders)} cycles on average, at most {renderMax}");
        Assert.NotEqual(0x60, r.U8("score.time"));       // the game is played: the 4-frame press met a read of the title
        Assert.Equal(0, r.U8("demo.on"));
        // At 60 Hz nearly every tick is kept: the shared logic has no poll(), and between its calls to the front end
        // it can run past a whole vertical blank (gaps.md). At 50 Hz a tick is a whole frame (20,280 cycles), and a run of heavy ticks
        // (explosions over the sprites) can owe more than MAX_OWED: about 1% are lost.
        if (lines == 262)
            Assert.InRange(ticks, frames * 5 / 6 - 3, frames * 5 / 6);
        else
            Assert.InRange(ticks, frames * 98 / 100, frames);
    }

    [FactWhen("TERN_REAL", "it runs Galaxy Stars in AppleWin and compares the screenshot")]
    public void Galaxy_stars_shows_its_scoring_page_in_applewin()
    {
        // An enhanced IIe, with no input: the title (its logo built, then 8 s), HOW TO PLAY (10 s), then SCORING for
        // 12 s. As smashy smashy's check, a shot every 3 s until one matches, since AppleWin's speed varies.
        // TERN_UPDATE_VALIDATION=1 writes the 36 s shot, which must be looked at.
        string dir = FindValidation("all", "galaxy-stars"), tools = Path.Combine(FindRepositoryFolder("tests"), "tools");
        var result = CompileGalaxyStarsForTheApple2();
        string work = Directory.CreateTempSubdirectory("tern-real-").FullName;
        string system = Path.Combine(work, "galaxy.system"), disk = Path.Combine(work, "galaxy.po");
        File.WriteAllBytes(system, result.File);
        RunScript(Path.Combine(tools, "apple2-disk.ps1"), system, disk);
        string expected = Path.Combine(dir, "expected", "applewin-iie-scoring.png");
        ExpectAppleWinScreenshot(disk, Path.Combine(work, "applewin"), expected, updateSeconds: 36, shotCount: 100,
            hint: $". If the shots in {work} end before SCORING, AppleWin ran too slowly");
        Directory.Delete(work, recursive: true);   // kept when the check fails, to look at
    }
}
