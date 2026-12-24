namespace Grousy.Compiler.Tests;

/// <summary>
/// A volatile 16-bit value shifted by 8 or more (spec 4, decision 2026-12-23): both bytes are read once, the low
/// byte first, though the result needs only one. Checked on the bus for every kind of place and every form of the shift.
/// </summary>
[Trait("Platform", "c64")]
public class VolatileByteShiftTests
{
    private const int V = 0x9A5B, U = 0x1234;

    /// <summary>A volatile 16-bit place: its declarations, how the source names it, and the addresses of its bytes.</summary>
    private sealed record Place(string Declarations, string Text, int Lo, int Hi);

    // T is the element type, u16 or i16; INIT is the value X starts with, where the startup code sets it. Arrays of 16-bit values are split: all low bytes, then all high bytes.
    private static readonly Dictionary<string, Place> Places = new()
    {
        ["variable"] = new("volatile var v: T @ $C000", "v", 0xC000, 0xC001),
        ["in zero page"] = new("volatile var v: T @ $FB", "v", 0xFB, 0xFC),
        ["volatile area"] = new("var v: T @ $D7F0", "v", 0xD7F0, 0xD7F1),
        ["two roots"] = new("var v: T = INIT\ninterrupt fn h() { v = 0 }\nvar at: u16 = addr(h)", "v", -1, -1),
        ["constant element"] = new("volatile var a: [T; 4] @ $C000", "a[1]", 0xC001, 0xC005),
        ["element"] = new("volatile var a: [T; 4] @ $C000", "a[i]", 0xC002, 0xC006),
        ["field"] = new("struct S { pad: u8, f: T }\nvolatile var s: S @ $C000", "s.f", 0xC001, 0xC002),
        ["field of an element"] = new("struct S { pad: u8, f: T }\nvolatile var s: [S; 4] @ $C000", "s[i].f", 0xC006, 0xC00A),
        ["constant pointer"] = new("const P: ptr T = $C000 as ptr T", "P[1]", 0xC002, 0xC003),
        ["constant pointer, variable index"] = new("const P: ptr T = $C000 as ptr T", "P[i]", 0xC004, 0xC005),
        ["pointer"] = new("var p: ptr T = $C000 as ptr T", "p[1]", 0xC002, 0xC003),
        ["pointer, variable index"] = new("var p: ptr T = $C000 as ptr T", "p[i]", 0xC004, 0xC005),
        ["field through a pointer"] = new("struct S { pad: u8, f: T }\nvar p: ptr S = $C000 as ptr S", "p.f", 0xC001, 0xC002),
    };

    /// <summary>A statement with the place written X, and what it leaves in t (or in b, a byte, or in X itself) given X's value and u's.</summary>
    private sealed record Statement(string Text, Func<int, int, int> Value, string Result = "t", string Type = "u16");

    private static readonly List<Statement> Statements = [.. Forms()];

