namespace Grousy.Compiler.Tests;

/// <summary>
/// lib/bcd (spec 10.1): packed decimal counters, checked against C# arithmetic on every target. The NES
/// has its own module without decimal mode (platforms/nes/bcd.grousy).
/// </summary>
public class BcdTests
{
    private const string Calls = """
            bcd.clear(0, 0)
            bcd.add(0, 0, 1)
            bcd.sub(0, 0, 1)
            bcd.add_byte(0, 1, 0)
            bcd.sub_byte(0, 1, 0)
            bcd.inc(0, 1)
            bcd.dec(0, 1)
            var l: bool = bcd.less(0, 0, 1)
            var e: bool = bcd.equal(0, 0, 1)
            var z: bool = bcd.is_zero(0, 1)
            bcd.digits(0, 0, 1)
            var t: u8 = bcd.text(0, 0, 1)
            double()
        """;

    /// <summary>double_add is inline, so a function of the test program calls it.</summary>
    private const string Imports = """
        import bcd
        var dp: ptr u8
        var dn: u8
        var dbit: u8
        fn double() { bcd.double_add(dp, dn, dbit) }
        """;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Library> Libraries = new();

    /// <summary>The library compiled for a target, once. Values passed by pointer go in its scratch RAM.</summary>
    private static Library Bcd(string target) => Libraries.GetOrAdd(target, t => new Library(Imports, Calls, platform: Targets.ByName(t)!));

    private static long Pow10(int n) => (long)System.Math.Pow(10, n);

    private static void Store(Library lib, int address, long value, int n)
    {
        for (int i = 0; i < n; i++)
        {
            int pair = (int)(value % 100);
            lib.Ram.Bytes[address + i] = (byte)(pair / 10 << 4 | pair % 10);
            value /= 100;
        }
    }

    private static long Load(Library lib, int address, int n)
    {
        long v = 0;
        for (int i = n - 1; i >= 0; i--)
        {
            byte b = lib.Ram.Bytes[address + i];
            Assert.True((b >> 4) <= 9 && (b & 15) <= 9, $"byte {b:X2} is not packed decimal");
            v = v * 100 + (b >> 4) * 10 + (b & 15);
        }
        return v;
    }

    /// <summary>0, 9, 10, 99, 100, the largest value of each width and values that carry or borrow through every byte.</summary>
    private static readonly long[] Edges =
        [0, 1, 9, 10, 11, 19, 50, 98, 99, 100, 101, 999, 1000, 4999, 5000, 9999, 10000, 12345, 99999, 100000, 999999, 1000000,
            9999999, 12345678, 50000000, 99999998, 99999999];

    /// <summary>Calls p(p, q, n) style routines. The decimal flag must be clear again on return.</summary>
    private static void TwoOperand(Library lib, string function, long a, long b, int n)
    {
        Store(lib, lib.Scratch, a, n);
        Store(lib, lib.Scratch + 0x10, b, n);
        lib.Set16($"bcd.{function}.p", lib.Scratch);
        lib.Set16($"bcd.{function}.q", lib.Scratch + 0x10);
        lib.Call($"bcd.{function}", x: n);
        Assert.False(lib.Cpu.D, "decimal mode left on");
    }

    [Theory, MemberData(nameof(TestTarget.All), MemberType = typeof(TestTarget))]
    public void Add_and_sub_for_every_pair_of_two_digit_numbers(string target)
    {
        var lib = Bcd(target);
        int p = lib.Scratch, q = p + 0x10;
        lock (lib)
            for (int a = 0; a < 100; a++)
            for (int b = 0; b < 100; b++)
            {
                TwoOperand(lib, "add", a, b, 1);
                Assert.Equal((a + b) % 100, Load(lib, p, 1));
                Assert.Equal(a + b >= 100, lib.Cpu.C);
                Assert.Equal(b, Load(lib, q, 1));
                TwoOperand(lib, "sub", a, b, 1);
                Assert.Equal(((a - b) % 100 + 100) % 100, Load(lib, p, 1));
                Assert.Equal(a < b, lib.Cpu.C);
            }
    }

