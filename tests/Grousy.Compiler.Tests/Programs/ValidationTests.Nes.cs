using Grousy.Compiler;
using Grousy.Cpu;

namespace Grousy.Compiler.Tests;

/// <summary>Smashy smashy on the NES (V1 batch 5), run with <see cref="NesChips"/>.</summary>
public partial class ValidationTests
{
    private static NesChips.Timing NesTiming(string name) =>
        name switch { "ntsc" => NesChips.Ntsc, "pal" => NesChips.Pal, _ => NesChips.Dendy };

    // The pad's bits, as nes.pad() returns them.
    private const byte PadA = 0x80, PadB = 0x40, PadStart = 0x10, PadUp = 8, PadDown = 4, PadLeft = 2, PadRight = 1;

    /// <summary>The writes to the PPU came in vblank, and the scroll was set there and, with the HUD's split, once more
    /// in the empty lines under the HUD: after line 22 (24 in a shake), its last, and before line 32, the playfield's first.</summary>
    private static void CheckNesTiming(NesChips chips, NesChips.Timing timing)
    {
        Assert.Empty(chips.Late);
        Assert.InRange(chips.LastWrite, 1, timing.VblankCycles);
        foreach (var frame in chips.Scrolls.Where(s => s.Frame > 10 && s.Frame < chips.Frame).GroupBy(s => s.Frame))
        {
            var scrolls = frame.ToArray();
            Assert.InRange(scrolls[0].Line, -timing.VblankLines - 1, -2);
            Assert.InRange(scrolls.Length, 1, 2);
            if (scrolls.Length == 1) continue;
            Assert.Equal((0, 0), (scrolls[0].Nametable, scrolls[0].X));
            Assert.InRange(scrolls[1].Line, 23 + (240 - scrolls[0].Y) % 240, 31);
        }
    }

    public sealed class SmashyNes(Xunit.Abstractions.ITestOutputHelper output)
    {
        /// <summary>Compiled once for all its tests: its tables are worked out at compile time, which takes about a second.</summary>
        private static readonly Lazy<CompileResult> SmashyForTheNes = new(() =>
        {
            // Its own main file, which has the memory block (src/nes/main.grousy).
            string path = Path.Combine(FindExample("smashy-smashy"), "src", "nes", "main.grousy");
            return GrousyCompiler.Compile(File.ReadAllText(path), new() { Platform = Platform.ByName("nes")!, SourcePath = path });
        });

        private static CompileResult CompileSmashyForTheNes() => SmashyForTheNes.Value;

        private static byte PadOf(byte joystick) => (byte)(((joystick & Fire) != 0 ? PadA : 0) | ((joystick & Down) != 0 ? PadDown : 0)
            | ((joystick & Left) != 0 ? PadLeft : 0) | ((joystick & Right) != 0 ? PadRight : 0));

        /// <summary>Runs smashy smashy on the NES with the buttons of pad 1 in each frame, until it returns true or for the number of frames.</summary>
        private static (Run Run, NesChips Chips) RunSmashyOnTheNes(CompileResult result, int frames, NesChips.Timing timing,
            Func<long, byte> pad, Func<Run, NesChips, bool> until)
        {
            NesChips? chips = null;
            var r = Run.Of(result, maxCycles: (long)((frames + 10) * timing.FrameCycles),
                until: run => until(run, chips!) || chips!.Frame >= frames,
                buttons: (_, n) => n == 1 ? pad(chips!.Frame) : (byte)0,
                bus: b => chips = new NesChips(b, timing));
            return (r, chips!);
        }

        /// <summary>
        /// Plays smashy smashy as <see cref="PlaySmashyOnTheApple2"/> does, with the same seeds and script: Start and A,
        /// pressed once a second, start a game from the title and leave a game over. Each game has a set seed, and the play
        /// script goes on by the game's ticks of play.
        /// </summary>
        private static (Run Run, NesChips Chips) PlaySmashyOnTheNes(CompileResult result, int frames, NesChips.Timing timing, Func<Run, NesChips, bool> until)
        {
            int newGame = result.Symbols["game.new_game"], over = result.Symbols["game.game_over"], tick = result.Symbols["score.tick"];
            int ticks = -1, games = 0;      // ticks of play in this game; -1 outside a game
            return RunSmashyOnTheNes(result, frames, timing,
                f => ticks < 0 ? (byte)(f % 60 < 8 ? PadStart | PadA : 0) : PadOf(SmashyJoystick(SmashyStart.Sum(s => s.Frames) + ticks)),
                (run, chips) =>
                {
                    if (run.Cpu.PC == newGame)
                    {
                        ticks = 0;
                        games++;
                        SeedSmashy(run, 0x11 + games);
                    }
                    if (run.Cpu.PC == tick) ticks++;
                    if (run.Cpu.PC == over) ticks = -1;
                    return until(run, chips);
                });
        }

