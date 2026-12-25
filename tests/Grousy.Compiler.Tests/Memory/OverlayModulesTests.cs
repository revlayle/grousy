namespace Grousy.Compiler.Tests;

/// <summary>Several modules in one overlay, <c>import song1 @ level1</c> (spec 8.5, Game fixes 1), and the report's line for a resident module that only one overlay or bank uses (13).</summary>
public class OverlayModulesTests : TempFolderTest
{
    private const string Level1 = """
        import song1
        data header: [u8; 2] @ $6000 = [11, 12]
        var score: u8 = 10
        fn run() -> u8 using A { score += song1.next(); return score }
        fn half() -> u8 using A { return score >> 1 }
        """;

    /// <summary>Calls back into level1, and uses its variable and data.</summary>
    private const string Song1 = """
        import level1
        data notes: [u8; 3] @ $6010 = [5, 6, 7]
        data more: [u8; 4] = [1, 2, 3, 4]
        var at: u8 = 1
        fn next() -> u8 using A { at += 1; return notes[at & 1] + level1.header[0] + level1.half() + more[3] }
        fn place() -> u8 using A { return at }
        """;

    private const string Level2 = """
        import song2
        fn run() -> u8 using A { return song2.next() }
        """;

    private const string Song2 = """
        data notes: [u8; 2] @ $6000 = [77, 78]
        var at: u8
        fn next() -> u8 using A { at += 1; return notes[at] }
        """;

    private const string Header = """
        import level1 @ levels
        import song1 @ level1
        import song2 @ level2
        import level2 @ levels
        fn load(n: u8 using A) @ $C000 keeps X, Y

        """;

    private string Write(params (string Name, string Text)[] files)
    {
        foreach (var (name, text) in new[] { ("level1", Level1), ("song1", Song1), ("level2", Level2), ("song2", Song2) }.Concat(files))
            File.WriteAllText(Path.Combine(_dir.FullName, name + ".grousy"), text);
        return Path.Combine(_dir.FullName, "main.grousy");
    }

    /// <summary>Copies the overlay named level1 or level2 to its address, as loading its file does.</summary>
    private static readonly IReadOnlyDictionary<int, Action<Run>> Loader = new Dictionary<int, Action<Run>>
    {
        [0xC000] = run =>
        {
            var file = run.Result.Overlays.Single(o => o.Name == $"level{run.Cpu.A}");
            run.Ram.Load((ushort)file.LoadAddress, file.Image);
        },
    };

    private static string Areas(string first = "$0801", string more = "") =>
        $$"""{ "memory": { "program": [ "{{first}}..=$5FFF" ], "overlays": { "levels": "$6000..=$6FFF", "other": "$7000..=$7FFF" }{{more}} } }""";

    private CompileResult Compile(string main, string? build = null, params (string Name, string Text)[] files) =>
        Run.Compile(main, sourcePath: Write(files), platform: Targets.C64, build: build ?? Areas());