    /// <summary>
    /// Every pair as the upper byte of a 2-byte value whose low byte carries (99 + 01) or borrows (00 - 01), so the
    /// carry or borrow into the upper byte is set (on the NES, add_step's other carry-in path).
    /// </summary>
    [Theory, MemberData(nameof(TestTarget.All), MemberType = typeof(TestTarget))]
    public void Add_and_sub_for_every_pair_with_a_carry_in(string target)
    {
        var lib = Bcd(target);
        int p = lib.Scratch, q = p + 0x10;
        lock (lib)
            for (int a = 0; a < 100; a++)
            for (int b = 0; b < 100; b++)
            {
                TwoOperand(lib, "add", a * 100 + 99, b * 100 + 1, 2);
                Assert.Equal((a + b + 1) % 100 * 100, Load(lib, p, 2));
                Assert.Equal(a + b + 1 >= 100, lib.Cpu.C);
                TwoOperand(lib, "sub", a * 100, b * 100 + 1, 2);
                Assert.Equal(((a - b - 1) % 100 + 100) % 100 * 100 + 99, Load(lib, p, 2));
                Assert.Equal(a < b + 1, lib.Cpu.C);
            }
    }

    [Theory, MemberData(nameof(TestTarget.All), MemberType = typeof(TestTarget))]
    public void Add_and_sub_on_edge_values_for_every_width(string target)
    {
        var lib = Bcd(target);
        lock (lib)
            for (int n = 1; n <= 4; n++)
            {
                long mod = Pow10(2 * n);
                foreach (long a in Edges.Where(v => v < mod))
                foreach (long b in Edges.Where(v => v < mod))
                {
                    TwoOperand(lib, "add", a, b, n);
                    Assert.Equal((a + b) % mod, Load(lib, lib.Scratch, n));
                    Assert.Equal(a + b >= mod, lib.Cpu.C);
                    TwoOperand(lib, "sub", a, b, n);
                    Assert.Equal(((a - b) % mod + mod) % mod, Load(lib, lib.Scratch, n));
                    Assert.Equal(a < b, lib.Cpu.C);
                }
            }
    }

    [Theory, MemberData(nameof(TestTarget.All), MemberType = typeof(TestTarget))]
    public void Less_equal_and_is_zero(string target)
    {
        var lib = Bcd(target);
        int p = lib.Scratch, q = p + 0x10;
        lock (lib)
            for (int n = 1; n <= 4; n++)
            {
                long mod = Pow10(2 * n);
                foreach (long a in Edges.Where(v => v < mod))
                foreach (long b in Edges.Where(v => v < mod))
                {
                    TwoOperand(lib, "less", a, b, n);
                    Assert.Equal(a < b, lib.Cpu.C);
                    Store(lib, p, a, n); Store(lib, q, b, n);
                    lib.Set16("bcd.equal.p", p); lib.Set16("bcd.equal.q", q);
                    lib.Call("bcd.equal", y: n);
                    Assert.Equal(a == b, lib.Cpu.C);
                }
                foreach (long a in Edges.Where(v => v < mod))
                {
                    Store(lib, p, a, n);
                    lib.Set16("bcd.is_zero.p", p);
                    lib.Call("bcd.is_zero", y: n);
                    Assert.Equal(a == 0, lib.Cpu.Z);
                }
            }
    }

