using Grousy.Compiler;
using Grousy.Cpu;

namespace Grousy.Compiler.Tests;

/// <summary>
/// V1 batch 7: a program per machine that uses its hardware, written for the suite, each in
/// <c>validation/&lt;platform&gt;/&lt;program&gt;/</c>. Each runs in the test suite's emulator with the chips it needs
/// (<see cref="C64Chips"/>, <see cref="AtariChips"/>, ...) to a set frame; its known result is the memory and
/// registers then, in its <c>expected/</c> folder, and the parts that can be worked out here are checked against C#.
/// </summary>
public partial class ValidationTests
{
    public sealed class Hardware(Xunit.Abstractions.ITestOutputHelper output)
    {
        private static CompileResult CompileHardware(string platform, string program, string main = "main.grousy")
        {
            string path = Path.Combine(FindValidation(platform, program), "src", main);
            var result = GrousyCompiler.Compile(File.ReadAllText(path), new() { Platform = Platform.ByName(platform == "all" ? "c64" : platform)!, SourcePath = path });
            Assert.Empty(result.Warnings);
            return result;
        }

        /// <summary>round(base + amplitude * sin(i * TAU / n)), as the programs' const fn wave() works it out.</summary>
        private static int Wave(int i, int n, int @base, int amplitude) =>
            (int)Math.Round(@base + amplitude * Math.Sin(i * 2 * Math.PI / n), MidpointRounding.AwayFromZero);

        /// <summary>The SID's frequency value of a MIDI note on a PAL C64, as bars' const fn notes() works it out.</summary>
        private static int SidNote(int midi) => midi == 0 ? 0
            : (int)Math.Round(440 * Math.Pow(2, (midi - 69) / 12.0) * 16777216 / 985248, MidpointRounding.AwayFromZero);

        [Trait("Platform", "c64")]
        [Fact]
        public void Bars_runs_its_raster_bars_sprites_and_tune()
        {
            // The raster interrupts' chain, 8 bars 8 lines apart from the frame's top line (on a line with (line & 7) == 4), then the frame's end at
            // line 250; 200 frames, counted by that interrupt. The run stops as frame 200 starts: main has moved the
            // sprites and played the tune for frame 199, and the bars of frame 199 started at wave[199 * 2].
            const int frames = 200;
            string dir = FindValidation("c64", "bars");
            var result = CompileHardware("c64", "bars");
            var r = Run.Of(result, maxCycles: (frames + 2) * (long)C64Chips.FrameCycles,
                until: run => run.U8("frames") == frames, bus: b => new C64Chips(b, _ => 0));

            int top = Wave(199 * 2 & 255, 256, 100, 40) & 0xF8 | 4;
            for (int k = 0; k < 8; k++)
                Assert.True(top + 8 * k == r.U8("seen", k), $"bar {k}: the interrupt came on line {r.U8("seen", k)}, not {top + 8 * k}");
            Assert.All(Enumerable.Range(0, 8), k => Assert.NotEqual(3, r.U8("seen", k) & 7));    // never a bad line
            Assert.Equal(top, r.U8("top"));      // the run stops as frames becomes 200, before top moves

            // The sprites of frame 199: x = wave[t + 16i] + 44 (bit 8 in $D010), y = wave[t / 2 + 16i] / 8 + 200.
            const int t = frames - 1;
            int msb = 0;
            for (int i = 0; i < 8; i++)
            {
                int x = Wave(t + 16 * i & 255, 256, 128, 124) + 44;
                if (x > 255) msb |= 1 << i;
                Assert.Equal(x & 255, r.Ram.Bytes[0xD000 + 2 * i]);
                Assert.Equal((Wave((t >> 1) + 16 * i & 255, 256, 128, 124) >> 3) + 200, r.Ram.Bytes[0xD001 + 2 * i]);
            }
            Assert.NotEqual(0, msb);         // some sprites are past x = 255 at frame 199
            Assert.Equal(msb, r.Ram.Bytes[0xD010]);
            Assert.Equal(0xFF, r.Ram.Bytes[0xD015]);
            Assert.True(result.Variables["ball"].Address < 0x1000, "the sprite must be below $1000, where the VIC sees the character ROM");

            // The tune after 199 calls of play() (frames 1-199): a new note on calls 1, 9, 17, ..., the last on call 193.
            int[] melody = [60, 64, 67, 72, 67, 64, 60, 0, 62, 65, 69, 74, 69, 65, 62, 0];
            int[] bass = [36, 38, 41, 43];
            int lastNote = (frames - 2) / 8, lastPlayed = Enumerable.Range(0, lastNote + 1).Last(n => melody[n & 15] != 0);
            Assert.Equal(SidNote(melody[lastPlayed & 15]), r.Ram.Bytes[0xD400] | r.Ram.Bytes[0xD401] << 8);
            Assert.Equal(SidNote(bass[(lastNote & 15) >> 2]), r.Ram.Bytes[0xD407] | r.Ram.Bytes[0xD408] << 8);
            Assert.Equal(lastNote + 1 & 15, r.U8("step"));

            Expect(Path.Combine(dir, "expected", $"frame-{frames}.txt"), $"Bars after {frames} frames in the emulator",
                ("VIC $D000-$D02E", Rows(r.Ram, 0xD000, 0x2F, 0x2F, 0xFF)),
                ("SID $D400-$D418", Rows(r.Ram, 0xD400, 0x19, 0x19, 0xFF)),
                ("bar lines (seen)", Rows(r.Ram, r.Address("seen"), 8, 8, 0xFF)),
                ("screen $0400", Rows(r.Ram, 0x0400, 1000, 40, 0xFF)));
        }

