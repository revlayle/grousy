namespace Grousy.Compiler.Tests;

/// <summary>
/// V1 fixes 3 (sort and maze gap 1, sieve gap 2, Life gap 1; spec 11): shifts whose bits come round through the
/// carry or that work on one byte. 8-bit <c>&lt;&lt; 7</c>, <c>&gt;&gt; 7</c>, <c>&lt;&lt; 6</c>, <c>&gt;&gt; 6</c>; 16-bit
/// <c>&lt;&lt; 7</c> and <c>&gt;&gt; 7</c>; a widened byte shifted left, <c>(b as u16) &lt;&lt; k</c>. Every input is
/// compared with C# (the developer's condition), on every target (<c>GROUSY_TARGET</c>).
/// </summary>
public class ShiftThroughCarryTests
{
    /// <summary>The edge values every form is checked with, besides the runs over every value.</summary>
    private static readonly int[] Edges = [0, 1, 0x7F, 0x80, 0xFF, 0x100, 0x7FFF, 0x8000, 0xFFFF];

    public static TheoryData<string, int, string> ByteRows()
    {
        var data = new TheoryData<string, int, string>();
        foreach (var type in new[] { "u8", "i8" })
            foreach (var op in new[] { "<<", ">>" })
                foreach (int k in new[] { 6, 7 })
                    data.Add(op, k, type);
        return data;
    }

    private static byte Shift8(int v, string op, int k, string type) => op == "<<"
        ? (byte)(v << k)
        : type == "u8" ? (byte)(v >> k) : (byte)((sbyte)v >> k);

    [Theory]
    [MemberData(nameof(ByteRows))]
    public void A_byte_shifted_by_6_or_7_for_every_value(string op, int k, string type)
    {
        // As an expression, on a global byte in place (x <<= k), on an element in place, and inside a sum.
        var r = Run.Program($$"""
            var r: [u8; 256]
            var c: [u8; 256]
            var e: [{{type}}; 256]
            var s: [u8; 256]
            var g: {{type}}
            fn main() {
                for i in 0..256 {
                    var v: {{type}} = i as {{type}}
                    r[i] = (v {{op}} {{k}}) as u8
                    g = v
                    g {{op}}= {{k}}
                    c[i] = g as u8
                    e[i] = v
                    e[i] {{op}}= {{k}}
                    s[i] = ((v {{op}} {{k}}) as u8) + i
                }
            }
            """);
        for (int v = 0; v < 256; v++)
        {
            byte expected = Shift8(v, op, k, type);
            Assert.Equal(expected, r.U8("r", v));
            Assert.Equal(expected, r.U8("c", v));
            Assert.Equal(expected, r.U8("e", v));
            Assert.Equal((byte)(expected + v), r.U8("s", v));
        }
    }

    [Fact]
    public void A_word_shifted_by_7_for_every_value()
    {
        // In 256 runs of 256 values: the high byte is the run's, the low byte the loop's.
        for (int high = 0; high < 256; high++)
        {
            var r = Run.Of(Run.Compile($$"""
                var high: u8 = {{high}}
                var l: [u16; 256]
                var r: [u16; 256]
                fn main() {
                    for i in 0..256 {
                        var v: u16 = ((high as u16) << 8) | i as u16
                        l[i] = v << 7
                        r[i] = v >> 7
                    }
                }
                """));
            for (int i = 0; i < 256; i++)
            {
                int v = high << 8 | i;
                if (r.U16At("l", i, 256) != (ushort)(v << 7) || r.U16At("r", i, 256) != v >> 7)
                    Assert.Fail($"${v:X4}: << 7 gave ${r.U16At("l", i, 256):X4}, >> 7 gave ${r.U16At("r", i, 256):X4}");
            }
        }
    }