    /// <summary>
    /// The largest n each doc comment gives: `equal` and `is_zero` 129 (Y starts at 128 and the `bpl` loop still
    /// reaches 0), `digits` 128 (the last pass writes dst[254] and dst[255]). Needs more than a page of scratch.
    /// </summary>
    [Fact, Trait("Platform", "c64")]
    public void Largest_lengths()
    {
        var lib = Bcd("c64");
        int p = lib.Scratch, q = p + 0x100, output = p + 0x200;
        lock (lib)
        {
            foreach (int differs in new[] { -1, 0, 128 })
            {
                for (int i = 0; i < 129; i++) { lib.Ram.Bytes[p + i] = 0x00; lib.Ram.Bytes[q + i] = 0x00; }
                if (differs >= 0) lib.Ram.Bytes[q + differs] = 0x01;
                lib.Set16("bcd.equal.p", p); lib.Set16("bcd.equal.q", q);
                lib.Call("bcd.equal", y: 129);
                Assert.Equal(differs < 0, lib.Cpu.C);
                lib.Set16("bcd.is_zero.p", q);
                lib.Call("bcd.is_zero", y: 129);
                Assert.Equal(differs < 0, lib.Cpu.Z);
            }

            for (int i = 0; i < 128; i++) lib.Ram.Bytes[p + i] = (byte)(i % 10 << 4 | (i + 1) % 10);
            lib.Set16("bcd.digits.dst", output); lib.Set16("bcd.digits.p", p); lib.Set8("bcd.digits.n", 128);
            lib.Call("bcd.digits");
            for (int i = 0; i < 128; i++)
            {
                int b = 127 - i;
                Assert.Equal(b % 10, lib.Ram.Bytes[output + 2 * i] - 0x30);
                Assert.Equal((b + 1) % 10, lib.Ram.Bytes[output + 2 * i + 1] - 0x30);
            }
        }
    }

    [Theory, MemberData(nameof(TestTarget.All), MemberType = typeof(TestTarget))]
    public void Add_byte_sub_byte_inc_and_dec(string target)
    {
        var lib = Bcd(target);
        int p = lib.Scratch;
        lock (lib)
            for (int n = 1; n <= 4; n++)
            {
                long mod = Pow10(2 * n);
                foreach (long a in Edges.Where(v => v < mod))
                {
                    foreach (int v in Enumerable.Range(0, 15).Select(i => i * 7).Append(99))
                    {
                        byte packed = (byte)(v / 10 << 4 | v % 10);
                        Store(lib, p, a, n);
                        lib.Set16("bcd.add_byte.p", p);
                        lib.Call("bcd.add_byte", a: packed, x: n);
                        Assert.Equal((a + v) % mod, Load(lib, p, n));
                        Assert.Equal(a + v >= mod, lib.Cpu.C);
                        Assert.False(lib.Cpu.D);
                        Store(lib, p, a, n);
                        lib.Set16("bcd.sub_byte.p", p);
                        lib.Call("bcd.sub_byte", a: packed, x: n);
                        Assert.Equal(((a - v) % mod + mod) % mod, Load(lib, p, n));
                        Assert.Equal(a < v, lib.Cpu.C);
                        Assert.False(lib.Cpu.D);
                    }
                    Store(lib, p, a, n);
                    lib.Set16("bcd.inc.p", p);
                    lib.Call("bcd.inc", x: n);
                    Assert.Equal((a + 1) % mod, Load(lib, p, n));
                    Assert.Equal(a + 1 == mod, lib.Cpu.C);
                    Store(lib, p, a, n);
                    lib.Set16("bcd.dec.p", p);
                    lib.Call("bcd.dec", x: n);
                    Assert.Equal(((a - 1) % mod + mod) % mod, Load(lib, p, n));
                    Assert.Equal(a == 0, lib.Cpu.C);
                }
            }
    }

    /// <summary>
    /// add_byte and sub_byte for every pair of two-digit numbers, as the low byte of a 2-byte counter whose upper
    /// byte is 99 or 0, so a carry or borrow goes on through it and wraps; inc and dec on every 2-byte value.
    /// </summary>
    [Theory, MemberData(nameof(TestTarget.All), MemberType = typeof(TestTarget))]
    public void Add_byte_sub_byte_inc_and_dec_for_every_pair(string target)
    {
        var lib = Bcd(target);
        int p = lib.Scratch;
        lock (lib)
        {
            for (int a = 0; a < 100; a++)
            for (int v = 0; v < 100; v++)
            {
                byte packed = (byte)(v / 10 << 4 | v % 10);
                Store(lib, p, 9900 + a, 2);
                lib.Set16("bcd.add_byte.p", p);
                lib.Call("bcd.add_byte", a: packed, x: 2);
                Assert.Equal((9900 + a + v) % 10000, Load(lib, p, 2));
                Assert.Equal(a + v >= 100, lib.Cpu.C);
                Store(lib, p, a, 2);
                lib.Set16("bcd.sub_byte.p", p);
                lib.Call("bcd.sub_byte", a: packed, x: 2);
                Assert.Equal((a - v + 10000) % 10000, Load(lib, p, 2));
                Assert.Equal(a < v, lib.Cpu.C);
            }
            for (int a = 0; a < 10000; a++)
            {
                Store(lib, p, a, 2);
                lib.Set16("bcd.inc.p", p);
                lib.Call("bcd.inc", x: 2);
                Assert.Equal((a + 1) % 10000, Load(lib, p, 2));
                Assert.Equal(a == 9999, lib.Cpu.C);
                Store(lib, p, a, 2);
                lib.Set16("bcd.dec.p", p);
                lib.Call("bcd.dec", x: 2);
                Assert.Equal((a + 9999) % 10000, Load(lib, p, 2));
                Assert.Equal(a == 0, lib.Cpu.C);
            }
        }
    }

