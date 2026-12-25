namespace Grousy.Compiler.Tests;

/// <summary><c>excludes</c> on an <c>interrupt fn</c> (spec 6.3, 8.1, Game fixes 1): two handlers that never run at the same time.</summary>
public class ExcludesTests : TempFolderTest
{
    /// <summary>A module with a private variable that every tick changes, and a helper with a frame.</summary>
    private const string Sound = """
        private var playing: u8
        private fn step(by: u8) -> u8 {
            var t: [u8; 3]
            for i in 0..3 { t[i] = by + i }
            return t[1]
        }
        fn tick(by: u8) { playing += step(by) }
        fn now() -> u8 using A { return playing }
        """;

    private string Main(string sound = Sound, params (string Name, string Text)[] more)
    {
        foreach (var (name, text) in more.Append(("sound", sound))) File.WriteAllText(Path.Combine(_dir.FullName, name + ".grousy"), text);
        return Path.Combine(_dir.FullName, "main.grousy");
    }

    private CompileResult Compile(string source, params (string Name, string Text)[] more) => Run.Compile(source, sourcePath: Main(more: more), platform: Targets.C64);

    private const string Install = """
        fn install_game() { asm { sei
            lda #game_irq.lo
            sta $FFFE
            lda #game_irq.hi
            sta $FFFF
            cli } }
        fn install_page() { asm { sei
            lda #page_irq.lo
            sta $FFFE
            lda #page_irq.hi
            sta $FFFF
            cli } }

        """;

    /// <summary>The gap that asked for it: one handler runs while a stage does, the other while a page of text shows; both call the sound module.</summary>
    [Trait("Platform", "c64")]
    [Theory]
    [InlineData("excludes game_irq", "")]
    [InlineData("", "excludes page_irq")]
    [InlineData("excludes game_irq", "excludes page_irq")]
    [InlineData("saves A, X, Y excludes game_irq", "")]
    public void Two_handlers_share_a_module(string page, string game)
    {
        string source = $$"""
            import sound
            var games: u8
            var pages: u8
            var played: u8
            interrupt fn game_irq() {{game}} { sound.tick(2); games += 1 }
            interrupt fn page_irq() {{page}} { sound.tick(9); pages += 1 }
            {{Install}}
            fn main() {
                install_game()
                while games < 5 { }
                install_page()
                while pages < 4 { }
                install_game()
                while games < 8 { }
                asm { sei }
            }
            """;
        var r = Run.Program(source, irqEvery: 700, sourcePath: Main(), platform: Targets.C64);
        Assert.Equal((r.U8("games") * 3 + r.U8("pages") * 10) & 0xFF, r.U8("sound.playing"));
        Assert.True(r.U8("games") >= 8 && r.U8("pages") >= 4);
        // Not used from two roots any more: in no list of the report.
        Assert.DoesNotContain("reachable from two roots", r.Result.Report);
    }

    private const string TwoHandlers = """
        var out: u8
        fn game_part(a: u8) { var g: [u8; 5]; for i in 0..5 { g[i] = a + i }; out = g[out & 3] }
        fn page_part(a: u8) { var p: [u8; 7]; for i in 0..7 { p[i] = a + i }; out = p[out & 3] }
        fn both(a: u8) { var b: [u8; 4]; for i in 0..4 { b[i] = a + i }; out = b[out & 3] }
        interrupt fn game_irq() { game_part(1); both(1) }
        interrupt fn page_irq() EXCLUDES { page_part(2); both(2) }
        fn main() { var m: [u8; 6]; for i in 0..6 { m[i] = i }; out = m[out & 3] }
        """;

    [Fact]
    public void The_frames_of_two_excluded_handlers_share_memory()
    {
        var (with, without) = (Run.Compile(TwoHandlers.Replace("EXCLUDES", "excludes game_irq")), Run.Compile(TwoHandlers.Replace("EXCLUDES ", "")));
        Assert.Equal(with.Symbols["game_part.g"], with.Symbols["page_part.p"]);
        Assert.NotEqual(without.Symbols["game_part.g"], without.Symbols["page_part.p"]);
        Assert.Contains("both (", without.Report[without.Report.IndexOf("reachable from two roots")..]);
        Assert.DoesNotContain("reachable from two roots", with.Report);
        // main's frame, and a function that both call, overlap neither.
        Assert.True(with.Symbols["main.m"] + 6 <= with.Symbols["game_part.g"]);
        Assert.True(with.Symbols["both.b"] != with.Symbols["main.m"]);
    }

    /// <summary>A global that only handlers excluding each other use is not volatile: its value stays in a register within one of them.</summary>
    [Fact]
    public void A_global_of_two_excluded_handlers_is_not_volatile()
    {
        string source = """
            var count: u8
            var x: u8
            interrupt fn a() { x = count; x = count + 1 }
            interrupt fn b() EXCLUDES { count += 1 }
            fn main() { }
            """;
        Assert.Equal(1, Listing.Count(Listing.Instructions(Run.Compile(source.Replace("EXCLUDES", "excludes a")), "a"), "lda count"));
        Assert.Equal(2, Listing.Count(Listing.Instructions(Run.Compile(source.Replace("EXCLUDES ", "")), "a"), "lda count"));
    }

