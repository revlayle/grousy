namespace Grousy.Compiler.Tests;

/// <summary>
/// Arithmetic while the program's assembly has decimal mode on (spec 6.3): <c>adc</c> and <c>sbc</c> give decimal values and
/// <c>x += 2</c> is still two <c>inc</c>s, whatever the optimizer knows (review V2 fixes 4b, finding 1). On a CPU with no decimal
/// mode (the NES's) the same programs give the binary values.
/// </summary>
public class DecimalModeTests
{
    private const string Globals = """
        var a: u8
        var b: u8
        var c: u8
        var n: u8
        asm fn on() {
            sed
        }
        asm fn off() {
            cld
        }

        """;

    private static readonly bool HasDecimalMode = TestTarget.Default.InstructionSet.DecimalMode;

    private static void Check(string more, string body, int[] expected, int[] binary)
    {
        var r = Run.Program(Globals + more + $"fn main() {{\n    {body.Replace("; ", "\n    ")}\n}}\n");
        Assert.Equal(HasDecimalMode ? expected : binary, new int[] { r.U8("b"), r.U8("c") });
    }

    [Theory]
    // A decimal sum is not the binary one after cld, nor the binary one the decimal one after sed.
    [InlineData("a = $19; asm { sed }; b = a + 1; asm { cld }; c = a + 1", 0x20, 0x1A, 0x1A, 0x1A)]
    [InlineData("a = $19; on(); b = a + 1; off(); c = a + 1", 0x20, 0x1A, 0x1A, 0x1A)]
    [InlineData("a = $19; b = a + 1; asm { sed }; c = a + 1; asm { cld }", 0x1A, 0x20, 0x1A, 0x1A)]
    [InlineData("a = $19; asm { sed }; b = a - 10; asm { cld }; c = a - 10", 0x09, 0x0F, 0x0F, 0x0F)]
    [InlineData("a = $19; on(); b = a + 1; c = a + 1; off()", 0x20, 0x20, 0x1A, 0x1A)]
    // On one way only.
    [InlineData("a = $19; if n == 0 { on() }; b = a + 1; off(); c = a + 1", 0x20, 0x1A, 0x1A, 0x1A)]
    [InlineData("a = $19; if n == 0 { asm { sed } }; b = a + 1; asm { cld }; c = a + 1", 0x20, 0x1A, 0x1A, 0x1A)]
    // plp brings it back.
    [InlineData("a = $19; asm { sed; php; cld }; b = a + 1; asm { plp }; c = a + 1; off()", 0x1A, 0x20, 0x1A, 0x1A)]
    // A constant less one with the carry set is not the same decimal sum.
    [InlineData("a = $19; asm { sed }; if a >= 4 { b = a + 16 }; asm { cld }", 0x29, 0, 0x29, 0)]
    [InlineData("a = $19; asm { sed }; if a < $20 { b = a - 16 }; asm { cld }", 0x09, 0, 0x09, 0)]
    // inc does not follow decimal mode.
    [InlineData("a = $18; asm { sed }; a += 2; b = a; asm { cld }", 0x1A, 0, 0x1A, 0)]
    [InlineData("a = $10; asm { sed }; a -= 2; b = a; asm { cld }", 0x0E, 0, 0x0E, 0)]
    // Z after a decimal sum is not that of the value.
    [InlineData("a = $99; asm { sed }; b = a + 1; asm { cld }; if b == 0 { c = 1 }", 0, 1, 0x9A, 0)]
    [InlineData("a = $99; on(); if a + 1 == 0 { c = 1 }; off()", 0, 1, 0, 0)]
    [InlineData("a = $99; on(); if a + 1 != 0 { c = 1 }; off()", 0, 0, 0, 1)]
    // A loop's step is decimal, and its end is still found.
    [InlineData("on(); for i in 0..$25 step 5 { b += 1; c = i }; off()", 5, 0x20, 8, 0x23)]
    [InlineData("on(); for i in 0..=$90 step $10 { b += 1; c = i }; off()", 10, 0x90, 10, 0x90)]
    [InlineData("on(); for i in 0..200 step 50 { b += 1; c = i }; off()", 4, 0x96, 4, 0x96)]
    [InlineData("on(); for i in $90..=0 step -$10 { b += 1; c = i }; off()", 10, 0, 10, 0)]
    [InlineData("on(); for _ in 0..$30 step 5 { b += 1 }; off()", 6, 0, 10, 0)]
    public void Values(string body, int b, int c, int binaryB, int binaryC) => Check("", body, [b, c], [binaryB, binaryC]);

