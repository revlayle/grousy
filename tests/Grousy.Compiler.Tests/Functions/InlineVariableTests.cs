namespace Grousy.Compiler.Tests;

/// <summary>
/// An argument of an <c>inline fn</c> that nothing in it changes is used where it is, and an address plus a constant is a known address, in an
/// <c>inline fn</c> and outside (spec 6.2, V2 fixes 4).
/// </summary>
public class InlineVariableTests
{
    private const string Globals = """
        struct Spr { y: u8, tile: u8, attr: u8, x: u8 }
        struct Ship { y: u8, x: u8, rest: [u8; 14] }
        var bytes: [u8; 64]
        var words: [u16; 4]
        linear var list: [Spr; 8]
        var hero: Spr
        var out: u8
        var k: u8
        var m: u8
        var s: i8
        var t: bool
        var w: u16
        var z: u16
        var q: ptr u8
        volatile var port: u8
        fn touch() {
            k += 1
            out += 1
        }

        """;

    private static string Normal(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"(\.[a-z_]+)\d+", "$1");

    private static Run Go(string functions, string statements, string setup = "") =>
        Run.Program(Globals + functions + $"\nfn go() {{\n{statements}\n}}\nfn main() {{\n    q = addr(bytes)\n    {setup}\n    go()\n}}\n");

    [Trait("Shape", "nmos6502")]
    [Theory]
    // The variable itself, with no store and no memory.
    [InlineData("inline fn f(n: u8) { out = n + 1 }", "f(k)", "lda k|clc|adc #$01|sta out")]
    [InlineData("inline fn f(n: u16) { z = n + n }", "f(w)", "clc|lda w|adc w|sta z|lda w+1|adc w+1|sta z+1")]
    [InlineData("inline fn f(n: i8) { if n < 0 { out = 1 } }", "f(s)", "lda s|bpl f.endif|lda #$01|sta out")]
    [InlineData("inline fn f(up: bool) { if up { out = 1 } }", "f(t)", "lda t|beq f.endif|lda #$01|sta out")]
    [InlineData("inline fn f(p: ptr u8, i: u8) { p[i] = i }", "f(q, k)", "ldy k|tya|sta (q),y")]
    [InlineData("inline fn f(n: u8) keeps X { bytes[n] = 1 }", "for i in 0..8 using X { f(i) }", "ldx #$00|lda #$01|sta bytes,x|inx|cpx #$08|bne go.for")]
    [InlineData("inline fn g(n: u8) { out = n }\ninline fn f(n: u8) { g(n) }", "f(k)", "lda k|sta out")]
    [InlineData("inline fn f(n: u8) { out = n }", "f(hero.x)", "lda hero+3|sta out")]
    // Another field of the same struct changes: not the argument.
    [InlineData("inline fn f(n: u8) {\n hero.y = 1\n out = n\n }", "f(hero.x)", "lda #$01|sta hero|lda hero+3|sta out")]
    // An expression is copied.
    [InlineData("inline fn f(n: u8) {\n out = n\n m = n\n }", "f(k + 1)", "lda k|clc|adc #$01|sta out|sta m")]
    // An address plus a constant.
    [InlineData("inline fn f(p: ptr u8, i: u8) { (p + 32)[i] = 7 }", "f(addr(bytes), k)", "lda #$07|ldx k|sta bytes+32,x")]
    [InlineData("inline fn f(p: ptr u8) { (p + 32)[1] = 7 }", "f(addr(bytes) + 4)", "lda #$07|sta bytes+37")]
    [InlineData("inline fn g(p: ptr u8, i: u8) { p[i] = 7 }\ninline fn f(p: ptr u8, i: u8) { g(p + 32, i) }", "f(addr(bytes), k)", "lda #$07|ldx k|sta bytes+32,x")]
    [InlineData("", "addr(bytes)[k] = 7", "lda #$07|ldx k|sta bytes,x")]
    [InlineData("", "(addr(bytes) + 32)[k] = 7", "lda #$07|ldx k|sta bytes+32,x")]
    [InlineData("", "out = (addr(bytes) + 32)[3]", "lda bytes+35|sta out")]
    [InlineData("", "out = (addr(w) as ptr u8)[1]", "lda w+1|sta out")]
    [InlineData("inline fn f(p: ptr Spr) { p.x = 7 }", "f(addr(list[2]))", "lda #$07|sta list+11")]
    public void The_shape(string functions, string statements, string code)
    {
        var r = Run.Compile(Globals + functions + $"\nfn go() {{\n    {statements}\n}}\nfn main() {{ go() }}\n");
        Assert.Equal(Normal(code + "|rts"), Normal(Listing.Code(r, "go")));
        Assert.DoesNotContain(r.Variables.Keys, v => v.Contains("f.") && !v.EndsWith("go.f.n") || v.Contains("g.p"));
    }

