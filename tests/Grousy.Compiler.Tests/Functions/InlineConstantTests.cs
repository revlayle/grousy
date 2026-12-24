namespace Grousy.Compiler.Tests;

/// <summary>A constant argument of an <c>inline fn</c> is that constant in its copy (spec 6.2, V2 fixes 3).</summary>
public class InlineConstantTests
{
    private const string Globals = """
        var bytes: [u8; 16]
        var out: u8
        var k: u8
        var w: u16
        var q: ptr u8
        var end: ptr u8
        volatile var port: u8
        data song: [u8; 5] = [1, 2, 3, 4, 5]
        fn step() -> bool {
            out += 1
            return out < 9
        }

        """;

    private static string Normal(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"(\.[a-z]+)\d+", "$1");

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("inline fn f(n: u8) { out = n + 1 }", "f(255)", "lda #$00|sta out")]
    [InlineData("inline fn f(n: u8) { w = n }", "f(9)", "lda #$09|sta w|lda #$00|sta w+1")]
    [InlineData("inline fn f(n: u8) { out += n }", "f(1)", "inc out")]
    [InlineData("inline fn f(n: i8) { if n < 0 { out = 1 } else { out = 2 } }", "f(-3)", "lda #$01|sta out")]
    [InlineData("inline fn f(up: bool) { if up { out += 1 } else { out -= 1 } }", "f(false)", "dec out")]
    [InlineData("inline fn f(up: bool) { if up && k == 3 { out += 1 } }", "f(true)", "lda k|cmp #$03|bne f.endif|inc out")]
    [InlineData("inline fn f(up: bool) { if up && k == 3 { out += 1 } }", "f(false)", "")]
    [InlineData("inline fn f(n: u8) { bytes[n] = 0 }", "f(3)", "lda #$00|sta bytes+3")]
    [InlineData("inline fn f(n: u8) { match n {\n 0 => { out = 1 }\n 1..=4 => { out = 2 }\n _ => { out = 3 }\n } }", "f(4)", "lda #$02|sta out")]
    [InlineData("inline fn f(n: i8) { match n {\n -5..=-1 => { out = 1 }\n 0 => { out = 2 }\n } }", "f(-5)", "lda #$01|sta out")]
    [InlineData("inline fn f(n: i8) { match n {\n -5..=-1 => { out = 1 }\n 0 => { out = 2 }\n } }", "f(5)", "")]
    [InlineData("inline fn f(n: u8) { for _ in 0..n { out <<= 1 } }", "f(1)", "asl out")]
    [InlineData("inline fn f(n: u8) { for _ in 0..n { out <<= 1 } }", "f(0)", "")]
    [InlineData("inline fn f(p: ptr u8, size: u8) { end = p + size }", "f(addr(song), len(song))", "lda #(song+5).lo|sta end|lda #(song+5).hi|sta end+1")]
    [InlineData("inline fn f(p: ptr u8, size: u16) { end = p + size - 1 }", "f(addr(song), len(song))", "lda #(song+4).lo|sta end|lda #(song+4).hi|sta end+1")]
    [InlineData("inline fn g(n: u8) { out = n }\ninline fn f(n: u8) { g(n - 1) }", "f(0)", "lda #$FF|sta out")]
    [InlineData("inline fn f(n: u8) -> u8 { return n ^ 3 }", "out = f(1)", "lda #$02|sta out")]
    public void The_shape(string function, string call, string code)
    {
        var r = Run.Compile(Globals + function + $"\nfn go() {{ {call} }}\nfn main() {{ go() }}\n");
        Assert.Equal(Normal(code == "" ? "rts" : code + "|rts"), Normal(Listing.Code(r, "go")));
        Assert.DoesNotContain(r.Variables.Keys, v => v.EndsWith("f.n") || v.EndsWith("f.up") || v.EndsWith("f.size"));
    }

    /// <summary>The parameter changes, or something needs its memory, or the argument is no constant: it stays a variable.</summary>
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("inline fn f(n: u8) {\n n += 1\n out = n\n }", "f(4)")]
    [InlineData("inline fn f(n: u8) {\n asm {\n inc n\n }\n out = n\n }", "f(4)")]
    [InlineData("inline fn f(n: u8) {\n asm {\n ldx n\n inx\n stx out\n }\n }", "f(4)")]
    [InlineData("inline fn f(n: u8) {\n q = addr(n)\n out = q[0] + 1\n }", "f(4)")]
    [InlineData("inline fn f(n: u16) {\n n.lo += 1\n out = n.lo\n }", "f(4)")]
    [InlineData("inline fn f(n: u8) { out = n + 1 }", "f(k)")]
    [InlineData("fn f(n: u8) { out = n + 1 }", "f(4)")]
    public void The_parameter_stays(string function, string call)
    {
        var r = Run.Program(Globals + function + $"\nfn go() {{ {call} }}\nfn main() {{\n    k = 4\n    go()\n}}\n");
        Assert.Equal(5, r.U8("out"));
        Assert.Contains(Listing.Instructions(r, "go"), i => i.Contains("f.n") || i.Contains("lda k"));
    }

    [Fact]
    public void Two_copies_with_their_own_constants()
    {
        var r = Run.Program(Globals + """
            inline fn f(n: u8, up: bool) -> u8 {
                if up { return n + 3 }
                return n - 3
            }
            var a: u8
            var b: u8
            var c: u8
            fn main() {
                a = f(1, true)
                b = f(1, false)
                k = 9
                c = f(k, false)
                c += f(254, true)
            }
            """);
        Assert.Equal((4, 254, 7), (r.U8("a"), r.U8("b"), r.U8("c")));
    }

    /// <summary>What a condition with a constant part leaves out does not run, and what it must still do does (spec 11).</summary>
    [Fact]
    public void A_condition_with_a_constant_part_keeps_its_calls_and_volatile_reads()
    {
        var r = Run.Program(Globals + """
            const OFF: bool = false
            const ON: bool = true
            var hits: u8
            var t: bool
            fn main() {
                if step() && OFF { hits += 1 }
                if OFF && step() { hits += 1 }
                if step() || ON { hits += 2 }
                if ON || step() { hits += 4 }
                if port == 1 && OFF { hits += 1 }
                if port == 0 || OFF { hits += 8 }
                if k == 0 || ON && step() { hits += 16 }
                if !(OFF && step()) { hits += 32 }
                t = step() && ON
                while OFF || out < 8 { out += 1 }
            }
            """, watch: p => [p.Symbols["port"]]);
        Assert.Equal((62, 1, 8), (r.U8("hits"), r.U8("t"), r.U8("out")));
        Assert.Equal(2, r.Log!.Reads(r.Address("port")));
    }

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("if k == 3 || OFF && w == 1 { out = 1 }", "if k == 3 { out = 1 }")]
    [InlineData("if k == 3 && !OFF { out = 1 } else { out = 2 }", "if k == 3 { out = 1 } else { out = 2 }")]
    [InlineData("while k != 3 && !OFF { k += 1 }", "while k != 3 { k += 1 }")]
    [InlineData("if (k == 3 || OFF) && (w == 1 || !OFF) { out = 1 }", "if k == 3 { out = 1 }")]
    [InlineData("t = t || OFF", "t = t")]
    [InlineData("if k == 3 && OFF { out = 1 }", "")]
    public void A_condition_with_a_constant_part(string statement, string without)
    {
        string Code(string s) => Listing.Code(Run.Compile(Globals + $"const OFF: bool = false\nvar t: bool\nfn go() {{\n    {s}\n}}\nfn main() {{ go() }}\n"), "go");
        Assert.Equal(Code(without), Code(statement));
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 32)];

    /// <summary>
    /// Random helpers with parameters of each type, given constants at the edges of the types: the copies do what the calls of
    /// the same function do, all variables compared.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void A_copy_does_what_a_call_does(int seed)
    {
        var random = new Random(seed);
        string Pick(params string[] of) => of[random.Next(of.Length)];
        string U8(int d) => d > 2 ? Pick("n", "m", "k", "(7 as u8)") : Pick("n", "m", "k", "(255 as u8)", "(s as u8)", "v.lo", "v.hi", "bytes[n & 15]", "bytes[k & 15]",
            $"({U8(d + 1)} {Pick("+", "-", "&", "|", "^")} {U8(d + 1)})", $"({U8(d + 1)} {Pick("<<", ">>")} {random.Next(1, 8)})", $"(~{U8(d + 1)})", $"(-{U8(d + 1)})", $"({U16(d + 1)} as u8)",
            $"({U8(d + 1)} - {U8(d + 1)} - 1)", $"({U8(d + 1)} + {U8(d + 1)} + 1)", $"({Pick("n", "m")} + {U8(d + 1)} + {U8(d + 1)})", $"({U8(d + 1)} + 1)");
        string U16(int d) => d > 2 ? Pick("v", "w", "(n as u16)") : Pick("v", "w", $"({U16(d + 1)} {Pick("+", "-", "&", "|", "^")} {U16(d + 1)})", $"({U16(d + 1)} {Pick("<<", ">>")} {random.Next(1, 16)})", $"({U8(d + 1)} as u16)", "(s as u16)");
        string I8(int d) => d > 2 ? Pick("s", "z") : Pick("s", "z", $"({I8(d + 1)} {Pick("+", "-")} {I8(d + 1)})", $"({I8(d + 1)} >> {random.Next(1, 7)})", $"(-{I8(d + 1)})", $"({U8(d + 1)} as i8)");
        string Bool(int d) => random.Next(d > 2 ? 4 : 8) switch
        {
            0 => "b",
            1 => $"{U8(d + 1)} {Compare()} {U8(d + 1)}",
            2 => $"{U16(d + 1)} {Compare()} {U16(d + 1)}",
            3 => $"{I8(d + 1)} {Compare()} {I8(d + 1)}",
            4 => $"!({Bool(d + 1)})",
            _ => $"({Bool(d + 1)}) {Pick("&&", "||")} ({Bool(d + 1)})",
        };
        string Compare() => Pick("==", "!=", "<", "<=", ">", ">=");
        string Statement(int depth) => random.Next(depth > 1 ? 7 : 11) switch
        {
            0 => $"out {Pick("=", "+=", "-=", "^=")} {U8(0)}",
            1 => $"w {Pick("=", "+=", "-=", "|=")} {U16(0)}",
            2 => $"z = {I8(0)}",
            3 => $"bytes[{Pick("n & 15", "k & 15", "3")}] {Pick("=", "+=")} {U8(0)}",
            4 => $"t = {Bool(0)}",
            5 => $"k += {Pick("n", "m", "1")}",
            6 => $"out ^= {Pick("n", "m")} + ({Pick("k", "bytes[k & 15]", "z as u8")} {Pick("- k - 1", "- w.lo - 1", "+ w.lo + 1", "+ k + 1", "- 1")}) + {Pick("1", "k", "w.lo", "n")}",
            7 or 8 => $"if {Bool(0)} {{\n{Block(depth + 1)}}} else {{\n{Block(depth + 1)}}}",
            9 => $"for i{depth} in 0..{Pick("n & 7", "4", "m & 3")} {{\n{Block(depth + 1)} bytes[i{depth}] += n\n}}",
            _ => $"match {Pick("n", "m", "k")} {{\n 0 => {{\n{Block(depth + 1)}}}\n 1..=9 => {{\n{Block(depth + 1)}}}\n 255 => {{ out ^= m }}\n _ => {{ out += 1 }}\n}}",
        } + "\n";
        string Block(int depth) => string.Concat(Enumerable.Range(0, random.Next(1, 4)).Select(_ => Statement(depth)));
        string body = Block(0) + Block(0) + Block(0) + $"if {Bool(0)} {{ return {U8(0)} }}\nreturn {U8(0)}\n";
        var calls = Enumerable.Range(0, 4).Select(_ => $"    out ^= f({Pick("0", "1", "9", "128", "255")}, {Pick("0", "2", "255", "k")}, {Pick("0", "-1", "127", "-128", "z")}, {Pick("0", "255", "256", "$8000", "$FFFF", "w")}, {Pick("true", "false", "t")})\n").ToList();
        string Result(string kind)
        {
            var r = Run.Program(Globals + $"var z: i8 = -7\nvar t: bool\n{kind}fn f(n: u8, m: u8, s: i8, v: u16, b: bool) -> u8 {{\n{body}}}\nfn main() {{\n    k = 200\n    w = $1234\n{string.Concat(calls)}}}\n", maxCycles: 20_000_000);
            return string.Join(" ", new[] { ("bytes", 16), ("out", 1), ("k", 1), ("w", 2), ("z", 1), ("t", 1) }.Select(v => v.Item1 + " " + Convert.ToHexString(r.Ram.Bytes, r.Address(v.Item1), v.Item2)));
        }
        string called = Result(""), copied = Result("inline ");
        Assert.True(called == copied, $"called: {called}\ncopied: {copied}\n{body}{string.Concat(calls)}");
    }
}
