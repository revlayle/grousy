using System.Buffers.Binary;
using System.Text;
using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;
using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The banked boards of the C64 and the Atari, `magicdesk` and `atarimax` (spec 12.2, "Cartridges"; roadmap "Cartridges 2"): the images
/// byte for byte, the program that the startup code copies to RAM, modules in banks, variables under the bank area, and each error.
/// </summary>
public class BankedCartridgeTests : TempFolderTest
{
    private const int CrtHeader = 0x40, ChipHeader = 0x10, CarHeader = 0x10, BankSize = 0x2000;

    /// <summary>What differs between the two boards.</summary>
    /// <param name="Room">The part of a bank that modules may use.</param>
    private sealed record Facts(Platform Platform, string Board, int Window, (int First, int Last) Room, (int First, int Last) Ram);

    private static Facts Of(string board) => board == "magicdesk"
        ? new(Targets.C64, board, 0x8000, (0x8009, 0x9FFF), (0x0801, 0x7FFF))
        : new(Targets.Atari, board, 0xA000, (0xA000, 0xBFEF), (0x0700, 0x9C1F));

    private static string Area(Facts f) => $"${f.Window:X4}..=${f.Window + BankSize - 1:X4}";

    private static string Build(Facts f, string memory = "") =>
        $$"""{ "cartridge": { "board": "{{f.Board}}" }, "memory": { "banks": { "levels": "{{Area(f)}}" }{{(memory == "" ? "" : ", " + memory)}} } }""";

    private string MainPath => Path.Combine(_dir.FullName, "main.grousy");

    private void Module(string name, string source) => File.WriteAllText(Path.Combine(_dir.FullName, name + ".grousy"), source);

    private CompileResult Compile(string source, Facts f, string memory = "", string? build = null) =>
        GrousyCompiler.Compile(source, new() { Platform = f.Platform, SourcePath = MainPath, Build = Project.ForSource(f.Platform, build ?? Build(f, memory), MainPath) });

    private CompileError Error(string source, Facts f, string memory = "", string? build = null) =>
        Assert.Throws<CompileError>(() => Compile(source, f, memory, build));

    private Run RunCart(string source, Facts f, string memory = "") => Run.Program(source, sourcePath: MainPath, platform: f.Platform, build: Build(f, memory));

    /// <summary>The ROM in the file, its banks in order: a .crt has a header for each.</summary>
    private static byte[] Rom(CompileResult r)
    {
        if (r.FileExtension == ".car") return r.File[CarHeader..];
        Assert.Equal(0, (r.File.Length - CrtHeader) % (ChipHeader + BankSize));
        return [.. r.File.Skip(CrtHeader).Chunk(ChipHeader + BankSize).SelectMany(c => c[ChipHeader..])];
    }

