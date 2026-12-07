using Tern.Compiler;

namespace Tern.Compiler.Tests;

/// <summary>
/// Roadmap V1, Galaxy Stars on the Apple II: the shared logic in <c>validation/all/galaxy-stars/src/</c> with the
/// Apple II front end in <c>src/apple2/</c>, run with <see cref="Apple2Chips"/>.
/// </summary>
public partial class ValidationTests
{
    private static CompileResult CompileGalaxyStarsForTheApple2()
    {
        // Its own main file, which has the memory block (src/apple2/main.tern).
        string path = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "apple2", "main.tern");
        return TernCompiler.Compile(File.ReadAllText(path), Platform.Apple2, sourcePath: path);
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Galaxy_stars_plays_its_demo_on_the_apple2(bool iie)
    {
        // Step 1: with no input, the title's time runs out and the demo plays a galaxy: its stars are placed and
        // the demo's pilot moves the player. On a IIe the ticks follow the vertical blank: 50 a second.
        var result = CompileGalaxyStarsForTheApple2();
        const int frames = 1200;
        Apple2Chips? chips = null;
        int runAt = result.Symbols["demo.run"], ticksAt = result.Symbols["video.frames"];
        long demoFrame = -1;
        int ticks = 0;
        byte last = 0;
        bool Done(Run run)
        {
            if (demoFrame < 0 && run.Cpu.PC == runAt) demoFrame = chips!.Frame;
            byte now = run.Ram.Bytes[ticksAt];
            if (chips!.Frame >= 300 && chips.Frame < 600) ticks += (byte)(now - last);
            last = now;
            return chips.Frame >= frames;
        }
        var r = Run.Of(result, maxCycles: (frames + 10) * (long)Apple2Chips.FrameCycles, setup: ram => Apple2Chips.Rom(ram, iie),
            standIns: true, until: Done, bus: b => chips = new Apple2Chips(b, iie, _ => 0, _ => false));
        output.WriteLine($"iie {iie}: demo from frame {demoFrame}, {ticks} ticks in frames 300-600, stars {r.U8("stars.count")}, player x {r.U16("player.x")} y {r.U8("player.y")}");
        Assert.InRange(demoFrame, 580, 700);      // the title's 500 ticks at 60 Hz are 600 frames
        Assert.True(r.U8("demo.on") != 0);
        Assert.True(r.U8("stars.count") > 0);
        if (iie)
            Assert.Equal(250, ticks);
    }
}
