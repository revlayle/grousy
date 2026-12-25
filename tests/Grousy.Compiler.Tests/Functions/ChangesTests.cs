using Grousy.Compiler.Semantics;

namespace Grousy.Compiler.Tests;

/// <summary>
/// <c>changes</c> on a routine at a fixed address (spec 6.6, V2 fixes 4): the memory it writes to, where the compiler places no
/// variable, parameter or temporary while the program uses the routine.
/// </summary>
public class ChangesTests
{
    /// <summary>A program whose variables want zero page, and that calls <c>rom</c> at $C000 between writing and reading them.</summary>
    private static string Program(string changes, string call = "rom()", string rest = "") => $$"""
        fn rom() @ $C000 {{changes}}
        {{rest}}
        var total: u16
        var buf: [u8; 300]
        var results: [u8; 8]
        fn step(a: u8, b: u8) -> u8 {
            var c: u8 = a + b
            {{call}}
            return c ^ b
        }
        fn main() {
            for i in 0..8 {
                results[i] = step(i, 7)
                total += results[i]
            }
            var p: ptr u8 = addr(buf) + 299
            p[0] = 9
        }
        """;

    /// <summary>The routine at $C000: fills $02-$60 and $0900-$0AFF with $EE.</summary>
    private static readonly byte[] Rom =
    [
        0xA9, 0xEE, 0xA2, 0x5E, 0x95, 0x02, 0xCA, 0x10, 0xFB,                       // lda #$EE / ldx #$5E / sta $02,x / dex / bpl
        0xA2, 0x00, 0x9D, 0x00, 0x09, 0x9D, 0x00, 0x0A, 0xE8, 0xD0, 0xF7, 0x60,     // ldx #0 / sta $0900,x / sta $0A00,x / inx / bne / rts
    ];

    private static readonly AddressRange[] Written = [new(0x02, 0x60), new(0x0900, 0x0AFF)];

    private static Run Go(string source) => Run.Program(source, setup: ram => Rom.CopyTo(ram.Bytes, 0xC000), checkIndexes: false);

    private static void ExpectResults(Run r)
    {
        var expected = Enumerable.Range(0, 8).Select(i => (byte)(i + 7 ^ 7)).ToArray();
        Assert.Equal(expected, Enumerable.Range(0, 8).Select(i => r.U8("results", i)));
        Assert.Equal(expected.Sum(b => b), r.U16("total"));
        Assert.Equal(9, r.U8("buf", 299));
    }

    /// <summary>The variables with a byte in <paramref name="ranges"/>.</summary>
    private static IEnumerable<string> VariablesIn(CompileResult r, params AddressRange[] ranges) =>
        r.Variables.Values.Where(v => ranges.Any(w => w.Overlaps(new(v.Address, v.Address + v.Size - 1)))).Select(v => v.Name);

    [Trait("Platform", "c64")]
    [Theory]
    [InlineData("changes $02..=$60, $0900..=$0AFF")]
    [InlineData("keeps Y changes $02..$61, $0900..FIRST + $200")]
    public void Nothing_is_placed_where_the_routine_writes(string changes)
    {
        const string first = "const FIRST = $0900";
        var r = Go(Program(changes, rest: first));
        ExpectResults(r);
        Assert.Empty(VariablesIn(r.Result, Written));
        // Zero page is still used, after the range.
        Assert.InRange(r.Address("total"), 0x61, 0x8F);
        Assert.Contains("Kept free of variables: $0900-$0AFF, which rom writes to", r.Result.Report);
        // Without the word the routine writes over them, the loop counter too: the program above does need it.
        Assert.Contains("main.i", VariablesIn(Run.Compile(Program("")), Written));
        Assert.ThrowsAny<Exception>(() => ExpectResults(Run.Program(Program(""), maxCycles: 200_000, setup: ram => Rom.CopyTo(ram.Bytes, 0xC000), checkIndexes: false)));
    }

    /// <summary>The whole program keeps the memory free, however it uses the routine.</summary>
    [Trait("Platform", "c64")]
    [Theory]
    [InlineData("asm {\n jsr rom\n }", "")]
    [InlineData("vector = addr(rom)", "var vector: u16")]
    [InlineData("quiet += 1", "var quiet: u8\ninterrupt fn h() { rom() }")]
    public void Every_use_of_the_routine_counts(string call, string rest) =>
        Assert.Empty(VariablesIn(Run.Compile(Program("changes $02..=$60, $0900..=$0AFF", call, rest)), Written));