    /// <summary>
    /// The six functions that change a counter return true when it wrapped (spec 10.1, decision 2026-12-12): at the
    /// values where it wraps and next to them, for 1-4 bytes, the carry or borrow running through every byte, and
    /// 99 + 99 in the top byte.
    /// </summary>
    [Theory, MemberData(nameof(TestTarget.All), MemberType = typeof(TestTarget))]
    public void Changing_functions_return_whether_the_counter_wrapped(string target)
    {
        var lib = Bcd(target);
        int p = lib.Scratch;
        lock (lib)
            for (int n = 1; n <= 4; n++)
            {
                long mod = Pow10(2 * n), top = mod / 100;
                long max = mod - 1;
                foreach (long a in new[] { 0, 1, max - 1, max, max - 98, max - 99, 99 * top, top - 1, top }.Where(v => v >= 0 && v < mod).Distinct())
                foreach (long b in new[] { 0, 1, 99, 100 % mod, max, max - a, max - a + 1, a, a + 1, 99 * top }.Where(v => v >= 0 && v < mod))
                {
                    TwoOperand(lib, "add", a, b, n);
                    Assert.Equal((a + b) % mod, Load(lib, p, n));
                    Assert.True(a + b >= mod == lib.Cpu.C, $"add {a} + {b}, {n} bytes");
                    TwoOperand(lib, "sub", a, b, n);
                    Assert.Equal(((a - b) % mod + mod) % mod, Load(lib, p, n));
                    Assert.True(a < b == lib.Cpu.C, $"sub {a} - {b}, {n} bytes");
                }
                foreach (long a in new[] { 0, 1, 98, 99, 100, max - 1, max, max - 98, max - 99, max - 100, 99 * top, top - 1, top }.Where(v => v >= 0 && v < mod).Distinct())
                {
                    foreach (int v in new[] { 0, 1, 2, 98, 99 })
                    {
                        byte packed = (byte)(v / 10 << 4 | v % 10);
                        Store(lib, p, a, n);
                        lib.Set16("bcd.add_byte.p", p);
                        lib.Call("bcd.add_byte", a: packed, x: n);
                        Assert.Equal((a + v) % mod, Load(lib, p, n));
                        Assert.True(a + v >= mod == lib.Cpu.C, $"add_byte {a} + {v}, {n} bytes");
                        Store(lib, p, a, n);
                        lib.Set16("bcd.sub_byte.p", p);
                        lib.Call("bcd.sub_byte", a: packed, x: n);
                        Assert.Equal(((a - v) % mod + mod) % mod, Load(lib, p, n));
                        Assert.True(a < v == lib.Cpu.C, $"sub_byte {a} - {v}, {n} bytes");
                    }
                    Store(lib, p, a, n);
                    lib.Set16("bcd.inc.p", p);
                    lib.Call("bcd.inc", x: n);
                    Assert.True(a == max == lib.Cpu.C, $"inc {a}, {n} bytes");
                    Store(lib, p, a, n);
                    lib.Set16("bcd.dec.p", p);
                    lib.Call("bcd.dec", x: n);
                    Assert.True(a == 0 == lib.Cpu.C, $"dec {a}, {n} bytes");
                    Assert.False(lib.Cpu.D);
                }
            }
    }