        [Trait("Platform", "c64")]
        [FactWhen("GROUSY_REAL", "it runs bars in VICE and compares the screenshot")]
        public void Bars_shows_its_bars_and_sprites_in_vice()
        {
            // 12 million cycles: the autostart and about 500 frames, well after the motion stops at frame 255 (the
            // autostart's length varies by a frame or two, so a shot of the motion would not match).
            string dir = FindValidation("c64", "bars");
            string work = Directory.CreateTempSubdirectory("grousy-real-").FullName;
            string prg = Path.Combine(work, "bars.prg"), shot = Path.Combine(work, "shot.png");
            File.WriteAllBytes(prg, CompileHardware("c64", "bars").File);
            RunVice(prg, 12_000_000, shot);
            ExpectScreenshot(shot, Path.Combine(dir, "expected", "vice.png"));
            Directory.Delete(work, recursive: true);
        }

        [Trait("Platform", "c64")]
        [FactWhen("GROUSY_REAL", "it runs the stable raster example in VICE")]
        public void Stable_example_has_straight_edges_in_vice()
        {
            // Roadmap "C64 stable raster": examples/c64/stable.grousy writes each bar's colour in the horizontal blank before
            // its first line (55 + 8k, shot y 39 + 8k of VICE's 384 x 272 shot), so every line of the text area (x 32-351,
            // lines 51-250, shot y 35-234) is one colour from its left edge to its right, and the colour changes only
            // between the lines where a bar starts: no visible pixel of a bar's first line keeps the old colour, at either
            // side. With 20 cycles of nops after stable() the write moves into the text area, and every bar's first line
            // changes colour at the same x: a cycle of jitter would move it 8 pixels. Two shots at different times, so
            // different frames.
            string path = AsmTests.FindExample("stable.grousy");
            string source = File.ReadAllText(path);
            string midline = source.Replace("    c64.stable()", "    c64.stable()\n    asm {" + string.Concat(Enumerable.Repeat(" nop\n", 10)) + "}");
            Assert.NotEqual(source, midline);
            string work = Directory.CreateTempSubdirectory("grousy-real-").FullName;
            var steps = new List<int>();
            foreach (var (name, text, cycles) in new[] { ("plain", source, 6_000_000L), ("plain2", source, 6_777_777L), ("midline", midline, 6_000_000L), ("midline2", midline, 6_777_777L) })
            {
                string prg = Path.Combine(work, name + ".prg"), shot = Path.Combine(work, name + ".png");
                File.WriteAllBytes(prg, GrousyCompiler.Compile(text, new() { SourcePath = path }).File);
                RunVice(prg, cycles, shot);
                var (width, height, pixels) = Png.Read(shot);
                var changes = new List<int>();     // the x of each change in each line of the text area
                int lines = 0;
                for (int y = 35; y < 235; y++)
                {
                    var xs = Enumerable.Range(33, 319).Where(x => pixels[y * width + x] != pixels[y * width + x - 1]).ToList();
                    if (xs.Count > 0) lines++;
                    changes.AddRange(xs);
                }
                if (name.StartsWith("plain"))
                {
                    Assert.Equal(0, lines);
                    var starts = Enumerable.Range(36, 199).Where(y => pixels[y * width + 32] != pixels[(y - 1) * width + 32]);
                    Assert.Equal(Enumerable.Range(0, 25).Select(k => 39 + 8 * k), starts);
                    continue;
                }
                // The VIC-II shows one light grey pixel where a colour register is written, so a line changes at x and
                // x + 1, or once where the grey meets a light grey bar: all within 2 pixels, in every bar and both shots.
                Assert.Equal(25, lines);
                Assert.True(changes.Max() - changes.Min() <= 1, string.Join(",", changes.Distinct()));
                steps.Add(changes.Min());
            }
            Assert.Single(steps.Distinct());
            Directory.Delete(work, recursive: true);
        }

