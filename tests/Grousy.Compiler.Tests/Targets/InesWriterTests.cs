using Grousy.Compiler.Syntax;
using Grousy.Plugins;

namespace Grousy.Compiler.Tests;

/// <summary>
/// What moved out of the iNES layout's C# (decision 2026-12-20, question 241 (e)): the image's count of banks is the writer's
/// rule (<c>IFileWriter.BankCount</c>, a power of two for <c>ines</c>), and NROM's joined areas are a board field, <c>joinRom</c>.
/// </summary>
public class InesWriterTests : TempFolderTest
{
    /// <summary>The core plug-in's writers, as the compiler loads them.</summary>
    private static IEnumerable<IFileWriter> Writers => PluginLoader.PluginsFor(Targets.Nes, default).Single(p => p.Name == "core").Writers;

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(5, 8)]
    [InlineData(16, 16)]
    public void The_ines_and_crt_writers_hold_a_power_of_two_of_banks(int needed, int expected) =>
        Assert.All(Writers.Where(w => w.Name is "ines" or "crt"), w => Assert.Equal(expected, w.BankCount(needed)));

    [Fact]
    public void The_other_writers_hold_the_banks_the_program_needs() =>
        Assert.All(Writers.Where(w => w.Name is not ("ines" or "crt")), w => Assert.Equal(3, w.BankCount(3)));

    [Fact]
    public void Banks_smaller_than_16_KB_are_packed_into_the_formats_units()
    {
        var writer = Writers.Single(w => w.Name == "ines");
        byte[] Write(int size) => writer.Write(new FileImage(0xE000, [.. Enumerable.Range(0, size).Select(i => (byte)(i >> 13))], [], null));
        // One 8 KB bank fills a 16 KB unit twice, as the console sees it; four are two units.
        Assert.Equal((1, 16 + 0x4000), (Write(0x2000)[4], Write(0x2000).Length));
        Assert.Equal(2, Write(0x8000)[4]);
    }

    private const string Big = """
        data big: [u8; 17000] = [i % 251 for i in 0..17000]
        var x: u8
        fn main() {
            var p: ptr u8 = addr(big)
            x = p[0]
        }
        """;

    private const string Nrom = """{ "cartridge": { "board": "nrom", "options": [ "vertical" ] } }""";

    [Fact]
    public void Without_join_rom_a_table_larger_than_one_area_does_not_fit()
    {
        var catalog = Targets.In(_dir.FullName);
        string file = Path.Combine(_dir.FullName, "nes", Projects.PlatformFile.FileName);
        string text = File.ReadAllText(file).ReplaceLineEndings("\n");
        Assert.Contains("\"joinRom\": true,", text);
        File.WriteAllText(file, text.Replace("\"joinRom\": true,", ""));
        var nes = PlatformCatalog.From(_dir.FullName).ByName("nes")!;
        Assert.Throws<CompileError>(() => GrousyCompiler.Compile(Big, new() { Platform = nes, Build = TestTarget.Build(Big, nes, Nrom) }));
        var joined = GrousyCompiler.Compile(Big, new() { Platform = catalog.ByName("nes"), Build = TestTarget.Build(Big, catalog.ByName("nes")!, Nrom) });
        Assert.Equal(2, joined.File[4]);
    }
}
