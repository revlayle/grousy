using System.Text.RegularExpressions;

namespace Grousy.Compiler.Tests;

/// <summary>
/// V1 fixes 3 (sieve gap 1): a compound assignment whose index needs code, <c>a[(m &gt;&gt; 3) as u8] |= BIT[m.lo &amp; 7]</c>.
/// The index is computed once, first (spec 5), with the code of <c>var at: u8 = (m &gt;&gt; 3) as u8</c> then
/// <c>a[at] |= ...</c>. For arrays, split 16-bit arrays, arrays of structs and pointers.
/// </summary>
public class ComputedIndexCompoundTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 3)]
    [InlineData(255, 4)]
    [InlineData(256, 7)]
    [InlineData(1023, 1)]
    public void Each_kind_of_element_changes_once(int m, int k)
    {
        var r = Run.Program($$"""
            struct Enemy { hp: u8, x: u8 }
            data BIT: [u8; 8] = [1, 2, 4, 8, 16, 32, 64, 128]
            var a: [u8; 128]
            var w: [u16; 128]
            var e: [Enemy; 128]
            var buf: [u8; 128]
            var p: ptr u8
            var m: u16 = {{m}}
            var k: u8 = {{k}}
            var calls: u8
            fn g() -> u8 {
                calls += 1
                return 3
            }
            fn main() {
                for i in 0..128 {
                    a[i] = i
                    w[i] = 1000
                    e[i].hp = 50
                    buf[i] = 9
                }
                p = addr(buf)
                a[(m >> 3) as u8] |= BIT[m.lo & 7]
                a[(k << 2) + 1] += g()
                w[(m >> 3) as u8] -= BIT[k] as u16
                e[(m >> 3) as u8].hp ^= BIT[m.lo & 7]
                p[(k << 2) + 2] -= BIT[k]
                buf[(m >> 3) as u8] <<= 1
            }
            """);
        int at = (m >> 3) & 0xFF, kk = ((k << 2) + 1) & 0xFF;
        var a = Enumerable.Range(0, 128).Select(i => (byte)i).ToArray();
        a[at] |= (byte)(1 << (m & 7));
        a[kk] += 3;
        for (int i = 0; i < 128; i++) Assert.Equal(a[i], r.U8("a", i));
        Assert.Equal(1, r.U8("calls"));
        Assert.Equal(1000 - (1 << k), r.U8("w", at) | r.U8("w", 128 + at) << 8);   // a split array
        Assert.Equal(50 ^ (1 << (m & 7)), r.U8("e", at));   // the hp table
        var buf = Enumerable.Repeat((byte)9, 128).ToArray();
        buf[kk + 1] -= (byte)(1 << k);
        buf[at] <<= 1;
        for (int i = 0; i < 128; i++) Assert.Equal(buf[i], r.U8("buf", i));
    }

    /// <summary>Each function's code with its own name and its temporaries and locals made the same.</summary>
    private static string Shape(Run r, string function) =>
        Regex.Replace(Listing.Code(r, function), $@"{function}\.(_t\d+|at)", "T").Replace($"{function}.", "");

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_code_is_the_code_of_the_index_in_a_variable()
    {
        var r = Run.Program("""
            struct Enemy { hp: u8, x: u8 }
            data BIT: [u8; 8] = [1, 2, 4, 8, 16, 32, 64, 128]
            var a: [u8; 128]
            var w: [u16; 128]
            var e: [Enemy; 128]
            var p: ptr u8
            var m: u16 = 300
            fn array_computed() { a[(m >> 3) as u8] |= BIT[m.lo & 7] }
            fn array_local() {
                var at: u8 = (m >> 3) as u8
                a[at] |= BIT[m.lo & 7]
            }
            fn split_computed() { w[(m >> 3) as u8] += BIT[m.lo & 7] as u16 }
            fn split_local() {
                var at: u8 = (m >> 3) as u8
                w[at] += BIT[m.lo & 7] as u16
            }
            fn struct_computed() { e[(m >> 3) as u8].hp -= BIT[m.lo & 7] }
            fn struct_local() {
                var at: u8 = (m >> 3) as u8
                e[at].hp -= BIT[m.lo & 7]
            }
            fn pointer_computed() { p[(m >> 3) as u8] ^= BIT[m.lo & 7] }
            fn pointer_local() {
                var at: u8 = (m >> 3) as u8
                p[at] ^= BIT[m.lo & 7]
            }
            fn main() {
                p = addr(a)
                array_computed(); array_local()
                split_computed(); split_local()
                struct_computed(); struct_local()
                pointer_computed(); pointer_local()
            }
            """);
        foreach (var kind in new[] { "array", "split", "struct", "pointer" })
            Assert.Equal(Shape(r, $"{kind}_local"), Shape(r, $"{kind}_computed"));
        // The index's shift appears once.
        Assert.Equal(3, Listing.Instructions(r, "array_computed").Count(i => i.StartsWith("lsr")));
    }


    /// <summary>
    /// The index stays in memory across the call in the value, so each statement needs its temporary; ten
    /// statements in one function share one byte.
    /// </summary>
    [Fact]
    public void A_function_s_statements_share_one_index_temporary()
    {
        var r = Run.Program("""
            var a: [u8; 128]
            var w: [u16; 128]
            var k: u8 = 5
            var calls: u8
            fn g() -> u8 {
                calls += 1
                return calls
            }
            fn ten() {
                a[(k << 2) + 1] += g()
                a[(k << 2) + 2] -= g()
                w[(k << 2) + 3] += g() as u16
                a[(k << 2) + 4] ^= g()
                a[(k << 2) + 5] += g()
                a[(k << 3) + 1] |= g()
                w[(k << 3) + 2] -= g() as u16
                a[(k << 3) + 3] += g()
                a[(k << 3) + 4] &= g()
                a[(k << 3) + 5] += g()
            }
            fn main() {
                for i in 0..128 {
                    a[i] = i
                    w[i] = 1000
                }
                ten()
            }
            """);
        // Each index is stored just before the call: ten stores, all into one byte.
        var code = Listing.Instructions(r, "ten");
        var stores = code.Where((i, n) => n + 1 < code.Count && code[n + 1] == "jsr g").ToList();
        Assert.Equal(10, stores.Count);
        Assert.Single(stores.Distinct());
        Assert.Matches(@"^sta ten\._t\d+$", stores[0]);
        var a = Enumerable.Range(0, 128).ToArray();
        var w = Enumerable.Repeat(1000, 128).ToArray();
        int k = 5, c = 0;
        a[(k << 2) + 1] += ++c;
        a[(k << 2) + 2] -= ++c;
        w[(k << 2) + 3] += ++c;
        a[(k << 2) + 4] ^= ++c;
        a[(k << 2) + 5] += ++c;
        a[(k << 3) + 1] |= ++c;
        w[(k << 3) + 2] -= ++c;
        a[(k << 3) + 3] += ++c;
        a[(k << 3) + 4] &= ++c;
        a[(k << 3) + 5] += ++c;
        for (int i = 0; i < 128; i++)
        {
            Assert.Equal((byte)a[i], r.U8("a", i));
            Assert.Equal((ushort)w[i], r.U8("w", i) | r.U8("w", 128 + i) << 8);
        }
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_volatile_read_in_the_index_is_read_once()
    {
        var r = Run.Program("""
            data BIT: [u8; 8] = [1, 2, 4, 8, 16, 32, 64, 128]
            volatile var port: u8 @ $C000
            var a: [u8; 64]
            fn main() { a[port >> 2] |= BIT[port & 7] }
            """,
            setup: ram => ram.Bytes[0xC000] = 0x2D,
            watch: _ => [0xC000]);
        Assert.Equal(2, r.Log!.Reads(0xC000));   // once for the index, once for the value
        Assert.Equal(1 << 5, r.U8("a", 0x2D >> 2));
    }
}