    [Theory]
    [InlineData("c64", "$0801")]
    [InlineData("atari", "$2000")]
    [InlineData("apple2", "$0800")]
    public void An_overlay_of_two_modules_is_one_file_and_each_load_sets_the_variables_of_both(string platform, string first)
    {
        var r = Run.Program(Header + """
            var a: u8
            var b: u8
            var c: u8
            var d: u8
            var p: u8
            var q: u8
            fn main() {
                load(1)
                a = level1.run()        // 10 + 5 + 11 + 5 + 4
                b = level1.run()        // 35 + 6 + 11 + 17 + 4
                p = song1.place()       // 3
                load(2)
                c = level2.run()        // 78
                load(1)
                q = song1.place()       // 1 again
                d = level1.run()        // 35 again
            }
            """, sourcePath: Write(), traps: Loader, platform: Targets.All.Single(p => p.Name == platform), build: Areas(first));
        Assert.Equal((35, 73, 3, 78, 1, 35), (r.U8("a"), r.U8("b"), r.U8("p"), r.U8("c"), r.U8("q"), r.U8("d")));
        Assert.Equal(["level1", "level2"], r.Result.Overlays.Select(o => o.Name).Order());
        var one = r.Result.Overlays.Single(o => o.Name == "level1");
        Assert.Equal(0x6000, one.LoadAddress);
        Assert.Equal(["level1", "song1"], one.Modules);
        Assert.Equal(new byte[] { 11, 12 }, one.Image[..2]);
        Assert.Equal(new byte[] { 5, 6, 7 }, one.Image[0x10..0x13]);
        Assert.Equal((10, 1), (one.Image[r.Address("level1.score") - 0x6000], one.Image[r.Address("song1.at") - 0x6000]));
        // Nothing of the four modules is resident, and they are listed.
        Assert.DoesNotContain(r.Result.Sections, s => s.Overlay is null && s.Module is "level1" or "song1" or "level2" or "song2" && s.Overlay is null);
        Assert.Matches(@"level1\.\w+ \(level1, song1\): \d+ of 4096 bytes", r.Result.Report);
        Assert.Matches(@"level2\.\w+ \(level2, song2\): \d+ of 4096 bytes", r.Result.Report);
        Assert.Empty(r.Result.Warnings);
    }

    [Fact]
    public void A_module_that_nothing_uses_is_not_warned_and_not_listed()
    {
        var r = Compile("import level1 @ levels\nimport song1 @ level1\nimport idle @ level1\nfn main() { level1.run() }", null, ("idle", "fn go() { }"));
        Assert.Empty(r.Warnings);
        Assert.Equal(["level1", "song1"], r.Overlays.Single().Modules);
    }

    /// <summary>The overlay's own module may have nothing in the program, and its modules may be in any number.</summary>
    [Fact]
    public void An_overlay_whose_own_module_is_empty()
    {
        var r = Compile("import empty @ levels\nimport song2 @ empty\nimport level2 @ empty\nfn main() { level2.run() }", null, ("empty", "const N = 1"));
        Assert.Equal("empty", r.Overlays.Single().Name);
        Assert.InRange(r.Symbols["song2.next"], 0x6000, 0x6FFF);
        Assert.InRange(r.Symbols["level2.run"], 0x6000, 0x6FFF);
    }

    /// <summary>Two overlays of one area are never there together, whichever of their modules names whichever.</summary>
    [Fact]
    public void A_module_may_not_use_another_overlays()
    {
        Assert.Contains("'level2.run' calls 'song1.place', but the modules level2 and song1 are both in the overlay area 'levels'",
            Message(Header + "fn main() { level2.run() }", ("level2", "import song1\nfn run() { song1.place() }")));
        Assert.Contains("'song1.at' belongs to song1, which is in the same overlay area 'levels' as song2",
            Message(Header + "fn main() { song2.next() }", ("song2", "import song1\nfn next() { song1.at = 1 }")));
    }

    [Fact]
    public void The_table_of_the_overlays_own_module()
    {
        var r = Compile(Header.Replace("import level1 @ levels", "import api\nimport level1 @ levels implements api") + "fn main() { load(1); api.go() }", null,
            ("api", "fn go() @ $6020"), ("level1", "import song1\nfn go() { song1.next() }\ndata header: [u8; 1] = [1]\nfn half() -> u8 using A { return 1 }"));
        var one = r.Overlays.Single(o => o.Name == "level1");
        Assert.Equal(["level1", "song1"], one.Modules);
        Assert.Equal(0x4C, one.Image[0x20]);
    }

    private string Message(string main, params (string Name, string Text)[] files) =>
        Assert.Throws<Syntax.CompileError>(() => Compile(main, null, files)).Description;