        [Fact]
        public void Smashy_smashy_builds_for_the_nes()
        {
            // V1 batch 5: the shared logic with the NES front end builds with no warning, as 32 KB for MMC1 (mapper 1,
            // vertical mirroring, CHR RAM).
            var result = CompileSmashyForTheNes();
            Assert.Empty(result.Warnings);
            Assert.Equal(16 + 32768, result.File.Length);
            Assert.Equal((2, 0, 0x11), (result.File[4], result.File[5], result.File[6]));
        }

        [Theory]
        [InlineData("ntsc", 250)]
        [InlineData("pal", 300)]
        [InlineData("dendy", 300)]
        public void Smashy_smashy_counts_50_ticks_a_second_on_the_nes(string machine, int expected)
        {
            // Start on the title starts a game, READY? ends, and in 300 frames of play (5 seconds at 60 Hz, 6 at 50 Hz),
            // with no input, no tick is lost: every sixth frame has none at 60 Hz (question 190's rule).
            var result = CompileSmashyForTheNes();
            int tick = result.Symbols["score.tick"], newGame = result.Symbols["game.new_game"], ticks = 0;
            var (r, chips) = RunSmashyOnTheNes(result, 700, NesTiming(machine), f => f is >= 60 and < 66 ? PadStart : (byte)0, (run, c) =>
            {
                if (run.Cpu.PC == newGame) SeedSmashy(run, 0x12);
                if (run.Cpu.PC == tick && c.Frame >= 400) ticks++;
                return false;
            });
            Assert.Equal(machine == "ntsc", r.U8("video.ntsc") != 0);
            Assert.InRange(ticks, expected - 1, expected + 1);
            CheckNesTiming(chips, NesTiming(machine));
        }

        [Theory]
        [InlineData("ntsc")]
        [InlineData("pal")]
        [InlineData("dendy")]
        public void Smashy_smashy_plays_a_scripted_game_on_the_nes(string machine)
        {
            // The NES's known result (question 189): the shared logic's state after 2,000 ticks of play with a set seed
            // and input script, the same at 60 and 50 Hz, with every write to the PPU in time.
            var result = CompileSmashyForTheNes();
            const int playTicks = 2000;
            int tick = result.Symbols["score.tick"], ticks = 0;
            var (r, chips) = PlaySmashyOnTheNes(result, 6000, NesTiming(machine), (run, _) => run.Cpu.PC == tick && ++ticks == playTicks);
            output.WriteLine($"{machine}: {chips.Frame} frames, the last write {chips.LastWrite:0} cycles into a vblank");
            Assert.Equal(playTicks, ticks);
            Assert.Empty(r.IndexErrors);
            CheckNesTiming(chips, NesTiming(machine));
            Expect(Path.Combine(FindExample("smashy-smashy"), "expected", $"nes-tick-{playTicks}.txt"),
                $"Smashy smashy on the NES after {playTicks} ticks of play in the emulator", SmashyState(r));
        }

        /// <summary>The PPU's tiles and palettes that do not match the map, once the queue is empty: each cell's four tiles
        /// (white ones for the fast-fall target) and its bits of the attributes.</summary>
        private static List<string> WrongNesBackground(Run run)
        {
            var nes = run.Nes!;
            var wrong = new List<string>();
            int target = run.U8("player.target_idx");
            for (int cell = 0; cell < 240; cell++)
            {
                int col = cell % 20, row = cell / 20, value = run.U8("tilemap.tiles", cell);
                int table = 0x2000 + col / 16 * 0x400, x = col % 16 * 2, y = 4 + row * 2;
                int first = 64 + 4 * (value < 4 ? value : value - 12);
                if (cell == target) first = 140 + 4 * (value - 1);
                byte[] shown = [.. new[] { 0, 1, 32, 33 }.Select(i => nes.Ppu[nes.Map(table + y * 32 + x + i)])];
                int palette = nes.Ppu[nes.Map(table + 0x3C0 + y / 4 * 8 + x / 4)] >> ((y / 2 % 2 * 2 + x / 2 % 2) * 2) & 3;
                // Bricks and empty cells, the floor, then the treasures by type: green, cyan, purple, red, yellow
                int expected = value switch { < 3 => 0, 3 => 1, _ => new[] { 2, 2, 3, 0, 3 }[(value - 16) % 5] };
                if (!shown.SequenceEqual(Enumerable.Range(first, 4).Select(i => (byte)i)) || palette != expected)
                    wrong.Add($"cell {col}, {row} (tile {value}): {string.Join(" ", shown)} in palette {palette}, not {first}-{first + 3} in {expected}");
            }
            return wrong;
        }

