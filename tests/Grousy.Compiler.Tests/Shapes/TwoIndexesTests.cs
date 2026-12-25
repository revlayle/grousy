namespace Grousy.Compiler.Tests;

/// <summary>Two indexes in memory, used in turn by several statements, are kept in X and Y (spec 11, Game fixes 1).</summary>
public class TwoIndexesTests
{
    private const string Declarations = """
        struct Thing { x: u8, y: u8, w: u16 }
        var lx: [u8; 8]
        var ly: [u8; 8]
        var vx: [u8; 8]
        var vy: [u8; 8]
        var t: [u16; 8]
        var q: [u16; 8]
        var o: [Thing; 8]
        var p: ptr u8 @ zp = addr(vy)
        var e: u8
        var v: u8
        var n: u8
        var m: u8
        struct Two { a: u8, b: u8 }
        var two: Two
        volatile var h: u8
        fn f() { n = 1 }

        """;

    private static CompileResult Go(string body) => Run.Compile(Declarations + $$"""
        fn go() { {{body}} }
        fn main() { go() }
        """);

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("lx[e] = vx[v]; ly[e] = vy[v]", "ldx v|lda vx,x|ldy e|sta lx,y|lda vy,x|sta ly,y|rts")]
    [InlineData("lx[e] = vx[v]; ly[e] = vy[v]; n = 1; lx[e] = vy[v]", "ldx v|lda vx,x|ldy e|sta lx,y|lda vy,x|sta ly,y|lda #$01|sta n|lda vy,x|sta lx,y|rts")]
    [InlineData("o[e].x = vx[v]; o[e].y = vy[v]", "ldx v|lda vx,x|ldy e|sta o,y|lda vy,x|sta o+8,y|rts")]
    [InlineData("t[e] = q[v]; lx[e] = vx[v]", "ldx v|lda q,x|ldy e|sta t,y|lda q+8,x|sta t+8,y|lda vx,x|sta lx,y|rts")]
    [InlineData("lx[two.a] = vx[two.b]; ly[two.a] = vy[two.b]", "ldx two+1|lda vx,x|ldy two|sta lx,y|lda vy,x|sta ly,y|rts")]
    [InlineData("lx[e] = 1; vx[v] = 2; ly[e] = 3; vy[v] = 4", "lda #$01|ldx e|sta lx,x|lda #$02|ldy v|sta vx,y|lda #$03|sta ly,x|lda #$04|sta vy,y|rts")]
    // The index that inc or dec steps is the one in X.
    [InlineData("lx[e] = vx[v]; ly[e] += 1; vy[v] = 0", "ldy v|lda vx,y|ldx e|sta lx,x|inc ly,x|lda #$00|sta vy,y|rts")]
    [InlineData("lx[e] = vx[v]; t[e] -= 256; vy[v] = 0", "ldy v|lda vx,y|ldx e|sta lx,x|dec t+8,x|lda #$00|sta vy,y|rts")]
    // Something between them needs a register, or changes an index: each load is where it was.
    [InlineData("lx[e] = vx[v]; f(); ly[e] = vy[v]", "ldx v|lda vx,x|ldx e|sta lx,x|jsr f|ldx v|lda vy,x|ldx e|sta ly,x|rts")]
    [InlineData("lx[e] = vx[v]; v = 2; ly[e] = vy[v]", "ldx v|lda vx,x|ldx e|sta lx,x|lda #$02|sta v|tax|lda vy,x|ldx e|sta ly,x|rts")]
    public void The_shape(string body, string code) => Assert.Equal(code, Listing.Code(Go(body), "go"));

    /// <summary>The gap that asked for it: four copies between two sets of tables cost one load of each index.</summary>
    [Fact]
    public void Each_index_is_loaded_once()
    {
        foreach (string body in new[]
        {
            "lx[e] = vx[v]; ly[e] = vy[v]; o[e].x = vx[v]; o[e].y = vy[v]",
            "lx[e] = vx[v] + vy[v]; if lx[e] > vx[v] { ly[e] = vy[v] } else { ly[e] = 0; vy[v] = 1 }; n = vx[v]; m = lx[e]",
            "lx[e] += vx[v]; ly[e] -= vy[v]; lx[e] ^= ly[e]; t[e] += vx[v] as u16",
            "var d = vx[v]; lx[e] = d; d = vy[v] + 3; ly[e] = d",
        })
        {
            var code = Listing.Instructions(Go(body), "go");
            Assert.Equal((body, 1, 1), (body, code.Count(i => i is "ldx e" or "ldy e"), code.Count(i => i is "ldx v" or "ldy v")));
        }
    }

    /// <summary>A handler takes Y only where that saves more than saving Y costs, and never when its <c>saves</c> leaves Y out (spec 6.3).</summary>
    [Fact]
    public void A_handler_takes_Y_only_where_it_pays()
    {
        const string two = "lx[e] = vx[v]; ly[e] = vy[v]", four = two + "; o[e].x = vx[v]; o[e].y = vy[v]", speed = "t[e] += vx[v] as i8 as u16";
        bool TakesY(string header, string body) => Listing.Instructions(Run.Compile(Declarations + $"interrupt fn irq() {header} {{ {body} }}\nfn main() {{ }}"), "irq").Any(i => i is "ldy v" or "ldy e");
        Assert.False(TakesY("", two));
        Assert.True(TakesY("", four));
        Assert.True(TakesY("saves A, X, Y", four));
        Assert.False(TakesY("saves A, X", four));
        Assert.True(TakesY("", speed));
        Assert.False(TakesY("saves A, X", speed));
    }

    /// <summary>A volatile index is read as often as the source reads it.</summary>
    [Fact]
    public void A_volatile_index_is_read_each_time()
    {
        var code = Listing.Instructions(Go("lx[h] = vx[v]; ly[h] = vy[v]"), "go");
        Assert.Equal(2, code.Count(i => i is "ldx h" or "ldy h"));
    }

    [Fact]
    public void A_loop_that_holds_its_counter_in_a_register_is_as_before()
    {
        var r = Go("for i in 0..4 using X { lx[i] = vx[v]; ly[i] = vy[v] }");
        Assert.DoesNotContain("ldx v", Listing.Instructions(r, "go"));
    }

    /// <summary>In a loop, a counter that is no index stays in memory where the two indexes save more; with fewer turns it has its register.</summary>
    [Fact]
    public void A_loop_leaves_its_counter_in_memory_for_two_indexes()
    {
        const string more = "lx[e] = vx[v]; ly[e] = vy[v]; o[e].x = vx[v]; o[e].y = vy[v]; e += 1; v += 1";
        var code = Listing.Instructions(Go($"for _ in 0..3 {{ {more} }}"), "go");
        Assert.Equal((1, 1), (code.Count(i => i is "ldx e" or "ldy e"), code.Count(i => i is "ldx v" or "ldy v")));
        code = Listing.Instructions(Go($"for i in 0..3 {{ {more}; m = i }}"), "go");
        Assert.Contains("inc go.i", code);
        Assert.DoesNotContain("inc go.i", Listing.Instructions(Go("for i in 0..3 { lx[e] = vx[v]; m = i }"), "go"));
        // The counter is one of the indexes.
        Assert.DoesNotContain("inc go.i", Listing.Instructions(Go("for i in 0..3 { lx[i] = vx[v]; ly[i] = vy[v]; o[i].x = vx[v]; o[i].y = vy[v] }"), "go"));
        var r = Run.Program($$"""
            struct Thing { x: u8, y: u8 }
            var lx: [u8; 8]
            var ly: [u8; 8]
            var vx: [u8; 8] = [1, 2, 3, 4, 5, 6, 7, 8]
            var vy: [u8; 8] = [11, 12, 13, 14, 15, 16, 17, 18]
            var o: [Thing; 8]
            var e: u8 = 4
            var v: u8 = 1
            var m: u8
            fn main() { for i in 0..3 { {{more}}; m += i } }
            """);
        Assert.Equal((2, 3, 4, 12, 13, 14), (r.U8("lx", 4), r.U8("lx", 5), r.U8("lx", 6), r.U8("ly", 4), r.U8("ly", 5), r.U8("ly", 6)));
        Assert.Equal((0, 0, 7, 4, 3), (r.U8("lx", 3), r.U8("lx", 7), r.U8("e"), r.U8("v"), r.U8("m")));
    }

    /// <summary>The counter has its register where most passes may not do the copies: they are in an <c>if</c>, or after a <c>continue</c>.</summary>
    [Theory]
    [InlineData("for i in 0..200 { if m == i { lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0 } }")]
    [InlineData("for _ in 0..200 { if n == 1 { lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0; m += 1 } }")]
    [InlineData("for i in 0..200 { if m == i { lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0 } else if n == i { ly[e] = vx[v]; lx[e] = vy[v]; vx[v] = 1 } }")]
    [InlineData("for i in 0..200 { if m != i { continue }; lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0; ly[e] = 1 }")]
    [InlineData("for i in 0..200 { if m != i { n = 2; continue }; lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0; ly[e] = 1 }")]
    [InlineData("for i in 0..200 { if m == i && lx[e] == vx[v] && ly[e] == vy[v] && lx[e] == vy[v] { n = 1 } }")]
    // What the counter is read for costs more than the indexes save.
    [InlineData("for i in 0..8 { lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0; m = i }")]
    public void A_counter_keeps_its_register_for_copies_that_not_every_pass_does(string loop)
    {
        var code = Listing.Instructions(Go(loop), "go");
        Assert.DoesNotContain(code, i => i.StartsWith("inc go.") || i.StartsWith("dec go."));
    }

    /// <summary>The copies outside an <c>if</c> count, with one beside them, and so do those before a <c>continue</c> or after a <c>break</c>.</summary>
    [Theory]
    [InlineData("if m == i { n = 1 }; lx[e] = vx[v]; ly[e] = vy[v]; o[e].x = vx[v]; o[e].y = vy[v]; lx[e] = 0")]
    [InlineData("lx[e] = vx[v]; ly[e] = vy[v]; o[e].x = vx[v]; o[e].y = vy[v]; if m == 9 { continue }; n = 1")]
    [InlineData("if m == 9 { break }; lx[e] = vx[v]; ly[e] = vy[v]; o[e].x = vx[v]; o[e].y = vy[v]")]
    public void Copies_that_every_pass_does_still_count(string body) =>
        Assert.Contains("inc go.i", Listing.Instructions(Go($"for i in 0..100 {{ {body} }}"), "go"));

    /// <summary>In a handler, the counter goes to memory only where the two indexes then get X and Y.</summary>
    [Fact]
    public void A_handler_leaves_its_counter_in_memory_only_where_it_takes_Y()
    {
        List<string> Code(string body) => [.. Listing.Instructions(Run.Compile(Declarations + $"interrupt fn irq() {{ {body} }}\nfn main() {{ }}"), "irq")];
        const string loop = "for i in 0..100 { lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0; ly[e] = 1 }";
        Assert.DoesNotContain("inc irq.i", Code(loop));
        var code = Code("f(); " + loop);
        Assert.Contains("inc irq.i", code);
        Assert.Equal((1, 1), (code.Count(i => i is "ldx e" or "ldy e"), code.Count(i => i is "ldx v" or "ldy v")));
    }

    /// <summary>A handler that saves Y in any case, for a call or because its <c>saves</c> lists it, takes Y as other functions do.</summary>
    [Fact]
    public void A_handler_that_saves_Y_anyway_takes_it()
    {
        const string three = "lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0; ly[e] = m";
        (int, int) Loads(string header, string body)
        {
            var code = Listing.Instructions(Run.Compile(Declarations + $"inline fn copied() {{ f() }}\ninline fn plain() {{ n = 2 }}\ninterrupt fn irq() {header} {{ {body} }}\nfn main() {{ }}"), "irq");
            return (code.Count(i => i is "ldx e" or "ldy e"), code.Count(i => i is "ldx v" or "ldy v"));
        }
        Assert.Equal((1, 1), Loads("", "f(); " + three));
        Assert.Equal((1, 1), Loads("", "copied(); " + three));
        Assert.Equal((1, 1), Loads("", "asm { jsr f }; " + three));
        Assert.Equal((1, 1), Loads("saves A, X, Y", three));
        Assert.Equal((3, 3), Loads("", three));
        Assert.Equal((3, 3), Loads("", "plain(); " + three));
        Assert.Equal((3, 3), Loads("saves A, X", "f(); " + three));
    }

    /// <summary>
    /// Random loops with copies in and out of ifs, continues and reads of the counter: none takes more cycles than with its counter
    /// held in X by <c>using X</c>, apart from the few that starting the counter takes.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void A_loop_is_no_slower_than_with_its_counter_in_X(int seed)
    {
        var random = new Random(seed);
        string Pick(params string[] of) => of[random.Next(of.Length)];
        string Index() => Pick("e", "v");
        string Place() => Pick("lx", "ly", "vx", "vy") + $"[{Index()}]";
        string Statement(int depth) => random.Next(depth > 1 ? 8 : 12) switch
        {
            < 6 => $"{Place()} = {Pick(Place(), Place(), Place(), random.Next(256).ToString())}",
            6 => $"{Place()} += {Place()}",
            7 => Pick("m = i", "m ^= i", "m += 1", $"{Place()} = i"),
            8 or 9 => $"if {Pick("n == i", "i < 3", "m == 7", $"{Place()} == {Place()}")} {{ {Statement(depth + 1)}; {Statement(depth + 1)}; {Statement(depth + 1)} }}",
            10 => $"if {Pick("n == i", "i > 5", "m > 7")} {{ {Statement(depth + 1)}; {Statement(depth + 1)} }} else {{ {Statement(depth + 1)}; {Statement(depth + 1)} }}",
            _ => $"if {Pick("n != i", "i > 5", "m > 7")} {{ continue }}",
        };
        string body = string.Join("; ", Enumerable.Range(0, random.Next(1, 7)).Select(_ => Statement(0)));
        long Cycles(string held) => Run.Program(Declarations.Replace("var p: ptr u8 @ zp = addr(vy)", "") + $$"""
            fn go() { for i in 0..200{{held}} { {{body}} } }
            fn main() { e = 3; v = 5; n = 77; go() }
            """).Cpu.Cycles;
        long free = Cycles(""), inX = Cycles(" using X");
        Assert.True(free <= inX + 8, $"{free} cycles, {inX} with 'using X': {body}");
    }

    /// <summary>
    /// Random statements over two or three indexes, with ifs, steps, stores to an index and calls: the harness runs each program
    /// a second time without the optimizer, which does not choose registers, and compares every variable.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_programs_do_what_plain_code_does(int seed)
    {
        var random = new Random(seed);
        string Pick(params string[] of) => of[random.Next(of.Length)];
        string Index() => Pick("e", "v", "e", "v", "e", "v", "n", "two.a", "2");
        string Byte() => Pick($"lx[{Index()}]", $"ly[{Index()}]", $"vx[{Index()}]", $"vy[{Index()}]", $"o[{Index()}].x", $"o[{Index()}].w.hi", $"t[{Index()}].lo", $"{random.Next(256)}", "m");
        string Word() => Pick($"t[{Index()}]", $"q[{Index()}]", $"o[{Index()}].w", $"({Byte()} as u16)", $"((vx[{Index()}] as i8) as u16)", $"{random.Next(65536)}");
        string Place() => Pick("lx", "ly", "vx", "vy") + $"[{Index()}]";
        string WordPlace() => Pick($"t[{Index()}]", $"q[{Index()}]", $"o[{Index()}].w");
        string Statement(int depth) => random.Next(depth > 1 ? 8 : 11) switch
        {
            0 or 1 => $"{Place()} = {Byte()}",
            2 => $"{Place()} {Pick("+=", "-=", "^=")} {Byte()}",
            3 => $"{Place()} {Pick("+=", "-=")} 1",
            4 => $"{WordPlace()} = {Word()}",
            5 => $"{WordPlace()} {Pick("+=", "-=")} {Pick("256", Word(), "1")}",
            6 => $"{WordPlace()}.hi {Pick("+=", "-=")} 1",
            7 => Pick("m = m + 1", $"m ^= {Byte()}"),
            8 => $"if {Byte()} {Pick("<", "==", ">=")} {Byte()} {{ {Statement(depth + 1)} }}",
            9 => $"if {Byte()} != m {{ {Statement(depth + 1)} }} else {{ {Statement(depth + 1)}; {Statement(depth + 1)} }}",
            _ => Pick("e = (e + 1) & 7", "v = lx[e] & 7", "f()", "two.a = vy[v] & 7", "m = two.b"),
        };
        string body = string.Join("\n    ", Enumerable.Range(0, 14).Select(_ => Statement(0)));
        // The comparison with plain code leaves out programs that take an address.
        Run.Program(Declarations.Replace("var p: ptr u8 @ zp = addr(vy)\n", "").Replace("var p: ptr u8 @ zp = addr(vy)\r\n", "") + $$"""
            fn go() {
                {{(seed % 3 == 0 ? $"for z in 0..3 {{\n    {body}\n    m += z\n    }}" : body)}}
            }
            fn main() {
                for i in 0..8 {
                    lx[i] = i * {{random.Next(1, 20) * 2 + 1}} & 255
                    ly[i] = lx[i] ^ $5A
                    vx[i] = ly[i] + 77
                    vy[i] = vx[i] ^ i
                    t[i] = (vx[i] as u16) << 5
                    q[i] = t[i] ^ $A5C3
                }
                for i in 0..5 {
                    e = i
                    v = {{random.Next(8)}} ^ i
                    n = {{random.Next(8)}}
                    two.a = 7 - i
                    go()
                }
            }
            """.Replace("i * ", "i ^ ").Replace(" & 255", ""));
    }

    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, int.TryParse(Environment.GetEnvironmentVariable("GROUSY_SEEDS"), out int n) ? n : 24)];
}
