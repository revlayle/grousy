namespace Grousy.Compiler.Tests;

/// <summary>
/// The inline functions of lib/wide (spec 10, decision 2026-12-24): <c>inc24_fast</c>, <c>inc32_fast</c> and
/// <c>add32_fast</c> against C# at edge values, on variables in and outside zero page and through a run-time pointer,
/// and their code.
/// </summary>
public class WideFastTests
{
    private const string Declarations = """
        import wide
        var a24: wide.U24
        var a: wide.U32
        var b: wide.U32
        var za24: wide.U24 @ zp
        var za: wide.U32 @ zp
        var zb: wide.U32 @ zp
        var p24: ptr wide.U24
        var p: ptr wide.U32
        var q: ptr wide.U32
        fn inc24() { wide.inc24_fast(addr(a24)) }
        fn inc32() { wide.inc32_fast(addr(a)) }
        fn add32() { wide.add32_fast(addr(a), addr(b)) }
        fn inc24_zp() { wide.inc24_fast(addr(za24)) }
        fn inc32_zp() { wide.inc32_fast(addr(za)) }
        fn add32_zp() { wide.add32_fast(addr(za), addr(zb)) }
        fn inc24_pointer() { wide.inc24_fast(p24) }
        fn inc32_pointer() { wide.inc32_fast(p) }
        fn add32_pointer() { wide.add32_fast(p, q) }
        """;

    private const string Calls = """
            p24 = addr(a24)
            p = addr(a)
            q = addr(b)
            inc24()
            inc32()
            add32()
            inc24_zp()
            inc32_zp()
            add32_zp()
            inc24_pointer()
            inc32_pointer()
            add32_pointer()
        """;

    private static Library Compiled() => new(Declarations, Calls);

    // Each byte's carry, alone and with the next ones, the wrap to 0, and some random values.
    private static readonly uint[] Edges =
    [
        0, 1, 0xFE, 0xFF, 0x100, 0xFFFE, 0xFFFF, 0x10000, 0x100FF, 0xFFFFFE, 0xFFFFFF, 0x1000000, 0x1FFFFFF, 0x7FFFFFFF, 0x80000000,
        0xFFFF0000, 0xFFFFFF00, 0xFFFFFFFE, 0xFFFFFFFF, 0x00FF00FF, 0xFF00FF00, 0x12345678,
        .. Enumerable.Range(0, 8).Select(i => (uint)new Random(i).NextInt64(0, 1L << 32)),
    ];

    private static void Store(Library lib, int address, uint value, int bytes)
    {
        for (int i = 0; i < bytes; i++) lib.Ram.Bytes[address + i] = (byte)(value >> (8 * i));
    }

    private static uint Load(Library lib, int address, int bytes) =>
        Enumerable.Range(0, bytes).Aggregate(0u, (v, i) => v | (uint)lib.Ram.Bytes[address + i] << (8 * i));

    [Theory]
    [InlineData("", "a")]
    [InlineData("_zp", "za")]
    [InlineData("_pointer", "a")]
    public void An_increment_carries_into_every_byte(string where, string variable)
    {
        var lib = Compiled();
        lib.Set16("p24", lib.Address("a24"));
        lib.Set16("p", lib.Address("a"));
        foreach (uint v in Edges)
            foreach (int bytes in new[] { 3, 4 })
            {
                string width = $"{8 * bytes}", name = bytes == 3 ? variable + "24" : variable;
                uint mask = bytes == 3 ? 0xFFFFFF : uint.MaxValue;
                int at = lib.Address(name);
                Store(lib, at, v, bytes);
                byte after = lib.Ram.Bytes[at + bytes];
                lib.Call("inc" + width + where);
                Assert.True((v + 1 & mask) == Load(lib, at, bytes), $"inc{width}{where}: ${v & mask:X} + 1 gave ${Load(lib, at, bytes):X}");
                if (where != "_pointer") Assert.Equal(after, lib.Ram.Bytes[at + bytes]);
            }
    }

    [Theory]
    [InlineData("", "a", "b")]
    [InlineData("_zp", "za", "zb")]
    [InlineData("_pointer", "a", "b")]
    public void An_add_gives_the_sum_and_keeps_the_second_number(string where, string first, string second)
    {
        var lib = Compiled();
        lib.Set16("p", lib.Address("a"));
        lib.Set16("q", lib.Address("b"));
        foreach (uint x in Edges)
            foreach (uint y in Edges)
            {
                Store(lib, lib.Address(first), x, 4);
                Store(lib, lib.Address(second), y, 4);
                lib.Call("add32" + where);
                Assert.True(x + y == Load(lib, lib.Address(first), 4), $"add32{where}: ${x:X} + ${y:X} gave ${Load(lib, lib.Address(first), 4):X}");
                Assert.Equal(y, Load(lib, lib.Address(second), 4));
            }
    }

    /// <summary>The figures of spec 10: the function's bytes, and its cycles with its rts, the increments with no carry. On another platform a branch may cross a page, a cycle more.</summary>
    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("inc24", 22, 22)]
    [InlineData("inc32", 27, 22)]
    [InlineData("add32", 38, 56)]
    [InlineData("inc24_zp", 17, 20)]
    [InlineData("inc32_zp", 21, 20)]
    [InlineData("add32_zp", 26, 44)]
    public void Each_has_the_size_and_the_speed_the_spec_gives(string function, int bytes, int cycles)
    {
        var lib = Compiled();
        foreach (string v in new[] { "a24", "a", "b", "za24", "za", "zb" }) Store(lib, lib.Address(v), 1, 3);
        // Call counts the caller's jsr, 6 cycles, which the spec's figures leave out.
        Assert.Equal((bytes, cycles), (lib.Result.Sections.Single(s => s.Name == function).Size, (int)lib.Call(function) - 6));
        Assert.DoesNotContain("jsr", Listing.Code(lib.Result, function));
        Assert.DoesNotContain("),y", Listing.Code(lib.Result, function));
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_add_is_one_carry_chain()
    {
        var lib = Compiled();
        Assert.Equal("clc|lda a|adc b|sta a|lda a+1|adc b+1|sta a+1|lda a+2|adc b+2|sta a+2|lda a+3|adc b+3|sta a+3|rts", Listing.Code(lib.Result, "add32"));
    }
}
