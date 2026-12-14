using Grousy.Compiler;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Roadmap V1, Galaxy Stars on the Atari: the shared logic in <c>validation/all/galaxy-stars/src/</c> with the Atari
/// front end in <c>src/atari/</c>.
/// </summary>
public partial class ValidationTests
{
    public sealed class GalaxyAtari
    {
        private static CompileResult CompileGalaxyStars(Platform platform)
        {
            string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "main.grousy");
            return GrousyCompiler.Compile(File.ReadAllText(path), new() { Platform = platform, SourcePath = path });
        }

        [Fact]
        public void Galaxy_stars_builds_for_the_atari()
        {
            // Step 1: no warning, and the front end's aligned memory is where ANTIC can read it: the character sets on a
            // 1 KB boundary, the HUD row and the playfield's 24 rows each inside one 4 KB block, the display list inside
            // one 1 KB block.
            var result = CompileGalaxyStars(Platform.Atari);
            Assert.Empty(result.Warnings);
            foreach (string set in new[] { "video.set_a", "video.set_b", "video.hud_set" })
                Assert.Equal(0, result.Symbols[set] % 1024);
            int screen = result.Symbols["video.screen"], dlist = result.Symbols["video.dlist"];
            Assert.Equal(screen / 4096, (screen + 959) / 4096);
            int hud = result.Symbols["video.hud"];
            Assert.Equal(hud / 4096, (hud + 39) / 4096);
            Assert.Equal(dlist / 1024, (dlist + 39) / 1024);
        }

        [Fact]
        public void Galaxy_stars_on_the_atari_turns_its_dlis_on_with_their_chain_set()
        {
            // The crash at start, now and then: start_frame_irq() turned the DLIs on wherever the frame was, so a DLI
            // before the game's first VBI ran dli_body from an unset dli_next and took head_lo[0]/head_hi[0], which
            // update_sets() never writes, as the next vector.
            // Started at every eighth line of the frame, every DLI of the first 12 frames jumps to one of the heads.
            var result = CompileGalaxyStars(Platform.Atari);
            var heads = new[] { "dli_hud", "dli_fast", "dli_chg", "dli_grad" }
                .Select(h => result.Symbols["video." + h]).ToHashSet();
            const int JumpThroughVdslst = 0xE7E5;   // AtariChips.Os's jmp (VDSLST)
            var bad = new List<string>();
            for (int line = 0; line < AtariChips.Lines; line += 8)
            {
                AtariChips? chips = null;
                Run.Of(result, maxCycles: 40 * (long)AtariChips.FrameCycles, setup: AtariChips.Os, standIns: true,
                    until: run =>
                    {
                        if (run.Cpu.PC == JumpThroughVdslst)
                        {
                            int vector = run.Ram.Bytes[0x200] | run.Ram.Bytes[0x201] << 8;
                            if (!heads.Contains(vector))
                            {
                                bad.Add($"started at line {line}: a DLI in frame {chips!.Frames} jumps to ${vector:X4}");
                                return true;
                            }
                        }
                        return chips!.Frames >= 12;
                    },
                    bus: b => chips = new AtariChips(b, _ => 0, (long)line * AtariChips.LineCycles));
            }
            Assert.True(bad.Count == 0, string.Join("\n", bad));
        }

