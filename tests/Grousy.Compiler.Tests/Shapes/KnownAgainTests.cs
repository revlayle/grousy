using System.Text.RegularExpressions;

namespace Grousy.Compiler.Tests;

/// <summary>
/// What the compiler knows already and does not work out again (spec 11, V2 fixes 4): the place of an element, the same sum, the carry before
/// an add, the flags before a jump, and a compare turned round.
/// </summary>
public class KnownAgainTests
{
    private const string Globals = """
        struct Spr { y: u8, tile: u8, attr: u8, x: u8 }
        linear var list: [Spr; 16]
        indexed var recs: [Spr; 16]
        linear var words: [u16; 16]
        var a: u8
        var b: u8
        var c: u8
        var d: u8
        var i: u8
        var j: u8 = 6
        var s: i8
        var w: u16
        var arr: [u8; 64]
        var far: [u8; 256]
        volatile var v: u8
        data T: [u8; 16] = [3, 1, 4, 1, 5, 9, 2, 6, 5, 3, 5, 8, 9, 7, 9, 3]

        """;

    private static string Code(string body, string more = "") =>
        Regex.Replace(Listing.Code(Run.Compile(Globals + more + $"fn go() {{\n    {body.Replace("; ", "\n    ")}\n}}\nfn main() {{ go() }}\n"), "go"), @"go\.([a-z]+)\d+", "$1");

    private const string Place = "lda i|asl a|asl a|tax|";

