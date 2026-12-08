namespace Grousy.Compiler.Tests;

/// <summary>
/// V1 fixes 4 (valley gap 2; spec 11 row <c>list[i].f = v</c> then <c>list[i].g = w</c>): an index that takes code
/// (<c>i * size</c> of a linear array, an indexed record array's offset) is worked out once and kept in its register
/// for statements one after the other, while nothing in between changes the index or the register; otherwise it is
/// worked out again. Values against C#, on every target (<c>GROUSY_TARGET</c>).
/// </summary>
public class KeptIndexTests
{
    private const string Types = """
        struct Spr { y: u8, tile: u8, attr: u8, x: u8 }
        struct Rec { a: u8, b: u8, c: u8 }
        linear var list: [Spr; 8]
        indexed var recs: [Rec; 8]
        """;

    [Fact]
    public void Fields_in_a_row_and_each_thing_that_ends_the_kept_index()
    {
        var r = Run.Program($$"""
            {{Types}}
            var i: u8 = 2
            var j: u8 = 5
            var calls: u8
            var p: ptr u8
            data T: [u8; 8] = [10, 11, 12, 13, 14, 15, 16, 17]
            fn f() -> u8 {
                calls += 1
                return 7
            }
            fn main() {
                list[i].y = 1
                list[i].tile = 2
                list[i].attr = 3
                list[i].x = 4
                recs[i].a = 5
                recs[i].b = 6
                recs[i].c = 7
                // A call in between.
                list[j].y = 8
                list[j].tile = f()
                list[j].attr = 9
                // An asm block in between, which changes Y.
                list[j].x = 10
                asm { ldy #0 }
                list[j].y = 11
                // A change to the index.
                list[i].y = 12
                i += 1
                list[i].y = 13
                list[i].tile = 14
                // A value that needs the register: an element through a pointer (Y), an element with an index (X).
                p = addr(T) as ptr u8
                list[i].attr = p[j]
                list[i].x = 15
                recs[j].a = T[i]
                recs[j].b = 16
                // In a loop, with the index in X.
                for k in 6..8 {
                    list[k].y = k
                    list[k].tile = k + 1
                    recs[k].a = k + 2
                    recs[k].c = k + 3
                }
            }
            """);
        byte L(int k, int f) => r.U8("list", 4 * k + f);
        // An indexed array's records are 3 bytes one after the other; its offsets table is separate (spec 3.3).
        int recsAt(int k, int f) => r.U8("recs", 3 * k + f);
        Assert.Equal((12, 2, 3, 4), (L(2, 0), L(2, 1), L(2, 2), L(2, 3)));
        Assert.Equal((11, 7, 9, 10), (L(5, 0), L(5, 1), L(5, 2), L(5, 3)));
        Assert.Equal((13, 14, 15, 15), (L(3, 0), L(3, 1), L(3, 2), L(3, 3)));
        Assert.Equal((5, 6, 7), (recsAt(2, 0), recsAt(2, 1), recsAt(2, 2)));
        Assert.Equal((13, 16), (recsAt(5, 0), recsAt(5, 1)));
        for (int k = 6; k < 8; k++)
        {
            Assert.Equal((k, k + 1), (L(k, 0), L(k, 1)));
            Assert.Equal((k + 2, k + 3), (recsAt(k, 0), recsAt(k, 2)));
        }
        Assert.Equal(1, r.U8("calls"));
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_code_is_the_spec_shape()
    {
        var r = Run.Program($$"""
            {{Types}}
            var i: u8 = 2
            var v: u8 = 1
            var w: u8 = 2
            fn two() {
                list[i].y = v
                list[i].x = w
            }
            fn three() {
                list[i].y = v
                list[i].tile = w
                list[i].x = 0
            }
            fn offsets() {
                recs[i].a = v
                recs[i].c = w
            }
            fn changed() {
                list[i].y = v
                i += 1
                list[i].y = w
            }
            fn main() { two(); three(); offsets(); changed() }
            """);
        Assert.Equal("lda i|asl a|asl a|tax|lda v|sta list,x|lda w|sta list+3,x|rts", Listing.Code(r, "two"));
        Assert.Equal("lda i|asl a|asl a|tax|lda v|sta list,x|lda w|sta list+1,x|lda #$00|sta list+3,x|rts", Listing.Code(r, "three"));
        Assert.Equal(1, Listing.Code(r, "offsets").Split('|').Count(x => x.StartsWith("ldy recs")));
        Assert.Equal(2, Listing.Code(r, "changed").Split('|').Count(x => x == "tax"));
    }
}
