using System.Text.Json;
using System.Text.Json.Nodes;
using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// A platform package's description, <c>platform.json</c> (roadmap "P1: Platform packages"; decision 2026-12-14,
/// "platform packages: the description and grousy run"): the four built-in platforms are read from theirs, every
/// error in one is reported at its place, and the published schema (<c>schema/platform-1.json</c>) accepts them.
/// </summary>
[Trait("EveryOs", "true")]
public sealed class PlatformFileTests : TempFolderTest
{
    /// <summary>The built-in platforms are the packages in platforms/ next to the compiler, in the order the help lists them.</summary>
    [Fact]
    public void The_built_in_platforms_are_read_from_their_packages()
    {
        Assert.Equal(["c64", "atari", "apple2", "nes"], Targets.All.Select(p => p.Name));
        foreach (var p in Targets.All)
        {
            Assert.Equal(Path.Combine(AppContext.BaseDirectory, "platforms", p.Name), p.Folder);
            Assert.Equal("1.0.0", p.Version);
        }
        Assert.Equal("c64, atari, apple2 or nes", Targets.Catalog.Names);
        Assert.Equal("c64", Targets.Default.Name);
    }

    /// <summary>The facts each built-in platform had as C# before P1 (Platform.cs at 399e3bc), now from its platform.json.</summary>
    [Fact]
    public void Each_built_in_platform_has_the_facts_it_had_in_csharp()
    {
        var c64 = Targets.C64;
        Assert.Equal(("C64", "Commodore 64", 0x0801, 12, 0x9FFF), (c64.Title, c64.Description, c64.LoadAddress, c64.Header.Length, c64.RamEnd));
        Assert.Equal([0x0B, 0x08, 0x0A, 0x00, 0x9E, 0x32, 0x30, 0x36, 0x31, 0x00, 0x00, 0x00], c64.Header);
        Assert.Equal("BASIC line", c64.HeaderName);
        Assert.Equal([(0x02, 0x8F), (0xFB, 0xFE)], c64.ZeroPage);
        Assert.Equal(9, c64.VolatileAreas.Length);
        Assert.Equal((0xD000, 0xDFFF), c64.VolatileAreas[^1]);
        Assert.Equal([(0xA000, 0xBFFF), (0xD000, 0xFFFF)], c64.Rom);
        Assert.Same(CharEncoding.Petscii, c64.DefaultEncoding);
        Assert.Same(OutputFormat.Prg, c64.Format);
        Assert.Equal((".prg", ".prg"), (c64.FileExtension, c64.BinaryExtension));
        Assert.Equal("vice", c64.Labels.Name);
        Assert.Equal("c64", c64.MachineName);
        Assert.Null(c64.VariableRam);

        var atari = Targets.Atari;
        Assert.Equal((0x2000, 0, 0xBC1F, ".xex"), (atari.LoadAddress, atari.Header.Length, atari.RamEnd, atari.FileExtension));
        Assert.Equal([(0x80, 0xFF)], atari.ZeroPage);
        Assert.Same(CharEncoding.Atascii, atari.DefaultEncoding);
        Assert.Equal("mads", atari.Labels.Name);
        Assert.Equal([(0xC000, 0xFFFF)], atari.Rom);

        var apple2 = Targets.Apple2;
        Assert.Equal((0x2000, 0xBEFF, ".system", ".bin"), (apple2.LoadAddress, apple2.RamEnd, apple2.FileExtension, apple2.BinaryExtension));
        Assert.Equal([(0x50, 0xFF), (0x00, 0x1F)], apple2.ZeroPage);
        Assert.Same(OutputFormat.ProDosSystem, apple2.Format);
        Assert.Same(OutputFormat.Raw, apple2.PlainFormat);
        Assert.Equal("applewin", apple2.Labels.Name);

        var nes = Targets.Nes;
        Assert.Equal((Grousy.Cpu.CpuVariant.Ricoh2A03, 0x8000, 0x07FF, true), (nes.Cpu, nes.LoadAddress, nes.RamEnd, nes.CartridgeRequired));
        Assert.Equal((0x0200, 0x07FF), nes.VariableRam);
        Assert.Null(nes.DefaultEncoding);
        Assert.Empty(nes.Rom);
        Assert.Equal(["nrom", "uxrom", "mmc1"], nes.Boards.Select(b => b.Name));
        Assert.Same(OutputFormat.Ines, nes.Format);
        Assert.Equal("mesen", nes.Labels.Name);
    }