        /// <summary>What is wrong with the sprite buffer after <c>sprites.render()</c>: the marker over the HUD's e, then
        /// the player's sprites, then the others', each at its place from the camera, and no more.</summary>
        private static List<string> WrongNesSprites(Run run)
        {
            int dy = run.U8("sprites.dy"), player = run.U16At("actors.x", 0, 6);
            int left = Math.Clamp(player + 6 - 128, -8, 72);      // the playfield's x at the screen's left edge
            var expected = new List<(int Y, int Tile, int Attributes, int X)>();
            for (int n = 0; n < 8; n++)
            {
                if (run.U8("sprites.on", n) == 0) continue;
                int x = (short)run.U16At("sprites.x", n, 8) - left, y = run.U8("sprites.y", n) + 31 + dy, palette = run.U8("sprites.palette", n);
                if (n < 6)
                {
                    Assert.Equal(((short)run.U16At("actors.x", n, 6) - 2 - left, run.U8("actors.y", n) + 31 + dy), (x, y));
                    for (int half = 0; half < 2; half++)
                        if (x + 8 * half is >= 0 and < 256) expected.Add((y, (run.U8("sprites.pair", n) + half) * 2 + 1, palette, x + 8 * half));
                }
                else
                {
                    for (int k = 0; k < 4; k++)
                        if (x + 6 * k is >= 0 and < 256 && run.U8("sprites.digit", (n - 6) * 4 + k) is > 0 and var pair)
                            expected.Add((y, pair * 2 + 1, palette, x + 6 * k));
                }
            }
            var shown = Enumerable.Range(0, 64).Select(i => (Y: (int)run.U8("nes.oam", i * 4), Tile: (int)run.U8("nes.oam", i * 4 + 1),
                Attributes: (int)run.U8("nes.oam", i * 4 + 2), X: (int)run.U8("nes.oam", i * 4 + 3))).ToArray();
            var wrong = new List<string>();
            if (shown[0] != (2 * 8 - 1 + dy, 66 * 2 + 1, 0x20, 5 * 8)) wrong.Add($"the marker: {shown[0]}");
            var rest = shown[1..].Where(s => s.Y < 239).ToArray();
            if (!rest.Order().SequenceEqual(expected.Order()))
                wrong.Add($"shown {string.Join(" ", rest)}, not {string.Join(" ", expected)} (camera {left})");
            int players = run.U8("sprites.on") == 0 ? 0 : 2;
            if (!shown[1..(1 + players)].SequenceEqual(expected[..players])) wrong.Add("the player is not first");
            return wrong;
        }

        [Theory]
        [InlineData("ntsc")]
        [InlineData("pal")]
        public void Smashy_smashy_draws_the_map_and_its_sprites_on_the_nes(string machine)
        {
            // In 1,500 ticks of play, whenever no cell waits to be sent, the PPU's tiles and palettes are the map's. After
            // each render(), the sprites are the objects', seen from the camera. The player gets to both ends of it.
            var result = CompileSmashyForTheNes();
            int tick = result.Symbols["score.tick"], waits = result.Symbols["video.wait_tick"], ticks = 0, checks = 0;
            bool playing = false;
            int minCamera = 255, maxCamera = 0, shakes = 0, popups = 0;
            var wrong = new List<string>();
            var (r, chips) = PlaySmashyOnTheNes(result, 5000, NesTiming(machine), (run, _) =>
            {
                if (run.Cpu.PC == result.Symbols["game.play"]) playing = true;
                if (run.Cpu.PC == result.Symbols["game.game_over"]) playing = false;
                if (run.Cpu.PC == tick) ticks++;
                if (run.Cpu.PC != waits || !playing) return ticks >= 1500;
                wrong.AddRange(WrongNesSprites(run));
                if (run.U8("video.head") == run.U8("video.tail") && ticks % 10 == 0)
                {
                    checks++;
                    wrong.AddRange(WrongNesBackground(run));
                }
                int camera = run.U8("sprites.camera");
                (minCamera, maxCamera) = (Math.Min(minCamera, camera), Math.Max(maxCamera, camera));
                if (run.U8("sprites.dy") != 0) shakes++;
                if (run.U8("sprites.on", 6) != 0) popups++;
                return wrong.Count > 0 || ticks >= 1500;
            });
            output.WriteLine($"{checks} checks of the map, {shakes} ticks of shake, {popups} of popups, camera {minCamera}-{maxCamera}");
            Assert.Empty(wrong);
            Assert.Equal(1500, ticks);
            Assert.InRange(checks, 100, 150);
            Assert.True(shakes > 0 && popups > 0);
            Assert.Equal((0, 80), (minCamera, maxCamera));
            CheckNesTiming(chips, NesTiming(machine));
        }