    /// <summary>It holds for the pair only: with three handlers each pair must be excluded, and main is never excluded.</summary>
    [Theory]
    [InlineData("excludes b, c", "excludes c", "", null)]
    [InlineData("excludes b", "excludes c", "excludes a", null)]
    [InlineData("excludes b", "excludes c", "", "'sound.tick' (called from the interrupt handler 'a') and 'sound.tick' (called from the interrupt handler 'c')")]
    [InlineData("excludes b, c", "", "", "'sound.tick' (called from the interrupt handler 'b') and 'sound.tick' (called from the interrupt handler 'c')")]
    [InlineData("", "excludes a, c", "", "'sound.tick' (called from the interrupt handler 'a') and 'sound.tick' (called from the interrupt handler 'c')")]
    [InlineData("", "", "", "'sound.tick' (called from the interrupt handler 'a') and 'sound.tick' (called from the interrupt handler 'b')")]
    public void Each_pair_of_three_handlers(string a, string b, string c, string? error)
    {
        string source = $$"""
            import sound
            interrupt fn a() {{a}} { sound.tick(1) }
            interrupt fn b() {{b}} { sound.tick(2) }
            interrupt fn c() {{c}} { sound.tick(3) }
            fn main() { }
            """;
        if (error is null) Compile(source);
        else
        {
            var e = Assert.Throws<Syntax.CompileError>(() => Compile(source));
            Assert.Equal($"{error} both use 'sound.playing', a private variable of its module. An interrupt could change it while the other is using it. " +
                "Call functions of this module from only main or only one interrupt handler", e.Description);
        }
    }

    [Fact]
    public void Main_is_not_excluded()
    {
        var e = Assert.Throws<Syntax.CompileError>(() => Compile("""
            import sound
            interrupt fn a() { sound.tick(1) }
            interrupt fn b() excludes a { sound.tick(2) }
            fn main() { sound.tick(3) }
            """));
        Assert.Contains("(called from main)", e.Description);
    }

    /// <summary>A handler of another module by its qualified name, and one module's handler naming another's.</summary>
    [Fact]
    public void A_handler_of_a_module()
    {
        const string page = "import sound\nvar n: u8\ninterrupt fn irq() { sound.tick(1); n += 1 }";
        const string main = """
            import sound
            import page
            interrupt fn game() EXCLUDES { sound.tick(2) }
            fn main() { asm { lda #page.irq.lo } }
            """;
        Compile(main.Replace("EXCLUDES", "excludes page.irq"), ("page", page));
        Assert.Throws<Syntax.CompileError>(() => Compile(main.Replace("EXCLUDES ", ""), ("page", page)));
        // Named only there, the import is used.
        Assert.DoesNotContain(Compile(main.Replace("EXCLUDES", "excludes page.irq").Replace("asm { lda #page.irq.lo }", ""), ("page", page)).Warnings, w => w.Parts.Code == "W0010");
    }

    [Fact]
    public void Excludes_is_an_ordinary_name_elsewhere()
    {
        var r = Run.Program("""
            var excludes: u8
            fn saves(a: u8) -> u8 { return a + 1 }
            fn main() { excludes = 3; excludes = saves(excludes) }
            """);
        Assert.Equal(4, r.U8("excludes"));
    }

    [Theory]
    [InlineData("fn f() excludes h { }", 8, "'excludes' belongs to 'interrupt fn': it names other handlers, which never run at the same time. Remove 'excludes'")]
    [InlineData("asm fn f() excludes h { rts }", 12, "'excludes' belongs to 'interrupt fn': it names other handlers, which never run at the same time. Remove 'excludes'")]
    [InlineData("fn f() @ $C000 excludes h", 16, "'excludes' belongs to 'interrupt fn': it names other handlers, which never run at the same time. Remove 'excludes'")]
    [InlineData("interrupt fn f() excludes { }", 27, "Expected the name of a handler after 'excludes', found '{'. Write e.g. 'excludes game_irq'")]
    [InlineData("interrupt fn f() excludes h saves A { }", 29, "'saves' comes before 'excludes'. Write it first: 'saves A, X excludes game_irq'")]
    [InlineData("interrupt fn f() excludes nope { }", 27, "'nope' is not declared. Check the spelling, or declare it")]
    [InlineData("interrupt fn f() excludes plain { }", 27, "'plain' is not an interrupt fn, so 'f' cannot exclude it: 'excludes' names handlers. Write the name of an interrupt fn, or remove it")]
    [InlineData("interrupt fn f() excludes v { }", 27, "'v' is not an interrupt fn, so 'f' cannot exclude it: 'excludes' names handlers. Write the name of an interrupt fn, or remove it")]
    [InlineData("interrupt fn f() excludes f { }", 27, "'f' is this handler. Write the name of the other one")]
    [InlineData("interrupt fn f() excludes h, h { }", 30, "'h' is named twice after 'excludes'. Remove one")]
    [InlineData("interrupt fn f() excludes h { top() }\ninterrupt fn top() excludes h { }", -29, "'top' is called by 'f'. Write 'excludes' on 'f'")]
    [InlineData("interrupt fn f() excludes top { }\ninterrupt fn g() { top() }\ninterrupt fn top() { }", 27, "'top' is called by 'g', so it is not a handler by itself. Write 'g' in its place")]
    [InlineData("interrupt fn f() excludes top { top() }\ninterrupt fn top() { }", 27, "'top' is called by 'f', so it is not a handler by itself. Remove it")]
    public void Reports_errors(string source, int column, string message) =>
        Expect.Error(source + "\ninterrupt fn h() { }\nfn plain() { }\nvar v: u8\nfn main() { }", column < 0 ? 2 : 1, Math.Abs(column), message);