    /// <summary>A program tests the result: an add that wraps and one that does not, through a bool and in an if.</summary>
    [Theory, MemberData(nameof(TestTarget.All), MemberType = typeof(TestTarget))]
    public void A_program_tests_whether_an_add_wrapped(string target)
    {
        var m = Run.Program("""
            import bcd
            var a: [u8; 3] = [$99, $99, $99]
            var b: [u8; 3] = [$01, $00, $00]
            var c: [u8; 2] = [$00, $00]
            var w1: u8
            var w2: u8
            var w3: u8
            var w4: u8
            fn main() {
                if bcd.add(addr(a), addr(b), 3) { w1 = 1 }
                var x: bool = bcd.inc(addr(a), 3)
                if !x { w2 = 1 }
                if bcd.dec(addr(c), 2) { w3 = 1 }
                if !bcd.sub_byte(addr(c), 2, $99) { w4 = 1 }
            }
            """, platform: Targets.ByName(target)!);
        Assert.Equal(1, m.U8("w1"));
        Assert.Equal(1, m.U8("w2"));
        Assert.Equal(1, m.U8("w3"));
        Assert.Equal(1, m.U8("w4"));
        Assert.Equal(0x01, m.U8("a"));
        Assert.Equal(0x00, m.U8("c"));
        Assert.Equal(0x99, m.U8("c", 1));
    }

    [Theory, MemberData(nameof(TestTarget.All), MemberType = typeof(TestTarget))]
    public void Double_add_doubles_and_adds_the_bit(string target)
    {
        var lib = Bcd(target);
        int p = lib.Scratch;
        void Double(long a, int n, int bit)
        {
            Store(lib, p, a, n);
            lib.Ram.Bytes[p + n] = 0x55;
            lib.Set16("dp", p);
            lib.Set8("dn", n);
            lib.Set8("dbit", bit);
            lib.Call("double");
            Assert.Equal((2 * a + bit) % Pow10(2 * n), Load(lib, p, n));
            Assert.Equal(0x55, lib.Ram.Bytes[p + n]);
            Assert.False(lib.Cpu.D);
        }
        lock (lib)
        {
            // Every value of two bytes: every pair of digits, and every carry between the bytes.
            for (int a = 0; a < 10000; a++)
                for (int bit = 0; bit <= 1; bit++)
                    Double(a, 2, bit);
            for (int n = 1; n <= 4; n++)
                foreach (long a in Edges.Where(v => v < Pow10(2 * n)))
                    for (int bit = 0; bit <= 1; bit++)
                        Double(a, n, bit);
        }
    }

    [Theory, MemberData(nameof(TestTarget.All), MemberType = typeof(TestTarget))]
    public void Clear_digits_and_text(string target)
    {
        var lib = Bcd(target);
        int p = lib.Scratch, output = p + 0x20;
        int zero = target == "apple2" ? 0xB0 : 0x30;   // text_digits.ZERO
        string Text(int count) => string.Concat(Enumerable.Range(0, count).Select(i => (char)(lib.Ram.Bytes[output + i] - zero + '0')));
        lock (lib)
            for (int n = 1; n <= 4; n++)
            {
                long mod = Pow10(2 * n);
                foreach (long a in Edges.Where(v => v < mod))
                {
                    Store(lib, p, a, n);
                    lib.Set16("bcd.digits.dst", output); lib.Set16("bcd.digits.p", p); lib.Set8("bcd.digits.n", n);
                    lib.Call("bcd.digits");
                    Assert.Equal(a.ToString().PadLeft(2 * n, '0'), Text(2 * n));

                    lib.Set16("bcd.text.dst", output); lib.Set16("bcd.text.p", p); lib.Set8("bcd.text.n", n);
                    lib.Call("bcd.text");
                    string shown = a.ToString();
                    Assert.Equal(shown.Length, lib.Cpu.A);
                    Assert.Equal(shown, Text(shown.Length));

                    lib.Set16("bcd.clear.p", p); lib.Set8("bcd.clear.n", n);
                    lib.Call("bcd.clear");
                    Assert.Equal(0, Load(lib, p, n));
                }
            }
    }

