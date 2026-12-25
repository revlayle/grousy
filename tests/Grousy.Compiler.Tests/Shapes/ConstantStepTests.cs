namespace Grousy.Compiler.Tests;

/// <summary>A one-byte loop with constant bounds and a step other than 1 and -1 (spec 5.1, 11, V2 fixes 4).</summary>
public class ConstantStepTests
{
    private const string Globals = """
        var a: [u8; 256]
        var b: [u8; 256]
        var v: u8
        var n: u8
        var q: ptr u8

        """;

    private static string Code(string body) =>
        System.Text.RegularExpressions.Regex.Replace(Listing.Code(Run.Compile(Globals + $"fn go() {{\n    {body}\n}}\nfn main() {{ go() }}\n"), "go"), @"go\.[a-z]+\d+", "L");

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("for i in 0..32 step 4 { a[i] = v }", "ldx #$00|lda v|sta a,x|inx|inx|inx|inx|cpx #$20|bne L|rts")]
    [InlineData("for i in 28..=0 step -4 { a[i] = v }", "ldx #$1C|lda v|sta a,x|dex|dex|dex|dex|bpl L|rts")]
    [InlineData("for i in 0..32 step 8 { a[i] = v }", "ldx #$00|lda v|sta a,x|txa|clc|adc #$08|tax|cmp #$20|bne L|rts")]
    // The value after the last is 0 or negative, or past the type's end, where the add's carry is the test.
    [InlineData("for i in 0..256 step 2 { a[i] = v }", "ldx #$00|lda v|sta a,x|inx|inx|bne L|rts")]
    [InlineData("for i in 0..256 step 4 { a[i] = v }", "ldx #$00|lda v|sta a,x|inx|inx|inx|inx|bne L|rts")]
    [InlineData("for i in 0..256 step 16 { a[i] = v }", "ldx #$00|lda v|sta a,x|txa|clc|adc #$10|tax|bne L|rts")]
    [InlineData("for i in 1..=255 step 2 { a[i] = v }", "ldx #$01|lda v|sta a,x|inx|inx|cpx #$01|bne L|rts")]
    [InlineData("for i in 2..=255 step 4 { a[i] = v }", "ldx #$02|lda v|sta a,x|txa|clc|adc #$04|tax|bcc L|rts")]
    [InlineData("for i in 240..=0 step -16 { a[i] = v }", "ldx #$F0|lda v|sta a,x|txa|sec|sbc #$10|tax|bcs L|rts")]
    [InlineData("for i in 20..0 step -4 { a[i] = v }", "ldx #$14|lda v|sta a,x|dex|dex|dex|dex|bne L|rts")]
    [InlineData("for i in 200..=0 step -2 { a[i] = v }", "ldx #$C8|lda v|sta a,x|dex|dex|cpx #$FE|bne L|rts")]
    [InlineData("for i in 128..=0 step -2 { a[i] = v }", "ldx #$80|lda v|sta a,x|dex|dex|bpl L|rts")]
    [InlineData("for i in 30..=10 step -4 { a[i] = v }", "ldx #$1E|lda v|sta a,x|dex|dex|dex|dex|cpx #$06|bne L|rts")]
    [InlineData("for i in -8..8 step 4 { n += 1 }", "ldx #$F8|ldy n|iny|inx|inx|inx|inx|cpx #$08|bne L|sty n|rts")]
    [InlineData("for i in 8..=0 step -4 { q[i] = v }", "ldy #$08|lda v|sta (q),y|dey|dey|dey|dey|bpl L|rts")]
    // A counter that must stay in memory: the same tests.
    [InlineData("for i in 0..32 step 4 {\n v = i\n go2()\n }", "lda #$00|sta go.i|sta v|jsr go2|lda go.i|clc|adc #$04|sta go.i|cmp #$20|bne L|rts")]
    // An outer counter goes in the other register, as with a step of 1.
    [InlineData("for y in 0..32 step 4 {\n for x in 0..10 { a[y] += b[x] }\n }",
        "ldy #$00|ldx #$00|lda a,y|clc|adc b,x|sta a,y|inx|cpx #$0A|bne L|iny|iny|iny|iny|cpy #$20|bne L|rts")]
    [InlineData("for _ in 0..32 step 4 { v += 3 }", "ldx #$08|lda v|clc|adc #$03|sta v|dex|bne L|rts")]
    public void The_shape(string body, string code) => Assert.Equal(code, Code(body + "\n}\nfn go2() {\n    n += 1"));

    public static TheoryData<string> Counters() => ["", " using X", " using Y", "call"];

    /// <summary>Steps of each kind, both ways, between bounds at the edges: the counter takes the values that C#'s loop does.</summary>
    [Theory]
    [MemberData(nameof(Counters))]
    public void The_counter_takes_the_right_values(string counter)
    {
        int[] steps = [2, 3, 4, 5, 8, 16, 63, 100, 126, 127];
        var loops = new List<(int From, int To, bool Inclusive, int Step)>();
        foreach (var (low, high) in new[] { (0, 256), (0, 255), (1, 255), (0, 128), (0, 127), (3, 129), (0, 32), (7, 9), (250, 255), (130, 200), (-128, 127), (-10, 10), (-5, 0), (-100, -3), (0, 100) })
            foreach (int s in steps)
                foreach (bool inclusive in new[] { false, true })
                {
                    if (high == 256 && inclusive) continue;
                    loops.Add((low, high, inclusive, s));
                    if (high < 256) loops.Add((high, low, inclusive, -s));
                }
        foreach (var part in loops.Chunk(40))
        {
            string body = string.Concat(part.Select(l => $"    for i in {l.From}..{(l.Inclusive ? "=" : "")}{l.To} step {l.Step}{(counter == "call" ? "" : counter)} {{ {(counter == "call" ? "add(i as u8)" : "sum += i as u8\n rot = rot ^ (i as u8)\n n += 1")} }}\n    keep()\n"));
            var r = Run.Program($$"""
                var sum: u8
                var rot: u8
                var n: u8
                var at: u8
                var sums: [u8; 40]
                var rots: [u8; 40]
                var counts: [u8; 40]
                fn add(x: u8) {
                    sum += x
                    rot = rot ^ x
                    n += 1
                }
                fn keep() {
                    sums[at] = sum
                    rots[at] = rot
                    counts[at] = n
                    sum = 0
                    rot = 0
                    n = 0
                    at += 1
                }
                fn main() {
                {{body}}
                }
                """);
            for (int k = 0; k < part.Length; k++)
            {
                var (from, to, inclusive, step) = part[k];
                byte sum = 0, rot = 0, count = 0;
                for (int i = from; step > 0 ? inclusive ? i <= to : i < to : inclusive ? i >= to : i > to; i += step) { sum += (byte)i; rot ^= (byte)i; count++; }
                Assert.True((sum, rot, count) == (r.U8("sums", k), r.U8("rots", k), r.U8("counts", k)), $"{part[k]}: {(r.U8("sums", k), r.U8("rots", k), r.U8("counts", k))}, not {(sum, rot, count)}");
            }
        }
    }
}
