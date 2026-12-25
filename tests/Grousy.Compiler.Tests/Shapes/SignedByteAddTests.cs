namespace Grousy.Compiler.Tests;

/// <summary><c>w += v as i16</c> with v an <c>i8</c>: no temporaries, the sign and the carry go to the high byte with <c>dec</c> and <c>inc</c> (spec 11, Game fixes 1).</summary>
public class SignedByteAddTests
{
    private const string Declarations = """
        struct Thing { x: u16, dx: i8, s: i16 }
        var w: u16
        var g: i16
        var v: i8
        var b: u8
        var t: [u16; 6]
        var vs: [i8; 6]
        linear var l: [i16; 6]
        var o: [Thing; 6]
        struct Wide { x: u16, dx: i8, s: i16, _: [u8; 3] }
        linear var r: [Wide; 6]
        indexed var d: [Thing; 6]
        noinit volatile var hard: [u16; 6]
        noinit volatile var hw: u16
        var i: u8
        var j: u8
        var p: ptr i8 @ zp = addr(vs)
        fn f() -> i8 { return v }

        """;

    private const string Add = "clc|adc W|sta W|bcc L|inc H";

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("w += v as i16 as u16", "lda v|bpl L|dec H|" + Add, "w", "w+1")]
    [InlineData("w += v as u16", "lda v|bpl L|dec H|" + Add, "w", "w+1")]
    [InlineData("g += v as i16", "lda v|bpl L|dec H|" + Add, "g", "g+1")]
    [InlineData("g = g + (v as i16)", "lda v|bpl L|dec H|" + Add, "g", "g+1")]
    [InlineData("g = (v as i16) + g", "lda v|bpl L|dec H|" + Add, "g", "g+1")]
    [InlineData("w += (b as i8) as u16", "lda b|bpl L|dec H|" + Add, "w", "w+1")]
    [InlineData("t[i] += v as u16", "ldx i|lda v|bpl L|dec H|" + Add, "t,x", "t+6,x")]
    [InlineData("o[i].x += o[i].dx as i16 as u16", "ldx i|lda o+12,x|bpl L|dec H|" + Add, "o,x", "o+6,x")]
    [InlineData("o[i].s += o[i].dx as i16", "ldx i|lda o+12,x|bpl L|dec H|" + Add, "o+18,x", "o+24,x")]
    [InlineData("t[i] += vs[j] as u16", "ldx i|ldy j|lda vs,y|bpl L|dec H|" + Add, "t,x", "t+6,x")]
    [InlineData("t[i] += p[j] as u16", "ldx i|ldy j|lda (p),y|bpl L|dec H|" + Add, "t,x", "t+6,x")]
    [InlineData("t[2] += v as u16", "lda v|bpl L|dec H|" + Add, "t+2", "t+8")]
    public void The_shape(string statement, string code, string low, string high)
    {
        var r = Run.Compile(Declarations + $$"""
            fn go() { {{statement}} }
            fn main() { go() }
            """);
        Assert.Equal(code.Replace("W", low).Replace("H", high) + "|rts",
            System.Text.RegularExpressions.Regex.Replace(Listing.Code(r, "go"), @"(bpl|bcc) [^|]+", "$1 L"));
        Assert.DoesNotContain("go._t", r.Listing);
    }

    /// <summary>Every place and every way to reach the byte, for bytes and words at the edges.</summary>
    [Theory]
    [InlineData("w += v as u16")]
    [InlineData("w += f() as u16")]
    [InlineData("w += (v + 0) as i16 as u16")]
    [InlineData("w = w + (v as u16) + 3; w -= 3")]
    [InlineData("w += (w.lo as i8) as u16; w -= (w0.lo as i8) as u16; w += v as u16")]
    [InlineData("hw = w; hw += v as u16; w = hw")]
    [InlineData("t[i] = w; t[i] += v as u16; w = t[i]")]
    [InlineData("t[i] = w; t[i] += f() as u16; w = t[i]")]
    [InlineData("t[i] = w; t[i] += vs[j] as u16; w = t[i]")]
    [InlineData("t[i] = w; t[i] += p[j] as u16; w = t[i]")]
    [InlineData("t[i] = w; t[i] += (vs[j] ^ 0) as u16; w = t[i]")]
    [InlineData("t[i + 1] = w; t[i + 1] += vs[j] as u16; w = t[i + 1]")]
    [InlineData("t[5] = w; t[5] += vs[j] as u16; w = t[5]")]
    [InlineData("l[i] = w as i16; l[i] += v as i16; w = l[i] as u16")]
    [InlineData("o[i].x = w; o[i].dx = v; o[i].x += o[i].dx as u16; w = o[i].x")]
    [InlineData("r[i].x = w; r[i].dx = v; r[i].x += r[i].dx as u16; w = r[i].x")]
    [InlineData("d[i].x = w; d[i].dx = v; d[i].x += d[i].dx as u16; w = d[i].x")]
    [InlineData("hard[i] = w; hard[i] += v as u16; w = hard[i]")]
    [InlineData("for k in 3..4 using Y { t[k] = w; t[k] += vs[j] as u16; w = t[k] }")]
    [InlineData("for k in 2..3 using X { t[k] = w; t[k] += vs[k] as u16; w = t[k] }")]
    [InlineData("for k in 2..3 using X { t[i] = w; t[i] += vs[k] as u16; w = t[i] }")]
    public void The_values(string body)
    {
        int[] words = [0, 1, 0x7F, 0x80, 0xFF, 0x100, 0x7FFF, 0x8000, 0xFF7F, 0xFF80, 0xFFFF], bytes = [0, 1, 127, -1, -128, -127];
        var r = Run.Program(Declarations + $$"""
            data words: [u16; _] = [{{string.Join(", ", words)}}]
            data bytes: [i8; _] = [{{string.Join(", ", bytes)}}]
            var out0: [u16; 11]
            var out1: [u16; 11]
            var out2: [u16; 11]
            var out3: [u16; 11]
            var out4: [u16; 11]
            var out5: [u16; 11]
            var w0: u16
            fn go() { {{body}} }
            fn main() {
                i = 3
                j = 2
                for m in 0..6 {
                    for n in 0..11 {
                        v = bytes[m]
                        vs[2] = v
                        w = words[n]
                        w0 = w
                        go()
                        if m == 0 { out0[n] = w }
                        if m == 1 { out1[n] = w }
                        if m == 2 { out2[n] = w }
                        if m == 3 { out3[n] = w }
                        if m == 4 { out4[n] = w }
                        if m == 5 { out5[n] = w }
                    }
                }
            }
            """, 20_000_000);
        for (int m = 0; m < bytes.Length; m++)
            for (int n = 0; n < words.Length; n++)
            {
                Assert.Equal((bytes[m], words[n], (words[n] + bytes[m]) & 0xFFFF), (bytes[m], words[n], (int)r.U16At($"out{m}", n, 11)));
            }
    }

    /// <summary>A volatile word or element, whose bytes are each read once and written once.</summary>
    [Theory]
    [InlineData("hw += v as u16", "hw", 1)]
    [InlineData("hard[i] += v as u16", "hard", 6)]
    public void A_volatile_place_keeps_its_reads_and_writes(string statement, string name, int high)
    {
        int at = high == 1 ? 0 : 3;
        foreach (int v in new[] { 5, -5 })
        {
            // What the startup code does to that memory (the NES clears all of it) is in both runs.
            var (with, without) = (Go(statement), Go(""));
            foreach (int b in new[] { at, at + high })
                Assert.Equal((1, 1), (with.Log!.Reads(with.Address(name) + b) - without.Log!.Reads(without.Address(name) + b),
                    with.Log.Writes(with.Address(name) + b).Count - without.Log.Writes(without.Address(name) + b).Count));

            Run Go(string body) => Run.Program(Declarations + $$"""
                fn go() { {{body}} }
                fn main() { i = 3; hard[0] = 0; v = {{v}}; go() }
                """, watch: c => [c.Symbols[name] + at, c.Symbols[name] + at + high]);
        }
    }
}
