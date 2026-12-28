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
        Assert.Equal("prg", c64.Writer!.Name);
        Assert.Equal((".prg", ".prg"), (c64.FileExtension, c64.BinaryExtension));
        Assert.Equal("vice", c64.Labels.Name);
        Assert.Null(c64.Run.Devices);
        Assert.Null(c64.Plugin);
        Assert.False(c64.Run.LoadsFile);
        Assert.True(Targets.Apple2.Run.LoadsFile);
        Assert.Equal("nes.devices", Targets.Nes.Run.Devices!.Name);
        Assert.Equal("Grousy.Plugins.Nes.dll", Path.GetFileName(Targets.Nes.Plugin!.Name));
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
        Assert.Equal(("prodos", "raw"), (apple2.Writer!.Name, apple2.PlainWriter!.Name));
        Assert.Equal("applewin", apple2.Labels.Name);

        var nes = Targets.Nes;
        Assert.Equal((Grousy.Cpu.CpuVariant.Ricoh2A03, 0x8000, 0x07FF, true), (nes.Cpu, nes.LoadAddress, nes.RamEnd, nes.CartridgeRequired));
        Assert.Equal((0x0200, 0x07FF), nes.VariableRam);
        Assert.Null(nes.DefaultEncoding);
        Assert.Empty(nes.Rom);
        Assert.Equal(["nrom", "uxrom", "mmc1"], nes.Boards.Select(b => b.Name));
        // No program file of its own (question 242 (c)): each board names the iNES writer.
        Assert.Null(nes.Writer);
        Assert.All(nes.Boards, b => Assert.Equal(("ines", ".nes"), (b.Writer!.Name, b.FileExtension)));
        Assert.Equal("mesen", nes.Labels.Name);
    }

    /// <summary>The NES's boards from its platform.json (P1 item 12): the values the boards had as C# objects before.</summary>
    [Fact]
    public void The_nes_boards_are_read_from_its_description()
    {
        var boards = Targets.Nes.Boards.ToDictionary(b => b.Name);
        string Facts(Board b) => $"{string.Join(" ", b.CodeAreas)}; {string.Join(" ", b.BankWindows.Select(w => $"{w.Area} x{w.Max}"))}; ram {b.WorkRam}; module {b.BankModule}; tail {b.BankTail}; " +
            $"mapper {b.FileSettings["mapper"]}; chr {(b.Rules.ForbiddenKind("chr") is null ? "rom" : "ram")}; writer {b.Writer?.Name ?? "-"}; " +
            string.Join(" ", b.Options.Select(g => $"{g.Name}{(g.Required ? "!" : "")}: " + string.Join(",", g.Options.Select(o => $"{o.Name}={o.Settings["mirroring"]}"))));
        Assert.Equal("$C000-$FFFF $8000-$BFFF; ; ram ; module ; tail 0; mapper 0; chr rom; writer ines; mirroring!: vertical=1,horizontal=0", Facts(boards["nrom"]));
        Assert.Equal("$C000-$FFFF; $8000-$BFFF x16; ram ; module uxrom; tail 0; mapper 2; chr ram; writer ines; mirroring!: vertical=1,horizontal=0", Facts(boards["uxrom"]));
        Assert.Equal("$C000-$FFFF; $8000-$BFFF x16; ram $6000-$7FFF; module mmc1; tail 16; mapper 1; chr ram; writer ines; mirroring!: vertical=1,horizontal=0", Facts(boards["mmc1"]));
    }

    private const string Valid = """
        {
          "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/platform-1.json",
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

    /// <summary>
    /// Every address, byte and range is a Grousy number literal (decision 2026-12-16, "number strings in platform.json"): each
    /// built-in package reads the same written in decimal and in binary with '_' as in its '$' hex.
    /// </summary>
    [Theory]
    [InlineData("c64")]
    [InlineData("atari")]
    [InlineData("apple2")]
    [InlineData("nes")]
    public void Numbers_may_be_written_in_decimal_and_in_binary(string name)
    {
        string hex = File.ReadAllText(Path.Combine(Targets.ByName(name)!.Folder, PlatformFile.FileName));
        // Only strings that are numbers or ranges: the help's texts keep their '$'.
        string Rewrite(Func<int, string> write) => System.Text.RegularExpressions.Regex.Replace(hex, @"""\$([0-9A-Fa-f]+)(\.\.=\$([0-9A-Fa-f]+))?""",
            m => "\"" + write(Convert.ToInt32(m.Groups[1].Value, 16)) + (m.Groups[3].Success ? "..=" + write(Convert.ToInt32(m.Groups[3].Value, 16)) : "") + "\"");
        string decimalText = Rewrite(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture));
        string binaryText = Rewrite(n => "0b" + string.Join("_", System.Text.RegularExpressions.Regex.Matches(Convert.ToString(n, 2).PadLeft((Convert.ToString(n, 2).Length + 3) / 4 * 4, '0'), "....").Select(g => g.Value)));
        Assert.NotEqual(hex, decimalText);
        Assert.Contains("..=0b", binaryText);
        // A board option's parameters name the package's startup file, which the description's folder then holds.
        var package = Targets.ByName(name)!;
        var folder = Directory.CreateDirectory(Path.Combine(_dir.FullName, name));
        foreach (var file in package.BuildFileNames) File.Copy(Path.Combine(package.Folder, file), Path.Combine(folder.FullName, file), overwrite: true);
        string expected = Numbers(Read(hex, name));
        Assert.Equal(expected, Numbers(Read(decimalText, name)));
        Assert.Equal(expected, Numbers(Read(binaryText, name)));
    }

    /// <summary>The numbers a package's description gives, as text.</summary>
    private static string Numbers(Platform p) => JsonSerializer.Serialize(new
    {
        p.LoadAddress, p.ZeroPage, p.RamEnd, p.VariableRam, p.VolatileAreas, p.Rom, p.Header, p.Run.Start, p.Run.Idle, p.Run.Screen, p.Run.Console,
        Routines = p.Run.Routines.Select(r => new { r.Address, r.Set, r.Write }),
    }, new JsonSerializerOptions { IncludeFields = true });

    [Fact]
    public void A_package_of_data_alone_is_a_platform()
    {
        var p = Read(Valid);
        Assert.Equal(("vic20", "VIC-20", 0x1001, 0x1DFF), (p.Name, p.Title, p.LoadAddress, p.RamEnd));
        Assert.Empty(p.Header);
        Assert.Null(p.DefaultEncoding);
        Assert.Null(p.Run.Devices);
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
            "labels": "vice", "run": { "screen": {{screen}} }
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

    /// <summary>A package of <paramref name="run"/> as its run section, on the C64's machine.</summary>
    private Tools.Machine WithRun(string run) => Tools.Machine.For(Read(Valid.Replace("\"labels\": \"vice\"", $$"""
        "labels": "vice", "run": { {{run}} }
        """)));

    private static string Printed(Tools.Machine machine, Grousy.Cpu.Ram ram, params byte[] codes)
    {
        var output = new System.Text.StringBuilder();
        foreach (var code in codes) machine.Print(code, ram, output);
        return output.ToString();
    }

    /// <summary>
    /// The run section's text console (P1 step 10), as a VIC-20's: characters stored at the cursor's bytes with their
    /// color, a new line that scrolls at the bottom, a cursor move that stops at the edge, a clear, and codes the package
    /// does not map, which do nothing.
    /// </summary>
    [Fact]
    public void The_run_section_gives_the_text_console()
    {
        var machine = WithRun("""
            "screen": { "address": "$1E00", "columns": 22, "rows": 2, "chars": { "$01": "ABC", "$20": " " } },
            "console": {
              "cursor": { "row": "$D6", "column": "$D3" }, "blank": "$20", "color": { "from": "$0286", "to": "$9600" },
              "controls": { "$0D": "newLine", "$93": "clear", "$91": "up" },
              "codes": { "$41..=$5A": "$01", "$20": "$20" }
            }
            """);
        var ram = new Grousy.Cpu.Ram();
        ram.Bytes[0x0286] = 5;
        Assert.Equal("AB", Printed(machine, ram, 0x93, 0x41, 0x42));
        Assert.Equal([1, 2, 0x20], ram.Bytes[0x1E00..0x1E03]);
        Assert.Equal([5, 5, 0], ram.Bytes[0x9600..0x9603]);
        Assert.Equal((0, 2), (ram.Bytes[0xD6], ram.Bytes[0xD3]));

        Assert.Equal("\nC\n", Printed(machine, ram, 0x0D, 0x43, 0x0D, 0x07));   // $07 does nothing
        Assert.Equal(["C", ""], machine.ScreenText(ram));                        // "AB" scrolled off
        Assert.Equal((1, 0), (ram.Bytes[0xD6], ram.Bytes[0xD3]));
        Assert.Equal("", Printed(machine, ram, 0x91, 0x91));
        Assert.Equal((0, 0), (ram.Bytes[0xD6], ram.Bytes[0xD3]));

        Printed(machine, ram, 0x93);
        Assert.Equal(["", ""], machine.ScreenText(ram));
    }

    /// <summary>
    /// The console's window, its rows that wrap, its mask, its line pointer and the column's high byte (the Atari's and
    /// the Apple II's kinds): a masked code stored through the line, a line that wraps at the right margin to the left
    /// one, a backspace that goes back to the row above, an erase, and up from the top row to the bottom one.
    /// </summary>
    [Fact]
    public void The_console_has_a_window_a_mask_and_a_line_pointer()
    {
        var machine = WithRun("""
            "screen": { "address": "$1E00", "columns": 4, "rows": 3 },
            "console": {
              "cursor": { "row": "$10", "column": "$11", "columnHigh": "$12", "line": "$14" },
              "window": { "left": "$20", "right": "$21", "top": "$22", "bottom": "$23" },
              "rowsWrap": true, "blank": "$00", "mask": { "address": "$30", "from": "$80" },
              "controls": { "$1C": "up", "$7E": "erase", "$08": "back" },
              "codes": { "$20..=$7D": "$20", "$80..=$FF": "$80" }
            }
            """);
        var ram = new Grousy.Cpu.Ram();
        (ram.Bytes[0x20], ram.Bytes[0x21], ram.Bytes[0x22], ram.Bytes[0x23]) = (1, 2, 0, 3);
        (ram.Bytes[0x11], ram.Bytes[0x12], ram.Bytes[0x15], ram.Bytes[0x30]) = (1, 9, 0x1E, 0x7F);
        Printed(machine, ram, 0xC1, 0x42);
        Assert.Equal([0, 0x41, 0x42, 0], ram.Bytes[0x1E00..0x1E04]);
        Assert.Equal([1, 1, 0, 0, 0x04, 0x1E], ram.Bytes[0x10..0x16]);   // row 1 at the left margin; the line at $1E04

        Printed(machine, ram, 0x08);
        Assert.Equal((0, 2), (ram.Bytes[0x10], ram.Bytes[0x11]));        // the right margin of the row above
        Printed(machine, ram, 0x7E);
        Assert.Equal([0, 0, 0x42, 0], ram.Bytes[0x1E00..0x1E04]);
        Printed(machine, ram, 0x1C);
        Assert.Equal((2, 1), (ram.Bytes[0x10], ram.Bytes[0x11]));
    }

    /// <summary>
    /// The run section's ROM routines by name (P1 step 10): <c>print</c> with registers set, <c>return</c> with memory
    /// written and flags set, <c>stop</c> with its message; the help lists them by their ROM names, with their notes.
    /// </summary>
    [Fact]
    public void The_run_section_names_its_rom_routines()
    {
        var machine = WithRun("""
            "screen": { "address": "$1E00", "columns": 22, "rows": 23, "chars": { "$01": "AB" } },
            "console": { "cursor": { "row": "$D6", "column": "$D3" }, "blank": "$20", "codes": { "$41..=$5A": "$01" } },
            "routines": {
              "$FFD2": { "routine": "print", "name": "CHROUT", "set": { "C": 0, "X": "7" } },
              "$FFE4": { "routine": "return", "write": { "$C5": "$40", "$02A0": [ "$01", "$02" ] }, "set": { "A": "0b1111_1111", "Z": 1 } },
              "$FFCC": { "routine": "stop", "name": "CLRCHN", "message": "CLRCHN is not modelled", "note": "(it stops)" }
            }
            """);
        var (cpu, ram, output) = (new Grousy.Cpu.Cpu6502(new Grousy.Cpu.Ram()), new Grousy.Cpu.Ram(), new System.Text.StringBuilder());
        Assert.False(machine.Has(0xFFD5));
        (cpu.A, cpu.C) = (0x42, true);
        Assert.Null(machine.Call(0xFFD2, cpu, ram, output));
        Assert.Equal(("B", false, 7), (output.ToString(), cpu.C, (int)cpu.X));
        Assert.Equal(2, ram.Bytes[0x1E00]);

        Assert.Null(machine.Call(0xFFE4, cpu, ram, output));
        Assert.Equal((0x40, 1, 2, 255, true), (ram.Bytes[0xC5], ram.Bytes[0x02A0], ram.Bytes[0x02A1], (int)cpu.A, cpu.Z));

        Assert.Equal("CLRCHN is not modelled", machine.Call(0xFFCC, cpu, ram, output));
        Assert.Equal("On the VIC-20: CHROUT $FFD2, return $FFE4, CLRCHN $FFCC (it stops).", machine.Help);
    }

    /// <summary>Each error of platform.json, with its code and the place it names (a field's value, or its name).</summary>
    [Theory]
    [InlineData("[]", "E0826", 1, 1)]
    [InlineData("""|"colour": 1|""", "E0827", 0, 0)]
    [InlineData("""{ "name": "vic20" }""", "E0828", 1, 1)]
    [InlineData("""|"title": 5|""", "E0846", 0, 0)]
    [InlineData("""|"load": "0x0801"|""", "E0830", 0, 0)]
    [InlineData("""|"memory": { "program": [ "$1001..$1DFF" ] }|""", "E0831", 0, 0)]
    [InlineData("""|"memory": { "program": [ "$1DFF..=$1001" ] }|""", "E0845", 0, 0)]
    [InlineData("""|"cpu": "z80"|""", "E0832", 0, 0)]
    [InlineData("""|"encoding": "ebcdic"|""", "E0832", 0, 0)]
    [InlineData("""|"labels": "nesasm"|""", "E0832", 0, 0)]
    [InlineData("""|"boards": [ "magicdesk" ]|""", "E0846", 0, 0)]
    [InlineData("""|"boards": { "MagicDesk": { "rom": [ "$8000..=$9FFF" ] } }|""", "E0882", 0, 0)]
    [InlineData("""|"boards": { "md": { } }|""", "E0883", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "mapper": 1 } }|""", "E0884", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "zeropage": "$02..=$FF" } }|""", "E0846", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "zeropage": [ "$02..=$FF", "$F0..=$0100" ] } }|""", "E1025", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "banks": { "max": 4 } } }|""", "E0885", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "banks": { "area": "$8000..=$9FFF", "max": 1 } } }|""", "E0868", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "eachBank": { "last": 16 } } }|""", "E0886", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "options": { "a": { "x": { } }, "b": { "x": { } } } } }|""", "E0887", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "options": { "a": { "x": { "mode": 1 } } } } }|""", "E0884", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "required": [ "size" ] } }|""", "E0888", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "file": { "writer": "crt" } } }|""", "E0889", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "file": { "settings": { "type": -1 } } } }|""", "E0868", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "rules": { "forbid": [ { "kind": "bank", "reason": "r", "fix": "Remove it" } ] } } }|""", "E0890", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "rules": { "forbid": [ { "import": "io", "reason": "r", "fix": "It goes" } ] } } }|""", "E0891", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "rules": { "forbid": [ { "kind": "chr", "import": "io", "reason": "r", "fix": "Remove it" } ] } } }|""", "E0892", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "rules": { "needs": true } } }|""", "E0884", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "banks": { "area": "$8000..=$9FFF", "max": 4 }, "eachBank": { } } }|""", "E0894", 0, 0)]
    [InlineData("""|"boards": { "md": { "program": [ "$1001..=$7FFF" ], "banks": { "area": "$8000..=$9FFF", "max": 4 }, "startup": "s.grousy", "rom": [ "$A000..=$BFFF" ] } }|""", "E1026", 0, 0)]
    [InlineData("""|"boards": { "md": { "program": [ "$1001..=$7FFF" ], "banks": { "area": "$8000..=$9FFF", "max": 4 }, "startup": "s.grousy", "variables": "$0400..=$0FFF" } }|""", "E1026", 0, 0)]
    [InlineData("""|"boards": { "md": { "program": [ "$1001..=$7FFF" ], "startup": "s.grousy" } }|""", "E1027", 0, 0)]
    [InlineData("""|"boards": { "md": { "program": [ "$1001..=$7FFF" ], "banks": { "area": "$8000..=$9FFF", "max": 4 } } }|""", "E1027", 0, 0)]
    [InlineData("""|"boards": { "md": { "program": [ ], "banks": { "area": "$8000..=$9FFF", "max": 4 }, "startup": "s.grousy" } }|""", "E0934", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$A000..=$BFFF" ], "banks": { "area": "$8000..=$9FFF", "max": 4 }, "eachBank": { "first": 9 } } }|""", "E1028", 0, 0)]
    [InlineData("""|"boards": { "md": { "program": [ "$1001..=$7FFF" ], "banks": { "area": "$8000..=$9FFF", "max": 4 }, "startup": "s.grousy", "eachBank": { "first": 9, "last": 6 } } }|""", "E1028", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$A000..=$BFFF" ], "banks": { "area": "$8000..=$9FFF", "max": 4, "min": 8 } } }|""", "E1029", 0, 0)]
    [InlineData("""|"boards": { "md": { "rom": [ "$8000..=$9FFF" ], "rules": { "needsMain": "yes" } } }|""", "E0829", 0, 0)]
    [InlineData("""|"run": { "machine": "nes" }|""", "E0841", 0, 0)]
    [InlineData("""|"run": { "load": "disk" }|""", "E0832", 0, 0)]
    [InlineData("""|"name": "VIC20"|""", "E0833", 0, 0)]
    [InlineData("""|"name": "vic"|""", "E0843", 0, 0)]
    [InlineData("""|"memory": { "program": [ "$1001..=$1DFF" ], "chr": [ "$0000..=$1FFF" ] }|""", "E0834", 0, 0)]
    [InlineData("""|"$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/platform-2.json"|""", "E0835", 0, 0)]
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
    [InlineData("""|"run": { "start": { "0x0400": "$01" } }|""", "E0863", 0, 0)]
    [InlineData("""|"run": { "help": { "colour": "blue" } }|""", "E0841", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23, "colour": 1 } }|""", "E0841", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23, "chars": { "$F0": "ABCDEFGHIJKLMNOPQ" } } }|""", "E0865", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22 } }|""", "E0866", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 2, "rowAddresses": [ "$1E00" ] } }|""", "E0867", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 0, "rows": 23 } }|""", "E0868", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22.5, "rows": 23 } }|""", "E0868", 0, 0)]
    [InlineData("""|"run": { "console": { "cursor": { "row": "$D6", "column": "$D3" }, "blank": "$20" } }|""", "E0869", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23 }, "console": { "cursor": { "row": "$D6", "column": "$D3" }, "blank": "$20", "controls": { "$41": "newLine" }, "codes": { "$40..=$5F": "$00" } } }|""", "E0870", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23 }, "console": { "cursor": { "row": "$D6", "column": "$D3" }, "blank": "$20", "window": { "right": "$21", "width": "$22" } } }|""", "E0871", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23 }, "console": { "cursor": { "row": "$D6", "column": "$D3" } } }|""", "E0872", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23 }, "console": { "cursor": { "row": "$D6", "column": "$D3" }, "blank": "$20", "codes": { "$00..=$1F": "$F0" } } }|""", "E0873", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23 }, "console": { "cursor": { "row": "$D6" }, "blank": "$20" } }|""", "E0874", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23 }, "console": { "cursor": { "row": "$D6", "column": "$D3" }, "blank": "$20", "controls": { "$07": "beep" } } }|""", "E0832", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23 }, "console": { "cursor": { "row": "$D6", "column": "$D3" }, "blank": "$20", "font": 1 } }|""", "E0841", 0, 0)]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23 }, "console": { "cursor": { "row": "$D6", "column": "$D3" }, "blank": "$20", "codes": { "$20..=$100": "$20" } } }|""", "E0837", 0, 0)]
    [InlineData("""|"run": { "routines": { "$FFD2": { "name": "CHROUT" } } }|""", "E0874", 0, 0)]
    [InlineData("""|"run": { "routines": { "$FFD2": { "routine": "return", "set": { "Q": 0 } } } }|""", "E0841", 0, 0)]
    [InlineData("""|"run": { "routines": { "$FFD2": { "routine": "return", "set": { "C": 2 } } } }|""", "E0868", 0, 0)]
    [InlineData("""|"run": { "routines": { "FFD2": { "routine": "return" } } }|""", "E0830", 0, 0)]
    [InlineData("""|"startupUses": { "QUITS": [ "io" ] }|""", "E0827", 0, 0)]       // no field since decision 2026-12-24, question 257
    [InlineData("""|"plugin": "lib/vic20.dll"|""", "E0879", 0, 0)]
    [InlineData("""|"extends": "vic20"|""", "E0906", 0, 0)]
    [InlineData("""|"extends": "C64"|""", "E0833", 0, 0)]
    [InlineData("""|"plugin": "vic20.so"|""", "E0879", 0, 0)]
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

    /// <summary>
    /// A platform without a program file of its own requires a board (question 242 (c), which replaced 'cartridgeRequired'):
    /// it has boards, and each names its writer.
    /// </summary>
    [Theory]
    [InlineData(null, "E0923")]
    [InlineData("""{ "md": { "rom": [ "$8000..=$9FFF" ] } }""", "E0924")]
    public void A_platform_without_a_file_requires_boards_that_name_their_writers(string? boards, string code)
    {
        var json = JsonNode.Parse(Valid)!.AsObject();
        json.Remove("file");
        if (boards is not null) json["boards"] = JsonNode.Parse(boards);
        var e = Assert.Throws<CompileError>(() => Read(json.ToJsonString()));
        Assert.Equal(code, e.Parts.Code);
        Assert.EndsWith(PlatformFile.FileName, e.Pos.File);
    }

    /// <summary>
    /// What a routine takes is known from the plug-in that provides it, which only a run loads (decision 2026-12-14): a name
    /// no plug-in provides, a setting the routine does not take or one it needs, and a routine that prints with no console
    /// are errors at their place in platform.json when a run binds the routines, and the package reads without them.
    /// </summary>
    [Theory]
    [InlineData("""|"run": { "screen": { "address": "$1E00", "columns": 22, "rows": 23 }, "routines": { "$FFD2": { "routine": "print" } } }|""", "E0875", 0, 0)]
    [InlineData("""|"run": { "routines": { "$FFD2": { "routine": "stop" } } }|""", "E0874", 0, 0)]
    [InlineData("""|"run": { "routines": { "$FFD2": { "routine": "beep" } } }|""", "E0878", 0, 0)]
    [InlineData("""|"run": { "routines": { "$FFD2": { "routine": "stop", "message": "no", "set": { "A": "$00" } } } }|""", "E0841", 0, 0)]
    public void Each_routine_error_comes_when_a_run_binds_the_routines(string text, string code, int line, int column)
    {
        var field = JsonNode.Parse("{" + text.Trim('|') + "}")!.AsObject().First();
        var json = JsonNode.Parse(Valid)!.AsObject();
        json[field.Key] = field.Value?.DeepClone();
        var platform = Read(json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        var e = Assert.Throws<CompileError>(() => Tools.Machine.For(platform).BindPlugins());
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
        Assert.False(new JsonSchema(schema).Accepts(JsonNode.Parse(Valid.Replace("\"$1001\"", "\"0x0801\""))));
        Assert.EndsWith($"platform-{PlatformFile.Version}.json", (string)schema["$id"]!);
    }
}
