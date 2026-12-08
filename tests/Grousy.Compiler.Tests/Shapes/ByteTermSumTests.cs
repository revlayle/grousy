namespace Grousy.Compiler.Tests;

/// <summary>
/// V1 fixes 4 (picture gap 1; spec 11 rows <c>t = a + e</c> within a longer sum and <c>w = v &gt;&gt; 15</c>): a term whose
/// high byte is known to be 0 (a widened byte, <c>v &gt;&gt; k</c> for k from 8 to 15) goes into a 16-bit add from where it
/// is, with no 16-bit temporary; and a 16-bit shift by 15 brings its one bit round through the carry. Values against
/// C#, on every target (<c>GROUSY_TARGET</c>).
/// </summary>
public class ByteTermSumTests
{
    private static readonly int[] Edges = [0, 1, 0x7F, 0x80, 0xFF, 0x100, 0x7FFF, 0x8000, 0xFFFF];

    [Fact]
    public void A_word_shifted_by_15_for_every_value()
    {
        // In 512 runs of 128 values (the NES has 1.5 KB for variables): the high byte and the low byte's top bit are
        // the run's, the rest the loop's. As a value, into the source itself, and as an operand of + and - (the
        // rotate written as a shift and an add).
        for (int start = 0; start < 0x10000; start += 128)
        {
            var r = Run.Of(Run.Compile($$"""
                var start: u16 = {{start}}
                var l: [u16; 128]
                var r: [u16; 128]
                var same: [u16; 128]
                var rot: [u16; 128]
                var sub: [u16; 128]
                var x: u16
                fn main() {
                    for i in 0..128 {
                        var v: u16 = start + i
                        l[i] = v << 15
                        r[i] = v >> 15
                        x = v
                        x = x >> 15
                        same[i] = x
                        x = v
                        x = (x << 1) + (x >> 15)
                        rot[i] = x
                        sub[i] = v - (v >> 15)
                    }
                }
                """));
            for (int i = 0; i < 128; i++)
            {
                int v = start + i;
                int top = v >> 15;
                var got = (L: r.U16At("l", i, 128), R: r.U16At("r", i, 128), Same: r.U16At("same", i, 128),
                    Rot: r.U16At("rot", i, 128), Sub: r.U16At("sub", i, 128));
                var want = (L: (ushort)(v << 15), R: (ushort)top, Same: (ushort)top, Rot: (ushort)((v << 1) + top), Sub: (ushort)(v - top));
                if (got != want) Assert.Fail($"${v:X4}: got {got}, want {want}");
            }
        }
    }

    [Fact]
    public void A_word_shifted_by_15_at_the_edges_and_signed()
    {
        var values = string.Join(", ", Edges);
        var r = Run.Program($$"""
            data V: [u16; 9] = [{{values}}]
            var l: [u16; 9]
            var r: [u16; 9]
            var s: [u16; 9]
            var near: u16 @ zp
            var w: u16
            fn main() {
                for i in 0..9 {
                    near = V[i]
                    near = near << 15
                    l[i] = near
                    w = V[i]
                    r[i] = w >> 15
                    s[i] = ((w as i16) >> 15) as u16
                }
            }
            """);
        for (int i = 0; i < Edges.Length; i++)
        {
            int v = Edges[i];
            Assert.Equal((ushort)(v << 15), r.U16At("l", i, 9));
            Assert.Equal((ushort)(v >> 15), r.U16At("r", i, 9));
            Assert.Equal((ushort)((short)v >> 15), r.U16At("s", i, 9));
        }
    }

    private static readonly int[] Words = [0, 0xFF, 0x100, 0x7FFF, 0x8000, 0xFFFF];
    private static readonly int[] Bytes = [0, 1, 0x80, 0xFF];

    [Fact]
    public void A_byte_term_within_a_longer_sum_gives_the_sum_as_written()
    {
        // Each kind of term (through a pointer, an element, zero page, a function's result, a shift's high byte)
        // added to and subtracted from a sum that needs code, and from a word in place.
        int n = Words.Length * Bytes.Length;
        var r = Run.Program($$"""
            data A: [u16; {{Words.Length}}] = [{{string.Join(", ", Words)}}]
            data B: [u8; {{Bytes.Length}}] = [{{string.Join(", ", Bytes)}}]
            var p: ptr u8
            var zb: u8 @ zp
            var a: u16
            var c: u16 = 1
            var hw: u16
            var calls: u8
            var r_ptr: [u16; {{n}}]
            var r_elem: [u16; {{n}}]
            var r_zp: [u16; {{n}}]
            var r_call: [u16; {{n}}]
            var r_high: [u16; {{n}}]
            var r_three: [u16; {{n}}]
            var s_ptr: [u16; {{n}}]
            var s_elem: [u16; {{n}}]
            var s_zp: [u16; {{n}}]
            var s_call: [u16; {{n}}]
            var s_high: [u16; {{n}}]
            var s_place: [u16; {{n}}]
            fn f(j: u8) -> u8 {
                calls += 1
                return B[j]
            }
            fn main() {
                p = addr(B) as ptr u8
                var k: u8 = 0
                for i in 0..{{Words.Length}} {
                    a = A[i]
                    for j in 0..{{Bytes.Length}} {
                        zb = B[j]
                        hw = (B[j] as u16) << 8
                        r_ptr[k] = (a << 1) + p[j]
                        r_elem[k] = (a << 1) + B[j]
                        r_zp[k] = zb + (a << 1)
                        r_call[k] = (a << 1) + f(j)
                        r_high[k] = (a << 1) + (hw >> 8)
                        r_three[k] = a + c + p[j]
                        s_ptr[k] = (a << 1) - p[j]
                        s_elem[k] = (a << 1) - B[j]
                        s_zp[k] = (a << 1) - zb
                        s_call[k] = (a << 1) - f(j)
                        s_high[k] = (a << 1) - (hw >> 9)
                        s_place[k] = a - (hw >> 8)
                        k += 1
                    }
                }
            }
            """);
        int k = 0;
        foreach (int a in Words)
            foreach (int b in Bytes)
            {
                ushort Sum(int v) => (ushort)v;
                int twice = (a << 1) & 0xFFFF;
                Assert.Equal(Sum(twice + b), r.U16At("r_ptr", k, n));
                Assert.Equal(Sum(twice + b), r.U16At("r_elem", k, n));
                Assert.Equal(Sum(twice + b), r.U16At("r_zp", k, n));
                Assert.Equal(Sum(twice + b), r.U16At("r_call", k, n));
                Assert.Equal(Sum(twice + b), r.U16At("r_high", k, n));
                Assert.Equal(Sum(a + 1 + b), r.U16At("r_three", k, n));
                Assert.Equal(Sum(twice - b), r.U16At("s_ptr", k, n));
                Assert.Equal(Sum(twice - b), r.U16At("s_elem", k, n));
                Assert.Equal(Sum(twice - b), r.U16At("s_zp", k, n));
                Assert.Equal(Sum(twice - b), r.U16At("s_call", k, n));
                Assert.Equal(Sum(twice - (b >> 1)), r.U16At("s_high", k, n));
                Assert.Equal(Sum(a - b), r.U16At("s_place", k, n));
                k++;
            }
        Assert.Equal(2 * k, r.U8("calls"));
    }

