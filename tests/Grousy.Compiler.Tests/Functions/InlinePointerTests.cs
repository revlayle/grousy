namespace Grousy.Compiler.Tests;

/// <summary>An <c>inline fn</c> uses the variable behind its pointer (spec 6.2, V2 fixes 2).</summary>
public class InlinePointerTests
{
    private const string Shapes = """
        struct Long { lo: u16, hi: u16 }
        struct Mixed { a: u8, w: u16, t: [u8; 3], v: [u16; 2] }
        const SCREEN: ptr u8 = $C000
        var x: Long
        var y: Long
        var m: Mixed
        var bytes: [u8; 16]
        var words: [u16; 4]
        linear var pairs: [u16; 4]
        linear var longs: [Long; 4]
        var n: u8 = 3
        var k: u8
        var w: u16
        var q: ptr u8

        """;

    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("inline fn f(p: ptr u8, i: u8) { p[i] = 7 }", "f(addr(bytes), n)", "lda #$07|ldx n|sta bytes,x")]
    [InlineData("inline fn f(p: ptr u8, i: u8 using Y) -> u8 { return p[i] }", "k = f(addr(bytes) + 2, n)", "ldy n|lda bytes+2,y|sta k")]
    [InlineData("inline fn f(p: ptr Long) { p.hi += 1 }", "f(addr(x))", "inc x+2|bne f.inc0|inc x+3")]
    [InlineData("inline fn f(p: ptr Long) -> u8 { return p.lo.lo }", "k = f((addr(longs) as ptr Long) + 8)", "lda longs+8|sta k")]
    [InlineData("inline fn f(p: ptr Long, r: ptr Long) {\n p.lo += r.lo\n if p.lo < r.lo { p.hi += 1 }\n p.hi += r.hi\n }", "f(addr(x), addr(y))",
        "clc|lda x|adc y|sta x|lda x+1|adc y+1|sta x+1|lda x+2|adc y+2|sta x+2|lda x+3|adc y+3|sta x+3")]
    [InlineData("inline fn f(p: ptr u8) { p[2] = 1 }", "f(SCREEN + 40)", "lda #$01|sta $C02A")]
    [InlineData("inline fn f(p: ptr u8) { for i in 0..40 { p[i] = 0 } }", "f(SCREEN + 40)", "ldx #$00|txa|sta $C028,x|inx|cpx #$28|bne f.for3")]
    [InlineData("inline fn f(p: ptr u8) { q = p + 1 }", "f(addr(bytes))", "lda #(bytes+1).lo|sta q|lda #(bytes+1).hi|sta q+1")]
    [InlineData("inline fn g(p: ptr u8) { p[1] = 4 }\ninline fn f(p: ptr u8) { g(p + 2) }", "f(addr(bytes))", "lda #$04|sta bytes+3")]
    public void The_shape(string function, string call, string code)
    {
        var r = Run.Compile(Shapes + function + $"\nfn go() {{ {call} }}\nfn main() {{ go() }}\n");
        string Normal(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"(\.[a-z]+)\d+", "$1");
        Assert.Equal(Normal(code + "|rts"), Normal(Listing.Code(r, "go")));
        Assert.DoesNotContain(r.Variables.Keys, v => v.EndsWith("f.p"));
    }

    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("inline fn f(p: ptr u8) { p += 1\n p[0] = 1 }", "f(addr(bytes))")]              // assigned
    [InlineData("inline fn f(p: ptr u8) { p[0] = 1 }", "f(q)")]                                // known only at run time
    [InlineData("inline fn f(p: ptr u8) { p[0] = 1 }", "f(addr(bytes) + n)")]
    [InlineData("inline fn f(p: ptr u8) {\n asm {\n ldy #0\n lda #1\n sta (p),y\n }\n }", "f(addr(bytes))")]
    [InlineData("fn f(p: ptr u8) { p[0] = 1 }", "f(addr(bytes))")]                             // not inline
    public void The_pointer_stays(string function, string call)
    {
        var r = Run.Program(Shapes + function + $"\nfn go() {{ {call} }}\nfn main() {{\n    q = addr(bytes)\n    go()\n}}\n");
        Assert.Contains(Listing.Instructions(r, function.StartsWith("inline") ? "go" : "f"), i => i.Contains("),y"));
        Assert.Contains((byte)1, r.Ram.Bytes.AsSpan(r.Address("bytes"), 4).ToArray());
    }

    /// <summary>Helpers with every kind of use; each program is run with them inline and called, and must end the same.</summary>
    private const string Helpers = """
        KIND add(p: ptr Long, r: ptr Long) {
            p.lo += r.lo
            if p.lo < r.lo { p.hi += 1 }
            p.hi += r.hi
        }
        KIND rotate(p: ptr Long) {
            var top: u16 = p.hi
            p.hi = p.hi << 3 | p.lo >> 13
            p.lo = p.lo << 3 | top >> 13
        }
        KIND swap(p: ptr u8, r: ptr u8, count: u8) {
            for i in 0..count {
                var t: u8 = p[i]
                p[i] = r[i]
                r[i] = t
            }
        }
        KIND shift_up(p: ptr u8, count: u8) {
            for i in count..0 step -1 { p[i] = p[i - 1] }
        }
        KIND sum(p: ptr u16, count: u8) -> u16 {
            var s: u16 = 0
            for i in 0..count {
                s += p[i]
                p[i] = s ^ p[0]
            }
            return s
        }
        KIND mixed(p: ptr Mixed, i: u8) -> u8 {
            p.a += 1
            p.w = p.w - p.a
            p.t[i] = p.w.hi
            p.v[1] = p.w + p.v[0]
            p.v[i & 1] += 257
            return p.t[i] ^ p.v[1].lo
        }
        KIND far(p: ptr u8, i: u8) -> u8 { return (p + 256)[i] + (p + i)[1] }
        KIND same(p: ptr u8, r: ptr u8) -> bool { return p == r }
        KIND chain(p: ptr Long, r: ptr Long) {
            add(p, r)
            rotate(p)
        }

        """;

    [Theory]
    [InlineData("add(addr(x), addr(y))")]
    [InlineData("add(addr(x), addr(x))")]                          // the same variable for two parameters
    [InlineData("add((addr(longs) as ptr Long) + 4, (addr(longs) as ptr Long) + 4)")]
    [InlineData("add((addr(longs) as ptr Long) + 4, (addr(longs) as ptr Long) + 8)")]
    [InlineData("chain(addr(x), addr(y))")]
    [InlineData("chain((addr(longs) as ptr Long) + 12, addr(x))")]
    [InlineData("rotate(addr(y))")]
    [InlineData("swap(addr(bytes), addr(bytes) + 8, 8)")]
    [InlineData("swap(addr(bytes), addr(bytes) + 3, 9)")]          // they overlap
    [InlineData("swap(addr(bytes) - 1 + 1, addr(m) as ptr u8, 5)")]
    [InlineData("swap(addr(x) as ptr u8, addr(words), 4)")]
    [InlineData("swap(addr(bytes), addr(bytes), n)")]
    [InlineData("shift_up(addr(bytes) + 1, 14)")]
    [InlineData("w = sum(addr(pairs), 4)")]
    [InlineData("w = sum(addr(pairs) + 2, n)")]
    [InlineData("w = sum(addr(x) as ptr u16, 2)")]
    [InlineData("for i in 0..2 { k += mixed(addr(m), i) }")]
    [InlineData("k = far(addr(long_buffer) + 100, 9)")]
    [InlineData("if same(addr(bytes), addr(bytes)) { k = 1 }\n    if same(addr(bytes), addr(long_buffer)) { k += 2 }")]
    [InlineData("k = far(FIXED, n)\n    swap(FIXED + 256, addr(bytes), 5)")]
    [InlineData("swap(addr(at_c), FIXED + 254, 5)")]               // two names for one place, across a page
    [InlineData("swap(addr(bytes), q, 4)\n    swap(q, addr(words), 4)\n    swap(addr(bytes), addr(words), 4)")]   // some known, some not
    public void Inline_gives_what_a_call_gives(string statements)
    {
        string Program(string kind) => Shapes + Helpers.Replace("KIND", kind) + $$"""
            const FIXED: ptr u8 = $C400
            var at_c: [u8; 8] @ $C4FF
            var long_buffer: [u8; 700]
            fn main() {
                x.lo = $FFF0
                x.hi = $89AB
                y.lo = $1234
                y.hi = $7FFF
                m.a = 250
                m.w = 249
                for i in 0..16 { bytes[i] = i ^ $5A }
                for i in 0..4 {
                    words[i] = (i as u16) << 8 | 200
                    pairs[i] = (i as u16) + $FE01
                    longs[i].lo = (i as u16) + $8000
                    longs[i].hi = (i as u16) << 6
                }
                q = addr(long_buffer)
                for i in 0..=255 {
                    q[i] = i
                    (q + 256)[i] = i ^ 77
                    FIXED[i] = i + 3
                    (FIXED + 256)[i] = i ^ 3
                }
                {{statements}}
                {{statements}}
            }
            """;
        var (mine, called) = (Run.Program(Program("inline fn")), Run.Program(Program("fn")));
        foreach (var v in called.Result.Variables.Values.Where(v => v.Function is null && !v.IsData && v.Name != "q"))
        {
            var (a, b) = (mine.Ram.Bytes.AsSpan(mine.Address(v.Name), v.Size).ToArray(), called.Ram.Bytes.AsSpan(v.Address, v.Size).ToArray());
            Assert.True(a.SequenceEqual(b), $"{v.Name}: {Convert.ToHexString(a)}, called {Convert.ToHexString(b)}\n{Listing.Text(mine)}");
        }
        Assert.Equal(called.Ram.Bytes.AsSpan(0xC400, 512).ToArray(), mine.Ram.Bytes.AsSpan(0xC400, 512).ToArray());
    }

    [Fact]
    public void Copies_do_not_disturb_one_another()
    {
        // The body is shared: a copy with the variable, one with a pointer, one from a handler's side of the program.
        var r = Run.Program(Shapes + """
            var got: [u8; 3]
            inline fn total(p: ptr u8, count: u8) -> u8 {
                var s: u8 = 0
                for i in 0..count { s += p[i] }
                return s
            }
            fn other() -> u8 { return total(addr(words), 8) }
            fn main() {
                for i in 0..16 { bytes[i] = i }
                words[1] = 5
                q = addr(bytes)
                got[0] = total(addr(bytes), 16)
                got[1] = total(q, 4)
                got[2] = total(addr(bytes) + 1, 2) + other()
            }
            """);
        Assert.Equal((120, 6, 8), (r.U8("got"), r.U8("got", 1), r.U8("got", 2)));
    }

    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_variable_shared_with_a_handler_is_volatile_and_an_ordinary_one_is_not()
    {
        var r = Run.Program("""
            import c64
            var flag: u8
            var plain: u8
            var n: u8
            inline fn wait(p: ptr u8) { while p[0] == 0 { } }
            inline fn twice(p: ptr u8) {
                if p[0] != 0 { n = p[0] }
            }
            interrupt fn tick() { flag = 1 }
            fn main() {
                c64.kernal_off()
                c64.set_irq(addr(tick))
                c64.interrupts_on()
                wait(addr(flag))
                twice(addr(flag))
                twice(addr(plain))
            }
            """, irqEvery: 2000);
        Assert.True(r.Interrupts > 0);
        var code = Listing.Instructions(r);
        // The wait and two reads; one read where the memory is ordinary.
        Assert.Equal(3, code.Count(i => i.EndsWith(" flag")));
        Assert.Equal(1, code.Count(i => i.EndsWith(" plain")));
    }
}