    /// <summary>Something in the body changes the variable while the parameter is read: the value is that of the call.</summary>
    [Theory]
    [InlineData("k += 1", "")]                                            // by name
    [InlineData("k = m", "")]
    [InlineData("q[60] = 9", "q = addr(k) - 60")]                         // through a pointer
    [InlineData("touch()", "")]                                           // in a function it calls
    [InlineData("deep()", "")]                                            // and that one calls
    [InlineData("poke()", "q = addr(k)")]                                 // in a function, through a pointer
    [InlineData("asm {\n inc k\n }", "")]                                 // in assembly
    [InlineData("asm {\n ldy #0\n lda #9\n sta (q),y\n }", "q = addr(k)")]
    [InlineData("again()", "")]                                           // in an inline fn
    [InlineData("for i in 0..3 { k += i }", "")]
    [InlineData("match m {\n 0 => { k = 77 }\n _ => { }\n }", "")]
    public void The_value_is_that_of_the_call(string change, string setup)
    {
        const string more = "fn deep() { touch() }\nfn poke() { q[0] = 9 }\ninline fn again() { k += 3 }\n";
        var r = Go(more + $"inline fn f(n: u8) {{\n {change}\n out = n\n }}", "    f(k)", "k = 42\n    " + setup);
        Assert.Equal(42, r.U8("out"));
        Assert.NotEqual(42, r.U8("k"));
    }

    [Theory]
    [InlineData("n: u16", "w", "w.lo += 1", "w")]                          // a byte of it
    [InlineData("n: u16", "w", "w.hi = 1", "w")]
    [InlineData("n: u16", "w", "words[0] = 5\n w = words[0]", "w")]
    [InlineData("n: u16", "hero_y()", "w += 1", "w")]
    public void A_word_has_the_value_of_the_call(string parameter, string argument, string change, string changed)
    {
        var r = Go($"inline fn hero_y() -> u16 {{ return w }}\ninline fn f({parameter}) {{\n {change}\n z = n\n }}", $"    f({argument})", "w = $1234");
        Assert.Equal(0x1234, r.U16("z"));
        Assert.NotEqual(0x1234, r.U16(changed));
    }

    /// <summary>A field of a struct that the body writes whole, through a pointer or by its own name.</summary>
    [Theory]
    [InlineData("hero.x = 9")]
    [InlineData("(addr(hero) as ptr u8)[3] = 9")]
    [InlineData("p.x = 9")]
    public void A_field_has_the_value_of_the_call(string change)
    {
        var r = Go($"inline fn f(n: u8, p: ptr Spr) {{\n {change}\n out = n\n }}", "    f(hero.x, addr(hero))", "hero.x = 42");
        Assert.Equal((42, 9), (r.U8("out"), r.U8("hero", 3)));
    }

    /// <summary>A volatile argument is read once, whatever the body does with the parameter.</summary>
    [Theory]
    [InlineData("out = n + n", 1)]
    [InlineData("out = 1", 1)]
    public void A_volatile_argument_is_read_once(string body, int reads)
    {
        var r = Run.Program(Globals + $"inline fn f(n: u8) {{ {body} }}\nfn main() {{ f(port) }}\n", watch: p => [p.Symbols["port"]]);
        Assert.Equal(reads, r.Log!.Reads(r.Address("port")));
    }

    /// <summary>A pointer the body reads through is the variable only where that can be used in zero page as it is.</summary>
    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_pointer_field_is_copied_once()
    {
        var r = Run.Compile("struct Box { p: ptr u8 }\nvar box: Box\nvar out: u8\ninline fn f(p: ptr u8) {\n out = p[0]\n out += p[1]\n }\nfn go() { f(box.p) }\nfn main() { go() }\n");
        Assert.Equal("lda box|sta f.p|lda box+1|sta f.p+1|ldy #$00|lda (f.p),y|sta out|iny|clc|adc (f.p),y|sta out|rts", Listing.Code(r, "go").Replace("go.f.p", "f.p"));
    }

