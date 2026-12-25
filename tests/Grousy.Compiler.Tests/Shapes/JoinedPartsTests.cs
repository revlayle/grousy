namespace Grousy.Compiler.Tests;

/// <summary>Sums of three or more parts that each need A, with one temporary (spec 11, V2 fixes 4).</summary>
public class JoinedPartsTests
{
    private const string Globals = """
        var a: u8
        var b: u8
        var c: u8
        var d: u8
        var r: u8
        var log: u8
        var arr: [u8; 8]
        volatile var v: u8
        fn f(n: u8) -> u8 {
            log = (log << 1) + n
            return n + a
        }

        """;

    private static Run Go(string body) => Run.Program(Globals + $"fn go() {{\n    {body}\n}}\nfn main() {{\n    a = $93\n    b = $5E\n    c = $C7\n    d = 3\n    v = $2D\n    arr[3] = $71\n    go()\n}}\n", watch: p => [p.Symbols["v"]]);

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("r = (a << 1) | (b >> 1) | (c << 2)", "lda a|asl a|sta T|lda b|lsr a|ora T|sta T|lda c|asl a|asl a|ora T|sta r|rts")]
    [InlineData("r = (a << 1) ^ ((b >> 1) ^ (c << 2))", "lda a|asl a|sta T|lda b|lsr a|eor T|sta T|lda c|asl a|asl a|eor T|sta r|rts")]
    [InlineData("r = (a << 1) + (b >> 1) + (c << 2)", "lda a|asl a|sta T|lda b|lsr a|clc|adc T|sta T|lda c|asl a|asl a|clc|adc T|sta r|rts")]
    [InlineData("r = (a << 1) + (b >> 1) + (c << 2) + 1", "lda a|asl a|sta T|lda b|lsr a|sec|adc T|sta T|lda c|asl a|asl a|clc|adc T|sta r|rts")]
    [InlineData("r = ((a | 1) & (b | 2)) & (c | 4)", "lda a|ora #$01|sta T|lda b|ora #$02|and T|sta T|lda c|ora #$04|and T|sta r|rts")]
    // What A need not hold goes in as an operand.
    [InlineData("r = (a << 1) | d | (b >> 1) | arr[3] | (c << 2)", "lda a|asl a|ora d|ora arr+3|sta T|lda b|lsr a|ora T|sta T|lda c|asl a|asl a|ora T|sta r|rts")]
    // Two such parts are as they were.
    [InlineData("r = (a << 1) | (b >> 1)", "lda b|lsr a|sta T|lda a|asl a|ora T|sta r|rts")]
    public void The_shape(string body, string code) =>
        Assert.Equal(code, System.Text.RegularExpressions.Regex.Replace(Listing.Code(Go(body), "go"), @"go\._t\d+", "T"));

    /// <summary>Parts that call a function or read volatile memory run in the order written (spec 5).</summary>
    [Fact]
    public void Calls_and_volatile_reads_keep_their_order()
    {
        var r = Go("r = f(1) ^ (b >> 1) ^ f(2) ^ f(5) ^ v");
        Assert.Equal((byte)(0x94 ^ 0x2F ^ 0x95 ^ 0x98 ^ 0x2D), r.U8("r"));
        Assert.Equal(((1 << 1) + 2 << 1) + 5, r.U8("log"));
        Assert.Equal(1, r.Log!.Reads(r.Address("v")));
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 16)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_sums_have_the_value_that_C_sharp_gives(int seed)
    {
        var random = new Random(seed);
        byte[] at = [0x93, 0x5E, 0xC7, 3];
        var sums = Enumerable.Range(0, 24).Select(_ => Sum(0)).ToList();
        var r = Go("var i: u8 = 3\n    " + string.Concat(sums.Select((s, k) => $"out[{k}] = {s.Text}\n    ")) + "\n}\nvar out: [u8; 24]\nfn unused() {");
        for (int k = 0; k < sums.Count; k++) Assert.True(sums[k].Value == r.U8("out", k), $"{sums[k].Text}: {r.U8("out", k)}, not {sums[k].Value}");

        (string Text, byte Value) Sum(int depth)
        {
            int kind = random.Next(depth > 3 ? 4 : 9);
            if (kind < 2) { int n = random.Next(4); return ("abcd"[n].ToString(), at[n]); }
            if (kind == 2) return ("arr[i]", 0x71);
            if (kind == 3) { byte n = (byte)random.Next(1, 4); return ($"({n} as u8)", n); }
            if (kind == 4) { var x = Sum(depth + 1); int n = random.Next(1, 7); return ($"({x.Text} >> {n})", (byte)(x.Value >> n)); }
            var parts = Enumerable.Range(0, random.Next(2, 5)).Select(_ => Sum(depth + 1)).ToList();
            char op = "|^&+"[random.Next(4)];
            return ($"({string.Join($" {op} ", parts.Select(p => p.Text))})",
                parts.Select(p => p.Value).Aggregate((x, y) => (byte)(op switch { '|' => x | y, '^' => x ^ y, '&' => x & y, _ => x + y })));
        }
    }
}
