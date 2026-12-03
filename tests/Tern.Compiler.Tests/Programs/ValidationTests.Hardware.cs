using Tern.Compiler;
using Tern.Cpu;

namespace Tern.Compiler.Tests;

/// <summary>
/// V1 batch 7: a program per machine that uses its hardware, written for the suite, each in
/// <c>validation/&lt;platform&gt;/&lt;program&gt;/</c>. Each runs in the test suite's emulator with the chips it needs
/// (<see cref="C64Chips"/>, <see cref="AtariChips"/>, ...) to a set frame; its known result is the memory and
/// registers then, in its <c>expected/</c> folder, and the parts that can be worked out here are checked against C#.
/// </summary>
public partial class ValidationTests
{
    private static CompileResult CompileHardware(string platform, string program, string main = "main.tern")
    {
        string path = Path.Combine(FindValidation(platform, program), "src", main);
        var result = TernCompiler.Compile(File.ReadAllText(path), Platform.ByName(platform == "all" ? "c64" : platform)!, sourcePath: path);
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
        // The raster interrupts' chain, 8 bars 6 lines apart from the frame's top line, then the frame's end at
        // line 250; 200 frames, counted by that interrupt. The run stops as frame 200 starts: main has moved the
        // sprites and played the tune for frame 199, and the bars of frame 199 started at wave[199 * 2].
        const int frames = 200;
        string dir = FindValidation("c64", "bars");
        var result = CompileHardware("c64", "bars");
        var r = Run.Of(result, maxCycles: (frames + 2) * (long)C64Chips.FrameCycles,
            until: run => run.U8("frames") == frames, bus: b => new C64Chips(b, _ => 0));

        int top = Wave(199 * 2 & 255, 256, 110, 40);
        for (int k = 0; k < 8; k++)
            Assert.True(top + 6 * k == r.U8("seen", k), $"bar {k}: the interrupt came on line {r.U8("seen", k)}, not {top + 6 * k}");
        Assert.Equal(top, r.U8("top"));      // the run stops as frames becomes 200, before top moves

        // The sprites of frame 199: x = wave[t + 8i] + 48 (bit 8 in $D010), y = wave[t / 2 + 16i] / 4 + 160.
        const int t = frames - 1;
        int msb = 0;
        for (int i = 0; i < 8; i++)
        {
            int x = Wave(t + 8 * i & 255, 256, 100, 100) + 48;
            if (x > 255) msb |= 1 << i;
            Assert.Equal(x & 255, r.Ram.Bytes[0xD000 + 2 * i]);
            Assert.Equal((Wave((t >> 1) + 16 * i & 255, 256, 100, 100) >> 2) + 160, r.Ram.Bytes[0xD001 + 2 * i]);
        }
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
    [FactWhen("TERN_REAL", "it runs bars in VICE and compares the screenshot")]
    public void Bars_shows_its_bars_and_sprites_in_vice()
    {
        // 12 million cycles: the autostart and about 500 frames, well after the motion stops at frame 255 (the
        // autostart's length varies by a frame or two, so a shot of the motion would not match).
        string dir = FindValidation("c64", "bars");
        string work = Directory.CreateTempSubdirectory("tern-real-").FullName;
        string prg = Path.Combine(work, "bars.prg"), shot = Path.Combine(work, "shot.png");
        File.WriteAllBytes(prg, CompileHardware("c64", "bars").File);
        RunVice(prg, 12_000_000, shot);
        ExpectScreenshot(shot, Path.Combine(dir, "expected", "vice.png"));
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

        // The rainbow's DLI comes at line 39 and colours 64 lines with WSYNC, then one more: it ends on line 104.
        Assert.Equal(104 / 2, r.U8("ended"));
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

    [FactWhen("TERN_REAL", "it runs rainbow in Altirra and compares the screenshot")]
    public void Rainbow_shows_its_rainbow_and_players_in_altirra()
    {
        // At 12 s on an 800 with 48 KB (PAL): the motion stopped at frame 255, about 5 s after the start.
        string dir = FindValidation("atari", "rainbow");
        string work = Directory.CreateTempSubdirectory("tern-real-").FullName;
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
        // files in memory, since tern run's MLI does not write. The file holds the picture as C# draws it, a BIN file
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
        Assert.StartsWith("TERN ON THE APPLE II: HI-RES, PRODOS", rows[0]);
        Assert.StartsWith("SAVED PICTURE, 8192 BYTES", rows[1]);
        Assert.StartsWith("CLEARED, READ BACK IN 8 PARTS", rows[2]);
        Assert.StartsWith($"CHECKSUM ${sum:X4}: THE SAME", rows[3]);

        Expect(Path.Combine(dir, "expected", "end.txt"), "Picture when main returns, in the emulator",
            ("MLI calls (command, error)", files.Calls.Select(c => $"{c.Command:X2} {c.Error:X2}")),
            ("text rows 20-23", rows.Select(row => row.TrimEnd())),
            ("hi-res page 1 $2000-$3FFF", Rows(r.Ram, 0x2000, 8192, 64, 0xFF)));
    }

    [FactWhen("TERN_REAL", "it runs picture in AppleWin and compares the screenshot")]
    public void Picture_shows_its_picture_read_back_in_applewin()
    {
        // On an enhanced IIe, from a ProDOS disk that the program writes PICTURE to; a shot every 3 s until one matches.
        string dir = FindValidation("apple2", "picture");
        string work = Directory.CreateTempSubdirectory("tern-real-").FullName;
        string system = Path.Combine(work, "picture.system"), disk = Path.Combine(work, "picture.po");
        File.WriteAllBytes(system, CompileHardware("apple2", "picture").File);
        RunScript(Path.Combine(FindRepositoryFolder("tests"), "tools", "apple2-disk.ps1"), system, disk);
        ExpectAppleWinScreenshot(disk, Path.Combine(work, "applewin"), Path.Combine(dir, "expected", "applewin-iie.png"));
        Directory.Delete(work, recursive: true);
    }
}