        [FactWhen("GROUSY_REAL", "it runs the raster example in VICE")]
        public void Raster_example_has_straight_edges_in_vice()
        {
            // examples/c64/raster.grousy writes each band's border colour in the horizontal blank before its first line
            // (50 + 24k, shot y 34 + 24k of VICE's 384 x 272 shot), so every line's border is one colour from the shot's
            // left edge to its right, the left and right borders beside the text area alike, and the colour changes only
            // between the lines where a band starts: no visible pixel of a band's first line keeps the old colour, at
            // either border. The text area (x 32-351 of lines 51-250, shot y 35-234) is left out. Two shots at different
            // times, so different frames.
            string path = AsmTests.FindExample("raster.grousy");
            string work = Directory.CreateTempSubdirectory("grousy-real-").FullName;
            string prg = Path.Combine(work, "raster.prg");
            File.WriteAllBytes(prg, GrousyCompiler.Compile(File.ReadAllText(path), new() { SourcePath = path }).File);
            foreach (long cycles in new[] { 6_000_000L, 6_777_777L })
            {
                string shot = Path.Combine(work, $"raster-{cycles}.png");
                RunVice(prg, cycles, shot);
                var (width, height, pixels) = Png.Read(shot);
                var colors = new List<int>();
                for (int y = 0; y < height; y++)
                {
                    var border = Enumerable.Range(0, width).Where(x => !(y is >= 35 and < 235 && x is >= 32 and < 352))
                        .Select(x => pixels[y * width + x]).Distinct().ToList();
                    Assert.True(border.Count == 1, $"shot line {y} has {border.Count} colours in its border");
                    colors.Add(border[0]);
                }
                Assert.Equal(Enumerable.Range(0, 8).Select(k => 34 + 24 * k), Enumerable.Range(1, height - 1).Where(y => colors[y] != colors[y - 1]));
            }
            Directory.Delete(work, recursive: true);
        }

        /// <summary>POKEY's divider of a MIDI note on a PAL Atari, as rainbow's const fn notes() works it out.</summary>
        private static int PokeyNote(int midi) => midi == 0 ? 0
            : (int)Math.Round(1773447 / 28.0 / (2 * 440 * Math.Pow(2, (midi - 69) / 12.0)), MidpointRounding.AwayFromZero) - 1;

