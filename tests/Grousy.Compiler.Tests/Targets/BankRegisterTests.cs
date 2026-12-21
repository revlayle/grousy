using Grousy.Compiler.Syntax;
using Grousy.Compiler.Semantics;
using Grousy.Plugins;
using Grousy.Plugins.Nes;

namespace Grousy.Compiler.Tests;

/// <summary>
/// A board's bank register in <c>grousy run</c> (decision 2026-12-20, question 241 (f)): <c>run</c> in <c>platform.json</c>, one of
/// two data forms (a write under a mask, an access whose offset is the bank) or a plug-in's model (<c>nes.mmc1</c>), and each error.
/// </summary>
public class BankRegisterTests : TempFolderTest
{
    private const string Build = """{ "cartridge": { "board": "uxrom", "options": [ "vertical" ] }, "memory": { "banks": { "levels": "$8000..=$BFFF" } } }""";

    /// <summary>Two banks whose run() has the same shape at $8000, and a select that writes the bank to $8000 (a 0 or 1 is there in both).</summary>
    private string Write()
    {
        File.WriteAllText(Path.Combine(_dir.FullName, "level1.grousy"), "fn run() -> u8 using A { return 11 }\n");
        File.WriteAllText(Path.Combine(_dir.FullName, "level2.grousy"), "fn run() -> u8 using A { return 22 }\n");
        return Path.Combine(_dir.FullName, "main.grousy");
    }

    private const string Main = """
        import level1 @ levels[0]
        import level2 @ levels[1]
        var a: u8
        var b: u8
        asm fn select(n: u8 using A) {
            sta $8000
            rts
        }
        fn main() {
            select(0)
            a = level1.run()
            select(1)
            b = level2.run()
        }
        """;

    [Fact]
    public void The_nes_boards_name_their_bank_registers()
    {
        var boards = Targets.Nes.Boards.ToDictionary(b => b.Name);
        Assert.Null(boards["nrom"].Run);
        Assert.Equal(new AddressRange(0x8000, 0xFFFF), boards["uxrom"].Run!.Write);
        Assert.Equal(0x0F, boards["uxrom"].Run!.Mask);
        Assert.Equal("nes.mmc1", boards["mmc1"].Run!.Model!.Name);
        Assert.IsType<NesPlugin>(PluginLoader.PluginsFor(Targets.Nes, default).Single(p => p.BankModels.Count > 0));
    }

    [Fact]
    public void The_boards_write_form_selects_the_bank_the_run_shows()
    {
        string path = Write();
        var r = Run.Program(Main, sourcePath: path, platform: Targets.Nes, build: Build);
        Assert.Equal(11, r.U8("a"));
        Assert.Equal(22, r.U8("b"));
        Assert.Equal(1, r.Nes!.SelectedBank);
    }

    [Fact]
    public void The_run_follows_the_boards_mask_not_the_mapper()
    {
        string path = Write();
        var catalog = Targets.In(Path.Combine(_dir.FullName, "packages"));
        Edit(catalog, "\"run\": { \"write\": \"$8000..=$FFFF\", \"mask\": \"$0F\" }", "\"run\": { \"write\": \"$8000..=$FFFF\", \"mask\": \"$00\" }");
        catalog = PlatformCatalog.From(Path.Combine(_dir.FullName, "packages"));
        var r = Run.Program(Main, sourcePath: path, platform: catalog.ByName("nes"), build: Build);
        // The mask keeps bank 0 at $8000, so level2.run's address runs level1's code.
        Assert.Equal(11, r.U8("b"));
        Assert.Equal(0, r.Nes!.SelectedBank);
    }

    [Fact]
    public void The_access_form_selects_the_bank_its_offset_gives()
    {
        var model = new BankRun { Access = new AddressRange(0xD500, 0xD57F) }.DataModel()!;
        var register = model.Start(new BankStart(8, [new BankWindow(0xA000, 0xBFFF)]));
        Assert.Equal((0xD500, 0xD57F), (register.First, register.Last));
        Assert.Equal(0, register.BankAt(0xA000));
        Assert.True(register.Read(0xD503, -1));
        Assert.Equal(3, register.BankAt(0xBFFF));
        Assert.Equal(-1, register.BankAt(0x8000));
        Assert.False(register.Write(0xD503, 0x55, -1));     // the same bank: nothing changes
        Assert.True(register.Write(0xD50A, 0, -1));          // 10 of 8 banks
        Assert.Equal(2, register.BankAt(0xA000));
        Assert.Null(register.Line("mirroring"));
    }

