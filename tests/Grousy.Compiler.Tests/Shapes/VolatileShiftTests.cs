namespace Grousy.Compiler.Tests;

/// <summary>
/// The shift shapes of V1 fixes 3 with a volatile operand (review v1-fixes-3, findings 1 to 3): spec 4 reads
/// each volatile byte once per read in the source, and a volatile word low byte first.
/// </summary>
[Trait("Platform", "c64")]
public class VolatileShiftTests
{
    private const int R = 0xA5, VW = 0x8143, W = 0x1234;

    public static TheoryData<string, string, int, string> Cases => new()
    {
        // statement, variable checked, its expected value, the reads of $C000-$C002 in order
        { "t = (r as u16) << 4", "t", (R << 4) & 0xFFFF, "C002" },
        { "t = (r as u16) << 6", "t", (R << 6) & 0xFFFF, "C002" },
        { "w = w + ((r as u16) << 4)", "w", (W + (R << 4)) & 0xFFFF, "C002" },
        { "w = w | ((r as u16) << 5)", "w", W | ((R << 5) & 0xFFFF), "C002" },
        { "w = w + ((r as u16) << 7)", "w", (W + (R << 7)) & 0xFFFF, "C002" },
        { "t = vw << 7", "t", (VW << 7) & 0xFFFF, "C000 C001" },
        { "t = vw >> 7", "t", VW >> 7, "C000 C001" },
        { "w = w + (vw >> 3)", "w", (W + (VW >> 3)) & 0xFFFF, "C000 C001" },
        { "w ^= vw << 7", "w", W ^ ((VW << 7) & 0xFFFF), "C000 C001" },
        { "vw ^= vw << 7", "vw", VW ^ ((VW << 7) & 0xFFFF), "C000 C001 C000 C001" },
        { "vw ^= w << 7", "vw", VW ^ ((W << 7) & 0xFFFF), "C000 C001" },
        { "vw &= w << 7", "vw", VW & ((W << 7) & 0xFFFF), "C000 C001" },
        { "t = vw ^ (w << 7)", "t", VW ^ ((W << 7) & 0xFFFF), "C000 C001" },
        { "t = (w << 7) | vw", "t", VW | ((W << 7) & 0xFFFF), "C000 C001" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_volatile_operand_is_read_once_low_byte_first(string statement, string name, int expected, string reads)
    {
        var r = Run.Program($$"""
            volatile var vw: u16 @ $C000
            volatile var r: u8 @ $C002
            var t: u16
            var w: u16 = {{W}}
            fn main() { {{statement}} }
            """,
            setup: ram => { ram.Bytes[0xC000] = VW & 0xFF; ram.Bytes[0xC001] = VW >> 8; ram.Bytes[0xC002] = R; },
            watch: _ => [0xC000, 0xC001, 0xC002]);
        ushort actual = name == "vw" ? (ushort)(r.Ram.Bytes[0xC000] | r.Ram.Bytes[0xC001] << 8) : r.U16(name);
        Assert.Equal((ushort)expected, actual);
        Assert.Equal(reads, string.Join(" ", r.Log!.Accesses.Where(a => !a.IsWrite).Select(a => a.Address.ToString("X4"))));
        if (name == "vw") Assert.Equal("C000 C001", string.Join(" ", r.Log.Accesses.Where(a => a.IsWrite).Select(a => a.Address.ToString("X4"))));
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_code_reads_the_volatile_operand_once()
    {
        var r = Run.Program("""
            volatile var vw: u16 @ $C000
            volatile var r: u8 @ $C002
            var t: u16
            var w: u16
            fn widened4() { t = (r as u16) << 4 }
            fn widened_operand() { w = w + ((r as u16) << 4) }
            fn word_left() { t = vw << 7 }
            fn word_right() { t = vw >> 7 }
            fn other_left() { t = vw ^ (w << 7) }
            fn main() { widened4(); widened_operand(); word_left(); word_right(); other_left() }
            """);
        Assert.Equal("lda r|sta t|lsr a|lsr a|lsr a|lsr a|sta t+1|lda t|asl a|asl a|asl a|asl a|sta t|rts", Listing.Code(r, "widened4"));
        Assert.Equal("lda vw|sta t|lda vw+1|lsr a|lda t|ror a|sta t+1|lda #$00|ror a|sta t|rts", Listing.Code(r, "word_left"));
        Assert.Equal("lda vw|sta t|lda vw+1|sta t+1|lda t|asl a|lda t+1|rol a|sta t|lda #$00|rol a|sta t+1|rts", Listing.Code(r, "word_right"));
        Assert.Equal("lda w+1|lsr a|lda w|ror a|sta other_left._t0|lda #$00|ror a|eor vw|sta t|lda other_left._t0|eor vw+1|sta t+1|rts", Listing.Code(r, "other_left"));
        Assert.Equal(1, Listing.Code(r, "widened_operand").Split('|').Count(i => i == "lda r"));
    }
}