    /// <summary>The uses of a pointer parameter count for the variable behind it (spec 8.2): it gets the one free byte of zero page.</summary>
    [Trait("Platform", "c64")]
    [Theory]
    [InlineData("inline fn f(p: ptr u8) { for i in 0..9 { p[0] += i } }", "f(addr(b))")]
    [InlineData("inline fn f(n: u8) { for i in 0..9 { c ^= n } }", "f(b)")]
    public void Uses_through_a_parameter_count_for_zero_page(string function, string call)
    {
        var r = Run.Compile($"var a: u8\nvar b: u8\nvolatile var c: u8 @ $C000\n{function}\nfn main() {{\n    a = c\n    c = a\n    a = c\n    c = a\n    a += 3\n    {call}\n}}\n",
            build: """{ "memory": { "zeropage": [ "$FB..=$FB" ] } }""");
        Assert.Equal(0xFB, r.Symbols["b"]);
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 24)];

    /// <summary>
    /// Random helpers given variables: globals, fields, locals and loop counters that the body, the functions it calls and its pointers may
    /// change. The copies do what the calls of the same function do, all variables compared.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void A_copy_does_what_a_call_does(int seed)
    {
        var random = new Random(seed);
        string Pick(params string[] of) => of[random.Next(of.Length)];
        string Byte() => Pick("n", "n", "o", "o", "k", "m", "ship.x", "p[0]", "p[2]", "(p + 3)[n & 7]", "bytes[o & 63]", "v.lo", "v.hi", "(b as u8)", "7", "(n + o)", "(n ^ 5)", "(o - k)", "(e as u8)");
        string Condition() => Pick("b", "!b", "n == o", "n < o", "o >= k", "v > w", "e < 0", "e > s", "n != 0", "p[1] == n");
        string Statement(int depth) => random.Next(depth > 1 ? 9 : 13) switch
        {
            0 or 1 => $"out {Pick("=", "+=", "^=")} {Byte()}",
            2 => $"{Pick("k", "m", "ship.x", "ship.y", "w.lo")} {Pick("=", "+=")} {Byte()}",
            3 => $"p[{Pick("0", "1", "n & 7", "o & 7")}] {Pick("=", "+=")} {Byte()}",
            4 => $"w {Pick("=", "+=", "^=")} {Pick("v", "v + 1", "n as u16")}",
            5 => $"bytes[{Pick("n", "o", "k")} & 63] = {Byte()}",
            6 => Pick("touch()", "inner(n)", "inner(o)", "inner(k)", "poke(p)", "far()"),
            7 => Pick("s = e", "s += 1", "t = b", "t = n < o"),
            8 => $"var l{depth}{random.Next(1000000)}: u8 = {Byte()}\nout += {Byte()}",
            9 => $"for i{depth} in 0..{Pick("4", "n & 3", "o & 7")} {{\nout += i{depth}\n{Block(depth + 1)}}}",
            _ => $"if {Condition()} {{\n{Block(depth + 1)}}} else {{\n{Block(depth + 1)}}}",
        } + "\n";
        string Block(int depth) => string.Concat(Enumerable.Range(0, random.Next(1, 4)).Select(_ => Statement(depth)));
        string body = Block(0) + Block(0) + Block(0);
        string Call() => $"f({Pick("k", "m", "a", "ship.x", "ship.y", "i", "out")}, {Pick("k", "m", "a", "i", "w.lo", "3")}, {Pick("w", "z", "l")}, {Pick("s", "d")}, {Pick("t", "u")}, {Pick("q", "r", "addr(bytes) + 8", "addr(ship) as ptr u8", "addr(ship) as ptr u8")})\n";
        string calls = string.Concat(Enumerable.Range(0, 5).Select(_ => Call()));
        string Result(string kind)
        {
            var r = Run.Program(Globals + $$"""
                var ship: Ship
                inline fn inner(n: u8) {
                    m += n
                    out ^= n
                }
                fn far() { touch() }
                fn poke(p: ptr u8) { p[1] += 3 }
                {{kind}}fn f(n: u8, o: u8, v: u16, e: i8, b: bool, p: ptr u8) {
                {{body}}
                }
                fn go(a: u8, l: u16, d: i8, u: bool, r: ptr u8) {
                    for i in 0..3 {
                {{calls}}
                    }
                }
                fn main() {
                    q = addr(bytes)
                    for i in 0..64 { bytes[i] = i ^ $35 }
                    k = 200
                    m = 9
                    w = $1234
                    z = $80FF
                    s = -7
                    ship.x = 3
                    go(77, $4321, 5, true, addr(bytes) + 20)
                }
                """, maxCycles: 30_000_000);
            return string.Join(" ", new[] { ("bytes", 64), ("ship", 16), ("out", 1), ("k", 1), ("m", 1), ("s", 1), ("t", 1), ("w", 2), ("z", 2) }.Select(v => v.Item1 + " " + Convert.ToHexString(r.Ram.Bytes, r.Address(v.Item1), v.Item2)));
        }
        string called = Result(""), copied = Result("inline ");
        Assert.True(called == copied, $"called: {called}\ncopied: {copied}\n{body}\n{calls}");
    }
}