    [Fact]
    public void A_routine_the_program_does_not_use_keeps_nothing_free()
    {
        var with = Run.Compile(Program("changes 0..=$FFFF", "total += 1"));
        var without = Run.Compile(Program("", "total += 1"));
        Assert.Equal(without.Listing, with.Listing);
        Assert.Equal(without.File, with.File);
        // Nor does a call in a branch that is never compiled, or in a function that nothing calls.
        Assert.Equal(without.File, Run.Compile(Program("changes 0..=$FFFF", "total += 1\n if false { rom() }")).File);
        Assert.Equal(without.File, Run.Compile(Program("changes 0..=$FFFF", "total += 1", "fn never_called() { rom() }")).File);
    }

    /// <summary>A variable that the program places there is its own choice.</summary>
    [Trait("Platform", "c64")]
    [Fact]
    public void A_variable_the_program_places_there()
    {
        var r = Go(Program("changes $02..=$60, $0900..=$0AFF", rest: "var seen: u8 @ $10\nvar page: [u8; 4] @ $0900"));
        ExpectResults(r);
        Assert.Equal((0x10, 0xEE), (r.Address("seen"), r.U8("seen")));
    }

    /// <summary>In a region the compiler still chooses the address, so it goes past the range, and startup does not clear the range.</summary>
    [Trait("Platform", "c64")]
    [Fact]
    public void Variables_in_a_region()
    {
        const string build = """{ "memory": { "program": [ "$0801..=$8FFF" ], "regions": { "high": "$9000..=$90FF" } } }""";
        var r = Run.Program("""
            fn rom() @ $C000 changes $9004..=$900F
            var a: [u8; 4] @ high
            var b: [u8; 4] @ high
            var c: u8 @ high
            fn main() { rom() }
            """, setup: ram => { ram.Bytes[0xC000] = 0x60; Array.Fill(ram.Bytes, (byte)0x55, 0x9000, 0x20); }, build: build);
        Assert.Equal((0x9000, 0x9010, 0x9014), (r.Address("a"), r.Address("b"), r.Address("c")));
        Assert.Equal([.. Enumerable.Repeat(0, 4), .. Enumerable.Repeat(0x55, 12), .. Enumerable.Repeat(0, 5), 0x55], Enumerable.Range(0x9000, 0x16).Select(a => (int)r.Ram.Bytes[a]));
    }

    /// <summary>The NES's variables, in RAM of their own.</summary>
    [Fact]
    public void Variables_of_a_cartridge()
    {
        static string Source(string changes, string call) => $$"""
            fn rom() @ $C000 {{changes}}
            var big: [u8; 200]
            var more: [u8; 200]
            fn main() {
                big[1] = 1
                more[2] = 2
                {{call}}
            }
            """;
        var plain = Run.Compile(Source("", ""), platform: Targets.Nes);
        int first = plain.Symbols["big"];
        var kept = new AddressRange(first + 10, first + 20);
        var r = Run.Compile(Source($"changes {kept.First}..={kept.Last}", "rom()"), platform: Targets.Nes);
        Assert.True(r.Symbols["big"] > kept.Last && r.Symbols["more"] > kept.Last);
    }

    /// <summary>A routine at $C000 that writes only to <paramref name="changes"/>, as an rts here; <paramref name="vars"/> pointers written through in main.</summary>
    private static string Pointers(string changes, int vars, string first = "") =>
        $"fn rom() @ $C000 changes {changes}\n{first}\n"
        + string.Concat(Enumerable.Range(0, vars).Select(i => $"var p{i}: ptr u8 = ${0x9000 + i * 16:X4}\n"))
        + "fn main() {\n    rom()\n"
        + string.Concat(Enumerable.Range(0, vars).Select(i => $"    p{i}[1] = {i + 1}\n")) + "}\n";

    private static Run GoWith(string source) => Run.Program(source, setup: ram => ram.Bytes[0xC000] = 0x60);

    /// <summary>Every zero-page variable lies whole in the C64's free zero page less <paramref name="kept"/>.</summary>
    private static void ExpectWholeAndOutside(CompileResult r, AddressRange kept) =>
        Assert.All(r.Variables.Values.Where(v => v.Address < 0x100), v =>
        {
            var at = new AddressRange(v.Address, v.Address + v.Size - 1);
            Assert.False(at.Overlaps(kept), $"{v.Name} at {at}, kept {kept}");
            Assert.True(new AddressRange(0x02, 0x8F).Contains(at) || new AddressRange(0xFB, 0xFE).Contains(at), $"{v.Name} at {at}");
        });