    [Fact]
    public void The_write_form_selects_the_bank_written_under_its_mask()
    {
        var register = new BankRun { Write = new AddressRange(0x8000, 0xFFFF), Mask = 0x0F }.DataModel()!.Start(new BankStart(16, [new BankWindow(0x8000, 0xBFFF)]));
        Assert.False(register.Read(0x8000, -1));
        Assert.True(register.Write(0xC123, 0xF5, -1));
        Assert.Equal(5, register.BankAt(0x8000));
        Assert.Equal(-1, register.BankAt(0xC000));
    }

    /// <summary>The NES's platform.json in <paramref name="catalog"/>'s folder, with <paramref name="from"/> replaced.</summary>
    private static string Edit(PlatformCatalog catalog, string from, string to)
    {
        string file = Path.Combine(catalog.ByName("nes")!.Folder, Projects.PlatformFile.FileName);
        string text = File.ReadAllText(file).ReplaceLineEndings("\n");
        Assert.Contains(from, text);
        File.WriteAllText(file, text.Replace(from, to));
        return file;
    }

    [Theory]
    [InlineData("{ \"write\": \"$8000..=$FFFF\", \"access\": \"$8000..=$800F\" }", "E0926")]
    [InlineData("{ \"mask\": \"$0F\" }", "E0926")]
    [InlineData("{ \"access\": \"$8000..=$800F\", \"mask\": \"$0F\" }", "E0926")]
    [InlineData("{ \"write\": \"$8000..=$FFFF\", \"bits\": 4 }", "E0884")]
    [InlineData("7", "E0846")]
    public void Run_errors_in_platform_json(string run, string expected)
    {
        var catalog = Targets.In(_dir.FullName);
        string file = Edit(catalog, "\"run\": { \"write\": \"$8000..=$FFFF\", \"mask\": \"$0F\" }", $"\"run\": {run}");
        var e = Assert.Throws<CompileError>(() => Projects.PlatformFile.Read(Path.GetDirectoryName(file)!));
        Assert.Equal(expected, e.Parts.Code);
    }

    [Fact]
    public void A_run_on_a_board_without_banks_is_an_error()
    {
        var catalog = Targets.In(_dir.FullName);
        string file = Edit(catalog, "\"file\": { \"writer\": \"ines\", \"extension\": \".nes\", \"settings\": { \"mapper\": 0 } },",
            "\"file\": { \"writer\": \"ines\", \"extension\": \".nes\", \"settings\": { \"mapper\": 0 } },\n      \"run\": { \"access\": \"$8000..=$800F\" },");
        var e = Assert.Throws<CompileError>(() => Projects.PlatformFile.Read(Path.GetDirectoryName(file)!));
        Assert.Equal("E0927", e.Parts.Code);
        Assert.Equal("'boards.nrom.run' selects banks, and the board has no 'banks' to show them in. Add \"banks\", or remove \"run\"", e.Description);
    }

    [Fact]
    public void A_bank_model_no_plug_in_provides_is_an_error_at_its_name()
    {
        var catalog = Targets.In(_dir.FullName);
        string file = Edit(catalog, "\"run\": \"nes.mmc1\"", "\"run\": \"nes.mmc3\"");
        var nes = Projects.PlatformFile.Read(Path.GetDirectoryName(file)!);
        var e = Assert.Throws<CompileError>(() => PluginLoader.BankModel(nes, nes.Boards.Single(b => b.Name == "mmc1")));
        Assert.Equal("E0928", e.Parts.Code);
        Assert.Equal("Unknown bank model 'nes.mmc3' in 'boards.mmc1.run'. Use 'nes.mmc1', or a data form", e.Description);
        Assert.Throws<CompileError>(() => PluginLoader.CheckForInstall(nes));
    }
}