        [Fact]
        public void Smashy_smashy_shows_every_object_in_turn_on_a_crowded_line_on_the_nes()
        {
            // All 8 objects on the same lines are 20 sprites, and the PPU draws the first 8 of them. In 7 ticks in a row
            // the player is always drawn, and each other object is drawn whole at least once.
            var result = CompileSmashyForTheNes();
            int tick = result.Symbols["score.tick"], render = result.Symbols["sprites.render"], waits = result.Symbols["video.wait_tick"], ticks = 0;
            var drawn = new int[8];
            PlaySmashyOnTheNes(result, 1000, NesChips.Ntsc, (run, _) =>
            {
                if (run.Cpu.PC == tick) ticks++;
                if (ticks < 100) return false;
                if (run.Cpu.PC == render)
                {
                    for (int n = 0; n < 8; n++)
                    {
                        run.Ram.Bytes[run.Address("sprites.on") + n] = 1;
                        run.Ram.Bytes[run.Address("sprites.y") + n] = 100;
                        run.Ram.Bytes[run.Address("sprites.palette") + n] = (byte)(n % 4 + 4 * n);     // bits 2-4 are unused: the object
                        int x = 100 + n;
                        (run.Ram.Bytes[run.Address("sprites.x") + n], run.Ram.Bytes[run.Address("sprites.x") + 8 + n]) = ((byte)x, 0);
                    }
                    for (int k = 0; k < 8; k++) run.Ram.Bytes[run.Address("sprites.digit") + k] = 50;
                }
                if (run.Cpu.PC == waits && ticks > 100)
                {
                    var shown = Enumerable.Range(1, 63).Where(i => run.U8("nes.oam", i * 4) < 239).Take(8).Select(i => run.U8("nes.oam", i * 4 + 2) >> 2).ToArray();
                    for (int n = 0; n < 8; n++)
                        if (shown.Count(o => o == n) == (n < 6 ? 2 : 4)) drawn[n]++;
                }
                return ticks == 108;
            });
            output.WriteLine($"times drawn whole: {string.Join(" ", drawn)}");
            Assert.Equal(7, drawn[0]);
            Assert.All(drawn, n => Assert.InRange(n, 1, 7));
        }

        [Theory]
        [InlineData("ntsc")]
        [InlineData("pal")]
        public void Smashy_smashy_completes_a_level_on_the_nes(string machine)
        {
            // With no treasure left, the level dissolves under its text (the most that the queue gets), the player floats
            // back and level 2 starts, with nothing of the first level or its text left, and every write in time.
            var result = CompileSmashyForTheNes();
            int tick = result.Symbols["score.tick"], complete = result.Symbols["game.level_complete"], read = result.Symbols["input.read"];
            int ticks = 0, waiting = 0;
            bool playing = false, done = false;
            List<string>? wrong = null;
            var (r, chips) = PlaySmashyOnTheNes(result, 2500, NesTiming(machine), (run, c) =>
            {
                int pc = run.Cpu.PC;
                if (pc == complete) (playing, done) = (false, true);
                if (pc == tick)
                {
                    playing = true;
                    if (++ticks == 100) run.Ram.Bytes[result.Symbols["score.treasures_left"]] = 0;
                }
                waiting = Math.Max(waiting, (byte)(run.U8("video.head") - run.U8("video.tail")));
                if (pc == read && done && playing && run.U8("video.head") == run.U8("video.tail")) wrong = WrongNesBackground(run);
                return wrong is not null;
            });
            output.WriteLine($"{machine}: at most {waiting} cells waited, the last write {chips.LastWrite:0} cycles into a vblank");
            Assert.NotNull(wrong);
            Assert.Empty(wrong);
            Assert.Equal(2, r.U8("score.level"));
            Assert.InRange(waiting, 1, 240);
            Assert.Empty(r.IndexErrors);
            CheckNesTiming(chips, NesTiming(machine));
        }

        /// <summary>Char row (1-24) of a nametable as text: the font's tiles are the C64's screen codes.</summary>
        private static string NesText(Run run, int row, int table = 0) =>
            new([.. run.Nes!.Nametable(table)[row + 3].Select(t => t is >= 1 and <= 26 ? (char)(t + 64) : t is > 32 and < 64 ? (char)t : ' ')]);

