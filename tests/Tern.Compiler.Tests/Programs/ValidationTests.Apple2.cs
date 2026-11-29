using Tern.Compiler;
using Tern.Cpu;

namespace Tern.Compiler.Tests;

/// <summary>Smashy smashy on the Apple II (V1 batch 4), run with <see cref="Apple2Chips"/>.</summary>
public partial class ValidationTests
{
    private static CompileResult CompileSmashyForTheApple2()
    {
        // Its own main file, which has the memory block (src/apple2/main.tern).
        string path = Path.Combine(FindExample("smashy-smashy"), "src", "apple2", "main.tern");
        return TernCompiler.Compile(File.ReadAllText(path), Platform.Apple2, sourcePath: path);
    }

    [Fact]
    public void Smashy_smashy_builds_for_the_apple2()
    {
        // V1 batch 4, step 1: the shared logic with the Apple II front end builds with no warning.
        Assert.Empty(CompileSmashyForTheApple2().Warnings);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Smashy_smashy_starts_a_game_on_the_apple2(bool iie)
    {
        // V1 batch 4, step 1: button 0 on the title starts a game, READY? ends (its loop counts ticks only through
        // video.idle()) and the timer runs. The right arrow, held, moves the player on a IIe, whose keyboard shows
        // a held key.
        var result = CompileSmashyForTheApple2();
        const int frames = 700;
        Apple2Chips? chips = null;
        int ticksAt = result.Symbols["video.frames"], ticks = 0, hitAt = result.Symbols["score.lose_time"], hits = 0;
        int tickAt = result.Symbols["score.tick"], playTicks = 0;
        byte last = 0;
        bool Done(Run run)
        {
            byte now = run.Ram.Bytes[ticksAt];
            if (chips!.Frame >= 400) ticks += (byte)(now - last);     // play, after READY?
            last = now;
            if (run.Cpu.PC == hitAt) hits++;
            if (run.Cpu.PC == tickAt) playTicks++;
            return chips.Frame >= frames;
        }
        var r = Run.Of(result, maxCycles: (frames + 10) * (long)Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie),
            standIns: true, until: Done,
            bus: b => chips = new Apple2Chips(b, iie, f => (byte)(f >= 500 ? 0x15 : 0), f => f is >= 60 and < 70));
        int time = Convert.ToInt32(r.U16("score.time").ToString("X"));
        output.WriteLine($"iie {iie}: {ticks} ticks in 300 frames, {playTicks} ticks of play, {hits} hits, time {time}, x {r.U16At("actors.x", 0, 6)}, rebuilds {r.U8("nav.rebuilds")}");
        Assert.Equal(iie, r.U8("video.has_vbl") != 0);
        Assert.Equal(60 - playTicks / 50 - 10 * hits, time);
        // Far to the right (how far, the level says, whose seed depends on the timing); on a II+, one tick's step
        // for the key's press, from 154
        Assert.InRange(r.U16At("actors.x", 0, 6), iie ? 200 : 155, iie ? 320 - 12 : 155);
        if (iie)
        {
            Assert.Equal(250, ticks);       // 60 frames a second, 50 ticks: none lost
        }
        else
        {
            Assert.InRange(ticks, 225, 275);    // a fixed delay: within 10%
        }
    }

    /// <summary>The play script's joystick as a IIe's keys: an arrow; fire is button 0 (Open Apple).</summary>
    private static byte SmashyKey(long f) => SmashyJoystick(f) switch
    {
        var b when (b & Left) != 0 => 0x08,
        var b when (b & Right) != 0 => 0x15,
        var b when (b & Down) != 0 => 0x0A,
        _ => 0,
    };