        [Fact]
        public void Galaxy_stars_on_the_atari_switches_message_rows_to_the_font_set()
        {
            // Set A holds each different explosion character once (70 of the art's 108, and blank), after the stars,
            // swells and specks: 116 of 128. Set B has, from the same place, the font (letters, digits, 4 punctuation
            // marks), the logo in 3 colours, SCORING's 3 two-character icons and the burst frame's different characters,
            // then LOGO_HIDDEN: all under 128. Every row has a DLI (the row palette); the vector of the one that loads row n (video.head_lo and
            // head_hi) is dli_chg when row n has another set than row n - 1, dli_fast otherwise, dli_hud for row 1, dli_grad for rows 3 and 10 on the title (its gradient). The title has every row in set B,
            // so no DLI switches sets. In a game (fire on the title), the GALAXY message's row (9) switches to set B
            // through the DLI at the end of row 8, and back at its own end.
            var result = CompileGalaxyStars(Platform.Atari);
            AtariChips? chips = null;
            int[]? titleSets = null, titleHeads = null;
            var r = Run.Of(result, maxCycles: 160 * (long)AtariChips.FrameCycles, setup: AtariChips.Os, standIns: true,
                until: run =>
                {
                    if (chips!.Frames == 50 && titleSets == null)
                    {
                        titleSets = Enumerable.Range(1, 24).Select(row => (int)run.U8("video.row_set", row)).ToArray();
                        titleHeads = Enumerable.Range(1, 24).Select(row => Head(run.U8("video.head_lo", row), run.U8("video.head_hi", row))).ToArray();
                    }
                    return chips.Frames >= 150;
                },
                bus: b => chips = new AtariChips(b, f => f is >= 100 and < 104 ? (byte)16 : (byte)0));
            int a = result.Symbols["video.set_a"] >> 8, b = result.Symbols["video.set_b"] >> 8;
            Assert.All(titleSets!, set => Assert.Equal(b, set));
            int hud = result.Symbols["video.dli_hud"], fast = result.Symbols["video.dli_fast"], chg = result.Symbols["video.dli_chg"],
                grad = result.Symbols["video.dli_grad"];
            // update_sets() writes a vector's two bytes while DLIs read them: only the low byte may differ
            Assert.All(new[] { fast, chg, grad }, head => Assert.Equal(fast >> 8, head >> 8));
            Assert.Equal(Enumerable.Range(1, 24).Select(row => row == 1 ? hud : row is 3 or 10 ? grad : fast), titleHeads!);
            for (int row = 1; row <= 24; row++)
                Assert.Equal(row == 9 ? b : a, r.U8("video.row_set", row));
            for (int row = 2; row <= 24; row++)
                Assert.Equal(row is 9 or 10 ? chg : fast, Head(r.U8("video.head_lo", row), r.U8("video.head_hi", row)));
            var expChars = Enumerable.Range(0, 108).Select(i => r.U8("video.exp_char", i)).Where(c => c != 0).Distinct().ToList();
            Assert.Equal(70, expChars.Count);
            Assert.Equal(116, expChars.Max() + 1);
            // set B: 46 characters as set A's, 26 + 10 + 4 of font, 3 + 3 * 2, then the burst's
            var burst = Enumerable.Range(0, 36).Select(i => r.U8("video.burst_char", i)).Where(c => c != 0).Distinct().ToList();
            Assert.Equal(46 + 40 + 9, burst.Min());
            Assert.Equal(burst.Count, burst.Max() - burst.Min() + 1);
            Assert.True(burst.Max() + 1 < 128, $"LOGO_HIDDEN is {burst.Max() + 1}");

            static int Head(byte lo, byte hi) => lo | hi << 8;
        }

        [Fact]
        public void Galaxy_stars_on_the_atari_shows_the_huds_icons_on_scoring()
        {
            // SCORING's time, multiplier and lives icons (rows 12, 15 and 18, columns 4-5) are the HUD's two-character
            // icons: their set B characters hold the same bytes as hud_set's ICON_TIME, ICON_MULT and ICON_LIVES (codes
            // 86, 88 and 90, after the font), and the text after them starts at column 9. Idle input, 20 frames into
            // SCORING.
            var result = CompileGalaxyStars(Platform.Atari);
            int scoring = result.Symbols["pages.scoring"];
            AtariChips? chips = null;
            long start = -1;
            var r = Run.Of(result, maxCycles: 2500 * (long)AtariChips.FrameCycles, setup: AtariChips.Os, standIns: true,
                until: run =>
                {
                    if (start < 0 && run.Cpu.PC == scoring)
                        start = chips!.Frames;
                    return start >= 0 && chips!.Frames >= start + 20;
                },
                bus: b => chips = new AtariChips(b, _ => 0));
            Assert.True(start >= 0, "SCORING was not shown");
            int screen = r.Address("video.screen"), setB = r.Address("video.set_b"), hudSet = r.Address("video.hud_set");
            int[] rows = [12, 15, 18];
            for (int k = 0; k < 3; k++)
            {
                int cell = screen + (rows[k] - 1) * 40 + 4;
                for (int half = 0; half < 2; half++)
                {
                    int code = r.Ram.Bytes[cell + half], icon = 86 + 2 * k + half;
                    Assert.Equal(r.Ram.Bytes.AsSpan(hudSet + icon * 8, 8).ToArray(), r.Ram.Bytes.AsSpan(setB + code * 8, 8).ToArray());
                }
                Assert.Equal(0, r.Ram.Bytes[cell + 2]);
                Assert.NotEqual(0, r.Ram.Bytes[cell + 5]);
            }
        }

        [Fact]
        public void Galaxy_stars_on_the_atari_starts_the_next_galaxy_with_every_row_in_set_a()
        {
            // From galaxy 2 on, a supernova's line showed letters: GALAXY CLEAR and TIME BONUS put rows 10 and 12 in set B
            // and nothing put them back for the next galaxy. A game (fire on the title) whose first galaxy is cleared by
            // setting stars.left to 0 at frame 400; 200 frames into the next galaxy (after its GALAXY message), every
            // playfield row is in set A.
            var result = CompileGalaxyStars(Platform.Atari);
            AtariChips? chips = null;
            int cleared = 0, next = 0;
            var r = Run.Of(result, maxCycles: 1500 * (long)AtariChips.FrameCycles, setup: AtariChips.Os, standIns: true,
                until: run =>
                {
                    if (chips!.Frames == 400 && cleared == 0)
                    {
                        cleared = run.U8("score.galaxy");
                        run.Ram.Bytes[run.Address("stars.left")] = 0;
                    }
                    if (cleared != 0 && next == 0 && run.U8("score.galaxy") != cleared)
                        next = chips.Frames;
                    return next != 0 && chips.Frames >= next + 200;
                },
                bus: b => chips = new AtariChips(b, f => f is >= 100 and < 104 ? (byte)16 : (byte)0));
            Assert.Equal(cleared + 1, r.U8("score.galaxy"));
            int a = result.Symbols["video.set_a"] >> 8;
            Assert.Equal(Enumerable.Repeat(a, 24), Enumerable.Range(1, 24).Select(row => (int)r.U8("video.row_set", row)));
        }

