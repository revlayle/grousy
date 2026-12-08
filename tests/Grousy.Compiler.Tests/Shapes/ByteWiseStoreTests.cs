namespace Grousy.Compiler.Tests;

/// <summary>
/// V1 fixes 4 (valley gap 1; spec 11 row <c>a[i] = a[i] + e</c>): a 16-bit store into an element, a struct field or a
/// pointer's target of an expression that reads the place stores each byte as soon as it is worked out, the low byte
/// first, with no temporary pair, unless a later byte reads a stored one or the place is volatile. Values against C#,
/// on every target (<c>GROUSY_TARGET</c>).
/// </summary>
public class ByteWiseStoreTests
{
    private static readonly int[] Edges = [0, 1, 0x7F, 0x80, 0xFF, 0x100, 0x7FFF, 0x8000, 0xFFFF];
    private const int Zb = 0xFF, C = 0x0101;

    /// <summary>The statements run on each place, in order, with P for the place.</summary>
    private static readonly string[] Steps =
    [
        "P = (P + 1) & 511",
        "P = P + zb",
        "P = (P - c) | $8000",
        "P = (P ^ c) + 3",
        "P = P + (P << 8)",
        "P = (P & $FF00) - zb",
    ];

    private static int Apply(int v)
    {
        v = (v + 1) & 511;
        v = (v + Zb) & 0xFFFF;
        v = ((v - C) | 0x8000) & 0xFFFF;
        v = ((v ^ C) + 3) & 0xFFFF;
        v = (v + (v << 8)) & 0xFFFF;
        v = ((v & 0xFF00) - Zb) & 0xFFFF;
        return v;
    }

    [Fact]
    public void Each_kind_of_place_gives_the_value_as_written()
    {
        // A split array, a linear one, a field of each kind of struct array and a pointer's target, with the index
        // a parameter in memory and a loop's register.
        string Body(string place) => string.Join("\n", Steps.Select(s => "    " + s.Replace("P", place)));
        var places = new[] { "a[i]", "l[i]", "st[i].x", "lst[i].x", "q[i]" };
        var r = Run.Program($$"""
            struct S { y: u8, x: u16 }
            struct Q { y: u8, x: u16, _: [u8; 1] }
            data V: [u16; 9] = [{{string.Join(", ", Edges)}}]
            var a: [u16; 9]
            linear var l: [u16; 9]
            var st: [S; 9]
            linear var lst: [Q; 9]
            linear var pa: [u16; 9]
            var q: ptr u16
            var b: [u16; 9]
            var zb: u8 @ zp = {{Zb}}
            var c: u16 = {{C}}
            fn step(i: u8) {
            {{string.Join("\n", places.Select(Body))}}
            }
            fn main() {
                q = addr(pa) as ptr u16
                for i in 0..9 {
                    a[i] = V[i]
                    l[i] = V[i]
                    st[i].x = V[i]
                    lst[i].x = V[i]
                    q[i] = V[i]
                    b[i] = V[i]
                    step(i)
                }
                for i in 0..9 {
            {{Body("b[i]")}}
                }
            }
            """);
        for (int i = 0; i < Edges.Length; i++)
        {
            int want = Apply(Edges[i]);
            Assert.Equal(want, r.U16At("a", i, 9));
            Assert.Equal(want, r.U8("l", 2 * i) | r.U8("l", 2 * i + 1) << 8);
            Assert.Equal(want, r.U8("pa", 2 * i) | r.U8("pa", 2 * i + 1) << 8);
            Assert.Equal(want, r.U16At("b", i, 9));
        }
        // The struct arrays: st's x is two tables of 9 after y's; lst's records are 4 bytes, x at 1.
        for (int i = 0; i < Edges.Length; i++)
        {
            int want = Apply(Edges[i]);
            Assert.Equal(want, r.U8("st", 9 + i) | r.U8("st", 18 + i) << 8);
            Assert.Equal(want, r.U8("lst", 4 * i + 1) | r.U8("lst", 4 * i + 2) << 8);
        }
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_code_is_the_spec_shape()
    {
        var r = Run.Program("""
            struct Q { y: u8, x: u16, _: [u8; 1] }
            var a: [u16; 3]
            linear var l: [u16; 3]
            linear var lst: [Q; 3]
            var q: ptr u16
            var i: u8 = 1
            fn split() { a[i] = (a[i] + 1) & 511 }
            fn lin() { l[i] = (l[i] + 1) & 511 }
            fn field() { lst[i].x = lst[i].x - 2 }
            fn pointer() { q[i] = (q[i] + 1) & 511 }
            fn reads_low() { a[i] = a[i] + (a[i] << 8) }
            fn main() {
                q = addr(l) as ptr u16
                split(); lin(); field(); pointer(); reads_low()
            }
            """);
        Assert.Equal("ldx i|lda a,x|clc|adc #$01|sta a,x|lda a+3,x|adc #$00|and #$01|sta a+3,x|rts", Listing.Code(r, "split"));
        Assert.Equal("lda i|asl a|tax|lda l,x|clc|adc #$01|sta l,x|lda l+1,x|adc #$00|and #$01|sta l+1,x|rts", Listing.Code(r, "lin"));
        Assert.Equal("lda i|asl a|asl a|tax|lda lst+1,x|sec|sbc #$02|sta lst+1,x|lda lst+2,x|sbc #$00|sta lst+2,x|rts", Listing.Code(r, "field"));
        Assert.Equal("lda i|asl a|tay|lda (q),y|clc|adc #$01|sta (q),y|iny|lda (q),y|adc #$00|and #$01|sta (q),y|rts", Listing.Code(r, "pointer"));
        // The high byte reads the stored low byte: the temporary pair stays.
        Assert.Contains("reads_low._t", Listing.Code(r, "reads_low"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_volatile_place_keeps_the_temporary()
    {
        // Both bytes are read, then both written (spec 4).
        var r = Run.Program("""
            volatile var va: [u16; 2] @ $C000
            var i: u8 = 0
            fn main() { va[i] = (va[i] + 1) & 511 }
            """,
            setup: ram => { ram.Bytes[0xC000] = 0xFF; ram.Bytes[0xC002] = 0x01; },
            watch: _ => [0xC000, 0xC002]);
        Assert.Equal(0x00, r.Ram.Bytes[0xC000]);
        Assert.Equal(0x00, r.Ram.Bytes[0xC002]);
        Assert.Equal("R C000 R C002 W C000 W C002",
            string.Join(" ", r.Log!.Accesses.Select(a => (a.IsWrite ? "W " : "R ") + a.Address.ToString("X4"))));
    }
}