    [Theory]
    [InlineData("import song1 @ level1\nimport level1", 1, 16, "'level1' is a resident module, not an overlay. Place it with 'import level1 @ area', or remove '@ level1'")]
    [InlineData("import level1 @ levels\nimport song1 @ level1\nimport song2 @ song1", 3, 16, "'song1' is in the overlay 'level1'. Write '@ level1'")]
    [InlineData("import level1 @ levels\nimport song1 @ level1[1]", 2, 23, "'level1' is a module, which has no banks. Remove '[...]'")]
    [InlineData("import song1 @ song1", 1, 16, "'@ song1' puts 'song1' in its own overlay, so no area is named. Write the name of an overlay area, or of a module that is placed in one")]
    [InlineData("import song1 @ song2\nimport song2 @ song1", 1, 16, "'@ song2' puts 'song1' in its own overlay, so no area is named. Write the name of an overlay area, or of a module that is placed in one")]
    [InlineData("import level1 @ levels\nimport api\nimport song1 @ level1 implements api", 3, 34, "'song1' is in the overlay 'level1', and the table of an interface belongs to the overlay's own module. Write 'implements' on the import of 'level1'")]
    [InlineData("import song1 @ level1", 1, 16, "The build's map has no overlay area 'level1'. Add \"overlays\": { \"level1\": \"first..=last\" } to the build's \"memory\"")]
    [InlineData("import level1 @ nowhere\nimport song1 @ level1", 1, 17, "The build's map has no overlay area 'nowhere'. Add \"overlays\": { \"nowhere\": \"first..=last\" } to the build's \"memory\"")]
    public void Reports_errors(string imports, int line, int column, string message)
    {
        string path = Write(("api", "fn next() @ $6000"), ("level1", "fn run() { }"), ("song1", "fn next() { }"));
        string main = imports + "\nfn main() { }";
        Expect.Error(() => Run.Compile(main, sourcePath: path, platform: Targets.C64, build: Areas()), line, column, message);
    }

    /// <summary>In a bank the modules share it by its number (12.2), in either order of the imports.</summary>
    [Theory]
    [InlineData("import level1 @ levels[1]\nimport song1 @ level1", 2)]
    [InlineData("import song1 @ level1\nimport level1 @ levels[1]", 1)]
    public void A_module_of_a_bank(string imports, int line)
    {
        string path = Write(("level1", "fn run() { }"), ("song1", "fn next() { }"));
        Expect.Error(() => Run.Compile(imports + "\nfn main() { }", sourcePath: path, platform: Targets.Nes,
            build: """{ "cartridge": { "board": "uxrom", "options": [ "vertical" ] }, "memory": { "banks": { "levels": "$8000..=$BFFF" } } }"""),
            line, 16, "'level1' is in a bank of 'levels', whose modules share it by its number. Write '@ levels[1]'");
    }

    /// <summary>An area's name may not be a name of the main file, or of a module it imports (spec 8.4): '@ name' would be ambiguous.</summary>
    [Theory]
    [InlineData("import levels @ levels\nfn main() { }", "The overlay area 'levels' has the name of an imported module, so '@ levels' would be ambiguous. Rename the area")]
    [InlineData("const levels = 1\nfn main() { }", "The overlay area 'levels' has the name of a constant of the main file (line 1), so '@ levels' would be ambiguous. Rename the area")]
    public void An_area_with_the_name_of_a_module_or_a_constant(string main, string message) =>
        Assert.Equal(message, Message(main, ("levels", "fn run() { }")));

    [Fact]
    public void An_overlay_that_does_not_fit_lists_its_modules()
    {
        string path = Write();
        var e = Assert.Throws<Syntax.CompileError>(() => Run.Compile(Header + "fn main() { level1.run() }", sourcePath: path, platform: Targets.C64,
            build: Areas().Replace("$6000..=$6FFF", "$6000..=$6020")));
        Assert.Matches(@"^The overlay 'level1' needs \d+ bytes of code, data and variables, plus 5 bytes of fixed data, but its area \$6000-\$6020 has 33: (level1|song1) \(\d+ bytes\), (level1|song1) \(\d+ bytes\)\. Make the area larger, or leave one of the modules out of it$", e.Description);
        Assert.Equal(1, e.Pos.Line);   // the import of level1, not of song1
    }

    // ---------- Resident modules that one overlay uses ----------

    private static List<string> UsedOnly(CompileResult r) => [.. r.Report.Split('\n').Where(l => l.StartsWith("Used only by")).Select(l => l.TrimEnd())];