    [Fact]
    public void A_word_shifted_by_7_in_each_place()
    {
        int far = TestTarget.ScratchRam(TestTarget.Default);
        var values = string.Join(", ", Edges);
        var r = Run.Program($$"""
            data V: [u16; 9] = [{{values}}]
            var same: [u16; 9]
            var xor_left: [u16; 9]
            var xor_right: [u16; 9]
            var sum: [u16; 9]
            var local: [u16; 9]
            var element: [u16; 9]
            var near_left: [u16; 9]
            var far_right: [u16; 9]
            var near: u16 @ zp
            var far: u16 @ ${{far:X4}}
            var x: u16
            fn main() {
                for i in 0..9 {
                    x = V[i]
                    x = x << 7
                    same[i] = x
                    x = V[i]
                    x ^= x << 7
                    xor_left[i] = x
                    x = V[i]
                    x ^= x >> 7
                    xor_right[i] = x
                    x = V[i]
                    x += x << 7
                    sum[i] = x
                    var t: u16 = V[i]
                    var u: u16 = t >> 7
                    local[i] = u + (t << 7)
                    element[i] = V[i]
                    element[i] = element[i] << 7
                    near = V[i]
                    near = near << 7
                    near_left[i] = near
                    far = V[i]
                    far = far >> 7
                    far_right[i] = far
                }
            }
            """);
        for (int i = 0; i < Edges.Length; i++)
        {
            int v = Edges[i];
            Assert.Equal((ushort)(v << 7), r.U16At("same", i, 9));
            Assert.Equal((ushort)(v ^ v << 7), r.U16At("xor_left", i, 9));
            Assert.Equal((ushort)(v ^ v >> 7), r.U16At("xor_right", i, 9));
            Assert.Equal((ushort)(v + (v << 7)), r.U16At("sum", i, 9));
            Assert.Equal((ushort)((v >> 7) + (v << 7)), r.U16At("local", i, 9));
            Assert.Equal((ushort)(v << 7), r.U16At("element", i, 9));
            Assert.Equal((ushort)(v << 7), r.U16At("near_left", i, 9));
            Assert.Equal((ushort)(v >> 7), r.U16At("far_right", i, 9));
        }
    }

    public static TheoryData<int, string> WidenedForms()
    {
        var data = new TheoryData<int, string>();
        for (int k = 1; k <= 7; k++)
            foreach (var form in new[] { "plain", "computed", "own", "sum", "byte", "xor" })
                data.Add(k, form);
        return data;
    }