        /// <summary>The player's places in the tests of the messages: at both walls, and 8 in a row around the middle, one for
        /// each place of the camera between two columns.</summary>
        private static readonly int[] MessagePlaces = [0, 150, 151, 152, 153, 154, 155, 156, 157, 308];

        /// <summary>The place of text in char row 1-24 of the two nametables (its column, 0-63), and how many pixels its centre
        /// is to the right of the screen's, with the scroll that the last whole frame's playfield had.</summary>
        private static (int Column, int Off, int Scroll) NesMessage(Run run, NesChips chips, int row, string pattern)
        {
            string line = NesText(run, row) + NesText(run, row, 1);
            var match = Assert.Single(System.Text.RegularExpressions.Regex.Matches(line, pattern));
            var shown = chips.Scrolls.Last(s => s.Frame < chips.Frame);
            int scroll = shown.Nametable * 256 + shown.X;
            if (scroll >= 504) scroll -= 512;       // the empty columns to the left of the playfield
            return (match.Index, match.Index * 8 + match.Length * 4 - scroll - 128, scroll);
        }

        private static void SetNesPlayerX(Run run, int x)
        {
            int at = run.Address("actors.x");       // 6 u16s: their low bytes, then their high bytes
            (run.Ram.Bytes[at], run.Ram.Bytes[at + 6]) = ((byte)x, (byte)(x >> 8));
        }

        [Theory]
        [InlineData("ntsc")]
        [InlineData("pal")]
        public void Smashy_smashy_centres_paused_on_the_screen_on_the_nes(string machine)
        {
            // Question 207's decision: PAUSED is at most 4 pixels from the screen's centre, wherever the player is. While it
            // is shown, the cells under it are the only ones that differ from the map, and after the pause none does. Its
            // row of the map is filled with bricks and treasures of every type, so no cell there is empty.
            var result = CompileSmashyForTheNes();
            int play = result.Symbols["game.play"], draw = result.Symbols["video.draw_level"], waits = result.Symbols["video.wait_tick"];
            byte buttons = 0;
            bool playing = false;
            int place = 0, step = 0;
            var offs = new List<int>();
            var scrolls = new List<int>();
            var wrong = new List<string>();
            var (r, chips) = RunSmashyOnTheNes(result, 1800, NesTiming(machine), f => f is >= 60 and < 66 ? PadStart : buttons, (run, c) =>
            {
                int pc = run.Cpu.PC;
                if (pc == result.Symbols["game.new_game"]) SeedSmashy(run, 0x12);
                if (pc == draw)
                    for (int col = 0; col < 20; col++)
                        run.Ram.Bytes[run.Address("tilemap.tiles") + 5 * 20 + col] = (byte)(col % 7 < 2 ? 1 + col % 7 : 14 + col % 7);
                if (pc == play) playing = true;
                if (pc != waits || !playing) return false;
                if (++step <= 5) SetNesPlayerX(run, MessagePlaces[place]);
                buttons = step is >= 5 and < 10 or >= 30 and < 35 ? PadStart : (byte)0;
                if (step is 25 or 55) Assert.Equal(run.U8("video.head"), run.U8("video.tail"));
                if (step == 25)
                {
                    var (column, off, scroll) = NesMessage(run, c, 12, "PAUSED");
                    offs.Add(off);
                    scrolls.Add(scroll);
                    var under = Enumerable.Range(column / 2, (column + 5) / 2 - column / 2 + 1).Select(cell => $"cell {cell}, 5 ");
                    var covered = WrongNesBackground(run).Select(w => w[..w.IndexOf('(')]);
                    Assert.Equal(under, covered);
                }
                if (step == 55)
                {
                    Assert.DoesNotContain("PAUSED", NesText(run, 12) + NesText(run, 12, 1));
                    Assert.Equal(0, run.U8("video.shift"));
                    wrong.AddRange(WrongNesBackground(run).Select(w => $"after the pause at {MessagePlaces[place]}: {w}"));
                    (place, step) = (place + 1, 0);
                }
                return place == MessagePlaces.Length;
            });
            output.WriteLine($"{machine}: scrolls {string.Join(" ", scrolls)}, pixels off {string.Join(" ", offs)}");
            Assert.Equal(MessagePlaces.Length, place);
            Assert.Equal([-8, 28, 29, 30, 31, 32, 33, 34, 35, 72], scrolls);
            Assert.All(offs, off => Assert.InRange(off, -4, 4));
            Assert.Empty(wrong);
            Assert.Empty(r.IndexErrors);
            CheckNesTiming(chips, NesTiming(machine));
        }