    private static Run RunSmashyOnTheApple2(CompileResult result, bool iie, int frames, Func<Run, bool> until)
    {
        Apple2Chips? chips = null;
        return Run.Of(result, maxCycles: (frames + 10) * (long)Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie),
            standIns: true, until: run => until(run) || chips!.Frame >= frames,
            bus: b => chips = new Apple2Chips(b, iie, SmashyKey, f => (SmashyJoystick(f) & Fire) != 0));
    }

    private static int HiresLine(int y) => 0x2000 + 1024 * (y % 8) + 128 * (y / 8 % 8) + 40 * (y / 64);

    /// <summary>The bytes of the playfield on one hi-res page (0 or 1) that are not the map's tiles and not inside
    /// the box of an object drawn on that page. A tile that changed while the drawing was skipped is not on the page
    /// on show yet.</summary>
    private static List<string> WrongBackground(Run run, int page)
    {
        const int top = 20, objects = 8;
        var ram = run.Ram.Bytes;
        int tiles = run.Address("tilemap.tiles"), gfx = run.Address("video.tile_gfx"), targetGfx = run.Address("video.target_gfx");
        int target = run.U8("video.target");
        var boxes = Enumerable.Range(page * objects, objects).Where(k => run.U8("sprites.drawn_h", k) != 0).Select(k =>
            (Col: run.U8("sprites.drawn_col", k), Wide: k % objects < 6 ? 3 : 4, High: run.U8("sprites.drawn_h", k),
                Top: run.U8("sprites.drawn_row", k) * 14 + run.U8("sprites.drawn_line", k))).ToArray();
        bool onShow = run.U16("video.back") != page * 0x2000;
        var late = Enumerable.Range(0, onShow ? run.U8("video.late") : 0)
            .Select(i => run.U8("video.late_row", i) * 20 + run.U8("video.late_col", i)).ToHashSet();
        var wrong = new List<string>();
        for (int line = 0; line < 12 * 14; line++)
        {
            int at = HiresLine(line + top) + page * 0x2000;
            for (int col = 0; col < 40; col++)
            {
                int cell = line / 14 * 20 + col / 2, tile = ram[tiles + cell];
                int from = cell == target ? targetGfx + (tile - 1) * 28 : gfx + (tile >= 16 ? tile - 12 : tile) * 28;
                byte expected = ram[from + line % 14 * 2 + col % 2];
                if (ram[at + col] == expected || late.Contains(cell)) continue;
                if (boxes.Any(b => col >= b.Col && col < b.Col + b.Wide && line >= b.Top && line < b.Top + b.High)) continue;
                wrong.Add($"page {page + 1}, line {line}, column {col}: ${ram[at + col]:X2}, not ${expected:X2}");
            }
        }
        return wrong;
    }

    /// <summary>What is wrong with the player on a page: each byte must have its frame's pixels, with the pixels
    /// next to them off and the palette bit on.</summary>
    private static IEnumerable<string> WrongPlayer(Run run, int page)
    {
        int k = page * 8, frame = run.U8("sprites.frame"), shift = run.U8("sprites.shift");
        int line = run.U8("sprites.drawn_row", k) * 14 + run.U8("sprites.drawn_line", k) + 20;
        for (int i = 0; i < 14; i++)
        {
            int pixels = (run.U8("sprites.left", frame * 14 + i) | run.U8("sprites.right", frame * 14 + i) << 7) << shift;
            int at = HiresLine(line + i) + page * 0x2000 + run.U8("sprites.drawn_col", k);
            for (int b = 0; b < 3; b++)
            {
                int expected = (pixels >> (7 * b)) & 127, opaque = (expected | expected << 1 | expected >> 1) & 127;
                int shown = run.Ram.Bytes[at + b];
                if ((shown & opaque) != expected || (expected != 0 && shown < 0x80))
                    yield return $"the player's frame {frame}, shift {shift}, line {i}, byte {b}: ${shown:X2}, not ${expected:X2} in ${opaque:X2}";
            }
        }
    }

    [Fact]
    public void Smashy_smashy_draws_its_sprites_on_the_apple2()
    {
        // V1 batch 4, step 2: a scripted game on a IIe. On every tick of play, both pages hold the map's tiles
        // everywhere but in the boxes of the objects drawn there (nothing is left behind, and a changed tile reaches
        // both), and the player, drawn last, is there pixel for pixel on the page on show (its frame shifted and
        // masked here in C#). Every tick comes, 50 a second, so the vertical blank is never missed.
        var result = CompileSmashyForTheApple2();
        int read = result.Symbols["input.read"], render = result.Symbols["sprites.render"], tick = result.Symbols["score.tick"];
        int poll = result.Symbols["video.poll"];
        long lastTick = -1, playCycles = 0, lastPoll = 0, longestGap = 0;
        int playTicks = 0, renders = 0, players = 0, shifts = 0;
        bool drawn = false, playing = false;
        var wrong = new List<string>();
        var r = RunSmashyOnTheApple2(result, true, 2500, run =>
        {
            long now = run.Cpu.Cycles;
            int pc = run.Cpu.PC;
            if (now - lastTick > 200_000) playing = false;      // READY?, a message
            if (pc == tick)
            {
                if (playing) (playCycles, playTicks) = (playCycles + now - lastTick, playTicks + 1);
                (playing, lastTick) = (true, now);
            }
            if (pc == poll)
            {
                if (playing) longestGap = Math.Max(longestGap, now - lastPoll);
                lastPoll = now;
            }
            if (pc == render) drawn = true;
            if (pc != read) return false;
            if (!playing)
            {
                drawn = false;
                return false;
            }
            wrong.AddRange(WrongBackground(run, 0));
            wrong.AddRange(WrongBackground(run, 1));
            if (drawn)
            {
                (drawn, renders) = (false, renders + 1);
                int page = run.U16("video.back") == 0 ? 1 : 0;      // on show
                if (run.U8("sprites.drawn_h", page * 8) != 0)
                {
                    players++;
                    shifts |= 1 << run.U8("sprites.shift");
                    wrong.AddRange(WrongPlayer(run, page));
                }
            }
            return wrong.Count > 0;
        });
        output.WriteLine($"{playTicks} ticks of play, {playCycles / Math.Max(playTicks, 1)} cycles a tick, {renders} drawings, "
            + $"the longest time between polls {longestGap} cycles");
        Assert.Empty(wrong);
        Assert.Empty(r.IndexErrors);
        Assert.True(playTicks > 900, $"only {playTicks} ticks of play");
        Assert.True(players > 300, $"the player was drawn only {players} times");
        Assert.Equal(0b1111111, shifts);                        // each of the 7 shifts was drawn
        Assert.InRange(playCycles / playTicks, 20_250, 20_650); // 50 ticks in 60 frames: 20,436
        Assert.True(longestGap < 70 * Apple2Chips.LineCycles, $"no poll for {longestGap} cycles: the vertical blank can be missed");
        Assert.True(renders * 3 >= playTicks, $"{renders} drawings in {playTicks} ticks");
    }

    [Fact]
    public void Smashy_smashy_completes_a_level_on_the_apple2()
    {
        // V1 batch 4, step 2: with no treasure left, the level dissolves under its text, the player floats back and
        // level 2 starts, with nothing of the first level, its text or its sprites left on either page.
        var result = CompileSmashyForTheApple2();
        int tick = result.Symbols["score.tick"], complete = result.Symbols["game.level_complete"], read = result.Symbols["input.read"];
        long started = 0, took = 0;
        int ticks = 0;
        bool playing = false;
        var wrong = new List<string>();
        var r = RunSmashyOnTheApple2(result, true, 2500, run =>
        {
            int pc = run.Cpu.PC;
            if (pc == complete) (started, playing) = (run.Cpu.Cycles, false);
            if (pc == tick)
            {
                playing = true;
                if (++ticks == 100) run.Ram.Bytes[result.Symbols["score.treasures_left"]] = 0;
            }
            if (took == 0 && started != 0 && run.U8("score.level") == 2) took = run.Cpu.Cycles - started;
            if (pc != read || took == 0 || !playing) return false;
            wrong.AddRange(WrongBackground(run, 0));
            wrong.AddRange(WrongBackground(run, 1));
            return wrong.Count > 0 || ticks >= 150;
        });
        output.WriteLine($"level complete took {took} cycles, {took / 20_436} ticks' time");
        Assert.Empty(wrong);
        Assert.Equal(2, r.U8("score.level"));
        Assert.Equal(150, ticks);
        Assert.Empty(r.IndexErrors);
    }

    /// <summary>Text page 1's row as text (its bytes are ASCII with the high bit set).</summary>
    private static string TextRow(Run run, int row) =>
        new([.. run.Ram.Bytes.AsSpan(0x0400 + 128 * (row % 8) + 40 * (row / 8), 40).ToArray().Select(b => (char)(b & 0x7F))]);

    [Fact]
    public void Smashy_smashy_loads_its_title_again_after_a_game_on_the_apple2()
    {
        // V1 batch 4, step 3: the title and the pages are an overlay in hi-res page 2's memory, so a game overwrites
        // them. After a game the title is loaded again and shows the letters and the high score; HOW TO PLAY and
        // SCORING then leave the overlay as it was, and the title shows again without another load.
        var result = CompileSmashyForTheApple2();
        int title = result.Symbols["attract.title"], load = result.Symbols["title.load"], over = result.Symbols["game.game_over"];
        int read = result.Symbols["input.read"], how = result.Symbols["attract.how_to_play"], scoring = result.Symbols["attract.scoring"];
        int tick = result.Symbols["score.tick"], time = result.Symbols["score.time"];
        int code = Math.Min(result.Symbols["attract.l_top"], result.Symbols["attract.phase"]) - 0x4000;   // and data
        Apple2Chips? chips = null;
        var order = new List<string>();
        byte[]? first = null, letters = null;
        long overAt = -1;
        bool changed = false, page2Drawn = false;
        string highScore = "";
        byte[] Overlay(Run run) => run.Ram.Bytes.AsSpan(0x4000, code).ToArray();
        var r = Run.Of(result, maxCycles: 4500L * Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, true), standIns: true,
            until: run =>
            {
                int pc = run.Cpu.PC;
                if (pc == load) order.Add("load");
                if (pc == tick && run.U16("score.time") > 2)        // the game ends 2 s from now
                {
                    page2Drawn = !Overlay(run).SequenceEqual(first!);
                    (run.Ram.Bytes[time], run.Ram.Bytes[time + 1]) = (2, 0);
                    (run.Ram.Bytes[result.Symbols["score.points"]], run.Ram.Bytes[result.Symbols["score.points"] + 1]) = (0x34, 0x12);
                }
                if (pc == over) overAt = chips!.Frame;
                if (pc == how || pc == scoring || pc == title)
                {
                    order.Add(pc == title ? "title" : pc == how ? "how" : "scoring");
                    first ??= Overlay(run);
                    if (!Overlay(run).SequenceEqual(first)) changed = true;
                }
                if (pc == read && letters is null && order.Count == 4 && run.U8("attract.phase") != 0)      // the second title
                {
                    highScore = TextRow(run, 23).Trim();
                    letters = run.Ram.Bytes.AsSpan(0x0400 + 128 * 3 + 4, 3).ToArray();     // the first S's top row: "3##"
                }
                return order.Count(o => o == "title") == 3;
            },
            bus: b => chips = new Apple2Chips(b, true, _ => 0, f => f is >= 60 and < 70 || (overAt >= 0 && f >= overAt + 100 && f < overAt + 110)));
        Assert.Equal(["load", "title", "load", "title", "how", "scoring", "title"], order);
        Assert.True(page2Drawn, "the game did not draw over the overlay");
        Assert.False(changed, "the overlay's code or data changed while it was loaded");
        Assert.Equal("HIGH SCORE 123400", highScore);
        Assert.NotNull(letters);
        Assert.True((letters[0] & 0x0F) == 0 && letters[0] >> 4 != 0, $"the corner is ${letters[0]:X2}");
        Assert.True((letters[1] & 0x0F) != 0 && letters[1] >> 4 != 0 && letters[1] == letters[2], $"the blocks are ${letters[1]:X2} and ${letters[2]:X2}");
        Assert.Empty(r.IndexErrors);
    }

    [Fact]
    public void Smashy_smashy_waits_for_its_disk_on_the_apple2()
    {
        // V1 batch 4, step 3: with no overlay on the disk (here: another name until frame 60), the game says so and
        // tries again until it can load it.
        var result = CompileSmashyForTheApple2();
        int load = result.Symbols["title.load"], title = result.Symbols["attract.title"], name = result.Symbols["title.PATH"] + 1;
        Apple2Chips? chips = null;
        int loads = 0;
        bool asked = false, shown = false;
        Run.Of(result, maxCycles: 200L * Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, true), standIns: true,
            until: run =>
            {
                if (run.Cpu.PC == load)
                {
                    loads++;
                    run.Ram.Bytes[name] = (byte)(chips!.Frame < 60 ? 'X' : 'A');
                    // The message's first letter, I: its top row is three pixels, on page 1, which is on show.
                    if (loads == 2) asked = run.Ram.Bytes[HiresLine(20 + 11 * 7) + 12] == 0xBF;
                }
                return shown = run.Cpu.PC == title;
            },
            bus: b => chips = new Apple2Chips(b, true, _ => 0, _ => false));
        Assert.True(loads > 2, $"{loads} tries");
        Assert.True(asked, "no message");
        Assert.True(shown, "the title was not shown");
    }
}
