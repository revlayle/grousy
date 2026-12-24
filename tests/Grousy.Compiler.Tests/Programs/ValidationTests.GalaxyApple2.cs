using Grousy.Compiler;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Roadmap V1, Galaxy Stars on the Apple II: the shared logic in <c>validation/all/galaxy-stars/src/</c> with the
/// Apple II front end in <c>src/apple2/</c>, run with <see cref="Apple2Chips"/>.
/// </summary>
public partial class ValidationTests
{
    public sealed class GalaxyApple2(Xunit.Abstractions.ITestOutputHelper output)
    {
        private static CompileResult CompileGalaxyStarsForTheApple2()
        {
            // Its own main file, which has the memory block (src/apple2/main.grousy).
            string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "apple2", "main.grousy");
            return GrousyCompiler.Compile(File.ReadAllText(path), TestTarget.Program(path, Targets.Apple2));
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

        [Fact]
        public void Galaxy_stars_stick_loop_stays_in_a_page()
        {
            // Decision 2026-12-12 (question 230): input.STICK_LOOP is read from the listing, so the loop's branches
            // must not cross a page.
            CheckStickLoopStaysInAPage(CompileGalaxyStarsForTheApple2());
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

        [Fact]
        public void Galaxy_stars_draws_the_player_white_on_the_apple2()
        {
            // The developer's choice: the player is white (video.PLAYER_COLOR, the C64's white), apart from the orange
            // hostiles. On HOW TO PLAY, after 100 frames, the player's object and a hostile's.
            var result = CompileGalaxyStarsForTheApple2();
            Apple2Chips? chips = null;
            int howAt = result.Symbols["pages.how_to_play"];
            long from = -1;
            var r = Run.Of(result, maxCycles: 4000 * (long)Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie: true),
                standIns: true, until: run =>
                {
                    if (from < 0 && run.Cpu.PC == howAt) from = chips!.Frame;
                    return from >= 0 && chips!.Frame >= from + 100;
                },
                bus: b => chips = new Apple2Chips(b, iie: true, _ => 0, _ => false));
            Assert.True(from >= 0, "HOW TO PLAY was not reached");
            const int white = 4, orange = 3;           // video.WHITE, video.ORANGE
            Assert.NotEqual(0, r.U8("sprites.on", 0));
            Assert.Equal(white, r.U8("sprites.tint", 0));
            Assert.Equal(orange, r.U8("sprites.tint", 1));
        }

        private static string NameIn(CompileResult result, int address) =>
            result.Symbols.Where(s => s.Value <= address && !s.Key.Contains("._")).OrderByDescending(s => s.Value).Select(s => s.Key).FirstOrDefault() ?? "?";

        private static (string, IEnumerable<string>)[] GalaxyApple2State(Run r) =>
        [
            ("state", [$"score {r.U8("score.points", 2):X2}{r.U8("score.points", 1):X2}{r.U8("score.points"):X2}00, "
                + $"time {r.U8("score.time"):X2}, galaxy {r.U8("score.galaxy")}, lives {r.U8("score.lives")}, "
                + $"stars left {r.U8("stars.left")}, demo {r.U8("demo.on")}"]),
            ("sprites (shadows)", [string.Join(", ", Enumerable.Range(0, 8).Select(n => r.U8("sprites.on", n) == 0 ? $"{n}: off"
                : $"{n}: col {r.U8("sprites.col", n)} shift {r.U8("sprites.shift", n)} y {r.U8("sprites.y", n)} "
                    + $"frame {r.U8("sprites.frame", n)} tint {r.U8("sprites.tint", n)}"))]),
            ("HUD (video.hud_shown, glyphs)", Rows(r.Ram, r.Address("video.hud_shown"), 40, 40, 0xFF)),
            ("tiles (video.look: star shapes 0-9, explosions 10-36, FF empty)", Rows(r.Ram, r.Address("video.look"), 240, 20, 0xFF)),
            ("tiles (video.tint)", Rows(r.Ram, r.Address("video.tint"), 240, 20, 0xFF)),
        ];

