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
