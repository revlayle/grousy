namespace Grousy.Compiler.Tests;

/// <summary>A parameter <c>using X</c> or <c>using Y</c> that stays in its register past calls and assembly that keep it (spec 6.1, V2 fixes 3).</summary>
public class KeptParameterTests
{
    private const string Globals = """
        var from: [u8; 8]
        var left: [u8; 8] = [9, 9, 9, 9, 9, 9, 9, 9]
        var n: u8
        var out: u8
        var j: u8
        var q: ptr u8
        fn next_byte() -> u8 keeps X, Y {
            n += 7
            return n
        }
        fn put(v: u8 using A, i: u8 using X) keeps X { from[i] = v }
        fn other() { out += 1 }
        inline fn bump(i: u8 using X) {
            from[i] = next_byte()
            left[i] -= 1
        }

        """;

    private static CompileResult Go(string function, string call = "go(3)") => Run.Compile(Globals + function + $"\nfn main() {{\n    q = addr(from)\n    {call}\n}}\n");

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("fn go(i: u8 using X) {\n from[i] = next_byte()\n left[i] -= 1\n}", "jsr next_byte|sta from,x|dec left,x|rts")]
    [InlineData("fn go(i: u8 using X) keeps X {\n from[i] = next_byte()\n left[i] -= 1\n}", "jsr next_byte|sta from,x|dec left,x|rts")]
    [InlineData("fn go(i: u8 using Y) {\n q[i] = next_byte()\n left[i] = 0\n}", "jsr next_byte|sta (q),y|lda #$00|sta left,y|rts")]
    [InlineData("fn go(i: u8 using X) {\n put(5, i)\n left[i] -= 1\n}", "lda #$05|jsr put|dec left,x|rts")]
    [InlineData("fn go(i: u8 using X) {\n asm {\n  lda #5\n  sta out\n }\n left[i] -= 1\n}", "lda #5|sta out|dec left,x|rts")]
    [InlineData("fn go(i: u8 using X) {\n asm {\n  jsr next_byte\n  sta out\n }\n left[i] -= 1\n}", "jsr next_byte|sta out|dec left,x|rts")]
    public void The_shape(string function, string code) => Assert.Equal(code, Listing.Code(Go(function), "go").Replace("#$05|sta out", "#5|sta out"));

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void In_an_inline_function()
    {
        Assert.Contains("ldx #$03|jsr next_byte|sta from,x|dec left,x", Listing.Code(Go("", "bump(3)")));
    }

    /// <summary>Something in the body needs the register, or may change it: the parameter is stored on entry.</summary>
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("fn go(i: u8 using X) {\n other()\n left[i] -= 1\n}", "stx go.i")]
    [InlineData("fn go(i: u8 using X) {\n from[i] = next_byte()\n i += 1\n left[i] -= 1\n}", "stx go.i")]
    [InlineData("fn go(i: u8 using Y) {\n q[j] = next_byte()\n left[i] = 0\n}", "sty go.i")]
    [InlineData("fn go(i: u8 using X) {\n put(5, j)\n left[i] -= 1\n}", "stx go.i")]
    [InlineData("fn go(i: u8 using X) {\n asm {\n  ldx #5\n  stx out\n }\n left[i] -= 1\n}", "stx go.i")]
    [InlineData("fn go(i: u8 using X) {\n asm {\n  jsr other\n }\n left[i] -= 1\n}", "stx go.i")]
    [InlineData("fn go(i: u8 using X) {\n asm {\n  lda i\n  sta out\n }\n left[i] -= 1\n}", "stx go.i")]
    [InlineData("fn go(i: u8 using X) -> u8 using X {\n from[i] = next_byte()\n return 4\n}", "stx go.i")]
    [InlineData("fn go(i: u8 using X) {\n from[i] = next_byte()\n for k in 0..3 using X { left[k] = 1 }\n}", "stx go.i")]
    [InlineData("fn go(i: u8 using X) {\n from[i] = next_byte()\n for k in 0..3 using Y { left[k] = from[j] }\n}", "stx go.i")]
    public void The_cases_that_store_it(string function, string store) =>
        Assert.Contains(store, Listing.Instructions(Go(function, function.Contains("-> u8") ? "out = go(3)" : "go(3)"), "go"));

    /// <summary>Every use of a kept parameter beside calls that keep the register, for every element, against C#.</summary>
    [Theory]
    [InlineData("X")]
    [InlineData("Y")]
    public void Values(string register)
    {
        string source = Globals + $$"""
            var a: [u8; 8]
            var got: [u8; 8]
            var w: [u16; 8]
            var sum: u16
            fn go(i: u8 using {{register}}) -> u8 {
                from[i] = next_byte()
                a[i] = left[i] - i
                if a[i] < i || i == 5 { a[i] += next_byte() }
                for k in 0..3 { a[i] += k }
                w[i] = (i as u16) << 8 | next_byte()
                sum += i
                a[j] ^= i
                match i {
                    0 => { a[i] += 1 }
                    3..=5 => { a[i] += next_byte() }
                    _ => { }
                }
                return i + 3
            }
            fn main() {
                for i in 0..8 {
                    j = 7 - i
                    got[i] = go(i)
                }
            }
            """;
        var r = Run.Program(source);
        int n = 0, sum = 0;
        int[] from = new int[8], a = new int[8], w = new int[8];
        int Next() => n = n + 7 & 0xFF;
        for (int i = 0; i < 8; i++)
        {
            from[i] = Next();
            a[i] = 9 - i & 0xFF;
            if (a[i] < i || i == 5) a[i] = a[i] + Next() & 0xFF;
            a[i] = a[i] + 3 & 0xFF;
            w[i] = i << 8 | Next();
            sum += i;
            a[7 - i] ^= i;
            if (i == 0) a[i] = a[i] + 1 & 0xFF; else if (i is >= 3 and <= 5) a[i] = a[i] + Next() & 0xFF;
        }
        for (int i = 0; i < 8; i++)
        {
            Assert.Equal((i, from[i], a[i], i + 3), (i, r.U8("from", i), r.U8("a", i), r.U8("got", i)));
            Assert.Equal(w[i], r.U16At("w", i, 8));
        }
        Assert.Equal(sum, r.U16("sum"));
        Assert.DoesNotContain(register == "X" ? "stx go.i" : "sty go.i", Listing.Instructions(r, "go"));
    }

    /// <summary>A copy of an <c>inline fn</c> in a loop that holds X, given the loop's variable: X is still the loop's after it.</summary>
    [Theory]
    [InlineData("next_byte()")]
    [InlineData("(i << 3) - i + 7")]
    public void A_copy_in_a_loop_that_holds_the_register(string value)
    {
        var r = Run.Program(Globals + $"inline fn mark(i: u8 using X) keeps X {{\n    from[i] = {value}\n}}\n" + """
            fn main() {
                for k in 0..8 using X {
                    j = 7 - k
                    mark(k)
                    left[j] = from[k]
                }
            }
            """);
        for (int k = 0; k < 8; k++) Assert.Equal((7 * (k + 1), 7 * (k + 1)), (r.U8("from", k), r.U8("left", 7 - k)));
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 24)];

    /// <summary>
    /// Random bodies of calls that keep the registers, stores, tests and loops: the same function compiles and gives the same with
    /// its parameter in X, in Y and in memory, called and <c>inline</c>.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_bodies_give_the_same_in_a_register_as_in_memory(int seed)
    {
        var random = new Random(seed);
        string Pick(params string[] of) => of[random.Next(of.Length)];
        string Value(int depth) => depth > 1 ? Pick("i", "j", "3", "out") : Pick("i", "j", "a[i]", "a[j]", "from[i]", "next_byte()", "5", $"({Value(depth + 1)} {Pick("+", "-", "^", "&")} {Value(depth + 1)})", "r[i].f", "w[i].lo", "t[i].g");
        string Statement(int depth, string indent) => indent + random.Next(depth > 1 ? 7 : 11) switch
        {
            0 or 1 => $"{Pick("a[i]", "from[i]", "a[j]", "out", "r[i].f", "t[i].g", "t[j].g")} = {Value(0)}",
            2 => $"{Pick("a[i]", "left[i]", "out", "r[j].f")} {Pick("+=", "-=", "^=")} {Pick("1", "2", "i", "j")}",
            3 => $"w[i] = w[{Pick("i", "j")}] + {Pick("i", "300", "w[j]")}",
            4 => $"put({Value(0)}, {Pick("i", "j")})",
            5 => $"sum += {Pick("i", "a[i]")}",
            6 => Pick("out = next_byte()", "sum = (i as u16) << 3", "left[i] = left[j]"),
            7 => $"if {Value(0)} {Pick("<", "==", ">=", "!=")} {Value(1)} {{\n{Block(depth + 1, indent + " ")}{indent}}}",
            8 => $"for k{depth} in 0..3 {{\n{Block(depth + 1, indent + " ")}{indent} a[k{depth}] += i\n{indent}}}",
            9 => $"match {Pick("i", "a[i]")} {{\n{indent} 1 => {{ out += i }}\n{indent} 2..=9 => {{ a[i] += 1 }}\n{indent} _ => {{ }}\n{indent}}}",
            _ => $"while out > {random.Next(200)} {{\n{indent} out -= 9\n{Block(depth + 1, indent + " ")}{indent} if out < 9 {{ break }}\n{indent} out -= 9\n{indent}}}",
        } + "\n";
        string Block(int depth, string indent) => string.Concat(Enumerable.Range(0, random.Next(1, 4)).Select(_ => Statement(depth, indent)));
        string body = Block(0, " ") + Block(0, " ") + Block(0, " ");
        string Result(string kind, string register)
        {
            var r = Run.Program("struct R {\n f: u8\n g: u8\n h: u8\n}\n" + Globals + $$"""
                var a: [u8; 8]
                var w: [u16; 8]
                var r: [R; 8]
                indexed var t: [R; 8]
                var sum: u16
                {{kind}}fn go(i: u8{{register}}) {
                {{body}}}
                fn main() {
                    for k in 0..24 {
                        j = (k >> 1) & 7
                        go(k & 7)
                        a[j] ^= k
                    }
                }
                """, maxCycles: 20_000_000);
            return string.Join(" ", new[] { ("a", 8), ("from", 8), ("left", 8), ("w", 16), ("r", 24), ("t", 24), ("sum", 2), ("out", 1), ("n", 1) }
                .Select(v => v.Item1 + Convert.ToHexString(r.Ram.Bytes, r.Address(v.Item1), v.Item2)));
        }
        string plain = Result("", "");
        foreach (string kind in new[] { "", "inline " })
            foreach (string register in new[] { " using X", " using Y" })
                Assert.True(plain == Result(kind, register), $"{kind}{register}:\n{body}");
    }
}
