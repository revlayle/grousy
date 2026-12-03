using Tern.Compiler;

namespace Tern.Compiler.Tests;

/// <summary>
/// Roadmap V1, Galaxy Stars on the Atari: the shared logic in <c>validation/all/galaxy-stars/src/</c> with the Atari
/// front end in <c>src/atari/</c>.
/// </summary>
public partial class ValidationTests
{
    private static CompileResult CompileGalaxyStars(Platform platform)
    {
        string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "main.tern");
        return TernCompiler.Compile(File.ReadAllText(path), platform, sourcePath: path);
    }

    [Fact]
    public void Galaxy_stars_builds_for_the_atari()
    {
        // Step 1: no warning, and the front end's aligned memory is where ANTIC can read it: the character sets on a
        // 1 KB boundary, the playfield's 24 rows inside one 4 KB block, the display list inside one 1 KB block.
        var result = CompileGalaxyStars(Platform.Atari);
        Assert.Empty(result.Warnings);
        foreach (string set in new[] { "video.set_a", "video.set_b", "video.hud_font" })
            Assert.Equal(0, result.Symbols[set] % 1024);
        int screen = result.Symbols["video.screen"], dlist = result.Symbols["video.dlist"];
        Assert.Equal(screen / 4096, (screen + 959) / 4096);
        Assert.Equal(dlist / 1024, (dlist + 39) / 1024);
    }

    [Fact]
    public void Galaxy_stars_on_the_atari_switches_message_rows_to_the_font_set()
    {
        // Set A holds each different explosion character once (70 of the art's 108, and blank), after the stars,
        // swells and specks: 116 of 128. A message's row switches to set B through the DLI at the end of the row
        // above, and back at its own end. In the title (step 1's placeholder), rows 8, 19 and 22 hold text.
        var result = CompileGalaxyStars(Platform.Atari);
        AtariChips? chips = null;
        var r = Run.Of(result, maxCycles: 60 * (long)AtariChips.FrameCycles, setup: AtariChips.Os, standIns: true,
            until: _ => chips!.Frames >= 50, bus: b => chips = new AtariChips(b, _ => 0));
        int a = result.Symbols["video.set_a"] >> 8, b = result.Symbols["video.set_b"] >> 8;
        var sets = Enumerable.Range(1, 24).Select(row => r.U8("video.row_set", row)).ToArray();
        for (int row = 1; row <= 24; row++)
            Assert.Equal(row is 8 or 19 or 22 ? b : a, sets[row - 1]);
        Assert.Equal(new[] { b, a, b, a, b, a }, Enumerable.Range(0, 6).Select(i => (int)r.U8("video.set_list", i)));
        var expChars = Enumerable.Range(0, 108).Select(i => r.U8("video.exp_char", i)).Where(c => c != 0).Distinct().ToList();
        Assert.Equal(70, expChars.Count);
        Assert.Equal(116, expChars.Max() + 1);
    }
}
