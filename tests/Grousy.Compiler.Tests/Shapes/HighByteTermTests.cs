namespace Grousy.Compiler.Tests;

/// <summary>
/// A 16-bit term whose low byte is 0 in <c>+</c>, <c>-</c>, <c>|</c> and <c>^</c> (spec 11, V2 fixes 1): the other side's low
/// byte passes through, and only the high bytes are combined.
/// </summary>
public class HighByteTermTests
{
    private static int Apply(string op, int x, int y) => op switch { "+" => x + y, "-" => x - y, "|" => x | y, _ => x ^ y };

    public static TheoryData<string, int> Shifts()
    {
        var data = new TheoryData<string, int>();
        foreach (var op in new[] { "+", "-", "|", "^" }) for (int k = 8; k <= 15; k++) data.Add(op, k);
        return data;
    }

    [Theory]
    [MemberData(nameof(Shifts))]
    public void A_shifted_byte_or_word(string op, int k)
    {
        foreach (var dest in new[] { "t", "a", "b" })
        {
            WordShapes.Check(dest, $"a {op} (b << {k})", (a, b, c, e) => Apply(op, a, b << k));
            WordShapes.Check(dest, $"a {op} ((c as u16) << {k})", (a, b, c, e) => Apply(op, a, c << k));
            WordShapes.Check(dest, $"(b << {k}) {op} a", (a, b, c, e) => Apply(op, b << k, a));
            WordShapes.Check(dest, $"(a & b) {op} ((c as u16) << {k})", (a, b, c, e) => Apply(op, a & b, c << k));
            WordShapes.Check(dest, $"(a & b) {op} (a << {k})", (a, b, c, e) => Apply(op, a & b, a << k));
        }
        WordShapes.Check("t", $"a {op} (((c + e) as u16) << {k})", (a, b, c, e) => Apply(op, a, ((c + e) & 0xFF) << k));
        WordShapes.Check("t", $"a {op} ((f() as u16) << {k})", (a, b, c, e) => Apply(op, a, c << k));
        WordShapes.Check("a", $"(a ^ b) {op} ((f() as u16) << {k})", (a, b, c, e) => Apply(op, a ^ b, c << k));
        WordShapes.Check("a", $"(c as u16) << {k}", (a, b, c, e) => Apply(op, a, c << k), compound: op + "=");
        WordShapes.Check("a", $"a {op} (b << {k})", (a, b, c, e) => Apply(op, a, b << k), signed: true);
    }

    [Theory]
    [InlineData("+")]
    [InlineData("-")]
    [InlineData("|")]
    [InlineData("^")]
    public void A_masked_high_byte_a_constant_and_two_bytes(string op)
    {
        foreach (var dest in new[] { "t", "a", "b" })
        {
            WordShapes.Check(dest, $"a {op} (b & $FF00)", (a, b, c, e) => Apply(op, a, b & 0xFF00));
            WordShapes.Check(dest, $"a {op} (b & $3C00)", (a, b, c, e) => Apply(op, a, b & 0x3C00));
            WordShapes.Check(dest, $"b {op} (b & $3C00)", (a, b, c, e) => Apply(op, b, b & 0x3C00));
            WordShapes.Check(dest, $"a {op} $4000", (a, b, c, e) => Apply(op, a, 0x4000));
            WordShapes.Check(dest, $"((c as u16) << 8) {op} (e as u16)", (a, b, c, e) => Apply(op, c << 8, e));
            WordShapes.Check(dest, $"((a as u8) as u16) {op} (b << 8)", (a, b, c, e) => Apply(op, a & 0xFF, b << 8));
            WordShapes.Check(dest, $"(e as u16) {op} ((f() as u16) << 8)", (a, b, c, e) => Apply(op, e, c << 8));
            WordShapes.Check(dest, $"(e as u16) {op} (a << 8)", (a, b, c, e) => Apply(op, e, a << 8));
        }
    }

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("t = a + ((c as u16) << 8)", "lda a|sta t|lda a+1|clc|adc c|sta t+1")]
    [InlineData("t = ((c as u16) << 8) + a", "lda a|sta t|lda a+1|clc|adc c|sta t+1")]
    [InlineData("t = a - (b << 8)", "lda a|sta t|lda a+1|sec|sbc b|sta t+1")]
    [InlineData("t = a | (b & $FF00)", "lda a|sta t|lda a+1|ora b+1|sta t+1")]
    [InlineData("a ^= (c as u16) << 8", "lda a+1|eor c|sta a+1")]
    [InlineData("a |= $4000", "lda a+1|ora #$40|sta a+1")]
    [InlineData("t = a + (b << 10)", "lda a|sta t|lda b|asl a|asl a|clc|adc a+1|sta t+1")]
    [InlineData("a -= b << 9", "lda b|asl a|eor #$FF|sec|adc a+1|sta a+1")]
    [InlineData("t = ((c as u16) << 8) | (e as u16)", "lda e|sta t|lda c|sta t+1")]
    [InlineData("b = a + (b << 8)", "lda a+1|clc|adc b|sta b+1|lda a|sta b")]
    public void The_shape(string statement, string code)
    {
        var r = Run.Program($"var t: u16\nvar a: u16 = 700\nvar b: u16 = 900\nvar c: u8 = 3\nvar e: u8 = 5\nfn go() {{\n    {statement}\n}}\nfn main() {{ go() }}\n");
        Assert.Equal(code + "|rts", Listing.Code(r, "go"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Volatile_values_keep_the_code_that_reads_and_writes_each_byte_once()
    {
        var r = Run.Program("""
            volatile var v: u16 = $1234
            volatile var w: u16 = $0203
            var t: u16
            var s: u16
            fn main() {
                t = v + (w << 8)
                s = t
                v = s + (t << 8)
            }
            """, watch: p => [p.Symbols["v"], p.Symbols["v"] + 1, p.Symbols["w"], p.Symbols["w"] + 1]);
        Assert.Equal((0x1234 + 0x0300) & 0xFFFF, r.U16("t"));
        Assert.Equal((r.U16("t") + (r.U16("t") << 8)) & 0xFFFF, r.U16("v"));
    }
}