    private const string Valid = """
        {
          "$schema": "https://grousy.dev/schema/platform-1.json",
          "name": "vic20", "title": "VIC-20", "description": "Commodore VIC-20", "cpu": "nmos6502", "load": "$1001",
          "memory": { "program": [ "$1001..=$1DFF" ], "zeropage": [ "$02..=$8F" ] },
          "file": { "writer": "prg", "extension": ".prg" }, "labels": "vice"
        }
        """;

    private Platform Read(string text, string folder = "vic20")
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.FullName, folder));
        File.WriteAllText(Path.Combine(dir.FullName, PlatformFile.FileName), text);
        return PlatformFile.Read(dir.FullName);
    }

    [Fact]
    public void A_package_of_data_alone_is_a_platform()
    {
        var p = Read(Valid);
        Assert.Equal(("vic20", "VIC-20", 0x1001, 0x1DFF), (p.Name, p.Title, p.LoadAddress, p.RamEnd));
        Assert.Empty(p.Header);
        Assert.Null(p.DefaultEncoding);
        Assert.Null(p.MachineName);
        Assert.Null(p.Version);
    }

    /// <summary>
    /// The run section's memory at start and idle input (spec 13 "Platform packages"): a range filled with a byte, a list
    /// of bytes from an address, idle input written after the start; and the help's texts.
    /// </summary>
    [Fact]
    public void The_run_section_gives_memory_at_start_idle_input_and_the_help()
    {
        var p = Read(Valid.Replace("\"labels\": \"vice\"", """
            "labels": "vice",
            "run": {
              "machine": "c64",
              "start": { "$1000..=$1002": "$AA", "$2000": [ "$01", "$02" ], "$3000": "$01" },
              "idle": { "$3000": "$05" },
              "help": { "screen": "$1E00 on the VIC-20", "idle": "nothing pressed", "unmodelled": "VIC" }
            }
            """));
        Assert.Equal(("$1E00 on the VIC-20", "nothing pressed", "VIC"), (p.Run.ScreenHelp, p.Run.IdleHelp, p.Run.Unmodelled));
        var ram = new Grousy.Cpu.Ram();
        var machine = Tools.Machine.For(p);
        machine.Start(ram);
        Assert.Equal([0xAA, 0xAA, 0xAA, 0x00], ram.Bytes[0x1000..0x1004]);
        Assert.Equal([0x01, 0x02], ram.Bytes[0x2000..0x2002]);
        Assert.Equal(0x05, ram.Bytes[0x3000]);
        Assert.Equal(("$1E00 on the VIC-20", "nothing pressed", "VIC"), (machine.ScreenHelp, machine.IdleInput, machine.UnmodelledChips));
    }

    /// <summary>
    /// The run section's text screen, which <c>--screen</c> reads: at an address or through a pointer, rows that follow
    /// each other or at their own addresses, and each screen code's character ('#' for codes the package does not give).
    /// </summary>
    [Fact]
    public void The_run_section_gives_the_text_screen()
    {
        Platform WithScreen(string screen) => Read(Valid.Replace("\"labels\": \"vice\"", $$"""
            "labels": "vice", "run": { "machine": "c64", "screen": {{screen}} }
            """));
        var ram = new Grousy.Cpu.Ram();
        "AB C".Select((c, i) => (c, i)).ToList().ForEach(x => ram.Bytes[0x1E00 + x.i] = (byte)(x.c == ' ' ? 0x20 : x.c - 'A' + 1));
        ram.Bytes[0x1E03] = 0x7F;
        ram.Bytes[0x1F00] = 0x02;

        var plain = Tools.Machine.For(WithScreen("""{ "address": "$1E00", "columns": 4, "rows": 2, "chars": { "$01": "AB", "$20": " " } }"""));
        Assert.Equal((0x1E00, 4, 2), plain.Screen(ram));
        Assert.Equal(["AB #", "####"], plain.ScreenText(ram));     // code 0 has no character here

        ram.Bytes[0x58] = 0x00;
        ram.Bytes[0x59] = 0x1F;
        var pointed = Tools.Machine.For(WithScreen("""{ "pointer": "$58", "columns": 1, "rows": 2, "rowAddresses": [ "$1F00", "$1E00" ], "chars": { "$01": "AB" } }"""));
        Assert.Equal((0x1F00, 1, 2), pointed.Screen(ram));
        Assert.Equal(["B", "A"], pointed.ScreenText(ram));
    }

    /// <summary>
    /// The built-in packages' screen tables give each of the 256 codes the character the machines' C# gave it before the
    /// tables (P1 step 10): the C64's upper-case set, the Atari's internal codes, the Apple II's normal, inverse and
    /// flashing codes, each reversed or inverse code as the plain one.
    /// </summary>
    [Fact]
    public void The_built_in_screen_tables_match_the_machines_characters()
    {
        static char C64(int code) => (code & 0x7F) switch
        {
            0 => '@', >= 1 and <= 26 and var c => (char)('A' + c - 1), 27 => '[', 28 => '\\', 29 => ']', 30 => '^', 31 => '<',
            >= 32 and < 64 and var c => (char)c, _ => '#',
        };
        static char Atari(int code) => (code & 0x7F) switch
        {
            < 0x40 and var c => (char)(c + 0x20), >= 0x61 and <= 0x7A and var c => (char)c, 0x7C => '|', _ => '#',
        };
        static char Apple2(int code)
        {
            int c = code & 0x7F;
            if (code < 0x80) c &= 0x3F;
            return c switch { < 0x20 => (char)(c + 0x40), < 0x7F => (char)c, _ => '#' };
        }
        foreach (var (platform, chars) in new (Platform, Func<int, char>)[] { (Targets.C64, C64), (Targets.Atari, Atari), (Targets.Apple2, Apple2) })
            Assert.Equal(Enumerable.Range(0, 256).Select(chars), platform.Run.Screen!.Chars);
    }

    /// <summary>Each error of platform.json, with its code and the place it names (a field's value, or its name).</summary>
    [Theory]
    [InlineData("[]", "E0826", 1, 1)]
    [InlineData("""|"colour": 1|""", "E0827", 0, 0)]
    [InlineData("""{ "name": "vic20" }""", "E0828", 1, 1)]
    [InlineData("""|"title": 5|""", "E0846", 0, 0)]
    [InlineData("""|"cartridgeRequired": "yes"|""", "E0829", 0, 0)]
    [InlineData("""|"load": "0801"|""", "E0830", 0, 0)]
    [InlineData("""|"memory": { "program": [ "$1001..$1DFF" ] }|""", "E0831", 0, 0)]
    [InlineData("""|"memory": { "program": [ "$1DFF..=$1001" ] }|""", "E0845", 0, 0)]
    [InlineData("""|"cpu": "z80"|""", "E0832", 0, 0)]
    [InlineData("""|"encoding": "ebcdic"|""", "E0832", 0, 0)]
    [InlineData("""|"file": { "writer": "tap", "extension": ".tap" }|""", "E0832", 0, 0)]
    [InlineData("""|"labels": "fceux"|""", "E0832", 0, 0)]
    [InlineData("""|"boards": [ "magicdesk" ]|""", "E0832", 0, 0)]
    [InlineData("""|"run": { "machine": "vic20" }|""", "E0832", 0, 0)]
    [InlineData("""|"name": "VIC20"|""", "E0833", 0, 0)]
    [InlineData("""|"name": "vic"|""", "E0843", 0, 0)]
    [InlineData("""|"memory": { "program": [ "$1001..=$1DFF" ], "chr": [ "$0000..=$1FFF" ] }|""", "E0834", 0, 0)]
    [InlineData("""|"$schema": "https://grousy.dev/schema/platform-2.json"|""", "E0835", 0, 0)]
    [InlineData("""|"header": { "bytes": [ "$100" ] }|""", "E0837", 0, 0)]
    [InlineData("""|"memory": { "zeropage": [ "$02..=$8F" ] }|""", "E0838", 0, 0)]
    [InlineData("""|"memory": { "program": [ "$1200..=$1DFF" ] }|""", "E0844", 0, 0)]
    [InlineData("""|"header": { "size": 2 }|""", "E0839", 0, 0)]
    [InlineData("""|"file": { "writer": "prg", "extension": ".prg", "mode": 1 }|""", "E0840", 0, 0)]
    [InlineData("""|"run": { "rom": { } }|""", "E0841", 0, 0)]
    [InlineData("""|"file": { "writer": "prg" }|""", "E0842", 0, 0)]
    [InlineData("""|"run": { "start": [ "$01" ] }|""", "E0846", 0, 0)]
    [InlineData("""|"run": { "start": { "$0400": "$100" } }|""", "E0837", 0, 0)]
    [InlineData("""|"run": { "idle": { "$0401..=$0400": "$00" } }|""", "E0845", 0, 0)]
    [InlineData("""|"run": { "start": { "$0400..=$0401": [ "$01", "$02" ] } }|""", "E0862", 0, 0)]
    [InlineData("""|"run": { "start": { "0400": "$01" } }|""", "E0863", 0, 0)]
    [InlineData("""|"run": { "help": { "colour": "blue" } }|""", "E0841", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23, "colour": 1 } }|""", "E0841", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23, "chars": { "$F0": "ABCDEFGHIJKLMNOPQ" } } }|""", "E0865", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22 } }|""", "E0866", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 2, "rowAddresses": [ "$1E00" ] } }|""", "E0867", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 0, "rows": 23 } }|""", "E0868", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22.5, "rows": 23 } }|""", "E0868", 0, 0)]
    public void Each_error_has_its_code(string text, string code, int line, int column)
    {
        // "|field: value|" replaces that field of the valid description, or adds it.
        if (text.StartsWith('|'))
        {
            var field = JsonNode.Parse("{" + text.Trim('|') + "}")!.AsObject().First();
            var json = JsonNode.Parse(Valid)!.AsObject();
            json[field.Key] = field.Value?.DeepClone();
            text = json.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
        var e = Assert.Throws<CompileError>(() => Read(text));
        Assert.Equal(code, e.Parts.Code);
        Assert.EndsWith(PlatformFile.FileName, e.Pos.File);
        if (line > 0) Assert.Equal((line, column), (e.Pos.Line, e.Pos.Column));
    }

    [Fact]
    public void Every_error_in_the_file_is_reported()
    {
        var e = Assert.Throws<CompileError>(() => Read("""{ "name": "vic20", "title": 1, "cpu": "z80", "load": "x", "memory": { }, "file": { "writer": "prg", "extension": ".prg" }, "labels": "vice" }"""));
        Assert.Equal(["E0828", "E0846", "E0832", "E0830", "E0838"], e.All.Select(x => x.Parts.Code));
    }

    [Fact]
    public void The_schema_accepts_the_built_in_packages_and_names_the_fields_the_compiler_reads()
    {
        string root = ProjectSchemaTests.Root();
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "schema", "platform-1.json")))!.AsObject();
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip };
        foreach (var folder in Directory.GetDirectories(Path.Combine(root, "platforms")))
        {
            var errors = new JsonSchema(schema).Errors(JsonNode.Parse(File.ReadAllText(Path.Combine(folder, PlatformFile.FileName)), documentOptions: options));
            Assert.True(errors.Count == 0, $"{folder}: {string.Join(", ", errors)}");
        }
        Assert.True(new JsonSchema(schema).Accepts(JsonNode.Parse(Valid)));
        Assert.False(new JsonSchema(schema).Accepts(JsonNode.Parse(Valid.Replace("\"$1001\"", "\"0801\""))));
        Assert.EndsWith($"platform-{PlatformFile.Version}.json", (string)schema["$id"]!);
    }
}