    [Fact]
    public void Carries_and_borrows_cross_into_the_high_byte()
    {
        var r = Run.Program("""
            data B: [u8; 2] = [$01, $FF]
            var p: ptr u8
            var w: u16
            var r1: u16
            var r2: u16
            var r3: u16
            var r4: u16
            fn main() {
                p = addr(B) as ptr u8
                w = $007F
                r1 = (w << 1) + 1 + p[0]
                w = $7FFF
                r2 = (w << 1) + 1 + p[1]
                w = $0080
                r3 = (w << 1) - p[0]
                w = $FFFF
                r4 = w + (w >> 15) + (w >> 8)
            }
            """);
        Assert.Equal(0x00FF + 0x01, r.U16("r1"));
        Assert.Equal((0xFFFF + 0xFF) & 0xFFFF, r.U16("r2"));
        Assert.Equal(0x0100 - 0x01, r.U16("r3"));
        Assert.Equal((0xFFFF + 1 + 0xFF) & 0xFFFF, r.U16("r4"));
    }

    /// <summary>The listing with the labels' numbers taken out, which change with the code before them.</summary>
    private static string Code(Run r, string function) => System.Text.RegularExpressions.Regex.Replace(Listing.Code(r, function), @"\.c\d+", ".c");

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_code_is_the_spec_shape()
    {
        var r = Run.Program("""
            var sum: u16 = 5
            var v: u16 = 7
            var w: u16
            var x: u16 = 9
            var i: u8 = 1
            var b: [u8; 4]
            var p: ptr u8
            fn right15() { w = v >> 15 }
            fn left15() { w = v << 15 }
            fn signed15() { w = ((v as i16) >> 15) as u16 }
            fn checksum() { sum = (sum << 1) + (sum >> 15) + p[i] }
            fn element() { w = (x << 1) + b[i] }
            fn minus() { w = (x << 1) - p[i] }
            fn in_place() { w = x + (v >> 15) }
            fn in_place_minus() { w = x - (v >> 12) }
            fn main() {
                p = addr(b) as ptr u8
                right15(); left15(); signed15(); checksum(); element(); minus(); in_place(); in_place_minus()
            }
            """);
        Assert.Equal("lda v+1|asl a|lda #$00|rol a|sta w|lda #$00|sta w+1|rts", Listing.Code(r, "right15"));
        Assert.Equal("lda v|lsr a|lda #$00|ror a|sta w+1|lda #$00|sta w|rts", Listing.Code(r, "left15"));
        Assert.Contains("cmp #$80|ror a", Listing.Code(r, "signed15"));
        // No 16-bit temporary: the term's byte goes into the add with the carry into the high byte.
        Assert.Equal("lda sum+1|asl a|lda #$00|rol a|asl sum|rol sum+1|clc|adc sum|sta sum|bcc checksum.c|inc sum+1|"
            + "ldy i|clc|adc (p),y|sta sum|bcc checksum.c|inc sum+1|rts", Code(r, "checksum"));
        Assert.Equal("lda x|sta w|lda x+1|sta w+1|asl w|rol w+1|ldx i|lda b,x|clc|adc w|sta w|bcc element.c|inc w+1|rts",
            Code(r, "element"));
        Assert.Equal("lda x|sta w|lda x+1|sta w+1|asl w|rol w+1|lda w|sec|ldy i|sbc (p),y|sta w|bcs minus.c|dec w+1|rts",
            Code(r, "minus"));
        Assert.Equal("lda v+1|asl a|lda #$00|rol a|adc x|sta w|lda x+1|adc #$00|sta w+1|rts", Listing.Code(r, "in_place"));
        Assert.Equal("lda v+1|lsr a|lsr a|lsr a|lsr a|sta in_place_minus._t0|lda x|sec|sbc in_place_minus._t0|sta w|lda x+1|sbc #$00|sta w+1|rts",
            Listing.Code(r, "in_place_minus"));
    }
}