    [Trait("Shape", "nmos6502")]
    [Theory]
    // The place of an element, over statements that leave its register, on both sides of a branch and past a label.
    [InlineData("list[i].y = 1; a = 2; b = a; list[i].x = 4", Place + "lda #$01|sta list,x|lda #$02|sta a|sta b|lda #$04|sta list+3,x|rts")]
    [InlineData("list[i].y = 1; if a == 0 { list[i].tile = 2 } else { list[i].attr = 3 }; list[i].x = 4",
        Place + "lda #$01|sta list,x|lda a|bne else|lda #$02|sta list+1,x|bne endif|lda #$03|sta list+2,x|lda #$04|sta list+3,x|rts")]
    [InlineData("far[i << 2] = 1; a = 2; arr[i << 2] = 3", Place + "lda #$01|sta far,x|lda #$02|sta a|lda #$03|sta arr,x|rts")]
    [InlineData("far[(i << 2) + 4] = 1; a = 2; arr[(i << 2) + 4] = 3", "lda i|asl a|asl a|clc|adc #$04|tax|lda #$01|sta far,x|lda #$02|sta a|lda #$03|sta arr,x|rts")]
    [InlineData("recs[i].y = 1; if a == 0 { b = 2 }; recs[i].x = 4", "ldx i|ldy recs.offsets,x|lda #$01|sta recs,y|lda a|bne endif|lda #$02|sta b|lda #$04|sta recs+3,y|rts")]
    [InlineData("words[i] = 5; if a == 0 { b = 2 }; words[i] = 6",
        "lda i|asl a|tax|lda #$05|sta words,x|lda #$00|sta words+1,x|lda a|bne endif|lda #$02|sta b|lda #$06|sta words,x|lda #$00|sta words+1,x|rts")]
    // The index changes, or the register: it is worked out again.
    [InlineData("list[i].y = 1; i += 1; list[i].x = 4", Place + "lda #$01|sta list,x|inc i|" + Place + "lda #$04|sta list+3,x|rts")]
    [InlineData("list[i].y = 1; if a == 0 { i = b }; list[i].x = 4", Place + "lda #$01|sta list,x|lda a|bne endif|lda b|sta i|" + Place + "lda #$04|sta list+3,x|rts")]
    [InlineData("list[i].y = 1; far[b] = 2; list[i].x = 4", Place + "lda #$01|sta list,x|lda #$02|ldx b|sta far,x|" + Place + "lda #$04|sta list+3,x|rts")]
    [InlineData("recs[i].y = 1; recs[j].y = 2", "ldx i|ldy recs.offsets,x|lda #$01|sta recs,y|ldx j|ldy recs.offsets,x|lda #$02|sta recs,y|rts")]
    [InlineData("arr[T[i]] = 1; arr[T[j]] = 2", "ldx i|lda T,x|tax|lda #$01|sta arr,x|ldx j|lda T,x|tax|lda #$02|sta arr,x|rts")]
    // The same sum.
    [InlineData("b = a + 8; c = a + 8", "lda a|clc|adc #$08|sta b|sta c|rts")]
    [InlineData("b = a - 8; c = a - 8", "lda a|sec|sbc #$08|sta b|sta c|rts")]
    [InlineData("b = a + 8; a = 1; c = a + 8", "lda a|clc|adc #$08|sta b|lda #$01|sta a|clc|adc #$08|sta c|rts")]
    [InlineData("b = v + 8; c = v + 8", "lda v|clc|adc #$08|sta b|lda v|clc|adc #$08|sta c|rts")]
    // The carry is known.
    [InlineData("if a >= 4 { a += 4 }", "lda a|cmp #$04|bcc endif|adc #$03|sta a|rts")]
    [InlineData("if a < 4 { a -= 3 }", "lda a|cmp #$04|bcs endif|sbc #$02|sta a|rts")]
    [InlineData("if a < 4 { a += 3 }", "lda a|cmp #$04|bcs endif|adc #$03|sta a|rts")]
    [InlineData("if a >= 4 { a += 128 }", "lda a|cmp #$04|bcc endif|clc|adc #$80|sta a|rts")]
    // x += 2 where x is loaded next, and where it is not.
    [InlineData("a += 2; if a >= 200 { }", "inc a|inc a|rts")]
    [InlineData("a += 2; if a >= 200 { b = 1 }", "lda a|clc|adc #$02|sta a|cmp #$C8|bcc endif|lda #$01|sta b|rts")]
    [InlineData("s -= 2; c = s as u8", "lda s|sec|sbc #$02|sta s|sta c|rts")]
    [InlineData("a += 2; b = c", "inc a|inc a|lda c|sta b|rts")]
    [InlineData("a += 2; if a == 0 { b = 1 }", "inc a|inc a|bne endif|lda #$01|sta b|rts")]
    // The compare turned round.
    [InlineData("if a == b { c = 0 } else if a > b { c = 1 } else { c = 2 }", "lda a|cmp b|bne else|lda #$00|sta c|beq endif|bcc else|lda #$01|sta c|bne endif|lda #$02|sta c|rts")]
    [InlineData("if a < b { c = 0 } else if a > b { c = 1 }", "lda a|cmp b|bcs else|lda #$00|sta c|beq endif|beq endif|lda #$01|sta c|rts")]
    [InlineData("if arr[i] != far[i] { if arr[i] >= far[i] { c = 1 } else { c = 2 } }",
        "ldx i|lda arr,x|cmp far,x|beq endif|bcc else|lda #$01|sta c|bne endif|lda #$02|sta c|rts")]
    [InlineData("if a == v { c = 0 } else if a > v { c = 1 }", "lda a|cmp v|bne else|lda #$00|sta c|beq endif|lda v|cmp a|bcs endif|lda #$01|sta c|rts")]
    public void The_shape(string body, string code) => Assert.Equal(code, Code(body).Replace("beq endif|rts", "rts"));