    /// <summary>
    /// A decimal sum passes 99 where the binary one stays below 256, so the add after it, or after a shift of it, needs its <c>clc</c>
    /// (review V2 fixes 4b, second follow-up, finding 1). The expected values are constants: plain code comes from the same code generator.
    /// </summary>
    [Theory]
    [InlineData("a = $79; c = 1; on(); b = (a & $7F) + $30 + c; off()", 0x10, 1, 0xAA, 1)]
    [InlineData("a = $07; c = 1; on(); b = (((a & $07) + $03) << 4) + c; off()", 0x01, 1, 0xA1, 1)]
    // With the 1 of a sum in the carry, below a mask, and in the low byte of a u16 sum.
    [InlineData("a = $79; n = $20; w = $0100; on(); v = w + ((a & $7F) + (n & $3F) + 1) as u16; off(); b = v.lo; c = v.hi", 0x00, 0x01, 0x9A, 0x01)]
    [InlineData("a = $07; c = 1; on(); b = ((((a & $07) + $03) & $1F) << 4) + c; off()", 0x01, 1, 0xA1, 1)]
    [InlineData("a = $79; w = $0100; on(); v = w + ((a & $7F) + $30) as u16; off(); b = v.lo; c = v.hi", 0x09, 0x01, 0xA9, 0x01)]
    // A counter with a decimal step goes to $80, not $7D.
    [InlineData("on(); for i in 0..$82 step 5 { b = (i << 1) + c }; off()", 0x00, 0, 0xFA, 0)]
    public void Carry_of_a_sum(string body, int b, int c, int binaryB, int binaryC) => Check("var w: u16\nvar v: u16\n", body, [b, c], [binaryB, binaryC]);

    /// <summary>
    /// <c>x - v</c> is a subtract, not <c>x + ~v + 1</c>, which is another value in decimal mode (review V2 fixes 4b, third follow-up,
    /// finding 1): v in an expression, in A as a parameter, negated, and in the high byte of a <c>u16</c>.
    /// </summary>
    [Theory]
    [InlineData("a = $20; c = 1; on(); b = a - (c & $0F); off()", 0x19, 1, 0x1F, 1)]
    [InlineData("a = $20; c = 1; on(); b = a - (c & $0F) - 1; off()", 0x18, 1, 0x1E, 1)]
    [InlineData("a = $20; c = 1; on(); a -= (c & $0F); off(); b = a", 0x19, 1, 0x1F, 1)]
    [InlineData("a = $20; c = 1; on(); b = from_a(c); off()", 0x19, 1, 0x1F, 1)]
    [InlineData("s = 1; on(); t = -(s & $0F); off(); b = t as u8", 0x99, 0, 0xFF, 0)]
    [InlineData("a = 1; w = $2034; on(); v = w - (((a & $0F) as u16) << 8); off(); b = v.lo; c = v.hi", 0x34, 0x19, 0x34, 0x1F)]
    public void Subtract_of_an_expression(string body, int b, int c, int binaryB, int binaryC) =>
        Check("var w: u16\nvar v: u16\nvar s: i8\nvar t: i8\nfn from_a(x: u8 using A) -> u8 {\n    return a - x\n}\n", body, [b, c], [binaryB, binaryC]);

    /// <summary>
    /// A sum keeps its grouping, which shows where a digit is above 9 (review V2 fixes 4b, third follow-up, finding 2), and its
    /// constants, whose binary sum may be 1 where the decimal one is not ($80 + $81 is $61).
    /// </summary>
    [Theory]
    [InlineData("a = $11; c = 1; n = $61; on(); b = (a >> 1) + ((c & $03) + (n >> 3)); off()", 0x21, 1, 0x15, 1)]
    [InlineData("a = $12; n = $13; on(); b = a + n + $80 + $81; off()", 0x86, 0, 0x26, 0)]
    [InlineData("a = $0F; n = $0F; on(); b = (a + 1) + n; off()", 0x2B, 0, 0x1F, 0)]
    public void Grouping_of_a_sum(string body, int b, int c, int binaryB, int binaryC) => Check("", body, [b, c], [binaryB, binaryC]);