    [Theory]
    [MemberData(nameof(WidenedForms))]
    public void A_widened_byte_shifted_for_every_value(int k, string form)
    {
        // plain: a byte; computed: a byte that needs code; own: the destination's own high byte;
        // sum, byte and xor: the shift as an operand (byte: of an unsigned byte that needs code).
        string line = form switch
        {
            "plain" => $"t = (v as u16) << {k}",
            "computed" => $"t = ((v ^ $5A) as u16) << {k}",
            "own" => $"t = (v as u16) << 8\n        t = (t.hi as u16) << {k}",
            "sum" => $"t = ((v as u16) << {k}) + base",
            "byte" => $"t = (((v ^ $33) >> 1) as u16) + ((v as u16) << {k})",
            _ => $"t = base ^ ((v as u16) << {k})",
        };
        var r = Run.Program($$"""
            var w: [u16; 256]
            var t: u16
            var base: u16 = $1234
            fn main() {
                for i in 0..256 {
                    var v: u8 = i
                    {{line}}
                    w[i] = t
                }
            }
            """);
        for (int v = 0; v < 256; v++)
        {
            int expected = form switch
            {
                "computed" => (v ^ 0x5A) << k,
                "sum" => (v << k) + 0x1234,
                "byte" => ((v ^ 0x33) >> 1) + (v << k),
                "xor" => (v << k) ^ 0x1234,
                _ => v << k,
            };
            Assert.Equal((ushort)expected, r.U16At("w", v, 256));
        }
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_code_is_the_spec_shape()
    {
        var r = Run.Program("""
            var b: u8 = 3
            var c: u8
            var v: u16 = 5
            var w: u16
            var x: u16 = 7
            fn left7() { c = b << 7 }
            fn right7() { c = b >> 7 }
            fn left6() { c = b << 6 }
            fn right6() { c = b >> 6 }
            fn in_place() { b <<= 7 }
            fn word_left() { w = v << 7 }
            fn word_right() { w = v >> 7 }
            fn word_same() { v = v << 7 }
            fn word_xor() { x ^= x << 7 }
            fn word_xor_right() { x ^= x >> 7 }
            fn widened1() { w = (b as u16) << 1 }
            fn widened2() { w = (b as u16) << 2 }
            fn widened4() { w = (b as u16) << 4 }
            fn widened6() { w = (b as u16) << 6 }
            fn widened7() { w = (b as u16) << 7 }
            fn widened_plus_byte() { w = ((b as u16) << 4) + ((c << 1) + 1) as u16 }
            fn main() {
                left7(); right7(); left6(); right6(); in_place()
                word_left(); word_right(); word_same(); word_xor(); word_xor_right()
                widened1(); widened2(); widened4(); widened6(); widened7(); widened_plus_byte()
            }
            """);
        Assert.Equal("lda b|lsr a|lda #$00|ror a|sta c|rts", Listing.Code(r, "left7"));
        Assert.Equal("lda b|asl a|lda #$00|rol a|sta c|rts", Listing.Code(r, "right7"));
        Assert.Equal("lda b|lsr a|ror a|ror a|and #$C0|sta c|rts", Listing.Code(r, "left6"));
        Assert.Equal("lda b|asl a|rol a|rol a|and #$03|sta c|rts", Listing.Code(r, "right6"));
        Assert.Equal("lda b|lsr a|lda #$00|ror a|sta b|rts", Listing.Code(r, "in_place"));
        Assert.Equal("lda v+1|lsr a|lda v|ror a|sta w+1|lda #$00|ror a|sta w|rts", Listing.Code(r, "word_left"));
        Assert.Equal("lda v|asl a|lda v+1|rol a|sta w|lda #$00|rol a|sta w+1|rts", Listing.Code(r, "word_right"));
        Assert.Equal("lda v+1|lsr a|lda v|ror a|sta v+1|lda #$00|ror a|sta v|rts", Listing.Code(r, "word_same"));
        // Each byte used while it is in A, with no temporary.
        Assert.Equal("lda x+1|lsr a|lda x|ror a|eor x+1|sta x+1|lda #$00|ror a|eor x|sta x|rts", Listing.Code(r, "word_xor"));
        Assert.Equal("lda x|asl a|lda x+1|rol a|eor x|sta x|lda #$00|rol a|eor x+1|sta x+1|rts", Listing.Code(r, "word_xor_right"));
        Assert.Equal("lda #$00|sta w+1|lda b|asl a|rol w+1|sta w|rts", Listing.Code(r, "widened1"));
        Assert.Equal("lda #$00|sta w+1|lda b|asl a|rol w+1|asl a|rol w+1|sta w|rts", Listing.Code(r, "widened2"));
        Assert.Equal("lda b|lsr a|lsr a|lsr a|lsr a|sta w+1|lda b|asl a|asl a|asl a|asl a|sta w|rts", Listing.Code(r, "widened4"));
        Assert.Equal("lda b|lsr a|lsr a|sta w+1|lda b|lsr a|ror a|ror a|and #$C0|sta w|rts", Listing.Code(r, "widened6"));
        Assert.Equal("lda b|lsr a|sta w+1|lda #$00|ror a|sta w|rts", Listing.Code(r, "widened7"));
        // The shift into w, then the byte added with the carry into the high byte: no 16-bit temporary.
        Assert.Matches(@"^lda b\|(lsr a\|){4}sta w\+1\|lda b\|(asl a\|){4}sta w\|lda c\|asl a\|(clc\|)?adc #\$01\|clc\|adc w\|sta w\|bcc widened_plus_byte\.c\d+\|inc w\+1\|rts$",
            Listing.Code(r, "widened_plus_byte"));
    }
}