    /// <summary>
    /// Review V2 fixes 4a, finding 1: a variable that must be in zero page and would cross the range starts after it, wherever the
    /// range is (a range that leaves one byte before it too).
    /// </summary>
    [Trait("Platform", "c64")]
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(17)]
    public void Pointers_go_past_a_range_at_every_address(int size)
    {
        for (int at = 0x02; at + size - 1 <= 0x8F; at++)
        {
            var r = GoWith(Pointers($"{at}..={at + size - 1}", 20));
            ExpectWholeAndOutside(r.Result, new(at, at + size - 1));
            Assert.All(Enumerable.Range(0, 20), i => Assert.Equal(i + 1, r.Ram.Bytes[0x9001 + i * 16]));
        }
    }

    /// <summary>The routine that spec 6.6 has as its example, with the Apple II's two ranges of zero page.</summary>
    [Fact]
    public void Pointers_on_the_apple2()
    {
        string source = "fn rnd() -> u8 using A @ $EFAE changes $5E..=$CD\nvar flag: u8 @ zp\n"
            + string.Concat(Enumerable.Range(1, 8).Select(i => $"var p{i}: ptr u8 = $2000\n"))
            + "fn main() {\n    flag = rnd()\n" + string.Concat(Enumerable.Range(1, 8).Select(i => $"    p{i}[1] = flag\n")) + "}\n";
        var r = Run.Compile(source, platform: Targets.Apple2);
        // flag and six pointers in $50-$5C, one byte left, then the others after the range.
        Assert.Equal((0x50, 0x5B, 0xCE, 0xD0), (r.Symbols["flag"], r.Symbols["p6"], r.Symbols["p7"], r.Symbols["p8"]));
    }

    /// <summary>The byte left before a range is used by a later variable that fits in it.</summary>
    [Trait("Platform", "c64")]
    [Fact]
    public void A_small_variable_fills_the_byte_before_the_range()
    {
        var r = GoWith("fn rom() @ $C000 changes $05\nvar a: ptr u8 = $9000\nvar b: ptr u8 = $9010\nvar c: u8 @ zp\nvar d: [u8; 4] @ zp\nfn main() {\n rom()\n a[1] = 1\n b[1] = 2\n c = 3\n d[3] = 4\n}\n");
        Assert.Equal((0x02, 0x06, 0x04, 0x08), (r.Address("a"), r.Address("b"), r.Address("c"), r.Address("d")));
        Assert.Equal((1, 2, 3, 4), (r.Ram.Bytes[0x9001], r.Ram.Bytes[0x9011], r.U8("c"), r.U8("d", 3)));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void An_array_goes_in_the_part_that_holds_it()
    {
        var r = GoWith("fn rom() @ $C000 changes $20..=$2F\nvar a: [u8; 40] @ zp\nvar b: [u8; 30] @ zp\nfn main() {\n rom()\n a[39] = 1\n b[29] = 2\n}\n");
        Assert.Equal((0x30, 0x02), (r.Address("a"), r.Address("b")));
        Assert.Equal((1, 2), (r.U8("a", 39), r.U8("b", 29)));
    }

    /// <summary>
    /// Frames, with one of a function that two others call (it follows both), for a range at every address: no variable is
    /// where one of a caller is, and the results are right.
    /// </summary>
    [Trait("Platform", "c64")]
    [Fact]
    public void Frames_go_past_a_range_at_every_address()
    {
        const string rest = """
            var out: [u8; 3]
            fn shared(s: ptr u8, t: ptr u8) -> u8 {
                rom()
                return s[0] + t[0]
            }
            fn one(a: ptr u8, b: ptr u8, c: ptr u8) -> u8 {
                var n: u8 = shared(a, b)
                return n + c[0]
            }
            fn two(k: u8, d: ptr u8) -> u8 {
                var n: u8 = shared(d, d)
                return n + k + d[0]
            }
            fn main() {
                out[0] = one($9000, $9001, $9002)
                out[1] = two(100, $9001)
                out[2] = 1
            }
            """;
        for (int at = 0x02; at <= 0x20; at++)
        {
            var r = Run.Program($"fn rom() @ $C000 changes {at}\n{rest}",
                setup: ram => { ram.Bytes[0xC000] = 0x60; ram.Bytes[0x9000] = 1; ram.Bytes[0x9001] = 2; ram.Bytes[0x9002] = 4; });
            Assert.Equal((7, 106), (r.U8("out", 0), r.U8("out", 1)));
            ExpectWholeAndOutside(r.Result, new(at, at));
            var all = r.Result.Variables.Values.Where(v => v.Size > 0).ToList();
            foreach (var callee in all.Where(v => v.Name.StartsWith("shared.")))
                foreach (var caller in all.Where(v => v.Name.StartsWith("one.") || v.Name.StartsWith("two.") || v.Name.StartsWith("main.")))
                    Assert.False(new AddressRange(callee.Address, callee.Address + callee.Size - 1).Overlaps(new(caller.Address, caller.Address + caller.Size - 1)), $"{callee.Name}, {caller.Name}, changes {at}");
        }
    }

    /// <summary>The most used variables that need not be in zero page go past the range too, and do not take the room of those that must.</summary>
    [Trait("Platform", "c64")]
    [Fact]
    public void The_compilers_own_choices_leave_room_for_the_pointers()
    {
        string words = string.Concat(Enumerable.Range(0, 80).Select(i => $"var w{i}: u16\n"));
        string uses = string.Concat(Enumerable.Range(0, 80).Select(i => $"    w{i} += {i + 300}\n"));
        var r = GoWith(Pointers("$05, $41", 10, words).Replace("    rom()\n", "    rom()\n" + uses));
        Assert.All(Enumerable.Range(0, 80), i => Assert.Equal(i + 300, r.U16($"w{i}")));
        Assert.All(Enumerable.Range(0, 10), i => Assert.Equal(i + 1, r.Ram.Bytes[0x9001 + i * 16]));
        ExpectWholeAndOutside(r.Result, new(0x05, 0x05));
        ExpectWholeAndOutside(r.Result, new(0x41, 0x41));
        Assert.Contains(Enumerable.Range(0, 80), i => r.Address($"w{i}") is > 0x41 and < 0x100);
    }

    /// <summary>What E0003 advises when only skipped bytes are missing: the program of its first message, with the larger array first.</summary>
    [Trait("Platform", "c64")]
    [Fact]
    public void The_larger_ones_first_fit()
    {
        var r = Run.Compile("fn rom() @ $C000 changes $60\nvar b: [u8; 90] @ zp\nvar s: [u8; 40] @ zp\nfn main() { rom()\n s[1] = 1\n b[1] = 1 }");
        Assert.Equal((0x02, 0x61), (r.Symbols["b"], r.Symbols["s"]));
    }

    /// <summary><c>changes</c> is a word only after the address.</summary>
    [Fact]
    public void Changes_is_an_ordinary_name()
    {
        var r = Run.Program("""
            var changes: u8 = 3
            fn double(n: u8) -> u8 { return n << 1 }
            fn main() { changes = double(changes) }
            """);
        Assert.Equal(6, r.U8("changes"));
    }

    [Trait("Platform", "c64")]
    [Theory]
    [InlineData("fn rom() @ $C000 changes $0810\nfn main() { rom() }", 1, 26, "'rom' writes to $0810, where the build's memory map puts 'startup' ($0801-$0813). Add a \"reserved\" range for it to the build's \"memory\" in grousy.json")]
    [InlineData("fn rom() @ $C000 changes $02, $0903..=$0910\ndata d: [u8; 4] @ $0900 = [1, 2, 3, 4]\nfn main() { rom() }", 1, 31, "'rom' writes to $0903-$0910, where the program places 'd' ($0900-$0903). Move 'd'")]
    [InlineData("fn rom() @ $C000 changes 2..=$FF\nvar p: ptr u8\nfn main() { rom()\n p[0] = 1 }", 2, 1, "Zero page is full: '@ zp' variables, dereferenced pointers and zero-page assembly operands need 2 bytes, 0 are free. Users: p (2). 'rom' writes to $0002-$00FF, which is kept free. Remove '@ zp' from some of them")]
    [InlineData("fn rom() @ $C000 changes $20..=$2F\nvar a: [u8; 100] @ zp\nfn main() { rom()\n a[1] = 1 }", 2, 1, "Zero page is full: '@ zp' variables need 100 bytes, 130 are free. Users: a (100). Each must lie in one range, and the free ranges are $02-$1F, $30-$8F, $FB-$FE. 'rom' writes to $0020-$002F, which is kept free. Remove '@ zp' from some of them")]
    [InlineData("fn rom() @ $C000 changes $03..=$8F\nvar a: ptr u8\nvar b: ptr u8\nfn f(c: ptr u8) { c[0] = 1 }\nfn main() { rom()\n a[0] = 1\n b[0] = 1\n f(a) }", 2, 1, "Zero page is full: '@ zp' variables, dereferenced pointers and zero-page assembly operands need 6 bytes, 5 are free. Users: a (2), b (2), f.c (2). 'rom' writes to $0003-$008F, which is kept free. Remove '@ zp' from some of them")]
    [InlineData("fn rom() @ $C000 changes $60\nvar s: [u8; 40] @ zp\nvar b: [u8; 90] @ zp\nfn main() { rom()\n s[1] = 1\n b[1] = 1 }", 2, 1, "Zero page is full: '@ zp' variables need 130 bytes, 145 are free. Users: s (40), b (90). Each must lie in one range, and the free ranges are $02-$5F, $61-$8F, $FB-$FE. 'rom' writes to $0060, which is kept free. Declare the larger ones first, or remove '@ zp' from some of them")]
    [InlineData("fn rom() @ $C000 changes $60\nvar b: [u8; 90] @ zp\nvar s: [u8; 50] @ zp\nfn main() { rom()\n s[1] = 1\n b[1] = 1 }", 2, 1, "Zero page is full: '@ zp' variables need 140 bytes, 145 are free. Users: b (90), s (50). Each must lie in one range, and the free ranges are $02-$5F, $61-$8F, $FB-$FE. 'rom' writes to $0060, which is kept free. Remove '@ zp' from some of them")]
    [InlineData("fn rom() @ $C000 changes $07..=$8F, $FC\nvar a: ptr u8\nvar b: ptr u8\nvar d: ptr u8\nvar e: ptr u8\nfn main() { rom()\n a[0] = 1\n b[0] = 1\n d[0] = 1\n e[0] = 1 }", 2, 1, "Zero page is full: '@ zp' variables, dereferenced pointers and zero-page assembly operands need 8 bytes, 8 are free. Users: a (2), b (2), d (2), e (2). Each must lie in one range, and the free ranges are $02-$06, $FB, $FD-$FE. 'rom' writes to $0007-$008F, which is kept free. 'rom' writes to $00FC, which is kept free. Remove '@ zp' from some of them")]
    public void Errors_of_the_places(string source, int line, int column, string expected) => Expect.Error(source, line, column, expected);

    [Theory]
    [InlineData("fn rom() @ $C000 changes\nfn main() { }", 1, 25, "Expected an address that the routine writes to after 'changes'. Write an address or a range, as in 'changes $5E..=$CD'")]
    [InlineData("fn rom() @ $C000 changes $5E,\nfn main() { }", 2, 1, "Expected an expression, found 'fn'")]
    [InlineData("fn rom() @ $C000 changes $60..=$5E\nfn main() { }", 1, 26, "This range has no address in it. Write the lower address first, and '..=' to include the last one")]
    [InlineData("fn rom() @ $C000 changes $60..$60\nfn main() { }", 1, 26, "This range has no address in it. Write the lower address first, and '..=' to include the last one")]
    [InlineData("fn rom() @ $C000 changes $60..=$10000\nfn main() { }", 1, 32, "Address $10000 after 'changes' is outside memory. Use an address from $0000 to $FFFF")]
    [InlineData("var a: u8\nfn rom() @ $C000 changes a\nfn main() { }", 2, 26, "An address after 'changes' must be known at compile time. Use a number or a constant")]
    [InlineData("fn rom() @ $C000 changes $5E keeps X\nfn main() { }", 1, 30, "'changes' comes last. Move 'keeps' and its registers before 'changes'")]
    [InlineData("fn rom() changes $5E { }\nfn main() { rom() }", 1, 10, "'changes' comes last, after the address of a routine that is already there; the compiler sees what a function with a body writes. Write it after the address, or remove it")]
    [InlineData("fn rom() changes $5E @ $C000\nfn main() { rom() }", 1, 10, "'changes' comes last, after the address of a routine that is already there; the compiler sees what a function with a body writes. Write it after the address, or remove it")]
    public void Reports_errors(string source, int line, int column, string expected) => Expect.Error(source, line, column, expected);

    [Fact]
    public void A_range_may_end_after_the_last_byte_of_memory() =>
        Run.Compile("fn rom() @ $C000 changes $FF00..$10000\nfn main() { }");
}