        [Fact]
        public void Rainbow_runs_its_display_list_interrupts_players_and_tune()
        {
            // 200 frames with AtariChips (VCOUNT, WSYNC, the vertical blank and the display list's interrupts) and the
            // OS's NMI stub. The run stops as the vertical blank counts frame 200: main has moved the players and
            // played the tune for frame 199.
            const int frames = 200, t = frames - 1;
            string dir = FindValidation("atari", "rainbow");
            var result = CompileHardware("atari", "rainbow");
            var r = Run.Of(result, maxCycles: (frames + 3) * (long)AtariChips.FrameCycles, setup: AtariChips.Os, standIns: true,
                until: run => run.U8("frames") == frames, bus: b => new AtariChips(b, _ => 0));

            // The rainbow's DLI comes at line 39, colours 63 lines with WSYNC and makes the band's last line black with one
            // more (V1 fixes 4): it ends on line 103.
            Assert.Equal(103 / 2, r.U8("ended"));
            // lower() gave the players their lower colours at line 167; the stub copies no shadows back.
            int[] lower = [0x28, 0x48, 0x88, 0xC8];
            for (int p = 0; p < 4; p++) Assert.Equal(lower[p], r.Ram.Bytes[0xD012 + p]);

            // The players of frame 199: x on one wave, the ball drawn at its top line with a blank row above and below.
            int pm = r.Address("pm");
            int[] top = [60, 100, 140, 180];
            byte[] ball = [0, 0x3C, 0x7E, 0xFF, 0xFF, 0xFF, 0xFF, 0x7E, 0x3C, 0];
            for (int p = 0; p < 4; p++)
            {
                Assert.Equal(Wave((t << 1) + (p << 6) & 255, 256, 128, 72), r.Ram.Bytes[0xD000 + p]);
                int y = top[p] + Wave(3 * t + (p << 6) & 255, 256, 6, 6);
                Assert.Equal(y, r.U8("y", p));
                Assert.Equal(ball, r.Ram.Bytes.AsSpan(pm + 0x400 + 0x100 * p + y - 1, ball.Length).ToArray());
            }

            // play() as written, 199 calls, in C#.
            int[] melody = [60, 64, 67, 72, 67, 64, 60, 0, 62, 65, 69, 74, 69, 65, 62, 0];
            int[] bass = [48, 50, 53, 55];
            int step = 0, timer = 0, loud = 0, low = 0, audf1 = -1, audc1 = -1, audf2 = -1, audc2 = -1;
            for (int call = 0; call < t; call++)
            {
                if (loud != 0) audc1 = 0xA0 | --loud;
                if (low != 0 && (timer & 1) == 0) audc2 = 0xA0 | --low;
                if (timer != 0) { timer--; continue; }
                timer = 7;
                if (melody[step] != 0) (audf1, loud, audc1) = (PokeyNote(melody[step]), 10, 0xAA);
                if ((step & 3) == 0) (audf2, low, audc2) = (PokeyNote(bass[step >> 2]), 8, 0xA8);
                step = step + 1 & 15;
            }
            Assert.Equal([audf1, audc1, audf2, audc2], r.Ram.Bytes.AsSpan(0xD200, 4).ToArray().Select(b => (int)b));
            Assert.Equal(step, r.U8("step"));

            Expect(Path.Combine(dir, "expected", $"frame-{frames}.txt"), $"Rainbow after {frames} frames in the emulator",
                ("GTIA $D000-$D01F", Rows(r.Ram, 0xD000, 0x20, 0x20, 0xFF)),
                ("POKEY $D200-$D208", Rows(r.Ram, 0xD200, 9, 9, 0xFF)),
                ("players' memory, pm + $400 to + $7FF", Rows(r.Ram, pm + 0x400, 0x400, 32, 0xFF)),
                ("screen", Rows(r.Ram, r.Address("screen"), 640, 40, 0xFF)));
        }

        [FactWhen("GROUSY_REAL", "it runs rainbow in Altirra and compares the screenshot")]
        public void Rainbow_shows_its_rainbow_and_players_in_altirra()
        {
            // At 12 s on an 800 with 48 KB (PAL): the motion stopped at frame 255, about 5 s after the start.
            string dir = FindValidation("atari", "rainbow");
            string work = Directory.CreateTempSubdirectory("grousy-real-").FullName;
            string xex = Path.Combine(work, "rainbow.xex"), shot = Path.Combine(work, "shot.png");
            File.WriteAllBytes(xex, CompileHardware("atari", "rainbow").File);
            RunAltirra(xex, "12", shot, "/hardware:800", "/memsize:48K", "/pal");
            ExpectScreenshot(shot, Path.Combine(dir, "expected", "altirra-800-pal.png"));
            Directory.Delete(work, recursive: true);
        }

        /// <summary>Hi-res page 1 as picture's draw() leaves it, worked out here: the frame, the stripes and the rose.</summary>
        private static byte[] PicturePage()
        {
            var page = new byte[8192];
            int Line(int y) => 1024 * (y % 8) + 128 * (y / 8 % 8) + 40 * (y / 64);
            for (int y = 0; y < 160; y++) (page[Line(y)], page[Line(y) + 39]) = (0x01, 0x40);
            for (int c = 0; c < 40; c++) page[Line(0) + c] = page[Line(159) + c] = 0x7F;
            byte[] stripes = [0x2A, 0x55, 0xAA, 0xD5];
            for (int y = 6; y < 18; y++)
                for (int c = 3; c < 37; c++) page[Line(y) + c] = stripes[((y - 6) >> 2 & 3) ^ (c & 1)];
            for (int t = 0; t < 256; t++)
            {
                int x = Wave(3 * t, 256, 139, 120), y = Wave(2 * t, 256, 79, 70);
                for (int dx = 0; dx < 2; dx++) page[Line(y) + (x + dx) / 7] |= (byte)(1 << (x + dx) % 7);
            }
            return page;
        }

