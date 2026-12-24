namespace Grousy.Compiler.Tests;

/// <summary>
/// Places whose address is known at compile time (V2 fixes 2): a constant pointer or <c>addr(x)</c> plus a constant (spec 3.4,
/// 11), and <c>inc</c> / <c>dec</c> for one byte there (spec 11).
/// </summary>
public class KnownAddressTests
{
    private const string Globals = """
        const P: ptr u8 = $C3F0
        const LAST: ptr u8 = $FFFF
        struct Thing { hp: u8, x: u16 }
        var a: [u8; 4] = [255, 0, 7, 128]
        var words: [u16; 3] = [255, 256, 65535]
        var things: [Thing; 3]
        linear var records: [Thing; 3]
        var one: Thing
        var w: u16 = $12FF
        var p: ptr u8
        var i: u8
        fn take(q: ptr u8) { p = q }
        asm fn regs(q: ptr u8 using XY) { rts }

        """;

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("p = P + 40", "lda #$18|sta p|lda #$C4|sta p+1")]
    [InlineData("p = P - 1", "lda #$EF|sta p|lda #$C3|sta p+1")]
    [InlineData("p = 16 + P", "lda #$00|sta p|lda #$C4|sta p+1")]
    [InlineData("p = LAST + 2", "lda #$01|sta p|lda #$00|sta p+1")]                 // wraps, as at run time
    [InlineData("p = addr(a) + 3", "lda #(a+3).lo|sta p|lda #(a+3).hi|sta p+1")]
    [InlineData("p = addr(words) - 300 + 1", "lda #(words-299).lo|sta p|lda #(words-299).hi|sta p+1")]
    [InlineData("w = (addr(a) as u16) + 300", "lda #(a+300).lo|sta w|lda #(a+300).hi|sta w+1")]
    [InlineData("take(P + 40)", "lda #$18|sta take.q|lda #$C4|sta take.q+1")]
    [InlineData("take(addr(a) + 1)", "lda #(a+1).lo|sta take.q|lda #(a+1).hi|sta take.q+1")]
    [InlineData("regs(P + 40)", "ldx #$18|ldy #$C4")]
    [InlineData("a[2] += 1", "inc a+2")]
    [InlineData("a[2] -= 1", "dec a+2")]
    [InlineData("w.lo += 1", "inc w")]
    [InlineData("w.hi -= 1", "dec w+1")]
    [InlineData("things[2].hp -= 1", "dec things+2")]
    [InlineData("records[2].hp += 1", "inc records+6")]
    [InlineData("words[1].hi += 1", "inc words+4")]
    [InlineData("P[3] += 1", "inc $C3F3")]
    [InlineData("words[1] += 1", "inc words+1|bne go.inc0|inc words+4")]
    [InlineData("words[1] -= 1", "lda words+1|bne go.dec0|dec words+4|dec words+1")]
    [InlineData("things[1].x += 1", "inc things+4|bne go.inc0|inc things+7")]
    public void The_shape(string statement, string code)
    {
        var r = Run.Compile(Globals + $"fn go() {{ {statement} }}\nfn main() {{\n    go()\n    take(p)\n    regs(p)\n}}\n");
        string end = statement.StartsWith("take") ? Listing.LastCall(r, "go", "take") : statement.StartsWith("regs") ? Listing.LastCall(r, "go", "regs") : "|rts";
        Assert.Equal(code + end, Listing.Code(r, "go"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_constant_pointer_moved_by_a_constant_is_a_constant()
    {
        var r = Run.Program("""
            const SCREEN: ptr u8 = $C000
            const COLORS: ptr u8 = SCREEN + 800
            const BACK: ptr u8 = COLORS - 801
            const FIRST = 40 + SCREEN
            const WORDS: ptr u16 = SCREEN as ptr u16 + 6
            const ABOVE: bool = COLORS > SCREEN
            var p: ptr u8 = SCREEN + 256
            var n: u8
            fn main() {
                COLORS[1] = 9
                BACK[2] = 8
                FIRST[0] = 7
                WORDS[1] = $1234
                p[0] = 6
                if ABOVE { n = 1 }
            }
            """);
        byte[] m = r.Ram.Bytes;
        Assert.Equal((9, 8, 7, 0x34, 0x12, 6, 1), (m[0xC321], m[0xC001], m[0xC028], m[0xC008], m[0xC009], m[0xC100], r.U8("n")));
    }

    [Fact]
    public void An_address_the_assembler_fills_in_is_not_the_value_of_a_const() =>
        Expect.Error("var x: u8\nconst C: ptr u8 = addr(x) + 40\nfn main() { C[0] = 1 }\n", 2, 27, "The value of 'C' is not known at compile time. Use numbers and constants, or a var for a value computed at run time");

    [Trait("Platform", "c64")]
    [Fact]
    public void Steps_of_bytes_and_words_wrap()
    {
        int[] words = [0, 255, 256, 0x7FFF, 0xFF00, 0xFFFF];
        foreach (int v in words)
        {
            var r = Run.Program(Globals + $$"""
                var up: [u16; 3]
                var down: [u16; 3]
                fn main() {
                    up[1] = {{v}}
                    up[1] += 1
                    down[1] = {{v}}
                    down[1] -= 1
                    things[2].x = {{v}}
                    things[2].x += 1
                    records[2].x = {{v}}
                    records[2].x -= 1
                    a[0] += 1
                    a[1] -= 1
                    a[2] += 1
                    a[3] -= 1
                    w.lo += 1
                    w.hi -= 1
                    one.x = {{v}}
                    one.x.lo += 1
                    P[0] = 255
                    P[0] += 1
                }
                """);
            Assert.Equal(((v + 1) & 0xFFFF, (v - 1) & 0xFFFF), (r.U16At("up", 1, 3), r.U16At("down", 1, 3)));
            Assert.Equal([0, 255, 8, 127], Enumerable.Range(0, 4).Select(k => (int)r.U8("a", k)));
            Assert.Equal(0x1100, r.U16("w"));
            Assert.Equal((v & 0xFF00 | (v + 1) & 0xFF, 0), (r.Ram.Bytes[r.Address("one") + 1] | r.Ram.Bytes[r.Address("one") + 2] << 8, (int)r.Ram.Bytes[0xC3F0]));
            int things = r.Address("things"), records = r.Address("records");
            Assert.Equal((v + 1) & 0xFFFF, r.Ram.Bytes[things + 5] | r.Ram.Bytes[things + 8] << 8);
            Assert.Equal((v - 1) & 0xFFFF, r.Ram.Bytes[records + 7] | r.Ram.Bytes[records + 8] << 8);
        }
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_volatile_word_reads_and_writes_each_byte_once()
    {
        // inc / bne / inc would leave the high byte out, so the element keeps the add (spec 4).
        var r = Run.Program("volatile var v: [u16; 2] = [255, 7]\nfn main() { v[0] += 1 }\n", watch: p => [p.Symbols["v"], p.Symbols["v"] + 2]);
        Assert.Equal(256, r.U16At("v", 0, 2));
        Assert.DoesNotContain(Listing.Instructions(r), i => i.StartsWith("inc"));
    }
}