        [FactWhen("GROUSY_REAL", "it runs Galaxy Stars in AppleWin and compares the screenshot")]
        public void Galaxy_stars_shows_its_scoring_page_in_applewin()
        {
            // An enhanced IIe, with no input: the title (its logo built, then 8 s), HOW TO PLAY (10 s), then SCORING for
            // 12 s. As smashy smashy's check, a shot every 3 s until one matches, since AppleWin's speed varies.
            // GROUSY_UPDATE_VALIDATION=1 writes the 36 s shot, which must be looked at.
            string dir = FindValidation("all", "galaxy-stars");
            var result = CompileGalaxyStarsForTheApple2();
            string work = Directory.CreateTempSubdirectory("grousy-real-").FullName;
            string system = Path.Combine(work, "galaxy.system"), disk = Path.Combine(work, "galaxy.po");
            File.WriteAllBytes(system, result.File);
            RunScript(EmulatorSkillTests.Script("apple2-disk.ps1"), system, disk);
            string expected = Path.Combine(dir, "expected", "applewin-iie-scoring.png");
            ExpectAppleWinScreenshot(output, disk, Path.Combine(work, "applewin"), expected, updateSeconds: 36, shotCount: 100,
                hint: $". If the shots in {work} end before SCORING, AppleWin ran too slowly");
            Directory.Delete(work, recursive: true);   // kept when the check fails, to look at
        }

        public sealed class Play(Xunit.Abstractions.ITestOutputHelper output)
        {
            [Theory]
            [InlineData(true)]
            [InlineData(false)]
            public void Galaxy_stars_plays_a_scripted_game_on_the_apple2(bool iie)
            {
                // Step 2: fire on the title, then each direction of the joystick for 40 frames, without and with fire (a
                // boost hurls hostiles off the playfield, so objects reach its edges); the emulator's index check fails the
                // run on a bad index. The game is played (its galaxy is set and its time runs). Fire is held for 12 frames:
                // while the logo builds, the title reads the controls only every 7 to 9 frames (gaps.md, "The ticks"). The
                // script goes by frames, so a change in the code's timing plays another game: the time is checked to have run
                // in a game at some frame, not at the last one, which may be a new game's first after a game over.
                var result = CompileGalaxyStarsForTheApple2();
                const int frames = 3000;
                byte[] play = [1, 1 | 16, 8, 8 | 16, 2, 2 | 16, 4, 4 | 16];        // up, right, down, left (the C64's bits)
                byte Joystick(long f) => f < 100 ? (byte)0 : f < 112 ? (byte)16 : play[f / 40 % play.Length];
                byte Axis(long f, int low, int high) => (byte)((Joystick(f) & low) != 0 ? 0 : (Joystick(f) & high) != 0 ? 255 : 128);
                Apple2Chips? chips = null;
                bool timeRan = false;
                var r = Run.Of(result, maxCycles: (frames + 10) * (long)Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie),
                    standIns: true, until: run => { timeRan |= run.U8("demo.on") == 0 && run.U8("score.time") is not (0x60 or 0); return chips!.Frame >= frames; },
                    bus: b => chips = new Apple2Chips(b, iie, _ => 0, f => (Joystick(f) & 16) != 0, f => (Axis(f, 4, 8), Axis(f, 1, 2))));
                output.WriteLine(string.Join(" ", GalaxyApple2State(r)[0].Item2));
                Assert.Empty(r.IndexErrors);
                Assert.True(r.U8("input.has_stick") != 0);
                Assert.Equal(0, r.U8("demo.on"));
                Assert.InRange(r.U8("score.galaxy"), 1, 99);
                Assert.True(timeRan);
            }

