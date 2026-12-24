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