        [Fact]
        public void Picture_saves_its_hires_page_and_reads_it_back()
        {
            // main returns after the picture is drawn, saved as PICTURE, cleared and read back. The MLI is ProDosFiles,
            // files in memory, since grousy run's MLI does not write. The file holds the picture as C# draws it, a BIN file
            // with $2000 as its aux type (io.save), and the page has it again.
            string dir = FindValidation("apple2", "picture");
            var files = new ProDosFiles();
            var r = Run.Of(CompileHardware("apple2", "picture"), maxCycles: 10_000_000, traps: files.Traps, standIns: true);
            byte[] page = PicturePage();
            Assert.Equal(0, r.U8("error"));
            Assert.Equal(8, r.U8("parts"));
            var file = Assert.Single(files.Files);
            Assert.Equal("PICTURE", file.Key);
            Assert.Equal(6, file.Value.Type);
            Assert.Equal(0x2000, file.Value.Aux);
            Assert.Equal(page, file.Value.Bytes);
            Assert.Equal(page, r.Ram.Bytes.AsSpan(0x2000, 8192).ToArray());
            int sum = 0;
            foreach (byte b in page) sum = ((sum << 1 | sum >> 15) + b) & 0xFFFF;
            Assert.Equal(sum, r.U16("before"));
            Assert.Equal(sum, r.U16("after"));

            // The mixed screen's four text rows.
            string Row(int row) => new([.. r.Ram.Bytes.AsSpan(0x400 + 128 * (row % 8) + 40 * (row / 8), 40).ToArray().Select(c => (char)(c & 0x7F))]);
            string[] rows = [.. Enumerable.Range(20, 4).Select(Row)];
            Assert.StartsWith("GROUSY ON THE APPLE II: HI-RES, PRODOS", rows[0]);
            Assert.StartsWith("SAVED PICTURE, 8192 BYTES", rows[1]);
            Assert.StartsWith("CLEARED, READ BACK IN 8 PARTS", rows[2]);
            Assert.StartsWith($"CHECKSUM ${sum:X4}: THE SAME", rows[3]);

            Expect(Path.Combine(dir, "expected", "end.txt"), "Picture when main returns, in the emulator",
                ("MLI calls (command, error)", files.Calls.Select(c => $"{c.Command:X2} {c.Error:X2}")),
                ("text rows 20-23", rows.Select(row => row.TrimEnd())),
                ("hi-res page 1 $2000-$3FFF", Rows(r.Ram, 0x2000, 8192, 64, 0xFF)));
        }

        [Theory]
        [InlineData(0xC8, 0x46)]      // OPEN: the file is not found, so no file is open when main closes
        [InlineData(0xCA, 0x27)]      // READ: an I/O error, with the file open
        public void Picture_reports_the_prodos_error_when_the_read_back_fails(int command, int error)
        {
            // The read-back's first call with the command is the last OPEN or the first READ of a run that succeeds; it
            // fails in a second run. main shows that error, not the result of the close after it.
            var result = CompileHardware("apple2", "picture");
            var files = new ProDosFiles();
            Run.Of(result, maxCycles: 10_000_000, traps: files.Traps, standIns: true);
            int at = command == 0xC8 ? files.Calls.FindLastIndex(c => c.Command == command) : files.Calls.FindIndex(c => c.Command == command);
            files = new ProDosFiles { FailAt = at, FailError = error };
            // PRBYTE ($FDDA), which grousy run's stand-ins do not have: A as two hex digits at the cursor (BASL + CH).
            var traps = new Dictionary<int, Action<Run>>(files.Traps)
            {
                [0xFDDA] = run =>
                {
                    var b = run.Ram.Bytes;
                    foreach (char c in $"{run.Cpu.A:X2}") b[(b[0x28] | b[0x29] << 8) + b[0x24]++] = (byte)(c | 0x80);
                },
            };
            var r = Run.Of(result, maxCycles: 10_000_000, traps: traps, standIns: true);
            Assert.Equal(error, files.Calls[at].Error);
            Assert.Equal(error, r.U8("error"));
            Assert.Equal(0, r.U8("parts"));
            string row = new([.. r.Ram.Bytes.AsSpan(0x400 + 128 * 6 + 40 * 2, 40).ToArray().Select(c => (char)(c & 0x7F))]);
            Assert.StartsWith($"FAILED: PRODOS ERROR ${error:X2}", row);
        }

