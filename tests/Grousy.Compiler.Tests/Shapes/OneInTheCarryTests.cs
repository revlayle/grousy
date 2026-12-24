namespace Grousy.Compiler.Tests;

/// <summary>
/// The small shapes of V2 fixes 3 (spec 11): <c>a + b + 1</c>, <c>p += 128</c>, bit 7 by <c>bmi</c> and <c>bpl</c>, a <c>bool</c> from bit 0, the flags
/// of a shift in memory, <c>return flag</c>, and a wait loop with its value in A.
/// </summary>
public class OneInTheCarryTests
{
    private const string Globals = """
        var a: u8
        var b: u8
        var c: u8
        var i: u8
        var t: bool
        var s: i8
        var arr: [u8; 8]
        var flags: [bool; 8]
        var p: ptr u8
        var w: u16
        var z: i16
        var words: [u16; 4]
        volatile var v: u8
        volatile var clock: u8
        volatile var vw: u16

        """;

    private static string Code(string body, string head = "fn go()") =>
        Listing.Code(Run.Compile(Globals + $"{head} {{\n    {body.Replace("; ", "\n    ")}\n}}\nfn main() {{ go() }}\n"), "go");

    [Trait("Shape", "nmos6502")]
    [Theory]
    // The 1 goes in with the carry.
    [InlineData("c = a + b + 1", "lda a|sec|adc b|sta c|rts")]
    [InlineData("c = a + 1 + b", "lda a|sec|adc b|sta c|rts")]
    [InlineData("c = 1 + a + b", "lda a|sec|adc b|sta c|rts")]
    [InlineData("c = a + (b + 1)", "lda a|sec|adc b|sta c|rts")]
    [InlineData("c = a - b - 1", "lda a|clc|sbc b|sta c|rts")]
    [InlineData("c = a - 1 - b", "lda a|clc|sbc b|sta c|rts")]
    [InlineData("c = a - (b + 1)", "lda a|clc|sbc b|sta c|rts")]
    [InlineData("c += a + 1", "lda c|sec|adc a|sta c|rts")]
    [InlineData("c -= a + 1", "lda c|clc|sbc a|sta c|rts")]
    [InlineData("c = arr[i] + a + 1", "ldx i|lda arr,x|sec|adc a|sta c|rts")]
    // The add of $80 turns bit 7 over.
    [InlineData("p += 128", "lda p|eor #$80|sta p|bmi go.inc0|inc p+1|rts")]
    [InlineData("w -= 128", "lda w|eor #$80|sta w|bpl go.dec0|dec w+1|rts")]
    [InlineData("words[2] += 128", "lda words+2|eor #$80|sta words+2|bmi go.inc0|inc words+6|rts")]
    // Bit 7.
    [InlineData("if a < 128 { c = 1 }", "lda a|bmi go.endif0|lda #$01|sta c|rts")]
    [InlineData("if a <= 127 { c = 1 }", "lda a|bmi go.endif0|lda #$01|sta c|rts")]
    [InlineData("if a >= 128 { c = 1 }", "lda a|bpl go.endif0|lda #$01|sta c|rts")]
    [InlineData("if a > 127 { c = 1 }", "lda a|bpl go.endif0|lda #$01|sta c|rts")]
    [InlineData("if 128 > a { c = 1 }", "lda a|bmi go.endif0|lda #$01|sta c|rts")]
    [InlineData("if a & $80 != 0 { c = 1 }", "lda a|bpl go.endif0|lda #$01|sta c|rts")]
    [InlineData("if $80 & a == 0 { c = 1 }", "lda a|bmi go.endif0|lda #$01|sta c|rts")]
    [InlineData("if v & $80 != 0 { c = 1 }", "lda v|bpl go.endif0|lda #$01|sta c|rts")]
    [InlineData("while v < 128 { }", "lda v|bpl go.while0|rts")]
    [InlineData("if a >= 128 { c = 1 } else if a == 0 { c = 2 }", "lda a|bpl go.else1|lda #$01|sta c|rts|bne go.endif2|lda #$02|sta c|rts")]
    // A bool that is bit 0.
    [InlineData("t = a & 1 != 0", "lda a|and #$01|sta t|rts")]
    [InlineData("t = 0 != 1 & arr[i]", "ldx i|lda arr,x|and #$01|sta t|rts")]
    // A shift in memory sets the flags of what it leaves.
    [InlineData("a >>= 1; if a == 0 { c += 1 }", "lsr a|bne go.endif0|inc c|rts")]
    [InlineData("a <<= 2; if a != 0 { c += 1 }", "asl a|asl a|beq go.endif0|inc c|rts")]
    [InlineData("arr[i] >>= 1; if arr[i] == 0 { c += 1 }", "ldx i|lsr arr,x|bne go.endif0|inc c|rts")]
    // The value waited for stays in A.
    [InlineData("var now: u8 = clock; while clock == now { }", "lda clock|cmp clock|beq go.while0|rts")]
    [InlineData("var now: u8 = clock; while now == clock { }", "lda clock|cmp clock|beq go.while0|rts")]
    [InlineData("var now: u8 = clock + 5; while clock != now { }", "lda clock|clc|adc #$05|cmp clock|bne go.while0|rts")]
    [InlineData("while a == vw.lo { }", "lda a|cmp vw|beq go.while0|rts")]
    public void The_shape(string body, string code)
    {
        string Normal(string x) => System.Text.RegularExpressions.Regex.Replace(x, @"go\.[a-z]+\d+", "L");
        Assert.Equal(Normal(code.Replace("|rts|bne", "|jmp L|bne")), Normal(Code(body)));
    }

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("return t", "lda t|cmp #$01|rts")]
    [InlineData("return flags[i]", "ldx i|lda flags,x|cmp #$01|rts")]
    [InlineData("a = 3; return t", "lda #$03|sta a|lda t|cmp #$01|rts")]
    public void Return_a_flag(string body, string code)
    {
        Assert.Equal(code, Code(body, "fn go() -> bool using carry"));
        Assert.Equal(code, Code(body, "fn go() -> bool"));
    }

    /// <summary>What is not the shape keeps its code: another constant, a volatile place, a loop with something in it.</summary>
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("vw += 128", "adc #$80")]
    [InlineData("w += 129", "adc #$81")]
    [InlineData("if a < 127 { c = 1 }", "cmp #$7F")]
    [InlineData("if a & $40 != 0 { c = 1 }", "and #$40")]
    [InlineData("v >>= 1; if v == 0 { c += 1 }", "lda v")]
    [InlineData("var now: u8 = clock; while clock == now { a += 1 }", "sta go.now")]
    [InlineData("var now: u8 = clock; while clock == now { }; b = now", "sta go.now")]
    public void The_cases_that_keep_the_old_code(string body, string part) => Assert.Contains(part, Code(body).Replace("|sta b|", "|sta go.now|"));

    /// <summary>Every byte in a against edge values in b, and 16-bit values around each carry, against C#.</summary>
    [Fact]
    public void Every_value()
    {
        var r = Run.Program(Globals + """
            data BS: [u8; 8] = [0, 1, 2, 127, 128, 129, 254, 255]
            var sums: [u16; 8]
            var count: u8
            fn flag() -> bool using carry { return t }
            fn mix(x: u8) { sums[i] = (sums[i] << 1) + (sums[i] >> 15) + x }
            fn main() {
                for k in 0..=255 {
                    a = k
                    for m in 0..8 {
                        i = m
                        b = BS[m]
                        mix(a + b + 1)
                        mix(a - b - 1)
                        c = a
                        c += b + 1
                        mix(c)
                        c -= a + 1
                        mix(c)
                        w = (a as u16) << 8 | b
                        w += 128
                        mix(w.lo ^ w.hi)
                        z = w as i16
                        z -= 128
                        mix(z.hi)
                        count = 0
                        if a < 128 { count += 1 }
                        if b & $80 != 0 { count += 2 }
                        if (a ^ b) >= 128 { count += 4 }
                        t = a & 1 != 0
                        if flag() { count += 8 }
                        c = a
                        c >>= 1
                        if c == 0 { count += 16 }
                        c = b
                        c <<= 1
                        if c != 0 { count += 32 }
                        mix(count)
                    }
                }
            }
            """, maxCycles: 50_000_000);
        int[] bs = [0, 1, 2, 127, 128, 129, 254, 255];
        for (int m = 0; m < 8; m++)
        {
            int sum = 0, b = bs[m];
            void Mix(int x) => sum = (sum << 1) + (sum >> 15) + (x & 0xFF) & 0xFFFF;
            for (int a = 0; a < 256; a++)
            {
                Mix(a + b + 1); Mix(a - b - 1); Mix(a + b + 1); Mix(b);
                int w = (a << 8 | b) + 128 & 0xFFFF;
                Mix(w & 0xFF ^ w >> 8); Mix(a);
                Mix((a < 128 ? 1 : 0) + (b >= 128 ? 2 : 0) + ((a ^ b) >= 128 ? 4 : 0) + ((a & 1) != 0 ? 8 : 0) + (a >> 1 == 0 ? 16 : 0) + ((b << 1 & 0xFF) != 0 ? 32 : 0));
            }
            Assert.Equal((b, sum), (b, r.U16At("sums", m, 8)));
        }
    }

    /// <summary>
    /// A sum with a term known to be 0 cannot pass 255 by its operands, but with the 1 in the carry it is a subtract, or an add of two
    /// other values, whose carry is not known: the next add sets its own (review V2 fixes 3, finding 1). Every value of a, edge values in b.
    /// </summary>
    [Theory]
    [InlineData("f(0)", "n + (a - b - 1) + 1")]
    [InlineData("f(0)", "n + (a - b - 1) + b")]
    [InlineData("f(0)", "n + (a + b + 1) + 1")]
    [InlineData("f(0)", "n + (a + b + 1) + b")]
    [InlineData("f(0)", "(a - b - 1 + n) + arr[i]")]
    [InlineData("f(0)", "Z + (a - b - 1) + 1")]
    [InlineData("f(0)", "Z + (a + b + 1) + b")]
    [InlineData("f(1)", "n + (a + b) + b")]
    public void The_add_after_it_sets_its_own_carry(string call, string sum)
    {
        var r = Run.Program(Globals + $$"""
            const Z: u8 = 0
            data BS: [u8; 8] = [0, 1, 2, 127, 128, 129, 254, 255]
            var wrong: u16
            var wide: u16
            inline fn f(n: u8) {
                c = {{sum}}
                w = 1000
                w += ({{sum}}) as u16
            }
            fn plain(n: u8) {
                var x: u8 = n
                {{(sum.Contains("a - b - 1") ? "x += a\n    x -= b\n    x -= 1" : sum.Contains("+ 1)") ? "x += a\n    x += b\n    x += 1" : "x += a\n    x += b")}}
                x += {{sum[(sum.LastIndexOf('+') + 2)..]}}
                if c != x { wrong += 1 }
                wide = x
                wide += 1000
                if w != wide { wrong += 1 }
            }
            fn main() {
                arr[3] = 77
                i = 3
                for k in 0..=255 {
                    a = k
                    for m in 0..8 {
                        b = BS[m]
                        {{call}}
                        {{call.Replace("f", "plain")}}
                    }
                }
            }
            """, maxCycles: 50_000_000);
        Assert.Equal(0, r.U16("wrong"));
    }

    /// <summary>A shift by 6 or 7 that shifts out only 0 bits ends in a <c>ror</c> with the carry clear: the add after it has no <c>clc</c>.</summary>
    [Theory]
    [InlineData(1, 7)]
    [InlineData(3, 6)]
    public void An_add_after_a_shift_by_6_or_7(int mask, int count)
    {
        var r = Run.Program(Globals + $$"""
            var sums: [u16; 256]
            fn go() {
                for k in 0..=255 {
                    w = 1000
                    sums[k] = w + ((k & {{mask}}) << {{count}})
                    c = ((k & {{mask}}) << {{count}}) + 5
                    if c != (((k & {{mask}}) << {{count}}) ^ 5) { a += 1 }
                }
            }
            fn main() { go() }
            """);
        Assert.Equal(0, r.U8("a"));
        for (int k = 0; k < 256; k++) Assert.Equal((k, 1000 + ((k & mask) << count)), (k, r.U16At("sums", k, 256)));
    }

    /// <summary>The wait loop reads the clock once before it and once for each test, in that order.</summary>
    [Trait("Platform", "c64")]
    [Theory]
    [InlineData("var now: u8 = clock; while clock == now { }")]
    [InlineData("var now: u8 = clock; while now == clock { }")]
    [InlineData("var now: u8 = clock; while clock != now + 1 { }")]
    public void A_wait_loop_ends_when_the_clock_moves(string body)
    {
        var r = Run.Program(Globals + $$"""
            interrupt fn tick() { clock += 1 }
            fn main() {
                asm {
                    sei
                    lda #tick.lo
                    sta $FFFE
                    lda #tick.hi
                    sta $FFFF
                    cli
                }
                {{body.Replace("; ", "\n    ")}}
                a = clock
                {{body.Replace("var now: u8", "now").Replace("; ", "\n    ")}}
                b = clock
                asm { sei }
            }
            """, irqEvery: 500, watch: p => [p.Symbols["clock"]]);
        Assert.Equal((r.U8("a") + 1) & 0xFF, r.U8("b"));
    }
}
