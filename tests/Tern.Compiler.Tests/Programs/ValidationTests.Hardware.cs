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
}