        [Theory]
        [InlineData("ntsc")]
        [InlineData("pal")]
        public void Smashy_smashy_centres_the_game_over_on_the_screen_on_the_nes(string machine)
        {
            // The same for GAME OVER, and for HIGH SCORE with its score as one line. The time runs out with the player
            // running left, so it moves in the last tick, after the camera's last change in play. READY? stays centred on
            // the playfield, also in the games after the first.
            var result = CompileSmashyForTheNes();
            int play = result.Symbols["game.play"], over = result.Symbols["game.game_over"], tick = result.Symbols["score.tick"], waits = result.Symbols["video.wait_tick"];
            byte buttons = 0;
            int place = 0, ticks = -1, shown = -1;      // -1: not in play, not in a game over
            var offs = new List<int>();
            var scrolls = new List<int>();
            var ready = new List<int>();
            var (r, chips) = RunSmashyOnTheNes(result, 6000, NesTiming(machine),
                f => ticks < 0 && shown < 0 ? (byte)(f % 60 < 8 ? PadStart : 0) : buttons, (run, c) =>
            {
                int pc = run.Cpu.PC;
                if (pc == result.Symbols["game.new_game"]) SeedSmashy(run, 0x12);
                if (pc == result.Symbols["video.restore_tiles"]) ready.Add(NesMessage(run, c, 12, @"READY\?").Column);
                if (pc == play && ticks < 0) (ticks, buttons) = (0, PadLeft);      // play() starts with its loop
                if (pc == tick && ++ticks == 12) run.Ram.Bytes[run.Address("score.time")] = 0;
                if (pc == over) (ticks, shown, buttons) = (-1, 0, 0);
                if (pc != waits) return false;
                if (ticks == 6) SetNesPlayerX(run, MessagePlaces[place]);
                if (shown < 0) return false;
                if (++shown == 40)
                {
                    Assert.Equal(run.U8("video.head"), run.U8("video.tail"));
                    var (_, off, scroll) = NesMessage(run, c, 10, "GAME OVER");
                    var (_, scoreOff, _) = NesMessage(run, c, 14, @"HIGH SCORE \d{6}");
                    offs.AddRange([off, scoreOff]);
                    scrolls.Add(scroll);
                    place++;
                }
                buttons = shown is >= 60 and < 65 ? PadA : (byte)0;
                if (shown == 65) shown = -1;
                return place == MessagePlaces.Length;
            });
            output.WriteLine($"{machine}: scrolls {string.Join(" ", scrolls)}, pixels off {string.Join(" ", offs)}");
            Assert.Equal(MessagePlaces.Length, place);
            Assert.Equal(Enumerable.Repeat(17, MessagePlaces.Length), ready);
            Assert.Equal((-8, 72), (scrolls[0], scrolls[^1]));
            Assert.Equal(8, scrolls[1..^1].Select(s => s & 7).Distinct().Count());
            Assert.All(offs, off => Assert.InRange(off, -4, 4));
            Assert.Empty(r.IndexErrors);
            CheckNesTiming(chips, NesTiming(machine));
        }

        [Theory]
        [InlineData("ntsc")]
        [InlineData("pal")]
        public void Smashy_smashy_shows_its_title_and_pages_for_their_time_on_the_nes(string machine)
        {
            // With no input: the title for 500 ticks, HOW TO PLAY for 500 and SCORING for 600, then the title again, with
            // every write in time, also the colour bands'. Each page is drawn, and the title's letters have landed.
            var result = CompileSmashyForTheNes();
            var shown = new List<(string Screen, long Frame)>();
            var text = new Dictionary<string, string>();
            var places = new[] { "title.run", "pages.how_to_play", "pages.scoring" }.ToDictionary(n => result.Symbols[n]);
            var timing = NesTiming(machine);
            var (r, chips) = RunSmashyOnTheNes(result, 2200, timing, _ => 0, (run, c) =>
            {
                if (!places.TryGetValue(run.Cpu.PC, out var name)) return false;
                if (shown.Count > 0) text[shown[^1].Screen] = string.Join("\n", Enumerable.Range(1, 24).Select(row => NesText(run, row)));
                shown.Add((name, c.Frame));
                return shown.Count == 4;
            });
            Assert.Equal(["title.run", "pages.how_to_play", "pages.scoring", "title.run"], shown.Select(s => s.Screen));
            int[] ticks = [500, 500, 600];
            for (int i = 0; i < 3; i++)
            {
                int frames = machine == "ntsc" ? ticks[i] * 6 / 5 : ticks[i];
                Assert.InRange(shown[i + 1].Frame - shown[i].Frame, frames - 3, frames + 6);
            }
            Assert.Contains("HIGH SCORE 000000", text["title.run"]);
            Assert.Contains("SMASH THEM TO DESTROY THEM", text["pages.how_to_play"]);
            Assert.Contains("100   200   300   400   500", text["pages.scoring"]);
            Assert.Contains("200 400 800 1600 3200", text["pages.scoring"]);
            CheckNesTiming(chips, timing);
        }

