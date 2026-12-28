namespace Grousy.Compiler.Tests;

/// <summary>
/// <c>addr()</c> of a variable at a fixed address is the number it is (spec 11, decision 2026-12-27): a byte that a register
/// already holds is not loaded again.
/// </summary>
[Trait("Platform", "c64")]
public class AddressOfFixedTests
{
    private const string Globals = """
        struct Thing { hp: u8, x: u16 }
        var one: [u8; 1024] @ $C000
        volatile var two: [u8; 1024] @ $C400
        var words: [u16; 4] @ $C810
        var thing: Thing @ $C8FF
        var p: ptr u8
        var q: ptr u8
        var w: u16
        fn take(a: ptr u8, b: ptr u8) {
            p = a
            q = b
        }
        asm fn regs(a: ptr u8 using XY) {
            stx p
            sty p+1
        }

        """;

    private static CompileResult Go(string body) => Run.Compile(Globals + $"fn go() {{\n{body}\n}}\nfn main() {{\n    go()\n    take(p, q)\n    regs(p)\n    w = 1\n}}\n", platform: Targets.C64);

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("p = addr(two)", "lda #$00|sta p|lda #$C4|sta p+1|rts")]
    [InlineData("p = addr(thing.x) as ptr u8", "lda #$00|sta p|lda #$C9|sta p+1|rts")]
    [InlineData("p = addr(one) + 40", "lda #$28|sta p|lda #$C0|sta p+1|rts")]
    [InlineData("p = addr(one) - 1", "lda #$FF|sta p|lda #$BF|sta p+1|rts")]
    public void The_shape(string statement, string code) => Assert.Equal(code, Listing.Code(Go(statement), "go"));

    /// <summary>Two addresses with the same low byte, and other uses: the code is the code of the numbers.</summary>
    [Theory]
    [InlineData("p = addr(one)\nq = addr(two)", "p = $C000 as ptr u8\nq = $C400 as ptr u8")]
    [InlineData("p = addr(one) + 40\nq = addr(two) + 40", "p = $C028 as ptr u8\nq = $C428 as ptr u8")]
    [InlineData("p = addr(thing.x) as ptr u8\nq = addr(two)", "p = $C900 as ptr u8\nq = $C400 as ptr u8")]
    [InlineData("take(addr(one), addr(two))", "take($C000 as ptr u8, $C400 as ptr u8)")]
    [InlineData("regs((addr(words) as ptr u8) + 2)", "regs($C812 as ptr u8)")]
    [InlineData("w = addr(words)", "w = $C810")]
    [InlineData("w += addr(words) as u16", "w += $C810")]
    [InlineData("if w == addr(one) as u16 { p = addr(two) }", "if w == $C000 { p = $C400 as ptr u8 }")]
    public void The_code_is_the_code_of_the_number(string address, string number) =>
        Assert.Equal(Listing.Code(Go(number), "go"), Listing.Code(Go(address), "go"));

    [Fact]
    public void The_value()
    {
        var r = Run.Program(Globals + """
            var got: [u16; 6]
            fn main() {
                got[0] = addr(one)
                got[1] = addr(two)
                got[2] = addr(thing.x)
                got[3] = (addr(words) as u16) + 300
                got[4] = (addr(two) as u16) - 1
                take(addr(one), addr(two))
                p[0] = 7
                (q + 1000)[23] = 8
                regs((addr(thing) as ptr u8) + 1)
                got[5] = p as u16
            }
            """, platform: Targets.C64);
        Assert.Equal([0xC000, 0xC400, 0xC900, 0xC93C, 0xC3FF, 0xC900], Enumerable.Range(0, 6).Select(i => (int)r.U16At("got", i, 6)));
        Assert.Equal((7, 8), (r.Ram.Bytes[0xC000], r.Ram.Bytes[0xC7FF]));
    }
}
