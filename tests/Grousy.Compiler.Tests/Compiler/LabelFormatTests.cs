using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Label formats as data (decision 2026-12-15, "label files as data; no emulator profiles"): the built-in formats
/// are JSON files in <c>labels/</c>, a line template renders each label, and a format that names places writes a
/// label's place (architecture review finding 9).
/// </summary>
[Trait("EveryOs", "true")]
public sealed class LabelFormatTests : TempFolderTest
{
    [Fact]
    public void The_built_in_formats_are_the_five_files()
    {
        Assert.Equal(["applewin", "fceux", "mads", "mesen", "vice"], LabelFormat.BuiltIn.Keys.Order(StringComparer.Ordinal));
        Assert.Equal([".sym", "", ".lbl", ".mlb", ".vs"], LabelFormat.BuiltIn.Values.OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => f.Extension));
    }

    [Fact]
    public void Each_built_in_format_writes_its_emulators_lines()
    {
        var labels = new Dictionary<string, int> { ["main"] = 0x0810, ["util.bump"] = 0x0820 };
        Assert.Equal("al C:0810 .main\nal C:0820 .util.bump\n", LabelFormat.BuiltIn["vice"].Write(labels).ReplaceLineEndings("\n"));
        Assert.Equal("mads label table, written by Grousy\nLabel table:\n00\t0810\tmain\n00\t0820\tutil.bump\n", LabelFormat.BuiltIn["mads"].Write(labels).ReplaceLineEndings("\n"));
        Assert.Equal("; AppleWin symbols, written by Grousy\n0810 main\n0820 util.bump\n", LabelFormat.BuiltIn["applewin"].Write(labels).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void A_format_with_places_writes_each_labels_place_and_leaves_out_labels_without_one()
    {
        var labels = new Dictionary<string, int> { ["score"] = 0x0300, ["PPUCTRL"] = 0x2000, ["main"] = 0xC010, ["tiles.font"] = 0x0000 };
        LabelPlace? Place(string name, int address) => name switch
        {
            "score" => new("ram", address),
            "main" => new("prg", address - 0xC000),
            "tiles.font" => new("chr", 0x10),
            _ => null,
        };
        Assert.Equal("NesChrRom:0010:tiles_font\nNesInternalRam:0300:score\nNesPrgRom:0010:main\n",
            LabelFormat.BuiltIn["mesen"].Write(labels, Place).ReplaceLineEndings("\n"));
    }

    private LabelFormat Read(string json, string name = "mine")
    {
        string path = Path.Combine(_dir.FullName, name + ".json");
        File.WriteAllText(path, json);
        return LabelFormat.Read(path);
    }

    [Fact]
    public void A_format_is_named_after_its_file_and_its_numbers_take_their_digits()
    {
        var f = Read("""{ "extension": ".nl", "line": "${addr:X4}#{name}#{addr}", "replace": { ".": "::" } }""", "fceux-like");
        Assert.Equal("fceux-like", f.Name);
        Assert.Equal("$C00A#game::start#49162\n", f.Write(new Dictionary<string, int> { ["game.start"] = 0xC00A }).ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("[]", "E0847")]
    [InlineData("""{ "extension": ".lbl", "line": "{name}", "colour": 1 }""", "E0848")]
    [InlineData("""{ "extension": 5, "line": "{name}" }""", "E0849")]
    [InlineData("""{ "extension": ".lbl", "line": "{name}", "header": "one" }""", "E0849")]
    [InlineData("""{ "extension": ".lbl", "line": "{name}", "places": [] }""", "E0849")]
    [InlineData("""{ "extension": ".lbl" }""", "E0850")]
    [InlineData("""{ "extension": ".lbl", "line": "{address} {name}" }""", "E0851")]
    [InlineData("""{ "extension": ".lbl", "line": "{addr:X9} {name}" }""", "E0851")]
    [InlineData("""{ "extension": ".lbl", "line": "{image} {name}" }""", "E0851")]
    [InlineData("""{ "files": { "prg": "{image}.{name}.nl" }, "line": "{name}" }""", "E0851")]
    [InlineData("""{ "line": "{name}" }""", "E0850")]
    [InlineData("""{ "files": [], "line": "{name}" }""", "E0849")]
    public void Each_error_has_its_code(string json, string code)
    {
        var e = Assert.Throws<CompileError>(() => Read(json));
        Assert.Equal(code, e.Parts.Code);
        Assert.EndsWith("mine.json", e.Pos.File);
    }

    /// <summary>A package may bring its own format in its labels/ folder, and its platform.json names it.</summary>
    [Fact]
    public void A_package_names_a_format_of_its_own()
    {
        var package = Directory.CreateDirectory(Path.Combine(_dir.FullName, "vic20"));
        Directory.CreateDirectory(Path.Combine(package.FullName, "labels"));
        File.WriteAllText(Path.Combine(package.FullName, "labels", "mine.json"), """{ "extension": ".lab", "line": "{name} = ${addr:X4}" }""");
        File.WriteAllText(Path.Combine(package.FullName, "platform.json"), """
            { "name": "vic20", "title": "VIC-20", "description": "Commodore VIC-20", "cpu": "nmos6502", "load": "$1001",
              "memory": { "program": [ "$1001..=$1DFF" ] }, "file": { "writer": "prg", "extension": ".prg" }, "labels": "mine" }
            """);
        var platform = Projects.PlatformFile.Read(package.FullName);
        Assert.Equal(".lab", platform.Labels.Extension);
        Assert.Equal("main = $1010\n", platform.Labels.Write(new Dictionary<string, int> { ["main"] = 0x1010 }).ReplaceLineEndings("\n"));
    }

    /// <summary>--labels writes another emulator's label file for the same machine (decision 2026-12-15).</summary>
    [Fact]
    public void Labels_chooses_another_format_and_an_unknown_one_is_an_error()
    {
        string source = Path.Combine(_dir.FullName, "hello.grousy");
        File.WriteAllText(source, "var x: u8\nfn main() { x = 1 }\n");
        var (output, error) = (new StringWriter(), new StringWriter());
        Assert.Equal(0, Grousy.Compiler.Tools.Cli.Run(["--target", "c64", "--labels", "mads", source], output, error));
        Assert.False(File.Exists(Path.ChangeExtension(source, ".vs")));
        var lines = File.ReadAllLines(Path.ChangeExtension(source, ".lbl"));
        Assert.Equal("mads label table, written by Grousy", lines[0]);
        Assert.Contains(lines, l => l.EndsWith("\tmain"));

        error = new StringWriter();
        Assert.Equal(1, Grousy.Compiler.Tools.Cli.Run(["--target", "c64", "--labels", "nesasm", source], new StringWriter(), error));
        Assert.Equal("The C64 has no label format 'nesasm'. Use applewin, fceux, mads, mesen, vice", error.ToString().Trim());
    }

    /// <summary>A format with a file per place writes each beside the program file, named after it (FCEUX's game.nes.0.nl).</summary>
    [Fact]
    public void Fceux_labels_are_written_beside_the_image_a_file_per_bank()
    {
        string source = Path.Combine(_dir.FullName, "game.grousy");
        File.WriteAllText(source, "var x: u8\nfn main() { x = 1 }\n");
        File.WriteAllText(Path.Combine(_dir.FullName, "grousy.json"), """{ "builds": { "game": { "target": "nes", "main": "game.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }""");
        var (output, error) = (new StringWriter(), new StringWriter());
        Assert.True(Grousy.Compiler.Tools.Cli.Run(["--target", "nes", "--labels", "fceux", source], output, error) == 0, error.ToString());
        string folder = Path.Combine(_dir.FullName, "build", "game");
        var names = Directory.GetFiles(folder, "*.nl").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        Assert.Contains("game.nes.ram.nl", names);
        Assert.Contains(names, n => n is "game.nes.0.nl" or "game.nes.1.nl");
        Assert.Contains(File.ReadAllLines(Path.Combine(folder, "game.nes.ram.nl")), l => l.EndsWith("#x#", StringComparison.Ordinal));
        Assert.False(File.Exists(Path.Combine(folder, "game.mlb")));
    }
}