        [FactWhen("GROUSY_REAL", "it runs picture in AppleWin and compares the screenshot")]
        public void Picture_shows_its_picture_read_back_in_applewin()
        {
            // On an enhanced IIe, from a ProDOS disk that the program writes PICTURE to; a shot every 3 s until one matches.
            string dir = FindValidation("apple2", "picture");
            string work = Directory.CreateTempSubdirectory("grousy-real-").FullName;
            string system = Path.Combine(work, "picture.system"), disk = Path.Combine(work, "picture.po");
            File.WriteAllBytes(system, CompileHardware("apple2", "picture").File);
            RunScript(Path.Combine(FindRepositoryFolder("tests"), "tools", "apple2-disk.ps1"), system, disk);
            ExpectAppleWinScreenshot(output, disk, Path.Combine(work, "applewin"), Path.Combine(dir, "expected", "applewin-iie.png"));
            Directory.Delete(work, recursive: true);
        }

        /// <summary>One of valley's nametables as its scenery.draw() fills it, worked out here from the world's tables.</summary>
        private static byte[] ValleyNametable(bool night, int half)
        {
            // tables.hills() and tables.sky(): the ground's row and the sky's row of each of the 64 columns.
            var (b, a, k, c, m, seed) = night ? (20, 3, 3, 1, 7, 2) : (21, 2, 2, 1, 5, 1);
            int Ground(int i) => (int)Math.Round(b + a * Math.Sin(i * k * 2 * Math.PI / 64) + c * Math.Sin(i * m * 2 * Math.PI / 64), MidpointRounding.AwayFromZero);
            int Sky(int i) => (i + seed) % 4 == 0 ? 2 + (i * 7 + seed * 5) % 12 : 30;
            var table = new byte[1024];
            for (int row = 0; row < 30; row++)
                for (int column = 0; column < 32; column++)
                {
                    int i = half * 32 + column, top = Ground(i);
                    table[row * 32 + column] = (byte)(row == top ? 1 : row > top ? 2 : row == Sky(i) ? 3 : 0);
                }
            return table;
        }

        private static (Run Run, NesChips Chips) RunValley(int frames, Func<long, byte> pad)
        {
            NesChips? chips = null;
            var r = Run.Of(CompileHardware("nes", "valley"), maxCycles: (long)((frames + 10) * NesChips.Ntsc.FrameCycles),
                until: run => chips!.Frame >= frames, buttons: (_, n) => n == 1 ? pad(chips!.Frame) : (byte)0,
                bus: b => chips = new NesChips(b, NesChips.Ntsc));
            return (r, chips!);
        }

        /// <summary>The checks of valley's state that hold whatever the input: the world in the nametables and the
        /// bank, the sprites where the player and the birds are, the scroll set in vblank from the camera.</summary>
        private static void CheckValley(Run r, NesChips chips, bool night)
        {
            Assert.Equal(night ? 2 : 1, r.U8("world"));
            Assert.Equal(night ? 2 : 1, r.Nes!.SelectedBank);
            for (int half = 0; half < 2; half++)
                Assert.Equal(ValleyNametable(night, half), r.Nes.Ppu.AsSpan(0x2000 + 0x400 * half, 1024).ToArray());
            Assert.Equal(night ? 0x0F : 0x21, r.Nes.Ppu[0x3F00]);
            Assert.Equal([0xFF, 0xFF, 0xDB, 0, 0, 0, 0, 0], r.Nes.Ppu.AsSpan(16, 8).ToArray());      // bank 0's grass tile

            int camera = r.U16("camera"), px = r.U16("px"), py = r.U8("py");
            Assert.Equal(Math.Clamp(px - 120, 0, 256), camera);
            // The sprite buffer, which place_sprites() fills after each move (the PPU's copy is a frame behind).
            byte[] oam = r.Ram.Bytes.AsSpan(r.Address("nes.oam"), 256).ToArray();
            for (int i = 0; i < 4; i++)
            {
                Assert.Equal(py - 1 + (i >> 1) * 8, oam[4 * i]);
                Assert.Equal(4 + i, oam[4 * i + 1]);
                Assert.Equal(px - camera + (i & 1) * 8, oam[4 * i + 3]);
            }
            int[] birdY = [40, 64, 28];
            for (int i = 0; i < 3; i++)
            {
                int x = r.U16At("bird_x", i, 3) - camera, s = 4 * (4 + i);
                Assert.Equal(x is >= 0 and < 256 ? birdY[i] : 0xFF, oam[s]);
                if (x is >= 0 and < 256) Assert.Equal(x, oam[s + 3]);
            }

            Assert.Empty(chips.Late);
            var last = chips.Scrolls[^1];
            Assert.InRange(last.Line, -NesChips.Ntsc.VblankLines - 1, -2);
            Assert.Equal((camera >> 8, camera & 255, 0), (last.Nametable, (int)last.X, (int)last.Y));
        }