    /// <summary>
    /// Random programs with handlers, some of which exclude each other: no two functions that can be active at the same time share a byte,
    /// worked out here from the calls. Two can when one calls the other, directly or not, or when they are reached from two roots that may overlap.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Frames_that_can_be_active_together_never_overlap(int seed)
    {
        var random = new Random(seed);
        int handlers = random.Next(2, 6), count = random.Next(5, 13);
        // Functions call only those with a higher number.
        var calls = Enumerable.Range(0, count).Select(f => Enumerable.Range(f + 1, count - f - 1).Where(_ => random.Next(4) == 0).ToHashSet()).ToArray();
        var roots = Enumerable.Range(0, handlers + 1).Select(_ => Enumerable.Range(0, count).Where(_ => random.Next(4) == 0).ToHashSet()).ToArray();
        var excluded = new HashSet<(int, int)>();
        for (int a = 1; a <= handlers; a++)
            for (int b = a + 1; b <= handlers; b++)
                if (random.Next(3) > 0) excluded.Add((a, b));
        var sizes = Enumerable.Range(0, count).Select(_ => random.Next(2, 9)).ToArray();
        string Body(IEnumerable<int> called) => string.Join("; ", called.Select(c => $"f{c}(out)"));
        string Frame(int size) => $"var m: [u8; {size}]; for i in 0..{size} {{ m[i] = out }}; out = m[out & 1]; ";
        var source = new System.Text.StringBuilder("var out: u8\n");
        // In a random order, since the order of the declarations is the handlers' order.
        foreach (int f in Enumerable.Range(0, count).OrderBy(_ => random.Next())) source.AppendLine($"fn f{f}(a: u8) {{ {Frame(sizes[f])}{Body(calls[f])}; out += a }}");
        for (int h = 1; h <= handlers; h++)
        {
            var names = excluded.Where(e => e.Item1 == h && e.Item2 % 2 == 0 || e.Item2 == h && h % 2 == 1).Select(e => $"h{(e.Item1 == h ? e.Item2 : e.Item1)}").ToList();
            source.AppendLine($"interrupt fn h{h}() {(names.Count > 0 ? "excludes " + string.Join(", ", names) + " " : "")}{{ {Frame(3)}{Body(roots[h])} }}");
        }
        source.AppendLine($"fn main() {{ {Frame(4)}{Body(roots[0])} }}");
        var result = Run.Compile(source.ToString());

        // Each function's roots and the functions it reaches; a root is number count + its own.
        HashSet<int> Reach(IEnumerable<int> from)
        {
            var seen = new HashSet<int>();
            void Visit(int f) { if (seen.Add(f)) foreach (int c in calls[f]) Visit(c); }
            foreach (int f in from) Visit(f);
            return seen;
        }
        string Name(int n) => n < count ? $"f{n}" : n == count ? "main" : $"h{n - count}";
        var reach = Enumerable.Range(0, count + handlers + 1).Select(n => n < count ? Reach(calls[n]) : Reach(roots[n - count])).ToArray();
        var rootsOf = Enumerable.Range(0, count + handlers + 1).Select(n => Enumerable.Range(0, handlers + 1).Where(r => n == count + r || reach[count + r].Contains(n)).ToList()).ToArray();
        bool Together(int f, int g) => reach[f].Contains(g) || reach[g].Contains(f)
            || rootsOf[f].Any(r => rootsOf[g].Any(s => r != s && !excluded.Contains((Math.Min(r, s), Math.Max(r, s)))));
        // In one handler only one path of calls is active, so the same root alone does not make two functions active together.
        var frames = result.Variables.Values.Where(v => v.Function is not null).ToLookup(v => v.Function!);
        for (int f = 0; f < reach.Length; f++)
            for (int g = f + 1; g < reach.Length; g++)
                if (rootsOf[f].Count > 0 && rootsOf[g].Count > 0 && Together(f, g))
                    foreach (var x in frames[Name(f)])
                        foreach (var y in frames[Name(g)])
                            Assert.False(x.Address < y.Address + y.Size && y.Address < x.Address + x.Size, $"{x.Name} at ${x.Address:X4} and {y.Name} at ${y.Address:X4} overlap\n{source}");
    }

    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, int.TryParse(Environment.GetEnvironmentVariable("GROUSY_SEEDS"), out int n) ? n : 24)];
}