        [Fact]
        public void Smashy_smashy_lands_its_titles_letters_on_the_nes()
        {
            // 400 frames in, all 12 letters are tiles and no sprite is left. Each of the letters' rows has its own colour
            // of a palette: the tiles' colour (1-3) in the row's palette is used by no other row.
            var result = CompileSmashyForTheNes();
            var (r, _) = RunSmashyOnTheNes(result, 400, NesChips.Ntsc, _ => 0, (_, _) => false);
            Assert.All(Enumerable.Range(0, 64), i => Assert.True(r.Nes!.Oam[i * 4] >= 239));
            var screen = r.Nes!.Nametable(0);
            var colors = new HashSet<(int Palette, int Color)>();
            foreach (int row in new[] { 3, 4, 5, 6, 7, 10, 11, 12, 13, 14 })
            {
                int y = row + 3;
                var cells = Enumerable.Range(0, 32).Where(x => screen[y][x] >= 158).ToArray();
                Assert.InRange(cells.Length, 9, 18);
                var color = Assert.Single(cells.Select(x => (r.Nes.Ppu[0x23C0 + y / 4 * 8 + x / 4] >> ((y / 2 % 2 * 2 + x / 2 % 2) * 2) & 3, (screen[y][x] - 158) / 5 + 1)).Distinct());
                Assert.True(colors.Add(color), $"row {row} has another row's colour, {color}");
            }
            // The text's colour is the third of its row's palette, which the bands leave white.
            Assert.Equal((0x30, 0x30), (r.Nes.Ppu[0x3F0B], r.Nes.Ppu[0x3F0F]));
            Assert.DoesNotContain((2, 3), colors);
        }

        [Fact]
        public void Smashy_smashy_seeds_each_game_from_the_time_of_the_press_on_the_nes()
        {
            // As on the Apple II: presses at 8 times inside one tick's wait, and one 256 reads of the pad later.
            var result = CompileSmashyForTheNes();
            int read = result.Symbols["input.read"], newGame = result.Symbols["game.new_game"];
            string Start(int reads, int after)
            {
                int count = 0;
                long press = long.MaxValue;
                string? state = null;
                Cpu6502? cpu = null;
                RunSmashyOnTheNes(result, 600, NesChips.Ntsc, _ => cpu is not null && cpu.Cycles >= press ? PadStart : (byte)0, (run, _) =>
                {
                    cpu = run.Cpu;
                    if (run.Cpu.PC == read && ++count == reads) press = run.Cpu.Cycles + after;
                    if (run.Cpu.PC != newGame) return false;
                    state = string.Join("/", new[] { "x", "a", "b", "c" }.Select(n => run.U8("levelgen.rnd_" + n)));
                    return true;
                });
                Assert.NotNull(state);
                return state;
            }
            var states = Enumerable.Range(0, 8).Select(i => Start(120, 4_000 + 1_500 * i)).Append(Start(120 + 256, 4_000)).ToArray();
            output.WriteLine(string.Join(", ", states));
            Assert.Equal(9, states.Distinct().Count());
        }

        [Theory]
        [InlineData(PadA, 0x10)]
        [InlineData(PadB, 0x10)]
        [InlineData(PadStart, 0x20)]
        [InlineData(PadUp, 0x01)]
        [InlineData(PadDown, 0x02)]
        [InlineData(PadLeft, 0x04)]
        [InlineData(PadRight | PadA, 0x18)]
        [InlineData(0x20, 0)]               // Select
        public void Smashy_smashy_reads_the_pad_on_the_nes(byte pad, byte expected)
        {
            // The buttons as the C64's joystick bits (and Start as Run/Stop), held on two reads and pressed on the first.
            var result = CompileSmashyForTheNes();
            int read = result.Symbols["input.read"], reads = 0;
            var seen = new List<(byte Held, byte Pressed)>();
            RunSmashyOnTheNes(result, 100, NesChips.Ntsc, _ => reads >= 20 ? pad : (byte)0, (run, _) =>
            {
                if (run.Cpu.PC != read) return run.Cpu.PC == result.Symbols["game.new_game"] && Add(run);
                if (reads >= 20) Add(run);
                return ++reads == 22;
            });
            bool Add(Run run)
            {
                seen.Add((run.U8("input.held"), run.U8("input.pressed")));
                return true;
            }
            Assert.Equal((expected, expected), seen[0]);
            // A, B and Start start a game, so the title does not read again
            if ((expected & 0x30) == 0) Assert.Equal((expected, (byte)0), seen[1]);
        }