    /// <summary>With no <c>sed</c> of its own a program keeps the sum with no second <c>clc</c>.</summary>
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("", 1)]
    [InlineData("asm { sed }", 2)]
    public void Only_the_programs_own_sed_costs_the_clc(string own, int decimalClcs)
    {
        var r = Run.Compile("import bcd\nvar a: u8\nvar b: u8\nvar c: u8\nvar s: [u8; 3]\nfn go() {\n    b = (a & $7F) + $30 + c\n}\n"
            + $"fn main() {{\n    {own}\n    go()\n    asm {{ cld }}\n    bcd.inc(addr(s), 3)\n}}\n");
        Assert.Equal(HasDecimalMode ? decimalClcs : 1, Listing.Code(r, "go").Split("clc").Length - 1);
    }

    /// <summary>The arithmetic of <c>asm</c> itself.</summary>
    [Theory]
    [InlineData("a = $19", "sed; lda a; clc; adc #1; sta b; cld", "c = a + 1", 0x20, 0x1A, 0x1A, 0x1A)]
    [InlineData("a = $19", "sed; lda a; sec; sbc #$0A; sta b; cld", "c = a - 10", 0x09, 0x0F, 0x0F, 0x0F)]
    [InlineData("a = $99", "sed; lda a; clc; adc #1; sta b; cld", "if b == 0 { c = 1 }", 0, 1, 0x9A, 0)]
    public void Values_of_assembly(string before, string asm, string after, int b, int c, int binaryB, int binaryC) =>
        Check("", $"{before}; asm {{; {asm}; }}; {after}", [b, c], [binaryB, binaryC]);

    /// <summary>The function with the sum has no <c>sed</c>, nor one it calls: its caller, an <c>inline fn</c> or a generator has it.</summary>
    [Theory]
    [InlineData("fn add() {\n    if a >= 4 { b = a + 16 }\n}\n", "a = $19; on(); add(); off(); c = a + 1", 0x29, 0x1A, 0x29, 0x1A)]
    [InlineData("fn add() {\n    a += 2\n    b = a\n}\n", "a = $18; on(); add(); off()", 0x1A, 0, 0x1A, 0)]
    [InlineData("inline fn turn_on() {\n    asm { sed }\n}\n", "a = $19; turn_on(); if a >= 4 { b = a + 16 }; off()", 0x29, 0, 0x29, 0)]
    [InlineData("const fn turn_on() {\n    emit { sed }\n}\n", "a = $19; asm { turn_on() }; if a >= 4 { b = a + 16 }; off()", 0x29, 0, 0x29, 0)]
    public void Values_in_another_function(string more, string body, int b, int c, int binaryB, int binaryC) => Check(more, body, [b, c], [binaryB, binaryC]);

    /// <summary>The index of the next element is a decimal sum too, not an <c>inx</c> of the register that holds the one before (review V2 fixes 4b, follow-up, finding 1).</summary>
    [Theory]
    [InlineData("i = 3", "b = list[i].attr; far[(i << 2) + 1] -= 5", 0x13, 0x0D)]
    [InlineData("i = 3", "b = list[i].attr; far[(i << 2) + 1] = $FB", 0x13, 0x0D)]
    [InlineData("i = $19", "b = far[i]; far[i + 1] = $FB", 0x20, 0x1A)]
    [InlineData("i = $19", "b = far[i]; far[i + 2] = $FB", 0x21, 0x1B)]
    public void Index_of_the_next_element(string before, string body, int changed, int binary)
    {
        var r = Run.Program($$"""
            struct Spr { y: u8, tile: u8, attr: u8, x: u8 }
            linear var list: [Spr; 16]
            var b: u8
            var i: u8
            var far: [u8; 256]
            fn main() {
                {{before}}
                asm { sed }
                {{body.Replace("; ", "\n    ")}}
                asm { cld }
            }

            """);
        Assert.Equal([HasDecimalMode ? changed : binary], Enumerable.Range(0, 256).Where(k => r.U8("far", k) != 0));
    }

    /// <summary>The library turns decimal mode off again, so a program that uses <c>bcd</c> keeps the shapes.</summary>
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("", "adc #$0F")]
    [InlineData("asm { sed }", "adc #$10")]
    public void Only_the_programs_own_sed_costs_the_shapes(string own, string add)
    {
        var r = Run.Compile("import bcd\nvar a: u8\nvar b: u8\nvar s: [u8; 3]\nfn go() {\n    if a >= 4 { b = a + 16 }\n}\n"
            + $"fn main() {{\n    {own}\n    go()\n    asm {{ cld }}\n    bcd.inc(addr(s), 3)\n}}\n");
        Assert.Contains(HasDecimalMode ? add : "adc #$0F", Listing.Code(r, "go"));
    }

    // The last four stepped an index with inx in decimal mode (review V2 fixes 4b, follow-up).
    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 24), 7039, 7104, 7144, 7447];

    /// <summary>The random programs of <see cref="KnownAgainTests"/>, with decimal mode turned on and off between their statements.</summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_programs_do_what_plain_code_does(int seed) => Run.Program(KnownAgainTests.RandomProgram(seed, decimalMode: true), maxCycles: 20_000_000);
}
