namespace Grousy.Compiler.Tests;

/// <summary>Trees of 16-bit <c>&amp;</c>, <c>|</c>, <c>^</c> and <c>~</c>, a byte at a time in A (spec 11, V2 fixes 1).</summary>
public class BitwiseTreeTests
{
    [Theory]
    [InlineData("t")]
    [InlineData("a")]
    [InlineData("b")]
    public void Trees_against_CSharp(string dest)
    {
        void Check(string expression, Func<int, int, int, int, int> expected)
        {
            WordShapes.Check(dest, expression, expected);
            WordShapes.Check(dest, expression, expected, signed: true);
        }
        Check("((a ^ b) & a) ^ b", (a, b, c, e) => ((a ^ b) & a) ^ b);
        Check("(a & b) | (~a & b)", (a, b, c, e) => (a & b) | (~a & b));
        Check("(a | b) & (a ^ b)", (a, b, c, e) => (a | b) & (a ^ b));
        Check("~(a & ~b)", (a, b, c, e) => ~(a & ~b));
        Check("~a", (a, b, c, e) => ~a);
        WordShapes.Check(dest, "(a & $FF00) | (b & $00FF)", (a, b, c, e) => (a & 0xFF00) | (b & 0xFF));
        Check("(a & $0FF0) ^ (b | $00FF)", (a, b, c, e) => (a & 0x0FF0) ^ (b | 0xFF));
        Check("(a ^ $00FF) & ~b", (a, b, c, e) => (a ^ 0xFF) & ~b);
        Check("a & b & $1234 | $4001", (a, b, c, e) => a & b & 0x1234 | 0x4001);
        Check("(a & b) + 1 ^ a", (a, b, c, e) => ((a & b) + 1) ^ a);
    }

    [Theory]
    [InlineData("t")]
    [InlineData("a")]
    [InlineData("b")]
    public void Terms_of_one_byte_and_bytes_moved(string dest)
    {
        WordShapes.Check(dest, "(a & (c as u16)) | (b & (e as u16))", (a, b, c, e) => (a & c) | (b & e));
        WordShapes.Check(dest, "(a & b) ^ (c as u16)", (a, b, c, e) => (a & b) ^ c);
        WordShapes.Check(dest, "(a ^ b) | (c as u16) << 8", (a, b, c, e) => (a ^ b) | c << 8);
        WordShapes.Check(dest, "a ^ b ^ (b >> 8)", (a, b, c, e) => a ^ b ^ (b >> 8));
        WordShapes.Check(dest, "(a << 8) ^ (b & a)", (a, b, c, e) => (a << 8) ^ (b & a));
        WordShapes.Check(dest, "(f() as u16) ^ (a & b)", (a, b, c, e) => c ^ (a & b));
        WordShapes.Check(dest, "a & ~((c as u16) << 3)", (a, b, c, e) => a & ~(c << 3));
    }

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("d = ((a ^ b) & c) ^ b", "lda a|eor b|and c|eor b|sta d|lda a+1|eor b+1|and c+1|eor b+1|sta d+1")]
    [InlineData("a = ((a ^ b) & c) ^ b", "lda a|eor b|and c|eor b|sta a|lda a+1|eor b+1|and c+1|eor b+1|sta a+1")]
    [InlineData("d = b ^ (c & (a ^ b))", "lda a|eor b|and c|eor b|sta d|lda a+1|eor b+1|and c+1|eor b+1|sta d+1")]
    [InlineData("d = ~a", "lda a|eor #$FF|sta d|lda a+1|eor #$FF|sta d+1")]
    [InlineData("a = (a & $FF00) | (b & $00FF)", "lda b|sta a")]
    [InlineData("d = (a ^ b) & $00FF", "lda a|eor b|sta d|lda #$00|sta d+1")]
    public void The_shape(string statement, string code)
    {
        var r = Run.Program($"var a: u16 = 700\nvar b: u16 = 900\nvar c: u16 = $1234\nvar d: u16\nfn go() {{\n    {statement}\n}}\nfn main() {{ go() }}\n");
        Assert.Equal(code + "|rts", Listing.Code(r, "go"));
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void Two_trees_side_by_side_take_at_most_one_byte_of_memory()
    {
        var r = Run.Program("var a: u16 = 700\nvar b: u16 = 900\nvar c: u16 = $1234\nvar d: u16\nfn go() {\n    d = (a & b) | (c ^ b)\n}\nfn main() { go() }\n");
        Assert.Equal((700 & 900) | (0x1234 ^ 900), r.U16("d"));
        Assert.InRange(r.Result.Variables.Values.Where(v => v.Function == "go").Sum(v => v.Size), 0, 1);
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Volatile_terms_are_each_read_once()
    {
        var r = Run.Program("""
            volatile var a: u16 = $1234
            volatile var b: u16 = $0FF0
            var d: u16
            fn main() { d = (a ^ b) & a }
            """, watch: p => [p.Symbols["a"], p.Symbols["a"] + 1, p.Symbols["b"], p.Symbols["b"] + 1]);
        Assert.Equal((0x1234 ^ 0x0FF0) & 0x1234, r.U16("d"));
    }
}