            [Theory]
            [InlineData(262)]
            [InlineData(312)]
            public void Galaxy_stars_keeps_its_ticks_in_play_on_the_apple2(int lines)
            {
                // Step 3: in the scripted game of the test above (with fire held 4 frames, not 12), a IIe at 60 Hz loses at
                // most 1% of its ticks over 1,000 frames of play (poll() sees nearly every vertical blank): 50 ticks a second. Reports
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
                // (explosions over the sprites) can owe more than MAX_OWED: about 1% are lost on average, and up to 5% in one
                // game. (Over 50 scripts, each direction held for 20 to 71 frames: 950 to 1,000 ticks, 990 on average, before
                // V2 fixes 3, and 960 to 1,000, 994, with it.)
                // How many depends on the game, which follows its timing: 0 lost until V2 fixes 1, whose faster code led to a
                // game with more sprites on show (18,620 cycles to draw them on average, not 16,497), and 5 lost; and 8 lost since V2 fixes 4a, whose shorter
                // startup code moved the program. (Over the same 50 scripts at 60 Hz: 828 to 833 ticks, 831.5 on average, before it, and 825 to
                // 833, 831.3, with it.)
                if (lines == 262)
                    Assert.InRange(ticks, frames * 5 / 6 * 99 / 100, frames * 5 / 6);
                else
                    Assert.InRange(ticks, frames * 95 / 100, frames);
            }

            [Fact]
            public void Galaxy_stars_draws_galaxy_clear_over_the_sprites_on_the_apple2()
            {
                // The developer's choice: on the Apple II the game's messages are in front of the sprites, which would
                // otherwise put back the tiles over them. In the demo's first GALAXY CLEAR (char rows 10 and 12), an object
                // is moved over the text every frame for 60 frames (between byte columns 15 and 17, lines 83-100); then the
                // page on show still has the text's bytes as drawn when the message appeared.
                var result = CompileGalaxyStarsForTheApple2();
                Apple2Chips? chips = null;
                int clearAt = result.Symbols["game.galaxy_clear"];
                int on = result.Symbols["sprites.on"], col = result.Symbols["sprites.col"], shift = result.Symbols["sprites.shift"],
                    y = result.Symbols["sprites.y"], frame = result.Symbols["sprites.frame"], tint = result.Symbols["sprites.tint"],
                    changed = result.Symbols["sprites.changed"];
                static int Line(int l) => 0x2000 + 1024 * (l % 8) + 128 * (l / 8 % 8) + 40 * (l / 64);
                // GALAXY CLEAR at row 10, columns 14-25; TIME BONUS at row 12, columns 12-21
                var cells = new List<int>();
                foreach (var (row, c0, c1) in new[] { (10, 14, 25), (12, 12, 21) })
                    for (int l = 20 + 7 * (row - 1); l < 27 + 7 * (row - 1); l++)
                        for (int c = c0; c <= c1; c++) cells.Add(Line(l) + c);
                long from = -1, poked = -1;
                byte[]? before = null;
                var r = Run.Of(result, maxCycles: 9000 * (long)Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie: true),
                    standIns: true, until: run =>
                    {
                        long f = chips!.Frame;
                        if (from < 0 && run.Cpu.PC == clearAt) from = f;
                        if (from < 0 || f < from + 5) return false;
                        var ram = run.Ram.Bytes;
                        before ??= [.. cells.Select(a => ram[a])];             // the text as drawn, on page 1
                        if (f != poked)
                        {
                            poked = f;
                            ram[on] = 1; ram[col] = (byte)(15 + (f & 1) * 2); ram[shift] = 0; ram[y] = 72;
                            ram[frame] = 0; ram[tint] = 4; ram[changed] = 1;
                        }
                        return f >= from + 65;
                    },
                    bus: b => chips = new Apple2Chips(b, iie: true, _ => 0, _ => false));
                Assert.True(before is not null, "the demo did not reach GALAXY CLEAR");
                int shown = r.U16("video.back") == 0x2000 ? 0 : 0x2000;     // page 1, or page 2 ($2000 on)
                var wrong = cells.Where((a, i) => r.Ram.Bytes[a + shown] != before![i]).Select(a => $"${a + shown:X4}").ToList();
                Assert.True(wrong.Count == 0, $"{wrong.Count} bytes of the text changed: {string.Join(" ", wrong.Take(10))}");
            }
        }
    }
}
