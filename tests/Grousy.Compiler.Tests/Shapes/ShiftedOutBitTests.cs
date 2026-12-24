namespace Grousy.Compiler.Tests;

/// <summary>A bit that a shift moved into the carry, tested there (spec 11, V2 fixes 3).</summary>
public class ShiftedOutBitTests
{
    private const string Globals = """
        var x: u8
        var y: u8
        var i: u8
        var a: [u8; 8]
        var s: i8
        var hits: u8
        volatile var v: u8
        fn touch() { y += 1 }

        """;

    private static CompileResult Go(string body) =>
        Run.Compile(Globals + $"fn go() {{\n    {body.Replace("; ", "\n    ")}\n}}\nfn main() {{ go() }}\n");

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("var old: u8 = x; x = old >> 1; if old & 1 != 0 { hits += 1 }", "lsr x|bcc go.endif0|inc hits|rts")]
    [InlineData("var old: u8 = x; x >>= 1; if old & 1 != 0 { hits += 1 }", "lsr x|bcc go.endif0|inc hits|rts")]
    [InlineData("var old: u8 = x; x >>= 1; if old & 1 == 0 { hits += 1 }", "lsr x|bcs go.endif0|inc hits|rts")]
    [InlineData("var old: u8 = x; x <<= 1; if old & $80 != 0 { hits += 1 }", "asl x|bcc go.endif0|inc hits|rts")]
    [InlineData("var old: u8 = x; x = old << 1; if old >= 128 { hits += 1 }", "asl x|bcc go.endif0|inc hits|rts")]
    [InlineData("var old: u8 = x; x = old << 1; if old & $80 == 0 { hits += 1 }", "asl x|bcs go.endif0|inc hits|rts")]
    [InlineData("var b: bool = x & 1 != 0; x >>= 1; if b { hits += 1 }", "lsr x|bcc go.endif0|inc hits|rts")]
    [InlineData("var old: u8 = x; x = old >> 1; var b: bool = old & 1 != 0; if b { hits += 1 }", "lsr x|bcc go.endif0|inc hits|rts")]
    [InlineData("var old: u8 = x; x = old >> 1; var b: bool = old & 1 != 0; y = 3; if !b { hits += 1 }", "lsr x|lda #$03|sta y|bcs go.endif0|inc hits|rts")]
    [InlineData("var old: u8 = a[i]; a[i] = old >> 1; if old & 1 != 0 { hits += 1 }", "ldx i|lsr a,x|bcc go.endif0|inc hits|rts")]
    // What the shift made is kept over instructions that leave the carry alone.
    [InlineData("var old: u8 = x; x = old >> 1; y = 7; if old & 1 != 0 { hits += 1 }", "lsr x|lda #$07|sta y|bcc go.endif0|inc hits|rts")]
    [InlineData("var old: u8 = x; x = old >> 1 | $80; if old & 1 != 0 { hits += 1 }", "lda x|lsr a|ora #$80|sta x|bcc go.endif0|inc hits|rts")]
    // Both ways to the test leave the same bit in the carry.
    [InlineData("var old: u8 = x; x = old >> 1; if y == 0 { hits += 1 }; if old & 1 != 0 { hits += 1 }", "lsr x|lda y|bne go.endif0|inc hits|bcc go.endif1|inc hits|rts")]
    public void The_shape(string body, string code) => Assert.Equal(code, Listing.Code(Go(body), "go"));

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_bit_reader()
    {
        var r = BitReader();
        // From the shift to the test: 14 bytes with bits in zero page, and lsr 5 + bne 3 + bcc 2 cycles in the usual case.
        Assert.Matches(@"^lsr bits\|bne read\.endif\d\|jsr next\|lsr a\|ora #\$80\|sta bits\|bcc read\.endif\d\|lda #\$03\|rts", Listing.Code(r, "read"));
    }

    private static Run BitReader()
    {
        var r = Run.Program("""
            data S: [u8; 5] = [$A5, $00, $FF, $80, $01]
            var bits: u8 @ zp
            var at: u8
            var got: [u8; 40]
            fn next() -> u8 {
                at += 1
                return S[at - 1]
            }
            fn read() -> u8 {
                var now: u8 = bits
                bits = now >> 1
                if bits == 0 {
                    now = next()
                    bits = now >> 1 | $80
                }
                if now & 1 != 0 { return 3 }
                return 5
            }
            fn main() {
                bits = 1
                for i in 0..40 { got[i] = read() }
            }
            """);
        int[] source = [0xA5, 0x00, 0xFF, 0x80, 0x01];
        for (int k = 0; k < 40; k++) Assert.Equal((source[k / 8] >> k % 8 & 1) != 0 ? 3 : 5, r.U8("got", k));
        return r;
    }

    /// <summary>The bit is not the one in the carry, or the carry may have changed: the test stays a test.</summary>
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("x >>= 1; if x & 1 != 0 { hits += 1 }", "and #$01")]
    [InlineData("x <<= 1; if x & 1 != 0 { hits += 1 }", "and #$01")]
    [InlineData("var old: u8 = x; x >>= 1; if old & 2 != 0 { hits += 1 }", "and #$02")]
    [InlineData("var old: u8 = x; x <<= 1; if old & 1 != 0 { hits += 1 }", "and #$01")]
    [InlineData("var old: i8 = s; s = old >> 1; if old & 1 != 0 { hits += 1 }", "and #$01")]
    [InlineData("var old: u8 = x; x >>= 1; touch(); if old & 1 != 0 { hits += 1 }", "and #$01")]
    [InlineData("var old: u8 = x; x >>= 1; y += 3; if old & 1 != 0 { hits += 1 }", "and #$01")]
    [InlineData("var old: u8 = x; x >>= 1; if y < 9 { hits += 1 }; if old & 1 != 0 { hits += 1 }", "and #$01")]
    [InlineData("var old: u8 = x; x >>= 1; if y == 0 { x >>= 1 }; if old & 1 != 0 { hits += 1 }", "and #$01")]
    [InlineData("var old: u8 = x; x >>= 1; if y == 0 { old = y }; if old & 1 != 0 { hits += 1 }", "and #$01")]
    [InlineData("var old: u8 = x; x >>= 1; old = y; if old & 1 != 0 { hits += 1 }", "and #$01")]
    [InlineData("v >>= 1; if v & 1 != 0 { hits += 1 }", "and #$01")]
    public void The_cases_that_keep_the_test(string body, string mask) => Assert.Contains(mask, Listing.Instructions(Go(body), "go"));

    [Fact]
    public void A_volatile_variable_is_read_and_written_as_the_source_says()
    {
        var r = Run.Program(Globals + """
            fn main() {
                v = 3
                var old: u8 = v
                v = old >> 1
                if old & 1 != 0 { hits += 1 }
                if v & 1 != 0 { hits += 1 }
                v >>= 1
                if v & 1 != 0 { hits += 8 }
            }
            """, watch: p => [p.Symbols["v"]]);
        Assert.Equal(2, r.U8("hits"));
        Assert.Equal(4, r.Log!.Reads(r.Address("v")));
    }

    /// <summary>Every value of a byte, for each form of the test and each way the carry may be lost.</summary>
    [Theory]
    [InlineData("var old: u8 = x; x = old >> 1; if old & 1 != 0 { hits = 1 }", 1)]
    [InlineData("var old: u8 = x; x = old >> 1; if old & 1 == 0 { hits = 1 } else { hits = 2 }", 2)]
    [InlineData("var old: u8 = x; x <<= 1; if old & $80 != 0 { hits = 1 }", 3)]
    [InlineData("var old: u8 = x; x <<= 1; if old < 128 { hits = 1 }", 4)]
    [InlineData("x >>= 1; if x & 1 != 0 { hits = 1 }", 5)]
    [InlineData("var b: bool = x & 1 != 0; x >>= 1; if b { hits = 1 }", 1)]
    [InlineData("var b: bool = x & 1 != 0; x >>= 1; touch(); if b { hits = 1 }", 1)]
    [InlineData("var old: u8 = x; x >>= 1; if x == 0 { old = 1; x = 0 }; if old & 1 != 0 { hits = 1 }", 6)]
    [InlineData("var old: u8 = x; x >>= 1; if x > 60 { x = old >> 1 }; if old & 1 != 0 { hits = 1 }", 1)]
    [InlineData("var old: u8 = x; while old & 1 != 0 { hits += 1; x = old >> 1; old = x }", 7)]
    [InlineData("var old: u8 = x; x >>= 1; if old & 1 != 0 { hits = old }", 8)]
    public void Every_value(string body, int form)
    {
        var r = Run.Program(Globals + $$"""
            var xs: [u8; 256]
            var hs: [u8; 256]
            fn go() {
                {{body.Replace("; ", "\n    ")}}
            }
            fn main() {
                for k in 0..=255 {
                    x = k
                    hits = 0
                    go()
                    xs[k] = x
                    hs[k] = hits
                }
            }
            """);
        for (int k = 0; k < 256; k++)
        {
            int ones = 0;
            while ((k >> ones & 1) != 0) ones++;
            int half = k >> 1, twice = k * 2 & 0xFF;
            var (x, h) = form switch
            {
                1 => (half, k & 1),
                2 => (half, 1 + (k & 1)),
                3 => (twice, k >> 7),
                4 => (twice, k < 128 ? 1 : 0),
                5 => (half, k >> 1 & 1),
                6 => (half, half == 0 ? 1 : k & 1),
                7 => (k >> ones, ones),
                _ => (half, (k & 1) != 0 ? k : 0),
            };
            Assert.Equal((k, x, h), (k, r.U8("xs", k), r.U8("hs", k)));
        }
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 24)];

    /// <summary>
    /// Random functions of shifts, tests of bits, steps and stores with branches and a loop, compared by <see cref="Run"/>
    /// with the same program without the optimizer.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_shifts_and_tests_give_what_the_plain_code_gives(int seed)
    {
        var random = new Random(seed);
        string Pick(params string[] of) => of[random.Next(of.Length)];
        string Var() => Pick("x", "y", "old", "a[i]", "w.lo", "w.hi");
        string Condition() => Pick($"{Var()} & 1 != 0", $"{Var()} & 1 == 0", $"{Var()} & $80 != 0", $"{Var()} < 128", $"{Var()} >= 128", "b", "!b", $"{Var()} == 0", $"{Var()} < {Var()}");
        string Statement(int depth, string indent)
        {
            int kind = random.Next(depth > 2 ? 6 : 10);
            string inner = indent + "    ";
            return indent + kind switch
            {
                0 => $"old = {Var()}",
                1 or 2 => $"{Var()} {Pick(">>=", "<<=")} {Pick("1", "1", "1", "2")}",
                3 => $"{Var()} = {Pick("old", "x")} {Pick(">> 1", "<< 1", ">> 1 | $80", ">> 1 | 1")}",
                4 => $"b = {Pick("old", "x", "y")} & {Pick("1", "$80")} != 0",
                5 => Pick("hits += 1", "w >>= 1", "w <<= 1", "y ^= 5", "i = old & 7", "y = old", "touch()"),
                6 or 7 => $"if {Condition()} {{\n{Block(depth + 1, inner)}{indent}}}",
                8 => $"if {Condition()} {{\n{Block(depth + 1, inner)}{indent}}} else {{\n{Block(depth + 1, inner)}{indent}}}",
                _ => $"for _ in 0..{random.Next(2, 5)} {{\n{Block(depth + 1, inner)}{indent}}}",
            } + "\n";
        }
        string Block(int depth, string indent) => string.Concat(Enumerable.Range(0, random.Next(1, 5)).Select(_ => Statement(depth, indent)));
        string functions = string.Concat(Enumerable.Range(0, 4).Select(f =>
            $"fn go{f}(o: u8) -> u8 {{\n    var old: u8 = o\n    var b: bool = false\n{Block(0, "    ")}{Block(0, "    ")}{Block(0, "    ")}    if b {{ old ^= 85 }}\n    return old\n}}\n"));
        Run.Program(Globals + "var w: u16\n" + functions + """
            var sums: [u16; 64]
            fn main() {
                for t in 0..64 {
                    x = t << 2 | t >> 5
                    y = t ^ $81
                    i = t & 7
                    w = (x as u16) << 8 | y
                    for k in 0..8 { a[k] = (k << 5) + t }
                    var r: u8 = go0(t)
                    r ^= go1(x)
                    r += go2(y)
                    r ^= go3(r)
                    var sum: u16 = w + r
                    for k in 0..8 { sum = (sum << 1) + a[k] }
                    sums[t] = sum + x + y + hits
                }
            }
            """, maxCycles: 20_000_000);
    }
}
