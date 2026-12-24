namespace Grousy.Compiler.Tests;

/// <summary><c>x += y</c> then <c>if x &lt; y</c> is the add's carry, and with <c>z += w</c> one chain (spec 11, V2 fixes 1).</summary>
public class CarryTestTests
{
    private static readonly uint[] Longs = [0, 1, 0xFFFF, 0x10000, 0x1FFFF, 0x7FFFFFFF, 0x80000000, 0xFFFF0000, 0xFFFFFFFF, 0x89ABCDEF];

    [Theory]
    [InlineData("lo < add_lo", "hi += 1", "hi += add_hi")]
    [InlineData("add_lo > lo", "hi += 1", "hi += add_hi")]
    public void A_32_bit_add_in_two_halves(string condition, string carry, string high)
    {
        string calls = string.Concat(Longs.SelectMany((a, i) => Longs.Select((b, j) =>
            $"    lo = {a & 0xFFFF}\n    hi = {a >> 16}\n    add_lo = {b & 0xFFFF}\n    add_hi = {b >> 16}\n    go()\n    los[{i * Longs.Length + j}] = lo\n    his[{i * Longs.Length + j}] = hi\n")));
        int n = Longs.Length * Longs.Length;
        var r = Run.Program($$"""
            var lo: u16
            var hi: u16
            var add_lo: u16
            var add_hi: u16
            var los: [u16; {{n}}]
            var his: [u16; {{n}}]
            fn go() {
                lo += add_lo
                if {{condition}} { {{carry}} }
                {{high}}
            }
            fn main() {
            {{calls}}}
            """);
        for (int i = 0; i < Longs.Length; i++)
            for (int j = 0; j < Longs.Length; j++)
                Assert.Equal(unchecked(Longs[i] + Longs[j]), (uint)(r.U16At("his", i * Longs.Length + j, n) << 16 | r.U16At("los", i * Longs.Length + j, n)));
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_chain_is_one_clc_and_four_adds()
    {
        var r = Run.Program("""
            var lo: u16 = 65000
            var hi: u16 = 1
            var add_lo: u16 = 1000
            var add_hi: u16 = 2
            fn go() {
                lo += add_lo
                if lo < add_lo { hi += 1 }
                hi += add_hi
            }
            fn main() { go() }
            """);
        Assert.Equal("clc|lda lo|adc add_lo|sta lo|lda lo+1|adc add_lo+1|sta lo+1|lda hi|adc add_hi|sta hi|lda hi+1|adc add_hi+1|sta hi+1|rts", Listing.Code(r, "go"));
        Assert.Equal((464, 4), (r.U16("lo"), r.U16("hi")));
    }

    [Fact]
    public void Every_pair_of_bytes()
    {
        // A count of the carries and a checksum of the sums, for each x; with an else, and into a word.
        var r = Run.Program("""
            var carries: [u8; 256]
            var elses: [u8; 256]
            var x: u8
            var y: u8
            var total: u16
            fn main() {
                for i in 0..=255 {
                    var n: u8 = 0
                    for j in 0..=255 {
                        x = i
                        y = j
                        x += y
                        if x < y { n += 1 } else { elses[i] += 1 }
                        x = i
                        x += y
                        if y > x { total += 256 }
                    }
                    carries[i] = n
                }
            }
            """, maxCycles: 20_000_000);
        for (int x = 0; x < 256; x++)
            Assert.Equal((x, x & 0xFF, (256 - x) & 0xFF), (x, r.U8("carries", x), r.U8("elses", x)));
        Assert.Equal((Enumerable.Range(0, 256).Sum() * 256) & 0xFFFF, r.U16("total"));
    }

    [Theory]
    [InlineData("x += x\n    if x < x { n = 1 }", 200 + 200, 0)]                    // the same variable: never true
    [InlineData("x += y\n    if x <= y { n = 1 }", 200 + 100, 1)]
    [InlineData("x += y\n    if y < x { n = 1 }", 200 + 100, 0)]
    [InlineData("x += y\n    n = 2\n    if x < y { n = 1 }", 200 + 100, 1)]
    [InlineData("x += y\n    if x < y { x += 1 }\n    x += y", 200 + 100 + 1 + 100, 0)]   // z is x
    [InlineData("x += y\n    if x < y { n += 1 }\n    n += n", 200 + 100, 2)]        // w reads z: 1 + 1, no chain
    [InlineData("x += y\n    if x < y { n += 1 }\n    n += x", 200 + 100, 45)]       // w is the sum
    [InlineData("x += y\n    if x < y { y += 1 }\n    y += n", 200 + 100, 0)]
    [InlineData("x += y\n    if x < y { n += 2 }\n    n += y", 200 + 100, 102)]
    public void Forms_like_it(string body, int x, int n)
    {
        foreach (int scale in new[] { 1, 256 })
        {
            string type = scale == 1 ? "u8" : "u16";
            if (scale == 256 && (body.Contains("+= 2") || body.Contains("n += x"))) continue;
            var r = Run.Program($"var x: {type} = {200 * scale}\nvar y: {type} = {100 * scale}\nvar n: {type}\nfn go() {{\n    {body}\n}}\nfn main() {{ go() }}\n");
            int extra = body.Contains("x += 1") ? (scale == 1 ? 401 : 400 * 256 + 1) : x * scale;
            Assert.Equal(extra & (scale == 1 ? 0xFF : 0xFFFF), scale == 1 ? r.U8("x") : r.U16("x"));
            Assert.Equal(n, scale == 1 ? r.U8("n") : r.U16("n"));
        }
    }

    [Fact]
    public void A_function_that_keeps_x_and_a_loop_counter_as_the_addend()
    {
        var r = Run.Program("""
            var x: u8
            var n: u8
            fn step(y: u8) keeps X {
                x += y
                if x < y { n += 1 }
            }
            fn main() {
                for i in 0..100 using X { step(9) }
                for i in 0..100 using X {
                    x += i
                    if x < i { n += 1 }
                }
            }
            """);
        int x = 0, n = 0;
        for (int i = 0; i < 100; i++) { x += 9; if (x > 255) { x -= 256; n++; } }
        for (int i = 0; i < 100; i++) { x += i; if (x > 255) { x -= 256; n++; } }
        Assert.Equal((x, n), (r.U8("x"), r.U8("n")));
    }

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("lo += K[i]\n    if lo < K[i] { hi += 1 }\n    hi += H[i]",
        "clc|lda lo|ldx i|adc K,x|sta lo|lda lo+1|adc K+4,x|sta lo+1|lda hi|adc H,x|sta hi|lda hi+1|adc H+4,x|sta hi+1")]
    [InlineData("n[0] += m[0]\n    if n[0] < m[0] { n[1] += 1 }\n    n[1] += m[1]",
        "clc|lda n|adc m|sta n|lda n+2|adc m+2|sta n+2|lda n+1|adc m+1|sta n+1|lda n+3|adc m+3|sta n+3")]
    [InlineData("n[0] += n[1]\n    if n[1] > n[0] { b += 1 }", "clc|lda n|adc n+1|sta n|lda n+2|adc n+3|sta n+2|bcc go.endif0|inc b")]
    [InlineData("s.lo += t.lo\n    if s.lo < t.lo { s.hi += 1 }\n    s.hi += t.hi",
        "clc|lda s|adc t|sta s|lda s+1|adc t+1|sta s+1|lda s+2|adc t+2|sta s+2|lda s+3|adc t+3|sta s+3")]
    [InlineData("bytes[i] += b\n    if bytes[i] < b { bytes[j] += 1 }\n    bytes[j] += 3",
        "clc|ldx i|lda bytes,x|adc b|sta bytes,x|ldx j|lda bytes,x|adc #$03|sta bytes,x")]
    [InlineData("list[i].f += b\n    if list[i].f < b { j = 9 }", "clc|ldx i|lda list,x|adc b|sta list,x|bcc go.endif0|lda #$09|sta j")]
    public void Elements_and_fields(string body, string code)
    {
        // V2 fixes 2: a table of constants and an array of words are the usual places of 32-bit numbers.
        var r = Run.Compile($$"""
            struct Long { lo: u16, hi: u16 }
            struct Two { f: u8, g: u8 }
            data K: [u16; 4] = [1, 2, 3, 4]
            data H: [u16; 4] = [1, 2, 3, 4]
            var lo: u16
            var hi: u16
            var n: [u16; 2]
            var m: [u16; 2]
            var s: Long
            var t: Long
            var bytes: [u8; 4]
            var list: [Two; 4]
            var i: u8
            var j: u8
            var b: u8
            fn go() {
                {{body}}
            }
            fn main() { go() }
            """);
        Assert.Equal(code + "|rts", Listing.Code(r, "go"));
    }