    private static IEnumerable<Statement> Forms()
    {
        for (int k = 8; k <= 15; k++)
        {
            int n = k;
            yield return new($"t = X >> {n}", (x, u) => x >> n);
            yield return new($"t = X << {n}", (x, u) => x << n);
            yield return new($"i16: t = (X >> {n}) as u16", (x, u) => (short)x >> n, Type: "i16");
            yield return new($"i16: t = (X << {n}) as u16", (x, u) => x << n, Type: "i16");
            yield return new($"X >>= {n}", (x, u) => x >> n, "X");
            yield return new($"X <<= {n}", (x, u) => x << n, "X");
            yield return new($"i16: X >>= {n}", (x, u) => (short)x >> n, "X", "i16");
        }
        foreach (int k in new[] { 8, 9, 15 })
        {
            int n = k;
            yield return new($"t = u + (X << {n})", (x, u) => u + (x << n));
            yield return new($"t = (X << {n}) + u", (x, u) => u + (x << n));
            yield return new($"t = u - (X << {n})", (x, u) => u - (x << n));
            yield return new($"t = u | (X << {n})", (x, u) => u | (x << n));
            yield return new($"t = u ^ (X << {n})", (x, u) => u ^ (x << n));
            yield return new($"t = u & (X << {n})", (x, u) => u & (x << n));
            yield return new($"t = (X << {n}) | c", (x, u) => (x << n) | 0x47);
            yield return new($"t = (X << {n}) + 300", (x, u) => (x << n) + 300);
            yield return new($"t = u + (X >> {n})", (x, u) => u + (x >> n));
            yield return new($"t = (X >> {n}) + u", (x, u) => u + (x >> n));
            yield return new($"t = u - (X >> {n})", (x, u) => u - (x >> n));
            yield return new($"t = u | (X >> {n})", (x, u) => u | (x >> n));
            yield return new($"t = u ^ (X >> {n})", (x, u) => u ^ (x >> n));
            yield return new($"t = u & (X >> {n})", (x, u) => u & (x >> n));
            yield return new($"t = u + (X >> {n}) + 5", (x, u) => u + (x >> n) + 5);
            yield return new($"t = c + (X >> {n})", (x, u) => 0x47 + (x >> n));
            yield return new($"t = ((X >> {n}) ^ u) & 511", (x, u) => ((x >> n) ^ u) & 511);
            yield return new($"t += X >> {n}", (x, u) => 0x0F00 + (x >> n));
            yield return new($"t += X << {n}", (x, u) => 0x0F00 + (x << n));
            yield return new($"t |= X << {n}", (x, u) => 0x0F00 | (x << n));
            yield return new($"t -= X >> {n}", (x, u) => 0x0F00 - (x >> n));
            yield return new($"b = (X >> {n}) as u8", (x, u) => x >> n, "b");
            yield return new($"b = (X << {n}) as u8", (x, u) => 0, "b");
            yield return new($"b = (X >> {n}).lo", (x, u) => x >> n, "b");
            yield return new($"b = (X << {n}).hi", (x, u) => (x << n) >> 8, "b");
            yield return new($"b = ((X >> {n}) as u8) + c", (x, u) => (x >> n) + 0x47, "b");
            yield return new($"b = tab[((X >> {n}) as u8) & 3]", (x, u) => 10 + ((x >> n) & 3), "b");
            yield return new($"w[1] = X >> {n}\nt = w[1]", (x, u) => x >> n);
            yield return new($"w[j] = u + (X << {n})\nt = w[j]", (x, u) => u + (x << n));
            yield return new($"t = same(X >> {n})", (x, u) => x >> n);
            yield return new($"t = same(X << {n})", (x, u) => x << n);
            yield return new($"b = low((X >> {n}) as u8)", (x, u) => x >> n, "b");
            yield return new($"if (X >> {n}) == {V >> n} {{ b = 1 }}", (x, u) => 1, "b");
            yield return new($"if (X << {n}) != {(V << n) & 0xFFFF} {{ b = 1 }}", (x, u) => 0, "b");
            yield return new($"if (X >> {n}) != 0 {{ b = 1 }}", (x, u) => 1, "b");
            yield return new($"if (X >> {n}) < u {{ b = 1 }}", (x, u) => (x >> n) < u ? 1 : 0, "b");
            yield return new($"if u >= (X << {n}) {{ b = 1 }}", (x, u) => u >= ((x << n) & 0xFFFF) ? 1 : 0, "b");
            yield return new($"if (X << {n}) >= 512 {{ b = 1 }}", (x, u) => ((x << n) & 0xFFFF) >= 512 ? 1 : 0, "b");
            yield return new($"i16: if (X >> {n}) < 0 {{ b = 1 }}", (x, u) => 1, "b", "i16");
            yield return new($"t = (X >> {n}) << 1", (x, u) => (x >> n) << 1);
        }
        yield return new("t = u << 8 | X >> 8", (x, u) => u << 8 | x >> 8);
        yield return new("t = X << 8 | u >> 8", (x, u) => x << 8 | u >> 8);
        yield return new("t = u << 1 | X >> 15", (x, u) => u << 1 | x >> 15);
        yield return new("t = X << 15 | u >> 1", (x, u) => x << 15 | u >> 1);
        yield return new("t = t << 1 | X >> 15", (x, u) => 0x0F00 << 1 | x >> 15);
        yield return new("t = X << 8 | c as u16", (x, u) => x << 8 | 0x47);
        // One byte is read where the source names one.
        yield return new("b = X.lo", (x, u) => x & 0xFF, "b");
        yield return new("b = X.hi", (x, u) => x >> 8, "b");
        yield return new("b = X as u8", (x, u) => x & 0xFF, "b");
        yield return new("b = (X as i16) as u8", (x, u) => x & 0xFF, "b");
        yield return new("t = (X.hi as u16) << 8", (x, u) => x & 0xFF00);
    }

    public static TheoryData<string> PlaceNames => [.. Places.Keys];

