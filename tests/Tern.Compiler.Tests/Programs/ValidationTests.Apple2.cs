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
            if (run.Cpu.PC == result.Symbols["game.new_game"]) SeedSmashy(run, 0x12);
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
        // Far to the right on a IIe; on a II+, at most one tick's step (1 px) from where it started, 154, for the
        // key's press
        Assert.InRange(r.U16At("actors.x", 0, 6), iie ? 200 : 154, iie ? 320 - 12 : 155);
        if (iie)
        {
            Assert.Equal(250, ticks);       // 60 frames a second, 50 ticks: none lost
        }
        else
        {
            Assert.InRange(ticks, 225, 275);    // a fixed delay: within 10%
        }
    }

    /// <summary>Sets the random numbers' state, in place of the game's seed, which on the Apple II is the time it waited.</summary>
    private static void SeedSmashy(Run run, int seed)
    {
        foreach (var (name, value) in new[] { ("rnd_x", seed), ("rnd_c", 0x34), ("rnd_a", 0x56), ("rnd_b", 0x78) })
            run.Ram.Bytes[run.Address("levelgen." + name)] = (byte)value;
    }

    /// <summary>
    /// Plays smashy smashy, on a IIe with the keyboard (or a joystick) or on a II+ with a joystick: fire, pressed once a second, starts a game from the title and leaves a game
    /// over. Each game has a set seed, and the play script starts again with it and goes on by its ticks of play, not
    /// by the time, its directions as arrow keys (or the joystick's) and its fire as button 0. So the game's logic does the same
    /// whatever the code's speed.
    /// </summary>
    private static Run PlaySmashyOnTheApple2(CompileResult result, int frames, Func<Run, bool> until, bool iie = true, bool stick = false)
    {
        stick |= !iie;
        int newGame = result.Symbols["game.new_game"], over = result.Symbols["game.game_over"], tick = result.Symbols["score.tick"];
        Apple2Chips? chips = null;
        int ticks = -1;             // of play in this game; -1 outside a game
        int games = 0;
        byte Joystick() => ticks < 0 ? (byte)0 : SmashyJoystick(SmashyStart.Sum(r => r.Frames) + ticks);
        return Run.Of(result, maxCycles: (frames + 10) * (long)Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie),
            standIns: true,
            until: run =>
            {
                if (run.Cpu.PC == newGame)
                {
                    ticks = 0;
                    games++;
                    SeedSmashy(run, 0x11 + games);
                }
                if (run.Cpu.PC == tick) ticks++;
                if (run.Cpu.PC == over) ticks = -1;
                return until(run) || chips!.Frame >= frames;
            },
            bus: b => chips = new Apple2Chips(b, iie,
                _ => Joystick() switch
                {
                    _ when stick => 0,
                    var j when (j & Left) != 0 => 0x08,
                    var j when (j & Right) != 0 => 0x15,
                    var j when (j & Down) != 0 => 0x0A,
                    _ => 0,
                },
                f => ticks < 0 ? f % 60 < 8 : (Joystick() & Fire) != 0,
                stick ? _ => (Axis(Left, Right), Axis(0, Down)) : null));
        byte Axis(int low, int high) => (byte)((Joystick() & low) != 0 ? 0 : (Joystick() & high) != 0 ? 255 : 128);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Smashy_smashy_plays_a_scripted_game_on_the_apple2(bool iie)
    {
        // V1 batch 4, step 4: the Apple II known result (question 189): the shared logic's state after 2,000 ticks of
        // play with a set seed and input script. Not the picture, which depends on which ticks are drawn: the test
        // of the sprites checks it, and the AppleWin screenshot. The same on a II+ with the joystick as on a IIe with
        // the keys.
        var result = CompileSmashyForTheApple2();
        const int playTicks = 2000;
        int tick = result.Symbols["score.tick"], ticks = 0;
        var r = PlaySmashyOnTheApple2(result, 9000, run => run.Cpu.PC == tick && ++ticks == playTicks, iie);
        Assert.Equal(!iie, r.U8("input.has_stick") != 0);
        Assert.Equal(playTicks, ticks);
        Assert.Empty(r.IndexErrors);
        string state = $"score {r.U16("score.points"):X4}00, time {r.U16("score.time"):X3}, level {r.U8("score.level")}, "
            + $"treasures left {r.U8("score.treasures_left")}, kills {r.U8("enemies.kills")}, map rebuilds {r.U8("nav.rebuilds")}, "
            + $"the slowest {r.U8("nav.slowest_build")} ticks";
        var actors = Enumerable.Range(0, 6).Select(i => $"{i}: x {r.U16At("actors.x", i, 6)} y {r.U8("actors.y", i)} "
            + $"state {r.U8("actors.state", i)} facing {r.U8("actors.facing", i)} carrying {(i == 0 ? 0 : r.U8("enemies.carrying", i))}");
        Expect(Path.Combine(FindExample("smashy-smashy"), "expected", $"apple2-tick-{playTicks}.txt"),
            $"Smashy smashy on the Apple II after {playTicks} ticks of play in the emulator",
            ("state", [state]),
            ("actors (0 is the player)", actors),
            ("tile map", Rows(r.Ram, r.Address("tilemap.tiles"), 240, 20, 0xFF)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Smashy_smashy_seeds_each_game_from_the_time_of_the_press_on_the_apple2(bool iie)
    {
        // V1 batch 4's review, finding 2: the state at the start of a game, before any test sets it. Presses on the
        // title at 8 times inside one tick (the button goes down at a cycle, not at a frame), and then one 256 reads
        // of the controls later than the first, when the count of the reads is the same again.
        var result = CompileSmashyForTheApple2();
        int read = result.Symbols["input.read"], newGame = result.Symbols["game.new_game"];

        // Fire goes down `after` cycles after the read numbered `reads` starts.
        (string State, byte Reads) Start(int reads, int after)
        {
            Apple2Chips? chips = null;
            int count = 0;
            long press = long.MaxValue;
            string? state = null;
            byte seed = 0;
            Cpu6502? cpu = null;
            Run.Of(result, maxCycles: 900L * Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie), standIns: true,
                until: run =>
                {
                    cpu = run.Cpu;
                    if (run.Cpu.PC == read && ++count == reads) press = run.Cpu.Cycles + after;
                    if (run.Cpu.PC != newGame) return false;
                    state = string.Join("/", new[] { "x", "a", "b", "c" }.Select(n => run.U8("levelgen.rnd_" + n)));
                    seed = run.U8("input.seed");
                    return true;
                },
                bus: b => chips = new Apple2Chips(b, iie, _ => 0, _ => cpu is not null && cpu.Cycles >= press));
            Assert.NotNull(state);
            return (state, seed);
        }

        // The title's wait is the last part of a tick (20,436 cycles on average): the presses are in it, 600 cycles apart.
        var inTick = Enumerable.Range(0, 8).Select(i => Start(40, 12_000 + 600 * i)).ToArray();
        var later = Start(40 + 256, 12_000);
        output.WriteLine($"iie {iie}: {string.Join(", ", inTick.Select(s => s.State))}; 256 reads later: {later.State}");
        Assert.Single(inTick.Select(s => s.Reads).Append(later.Reads).Distinct());      // the count of the reads does not tell them apart
        Assert.Equal(9, inTick.Select(s => s.State).Append(later.State).Distinct().Count());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(9)]
    public void Smashy_smashy_keeps_its_speed_on_a_2plus_with_a_joystick(int level)
    {
        // V1 batch 4's review, finding 1: a II+ estimates the time of each tick, and reading the joystick, which it
        // needs, is part of it. A scripted game from each level: within 4% of 50 ticks a second (20,436 cycles a
        // tick; the best estimates are whole units, and one a tick is 1.6%), and video.spent never wraps around.
        var result = CompileSmashyForTheApple2();
        int tick = result.Symbols["score.tick"], load = result.Symbols["game.load_level"], spentAt = result.Symbols["video.spent"];
        long lastTick = -1, playCycles = 0;
        int playTicks = 0, drawings = 0, render = result.Symbols["sprites.render"], most = 0;
        bool playing = false;
        byte spent = 0;
        var wraps = new List<string>();
        var r = PlaySmashyOnTheApple2(result, 2500, run =>
        {
            int pc = run.Cpu.PC;
            byte now = run.Ram.Bytes[spentAt];
            // The estimates add at most 28 (the logic); anything that small and upwards past 255 is a wrap.
            if (playing && now < spent && (byte)(now - spent) <= 28) wraps.Add($"{spent} to {now}");
            spent = now;
            if (playing) most = Math.Max(most, now);
            if (pc == load)
            {
                run.Ram.Bytes[result.Symbols["score.level"]] = (byte)level;
                playing = false;
            }
            if (pc == render && playing) drawings++;
            if (pc == tick)
            {
                // Not the first tick after READY?, or after a pause, a game over or the title
                if (playing && run.Cpu.Cycles - lastTick < 200_000) (playCycles, playTicks) = (playCycles + run.Cpu.Cycles - lastTick, playTicks + 1);
                (playing, lastTick) = (true, run.Cpu.Cycles);
            }
            return false;
        }, iie: false);
        long cycles = playCycles / Math.Max(playTicks, 1);
        output.WriteLine($"level {level}: {playTicks} ticks of play, {cycles} cycles a tick, {1_022_727.0 / cycles:F1} a second, "
            + $"{drawings} drawings, spent at most {most}");
        Assert.NotEqual(0, r.U8("input.has_stick"));
        Assert.True(playTicks > 900, $"only {playTicks} ticks of play");
        Assert.Empty(wraps);
        Assert.InRange(cycles, 20_436 * 96 / 100, 20_436 * 104 / 100);
        Assert.True(drawings * 3 >= playTicks, $"{drawings} drawings in {playTicks} ticks");
        Assert.Empty(r.IndexErrors);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Smashy_smashy_reads_the_joystick_on_both_sides_of_its_limits_on_the_apple2(bool iie)
    {
        // V1 batch 4's review: the game's own reads of the joystick (on the title, each tick), at each position near
        // the limits, 64 and 192, and at the ends, on one axis, with the other at 0, 128 and 255. So one axis's timer
        // often stops before the other's. A pass of the loop is 3 counts, so a limit is right within 4. The game does
        // not use up, so up's limit is checked only by the look for a joystick at the start, below.
        var result = CompileSmashyForTheApple2();
        int read = result.Symbols["input.read"];
        int[] near = [0, 1, .. Enumerable.Range(52, 25), 128, .. Enumerable.Range(180, 25), 254, 255];
        int[] others = [0, 128, 255];
        var cases = (from other in others from v in near select (X: v, Y: other))
            .Concat(from other in others from v in near select (X: other, Y: v)).ToArray();
        (int X, int Y) at = (128, 128);
        int reads = 0;
        var held = new List<byte>();
        var r = Run.Of(result, maxCycles: 700L * Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie), standIns: true,
            until: run =>
            {
                if (run.Cpu.PC != read) return false;
                if (++reads > 1) held.Add(run.U8("input.held"));
                if (reads <= cases.Length) at = cases[reads - 1];
                return reads > cases.Length;
            },
            bus: b => new Apple2Chips(b, iie, _ => 0, _ => false, _ => ((byte)at.X, (byte)at.Y)));
        Assert.NotEqual(0, r.U8("input.has_stick"));
        Assert.Equal(cases.Length, held.Count);
        var wrong = new List<string>();
        void Check((int X, int Y) c, int v, int bit, bool on, bool off, int got)
        {
            if (on && (got & bit) == 0) wrong.Add($"{c}: ${got:X2}, without ${bit:X2} (at {v})");
            if (off && (got & bit) != 0) wrong.Add($"{c}: ${got:X2}, with ${bit:X2} (at {v})");
        }
        foreach (var (c, got) in cases.Zip(held))
        {
            Check(c, c.X, Left, c.X <= 60, c.X >= 68, got);
            Check(c, c.X, Right, c.X >= 200, c.X <= 188, got);
            Check(c, c.Y, Down, c.Y >= 200, c.Y <= 188, got);
        }
        Assert.Empty(wrong);
        string Limits(Func<(int X, int Y), int> axis, Func<(int X, int Y), int> other, int bit, bool low) =>
            string.Join("/", others.Select(o =>
            {
                var on = cases.Zip(held).Where(p => other(p.First) == o && (p.Second & bit) != 0).Select(p => axis(p.First));
                return low ? on.Max() : on.Min();
            }));
        output.WriteLine($"iie {iie}: left to {Limits(c => c.X, c => c.Y, Left, true)}, right from "
            + $"{Limits(c => c.X, c => c.Y, Right, false)}, down from {Limits(c => c.Y, c => c.X, Down, false)} (the other axis at 0/128/255)");
    }

    [Theory]
    [InlineData(128, 128, true)]
    [InlineData(68, 68, true)]
    [InlineData(188, 188, true)]
    [InlineData(60, 128, false)]
    [InlineData(128, 60, false)]
    [InlineData(200, 128, false)]
    [InlineData(128, 200, false)]
    public void Smashy_smashy_uses_a_joystick_that_starts_near_its_centre_on_the_apple2(int x, int y, bool used)
    {
        // Between the limits on both axes at the start (up's limit too), or it is not there.
        var result = CompileSmashyForTheApple2();
        int read = result.Symbols["input.read"];
        var r = Run.Of(result, maxCycles: 100L * Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, false), standIns: true,
            until: run => run.Cpu.PC == read, bus: b => new Apple2Chips(b, false, _ => 0, _ => false, _ => ((byte)x, (byte)y)));
        Assert.Equal(read, r.Cpu.PC);
        Assert.Equal(used, r.U8("input.has_stick") != 0);
    }

    private const byte LeftKey = 0x08, DownKey = 0x0A, RightKey = 0x15, EscKey = 0x1B, SpaceKey = 0x20, Again = 0x80;
    private const byte EscBit = 0x20;

    /// <summary>Runs the game's own reads of the controls (in play, after READY?) with one of
    /// <see cref="Apple2Chips"/>'s keys for each, and gives held and pressed after each read.</summary>
    private static (byte Held, byte Pressed)[] ReadKeys(CompileResult result, bool iie, byte[] keys)
    {
        int read = result.Symbols["input.read"], reads = 0;
        byte at = 0;
        Apple2Chips? chips = null;
        var got = new List<(byte, byte)>();
        Run.Of(result, maxCycles: 700L * Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie), standIns: true,
            until: run =>
            {
                if (run.Cpu.PC == result.Symbols["game.new_game"]) SeedSmashy(run, 0x12);
                if (run.Cpu.PC != read || chips!.Frame < 400) return false;
                if (++reads > 1) got.Add((run.U8("input.held"), run.U8("input.pressed")));
                if (reads <= keys.Length) at = keys[reads - 1];
                return reads > keys.Length;
            },
            bus: b => chips = new Apple2Chips(b, iie, _ => at, f => f is >= 60 and < 70));
        Assert.Equal(keys.Length, got.Count);
        return [.. got];
    }

    [Fact]
    public void Smashy_smashy_keeps_the_arrow_held_before_the_space_bar_on_the_apple2()
    {
        // The developer's finding: the keyboard gives the last key pressed, so the space bar hid the arrow held and
        // the player jumped straight up. Each step is a key and a number of reads: what is held in all of them, and
        // pressed in the first only.
        var result = CompileSmashyForTheApple2();
        (byte Key, int Reads, byte Held, byte Pressed)[] steps =
        [
            (SpaceKey, 3, Fire, Fire),              // alone: no direction
            (0, 3, 0, 0),
            (RightKey, 3, Right, Right),
            (SpaceKey, 3, Right | Fire, Fire),
            (LeftKey, 3, Left, Left),               // another arrow: the new one, and no fire
            (SpaceKey, 3, Left | Fire, Fire),
            (0, 1, 0, 0),                           // no key is down: nothing is held
            (SpaceKey, 3, Fire, Fire),              // and nothing is kept
            (0, 1, 0, 0),
            (RightKey, 3, Right, Right),
            (DownKey, 3, Down, Down),
            (SpaceKey, 3, Fire, Fire),              // down is not kept (it would end the jump), nor the arrow before it
            (RightKey, 3, Right, Right),
            (EscKey, 3, EscBit, EscBit),
            (SpaceKey, 3, Fire, Fire),              // nor the arrow before another key
            (LeftKey, 3, Left, Left),
            ((byte)'A', 3, 0, 0),
            (SpaceKey, 3, Fire, Fire),
            (0, 1, 0, 0),
        ];
        var got = ReadKeys(result, true, [.. steps.SelectMany(s => Enumerable.Repeat(s.Key, s.Reads))]);
        Assert.Equal(steps.SelectMany(s => Enumerable.Range(0, s.Reads).Select(i => (s.Held, i == 0 ? s.Pressed : (byte)0))), got);
        // A II+ shows a press in one read, and no key held.
        Assert.Equal([(Right, Right), (0, 0), (0, 0), (Fire, Fire), (0, 0)],
            ReadKeys(result, false, [RightKey, RightKey, RightKey, SpaceKey, SpaceKey]));
    }

    [Theory]
    [InlineData(40, true)]
    [InlineData(10, true)]
    [InlineData(9, false)]
    [InlineData(3, false)]
    public void Smashy_smashy_takes_the_space_bar_again_with_another_key_held_on_the_apple2(int after, bool press)
    {
        // With another key down, nothing shows that the space bar was let go, so its next press is told from a
        // repeat by the reads since the last one. With none, the repeats of a held space bar are never presses.
        var result = CompileSmashyForTheApple2();
        foreach (byte other in new byte[] { RightKey, LeftKey, DownKey, EscKey, (byte)'A', 0 })
        {
            byte[] keys = [other, other, .. Enumerable.Repeat(SpaceKey, after), SpaceKey | Again, SpaceKey, SpaceKey];
            int[] expected = press && other != 0 ? [2, 2 + after] : [2];
            Assert.Equal(expected, ReadKeys(result, true, keys).Select((g, i) => (g.Pressed & Fire) != 0 ? i : -1).Where(i => i >= 0));
        }
    }

    [Theory]
    [InlineData(DownKey)]
    [InlineData(EscKey)]
    public void Smashy_smashy_takes_the_space_bar_after_another_key_with_an_arrow_held_on_the_apple2(byte tapped)
    {
        // V1 batch 4's fourth follow-up review: the right arrow stays down, and another key is tapped, then the
        // space bar three times. Only its first press counted. The arrow is not held any more, as nothing shows it.
        byte[] keys = [RightKey, RightKey, tapped, tapped, .. Enumerable.Repeat(SpaceKey, 15),
            SpaceKey | Again, .. Enumerable.Repeat(SpaceKey, 15), SpaceKey | Again, SpaceKey];
        var got = ReadKeys(CompileSmashyForTheApple2(), true, keys);
        Assert.Equal([4, 19, 35], Enumerable.Range(0, got.Length).Where(i => (got[i].Pressed & Fire) != 0));
        Assert.All(got[4..], g => Assert.Equal(Fire, g.Held));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Smashy_smashy_takes_the_space_bar_after_ready_on_the_apple2(bool held)
    {
        // READY? does not read the controls, so another key may be down when play starts with the space bar's code:
        // button 0 starts the game, the space bar goes down over READY?, and again at reads 20 and 40 of play. Or
        // (held) the space bar starts the game and stays down, with repeats: no read of play has a press.
        var result = CompileSmashyForTheApple2();
        int read = result.Symbols["input.read"], newGame = result.Symbols["game.new_game"], reads = 0;
        bool started = false;
        byte key = 0;
        var presses = new List<int>();
        Run.Of(result, maxCycles: 700L * Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, true), standIns: true,
            until: run =>
            {
                if (run.Cpu.PC == newGame) (started, key) = (true, SpaceKey);
                if (!started || run.Cpu.PC != read) return false;
                if (reads > 0 && (run.U8("input.pressed") & Fire) != 0) presses.Add(reads - 1);
                bool again = held ? reads % 7 == 0 : reads is 20 or 40;
                key = again ? (byte)(SpaceKey | Again) : SpaceKey;
                return ++reads == 60;
            },
            bus: b => new Apple2Chips(b, true, f => started ? key : held && f >= 60 ? SpaceKey : (byte)0,
                f => !held && f is >= 60 and < 70));
        Assert.Equal(60, reads);
        Assert.Equal(held ? [] : [0, 20, 40], presses);
    }

    [Fact]
    public void Smashy_smashy_jumps_twice_to_the_right_with_the_arrow_held_on_the_apple2()
    {
        // The same in play: the right arrow stays down, and the space bar is pressed twice, each time after a few
        // ticks on the ground. Nothing shows when it is let go. The level is only its floor, with no enemies, and
        // the player starts near its left edge.
        const byte grounded = 0, rising = 1, dead = 6;
        var result = CompileSmashyForTheApple2();
        int read = result.Symbols["input.read"];
        Apple2Chips? chips = null;
        byte key = RightKey, last = grounded;
        int reads = 0, ground = 0;
        var jumps = new List<(int From, int To)>();
        Run.Of(result, maxCycles: 900L * Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, true), standIns: true,
            until: run =>
            {
                if (run.Cpu.PC == result.Symbols["game.new_game"]) SeedSmashy(run, 0x12);
                if (run.Cpu.PC != read || chips!.Frame < 400) return false;
                if (reads++ == 0)
                {
                    Array.Clear(run.Ram.Bytes, run.Address("tilemap.tiles"), 11 * 20);
                    (run.Ram.Bytes[run.Address("actors.x")], run.Ram.Bytes[run.Address("actors.x") + 6]) = (20, 0);
                    for (int i = 1; i <= 5; i++)
                    {
                        run.Ram.Bytes[run.Address("actors.state") + i] = dead;
                        run.Ram.Bytes[run.Address("enemies.respawn_timer") + i] = 200;
                    }
                }
                byte state = run.U8("actors.state");
                int x = run.U16At("actors.x", 0, 6);
                if (state == rising && last != rising) jumps.Add((x, x));
                if (state == rising) jumps[^1] = (jumps[^1].From, x);
                ground = state == grounded ? ground + 1 : 0;
                last = state;
                if (ground == 5) key = SpaceKey | Again;
                else if (key != RightKey) key = SpaceKey;
                return jumps.Count == 2 && state != rising;
            },
            bus: b => chips = new Apple2Chips(b, true, _ => key, f => f is >= 60 and < 70));
        output.WriteLine(string.Join(", ", jumps));
        Assert.Equal(2, jumps.Count);
        Assert.All(jumps, j => Assert.InRange(j.To - j.From, 50, 60));      // 1.5 px a tick for about 38 ticks
    }

    [Fact]
    public void Smashy_smashy_forgets_the_arrow_over_ready_on_the_apple2()
    {
        // READY? does not read the controls. An arrow held on the title and let go meanwhile does not count when
        // the space bar is down as play starts: its first read has fire only.
        var result = CompileSmashyForTheApple2();
        int read = result.Symbols["input.read"], newGame = result.Symbols["game.new_game"], reads = 0;
        bool started = false;
        byte title = 0;
        var r = Run.Of(result, maxCycles: 700L * Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, true), standIns: true,
            until: run =>
            {
                if (run.Cpu.PC == newGame) (started, title) = (true, run.U8("input.held"));
                return started && run.Cpu.PC == read && ++reads == 2;
            },
            bus: b => new Apple2Chips(b, true, _ => started ? SpaceKey : RightKey, f => f is >= 60 and < 70));
        Assert.Equal(2, reads);
        Assert.Equal(Right | Fire, title);
        Assert.Equal(Fire, r.U8("input.held"));
    }

    [Fact]
    public void Smashy_smashy_makes_each_burst_of_noise_different_on_the_apple2()
    {
        // V1 batch 4's review: the noise of a cracked tile, in a burst on each of 8 ticks, gave the same clicks on
        // every tick. Here the ROM page it reads has set random bytes, and no two bursts have the same times between
        // their clicks. Nothing here hears it.
        var result = CompileSmashyForTheApple2();
        int tick = result.Symbols["score.tick"], step = result.Symbols["sound.step"];
        Apple2Chips? chips = null;
        var starts = new List<int>();   // the clicks made before each burst, and after the last
        int ticks = 0;
        Run.Of(result, maxCycles: 700L * Apple2Chips.FrameCycles, standIns: true,
            setup: ram =>
            {
                Apple2Chips.Rom(ram, true);
                var random = new Random(1);
                for (int i = 0; i < 256; i++) ram.Bytes[0xF900 + i] = (byte)random.Next(256);
            },
            until: run =>
            {
                if (run.Cpu.PC == tick && ++ticks == 5) run.Ram.Bytes[result.Symbols["sound.request"]] = 1 + 1;   // DAMAGE
                if (run.Cpu.PC == step && ticks >= 5) starts.Add(chips!.Clicks.Count);
                return starts.Count == 9;
            },
            bus: b => chips = new Apple2Chips(b, true, _ => 0, f => f is >= 60 and < 70));
        Assert.Equal(9, starts.Count);
        var spacings = Enumerable.Range(0, 8).Select(i =>
        {
            var clicks = chips!.Clicks.GetRange(starts[i], starts[i + 1] - starts[i]);
            return string.Join(" ", clicks.Zip(clicks.Skip(1), (a, b) => b - a));
        }).ToArray();
        output.WriteLine(string.Join("; ", spacings));
        Assert.All(spacings, s => Assert.Contains(" ", s));     // at least three clicks
        Assert.Equal(8, spacings.Distinct().Count());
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

    [Theory]
    [InlineData(1, false)]
    [InlineData(5, true)]
    public void Smashy_smashy_draws_its_sprites_on_the_apple2(int level, bool stick)
    {
        // V1 batch 4, step 2: a scripted game on a IIe. On every tick of play, both pages hold the map's tiles
        // everywhere but in the boxes of the objects drawn there (nothing is left behind, and a changed tile reaches
        // both), and the player, drawn last, is there pixel for pixel on the page on show (its frame shifted and
        // masked here in C#). The longest time between two polls is less than the
        // vertical blank, so none is missed: on level 1 with the keys, and on level 5, where more enemies decide, with
        // the joystick, whose read is long. There some ticks are dropped when three are already owed, so it runs a little slow
        // (gaps.md).
        var result = CompileSmashyForTheApple2();
        int read = result.Symbols["input.read"], render = result.Symbols["sprites.render"], tick = result.Symbols["score.tick"];
        int poll = result.Symbols["video.poll"], load = result.Symbols["game.load_level"];
        long lastTick = -1, playCycles = 0, lastPoll = 0, longestGap = 0;
        int playTicks = 0, renders = 0, players = 0, shifts = 0;
        bool drawn = false, playing = false;
        var wrong = new List<string>();
        var r = PlaySmashyOnTheApple2(result, 2500, run =>
        {
            long now = run.Cpu.Cycles;
            int pc = run.Cpu.PC;
            if (pc == load) run.Ram.Bytes[result.Symbols["score.level"]] = (byte)level;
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
        }, stick: stick);
        output.WriteLine($"level {level}, joystick {stick}: {playTicks} ticks of play, {playCycles / Math.Max(playTicks, 1)} cycles a tick, {renders} drawings, "
            + $"the longest time between polls {longestGap} cycles");
        Assert.Empty(wrong);
        Assert.Empty(r.IndexErrors);
        Assert.True(playTicks > 900, $"only {playTicks} ticks of play");
        Assert.True(players > 300, $"the player was drawn only {players} times");
        Assert.Equal(0b1111111, shifts);                        // each of the 7 shifts was drawn
        // 50 ticks in 60 frames: 20,436. With the joystick, ticks are dropped when three are owed: within 4%, as on a II+.
        Assert.InRange(playCycles / playTicks, stick ? 20_436 * 96 / 100 : 20_250, stick ? 20_436 * 104 / 100 : 20_650);
        // Other games have longer gaps than this script, so the limit is 4,000, not the blank's 4,550 cycles.
        Assert.True(longestGap < 4000, $"no poll for {longestGap} cycles: the vertical blank (4,550) can be missed in another game");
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
        var r = PlaySmashyOnTheApple2(result, 2500, run =>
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

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void Smashy_smashy_shows_its_title_and_pages_for_their_time_on_the_apple2(bool iie, bool stick)
    {
        // 500 ticks of the title and 500 of HOW TO PLAY, then 600 of SCORING, at 50 a second. A II+ estimates how long
        // a tick took, and these take less than a tick of play: within 10%.
        var result = CompileSmashyForTheApple2();
        int title = result.Symbols["attract.title"], how = result.Symbols["attract.how_to_play"], scoring = result.Symbols["attract.scoring"];
        var starts = new List<long>();
        Run.Of(result, maxCycles: 2600L * Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie), standIns: true,
            until: run =>
            {
                if (run.Cpu.PC == title || run.Cpu.PC == how || run.Cpu.PC == scoring) starts.Add(run.Cpu.Cycles);
                return starts.Count == 4;
            },
            bus: b => new Apple2Chips(b, iie, _ => 0, _ => false, stick ? _ => (128, 128) : null));
        var ticks = starts.Zip(starts.Skip(1), (a, b) => (b - a) / 20_436.0).ToArray();
        output.WriteLine($"iie {iie}, joystick {stick}: {string.Join(", ", ticks.Select(t => t.ToString("F0")))} ticks' time");
        Assert.Equal(3, ticks.Length);
        foreach (var (took, expected) in ticks.Zip(new[] { 500, 500, 600 })) Assert.InRange(took, expected * 0.9, expected * 1.1);
    }

    [FactWhen("TERN_REAL", "it runs smashy smashy in AppleWin and compares the screenshot")]
    public void Smashy_smashy_shows_its_scoring_page_in_applewin()
    {
        // An enhanced IIe, with no input: the title (10 s), HOW TO PLAY (10 s), then SCORING for 12 s, all from the
        // overlay that ProDOS loads. AppleWin's speed varies (82% of real speed as a rule here, 12 or 13% in some runs:
        // gaps.md), so this waits for the page, not for a time: a shot every 3 s until one matches, which also
        // passes over a bad capture. At 12% SCORING starts after about 3 minutes; a run with no match in 5 fails.
        // TERN_UPDATE_VALIDATION=1 writes the 31 s shot, which must be looked at: in a slow run it is another page.
        string dir = FindExample("smashy-smashy"), tools = Path.Combine(FindRepositoryFolder("tests"), "tools");
        var result = CompileSmashyForTheApple2();
        string work = Directory.CreateTempSubdirectory("tern-real-").FullName;
        string system = Path.Combine(work, "smashy.system"), disk = Path.Combine(work, "smashy.po");
        File.WriteAllBytes(system, result.File);
        var overlay = Assert.Single(result.Overlays);
        string bin = Path.Combine(work, overlay.Name + ".bin");
        File.WriteAllBytes(bin, overlay.File);
        RunScript(Path.Combine(tools, "apple2-disk.ps1"), system, disk, $"{bin}@{overlay.LoadAddress:X4}");
        string expected = Path.Combine(dir, "expected", "applewin-iie-scoring.png");
        string shots = Path.Combine(work, "applewin"), script = Path.Combine(tools, "applewin-shot.ps1");
        if (Environment.GetEnvironmentVariable("TERN_UPDATE_VALIDATION") == "1")
        {
            RunScript(script, disk, shots + ".png", "31", "-model", "apple2ee");
            ExpectScreenshot(shots + ".png", expected);
            Directory.Delete(work, recursive: true);
            return;
        }
        Assert.True(File.Exists(expected), $"{expected} is missing: run the tests with TERN_UPDATE_VALIDATION=1 to write it, and look at it");
        double closest = 1;
        int? matched = null;
        int[] seconds = [.. Enumerable.Range(1, 100).Select(i => 3 * i)];
        void Compare(string line)
        {
            if (matched is not null || !line.StartsWith("saved ")) return;
            string shot = line["saved ".Length..];
            double difference = Png.Difference(shot, expected);
            closest = Math.Min(closest, difference);
            if (difference > ScreenshotTolerance) return;
            matched = int.Parse(Path.GetFileNameWithoutExtension(shot).Split('-')[^1]);
            File.WriteAllText(shots + ".stop", "");
        }
        RunScript(script, TimeSpan.FromSeconds(seconds[^1] + 60), Compare,
            disk, shots + ".png", string.Join(",", seconds), "-model", "apple2ee");
        Assert.True(matched is not null, $"no shot in {seconds[^1]} s matched {expected}: the closest differs in {closest:P2} of its "
            + $"pixels (at most {ScreenshotTolerance:P0} may). If the shots in {work} end before SCORING, AppleWin ran too slowly");
        output.WriteLine($"SCORING matched at {matched} s, {closest:P2} of the pixels different");
        Directory.Delete(work, recursive: true);   // kept when the check fails, to look at
    }

    [FactWhen("TERN_REAL", "it runs a PowerShell script, as only the emulator checks do")]
    public void RunScript_gives_the_error_in_reading_a_line_and_not_the_time_limit()
    {
        // V1 batch 4's review: far more lines than an output pipe holds, with an error at the second, then a wait. Before,
        // nothing read the rest, and the test failed with "did not stop".
        string script = Path.Combine(Path.GetTempPath(), $"tern-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(script, "1..20000 | ForEach-Object { \"line $_ of the output\" }; Start-Sleep 60");
        try
        {
            int lines = 0;
            var e = Assert.Throws<InvalidDataException>(() => RunScript(script, TimeSpan.FromSeconds(30),
                _ => { if (++lines == 2) throw new InvalidDataException("a bad shot"); }));
            Assert.Equal("a bad shot", e.Message);
            Assert.Equal(2, lines);
        }
        finally
        {
            File.Delete(script);
        }
    }

    private static void RunScript(string script, params string[] arguments) =>
        RunScript(script, TimeSpan.FromMinutes(2), _ => { }, arguments);

    /// <summary>Runs a script, at most for a time, and gives each line it prints to <paramref name="line"/>. An error
    /// in <paramref name="line"/> stops the script and is the error thrown.</summary>
    private static void RunScript(string script, TimeSpan limit, Action<string> line, params string[] arguments)
    {
        var start = new System.Diagnostics.ProcessStartInfo("pwsh") { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (string a in new[] { "-NoProfile", "-File", script }.Concat(arguments)) start.ArgumentList.Add(a);
        using var run = System.Diagnostics.Process.Start(start)!;
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? error = null;
        var reading = Task.Run(() =>
        {
            try
            {
                while (run.StandardOutput.ReadLine() is { } text) line(text);
            }
            catch (Exception e)
            {
                error = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e);
                run.Kill(entireProcessTree: true);      // nothing reads its output now: it could wait forever to write more
            }
        });
        if (!run.WaitForExit(limit))
        {
            run.Kill(entireProcessTree: true);
            Assert.Fail($"{Path.GetFileName(script)} did not stop within {limit.TotalMinutes:0.#} minutes");
        }
        reading.Wait();
        error?.Throw();
        Assert.True(run.ExitCode == 0, $"{Path.GetFileName(script)} failed with exit code {run.ExitCode}");
    }
}