        [Fact]
        public void Galaxy_stars_plays_its_demo_on_the_atari()
        {
            // Idle input: the title and the two pages, then the demo (from about frame 1,700), with the VBI, the DLIs, VCOUNT and the joystick
            // from AtariChips and the OS's NMI handling from its stub. The frame's timing is the harness's (no ANTIC DMA),
            // so this is the harness's known result, not a real Atari's frame for frame.
            var result = CompileGalaxyStars(Platform.Atari);
            const int frames = 2400;
            AtariChips? chips = null;
            var r = Run.Of(result, maxCycles: (frames + 10) * (long)AtariChips.FrameCycles, setup: AtariChips.Os, standIns: true,
                until: _ => chips!.Frames >= frames, bus: b => chips = new AtariChips(b, _ => 0));
            string state = $"score {r.U8("score.points", 2):X2}{r.U8("score.points", 1):X2}{r.U8("score.points"):X2}00, "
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
            // No slot ever holds two objects on overlapping rows: among the objects the last render() placed (new_page not
            // 0; one the game showed since has its slot and rows from an older render(), as the title's fliers do).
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
                            .Where(k => run.U8("sprites.new_page", k) != 0)
                            .Select(k => (Slot: run.U8("sprites.slot_of", k), From: run.U8("sprites.need_row", k), To: run.U8("sprites.last_row", k)))
                            .ToList();
                        overlaps += placed.Sum(x => placed.Count(y => !x.Equals(y) && x.Slot == y.Slot && x.From <= y.To && y.From <= x.To));
                    }
                    return chips.Frames >= 5000;
                }, bus: b => chips = new AtariChips(b, Joystick));
            Assert.Equal(0, overlaps);
        }

        [FactWhen("GROUSY_REAL", "it runs Galaxy Stars in Altirra and compares the screenshot")]
        public void Galaxy_stars_shows_its_scoring_page_in_altirra()
        {
            // An 800 with 48 KB, PAL, AltirraOS, as smashy smashy's check. SCORING is the page that stands still longest:
            // from about 23 s to 35 s after Altirra's start (the hostile icon spins and the stars' colours cycle). Altirra's
            // start takes a varying time, so one run takes shots at 25, 28, 31 and 34 s and the closest to the expected
            // shot is compared. GROUSY_UPDATE_VALIDATION=1 writes the 28 s shot.
            ScoringPageInAltirra("altirra-800-pal-scoring.png", "/hardware:800", "/memsize:48K", "/pal");
        }

        [FactWhen("GROUSY_REAL", "it runs Galaxy Stars in Altirra and compares the screenshot")]
        public void Galaxy_stars_shows_its_scoring_page_in_altirra_on_ntsc()
        {
            // The same on an 800XL with 64 KB, NTSC: the colours come from the NTSC tables.
            ScoringPageInAltirra("altirra-800xl-ntsc-scoring.png", "/hardware:800xl", "/memsize:64K", "/ntsc");
        }

        private static void ScoringPageInAltirra(string expectedName, params string[] machine)
        {
            string dir = FindValidation("all", "galaxy-stars");
            var result = CompileGalaxyStars(Platform.Atari);
            string work = Directory.CreateTempSubdirectory("grousy-real-").FullName;
            string xex = Path.Combine(work, "galaxy-stars.xex"), shot = Path.Combine(work, "altirra.png");
            File.WriteAllBytes(xex, result.File);
            string expected = Path.Combine(dir, "expected", expectedName);
            int[] seconds = [25, 28, 31, 34];
            RunAltirra(xex, string.Join(",", seconds), shot, machine);
            string[] shots = [.. seconds.Select(t => Path.Combine(work, $"altirra-{t}.png"))];
            string best = File.Exists(expected) && Environment.GetEnvironmentVariable("GROUSY_UPDATE_VALIDATION") != "1"
                ? shots.MinBy(s => Png.Difference(s, expected))!
                : shots[1];
            ExpectScreenshot(best, expected);
            Directory.Delete(work, recursive: true);   // kept when the check fails, to look at
        }
    }
}
