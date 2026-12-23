namespace Grousy.Compiler.Tests;

/// <summary><c>P[i]</c> with P a constant pointer is an array at that address (spec 11, V2 fixes 1): no pointer in zero page.</summary>
[Trait("Platform", "c64")]
public class ConstantPointerTests
{
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("P[i] = v", "lda v|ldx i|sta $C000,x")]
    [InlineData("v = P[i]", "ldx i|lda $C000,x|sta v")]
    [InlineData("v = P[3]", "lda $C003|sta v")]
    [InlineData("P[255] = v", "lda v|sta $C0FF")]
    [InlineData("P[i] += 1", "ldx i|inc $C000,x")]
    [InlineData("P[i] = Q[i]", "ldx i|lda $C300,x|sta $C000,x")]
    [InlineData("w = W[i]", "lda i|asl a|tax|lda $C200,x|sta w|lda $C200+1,x|sta w+1")]
    [InlineData("w = W[2]", "lda $C204|sta w|lda $C204+1|sta w+1")]
    [InlineData("v = ($C100 as ptr u8)[i]", "ldx i|lda $C100,x|sta v")]
    [InlineData("v = (P + 40)[i]", "ldx i|lda $C028,x|sta v")]
    [InlineData("v = S.hp", "lda $C403|sta v")]
    [InlineData("w = S.y", "lda $C401|sta w|lda $C401+1|sta w+1")]
    [InlineData("v = Z[i]", "ldx i|lda $00F0,x|sta v")]
    public void The_shape(string statement, string code)
    {
        var r = Run.Compile($$"""
            const P: ptr u8 = $C000
            const Q: ptr u8 = $C300
            const W: ptr u16 = $C200
            const Z: ptr u8 = $F0
            struct Thing { x: u8, y: u16, hp: u8 }
            const S: ptr Thing = $C400
            var i: u8
            var v: u8
            var w: u16
            fn go() {
                {{statement}}
            }
            fn main() { go() }
            """);
        Assert.Equal(code + "|rts", Listing.Code(r, "go"));
        Assert.DoesNotContain(r.Variables.Values, x => x.Function == "go");
    }

    [Fact]
    public void Every_index_and_the_page_after_zero_page()
    {
        // Z reaches from $C0 into the stack's page, which an index in zero page would not.
        var r = Run.Program("""
            const P: ptr u8 = $C080
            const Z: ptr u8 = $C0
            const W: ptr u16 = $C200
            var got: u8
            var sum: u16
            fn main() {
                for i in 0..=255 { P[i] = i ^ $5A }
                for i in 0..=255 { sum += P[i] as u16 }
                for i in 0..128 { W[i] = (i as u16) << 8 | (255 - i) as u16 }
                got = Z[$48]
                var k: u8 = $48
                got ^= Z[k]
            }
            """, setup: ram => ram.Bytes[0x108] = 77);
        for (int i = 0; i < 256; i++) Assert.Equal(i ^ 0x5A, r.Ram.Bytes[0xC080 + i]);
        for (int i = 0; i < 128; i++) Assert.Equal(i << 8 | (255 - i), r.Ram.Bytes[0xC200 + 2 * i] | r.Ram.Bytes[0xC201 + 2 * i] << 8);
        Assert.Equal(255 * 128, r.U16("sum"));
        Assert.Equal(0, r.U8("got"));
    }

    [Fact]
    public void Two_pointers_to_the_same_bytes_see_each_others_stores()
    {
        var r = Run.Program("""
            const P: ptr u8 = $C000
            const Q: ptr u16 = $C000
            const R: ptr u8 = $BFFF
            var a: u8
            var b: u8
            var i: u8 = 1
            fn main() {
                P[0] = 5
                P[1] = 6
                a = P[1]
                R[2] = 9
                b = P[1]
                Q[0] = (P[1] as u16) + 256 + (P[0] as u16)
                P[i] = P[i] + a
            }
            """);
        Assert.Equal((6, 9), (r.U8("a"), r.U8("b")));
        Assert.Equal((0x0E, 0x01 + 6), (r.Ram.Bytes[0xC000], r.Ram.Bytes[0xC001]));
    }

    [Fact]
    public void Main_waits_for_a_byte_that_a_handler_writes_through_another_pointer()
    {
        var r = Run.Program("""
            import c64
            const FLAGS: ptr u8 = $C000
            const FLAG: ptr u8 = $C003
            var i: u8 = 3
            interrupt fn tick() { FLAGS[i] = 1 }
            fn main() {
                FLAG[0] = 0
                c64.kernal_off()
                c64.set_irq(addr(tick))
                c64.interrupts_on()
                while FLAG[0] == 0 { }
            }
            """, irqEvery: 1000);
        Assert.True(r.Interrupts > 0);
    }

    [Theory]
    [InlineData("var area: [u8; 32] @ $BFF0", "area[16] = 1")]
    [InlineData("var area: [u8; 32] @ $BFF0\nvar i: u8 = 16", "area[i] = 1")]
    [InlineData("var flag: u8 @ $C000", "flag = 1")]
    [InlineData("var hp: ptr u8 = $C000", "hp[0] = 1")]
    [InlineData("", "asm { inc $C000 }")]
    public void Main_waits_for_a_byte_that_a_handler_writes_another_way(string declaration, string write)
    {
        // Memory read through a pointer is volatile (spec 4), and a constant pointer is one.
        var r = Run.Program($$"""
            import c64
            const P: ptr u8 = $C000
            {{declaration}}
            interrupt fn tick() { {{write}} }
            fn main() {
                c64.interrupts_off()
                c64.kernal_off()
                c64.set_irq(addr(tick))
                P[0] = 0
                c64.interrupts_on()
                P[0] = 0
                while P[0] == 0 { }
            }
            """, irqEvery: 1000);
        Assert.True(r.Interrupts > 0);
    }

    [Fact]
    public void Every_read_and_write_in_the_source_happens()
    {
        var r = Run.Program("""
            const P: ptr u8 = $C000
            const W: ptr u16 = $C100
            var a: u8
            var b: u8
            var i: u8 = 2
            var w: u16
            fn main() {
                P[0] = 7
                P[0] = 7
                a = P[0]
                b = P[0]
                a += P[i]
                b += P[i]
                w = W[0]
                w = W[0]
            }
            """);
        var code = Listing.Instructions(r);
        int Count(string instruction) => code.Count(i => i == instruction);
        Assert.Equal((2, 2), (Count("sta $C000"), Count("lda $C000")));
        Assert.Equal(2, Count("lda $C000,x"));
        Assert.Equal((2, 2), (Count("lda $C100"), Count("lda $C100+1")));
    }

    [Fact]
    public void Registers_are_volatile()
    {
        var r = Run.Program("""
            const VIC: ptr u8 = $D000
            fn main() {
                VIC[$20] = 1
                VIC[$20] = 2
                var a: u8 = VIC[$12]
                a = VIC[$12]
                VIC[$21] = a
            }
            """, watch: _ => [0xD020, 0xD012]);
        Assert.Equal(["sta $D020", "sta $D020", "lda $D012", "lda $D012"], Listing.Instructions(r).Where(i => i.Contains("$D020") || i.Contains("$D012")));
    }

    [Fact]
    public void A_loop_over_the_screen_needs_no_zero_page()
    {
        var r = Run.Program("""
            const SCREEN: ptr u8 = $0400
            const COLOR: ptr u8 = $D800
            fn main() {
                for i in 0..40 {
                    SCREEN[i] = i
                    COLOR[i] = 1
                }
            }
            """);
        Assert.Equal(Enumerable.Range(0, 40).Select(i => (byte)i), r.Ram.Bytes.AsSpan(0x400, 40).ToArray());
        Assert.DoesNotContain(r.Result.Variables.Values, v => v.Address < 0x100);
    }
}
