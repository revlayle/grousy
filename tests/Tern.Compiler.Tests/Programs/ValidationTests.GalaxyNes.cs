using Tern.Compiler;

namespace Tern.Compiler.Tests;

/// <summary>
/// Roadmap V1, Galaxy Stars on the NES: the shared logic in <c>validation/all/galaxy-stars/src/</c> with the NES front
/// end in <c>src/nes/</c>, run with <see cref="NesChips"/>.
/// </summary>
public partial class ValidationTests
{
    /// <summary>Compiled once for all its tests: its tiles are worked out at compile time, which takes about two seconds.</summary>
    private static readonly Lazy<CompileResult> GalaxyForTheNes = new(() =>
    {
        // Its own main file, which has the memory block (src/nes/main.tern).
        string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "nes", "main.tern");
        return TernCompiler.Compile(File.ReadAllText(path), Platform.ByName("nes")!, sourcePath: path);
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

    /// <summary>A .tern file's lines without the blocks of the named functions (from their first line to the first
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
        // src/nes/score.tern replaces the shared score.tern on the NES, whose CPU has no decimal mode: the same file
        // with its three BCD adds in plain Tern, and the NES's comment at the top.
        string src = Path.Combine(FindValidation("all", "galaxy-stars"), "src");
        string[] adds = ["raise_next", "add_acc", "add_once", "digit_add"], words = ["bcd_in", "bcd_carry"];
        var shared = LinesWithout(Path.Combine(src, "score.tern"), adds, words);
        var nes = LinesWithout(Path.Combine(src, "nes", "score.tern"), adds, words);
        Assert.Equal(shared, nes.SkipWhile(l => l.StartsWith("// The NES") || l.StartsWith("// with") || l.StartsWith("// Keep")));
    }

    /// <summary>A function of a .tern file, from its first line to the first line that is a closing brace.</summary>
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
        // The NES's add_once (src/nes/score.tern, with its digit_add): points += a 4-digit BCD value, stopping at
        // 999999; checked against C#.
        string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "nes", "score.tern");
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

    [Theory]
    [InlineData("ntsc")]
    [InlineData("pal")]
    public void Galaxy_stars_plays_its_demo_on_the_nes(string machine)
    {
        // With no input, the title and the pages run their time and the demo plays a galaxy: its stars are placed and
        // the demo's pilot moves the player, with no bad index and every write to the PPU in time.
        var result = GalaxyForTheNes.Value;
        int runAt = result.Symbols["demo.run"];
        long demoFrame = -1;
        var (r, chips) = RunGalaxyOnTheNes(1500, NesTiming(machine), _ => 0, (run, c) =>
        {
            if (demoFrame < 0 && run.Cpu.PC == runAt) demoFrame = c.Frame;
            return false;
        });
        output.WriteLine($"{machine}: demo from frame {demoFrame}, stars {r.U8("stars.count")}, player x {r.U16("player.x")} y {r.U8("player.y")}, the last write {chips.LastWrite:0} cycles into a vblank");
        Assert.Empty(r.IndexErrors);
        Assert.InRange(demoFrame, 300, 1200);
        Assert.True(r.U8("demo.on") != 0);
        Assert.True(r.U8("stars.count") > 0);
        CheckNesTiming(chips, NesTiming(machine));
    }
}
