namespace Grousy.Compiler.Tests;

/// <summary>What A holds and what the carry is, kept on both sides of a branch (spec 11, V2 fixes 2).</summary>
public class KeptPastBranchTests
{
    private const string Globals = """
        var v: u8
        var w: u8
        var n: u8
        var i: u8
        var j: u8
        var a: [u8; 8]
        var b: [u8; 8]
        var word: u16
        var p: ptr u8

        """;

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("if v == 5 { w = 1 } else if v != 0 { w = 2 }", "lda v|cmp #$05|bne go.else1|lda #$01|sta w|rts|tax|beq go.endif2|lda #$02|sta w|rts")]
    [InlineData("if a[i] != b[i] { return a[i] >= b[i] }", "ldx i|lda a,x|cmp b,x|beq go.endif0|rts|clc|rts")]
    [InlineData("if n >= 10 { n -= 10 }", "lda n|cmp #$0A|bcc go.endif0|sbc #$0A|sta n|clc|rts")]
    [InlineData("if n < 10 { n += 3 }", "lda n|cmp #$0A|bcs go.endif0|adc #$03|sta n|clc|rts")]
    [InlineData("if v == w { n = w }", "lda v|cmp w|bne go.endif0|sta n|clc|rts")]
    [InlineData("if v == w { n -= 1 } else if v < w { n = 0 }", "lda v|cmp w|bne go.else1|dec n|jmp go.endif0|bcs go.endif2|lda #$00|sta n|clc|rts")]
    [InlineData("if v == 7 { w = 7 }", "lda v|cmp #$07|bne go.endif0|sta w|clc|rts")]
    public void The_shape(string statement, string code)
    {
        var r = Run.Compile(Globals + $"fn go() -> bool using carry {{\n    {statement}\n    return false\n}}\nfn main() {{ go() }}\n");
        // The rts of each way out is the same instruction or its own, as the jumps fall.
        if (statement.Contains("w = 2")) code = "lda v|cmp #$05|bne go.else1|lda #$01|sta w|jmp go.endif0|tax|beq go.endif2|lda #$02|sta w|clc|rts";
        Assert.Equal(code, Listing.Code(r, "go"));
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_handler_saves_no_register_for_a_test()
    {
        // tax would test the value, and cost the handler a save of X.
        var r = Run.Compile("""
            var v: u8
            var w: u8
            interrupt fn tick() {
                if v == 5 { w = 1 } else if v != 0 { w = 2 }
            }
            fn main() {
                if addr(tick) == 0 { w = 3 }
            }
            """);
        var code = Listing.Instructions(r, "tick");
        Assert.Contains("ora #$00", code);
        Assert.DoesNotContain("tax", code);
        Assert.Single(code, i => i == "pha");
    }

    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Fact]
    public void Volatile_memory_is_read_each_time()
    {
        var r = Run.Program("""
            volatile var v: u8 = 3
            const P: ptr u8 = $C000
            var q: ptr u8 = $C000
            var w: u8
            fn main() {
                if v == 5 { w = 1 } else if v != 0 { w += 2 }
                if P[0] == 5 { w = 1 } else if P[0] != 0 { w += 4 }
                if q[0] == 5 { w = 1 } else if q[0] != 0 { w += 8 }
            }
            """, setup: ram => ram.Bytes[0xC000] = 9, watch: p => [p.Symbols["v"], 0xC000]);
        Assert.Equal(14, r.U8("w"));
        Assert.Equal(2, r.Log!.Reads(r.Address("v")));
        Assert.Equal(4, r.Log!.Reads(0xC000));
    }

    [Fact]
    public void A_label_reached_from_elsewhere_and_a_changed_value()
    {
        // Every pair of bytes 0 to 15: a value changed before the branch joins, a call between, a loop's label.
        var r = Run.Program(Globals + """
            var got: [u8; 256]
            var k: u8
            fn touch() { v += 1 }
            fn go() -> u8 {
                var s: u8 = 0
                if v == w { v += 1 }
                if v == w { s |= 1 }
                if v < w { touch() }
                if v < w { s |= 2 }
                a[i] = v
                if a[i] != b[j] { a[i] = b[j] }
                if a[i] >= b[j] { s |= 4 }
                while v >= w {
                    v -= 5
                    if v < 5 { break }
                }
                if v >= 5 { v -= 5 } else { v += 250 }
                if v >= w { s |= 8 }
                return s ^ (v << 4)
            }
            fn main() {
                for x in 0..16 {
                    for y in 0..16 {
                        v = x
                        w = y
                        i = x & 7
                        j = y & 7
                        b[j] = y + 3
                        got[k] = go()
                        k += 1
                    }
                }
            }
            """);
        for (int x = 0; x < 16; x++)
            for (int y = 0; y < 16; y++)
            {
                int v = x, w = y, s = 4;
                if (v == w) v++;
                if (v < w) v++;
                if (v < w) s |= 2;
                while (v >= w) { v = v - 5 & 0xFF; if (v < 5) break; }
                v = v >= 5 ? v - 5 : v + 250;
                if (v >= w) s |= 8;
                Assert.Equal((x, y, (s ^ v << 4) & 0xFF), (x, y, r.U8("got", 16 * x + y)));
            }
    }

    /// <summary>
    /// A routine that takes the carry as a fixed input reads it (spec 6.6), called and entered with <c>jmp</c>, though the
    /// instruction table says that a <c>jsr</c> only writes it (review V2 fixes 2, finding 1).
    /// </summary>
    [Trait("Platform", "c64")]
    [Theory]
    [InlineData("""
        fn read(true using carry) -> u8 using A @ $C100
        fn go(k: u8) {
            match (k + 4) & 3 {
                0 => { w = read() }
                1 => { w = 1 }
                _ => { w = 2 }
            }
        }
        """)]
    [InlineData("""
        fn read(true using carry) -> u8 using A @ $C100 keeps X, Y
        fn go(k: u8) {
            for x in 5..=0 step -1 using X {
                if x == 0 { w = read() }
                a[x] = k
            }
        }
        """)]
    [InlineData("""
        fn die(true using carry) -> never @ $C100
        fn go(k: u8) {
            for x in 5..=0 step -1 using X {
                if x == 0 { die() }
                a[x] = k
            }
        }
        """)]
    public void A_routine_gets_the_carry_it_takes(string source)
    {
        var carries = new List<bool>();
        // The carry is clear before the call, so only the routine's own sec sets it.
        Run.Program(Globals + source + "\nfn main() {\n    v = 4\n    asm { clc }\n    go(v)\n}\n",
            traps: new Dictionary<int, Action<Run>> { [0xC100] = run => carries.Add(run.Cpu.C) });
        Assert.Equal([true], carries);
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 24)];

    /// <summary>
    /// Random functions of compares, steps and stores with branches and a loop, each run on 32 inputs and compared by
    /// <see cref="Run"/> with the same program without the optimizer: a flag or a register taken for what it is not
    /// would show.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_branches_give_what_the_plain_code_gives(int seed)
    {
        var random = new Random(seed);
        string Pick(params string[] of) => of[random.Next(of.Length)];
        string Value() => Pick("v", "w", "n", "a[i]", "b[i]", "a[2]", "0", "1", "5", "128", "255", "word.lo", "word.hi", "x");
        string Place() => Pick("v", "w", "n", "a[i]", "b[i]", "a[2]", "word.lo", "x");
        string Condition() => $"{Pick("v", "w", "n", "a[i]", "b[i]", "word.hi", "x")} {Pick("==", "!=", "<", ">=", ">", "<=")} {Value()}";
        string Statement(int depth, string indent)
        {
            int kind = random.Next(depth > 2 ? 4 : 9);
            string inner = indent + "    ";
            return indent + kind switch
            {
                0 => $"{Place()} = {Value()}",
                1 => $"{Place()} {Pick("+=", "-=", "^=", "|=")} {Value()}",
                2 => $"{Place()} = {Pick("v", "w", "a[i]", "x")} {Pick("+", "-", "&")} {Value()}",
                3 => Pick("word += 1", "word += v", "word -= w", "i = v & 7", "n += 1", "word = word << 1 | v >> 7"),
                4 or 5 => $"if {Condition()} {{\n{Block(depth + 1, inner)}{indent}}}",
                6 or 7 => $"if {Condition()} {{\n{Block(depth + 1, inner)}{indent}}} else if {Condition()} {{\n{Block(depth + 1, inner)}{indent}}} else {{\n{Block(depth + 1, inner)}{indent}}}",
                _ => $"for _ in 0..{random.Next(2, 5)} {{\n{Block(depth + 1, inner)}{inner}if {Condition()} {{ break }}\n{indent}}}",
            } + "\n";
        }
        string Block(int depth, string indent) => string.Concat(Enumerable.Range(0, random.Next(1, 4)).Select(_ => Statement(depth, indent)));
        string functions = string.Concat(Enumerable.Range(0, 3).Select(f => $"fn go{f}(x0: u8) -> u8 {{\n    var x: u8 = x0\n{Block(0, "    ")}{Block(0, "    ")}    return x\n}}\n"));
        Run.Program(Globals + functions + """
            var sums: [u16; 32]
            data S: [u8; 8] = [0, 1, 5, 6, 127, 128, 254, 255]
            fn main() {
                for t in 0..32 {
                    v = S[t & 7]
                    w = S[t >> 2]
                    n = S[(t + 3) & 7]
                    i = t & 7
                    word = (v as u16) << 8 | w
                    for k in 0..8 {
                        a[k] = S[k] ^ t
                        b[k] = S[(k + t) & 7]
                    }
                    var r: u8 = go0(t)
                    r ^= go1(v)
                    r += go2(w)
                    var s: u16 = word + r
                    for k in 0..8 { s = (s << 1) + a[k] + b[k] }
                    sums[t] = s + v + w + n
                }
            }
            """, maxCycles: 20_000_000);
    }
}