        [Theory]
        [MemberData(nameof(SmashyEveryMachine.SmashyMachines), MemberType = typeof(SmashyEveryMachine))]
        public void Smashy_smashy_adds_and_subtracts_decimals_on_every_machine(string machine)
        {
            // Its score's arithmetic, the bcd calls of score.grousy (the NES has its own bcd, since its CPU has no decimal
            // mode; gap 10): every two digits added to and taken from a four-digit counter, at values that carry or borrow
            // once, twice, and past the end, and the level's two digits counted up from 99.
            string dir = FindExample("smashy-smashy");
            int[] starts = [0, 1, 9, 10, 99, 100, 4321, 5050, 9899, 9900, 9999];
            string source = $$"""
                import bcd
                import score

                data starts: [u16; _] = [{{string.Join(", ", starts.Select(s => "$" + s))}}]
                var v: u8
                var i: u8

                asm fn done() {
                    nop
                }

                fn main() {
                    for s in 0..len(starts) {
                        i = s
                        v = 0
                        while v != $A0 {
                            score.points = starts[s]
                            score.time = starts[s]
                            score.level_bcd = v
                            bcd.add_byte(addr(score.points) as ptr u8, 2, v)
                            bcd.sub_byte(addr(score.time) as ptr u8, 2, v)
                            bcd.inc(addr(score.level_bcd), 1)
                            done()
                            score.time = starts[s]
                            bcd.add_byte(addr(score.time) as ptr u8, 2, v)
                            score.points = score.time
                            score.time = starts[s]
                            bcd.dec(addr(score.time) as ptr u8, 2)
                            done()
                            v += 1
                            if v & 15 == 10 {
                                v += 6
                            }
                        }
                    }
                }
                """;
            string path = Path.Combine(dir, "src", "decimals.grousy");
            var platform = Platform.ByName(machine)!;
            var result = GrousyCompiler.Compile(source, new() { Platform = platform, SourcePath = path, Build = TestTarget.Build("", platform, SmashyBuild(machine), path) });
            int doneAt = result.Symbols["done"], calls = 0;
            var wrong = new List<string>();
            Run.Of(result, maxCycles: 20_000_000, until: run =>
            {
                if (run.Cpu.PC != doneAt) return false;
                int start = starts[run.U8("i")], v = Convert.ToInt32(run.U8("v").ToString("X"));
                var expected = calls++ % 2 == 0 ? (Bcd(start + v), Bcd(start - v)) : (Bcd(start + v), Bcd(start - 1));
                var got = (run.U16("score.points").ToString("X4"), run.U16("score.time").ToString("X4"));
                if (got != expected) wrong.Add($"{start} and {v}: {got}, not {expected}");
                string level = ((v + 1) % 100).ToString("D2");
                if (run.U8("score.level_bcd").ToString("X2") != level) wrong.Add($"level {v} and 1: {run.U8("score.level_bcd"):X2}, not {level}");
                return false;
            });
            static string Bcd(int value) => ((value + 10000) % 10000).ToString("D4");
            Assert.Equal(2 * 100 * starts.Length, calls);
            Assert.Empty(wrong);
        }

        [FactWhen("GROUSY_REAL", "it runs smashy smashy in Mesen and compares the screenshot")]
        public void Smashy_smashy_shows_its_scoring_page_in_mesen()
        {
            // Mesen's test runner counts frames, with no window: with no input, frame 1,500 is in SCORING (about 1,210 to
            // 1,930 at 60 Hz).
            var result = CompileSmashyForTheNes();
            string work = Directory.CreateTempSubdirectory("grousy-real-").FullName;
            string image = Path.Combine(work, "smashy-smashy.nes"), shot = Path.Combine(work, "mesen.png");
            File.WriteAllBytes(image, result.File);
            RunScript(Path.Combine(FindRepositoryFolder("tests"), "tools", "mesen-shot.ps1"), image, shot, "1500");
            ExpectScreenshot(shot, Path.Combine(FindExample("smashy-smashy"), "expected", "mesen-scoring.png"));
            Directory.Delete(work, recursive: true);   // kept when the check fails, to look at
        }
    }
}