    /// <summary>A jump that is out of a branch's reach stays a <c>jmp</c>, of 3 bytes.</summary>
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData(5, "bne")]
    [InlineData(60, "jmp")]
    public void A_jump_with_known_flags_is_a_branch_in_reach(int stores, string jump)
    {
        string body = string.Concat(Enumerable.Range(0, stores).Select(k => $"        far[{k}] = b\n        far[{k} + 100] = c\n"));
        var r = Run.Program(Globals + $"fn main() {{\n    b = 7\n    c = 8\n    if a == 0 {{\n        d = 1\n    }} else {{\n{body}    }}\n    d += 1\n}}\n");
        Assert.Equal(2, r.U8("d"));
        var at = r.Result.Instructions.Single(x => Regex.IsMatch(x.Text, $"^{jump} main.endif"));
        Assert.Equal((jump == "jmp" ? 3 : 2, 3), (at.Size, at.Cycles));
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 24)];

    /// <summary>Random statements of these kinds: the harness compares the optimized program with the plain one, all variables.</summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_programs_do_what_plain_code_does(int seed) => Run.Program(RandomProgram(seed), maxCycles: 20_000_000);

    /// <param name="decimalMode">Turn decimal mode on and off between the statements (<see cref="DecimalModeTests"/>).</param>
    internal static string RandomProgram(int seed, bool decimalMode = false)
    {
        var random = new Random(seed);
        string Pick(params string[] of) => of[random.Next(of.Length)];
        string Var() => Pick("a", "b", "c", "d");
        string Index() => Pick("i & 15", "i", "i", "i", "j", "j");
        string Element() => Pick($"list[{Index()}].{Pick("y", "tile", "attr", "x")}", $"recs[{Index()}].{Pick("y", "tile", "attr", "x")}", $"far[{Pick("i", "j", "a")} << {random.Next(1, 4)}]",
            $"far[({Pick("i", "j")} << 2) + {Pick("4", "8", "1")}]", $"far[{Pick("i", "a", "b")} {Pick("+", "-")} {Pick("1", "2", "4")}]", $"arr[({Var()} & 7) << 2]", $"far[T[{Index()}]]", "far[(i ^ 5) >> 1]");
        string Sum() => Pick($"{Var()} + {Pick("8", "2", "1", "128")}", $"{Var()} - {Pick("8", "2", "1", "128")}", Var(), Var(), Element(), $"{Element()} + 3", $"{random.Next(256)}", $"{Var()} << 1", $"{Var()} & 15", $"({Var()} >> 1) + 2", "v");
        string Condition() => Pick($"{Var()} {Pick("==", "!=", "<", ">=", ">", "<=")} {Pick(Var(), "4", "200", "0", Element(), "v")}", $"{Element()} {Pick("!=", "<", ">=", ">")} {Element()}", $"s {Pick("<", ">=", "==")} {Pick("0", "5")}");
        string Statement(int depth) => random.Next(depth > 2 ? 9 : 14) switch
        {
            0 or 1 or 2 => $"{Element()} = {Sum()}",
            3 => $"{Var()} = {Sum()}",
            4 => $"{Var()} {Pick("+=", "-=")} {Pick("1", "2", "2", "3", "4")}",
            5 => $"{Element()} {Pick("+=", "-=")} {Pick("1", "2", "5")}",
            6 => Pick("i = (i + 1) & 15", "j = T[i]", "i = a & 15", "call()", "s -= 2", "w += a as u16"),
            7 => $"words[{Pick("i", "j")}] {Pick("=", "+=")} {Pick("w", "300", $"{Var()} as u16")}",
            8 => $"{Element()} = {Element()}",
            9 => $"for {Pick("k", "m")}{depth} in 0..{Pick("8", "16")} step {Pick("1", "2", "4")} {{\n{Block(depth + 1)}far[k_{depth}] = {Sum()}\n}}".Replace($"k_{depth}", "KK"),
            10 => $"if {Var()} == b {{\n{Block(depth + 1)}}} else if {Var()} > b {{\n{Block(depth + 1)}}} else {{\n{Block(depth + 1)}}}",
            _ => $"if {Condition()} {{\n{Block(depth + 1)}}}" + (random.Next(2) == 0 ? "" : $" else {{\n{Block(depth + 1)}}}"),
        } + "\n";
        string Mode() => decimalMode && random.Next(3) == 0 ? Pick("on()\n", "off()\n", "asm { sed }\n", "asm { cld }\n") : "";
        string Block(int depth) => string.Concat(Enumerable.Range(0, random.Next(1, 5)).Select(_ => Mode() + Statement(depth)));
        // A loop's own counter as an index.
        string body = Regex.Replace(string.Concat(Enumerable.Range(0, 6).Select(_ => Block(0))), @"for ([km]\d)([^{]*\{)((?:(?!for ).)*?)KK", "for $1$2$3$1", RegexOptions.Singleline);
        body = body.Replace("KK", "d");
        string modes = decimalMode ? "asm fn on() {\n    sed\n}\nasm fn off() {\n    cld\n}\n" : "";
        return Globals + modes + $"fn call() {{\n    c ^= 5\n    list[2].tile += 1\n}}\nfn main() {{\n    a = {random.Next(256)}\n    b = {random.Next(256)}\n    c = {random.Next(16)}\n    i = {random.Next(16)}\n    s = -3\n    for n in 0..=255 {{ far[n] = n ^ $5A }}\n{body}{(decimalMode ? "off()\n" : "")}}}\n";
    }
}