    [Fact]
    public void Elements_give_32_bit_sums()
    {
        var expected = new uint[Longs.Length];
        for (int i = 0; i < Longs.Length; i++) expected[i] = unchecked(0xFFFE8001u + Longs[i] + Longs[Longs.Length - 1 - i]);
        var r = Run.Program($$"""
            data KL: [u16; 10] = [{{string.Join(", ", Longs.Select(v => v & 0xFFFF))}}]
            data KH: [u16; 10] = [{{string.Join(", ", Longs.Select(v => v >> 16))}}]
            var los: [u16; 10]
            var his: [u16; 10]
            fn main() {
                for i in 0..10 {
                    var j: u8 = 9 - i
                    los[i] = $8001
                    his[i] = $FFFE
                    los[i] += KL[i]
                    if los[i] < KL[i] { his[i] += 1 }
                    his[i] += KH[i]
                    los[i] += KL[j]
                    if KL[j] > los[i] { his[i] += 1 }
                    his[i] += KH[j]
                }
            }
            """);
        for (int i = 0; i < Longs.Length; i++) Assert.Equal(expected[i], (uint)(r.U16At("his", i, 10) << 16 | r.U16At("los", i, 10)));
    }

    [Theory]
    [InlineData("a[i] += a[j]\n    if a[i] < a[j] { n += 1 }")]                       // may be the same element
    [InlineData("a[i] += a[2]\n    if a[i] < a[2] { n += 1 }")]
    [InlineData("a[1] += a[1]\n    if a[1] < a[1] { n += 1 }")]
    [InlineData("a[a[3]] += k\n    if a[a[3]] < k { n += 1 }")]                       // the index is an element of the array
    [InlineData("k += a[k & 3]\n    if k < a[k & 3] { n += 1 }")]
    [InlineData("k += a[i]\n    if k < a[i] { i += 1 }\n    i += a[i]")]              // z is an index
    [InlineData("k += a[i]\n    if k < a[i] { a[i] += 1 }\n    a[i] += a[j]")]        // w may be z
    [InlineData("k += a[i]\n    if k < a[i] { a[1] += 1 }\n    a[1] += a[2]")]
    [InlineData("k += a[i]\n    if k < a[i] { a[k & 3] += 1 }\n    a[k & 3] += j")]
    [InlineData("k += p[i]\n    if k < p[i] { n += 1 }\n    n += p[j]")]              // through a pointer
    [InlineData("p[i] += k\n    if p[i] < k { n += 1 }")]
    [InlineData("k += a[i]\n    if k < a[j] { n += 1 }\n    n += k")]                 // another element
    [InlineData("k += a[i]\n    if k < a[i] { n += 1 }\n    n += f()")]
    public void Elements_that_may_be_one_another(string body)
    {
        // Every i and j, against the same statements with each value in a variable of its own type in C#'s order: the
        // plain expression below is what the statements say.
        var program = (string statements) => $$"""
            var a: [u8; 4]
            var k: u8
            var n: u8
            var i: u8
            var j: u8
            var p: ptr u8
            var got: [u8; 128]
            var at: u8
            fn f() -> u8 { return a[1] }
            fn go() {
                {{statements}}
            }
            fn main() {
                p = addr(a)
                for case in 0..16 {
                    a[0] = 200
                    a[1] = 100
                    a[2] = 156
                    a[3] = 2
                    k = 90
                    n = 0
                    i = case & 3
                    j = case >> 2
                    go()
                    var sum: u8 = a[0] + (a[1] << 1) + (a[2] << 2) + a[3]
                    got[at] = sum
                    got[at + 1] = k
                    got[at + 2] = n
                    got[at + 3] = i
                    at += 4
                }
            }
            """;
        // x = x + y is not the shape, so the two must agree.
        var plain = System.Text.RegularExpressions.Regex.Replace(body, @"^(\S+(?: & 3\])?) \+= (.*)$", "$1 = $1 + $2", System.Text.RegularExpressions.RegexOptions.Multiline);
        var (mine, theirs) = (Run.Program(program(body)), Run.Program(program(plain)));
        Assert.NotEqual(body, plain);
        for (int c = 0; c < 64; c++) Assert.True(theirs.U8("got", c) == mine.U8("got", c), $"case {c / 4}, value {c % 4}: {mine.U8("got", c)}, not {theirs.U8("got", c)}\n{Listing.Code(mine, "go")}");
    }

    [Trait("Platform", "c64")]
    [Theory]
    [InlineData("volatile var x: u8 = 200\nvar y: u8 = 100\nvar z: u8")]
    [InlineData("var x: u8 = 200\nvolatile var y: u8 = 100\nvar z: u8")]
    public void Volatile_memory_is_read_again(string globals)
    {
        var r = Run.Program(globals + "\nfn main() {\n    x += y\n    if x < y { z = 1 }\n}\n", watch: p => [p.Symbols["x"], p.Symbols["y"]]);
        Assert.Equal((44, 1), (r.U8("x"), r.U8("z")));
        Assert.Contains(Listing.Instructions(r), i => i.StartsWith("cmp"));
    }
}
