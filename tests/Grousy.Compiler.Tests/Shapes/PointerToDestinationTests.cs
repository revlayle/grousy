namespace Grousy.Compiler.Tests;

/// <summary>
/// A 16-bit result computed from memory behind a pointer that points at the destination itself (review of Release
/// 0.4.5, finding 1), or from a function that reads the destination: no byte is stored before the old value is read.
/// </summary>
public class PointerToDestinationTests
{
    private const int T = 0x1234, U = 0x12F3, C = 0x47;

    /// <summary>
    /// What is stored, with D the destination, P a pointer to it, B a pointer to its bytes and S a pointer to a struct
    /// at its address, and the value.
    /// </summary>
    private static readonly (string Text, int Value)[] Forms =
    [
        ("u + (P[0] << 8)", U + (T << 8)),
        ("(P[0] << 8) + u", U + (T << 8)),
        ("u - (P[0] << 8)", U - (T << 8)),
        ("u | (P[0] << 8)", U | (T << 8)),
        ("u ^ (P[0] << 8)", U ^ (T << 8)),
        ("u + (P[0] << 9)", U + (T << 9)),
        ("u + (P[i] << 8)", U + (T << 8)),
        ("u + (S.f << 8)", U + (T << 8)),
        ("(c as u16) | (P[0] << 8)", C | (T << 8)),
        ("(u + 1) | (P[0] << 8)", (U + 1) | (T << 8)),
        ("u + (B[0] as u16 << 8)", U + (T << 8)),
        ("P[0] << 8 | P[0] >> 8", T << 8 | T >> 8),
        ("(B[1] as u16) << 1", (T >> 8) << 1),
        ("(B[1] as u16) << 2", (T >> 8) << 2),
        ("(B[1] as u16) << 5", (T >> 8) << 5),
        ("(B[1] as u16) << 7", (T >> 8) << 7),
        ("(B[0] as u16) + (P[0] << 12)", (T & 0xFF) + (T << 12)),
        ("u + (P[0] >> 8)", U + (T >> 8)),
        ("(u + 1) + (P[0] >> 8)", U + 1 + (T >> 8)),
        ("(u + 1) - (P[0] >> 8)", U + 1 - (T >> 8)),
        ("((c as u16) << 3) + B[1]", (C << 3) + (T >> 8)),
        ("(u << 1) + B[1]", (U << 1) + (T >> 8)),
        ("u + P[0]", U + T),
        ("P[0] + u", U + T),
        ("P[0]", T),
        ("P[0] + P[0]", T + T),
        ("(u ^ $1111) - P[0]", (U ^ 0x1111) - T),
        ("D + (P[0] << 8)", T + (T << 8)),
        ("D ^ (P[0] << 1)", T ^ (T << 1)),
        ("u ^ (P[0] << 7)", U ^ (T << 7)),
    ];

    /// <summary>The program for one form: the destination named by <paramref name="dest"/>, and its declarations.</summary>
    private static Run Store(string declarations, string locals, string dest, string address, string expression)
    {
        string value = expression.Replace("D", dest).Replace("P[", "p[").Replace("B[", "b[").Replace("S.", "s.");
        return Run.Program($$"""
            struct F { f: u16 }
            {{declarations}}
            var u: u16 = {{U}}
            var c: u8 = {{C}}
            var i: u8
            var p: ptr u16
            var b: ptr u8
            var s: ptr F
            var result: u16
            fn main() {
                {{locals}}
                p = {{address}} as ptr u16
                b = {{address}} as ptr u8
                s = {{address}} as ptr F
                {{dest}} = {{T}}
                {{dest}} = {{value}}
                result = {{dest}}
            }
            """);
    }

    private static void CheckAll(string declarations, string locals, string dest, string address)
    {
        var wrong = new List<string>();
        foreach (var (text, value) in Forms)
        {
            int got = Store(declarations, locals, dest, address, text).U16("result");
            if (got != (value & 0xFFFF)) wrong.Add($"{text}: ${got:X4}, expected ${value & 0xFFFF:X4}");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {Forms.Length}:\n" + string.Join("\n", wrong));
    }

    [Theory]
    [InlineData("var t: u16", "", "t", "addr(t)")]
    [InlineData("", "var t: u16 = 0", "t", "addr(t)")]
    [InlineData("struct G { pad: u8, w: u16 }\nvar g: G", "", "g.w", "addr(g.w)")]
    public void The_pointer_reads_the_old_value(string declarations, string locals, string dest, string address) =>
        CheckAll(declarations, locals, dest, address);

    [Trait("Platform", "c64")]
    [Fact]
    public void A_fixed_address_is_reached_without_addr() => CheckAll("var t: u16 @ $C200", "", "t", "$C200");

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_destination_that_no_pointer_reaches_keeps_its_code()
    {
        var r = Run.Program("""
            var o: u16 = 7
            var t: u16
            var u: u16
            var p: ptr u16
            fn go() { t = u + (p[0] << 8) }
            fn main() {
                p = addr(o)
                go()
            }
            """);
        Assert.Equal("lda u|sta t|", Listing.Code(r, "go")[..12]);
    }

    [Theory]
    [InlineData("(high() as u16) << 1", (T >> 8) << 1)]
    [InlineData("(high() as u16) << 2", (T >> 8) << 2)]
    [InlineData("(outer() as u16) << 2", (T >> 8) << 2)]
    [InlineData("(copied() as u16) << 2", (T >> 8) << 2)]
    [InlineData("(behind() as u16) << 2", (T >> 8) << 2)]
    [InlineData("(u + 1) + (high() as u16)", U + 1 + (T >> 8))]
    [InlineData("(high() as u16) + (u & (c as u16))", (T >> 8) + (U & C))]
    [InlineData("(u + 1) - (high() as u16)", U + 1 - (T >> 8))]
    [InlineData("((c as u16) << 3) + high()", (C << 3) + (T >> 8))]
    [InlineData("(u + 1) | (word() << 8)", (U + 1) | (T << 8))]
    public void A_function_reads_the_old_value(string expression, int value)
    {
        // behind() reads through a pointer, so t's address is taken only in its program.
        var r = Run.Program($$"""
            var t: u16 = {{T}}
            var u: u16 = {{U}}
            var c: u8 = {{C}}
            var b: ptr u8
            fn high() -> u8 { return t.hi }
            fn outer() -> u8 { return high() }
            inline fn copied() -> u8 { return t.hi }
            fn word() -> u16 { return t }
            fn behind() -> u8 { return b[1] }
            fn main() {
                {{(expression.Contains("behind") ? "b = addr(t) as ptr u8" : "")}}
                t = {{expression}}
            }
            """);
        Assert.Equal(value & 0xFFFF, r.U16("t"));
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_function_that_does_not_read_the_destination_keeps_its_code()
    {
        var r = Run.Program("""
            var t: u16
            var x: u8 = 7
            var calls: u8
            fn f() -> u8 {
                calls += 1
                return x
            }
            fn go() { t = (f() as u16) << 1 }
            fn main() { go() }
            """);
        Assert.Equal(14, r.U16("t"));
        Assert.Equal("lda #$00|sta t+1|jsr f|asl a|rol t+1|sta t|rts", Listing.Code(r, "go"));
    }
}