    private static int Word(byte[] bytes, int at) => bytes[at] | bytes[at + 1] << 8;
    private static uint Big32(byte[] bytes, int at) => BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at));

    /// <summary>Two modules with code of the same shape, data and variables of their own, in banks 1 and <paramref name="second"/>.</summary>
    private string TwoLevels(Facts f, int second = 2)
    {
        foreach (var (name, value) in new[] { ("level1", 11), ("level2", 22) })
            Module(name, $"data T: [u8; 3] = [{value}, {value + 1}, {value + 2}]\nvar start: u8 = {value + 50}\nvar calls: u8\n" +
                "fn run(i: u8) -> u8 {\n    calls += 1\n    return T[i] + start\n}\n");
        return $$"""
            import {{f.Board}}
            import level1 @ levels[1]
            import level2 @ levels[{{second}}]
            var a: u8
            var b: u8
            var c: u8
            fn main() {
                {{f.Board}}.select(1)
                a = level1.run(0)
                {{f.Board}}.select({{second}})
                b = level2.run(1)
                {{f.Board}}.select(1)
                c = level1.run(2)
            }
            """;
    }

    // ---------- The image files ----------

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(3, 4)]
    [InlineData(4, 8)]
    [InlineData(127, 128)]
    public void The_c64s_file_is_a_crt_of_type_19_with_a_chip_packet_for_each_bank(int highest, int banks)
    {
        var f = Of("magicdesk");
        Module("m", "data T: [u8; 2] = [1, 2]\n");
        var r = Compile($"import m @ levels[{highest}]\nfn main() {{ asm {{ lda m.T }} }}", f);
        Assert.Equal(".crt", r.FileExtension);
        var file = r.File;
        Assert.Equal(CrtHeader + banks * (ChipHeader + BankSize), file.Length);
        Assert.Equal("C64 CARTRIDGE   ", Encoding.ASCII.GetString(file, 0, 16));
        Assert.Equal(new byte[] { 0, 0, 0, 0x40, 1, 0, 0, 19, 0, 1 }, file[0x10..0x1A]);       // type 19; EXROM 0, GAME 1
        for (int n = 0; n < banks; n++)
        {
            int at = CrtHeader + n * (ChipHeader + BankSize);
            Assert.Equal(new byte[] { 0x43, 0x48, 0x49, 0x50, 0, 0, 0x20, 0x10, 0, 0, 0, (byte)n, 0x80, 0, 0x20, 0 }, file[at..(at + ChipHeader)]);
        }
        Assert.Contains($"{banks * 8} KB of ROM in {banks} banks of 8 KB", r.Report);
    }

    /// <summary>Each bank starts with the same nine bytes, so RESTORE does the same with any of them selected; a module comes after them.</summary>
    [Fact]
    public void Every_bank_of_magicdesk_starts_with_the_header()
    {
        var f = Of("magicdesk");
        var r = Compile(TwoLevels(f, 5), f);
        var rom = Rom(r);
        Assert.Equal(8 * BankSize, rom.Length);
        Assert.Equal(r.Entry, Word(rom, 0));
        Assert.InRange(r.Entry, 0x8009, 0x9FFF);
        for (int n = 0; n < 8; n++) Assert.Equal((byte[])[rom[0], rom[1], 0xBC, 0xFE, 0xC3, 0xC2, 0xCD, 0x38, 0x30], rom[(n * BankSize)..(n * BankSize + 9)]);
        Assert.NotEqual(0xFF, rom[BankSize + 9]);                   // a module starts after them
        Assert.All(rom[(3 * BankSize + 9)..(4 * BankSize)], b => Assert.Equal(0xFF, b));     // a bank that nothing is in
    }

    /// <summary>The image is 1 MB whatever the program needs, and each bank ends with the stub, its rts and the OS's header.</summary>
    [Fact]
    public void The_ataris_file_is_a_car_of_128_banks_that_each_end_with_the_stub()
    {
        var f = Of("atarimax");
        var r = Compile(TwoLevels(f), f);
        Assert.Equal(".car", r.FileExtension);
        Assert.Equal(CarHeader + 128 * BankSize, r.File.Length);
        Assert.Equal("CART", Encoding.ASCII.GetString(r.File, 0, 4));
        Assert.Equal(75u, Big32(r.File, 4));            // the new 1 MB type, which starts in bank 0
        Assert.Equal((uint)r.File[CarHeader..].Sum(b => b), Big32(r.File, 8));
        var rom = Rom(r);
        byte[] tail = rom[(BankSize - 16)..BankSize];
        Assert.Equal([0x8D, 0x00, 0xD5, 0x4C, (byte)r.Entry, (byte)(r.Entry >> 8), 0x60], tail[..7]);      // sta $D500, jmp reset, rts
        Assert.Equal([0xF0, 0xBF, 0x00, 0x04, 0xF6, 0xBF], tail[10..]);
        for (int n = 0; n < 128; n++) Assert.Equal(tail, rom[((n + 1) * BankSize - 16)..((n + 1) * BankSize)]);
    }

    // ---------- Running ----------

    [Theory]
    [InlineData("magicdesk")]
    [InlineData("atarimax")]
    public void Modules_in_two_banks_are_called_and_read(string board)
    {
        var f = Of(board);
        var r = RunCart(TwoLevels(f), f);
        Assert.Equal((11 + 61, 23 + 72, 13 + 61), (r.U8("a"), r.U8("b"), r.U8("c")));
        // The modules' variables are resident, also those with an initial value.
        Assert.Equal((2, 1, 61, 72), (r.U8("level1.calls"), r.U8("level2.calls"), r.U8("level1.start"), r.U8("level2.start")));
        foreach (string v in new[] { "level1.start", "level2.start", "level1.calls" }) Assert.True(r.Address(v) < f.Ram.Last, v);
        var rom = Rom(r.Result);
        foreach (var (name, bank, first) in new[] { ("level1.T", 1, 11), ("level2.T", 2, 22) })
        {
            int at = r.Address(name);
            Assert.InRange(at, f.Room.First, f.Room.Last);
            Assert.Equal((byte)first, rom[bank * BankSize + at - f.Window]);
        }
        Assert.Contains("bank 1: level1", r.Result.Report);
        Assert.Contains("bank 2: level2", r.Result.Report);
    }

    /// <summary>The run's profile tells the banks apart, as on the NES: the two run()s are at one address.</summary>
    [Theory]
    [InlineData("magicdesk")]
    [InlineData("atarimax")]
    public void Grousy_run_counts_the_code_of_each_bank(string board)
    {
        var f = Of(board);
        var program = Compile(TwoLevels(f), f);
        Assert.Equal(program.Symbols["level1.run"], program.Symbols["level2.run"]);
        var run = Runner.Run(program);
        Assert.True(run.Returned, run.Stop);
        Assert.Equal((2, 1), (run.Functions.Single(t => t.Name == "level1.run").Calls, run.Functions.Single(t => t.Name == "level2.run").Calls));
    }

    /// <summary>
    /// A program larger than bank 0 goes on in the banks above the highest module's; also one in several areas, whose pieces end anywhere in a
    /// bank. Every byte is where it belongs in RAM.
    /// </summary>
    [Theory]
    [InlineData("magicdesk", 100)]
    [InlineData("magicdesk", 8100)]
    [InlineData("magicdesk", 29000)]
    [InlineData("atarimax", 100)]
    [InlineData("atarimax", 8100)]
    [InlineData("atarimax", 36000)]
    public void The_startup_code_copies_the_program_to_ram(string board, int size)
    {
        var f = Of(board);
        string levels = TwoLevels(f, 3);
        int Value(int i) => (i * 7 + i / 256 * 3) & 255;
        string source = levels.Replace("fn main() {", $$"""
            const fn pattern() -> [int; _] {
                var p = repeat(0, {{size}})
                for i in 0..{{size}} { p[i] = (i * 7 + i / 256 * 3) & 255 }
                return p
            }
            data big: [u8; {{size}}] = pattern()
            data far: [u8; 700] @ $C100 = repeat($5A, 700)
            var last: u8
            fn main() {
                asm {
                    lda big+{{size - 1}}
                    sta last
                }
            """);
        if (f.Platform == Targets.Atari) source = source.ReplaceLineEndings("\n").Replace("data far: [u8; 700] @ $C100 = repeat($5A, 700)\n", "");
        var r = RunCart(source, f, f.Platform == Targets.Atari ? "" : "\"reserved\": [ \"$C000..=$CFFF\" ]");
        Assert.Equal((11 + 61, 23 + 72), (r.U8("a"), r.U8("b")));
        Assert.Equal((byte)Value(size - 1), r.U8("last"));
        int at = r.Address("big");
        for (int i = 0; i < size; i++) Assert.Equal((byte)Value(i), r.Ram.Bytes[at + i]);
        if (f.Platform == Targets.C64) Assert.All(r.Ram.Bytes[0xC100..(0xC100 + 700)], b => Assert.Equal(0x5A, b));
        if (size > BankSize) Assert.Contains("banks 4", r.Result.Report);
    }

    /// <summary>The size of the program from a little less than bank 0's room to a little more, a byte at a time: where a copy's list grows by an entry.</summary>
    [Theory]
    [InlineData("magicdesk")]
    [InlineData("atarimax")]
    public void A_program_of_any_size_around_the_end_of_bank_0_is_copied(string board)
    {
        var f = Of(board);
        for (int size = 7840; size < 8240; size += size is > 7900 and < 8120 ? 3 : 40)
        {
            var r = RunCart($"data big: [u8; {size}] = repeat(7, {size})\ndata after: [u8; 2] = [8, 9]\nvar x: u8\nvar y: u8\nfn main() {{\n    asm {{\n        lda big+{size - 1}\n        sta x\n        lda after+1\n        sta y\n    }}\n}}", f);
            Assert.True((7, 9) == (r.U8("x"), r.U8("y")), $"{size}: {r.U8("x")}, {r.U8("y")}");
        }
    }

    [Theory]
    [InlineData("magicdesk")]
    [InlineData("atarimax")]
    public void A_program_without_banks_and_with_program_ranges_runs(string board)
    {
        var f = Of(board);
        string build = $$"""{ "cartridge": { "board": "{{board}}" }, "memory": { "program": [ "$3000..=$30FF", "$4000..=$5FFF" ] } }""";
        var r = Run.Program("data T: [u8; 300] = repeat(9, 300)\nvar v: u16 = 500\nvar x: u8\nfn main() {\n    v += 1\n    asm {\n        lda T+299\n        sta x\n    }\n}", platform: f.Platform, build: build);
        Assert.Equal((501, 9), (r.U16("v"), r.U8("x")));
        Assert.InRange(r.Address("T"), 0x4000, 0x5FFF);
    }

    [Fact]
    public void Grousy_run_shows_the_text_a_banked_cartridge_prints()
    {
        foreach (string board in new[] { "magicdesk", "atarimax" })
        {
            var f = Of(board);
            var run = Runner.Run(Compile($"import {f.Platform.Name}\ndata HI = \"HELLO\"\nfn main() {{\n    {f.Platform.Name}.print(addr(HI), len(HI))\n}}", f));
            Assert.True(run.Returned, run.Stop);
            Assert.Contains(Runner.ScreenText(run), l => l.Contains("HELLO"));
            if (board == "atarimax") Assert.Equal(0x9C40, Runner.Screen(run).Address);
        }
    }

    /// <summary>The KERNAL's set-up is as on `standard`; the copier runs in the stack's page, below the stack.</summary>
    [Fact]
    public void Magicdesks_startup_sets_what_the_kernal_reads()
    {
        var ram = RunCart("fn main() { }", Of("magicdesk")).Ram.Bytes;
        Assert.Equal((0x3C, 0x03), (ram[0xB2], ram[0xB3]));
        Assert.Equal((0x00, 0x08, 0x00, 0x80, 0x04), (ram[0x0281], ram[0x0282], ram[0x0283], ram[0x0284], ram[0x0288]));
        Assert.Equal(0xEA31, Word(ram, 0x0314));
    }

    // ---------- Selecting banks ----------

    [Fact]
    public void Select_is_one_store_in_line()
    {
        Assert.Contains("8D 00 DE", Compile("import magicdesk\nvar n: u8\nfn main() { magicdesk.select(n) }", Of("magicdesk")).Listing);
        Assert.Contains("9D 00 D5", Compile("import atarimax\nvar n: u8\nfn main() { atarimax.select(n) }", Of("atarimax")).Listing);
    }

    /// <summary>Spec 12.2: 5 cycles each, in line, and only A changes.</summary>
    [Fact]
    public void Rom_on_and_rom_off_write_the_cpu_port()
    {
        var f = Of("magicdesk");
        var r = Compile("import magicdesk\nfn main() {\n    magicdesk.rom_off()\n    magicdesk.rom_on()\n}", f);
        Assert.Contains("lda #$35", r.Listing);
        Assert.Contains("lda #$37", r.Listing);
        Assert.Equal(2, r.Instructions.Count(i => i.Section == "main" && i.Text.StartsWith("sta $01")));
        foreach (string call in new[] { "rom_on", "rom_off" })
        {
            var one = Compile($"import magicdesk\nfn main() {{ magicdesk.{call}() }}", f).Instructions.Where(i => i.Section == "main").Take(2).ToList();
            Assert.Equal(5, one.Sum(i => i.Cycles));
        }
    }

    // ---------- Variables under the bank area ----------

    /// <summary>
    /// The program runs from RAM below the banks, so the RAM under them is free for a variable that asks for it (decision 2026-12-27), also
    /// where a bank has code. `standard` still refuses it.
    /// </summary>
    [Theory]
    [InlineData("magicdesk", "@ $8000")]
    [InlineData("magicdesk", "@ $8009")]
    [InlineData("atarimax", "@ $A000")]
    public void A_variable_may_be_under_the_bank_area(string board, string place)
    {
        var f = Of(board);
        string source = TwoLevels(f).Replace("fn main() {", $"var under: [u8; 100] {place}\nfn main() {{\n    under[0] = 1");
        Assert.Equal(place[2..], $"${Compile(source, f).Symbols["under"]:X4}");
        Assert.Equal("E1013", Error("var under: u8 " + place + "\nfn main() { under = 1 }", f, build: """{ "cartridge": { "board": "standard" } }""").Parts.Code);
    }

    /// <summary>The compiler places no variable under the bank area by itself: they fill the RAM below it, and one more is an error.</summary>
    [Theory]
    [InlineData("magicdesk")]
    [InlineData("atarimax")]
    public void The_compiler_places_no_variable_under_the_bank_area(string board)
    {
        var f = Of(board);
        string Source(int count) => string.Concat(Enumerable.Range(0, count).Select(i => $"noinit var v{i}: [u8; 256]\n")) +
            "fn main() {\n    asm {\n" + string.Concat(Enumerable.Range(0, count).Select(i => $"        sta v{i}\n")) + "    }\n}";
        // The program's code takes less than a page with its startup, and each sta 3 bytes.
        int most = (f.Ram.Last + 1 - f.Ram.First - 256) / (256 + 3);
        var r = Compile(Source(most), f);
        Assert.All(Enumerable.Range(0, most), i => Assert.InRange(r.Symbols[$"v{i}"], f.Ram.First, f.Ram.Last - 255));
        Assert.Equal("E1037", Error(Source(most + 3), f).Parts.Code);
    }

    [Fact]
    public void Scrolls_own_screens_work_on_magicdesk() =>
        Compile("import scroll\nfn main() {\n    scroll.set_map($4000, 100)\n    scroll.start()\n}", Of("magicdesk"));

    // ---------- Errors ----------

    [Theory]
    [InlineData("magicdesk", 0, "E1030", "Bank 0 holds the startup code of the board 'magicdesk' and the start of the program. Use a bank from 1 to 127")]
    [InlineData("atarimax", 0, "E1030", "Bank 0 holds the startup code of the board 'atarimax' and the start of the program. Use a bank from 1 to 127")]
    [InlineData("magicdesk", 128, "E1031", "The board 'magicdesk' has at most 128 banks, and bank 0 holds the startup code, so a module goes in bank 1 to 127, not 128. Use a number in that range")]
    [InlineData("atarimax", -1, "E1031", "The board 'atarimax' has at most 128 banks, and bank 0 holds the startup code, so a module goes in bank 1 to 127, not -1. Use a number in that range")]
    public void A_module_goes_in_bank_1_to_127(string board, int bank, string code, string message)
    {
        Module("m", "fn f() { }\n");
        var e = Error($"import m @ levels[{bank}]\nfn main() {{ m.f() }}", Of(board));
        Assert.Equal((code, message), (e.Parts.Code, e.Description));
    }

    [Fact]
    public void An_import_without_a_number_is_told_a_bank_that_a_module_can_use()
    {
        Module("m", "fn f() { }\n");
        var e = Error("import m @ levels\nfn main() { m.f() }", Of("magicdesk"));
        Assert.Equal("E0158", e.Parts.Code);
        Assert.Contains("'@ levels[1]'", e.Description);
    }

    /// <summary>A bank has room for 8,183 bytes of modules on `magicdesk` and 8,176 on `atarimax`, to the byte.</summary>
    [Theory]
    [InlineData("magicdesk", 8183)]
    [InlineData("atarimax", 8176)]
    public void A_module_past_its_banks_room_is_an_error(string board, int room)
    {
        var f = Of(board);
        Assert.Equal(room, f.Room.Last - f.Room.First + 1);
        const string Main = "import m @ levels[1]\nfn main() { asm { lda m.T } }";
        Module("m", $"data T: [u8; {room}] = repeat(1, {room})\n");
        var rom = Rom(Compile(Main, f));
        Assert.All(rom[(BankSize + f.Room.First - f.Window)..(BankSize + f.Room.Last - f.Window + 1)], b => Assert.Equal(1, b));
        Module("m", $"data T: [u8; {room + 1}] = repeat(1, {room + 1})\n");
        var e = Error(Main, f);
        Assert.Equal(("E0010", $"Bank 1 of 'levels' needs {room + 1} bytes, but a bank has {room}: m ({room + 1} bytes). Move a module to another bank, or make one smaller"), (e.Parts.Code, e.Description));
    }

    [Theory]
    [InlineData("magicdesk", "$8004", "E1032", "'m.T' at $8004-$8005 covers the header ($8000-$8008), which the board 'magicdesk' needs at the start of every bank. Move the data above it")]
    [InlineData("magicdesk", "$8008", "E1032", "'m.T' at $8008-$8009 covers the header ($8000-$8008), which the board 'magicdesk' needs at the start of every bank. Move the data above it")]
    [InlineData("atarimax", "$BFEF", "E0114", "'m.T' at $BFEF-$BFF0 covers the reset stub ($BFF0-$BFFF), which the board 'atarimax' needs at the end of every bank. Move the data below it")]
    [InlineData("atarimax", "$BFFA", "E0114", "'m.T' at $BFFA-$BFFB covers the reset stub ($BFF0-$BFFF), which the board 'atarimax' needs at the end of every bank. Move the data below it")]
    public void Data_may_not_be_on_a_banks_own_bytes(string board, string at, string code, string message)
    {
        Module("m", $"data T: [u8; 2] @ {at} = [1, 2]\n");
        var e = Error("import m @ levels[1]\nfn main() { asm { lda m.T } }", Of(board));
        Assert.Equal((code, message), (e.Parts.Code, e.Description));
    }

    [Theory]
    [InlineData("magicdesk", "$8100")]
    [InlineData("atarimax", "$A100")]
    public void The_programs_own_data_may_not_be_in_the_bank_window(string board, string at)
    {
        var e = Error($"data T: [u8; 1] @ {at} = [1]\nfn main() {{ asm {{ lda T }} }}", Of(board));
        Assert.Equal("E1033", e.Parts.Code);
        Assert.EndsWith("Move it out of the window, or put its module in a bank with 'import m @ area[n]'", e.Description);
    }

    [Theory]
    [InlineData("magicdesk", "\"$0801..=$8FFF\"")]
    [InlineData("atarimax", "\"$2000..=$2FFF\", \"$A000..=$AFFF\"")]
    public void The_program_may_not_be_in_the_bank_window(string board, string ranges) =>
        Assert.Equal("E1034", Error("fn main() { }", Of(board), build: $$"""{ "cartridge": { "board": "{{board}}" }, "memory": { "program": [ {{ranges}} ] } }""").Parts.Code);

    /// <summary>The startup code copies from the stack's page, with its pointers in zero page: nothing it copies may go there.</summary>
    [Fact]
    public void Nothing_is_copied_over_the_startup_codes_copier()
    {
        var e = Error("data T: [u8; 4] @ $01F0 = [1, 2, 3, 4]\nfn main() { asm { lda T } }", Of("magicdesk"), "\"reserved\": [ \"$0100..=$01FF\" ]");
        Assert.Equal("E1035", e.Parts.Code);
    }

    [Theory]
    [InlineData("magicdesk", "c64", "standard")]
    [InlineData("atarimax", "atari", "standard")]
    public void A_boards_module_is_for_that_board(string module, string target, string board)
    {
        var platform = Targets.ByName(target)!;
        string source = $"import {module}\nfn main() {{ {module}.select(1) }}";
        var e = Error(source, Of(module), build: $$"""{ "cartridge": { "board": "{{board}}" } }""");
        Assert.Equal(("E0720", $"'{module}' selects banks on the board '{module}', but the build names '{board}'. Remove the import, or give the build \"cartridge\": {{ \"board\": \"{module}\", ... }}"), (e.Parts.Code, e.Description));
        Assert.Equal("E0720", Error(source, Of(module), build: "{ }").Parts.Code);
        Assert.Equal(target, platform.Name);
    }

    /// <summary>An interrupt can come with any bank selected, so its handler is resident: from main, from the bank itself, in a table, and as a variable's initial value.</summary>
    [Theory]
    [InlineData("magicdesk", "fn main() { c64.set_irq(addr(m.tick)) }")]
    [InlineData("magicdesk", "fn main() { c64.set_kernal_irq(addr(m.tick)) }")]
    [InlineData("magicdesk", "fn main() { m.install() }")]
    [InlineData("magicdesk", "fn main() {\n    asm {\n        ldx #m.tick.lo\n    }\n}")]
    [InlineData("magicdesk", "data H: [u16; 1] = [addr(m.tick)]\nvar h: u16\nfn main() { h = H[0] }")]
    [InlineData("magicdesk", "var h: u16 = addr(m.tick)\nfn main() { h += 1 }")]
    [InlineData("atarimax", "fn main() { atari.set_dli(addr(m.tick)) }")]
    [InlineData("atarimax", "data H: [u16; 1] = [addr(m.tick)]\nvar h: u16\nfn main() { h = H[0] }")]
    [InlineData("atarimax", "var h: u16 = addr(m.tick)\nfn main() { h += 1 }")]
    public void A_vector_may_not_point_into_the_bank_area(string board, string main)
    {
        var f = Of(board);
        Module("m", $"import {f.Platform.Name}\nvar n: u8\ninterrupt fn tick() {{ n += 1 }}\nfn install() {{ {(board == "magicdesk" ? "c64.set_irq" : "atari.set_dli")}(addr(tick)) }}\n");
        var e = Error($"import {f.Platform.Name}\nimport m @ levels[1]\n{main}", f);
        Assert.Equal("E1036", e.Parts.Code);
        Assert.Contains("'m.tick' is an interrupt handler in bank 1 of the bank area 'levels', but an interrupt can come with any bank selected.", e.Description);
    }

    [Fact]
    public void A_handler_may_call_a_bank_through_an_interface_and_a_part_may_be_there()
    {
        var f = Of("magicdesk");
        Module("api", "fn step() @ $9000\n");
        foreach (string m in new[] { "m1", "m2" }) Module(m, "var n: u8\nfn step() { n += 1 }\n");
        Compile("import c64\nimport api\nimport m1 @ levels[1] implements api\nimport m2 @ levels[2] implements api\ninterrupt fn tick() { api.step() }\nfn main() { c64.set_irq(addr(tick)) }", f);
    }

    [Theory]
    [InlineData("magicdesk")]
    [InlineData("atarimax")]
    public void A_program_too_large_for_the_ram_is_told_to_use_banks(string board)
    {
        var e = Error(string.Concat(Enumerable.Range(0, 6).Select(i => $"data t{i}: [u8; 7000] = repeat({i}, 7000)\n")) +
            "fn main() {\n    asm {\n" + string.Concat(Enumerable.Range(0, 6).Select(i => $"        lda t{i}\n")) + "    }\n}", Of(board));
        Assert.Equal("E1037", e.Parts.Code);
        Assert.EndsWith("Make the program smaller, or put modules in banks with 'import m @ area[n]'", e.Description);
    }

    /// <summary>The program goes on above the highest module's bank, so a module in the last bank leaves no room for it.</summary>
    [Theory]
    [InlineData("magicdesk")]
    [InlineData("atarimax")]
    public void The_program_needs_banks_above_the_modules(string board)
    {
        var f = Of(board);
        Module("m", "data T: [u8; 2] = [1, 2]\n");
        string Source(int bank) => $"import m @ levels[{bank}]\ndata big: [u8; 9000] = repeat(3, 9000)\nfn main() {{\n    asm {{\n        lda big\n        lda m.T\n    }}\n}}";
        Compile(Source(126), f);
        var e = Error(Source(127), f);
        Assert.Equal("E1038", e.Parts.Code);
        Assert.EndsWith("Use lower bank numbers for the modules", e.Description);
    }

    [Theory]
    [InlineData("magicdesk", "\"overlays\": { \"x\": \"$6000..=$6FFF\" }")]
    [InlineData("atarimax", "\"overlays\": { \"x\": \"$6000..=$6FFF\" }")]
    [InlineData("magicdesk", "\"chr\": { \"x\": \"$0000..=$0FFF\" }")]
    public void The_boards_have_no_overlays_and_no_chr(string board, string memory) =>
        Assert.Equal("E0577", Error("fn main() { }", Of(board), memory).Parts.Code);

    [Fact]
    public void The_atari_has_no_dos_and_a_cartridge_needs_main()
    {
        Assert.Equal("E0893", Error("import io\nfn main() { }", Of("atarimax")).Parts.Code);
        foreach (string board in new[] { "magicdesk", "atarimax" })
            Assert.NotNull(Error("fn f() { }", Of(board)).Parts.Code);
    }

    [Fact]
    public void Ranges_that_leave_no_ram_for_the_program_are_an_error()
    {
        var e = Error("fn main() { }", Of("magicdesk"), "\"reserved\": [ \"$0801..=$7FFF\" ]");
        Assert.Equal(("E1039", "No program area is left: the reserved and region ranges cover all of the RAM that the board 'magicdesk' runs the program in, $0801-$7FFF. Leave room for the program"), (e.Parts.Code, e.Description));
    }

    /// <summary>build.moves is the list of what the startup code copies: a board whose program runs from ROM has none.</summary>
    [Fact]
    public void Build_moves_has_a_value_only_where_the_program_is_copied()
    {
        File.WriteAllText(Path.Combine(_dir.FullName, "own.grousy"), "asm fn reset() {\n    lda build.moves\n    jmp build.setup\n}\n");
        var e = Error("fn main() { }", Of("magicdesk"), build: """{ "cartridge": { "board": "standard" }, "startup": "own.grousy" }""");
        Assert.Equal(("E1040", "'build.moves' has no value: only on a board whose program runs from RAM does the startup code copy it there. Remove it"), (e.Parts.Code, e.Description));
    }

    // ---------- Boards of other packages ----------

    /// <summary>The C64's package with <paramref name="board"/> before its own boards.</summary>
    private Platform C64With(string board)
    {
        string root = Path.Combine(_dir.FullName, "packages");
        Targets.In(root);
        string file = Path.Combine(root, "c64", PlatformFile.FileName), text = File.ReadAllText(file);
        Assert.Contains("\"boards\": {", text);
        File.WriteAllText(file, text.Replace("\"boards\": {", "\"boards\": {\n" + board + ","));
        return PlatformCatalog.From(root).ByName("c64")!;
    }

    private const string FixedRom = """
        "fixed": {
          "rom": [ "$A000..=$BFFF" ],
          "banks": { "area": "$8000..=$9FFF", "max": 8 },
          "variables": "$0800..=$7FFF",
          "file": { "writer": "crt", "extension": ".crt", "settings": { "type": 99 } },
          "run": { "write": "$DE00..=$DE00", "mask": "$07" }
        }
        """;

    /// <summary>The core machine, which has no plug-in's chips, also shows the banks of a board with fixed ROM (question 245 (c)); a variable may be under them.</summary>
    [Fact]
    public void A_board_with_fixed_rom_and_banks_runs_on_the_core_machine()
    {
        var platform = C64With(FixedRom);
        foreach (int n in new[] { 1, 2 }) Module($"m{n}", $"data T: [u8; 1] = [{n * 11}]\nvar start: u8 = {n}\nfn run() -> u8 {{ return T[0] + start }}\n");
        const string Source = """
            import m1 @ levels[0]
            import m2 @ levels[2]
            var a: u8
            var b: u8
            var under: u8 @ $8100
            fn main() {
                asm {
                    lda #2
                    sta $DE00
                }
                b = m2.run()
                asm {
                    lda #0
                    sta $DE00
                }
                a = m1.run()
                under = 1
            }
            """;
        var r = Run.Program(Source, sourcePath: MainPath, platform: platform, build: """{ "cartridge": { "board": "fixed" }, "memory": { "banks": { "levels": "$8000..=$9FFF" } } }""");
        Assert.Equal((12, 24), (r.U8("a"), r.U8("b")));
        Assert.Equal(CrtHeader + 4 * (ChipHeader + BankSize), r.Result.File.Length);
    }

    /// <summary>One rule for every board with banks in a machine with RAM: a variable may be under a bank's bytes too, not only where the bank is empty.</summary>
    [Theory]
    [InlineData("$8001")]
    [InlineData("$8100")]
    public void A_variable_may_be_under_a_banks_bytes_on_a_board_with_fixed_rom(string at)
    {
        var platform = C64With(FixedRom);
        Module("m", "data T: [u8; 9] = repeat(1, 9)\n");
        var r = GrousyCompiler.Compile($"import m @ levels[1]\nvar u: u8 @ {at}\nfn main() {{\n    u = 1\n    asm {{ lda m.T }}\n}}",
            new() { Platform = platform, SourcePath = MainPath, Build = Project.ForSource(platform, """{ "cartridge": { "board": "fixed" }, "memory": { "banks": { "levels": "$8000..=$9FFF" } } }""", MainPath) });
        Assert.Equal((0x8000, at), (r.Symbols["m.T"], $"${r.Symbols["u"]:X4}"));
    }

    private const string Tiny = """
        "tiny": {
          "program": [ "$0801..=$7FFF" ],
          "banks": { "area": "$8000..=$9FFF", "max": 3 },
          "startup": "magicdesk_startup.grousy",
          "eachBank": { "first": 9 },
          "file": { "writer": "crt", "extension": ".crt", "settings": { "type": 19 } }
        }
        """;

    /// <summary>
    /// A program that needs more banks than the board has. Lower numbers for the modules are the fix only where they free enough banks; else,
    /// and with no module in a bank, the program is too large. (The packages' own boards have banks for all of the RAM.)
    /// </summary>
    [Theory]
    [InlineData(0, 25000, "E1042", "The program needs 4 banks, and the board 'tiny' has at most 3. Make the program smaller")]
    [InlineData(1, 18000, "E1042", "The program needs 4 banks, and the board 'tiny' has at most 3. Make the program smaller")]
    [InlineData(2, 18000, "E1042", "The program needs 4 banks, and the board 'tiny' has at most 3. Make the program smaller")]
    [InlineData(2, 9000, "E1038", "The program goes on in the banks above the highest module's, which is bank 2, and needs 4 banks; the board 'tiny' has at most 3. Use lower bank numbers for the modules")]
    public void A_program_larger_than_the_boards_banks_is_told_what_helps(int bank, int size, string code, string message)
    {
        var platform = C64With(Tiny);
        Module("m", "data T: [u8; 2] = [1, 2]\n");
        string import = bank == 0 ? "" : $"import m @ levels[{bank}]\n", use = bank == 0 ? "" : "        lda m.T\n";
        var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile($"{import}data big: [u8; {size}] = repeat(3, {size})\nfn main() {{\n    asm {{\n        lda big\n{use}    }}\n}}",
            new() { Platform = platform, SourcePath = MainPath, Build = Project.ForSource(platform, """{ "cartridge": { "board": "tiny" }, "memory": { "banks": { "levels": "$8000..=$9FFF" } } }""", MainPath) }));
        Assert.Equal((code, message), (e.Parts.Code, e.Description));
    }

    /// <summary>Modules in banks of their own can share one, which the error says only where the board's banks could then be enough.</summary>
    [Theory]
    [InlineData(2, 9000, "Make the program smaller, or put modules together in one bank")]
    [InlineData(5000, 9000, "Make the program smaller")]        // the two modules do not fit in one bank
    [InlineData(2, 18000, "Make the program smaller")]          // too large with one bank of modules
    public void A_program_larger_than_the_boards_banks_is_told_when_modules_can_share_one(int module, int size, string fix)
    {
        var platform = C64With(Tiny);
        foreach (string name in new[] { "m1", "m2" }) Module(name, $"data T: [u8; {module}] = repeat(1, {module})\n");
        CompileResult WithSecondIn(int bank) => GrousyCompiler.Compile(
            $"import m1 @ levels[1]\nimport m2 @ levels[{bank}]\ndata big: [u8; {size}] = repeat(3, {size})\nfn main() {{\n    asm {{\n        lda big\n        lda m1.T\n        lda m2.T\n    }}\n}}",
            new() { Platform = platform, SourcePath = MainPath, Build = Project.ForSource(platform, """{ "cartridge": { "board": "tiny" }, "memory": { "banks": { "levels": "$8000..=$9FFF" } } }""", MainPath) });
        var e = Assert.Throws<CompileError>(() => WithSecondIn(2));
        Assert.Equal(("E1042", $"The program needs {(size > 16000 ? 5 : 4)} banks, and the board 'tiny' has at most 3. {fix}"), (e.Parts.Code, e.Description));
        if (fix.Contains("together")) Assert.Equal(4 * BankSize, Rom(WithSecondIn(1)).Length);     // three banks used, and a .crt holds a power of two
        else Assert.Throws<CompileError>(() => WithSecondIn(1));
    }

    [Fact]
    public void A_board_that_names_no_bank_register_does_not_run()
    {
        var platform = C64With(FixedRom.ReplaceLineEndings("\n").Replace(",\n  \"run\": { \"write\": \"$DE00..=$DE00\", \"mask\": \"$07\" }", ""));
        var program = GrousyCompiler.Compile("fn main() { }", new() { Platform = platform, Build = Project.ForSource(platform, """{ "cartridge": { "board": "fixed" } }""", "main.grousy") });
        var e = Assert.Throws<RunError>(() => Runner.Run(program));
        Assert.Contains("grousy run has no model of the bank register of the board 'fixed', which names none in its \"run\". Use an emulator of the machine to run it", e.Message);
    }
}
