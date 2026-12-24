namespace Grousy.Compiler.Tests;

/// <summary>
/// Bits moved from one variable to the next, <c>a &lt;&lt; k | b &gt;&gt; (n - k)</c> and its mirror (spec 11, V2 fixes 1): b's bits
/// go into a through the carry.
/// </summary>
public class MovedBitsTests
{
    public static TheoryData<int, string> Bytes()
    {
        var data = new TheoryData<int, string>();
        for (int k = 1; k <= 7; k++) foreach (var dest in new[] { "t", "x", "y" }) data.Add(k, dest);
        return data;
    }

    [Theory]
    [MemberData(nameof(Bytes))]
    public void All_pairs_of_bytes(int k, string dest)
    {
        // Every x and y; a checksum over y for each x, which depends on the order of the results.
        string expression = k % 2 == 0 ? $"x << {k} | y >> {8 - k}" : $"y >> {8 - k} | x << {k}";
        var r = Run.Program($$"""
            var sums: [u8; 256]
            var t: u8
            var x: u8
            var y: u8
            fn main() {
                for i in 0..=255 {
                    var s: u8 = 0
                    for j in 0..=255 {
                        x = i
                        y = j
                        {{dest}} = {{expression}}
                        s = (s ^ {{dest}}) + j
                    }
                    sums[i] = s
                }
            }
            """, maxCycles: 20_000_000);
        for (int x = 0; x < 256; x++)
        {
            int s = 0;
            for (int y = 0; y < 256; y++) s = ((s ^ ((x << k | y >> (8 - k)) & 0xFF)) + y) & 0xFF;
            Assert.Equal((x, s), (x, r.U8("sums", x)));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void A_byte_rotated_in_memory_an_element_and_a_register(int k)
    {
        var r = Run.Program($$"""
            var same: [u8; 256]
            var other: [u8; 256]
            var held: [u8; 256]
            var x: u8
            var pair: [u8; 2]
            fn main() {
                for i in 0..=255 using X {
                    x = i
                    x = x << {{k}} | x >> {{8 - k}}
                    same[i] = x
                    x = i
                    pair[1] = x >> {{k}} | x << {{8 - k}}
                    other[i] = pair[1]
                    held[i] = i << {{k}} | i >> {{8 - k}}
                }
            }
            """);
        for (int i = 0; i < 256; i++)
        {
            int left = (i << k | i >> (8 - k)) & 0xFF, right = (i >> k | i << (8 - k)) & 0xFF;
            Assert.Equal((i, left, right, left), (i, r.U8("same", i), r.U8("other", i), r.U8("held", i)));
        }
    }

    public static TheoryData<int> Counts() => [.. Enumerable.Range(1, 15)];

    [Theory]
    [MemberData(nameof(Counts))]
    public void Words_by_every_count(int k)
    {
        foreach (var dest in new[] { "t", "a", "b" })
        {
            WordShapes.Check(dest, $"a << {k} | b >> {16 - k}", (a, b, c, e) => a << k | b >> (16 - k));
            WordShapes.Check(dest, $"a >> {k} | b << {16 - k}", (a, b, c, e) => a >> k | b << (16 - k));
            WordShapes.Check(dest, $"b >> {16 - k} | a << {k}", (a, b, c, e) => a << k | b >> (16 - k));
            WordShapes.Check(dest, $"a << {k} | a >> {16 - k}", (a, b, c, e) => a << k | a >> (16 - k));
            WordShapes.Check(dest, $"b >> {k} | b << {16 - k}", (a, b, c, e) => b >> k | b << (16 - k));
            WordShapes.Check(dest, $"(c as u16) << {k} | b >> {16 - k}", (a, b, c, e) => c << k | b >> (16 - k));
        }
        // Not this shape: a plus, a signed value, counts that do not add up, a call.
        WordShapes.Check("t", $"(a << {k}) + (b >> {16 - k})", (a, b, c, e) => (a << k) + (b >> (16 - k)));
        WordShapes.Check("t", $"a << {k} | b >> {16 - k}", (a, b, c, e) => (short)a << k | (short)b >> (16 - k), signed: true);
        WordShapes.Check("t", $"a << {k} | b >> {(k == 1 ? 14 : 17 - k)}", (a, b, c, e) => a << k | b >> (k == 1 ? 14 : 17 - k));
        WordShapes.Check("a", $"a << {k} | (f() as u16) >> {16 - k}", (a, b, c, e) => a << k | c >> (16 - k));
    }

    [Theory]
    [MemberData(nameof(Bytes))]
    public void A_byte_s_bits_into_a_word(int k, string dest)
    {
        // V2 fixes 2: 24 bits, a 16-bit value above an 8-bit one. dest: t, or a (x) in place, or b (y), which is neither.
        dest = dest switch { "x" => "a", "y" => "b", _ => "t" };
        WordShapes.Check(dest, $"a << {k} | c >> {8 - k}", (a, b, c, e) => a << k | c >> (8 - k));
        WordShapes.Check(dest, $"(c >> {8 - k}) as u16 | a << {k}", (a, b, c, e) => a << k | c >> (8 - k));
        WordShapes.Check(dest, $"a << {k} | a.hi >> {8 - k}", (a, b, c, e) => a << k | a >> (16 - k));       // a rotate
        WordShapes.Check(dest, $"a << {k} | b.lo >> {8 - k}", (a, b, c, e) => a << k | (b & 0xFF) >> (8 - k));
        WordShapes.Check(dest, $"(e as u16) << {k} | c >> {8 - k}", (a, b, c, e) => e << k | c >> (8 - k));
        // Not this shape: a call, a signed byte, counts that do not add up, a plus.
        WordShapes.Check(dest, $"a << {k} | f() >> {8 - k}", (a, b, c, e) => a << k | c >> (8 - k));
        WordShapes.Check(dest, $"a << {k} | ((c as i8) >> {8 - k}) as u16", (a, b, c, e) => a << k | (sbyte)c >> (8 - k));
        WordShapes.Check(dest, $"a << {k} | c >> {(k == 7 ? 2 : 7 - k)}", (a, b, c, e) => a << k | c >> (k == 7 ? 2 : 7 - k));
        WordShapes.Check(dest, $"(a << {k}) + (c >> {8 - k})", (a, b, c, e) => (a << k) + (c >> (8 - k)));
    }

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("x = x << 1 | y >> 7", "lda y|asl a|rol x")]
    [InlineData("a = a << 1 | x >> 7", "lda x|asl a|rol a|rol a+1")]
    [InlineData("a = a << 2 | (x >> 6) as u16", "lda x|asl a|rol a|rol a+1|asl a|rol a|rol a+1")]
    [InlineData("w = a << 7 | x >> 1", "lda a+1|lsr a|lda a|ror a|sta w+1|lda x|ror a|sta w")]
    [InlineData("x = y >> 7 | x << 1", "lda y|asl a|rol x")]
    [InlineData("x = x >> 2 | y << 6", "lda y|lsr a|ror x|lsr a|ror x")]
    [InlineData("y = x << 1 | y >> 7", "lda x|asl y|rol a|sta y")]
    [InlineData("t = x << 1 | y >> 7", "lda y|asl a|lda x|rol a|sta t")]
    [InlineData("x = x << 1 | x >> 7", "lda x|asl a|rol x")]
    [InlineData("a = a >> 1 | b << 15", "lda b|lsr a|ror a+1|ror a")]
    [InlineData("a = a << 1 | b >> 15", "lda b+1|asl a|rol a|rol a+1")]
    [InlineData("b = b >> 1 | a << 15", "lda a|lsr a|ror b+1|ror b")]
    [InlineData("a = a << 8 | b >> 8", "lda a|sta a+1|lda b+1|sta a")]
    [InlineData("w = a << 7 | b >> 9", "lda a+1|lsr a|lda a|ror a|sta w+1|lda b+1|ror a|sta w")]
    public void The_shape(string statement, string code)
    {
        var r = Run.Program($"var x: u8 = 129\nvar y: u8 = 130\nvar t: u8\nvar a: u16 = 700\nvar b: u16 = 900\nvar w: u16\nfn go() {{\n    {statement}\n}}\nfn main() {{ go() }}\n");
        Assert.Equal(code + "|rts", Listing.Code(r, "go"));
    }

    [Fact]
    public void Two_statements_rotate_32_bits()
    {
        var r = Run.Program("""
            var lo: u16 = $CDEF
            var hi: u16 = $89AB
            fn main() {
                var bits = lo
                lo = lo << 7 | hi >> 9
                hi = hi << 7 | bits >> 9
            }
            """);
        Assert.Equal(System.Numerics.BitOperations.RotateLeft(0x89ABCDEF, 7), (uint)(r.U16("hi") << 16 | r.U16("lo")));
    }

    [Trait("Platform", "c64")]
    [Theory]
    [MemberData(nameof(Counts))]
    public void Words_that_share_one_byte(int k)
    {
        // A store to x's high byte changes y's low byte. Two variables that overlap so are an error (spec 4, E0963);
        // it does not find a struct's field, which these shapes leave to the general code.
        // Not y = x >> k | ...: the general code stores y's low byte before it reads x's high one (status, Known limitations).
        const int X = 0x17E9, Y = 0x9617;
        foreach (var (dest, expression, expected) in new[]
        {
            ("x", $"y >> {k} | x << {16 - k}", Y >> k | X << (16 - k)),
            ("x", $"x >> {k} | y << {16 - k}", X >> k | Y << (16 - k)),
            ("y", $"y >> {k} | x << {16 - k}", Y >> k | X << (16 - k)),
        })
        {
            var r = Run.Program($"struct S {{ w: u16 }}\nvar x: u16 @ $C200\nvar y: S @ $C201\nfn main() {{\n    x = ${X:X4}\n    y.w = ${Y:X4}\n    {(dest == "y" ? "y.w" : dest)} = {expression.Replace("y", "y.w")}\n}}\n");
            Assert.Equal((dest, expression, expected & 0xFFFF), (dest, expression, r.U16(dest)));
        }
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Volatile_memory_is_read_and_written_once()
    {
        var r = Run.Program("""
            volatile var x: u8 = $81
            volatile var y: u8 = $C0
            fn main() {
                x = x << 1 | y >> 7
            }
            """, watch: p => [p.Symbols["x"], p.Symbols["y"]]);
        Assert.Equal(3, r.U8("x"));
        Assert.DoesNotContain("rol x", Listing.Instructions(r));
    }
}
