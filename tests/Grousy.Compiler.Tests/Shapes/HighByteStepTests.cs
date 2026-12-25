namespace Grousy.Compiler.Tests;

/// <summary>
/// <c>t[i] += 256</c> and <c>o[i].x.hi -= 1</c> on 16-bit elements and fields: <c>inc</c> or <c>dec</c> of the high byte
/// (spec 11, Game fixes 1).
/// </summary>
public class HighByteStepTests
{
    private const string Declarations = """
        struct Thing { hp: u8, x: u16, dx: i8, s: i16 }
        var t: [u16; 6]
        var g: [i16; 6]
        linear var l: [u16; 6]
        var o: [Thing; 6]
        struct Wide { hp: u8, x: u16, dx: i8, s: i16, _: [u8; 2] }
        linear var r: [Wide; 6]
        indexed var d: [Thing; 6]
        var one: Thing
        noinit volatile var v: [u16; 6]
        var i: u8

        """;

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("t[i] += 256", "ldx i|inc t+6,x|rts")]
    [InlineData("t[i] -= 256", "ldx i|dec t+6,x|rts")]
    [InlineData("g[i] -= 256", "ldx i|dec g+6,x|rts")]
    [InlineData("o[i].x -= 256", "ldx i|dec o+12,x|rts")]
    [InlineData("o[i].s += 256", "ldx i|inc o+30,x|rts")]
    [InlineData("o[i].x.hi -= 1", "ldx i|dec o+12,x|rts")]
    [InlineData("o[i].x.hi += 1", "ldx i|inc o+12,x|rts")]
    [InlineData("t[i].hi += 1", "ldx i|inc t+6,x|rts")]
    [InlineData("t[i].lo -= 1", "ldx i|dec t,x|rts")]
    [InlineData("t[2] -= 256", "dec t+8|rts")]
    [InlineData("o[2].x += 256", "inc o+14|rts")]
    [InlineData("one.x -= 256", "dec one+2|rts")]
    [InlineData("l[i] += 256", "lda i|asl a|tax|inc l+1,x|rts")]
    [InlineData("t[i] -= 512", "ldx i|lda t+6,x|sec|sbc #$02|sta t+6,x|rts")]
    [InlineData("t[i] += 768", "ldx i|lda t+6,x|clc|adc #$03|sta t+6,x|rts")]
    // With the index in Y, which inc and dec do not have.
    [InlineData("for k in 0..6 using Y { t[k] -= 256 }", "ldy #$00|lda t+6,y|sec|sbc #$01|sta t+6,y|iny|cpy #$06|bne L|rts")]
    [InlineData("for k in 0..6 using X { t[k] -= 256 }", "ldx #$00|dec t+6,x|inx|cpx #$06|bne L|rts")]
    // Both bytes of a volatile element are read and written.
    [InlineData("v[i] += 256", null)]
    [InlineData("v[2] -= 256", null)]
    public void The_shape(string statement, string? code)
    {
        var r = Run.Compile(Declarations + $$"""
            fn go() { {{statement}} }
            fn main() { go() }
            """);
        if (code is null) Assert.DoesNotMatch("inc |dec ", Listing.Code(r, "go"));
        else Assert.Equal(code, System.Text.RegularExpressions.Regex.Replace(Listing.Code(r, "go"), @"bne [^|]+", "bne L"));
    }

    /// <summary>Each byte of a volatile element is read once and written once.</summary>
    [Theory]
    [InlineData("v[i] += 256")]
    [InlineData("v[i] -= 256")]
    [InlineData("v[3] += 256")]
    [InlineData("for k in 3..4 using Y { v[k] -= 256 }")]
    public void A_volatile_element_keeps_its_reads_and_writes(string statement)
    {
        // What the startup code does to that memory (the NES clears all of it) is in both runs.
        var (with, without) = (Go(statement), Go(""));
        foreach (int at in new[] { 3, 9 })
            Assert.Equal((1, 1), (with.Log!.Reads(with.Address("v") + at) - without.Log!.Reads(without.Address("v") + at),
                with.Log.Writes(with.Address("v") + at).Count - without.Log.Writes(without.Address("v") + at).Count));

        static Run Go(string body) => Run.Program(Declarations + $$"""
            fn go() { {{body}} }
            fn main() { i = 3; v[0] = 0; go() }
            """, watch: c => [c.Symbols["v"] + 3, c.Symbols["v"] + 9]);
    }

    /// <summary>Every layout, with the index in X, in Y, constant and computed: the same as the sum worked out here.</summary>
    [Theory]
    [InlineData("t[I]")]
    [InlineData("g[I]")]
    [InlineData("l[I]")]
    [InlineData("o[I].x")]
    [InlineData("o[I].s")]
    [InlineData("r[I].x")]
    [InlineData("d[I].x")]
    [InlineData("v[I]")]
    public void The_values(string place)
    {
        bool signed = place[0] == 'g' || place.EndsWith(".s");
        int[] starts = [0, 0x00FF, 0x0100, 0x7FFF, 0x8001, 0xFF10];
        string At(string index) => place.Replace("I", index);
        foreach (var (step, by) in new[] { ("+= 256", 256), ("-= 256", -256), ("+= 768", 768), ("-= 512", -512) })
        {
            var r = Run.Program(Declarations + $$"""
                data starts: [u16; 6] = [{{string.Join(", ", starts)}}]
                var out: [u16; 6]
                fn main() {
                    for k in 0..6 { {{At("k")}} = starts[k]{{(signed ? " as i16" : "")}} }
                    for k in 0..6 using X { {{At("k")}} {{step}} }
                    for k in 0..6 using Y { {{At("k")}} {{step}} }
                    for k in 0..6 {
                        i = k
                        {{At("i")}} {{step}}
                        i = k - 1
                        {{At("i + 1")}} {{step}}
                    }
                    {{At("4")}} {{step}}
                    for k in 0..6 { out[k] = {{At("k")}}{{(signed ? " as u16" : "")}} }
                }
                """);
            for (int k = 0; k < 6; k++)
                Assert.Equal((place, step, k, (starts[k] + by * (k == 4 ? 5 : 4)) & 0xFFFF), (place, step, k, (int)r.U16At("out", k, 6)));
        }
    }

    [Theory]
    [InlineData("t[i].hi += 1", 1)]
    [InlineData("t[i].hi -= 1", -1)]
    [InlineData("o[i].x.hi += 1", 1)]
    [InlineData("r[i].x.hi -= 1", -1)]
    [InlineData("d[i].x.hi -= 1", -1)]
    [InlineData("l[i].hi -= 1", -1)]
    public void A_byte_of_an_element(string statement, int by)
    {
        string place = statement[..statement.IndexOf(".hi")];
        foreach (int start in new[] { 0x00FF, 0x0100, 0xFF00, 0xFFFF })
        {
            var r = Run.Program(Declarations + $$"""
                var before: u16
                var out: u16
                var after: u16
                fn main() {
                    i = 3
                    {{place}} = {{start}}
                    {{statement}}
                    out = {{place}}
                    i = 2; before = {{place}}
                    i = 4; after = {{place}}
                }
                """);
            Assert.Equal((start & 0xFF) | ((start >> 8) + by & 0xFF) << 8, r.U16("out"));
            Assert.Equal((0, 0), (r.U16("before"), r.U16("after")));
        }
    }
}