    [Theory]
    [MemberData(nameof(PlaceNames))]
    public void Both_bytes_are_read_once_low_byte_first(string placeName)
    {
        var place = Places[placeName];
        var wrong = new List<string>();
        foreach (var s in Statements)
        {
            string statement = s.Text.Replace("i16: ", "").Replace("X", place.Text);
            var c = $$"""
                {{place.Declarations.Replace("INIT", s.Type == "i16" ? "-26021" : "39515").Replace("T", s.Type)}}
                var t: u16 = $0F00
                var u: u16 = {{U}}
                var b: u8
                var c: u8 = $47
                var i: u8 = 2
                var j: u8 = 1
                var w: [u16; 3]
                data tab: [u8; 4] = [10, 11, 12, 13]
                fn same(x: u16) -> u16 { return x }
                fn low(x: u8) -> u8 { return x }
                fn main() {
                    {{statement}}
                }
                """;
            (int lo, int hi) = (place.Lo, place.Hi);
            if (lo < 0) { lo = Run.Compile(c).Symbols["v"]; hi = lo + 1; }
            var r = Run.Program(c,
                setup: ram => { ram.Bytes[lo] = V & 0xFF; ram.Bytes[hi] = V >> 8; }, watch: _ => [lo, hi]);
            int result = s.Result switch { "b" => r.Ram.Bytes[r.Address("b")], "X" => r.Ram.Bytes[lo] | r.Ram.Bytes[hi] << 8, _ => r.U16("t") };
            int expected = s.Value(V, U) & (s.Result == "b" ? 0xFF : 0xFFFF);
            string reads = string.Join(" ", r.Log!.Accesses.Where(a => !a.IsWrite).Select(a => a.Address == lo ? "lo" : "hi"));
            string wanted = s.Text.Contains("X.lo") || s.Text.Contains("as u8") && !s.Text.Contains("X >") && !s.Text.Contains("X <") ? "lo" : s.Text.Contains("X.hi") ? "hi" : "lo hi";
            if (result != expected || reads != wanted)
                wrong.Add($"{s.Text}: ${result:X4}, expected ${expected:X4}; reads {reads}");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {Statements.Count}:\n" + string.Join("\n", wrong));
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_other_byte_costs_one_instruction_and_an_ordinary_word_none()
    {
        var r = Run.Program("""
            volatile var v: u16 @ $C000
            var o: u16
            var u: u16
            var t: u16
            fn v_right() { t = v >> 8 }
            fn v_left() { t = v << 8 }
            fn v_right9() { t = v >> 9 }
            fn v_left_add() { t = u + (v << 8) }
            fn v_right_add() { t = u + (v >> 8) }
            fn o_right() { t = o >> 8 }
            fn o_left() { t = o << 8 }
            fn o_right9() { t = o >> 9 }
            fn o_left_add() { t = u + (o << 8) }
            fn o_right_add() { t = u + (o >> 8) }
            fn main() {
                v_right(); v_left(); v_right9(); v_left_add(); v_right_add()
                o_right(); o_left(); o_right9(); o_left_add(); o_right_add()
            }
            """);
        Assert.Equal("lda v|lda v+1|sta t|lda #$00|sta t+1|rts", Listing.Code(r, "v_right"));
        Assert.Equal("lda v|bit v+1|sta t+1|lda #$00|sta t|rts", Listing.Code(r, "v_left"));
        Assert.Equal("lda v|lda v+1|lsr a|sta t|lda #$00|sta t+1|rts", Listing.Code(r, "v_right9"));
        Assert.Equal("lda u|sta t|lda v|bit v+1|clc|adc u+1|sta t+1|rts", Listing.Code(r, "v_left_add"));
        Assert.Equal("lda v|lda v+1|clc|adc u|sta t|lda u+1|adc #$00|sta t+1|rts", Listing.Code(r, "v_right_add"));
        Assert.Equal("lda o+1|sta t|lda #$00|sta t+1|rts", Listing.Code(r, "o_right"));
        Assert.Equal("lda o|sta t+1|lda #$00|sta t|rts", Listing.Code(r, "o_left"));
        Assert.Equal("lda o+1|lsr a|sta t|lda #$00|sta t+1|rts", Listing.Code(r, "o_right9"));
        Assert.Equal("lda u|sta t|lda u+1|clc|adc o|sta t+1|rts", Listing.Code(r, "o_left_add"));
        Assert.Equal("lda o+1|clc|adc u|sta t|lda u+1|adc #$00|sta t+1|rts", Listing.Code(r, "o_right_add"));
    }
}
