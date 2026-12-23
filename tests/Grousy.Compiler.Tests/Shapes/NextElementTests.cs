namespace Grousy.Compiler.Tests;

/// <summary><c>a[i]</c> then <c>a[i + 1]</c>: <c>inx</c> or <c>iny</c> between the two accesses (spec 11, V2 fixes 1).</summary>
public class NextElementTests
{
    [Theory]
    [InlineData("x = a[i]\n    y = a[i + 1]", 1)]
    [InlineData("x = a[i]\n    y = a[i + 2]", 2)]
    [InlineData("x = p[i]\n    y = p[i + 1]", 1)]
    [InlineData("x = p[i]\n    y = p[i + 2]", 2)]
    [InlineData("x = a[i]\n    y = a[i + 1]\n    z = a[i + 2]\n    y = y + z", 1, 2)]
    [InlineData("x = a[i]\n    y = a[i + 1]\n    x = a[i]", 1)]
    [InlineData("x = a[i]\n    if x > 7 { x ^= 0 }\n    y = a[i + 1]", 1)]
    [InlineData("x = a[i]\n    i += 1\n    y = a[i + 1]\n    i -= 1", 2)]
    [InlineData("x = a[i]\n    f()\n    y = a[i + 1]", 1)]
    [InlineData("x = a[i]\n    y = a[i + 3]", 3)]
    public void Every_index_wraps_at_256(string body, params int[] ahead)
    {
        var r = Run.Program($$"""
            var a: [u8; 256]
            var p: ptr u8 @ zp = addr(a)
            var xs: [u8; 256]
            var ys: [u8; 256]
            var i: u8
            var x: u8
            var y: u8
            var z: u8
            fn f() { z = i }
            fn go() {
                {{body}}
            }
            fn main() {
                for k in 0..=255 { a[k] = (k ^ $A5) + (k >> 3) }
                for k in 0..=255 {
                    i = k
                    go()
                    xs[k] = x
                    ys[k] = y
                }
            }
            """);
        int A(int k) => (((k & 0xFF) ^ 0xA5) + ((k & 0xFF) >> 3)) & 0xFF;
        for (int k = 0; k < 256; k++)
            Assert.Equal((k, A(k), ahead.Sum(n => A(k + n)) & 0xFF), (k, r.U8("xs", k), r.U8("ys", k)));
    }

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("x = a[i]\n    y = a[i + 1]", "ldx i|lda a,x|sta x|inx|lda a,x|sta y|rts")]
    [InlineData("x = a[i]\n    y = a[i + 2]", "ldx i|lda a,x|sta x|inx|inx|lda a,x|sta y|rts")]
    [InlineData("x = p[i]\n    y = p[i + 1]", "ldy i|lda (p),y|sta x|iny|lda (p),y|sta y|rts")]
    [InlineData("x = a[i]\n    y = a[i + 1]\n    z = a[i + 2]", "ldx i|lda a,x|sta x|inx|lda a,x|sta y|inx|lda a,x|sta z|rts")]
    [InlineData("a[i] = x\n    a[i + 1] = y", "lda x|ldx i|sta a,x|inx|lda y|sta a,x|rts")]
    [InlineData("i = a[i]\n    y = a[i + 1]", "ldx i|lda a,x|sta i|clc|adc #$01|tax|lda a,x|sta y|rts")]     // i changed
    public void The_shape(string body, string code)
    {
        var r = Run.Compile($$"""
            var a: [u8; 256]
            var p: ptr u8 @ zp = addr(a)
            var i: u8
            var x: u8
            var y: u8
            var z: u8
            fn go() {
                {{body}}
            }
            fn main() { go() }
            """);
        Assert.Equal(code, Listing.Code(r, "go"));
    }

    [Fact]
    public void A_volatile_index_is_read_for_each_element()
    {
        var r = Run.Program("var a: [u8; 8] = [1, 2, 3, 4, 5, 6, 7, 8]\nvolatile var i: u8 = 2\nvar x: u8\nvar y: u8\nfn main() {\n    x = a[i]\n    y = a[i + 1]\n}\n");
        Assert.Equal((3, 4), (r.U8("x"), r.U8("y")));
        Assert.Equal(2, Listing.Instructions(r).Count(l => l is "ldx i" or "lda i"));
    }

    [Fact]
    public void A_sort_that_swaps_neighbours()
    {
        var r = Run.Program("""
            var a: [u8; 16] = [9, 1, 8, 2, 7, 3, 6, 4, 5, 0, 15, 11, 14, 12, 13, 10]
            var swaps: u8
            fn main() {
                for n in 0..15 {
                    var j: u8 = 0
                    while j < 15 {
                        if a[j] > a[j + 1] {
                            var t: u8 = a[j]
                            a[j] = a[j + 1]
                            a[j + 1] = t
                            swaps += 1
                        }
                        j += 1
                    }
                }
            }
            """);
        Assert.Equal(Enumerable.Range(0, 16).Select(i => (byte)i), Enumerable.Range(0, 16).Select(i => r.U8("a", i)));
    }
}
