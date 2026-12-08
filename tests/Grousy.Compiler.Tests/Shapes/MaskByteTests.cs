namespace Grousy.Compiler.Tests;

/// <summary>
/// V1 fixes 3 (CRC gap 1; spec 11, <c>w &amp; K</c>): a 16-bit <c>&amp;</c> with a constant that has a <c>$00</c> or
/// <c>$FF</c> byte works only on the other byte, and a test of <c>w &amp; K</c> against 0 loads only the bytes K
/// keeps, with no temporary (<c>bmi</c> / <c>bpl</c> for <c>$80</c>).
/// </summary>
public class MaskByteTests
{
    /// <summary>Masks with a $00 low byte, a $00 high byte, an $FF byte, $8000 and $0080, and one with neither.</summary>
    public static TheoryData<int> Masks() => [0xFF00, 0x00FF, 0x0F00, 0x00F0, 0xFF0F, 0x0FFF, 0x8000, 0x0080, 0x0FF0];

    [Theory]
    [MemberData(nameof(Masks))]
    public void Gives_the_value_and_the_test_as_written(int mask)
    {
        // The values: the edges, and ones with only the bits the mask clears set, or all but those.
        int[] values = [0, 1, 0x7F, 0x80, 0xFF, 0x100, 0x7FFF, 0x8000, 0xFFFF, ~mask & 0xFFFF, mask, 0x1234];
        var r = Run.Program($$"""
            data V: [u16; {{values.Length}}] = [{{string.Join(", ", values)}}]
            var anded: [u16; {{values.Length}}]
            var in_place: [u16; {{values.Length}}]
            var element: [u16; {{values.Length}}]
            var nonzero: [u8; {{values.Length}}]
            var zero: [u8; {{values.Length}}]
            var swapped: [u8; {{values.Length}}]
            var x: u16
            fn main() {
                for i in 0..{{values.Length}} {
                    x = V[i]
                    anded[i] = x & {{mask}}
                    x &= {{mask}}
                    in_place[i] = x
                    element[i] = V[i] & {{mask}}
                    x = V[i]
                    if x & {{mask}} != 0 { nonzero[i] = 1 }
                    if x & {{mask}} == 0 { zero[i] = 1 }
                    if 0 != {{mask}} & V[i] { swapped[i] = 1 }
                }
            }
            """);
        for (int i = 0; i < values.Length; i++)
        {
            int expected = values[i] & mask;
            Assert.Equal(expected, r.U16At("anded", i, values.Length));
            Assert.Equal(expected, r.U16At("in_place", i, values.Length));
            Assert.Equal(expected, r.U16At("element", i, values.Length));
            Assert.Equal(expected != 0 ? 1 : 0, r.U8("nonzero", i));
            Assert.Equal(expected == 0 ? 1 : 0, r.U8("zero", i));
            Assert.Equal(expected != 0 ? 1 : 0, r.U8("swapped", i));
        }
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_code_is_the_spec_shape()
    {
        var r = Run.Program("""
            var crc: u16 = $8001
            var w: u16
            var hits: u8
            fn top_bit() { if crc & $8000 != 0 { hits += 1 } }
            fn top_bit_clear() { if crc & $8000 == 0 { hits += 1 } }
            fn low_bit() { if crc & $0080 != 0 { hits += 1 } }
            fn high_nibble() { if crc & $0F00 == 0 { hits += 1 } }
            fn both_bytes() { if crc & $FF0F != 0 { hits += 1 } }
            fn low_byte() { w = crc & $00FF }
            fn high_byte() { w = crc & $FF00 }
            fn in_place() { crc &= $FF00 }
            fn other_byte() { w = crc & $0FFF }
            fn main() {
                top_bit(); top_bit_clear(); low_bit(); high_nibble(); both_bytes()
                low_byte(); high_byte(); in_place(); other_byte()
            }
            """);
        Assert.Matches(@"^lda crc\+1\|bpl top_bit\.\w+\|inc hits\|rts$", Listing.Code(r, "top_bit"));
        Assert.Matches(@"^lda crc\+1\|bmi top_bit_clear\.\w+\|inc hits\|rts$", Listing.Code(r, "top_bit_clear"));
        Assert.Matches(@"^lda crc\|bpl low_bit\.\w+\|inc hits\|rts$", Listing.Code(r, "low_bit"));
        Assert.Matches(@"^lda crc\+1\|and #\$0F\|bne high_nibble\.\w+\|inc hits\|rts$", Listing.Code(r, "high_nibble"));
        Assert.Matches(@"^lda crc\|and #\$0F\|bne both_bytes\.\w+\|lda crc\+1\|beq both_bytes\.\w+\|inc hits\|rts$", Listing.Code(r, "both_bytes"));
        Assert.Equal("lda crc|sta w|lda #$00|sta w+1|rts", Listing.Code(r, "low_byte"));
        Assert.Equal("lda #$00|sta w|lda crc+1|sta w+1|rts", Listing.Code(r, "high_byte"));
        Assert.Equal("lda #$00|sta crc|rts", Listing.Code(r, "in_place"));
        Assert.Equal("lda crc|sta w|lda crc+1|and #$0F|sta w+1|rts", Listing.Code(r, "other_byte"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_volatile_word_is_read_whole()
    {
        var r = Run.Program("""
            volatile var port: u16 @ $C000
            var hits: u8
            fn main() { if port & $8000 != 0 { hits += 1 } }
            """,
            setup: ram => ram.Bytes[0xC001] = 0x80,
            watch: _ => [0xC000, 0xC001]);
        Assert.Equal(1, r.U8("hits"));
        Assert.Equal(1, r.Log!.Reads(0xC000));
        Assert.Equal(1, r.Log.Reads(0xC001));
    }
}
