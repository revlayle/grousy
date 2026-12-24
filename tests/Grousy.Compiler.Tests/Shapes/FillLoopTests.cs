namespace Grousy.Compiler.Tests;

/// <summary>A fill loop's value loaded once, before the loop, and an index loaded straight into Y or X (spec 11, V2 fixes 2).</summary>
public class FillLoopTests
{
    private const string Globals = """
        var a: [u8; 200]
        var b: [u8; 200]
        var v: u8 = 7
        var n: u8 = 20
        var k: u8
        var m: u16
        var p: ptr u8 @ zp
        volatile var hot: u8 = 9

        """;

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("for i in 0..200 { a[i] = v }", "ldx #$00|lda v|sta a,x|inx|cpx #$C8|bne go.for2")]
    [InlineData("for i in 0..200 { a[i] = $20 }", "ldx #$00|lda #$20|sta a,x|inx|cpx #$C8|bne go.for2")]
    [InlineData("for i in 0..100 {\n a[i] = v\n b[i] = v\n }", "ldx #$00|lda v|sta a,x|sta b,x|inx|cpx #$64|bne go.for2")]
    [InlineData("for i in 0..200 using Y { p[i] = x }", "ldy #$00|lda go.x|sta (p),y|iny|cpy #$C8|bne go.for2")]
    [InlineData("for i in 0..200 using Y { p[i] = 7 }", "ldy #$00|lda #$07|sta (p),y|iny|cpy #$C8|bne go.for2")]
    [InlineData("for i in 0..n { if i != 5 { a[i] = v } }", "ldx #$00|cpx n|bcs go.fend0|lda v|cpx #$05|beq go.endif3|sta a,x|inx|cpx n|bne go.for2")]
    [InlineData("for j in 0..3 using X {\n for i in 0..=255 using Y { p[i] = 7 }\n p += 256\n }",
        "ldx #$00|lda #$07|ldy #$00|sta (p),y|iny|bne go.for5|inc p+1|inx|cpx #$03|bne go.for2")]
    public void The_value_is_loaded_once(string loop, string code)
    {
        var r = Run.Compile(Globals + $"fn go(x: u8) {{\n    {loop}\n}}\nfn main() {{\n    p = addr(a)\n    go(3)\n}}\n");
        Assert.Equal(code + "|rts", Listing.Code(r, "go"));
        // Above the label that the first loop comes back to.
        var lines = Listing.Lines(r, "go");
        Assert.InRange(lines.FindIndex(l => l.Contains("  lda ")), 0, lines.FindIndex(l => l.StartsWith("go.for")));
    }

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("for i in 0..200 { a[i] = hot }", "lda hot")]                        // volatile: read each time
    [InlineData("for i in 0..200 using Y { p[i] = v }", "lda v")]                    // p may point to the global
    [InlineData("for i in 0..200 {\n a[i] = m.lo\n m += 1\n }", "lda m")]               // the loop changes it
    [InlineData("p = addr(x)\n    for i in 0..200 using Y { p[i] = x }", "lda go.x")]    // x's address is taken
    [InlineData("for i in 0..200 { b[i] = b[0] }", "lda b")]                         // an element the loop writes
    [InlineData("for i in 0..200 {\n a[i] = v\n f()\n }", "lda v")]                  // a call
    [InlineData("for i in 0..200 {\n a[i] = v\n b[i] = i\n }", "lda v")]             // A changes
    public void The_value_is_loaded_in_the_loop(string loop, string load)
    {
        var r = Run.Compile(Globals + $"fn f() {{ k += 1 }}\nfn go(x: u8) {{\n    {loop}\n}}\nfn main() {{\n    p = addr(a)\n    go(1)\n}}\n");
        var lines = Listing.Lines(r, "go");
        int top = lines.FindIndex(l => l.StartsWith("go.for"));
        Assert.True(top >= 0, string.Join("\n", lines));
        Assert.Contains(lines.Skip(top), l => l.Contains($"  {load} "));
    }

    [Fact]
    public void Loops_store_what_the_source_says()
    {
        var r = Run.Program(Globals + """
            var c: [u8; 200]
            var d: [u8; 200]
            var last: u8
            var passes: u8
            fn fill(q: ptr u8, value: u8, count: u8) {
                for i in 0..count using Y { q[i] = value }
            }
            fn own(q: ptr u8) {
                var x: u8 = 5
                var y: ptr u8 = addr(x)     // x's address is taken: q may be it
                for i in 0..4 {
                    y[i & 0] = x + 1
                    q[i] = x
                }
            }
            fn main() {
                for i in 0..200 { a[i] = v }
                for i in 0..n {
                    b[i] = v
                    if i == 9 { v = 3 }
                }
                p = addr(v)
                for i in 0..1 using Y {
                    p[i] = 8
                    c[i] = v
                }
                fill(addr(c) + 1, 0, 0)
                fill(addr(c) + 1, 17, 199)
                last = 4
                for i in 0..n {
                    if i >= 10 { last = 6 }
                    d[i] = last
                }
                for i in 0..5 {
                    if passes == 3 { break }
                    passes += 1
                    d[i + 100] = 1
                }
                own(addr(d) + 150)
            }
            """);
        for (int i = 0; i < 200; i++) Assert.Equal(7, r.U8("a", i));
        for (int i = 0; i < 20; i++) Assert.Equal((i, i <= 9 ? 7 : 3, i < 10 ? 4 : 6), (i, r.U8("b", i), r.U8("d", i)));
        Assert.Equal(8, r.U8("c", 0));
        for (int i = 1; i < 200; i++) Assert.Equal(17, r.U8("c", i));
        Assert.Equal([1, 1, 1, 0, 0], Enumerable.Range(100, 5).Select(i => (int)r.U8("d", i)));
        Assert.Equal([6, 7, 8, 9], Enumerable.Range(150, 4).Select(i => (int)r.U8("d", i)));
    }

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("v = p[t[k]]", "ldx k|ldy t,x|lda (p),y|sta v")]
    [InlineData("p[t[k]] = v", "ldx k|ldy t,x|lda v|sta (p),y")]
    [InlineData("v = a[t[k]]", "ldx k|ldy t,x|lda a,y|sta v")]
    public void An_index_from_a_table_goes_straight_into_its_register(string statement, string code)
    {
        var r = Run.Compile(Globals + $"data t: [u8; 4] = [3, 1, 0, 2]\nfn go() {{ {statement} }}\nfn main() {{\n    p = addr(b)\n    go()\n}}\n");
        // One index register or the other: what matters is that A is not on the way.
        Assert.DoesNotContain("tay", Listing.Instructions(r, "go"));
        if (!statement.StartsWith("v = a")) Assert.Equal(code + "|rts", Listing.Code(r, "go"));
    }

    [Fact]
    public void Indexes_from_tables_give_the_elements()
    {
        var r = Run.Program(Globals + """
            data t: [u8; 4] = [3, 1, 0, 2]
            var got: [u8; 16]
            fn main() {
                for i in 0..4 { b[i] = i * 16 + 5 }
                p = addr(b)
                for i in 0..4 {
                    k = i
                    got[i] = p[t[k]]
                    got[i + 4] = b[t[k]]
                    var x: u8 = t[k]
                    got[i + 8] = b[x] + x
                    p[t[k] + 10] = k
                    got[i + 12] = b[x + 10]
                }
            }
            """.Replace("i * 16", "(i << 4)"));
        int[] t = [3, 1, 0, 2];
        for (int i = 0; i < 4; i++)
            Assert.Equal((16 * t[i] + 5, 16 * t[i] + 5, 17 * t[i] + 5, i), (r.U8("got", i), r.U8("got", i + 4), r.U8("got", i + 8), r.U8("got", i + 12)));
    }
}