    private const string Tables = "data big: [u8; 100] = [i for i in 0..100]\nfn at(i: u8 using X) -> u8 using A { return big[i] }";

    [Fact]
    public void The_report_names_a_resident_module_that_one_overlay_uses()
    {
        const string main = "import level2 @ levels\nimport third @ levels\nfn main() { level2.run(); third.run() EXTRA }";
        (string, string) third = ("third", "fn run() { }");
        // Direct use: a call, data by its address, and an address in the overlay's data.
        foreach (string level2 in new[] { "fn run() { tables.at(1) }", "var x: u16\nfn run() { x = addr(tables.big) as u16 }", "data t: [ptr u8; 1] = [addr(tables.big)]\nvar x: u8\nfn run() { x = (t[0] as u16).lo }" })
            Assert.Matches(@"^Used only by the overlay 'level2', but resident: tables, 10\d bytes$",
                Assert.Single(UsedOnly(Compile(main.Replace(" EXTRA", ""), null, third, ("tables", Tables), ("level2", "import tables\n" + level2)))));
        // Through another module, which is named too.
        var through = UsedOnly(Compile(main.Replace(" EXTRA", ""), null, third, ("tables", Tables), ("mid", "import tables\nfn go() { tables.at(2) }"), ("level2", "import mid\nfn run() { mid.go() }")));
        Assert.Equal(2, through.Count);
        Assert.Contains(through, l => l.StartsWith("Used only by the overlay 'level2', but resident: mid, "));
        Assert.Contains(through, l => l.StartsWith("Used only by the overlay 'level2', but resident: tables, "));
        // Resident code uses it too, itself or through a module; or two overlays do.
        (string, string) uses = ("level2", "import tables\nfn run() { tables.at(1) }");
        Assert.Empty(UsedOnly(Compile("import tables\n" + main.Replace(" EXTRA", "; tables.at(3)"), null, third, ("tables", Tables), uses)));
        Assert.Empty(UsedOnly(Compile("import mid\n" + main.Replace(" EXTRA", "; mid.go()"), null, third, ("tables", Tables), ("mid", "import tables\nfn go() { tables.at(2) }"), uses)));
        Assert.Empty(UsedOnly(Compile(main.Replace(" EXTRA", ""), null, ("third", "import tables\nfn run() { tables.at(4) }"), ("tables", Tables), uses)));
        // Placed in the overlay: resident no more.
        Assert.Empty(UsedOnly(Compile("import tables @ level2\n" + main.Replace(" EXTRA", ""), null, third, ("tables", Tables), uses)));
        // A program without overlays has no such line.
        Assert.Empty(UsedOnly(Compile("import level2\nfn main() { level2.run() }", null, ("tables", Tables), uses)));
    }

    [Fact]
    public void The_modules_of_one_overlay_count_as_one_user()
    {
        var r = Compile(Header + "fn main() { level1.run(); level2.run() }", null, ("tables", Tables),
            ("level1", "import tables\nimport song1\nfn run() { tables.at(1); song1.go() }"), ("song1", "import tables\nfn go() { tables.at(2) }"));
        Assert.StartsWith("Used only by the overlay 'level1', but resident: tables, ", Assert.Single(UsedOnly(r)));
    }

    [Fact]
    public void The_report_names_a_resident_module_that_one_bank_uses()
    {
        string path = Write(("tables", Tables), ("level1", "import tables\nfn run() { tables.at(1) }"));
        var r = Run.Compile("import uxrom\nimport level1 @ levels[1]\nfn main() { uxrom.select(1); level1.run() }", sourcePath: path, platform: Targets.Nes,
            build: """{ "cartridge": { "board": "uxrom", "options": [ "vertical" ] }, "memory": { "banks": { "levels": "$8000..=$BFFF" } } }""");
        Assert.Matches(@"^Used only by bank 1 of 'levels', but resident: tables, 10\d bytes$", Assert.Single(UsedOnly(r)));
    }
}