    /// <summary>
    /// Best and worst cycles of each routine on a counter of 3 bytes (6 digits) over the edge values, including
    /// jsr and rts: the numbers in docs/status.md ("Library cycle counts"), for the C64 and for the NES, which has
    /// its own module. double_add is inline: its cycles are those of a function that calls it with its arguments
    /// in memory. A change in any of them fails here.
    /// </summary>
    [Theory]
    [InlineData("c64", "add 88-88, sub 94-94, add_byte 76-76, sub_byte 88-88, inc 79-79, dec 85-85, double_add 106-106")]
    [InlineData("nes", "add 176-180, sub 187-194, add_byte 60-146, sub_byte 64-149, inc 45-130, dec 47-127, double_add 147-153")]
    public void Cycle_counts(string target, string expected)
    {
        var lib = Bcd(target);
        int p = lib.Scratch, q = p + 0x10;
        var counts = new List<string>();
        void Measure(string name, Func<long, long> call)
        {
            long min = long.MaxValue, max = 0;
            foreach (long a in Edges.Where(v => v < 1000000))
            {
                long c = call(a);
                min = Math.Min(min, c);
                max = Math.Max(max, c);
            }
            counts.Add($"{name} {min}-{max}");
        }
        lock (lib)
        {
            foreach (string name in new[] { "add", "sub" })
                Measure(name, a =>
                {
                    Store(lib, p, a, 3); Store(lib, q, 12345, 3);
                    lib.Set16($"bcd.{name}.p", p); lib.Set16($"bcd.{name}.q", q);
                    return lib.Call($"bcd.{name}", x: 3);
                });
            foreach (string name in new[] { "add_byte", "sub_byte", "inc", "dec" })
                Measure(name, a =>
                {
                    Store(lib, p, a, 3);
                    lib.Set16($"bcd.{name}.p", p);
                    return lib.Call($"bcd.{name}", a: 0x25, x: 3);
                });
            Measure("double_add", a =>
            {
                Store(lib, p, a, 3);
                lib.Set16("dp", p); lib.Set8("dn", 3); lib.Set8("dbit", 1);
                return lib.Call("double");
            });
        }
        Assert.Equal(expected, string.Join(", ", counts));
    }

    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_bcd_add_in_main_survives_an_interrupt_handler_that_adds_in_binary()
    {
        var r = Run.Program("""
            import bcd
            var score: [u8; 3]
            var seven: [u8; 3]
            var acc: u8
            var diff: u8
            var ticks: u16
            interrupt fn frame() {
                acc += 57
                diff = diff - 3
                ticks += 1
            }
            fn main() {
                seven[0] = $07
                asm {
                    sei
                    lda #frame.lo
                    sta $FFFE
                    lda #frame.hi
                    sta $FFFF
                    cli
                }
                for _ in 0..200 {
                    for _ in 0..10 {
                        bcd.add(addr(score), addr(seven), 3)
                    }
                    bcd.inc(addr(score), 3)
                }
                asm { sei }
            }
            """, maxCycles: 5_000_000, irqEvery: 61);
        Assert.True(r.Interrupts > 500, $"{r.Interrupts} interrupts");
        // 2000 additions of 7 and 200 increments, each a whole number of decimal additions despite the interrupts.
        Assert.Equal(2000 * 7 + 200, r.U8("score") / 16 * 10 + r.U8("score") % 16 + 100 * (r.U8("score", 1) / 16 * 10 + r.U8("score", 1) % 16)
            + 10000 * (r.U8("score", 2) / 16 * 10 + r.U8("score", 2) % 16));
        // The handler's additions and subtractions were binary: it cleared decimal mode.
        Assert.Equal(r.U16("ticks") * 57 & 0xFF, r.U8("acc"));
        Assert.Equal(-r.U16("ticks") * 3 & 0xFF, r.U8("diff"));
        var handler = Listing.Instructions(r, "frame");
        Assert.Contains("cld", handler);
        Assert.Equal("rti", handler[^1]);
    }

    [Fact]
    public void An_unused_bcd_module_adds_no_bytes()
    {
        Assert.Equal(GrousyCompiler.Compile("fn main() { }").Image.Length, GrousyCompiler.Compile("import bcd\nfn main() { }").Image.Length);
    }
}
