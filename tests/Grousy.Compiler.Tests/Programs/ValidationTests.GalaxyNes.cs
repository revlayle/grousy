using Grousy.Compiler;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Roadmap V1, Galaxy Stars on the NES: the shared logic in <c>validation/all/galaxy-stars/src/</c> with the NES front
/// end in <c>src/nes/</c>, run with <see cref="NesChips"/>.
/// </summary>
public partial class ValidationTests
{
    public sealed class GalaxyNes(Xunit.Abstractions.ITestOutputHelper output)
    {
        /// <summary>Compiled once for all its tests: its tiles are worked out at compile time, which takes about two seconds.</summary>
        private static readonly Lazy<CompileResult> GalaxyForTheNes = new(() =>
        {
            // Its own main file, which has the memory block (src/nes/main.grousy).
            string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "nes", "main.grousy");
            return GrousyCompiler.Compile(File.ReadAllText(path), Platform.ByName("nes")!, sourcePath: path);
        });

        /// <summary>Runs Galaxy Stars on the NES with the buttons of pad 1 in each frame, until it returns true or for the number of frames.</summary>
        private static (Run Run, NesChips Chips) RunGalaxyOnTheNes(int frames, NesChips.Timing timing, Func<long, byte> pad,
            Func<Run, NesChips, bool> until)
        {
            NesChips? chips = null;
            var r = Run.Of(GalaxyForTheNes.Value, maxCycles: (long)((frames + 10) * timing.FrameCycles),
                until: run => until(run, chips!) || chips!.Frame >= frames,
                buttons: (_, n) => n == 1 ? pad(chips!.Frame) : (byte)0,
                bus: b => chips = new NesChips(b, timing));
            return (r, chips!);
        }

        [Fact]
        public void Galaxy_stars_builds_for_the_nes()
        {
            // The shared logic with the NES front end builds with no warning, as 32 KB for MMC1 (mapper 1, vertical
            // mirroring, CHR RAM). The tile map and explode.cover are at the top of the board's RAM (video.TILES_AT,
            // COVER_AT), and no other variable reaches them.
            var result = GalaxyForTheNes.Value;
            Assert.Empty(result.Warnings);
            Assert.Equal(16 + 32768, result.File.Length);
            Assert.Equal((2, 0, 0x11), (result.File[4], result.File[5], result.File[6]));
            Assert.Equal(0x7E00, result.Symbols["tilemap.tiles"]);
            Assert.Equal(0x7F00, result.Symbols["explode.cover"]);
            var inside = result.Symbols
                .Where(s => s.Key != "tilemap.tiles" && s.Key != "explode.cover" && s.Value is >= 0x7E00 and < 0x8000)
                .Select(s => $"{s.Key} ${s.Value:X4}").ToList();
            Assert.True(inside.Count == 0, string.Join("\n", inside));
        }

        /// <summary>A .grousy file's lines without the blocks of the named functions (from their first line to the first
        /// line that is a closing brace) and without the lines that contain one of the words.</summary>
        private static List<string> LinesWithout(string path, string[] functions, string[] words) =>
            File.ReadAllLines(path).Aggregate((Lines: new List<string>(), Skip: false), (s, line) =>
            {
                if (functions.Any(f => line.StartsWith($"fn {f}(") || line.StartsWith($"asm fn {f}("))) return (s.Lines, true);
                if (s.Skip) return (s.Lines, line != "}");
                if (line != "" && !words.Any(line.Contains)) s.Lines.Add(line);
                return s;
            }).Lines;

        [Fact]
        public void Galaxy_stars_score_on_the_nes_is_the_shared_one_but_its_bcd_adds()
        {
            // src/nes/score.grousy replaces the shared score.grousy on the NES, whose CPU has no decimal mode: the same file
            // with its three BCD adds in plain Grousy, and the NES's comment at the top.
            string src = Path.Combine(FindValidation("all", "galaxy-stars"), "src");
            string[] adds = ["raise_next", "add_acc", "add_once", "digit_add"], words = ["bcd_in", "bcd_carry"];
            var shared = LinesWithout(Path.Combine(src, "score.grousy"), adds, words);
            var nes = LinesWithout(Path.Combine(src, "nes", "score.grousy"), adds, words);
            Assert.Equal(shared, nes.SkipWhile(l => l.StartsWith("// The NES") || l.StartsWith("// with") || l.StartsWith("// Keep")));
        }

        /// <summary>A function of a .grousy file, from its first line to the first line that is a closing brace.</summary>
        private static string FunctionText(string path, string name) =>
            string.Join("\n", File.ReadAllLines(path).SkipWhile(l => !l.StartsWith($"fn {name}(")).TakeWhile(l => l != "}").Append("}"));