        [Fact]
        public void Valley_plays_its_demo_with_no_input()
        {
            // The demo: 60 frames still, 90 right, A (night: bank 2), 30 right and up, 60 right; 400 frames is well after.
            const int frames = 400;
            var (r, chips) = RunValley(frames, _ => 0);
            Assert.Equal(1, r.U8("demo"));
            Assert.Equal(5, r.U8("demo_step"));
            Assert.Equal(40 + 2 * (90 + 30 + 60), r.U16("px"));
            Assert.Equal(80 - 2 * 30, r.U8("py"));
            Assert.Equal(256, r.U16("camera"));
            CheckValley(r, chips, night: true);
            Expect(Path.Combine(FindValidation("nes", "valley"), "expected", $"demo-frame-{frames}.txt"), $"Valley's demo after {frames} frames in the emulator",
                ("nametable $2000", ValleyRows(r, 0x2000)),
                ("nametable $2400", ValleyRows(r, 0x2400)),
                ("palette $3F00", [Convert.ToHexString(r.Nes!.Ppu.AsSpan(0x3F00, 32))]),
                ("sprite buffer (nes.oam 0-6)", [Convert.ToHexString(r.Ram.Bytes.AsSpan(r.Address("nes.oam"), 28))]));
        }

        private static IEnumerable<string> ValleyRows(Run r, int at) =>
            Enumerable.Range(0, 32).Select(row => Convert.ToHexString(r.Nes!.Ppu.AsSpan(at + 32 * row, 32)));

        [Fact]
        public void Valley_follows_the_pad()
        {
            // From frame 30 the pad: left to the world's left edge, right to its right edge, A (night), up to the top.
            // Each part is held long enough to reach its edge, so the frames a world switch takes do not matter.
            byte Pad(long f) => f switch
            {
                >= 30 and < 60 => PadLeft,
                >= 60 and < 320 => PadRight,
                >= 330 and < 333 => PadA,
                >= 340 and < 400 => PadUp,
                _ => 0,
            };
            var (atLeft, _) = RunValley(60, Pad);
            Assert.Equal((0, 0), (atLeft.U16("px"), atLeft.U16("camera")));
            var (r, chips) = RunValley(420, Pad);
            Assert.Equal(0, r.U8("demo"));
            Assert.Equal(512 - 16, r.U16("px"));
            Assert.Equal(16, r.U8("py"));
            Assert.Equal(256, r.U16("camera"));
            CheckValley(r, chips, night: true);
        }

        [FactWhen("GROUSY_REAL", "it runs valley in Mesen and compares the screenshot")]
        public void Valley_shows_its_demo_in_mesen()
        {
            // At frame 400, after the demo: the night world, scrolled to its right half.
            string dir = FindValidation("nes", "valley");
            string work = Directory.CreateTempSubdirectory("grousy-real-").FullName;
            string nes = Path.Combine(work, "valley.nes"), shot = Path.Combine(work, "shot.png");
            File.WriteAllBytes(nes, CompileHardware("nes", "valley").File);
            RunScript(Path.Combine(FindRepositoryFolder("tests"), "tools", "mesen-shot.ps1"), nes, shot, "400");
            ExpectScreenshot(shot, Path.Combine(dir, "expected", "mesen.png"));
            Directory.Delete(work, recursive: true);
        }
    }
}