        [Theory]
        [InlineData(0x000000, 0x0001)]
        [InlineData(0x000999, 0x1001)]
        [InlineData(0x009999, 0x0001)]
        [InlineData(0x123456, 0x8765)]
        [InlineData(0x999950, 0x0050)]
        [InlineData(0x999950, 0x9999)]
        public void Galaxy_stars_adds_scores_in_bcd_on_the_nes(int points, int add)
        {
            // The NES's add_once (src/nes/score.grousy, with its digit_add): points += a 4-digit BCD value, stopping at
            // 999999; checked against C#.
            string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "nes", "score.grousy");
            string source = $$"""
                var points_hi: u8 = ${{points >> 16:X2}}
                var points_mid: u8 = ${{(points >> 8) & 0xFF:X2}}
                var points_lo: u8 = ${{points & 0xFF:X2}}
                var bcd_carry: bool
                {{FunctionText(path, "add_once")}}
                {{FunctionText(path, "digit_add")}}
                fn main() {
                    add_once(${{add & 0xFF:X2}}, ${{add >> 8:X2}})
                }
                """;
            var r = Run.Program(source);
            static int Decimal(int bcd) => bcd == 0 ? 0 : Decimal(bcd >> 4) * 10 + (bcd & 15);
            static int Bcd(int n) => n == 0 ? 0 : Bcd(n / 10) << 4 | n % 10;
            int expected = Bcd(Math.Min(Decimal(points) + Decimal(add), 999999));
            Assert.Equal(expected, r.U8("points_hi") << 16 | r.U8("points_mid") << 8 | r.U8("points_lo"));
        }

        private static int GalaxyDecimal(int bcd) => bcd == 0 ? 0 : GalaxyDecimal(bcd >> 4) * 10 + (bcd & 15);
        private static int GalaxyBcd(int n) => n == 0 ? 0 : GalaxyBcd(n / 10) << 4 | n % 10;

        [Theory]
        [InlineData(0x001000)]
        [InlineData(0x009000)]
        [InlineData(0x096999)]
        [InlineData(0x996999)]
        [InlineData(0x997000)]
        [InlineData(0x998123)]
        public void Galaxy_stars_raises_the_next_extra_life_in_bcd_on_the_nes(int next)
        {
            // The NES's raise_next (src/nes/score.grousy): next += EXTRA_LIFE_EVERY in BCD, returning 1 when it passes
            // 999999 (then no more extra lives); checked against C#.
            string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "nes", "score.grousy");
            var consts = File.ReadAllLines(path).Where(l => l.StartsWith("const EXTRA_LIFE_EVERY") || l.StartsWith("const EVERY_")).ToList();
            int every = Convert.ToInt32(System.Text.RegularExpressions.Regex.Match(consts[0], @"\$([0-9A-F]+)").Groups[1].Value, 16);
            string source = $$"""
                {{string.Join("\n", consts)}}
                var next_hi: u8 = ${{next >> 16:X2}}
                var next_mid: u8 = ${{(next >> 8) & 0xFF:X2}}
                var next_lo: u8 = ${{next & 0xFF:X2}}
                var bcd_carry: bool
                var over: u8
                {{FunctionText(path, "raise_next")}}
                {{FunctionText(path, "digit_add")}}
                fn main() {
                    over = raise_next()
                }
                """;
            var r = Run.Program(source);
            int sum = GalaxyDecimal(next) + GalaxyDecimal(every);
            Assert.Equal(GalaxyBcd(sum % 1000000), r.U8("next_hi") << 16 | r.U8("next_mid") << 8 | r.U8("next_lo"));
            Assert.Equal(sum >= 1000000 ? 1 : 0, r.U8("over"));
        }

        [Theory]
        [InlineData(0x0000, 0x0001)]
        [InlineData(0x0999, 0x0001)]
        [InlineData(0x0060, 0x0060)]
        [InlineData(0x1234, 0x8765)]
        [InlineData(0x4321, 0x0959)]
        [InlineData(0x9999, 0x0001)]
        public void Galaxy_stars_adds_the_bonus_in_bcd_on_the_nes(int bonus, int add)
        {
            // The NES's add_acc (src/nes/score.grousy): bonus_mid:bonus_lo += a 4-digit BCD value (the time bonus and the
            // score table), the carry out of 9999 dropped; checked against C#.
            string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "nes", "score.grousy");
            string source = $$"""
                var bonus_mid: u8 = ${{bonus >> 8:X2}}
                var bonus_lo: u8 = ${{bonus & 0xFF:X2}}
                var bcd_carry: bool
                {{FunctionText(path, "add_acc")}}
                {{FunctionText(path, "digit_add")}}
                fn main() {
                    add_acc(${{add & 0xFF:X2}}, ${{add >> 8:X2}})
                }
                """;
            var r = Run.Program(source);
            Assert.Equal(GalaxyBcd((GalaxyDecimal(bonus) + GalaxyDecimal(add)) % 10000), r.U8("bonus_mid") << 8 | r.U8("bonus_lo"));
        }

        [Theory]
        [InlineData("ntsc")]
        [InlineData("pal")]
        public void Galaxy_stars_plays_its_demo_on_the_nes(string machine)
        {
            // With no input, the title and the pages run their time and the demo plays a galaxy: its stars are placed and
            // the demo's pilot moves the player, with no bad index and every write to the PPU in time. The game keeps 50
            // ticks a second: 250 in 300 frames at 60 Hz (every sixth frame has none), 300 at 50 Hz.
            var result = GalaxyForTheNes.Value;
            int runAt = result.Symbols["demo.run"], render = result.Symbols["sprites.render"];
            long demoFrame = -1;
            int ticks = 0;
            var (r, chips) = RunGalaxyOnTheNes(4000, NesTiming(machine), _ => 0, (run, c) =>
            {
                if (demoFrame < 0 && run.Cpu.PC == runAt) demoFrame = c.Frame;
                if (run.Cpu.PC == render && demoFrame >= 0 && c.Frame >= demoFrame + 300) ticks++;
                return demoFrame >= 0 && c.Frame >= demoFrame + 600;
            });
            output.WriteLine($"{machine}: demo from frame {demoFrame}, {ticks} ticks in its frames 300-600, stars {r.U8("stars.count")}, player x {r.U16("player.x")} y {r.U8("player.y")}, the last write {chips.LastWrite:0} cycles into a vblank");
            Assert.Empty(r.IndexErrors);
            Assert.InRange(demoFrame, 1500, 2400);
            Assert.True(r.U8("demo.on") != 0);
            Assert.True(r.U8("stars.count") > 0);
            Assert.InRange(ticks, machine == "ntsc" ? 249 : 299, machine == "ntsc" ? 251 : 301);     // 50 a second
            CheckNesTiming(chips, NesTiming(machine));
        }

        /// <summary>The player's places (its box's x) in the tests of the messages: at both walls, and 8 in a row around the
        /// middle, one for each place of the camera between two columns.</summary>
        private static readonly int[] GalaxyMessagePlaces = [0, 144, 145, 146, 147, 148, 149, 150, 151, 307];

        /// <summary>Puts the player at x: its box, and its frame's shadow, which the camera follows.</summary>
        private static void SetGalaxyNesPlayerX(Run run, int x)
        {
            (run.Ram.Bytes[run.Address("player.x")], run.Ram.Bytes[run.Address("player.x") + 1]) = ((byte)x, (byte)(x >> 8));
            int frame = x - 4, at = run.Address("sprites.x");      // 8 u16s: their low bytes, then their high bytes
            (run.Ram.Bytes[at], run.Ram.Bytes[at + 8]) = ((byte)frame, (byte)(frame >> 8));
        }

        /// <summary>Char row (1-24) of a nametable as text, from the glyphs' tiles (art.glyph_tile); a tile that is both a
        /// letter and a digit (O and 0) reads as the letter.</summary>
        private static string GalaxyNesText(Run run, int row, int table = 0)
        {
            var chars = new Dictionary<int, char>();
            int glyphs = run.Address("art.glyph_tile");
            foreach (int s in Enumerable.Range(0x30, 10).Concat(Enumerable.Range(1, 26)))
                chars[run.Ram.Bytes[glyphs + s]] = s < 27 ? (char)(s + 64) : (char)s;
            chars[0] = ' ';
            return new([.. run.Nes!.Nametable(table)[row + 3].Select(t => chars.TryGetValue(t, out char c) ? c : '#')]);
        }

        /// <summary>The place of text in char row 1-24 of the two nametables (its column, 0-63), and how many pixels its centre
        /// is to the right of the screen's, with the scroll that the last whole frame's playfield had.</summary>
        private static (int Column, int Off, int Scroll) GalaxyNesMessage(Run run, NesChips chips, int row, string pattern)
        {
            string line = GalaxyNesText(run, row) + GalaxyNesText(run, row, 1);
            var matches = System.Text.RegularExpressions.Regex.Matches(line, pattern);
            Assert.True(matches.Count == 1, $"'{pattern}' in row {row}: {line}");
            var match = matches[0];
            var shown = chips.Scrolls.Last(s => s.Frame < chips.Frame);
            int scroll = shown.Nametable * 256 + shown.X;
            if (scroll >= 504) scroll -= 512;       // the empty columns to the left of the playfield
            return (match.Index, match.Index * 8 + match.Length * 4 - scroll - 128, scroll);
        }

        /// <summary>The PPU's tiles and palettes that do not match the map, once the queue is empty and with no explosion:
        /// each cell's four tiles (a star's shape in its colour, or empty space with its speck) and its bits of the
        /// attributes.</summary>
        private static List<string> WrongGalaxyNesBackground(Run run)
        {
            var nes = run.Nes!;
            var wrong = new List<string>();
            int starTiles = run.Address("art.star_tiles"), speckTiles = run.Address("art.speck_tiles");
            for (int cell = 0; cell < 240; cell++)
            {
                int col = cell % 20, row = cell / 20, value = run.U8("tilemap.tiles", cell);
                var expected = new byte[4];
                int palette = 1;                    // art.P_BLUE: empty space and its specks
                if (value == 0)
                {
                    int speck = run.U8("video.specks", cell);
                    if (speck != 0) expected[speck & 3] = run.Ram.Bytes[speckTiles + (speck >> 2) - 1];
                }
                else
                {
                    int shape = run.U8("stars.shown_char", value - 1), color = run.U8("stars.shown", value - 1);
                    palette = color & 3;
                    for (int q = 0; q < 4; q++) expected[q] = run.Ram.Bytes[starTiles + ((color >> 2) * 10 + shape) * 4 + q];
                }
                int table = 0x2000 + col / 16 * 0x400, x = col % 16 * 2, y = 4 + row * 2;
                byte[] shown = [.. new[] { 0, 1, 32, 33 }.Select(i => nes.Ppu[nes.Map(table + y * 32 + x + i)])];
                int attribute = nes.Ppu[nes.Map(table + 0x3C0 + y / 4 * 8 + x / 4)] >> ((y / 2 % 2 * 2 + x / 2 % 2) * 2) & 3;
                if (!shown.SequenceEqual(expected) || attribute != palette)
                    wrong.Add($"cell {col}, {row} (tile {value}): {string.Join(" ", shown)} in palette {attribute}, not {string.Join(" ", expected)} in {palette}");
            }
            return wrong;
        }

        [Theory]
        [InlineData("ntsc")]
        [InlineData("pal")]
        public void Galaxy_stars_centres_its_messages_on_the_screen_on_the_nes(string machine)
        {
            // Decision 2026-12-06: GALAXY nn, GALAXY CLEAR, and TIME BONUS with its value as one line, are at most 4 pixels
            // from the screen's centre, with the player at both walls and at each place of the camera between two columns
            // in the middle (one galaxy each, cleared at once). The camera is still while a message shows, and after
            // GALAXY nn and after the clear's next playfield every tile is the map's again.
            var result = GalaxyForTheNes.Value;
            int start = result.Symbols["game.galaxy_start"], play = result.Symbols["game.play"], clear = result.Symbols["game.galaxy_clear"];
            int draw = result.Symbols["player.draw"], waits = result.Symbols["sprites.render"];
            int place = 0, step = -1;               // waits since galaxy_start or galaxy_clear; -1: in neither
            bool starting = false, checkMap = false;
            int camera = -1;
            var offs = new List<int>();
            var scrolls = new List<int>();
            var wrong = new List<string>();
            var (r, chips) = RunGalaxyOnTheNes(5000, NesTiming(machine), f => f is >= 60 and < 66 ? PadA : (byte)0, (run, c) =>
            {
                int pc = run.Cpu.PC;
                if (pc == start) (starting, step, camera) = (true, 0, -1);
                if (pc == draw && starting && step == 0) SetGalaxyNesPlayerX(run, GalaxyMessagePlaces[place]);
                if (pc == play) (starting, step, checkMap) = (false, -1, true);
                if (pc == clear)
                {
                    (step, camera) = (0, -1);
                    SetGalaxyNesPlayerX(run, GalaxyMessagePlaces[place]);
                }
                if (pc != waits) return false;
                if (checkMap && run.U8("video.head") == run.U8("video.tail"))
                {
                    checkMap = false;
                    wrong.AddRange(WrongGalaxyNesBackground(run).Select(w => $"after GALAXY nn at {GalaxyMessagePlaces[place]}: {w}"));
                    run.Ram.Bytes[run.Address("stars.left")] = 0;       // then the galaxy is clear
                }
                if (step < 0) return false;
                step++;
                if (run.U8("video.text_rows") != 0)
                {
                    if (camera < 0) camera = run.U8("sprites.camera");
                    if (run.U8("sprites.camera") != camera) wrong.Add($"the camera moved under a message at {GalaxyMessagePlaces[place]}");
                }
                if (step == 60 && run.U8("video.head") == run.U8("video.tail"))
                {
                    if (starting)
                    {
                        var (_, off, scroll) = GalaxyNesMessage(run, c, 9, "GALAXY [0-9O]{2}");
                        offs.Add(off);
                        scrolls.Add(scroll);
                    }
                    else
                    {
                        offs.Add(GalaxyNesMessage(run, c, 10, "GALAXY CLEAR").Off);
                        offs.Add(GalaxyNesMessage(run, c, 12, "TIME BONUS.[0-9O]+").Off);
                        place++;
                    }
                }
                return place == GalaxyMessagePlaces.Length;
            });
            output.WriteLine($"{machine}: scrolls {string.Join(" ", scrolls)}, pixels off {string.Join(" ", offs)}");
            foreach (var w in wrong.Take(10)) output.WriteLine(w);
            Assert.Equal(GalaxyMessagePlaces.Length, place);
            Assert.Equal([-8, 24, 25, 26, 27, 28, 29, 30, 31, 72], scrolls);
            Assert.All(offs, off => Assert.InRange(off, -4, 4));
            Assert.Equal(3 * GalaxyMessagePlaces.Length, offs.Count);
            Assert.Empty(wrong);
            Assert.Empty(r.IndexErrors);
            CheckNesTiming(chips, NesTiming(machine));
        }

        [Fact]
        public void Galaxy_stars_centres_the_game_over_on_the_screen_on_the_nes()
        {
            // The same for GAME OVER, and for HIGH SCORE with its score as one line, with the player at both walls and in
            // the middle: the last life is lost at once in each game.
            var result = GalaxyForTheNes.Value;
            int play = result.Symbols["game.play"], over = result.Symbols["title.game_over"], waits = result.Symbols["sprites.render"];
            int[] places = [0, 147, 307];
            int place = 0, shown = -1;
            var offs = new List<int>();
            var (r, chips) = RunGalaxyOnTheNes(8000, NesChips.Ntsc, f => shown < 0 && f % 60 < 8 ? PadA : shown > 60 && shown < 66 ? PadA : (byte)0, (run, c) =>
            {
                int pc = run.Cpu.PC;
                if (pc == play) run.Ram.Bytes[run.Address("player.gone")] = 1;
                if (pc == over)
                {
                    shown = 0;
                    SetGalaxyNesPlayerX(run, places[place]);
                }
                if (pc == result.Symbols["title.run"]) shown = -1;
                if (pc != waits || shown < 0) return false;
                if (++shown == 40)
                {
                    Assert.Equal(run.U8("video.head"), run.U8("video.tail"));
                    offs.Add(GalaxyNesMessage(run, c, 10, "GAME OVER").Off);
                    offs.Add(GalaxyNesMessage(run, c, 13, "HIGH SCORE.[0-9O]{8}").Off);
                    place++;
                }
                return place == places.Length;
            });
            output.WriteLine($"pixels off {string.Join(" ", offs)}");
            Assert.Equal(places.Length, place);
            Assert.All(offs, off => Assert.InRange(off, -4, 4));
            Assert.Empty(r.IndexErrors);
        }

        [Fact]
        public void Galaxy_stars_marks_what_is_out_of_view_on_the_nes()
        {
            // Decision 2026-12-06: with the player at one wall, a hostile and the quasar past the other edge of the screen,
            // and a star in the far column, have markers at that edge, at their heights; and on the other side when the
            // player is at the other wall. The markers come after the objects in the sprite buffer.
            var result = GalaxyForTheNes.Value;
            int render = result.Symbols["sprites.render"], waits = result.Symbols["sprites.render"], play = result.Symbols["game.play"];
            bool playing = false;
            int ticks = 0;
            var found = new List<string>();
            RunGalaxyOnTheNes(1500, NesChips.Ntsc, f => f is >= 60 and < 66 ? PadA : (byte)0, (run, _) =>
            {
                int pc = run.Cpu.PC;
                if (pc == play) playing = true;
                if (!playing) return false;
                bool right = ticks < 10;            // the markers on the right, then on the left
                if (pc == waits && ++ticks is 10 or 20)
                {
                    // The buffer made by the last render().
                    right = ticks == 10;
                    var oam = Enumerable.Range(0, 64).Select(i => (Y: run.U8("nes.oam", i * 4), Tile: run.U8("nes.oam", i * 4 + 1),
                        Attributes: run.U8("nes.oam", i * 4 + 2), X: run.U8("nes.oam", i * 4 + 3))).Where(s => s.Y < 239).ToList();
                    int edge = right ? 248 : 0, flip = right ? 0x40 : 0, firstMarker = oam.FindIndex(s => s.Tile >= 241 && s.Tile < 247);
                    Assert.True(oam.Skip(firstMarker).All(s => s.Tile >= 241 && s.Tile < 247), "a marker before an object");
                    foreach (var (name, y, tile) in new[] { ("hostile", 40 + 32 + 10 - 3 - 1, 241), ("quasar", 120 + 32 + 10 - 3 - 1, 243), ("star", 32 + 5 * 16 + 5 - 1, 245) })
                        if (oam.Contains(((byte)y, (byte)tile, (byte)(3 | flip), (byte)edge))) found.Add($"{name} {(right ? "right" : "left")}");
                    right = ticks < 10;
                }
                if (pc == render)
                {
                    SetGalaxyNesPlayerX(run, right ? 0 : 307);
                    int x = right ? 300 : 0, at = run.Address("sprites.x");
                    foreach (var (n, y) in new[] { (1, 40), (7, 120) })
                    {
                        (run.Ram.Bytes[at + n], run.Ram.Bytes[at + 8 + n]) = ((byte)x, (byte)(x >> 8));
                        run.Ram.Bytes[run.Address("sprites.y") + n] = (byte)y;
                        run.Ram.Bytes[run.Address("sprites.on") + n] = 1;
                        run.Ram.Bytes[run.Address("sprites.frame") + n] = 6;
                    }
                    run.Ram.Bytes[run.Address("tilemap.tiles") + 5 * 20 + (right ? 19 : 0)] = 1;
                }
                return ticks == 20;
            });
            Assert.Equal(["hostile right", "quasar right", "star right", "hostile left", "quasar left", "star left"], found);
        }

        [Fact]
        public void Galaxy_stars_keeps_its_hud_on_the_screen_on_the_nes()
        {
            // Decision 2026-12-06: the HUD is whole within the screen's 32 columns, in nametable row 2 (lines 16-23, out of
            // the top and bottom 8), its fields apart: SCORE and its 8 digits, the time, the multiplier and the lives.
            var result = GalaxyForTheNes.Value;
            int play = result.Symbols["game.play"], waits = result.Symbols["sprites.render"];
            int ticks = -1;
            var (r, _) = RunGalaxyOnTheNes(1500, NesChips.Ntsc, f => f is >= 60 and < 66 ? PadA : (byte)0, (run, _) =>
            {
                if (run.Cpu.PC == play && ticks < 0) ticks = 0;     // play()'s loop starts at its first instruction
                return ticks >= 0 && run.Cpu.PC == waits && ++ticks == 20;
            });
            byte[] row = r.Nes!.Nametable(0)[2];
            int Glyph(char c) => r.U8("art.glyph_tile", c >= 'A' ? c - 64 : c);
            Assert.Equal("SCORE".Select(Glyph), row[0..5].Select(t => (int)t));
            Assert.Equal(Enumerable.Repeat(Glyph('0'), 8), row[6..14].Select(t => (int)t));
            var digits = "0123456789".Select(Glyph).ToList();
            Assert.All(row[24..26], t => Assert.Contains(t, digits));
            Assert.Equal(Glyph('1'), row[28]);
            Assert.Equal(Glyph('3'), row[31]);
            Assert.All(new[] { 23, 27, 30 }, c => Assert.DoesNotContain(row[c], new byte[] { 0, (byte)Glyph('0') }));     // the icons
            Assert.All(r.Nes.Nametable(0)[0].Concat(r.Nes.Nametable(0)[1]), t => Assert.Equal(0, t));
        }

        [Fact]
        public void Galaxy_stars_shows_the_whole_player_at_the_top_on_the_nes()
        {
            // The developer's finding in Mesen: at the top of the playfield the player's frame starts a little above it (its
            // y wrapped, from 240), and the bottom of the star was cut off. Holding up, the buffer made from such a shadow
            // has the player's sprites on both of the frame's halves, 16 lines apart.
            var result = GalaxyForTheNes.Value;
            int render = result.Symbols["sprites.render"];
            int line = -1;
            List<byte>? lines = null;
            RunGalaxyOnTheNes(1500, NesChips.Ntsc, f => f is >= 60 and < 66 ? PadA : f >= 200 ? PadUp : (byte)0, (run, _) =>
            {
                if (run.Cpu.PC != render) return false;
                if (line >= 0)
                {
                    // The buffer made by the last render(): the player's sprites have palette 0 (sprite 0 is the split's marker).
                    lines = Enumerable.Range(1, 63).Where(i => run.U8("nes.oam", i * 4) < 239 && (run.U8("nes.oam", i * 4 + 2) & 3) == 0)
                        .Select(i => run.U8("nes.oam", i * 4)).Distinct().Order().ToList();
                    return true;
                }
                if (run.U8("sprites.on", 0) != 0 && run.U8("sprites.y", 0) >= 240) line = (run.U8("sprites.y", 0) + 32) & 0xFF;
                return false;
            });
            Assert.True(lines != null, "the player never reached the top");
            output.WriteLine($"the frame's first line {line}, the player's sprites at {string.Join(" ", lines!)}");
            Assert.Equal([(byte)(line - 1), (byte)(line + 15)], lines);
        }

        /// <summary>A page's screen (nametable 0 and its attributes, the tiles' pixels) at a moment.</summary>
        private sealed record GalaxyNesPage(byte[][] Rows, byte[] Attributes, byte[] Chr)
        {
            public static GalaxyNesPage Of(Tools.NesBus bus) => new(bus.Nametable(0),
                Enumerable.Range(0, 64).Select(i => bus.Ppu[bus.Map(0x23C0 + i)]).ToArray(), bus.Ppu[0..0x1000]);

            /// <summary>Whether a line of the screen has a painted pixel in the columns.</summary>
            public bool Painted(int line, int fromCol, int toCol) => Enumerable.Range(fromCol, toCol - fromCol)
                .Any(c => (Chr[Rows[line / 8][c] * 16 + line % 8] | Chr[Rows[line / 8][c] * 16 + 8 + line % 8]) != 0);

            public int Palette(int row, int col) => Attributes[row / 4 * 8 + col / 4] >> ((row & 2) << 1 | (col & 2)) & 3;

            /// <summary>The runs of painted lines in the columns, as (first, last).</summary>
            public List<(int First, int Last)> Runs(int fromCol, int toCol)
            {
                var runs = new List<(int, int)>();
                for (int y = 0, start = -1; y <= 240; y++)
                {
                    bool on = y < 240 && Painted(y, fromCol, toCol);
                    if (on && start < 0) start = y;
                    if (!on && start >= 0) { runs.Add((start, y - 1)); start = -1; }
                }
                return runs;
            }

            /// <summary>The groups of text rows (nametable rows with text in columns 7-31 and no empty row between).</summary>
            public List<(int First, int Last)> TextGroups()
            {
                var groups = new List<(int, int)>();
                for (int row = 0, start = -1; row <= 30; row++)
                {
                    bool on = row < 30 && Rows[row][7..].Any(t => t != 0);
                    if (on && start < 0) start = row;
                    if (!on && start >= 0) { groups.Add((start, row - 1)); start = -1; }
                }
                return groups;
            }
        }

        [Fact]
        public void Galaxy_stars_lines_up_its_page_icons_with_their_text_on_the_nes()
        {
            // The developer's findings in Mesen: on HOW TO PLAY and SCORING, each picture drawn in tiles (columns 0-3) is
            // centred on the text lines beside it, within 2 pixels (the star beside HOW TO PLAY's three lines is 4 pixels
            // off the tile grid for that), and its tiles are all in one palette; an icon of one char (SCORING's time,
            // multiplier and lives) is on the line of its row, as on the C64. SCORING's items have two empty rows between
            // them.
            var result = GalaxyForTheNes.Value;
            int how = result.Symbols["pages.how_to_play"], scoring = result.Symbols["pages.scoring"];
            long howFrame = -1, scoringFrame = -1;
            GalaxyNesPage? howPage = null, scoringPage = null;
            RunGalaxyOnTheNes(2400, NesChips.Ntsc, _ => 0, (run, c) =>
            {
                if (run.Cpu.PC == how && howFrame < 0) howFrame = c.Frame;
                if (run.Cpu.PC == scoring && scoringFrame < 0) scoringFrame = c.Frame;
                if (howPage == null && howFrame >= 0 && c.Frame == howFrame + 60) howPage = GalaxyNesPage.Of(run.Nes!);
                if (scoringPage == null && scoringFrame >= 0 && c.Frame == scoringFrame + 60) scoringPage = GalaxyNesPage.Of(run.Nes!);
                return scoringPage != null;
            });
            Assert.NotNull(howPage);
            Assert.NotNull(scoringPage);
            foreach (var (name, page) in new[] { ("HOW TO PLAY", howPage!), ("SCORING", scoringPage) })
            {
                // each group of text rows as the lines it paints
                var text = page!.TextGroups().Select(g => (First: Enumerable.Range(g.First * 8, 8).First(y => page.Painted(y, 7, 32)),
                    Last: Enumerable.Range(g.Last * 8, 8).Last(y => page.Painted(y, 7, 32)))).ToList();
                foreach (var icon in page.Runs(0, 4))
                {
                    // the text lines beside it: the group that overlaps it, or for a char the line of its row
                    var beside = text.Single(t => t.First <= icon.Last && t.Last >= icon.First);
                    if (icon.Last - icon.First < 8)
                        beside = (Enumerable.Range(icon.First / 8 * 8, 8).First(y => page.Painted(y, 7, 32)),
                            Enumerable.Range(icon.First / 8 * 8, 8).Last(y => page.Painted(y, 7, 32)));
                    double iconMiddle = (icon.First + icon.Last) / 2.0, textMiddle = (beside.First + beside.Last) / 2.0;
                    output.WriteLine($"{name}: icon lines {icon.First}-{icon.Last}, its text {beside.First}-{beside.Last}");
                    Assert.InRange(iconMiddle - textMiddle, -2, 2);
                    var palettes = Enumerable.Range(icon.First / 8, icon.Last / 8 - icon.First / 8 + 1)
                        .SelectMany(row => Enumerable.Range(0, 6).Where(col => page.Rows[row][col] != 0).Select(col => page.Palette(row, col)))
                        .Distinct().ToList();
                    Assert.Single(palettes);
                }
            }
            var groups = scoringPage!.TextGroups();
            var gaps = groups.Skip(2).Select((g, i) => g.First - groups[i + 1].Last - 1).ToList();
            output.WriteLine($"SCORING's text rows {string.Join(", ", groups.Select(g => $"{g.First}-{g.Last}"))}");
            Assert.All(gaps, gap => Assert.Equal(2, gap));
        }

        private static (string, IEnumerable<string>)[] GalaxyNesState(Run r) =>
        [
            ("state", [$"score {r.U8("score.points_hi"):X2}{r.U8("score.points_mid"):X2}{r.U8("score.points_lo"):X2}00, "
                + $"time {r.U8("score.time"):X2}, galaxy {r.U8("score.galaxy")}, lives {r.U8("score.lives")}, "
                + $"stars left {r.U8("stars.left")}, demo {r.U8("demo.on")}, camera {r.U8("sprites.camera")}"]),
            ("sprites (shadows)", [string.Join(", ", Enumerable.Range(0, 8).Select(n => r.U8("sprites.on", n) == 0 ? $"{n}: off"
                : $"{n}: x {(short)r.U16At("sprites.x", n, 8)} y {r.U8("sprites.y", n)} frame {r.U8("sprites.frame", n)} palette {r.U8("sprites.palette", n)}"))]),
            ("HUD (video.hud, tiles)", Rows(r.Ram, r.Address("video.hud"), 32, 32, 0xFF)),
            ("cells' top left tiles (video.top_left)", Rows(r.Ram, r.Address("video.top_left"), 240, 20, 0xFF)),
            ("cells' top right tiles", Rows(r.Ram, r.Address("video.top_right"), 240, 20, 0xFF)),
            ("cells' bottom left tiles", Rows(r.Ram, r.Address("video.bottom_left"), 240, 20, 0xFF)),
            ("cells' bottom right tiles", Rows(r.Ram, r.Address("video.bottom_right"), 240, 20, 0xFF)),
            ("attributes (video.attr)", Rows(r.Ram, r.Address("video.attr"), 60, 10, 0xFF)),
        ];

        [Fact]
        public void Galaxy_stars_plays_its_demo_on_the_nes_to_its_known_result()
        {
            // With no input on a 60 Hz NES: the title, the pages, then the demo (from about frame 1,960). The known result
            // is the shared logic's state, the sprites' shadows, the HUD, and the playfield's tiles and palettes as the
            // front end keeps them; with no cell left to send, every one is also in the PPU.
            const int frames = 2700;
            var (r, chips) = RunGalaxyOnTheNes(frames, NesChips.Ntsc, _ => 0, (_, _) => false);
            Assert.Empty(r.IndexErrors);
            Assert.True(r.U8("demo.on") != 0);
            CheckNesTiming(chips, NesChips.Ntsc);
            Expect(Path.Combine(FindValidation("all", "galaxy-stars"), "expected", $"nes-frame-{frames}.txt"),
                $"Galaxy Stars on the NES (NTSC) after {frames} frames in the emulator", GalaxyNesState(r));
        }

        [FactWhen("GROUSY_REAL", "it runs Galaxy Stars in Mesen and compares the screenshot")]
        public void Galaxy_stars_shows_its_scoring_page_in_mesen()
        {
            // Mesen's test runner counts frames, with no window: with no input, frame 1,700 is in SCORING (about 1,350 to
            // 1,950 at 60 Hz).
            string work = Directory.CreateTempSubdirectory("grousy-real-").FullName;
            string image = Path.Combine(work, "galaxy-stars.nes"), shot = Path.Combine(work, "mesen.png");
            File.WriteAllBytes(image, GalaxyForTheNes.Value.File);
            RunScript(Path.Combine(FindRepositoryFolder("tests"), "tools", "mesen-shot.ps1"), image, shot, "1700");
            ExpectScreenshot(shot, Path.Combine(FindValidation("all", "galaxy-stars"), "expected", "mesen-scoring.png"));
            Directory.Delete(work, recursive: true);   // kept when the check fails, to look at
        }

        [Theory]
        [InlineData("ntsc")]
        [InlineData("pal")]
        public void Galaxy_stars_plays_a_scripted_game_on_the_nes(string machine)
        {
            // A on the title, then each direction of the pad for 40 frames, without and with A (a boost hurls hostiles off
            // the playfield, so objects reach its edges and the markers' sides): no bad index, every write to the PPU in
            // time, and the game is played (its time runs).
            byte[] play = [PadUp, PadUp | PadA, PadRight, PadRight | PadA, PadDown, PadDown | PadA, PadLeft, PadLeft | PadA];
            var (r, chips) = RunGalaxyOnTheNes(3000, NesTiming(machine), f => f is >= 60 and < 66 ? PadA : f < 200 ? (byte)0 : play[f / 40 % play.Length],
                (_, _) => false);
            output.WriteLine($"{machine}: galaxy {r.U8("score.galaxy")}, time {r.U8("score.time"):X2}, lives {r.U8("score.lives")}, demo {r.U8("demo.on")}");
            Assert.Empty(r.IndexErrors);
            Assert.Equal(0, r.U8("demo.on"));
            Assert.NotEqual(0x60, r.U8("score.time"));
            CheckNesTiming(chips, NesTiming(machine));
        }
    }
}
