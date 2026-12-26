namespace Grousy.Compiler.Tests;

/// <summary>
/// <c>random.at</c> (spec 10.1): the value that belongs to a position, against the same formula in C#, and how unrelated
/// the values of neighbouring positions and seeds are. The formula may not change: programs' levels are made from it.
/// </summary>
public class RandomAtTests
{
    /// <summary>The formula of lib/random.grousy.</summary>
    private static ushort At(int seed, int n)
    {
        byte[] ring = [(byte)(n >> 8), (byte)seed, (byte)(seed >> 8), (byte)n];
        byte a = (byte)n, last = 0;
        for (int step = 0; step < 11; step++)
        {
            last = a;
            a = (byte)((a << 1 & 0xFF ^ ring[step % 4]) + ring[(step + 1) % 4] + (a >> 7));
            ring[step % 4] = a;
        }
        return (ushort)(last << 8 | a);
    }

    private static readonly int[] Edges = [0, 1, 255, 256, 65535];

    [Fact]
    public void Known_values_stay_the_same()
    {
        // Written out, so a change of the formula in both places fails too.
        Assert.Equal([0, 9521, 37583, 16949], new[] { At(0, 0), At(1, 0), At(0, 1), At(0x1234, 0x5678) }.Select(v => (int)v));
        var r = Run.Program("""
            import random
            var out: [u16; 4]
            fn main() {
                out[0] = random.at(0, 0)
                out[1] = random.at(1, 0)
                out[2] = random.at(0, 1)
                out[3] = random.at($1234, $5678)
            }
            """);
        Assert.Equal([0, 9521, 37583, 16949], Enumerable.Range(0, 4).Select(i => (int)r.U16At("out", i, 4)));
    }

    [Fact]
    public void At_matches_the_reference_at_the_edges_and_at_random_positions()
    {
        var random = new Random(3);
        var pairs = Edges.SelectMany(s => Edges.Select(n => (Seed: s, N: n))).ToList();
        while (pairs.Count < 100) pairs.Add((random.Next(65536), random.Next(65536)));
        string List(Func<(int Seed, int N), int> of) => string.Join(", ", pairs.Select(of));
        var r = Run.Program($$"""
            import random
            data seeds: [u16; _] = [{{List(p => p.Seed)}}]
            data places: [u16; _] = [{{List(p => p.N)}}]
            var out: [u16; 100]
            fn main() {
                for i in 0..100 { out[i] = random.at(seeds[i], places[i]) }
            }
            """);
        Assert.Equal(pairs.Select(p => At(p.Seed, p.N)), Enumerable.Range(0, 100).Select(i => r.U16At("out", i, 100)));
    }

    [Fact]
    public void At_matches_the_reference_over_4096_positions()
    {
        var r = Run.Program("""
            import random
            var sum: u16
            var n: u16
            fn main() {
                while n != 4096 {
                    sum = ((sum << 1) | (sum >> 15)) ^ random.at(777, n)
                    n += 1
                }
            }
            """);
        int sum = 0;
        for (int n = 0; n < 4096; n++) sum = ((sum << 1 | sum >> 15) & 0xFFFF) ^ At(777, n);
        Assert.Equal(sum, r.U16("sum"));
    }

    [Fact]
    public void The_order_of_the_calls_and_the_generators_do_not_matter()
    {
        var r = Run.Program("""
            import random
            var up: [u16; 32]
            var down: [u16; 32]
            var next: [u8; 32]
            var wide: u16
            fn main() {
                random.seed($BEEF)
                for i in 0..32 {
                    up[i] = random.at(5, i)
                    next[i] = random.next8()
                }
                for i in 0..32 {
                    down[31 - i] = random.at(5, 31 - i)
                }
                wide = random.next16()
            }
            """);
        var plain = Run.Program("""
            import random
            var next: [u8; 32]
            var wide: u16
            fn main() {
                random.seed($BEEF)
                for i in 0..32 { next[i] = random.next8() }
                wide = random.next16()
            }
            """);
        for (int i = 0; i < 32; i++)
        {
            Assert.Equal(At(5, i), r.U16At("up", i, 32));
            Assert.Equal(At(5, i), r.U16At("down", i, 32));
            Assert.Equal(plain.U8("next", i), r.U8("next", i));
        }
        Assert.Equal(plain.U16("wide"), r.U16("wide"));
    }

    [Fact]
    public void At_changes_no_argument_of_the_caller()
    {
        var r = Run.Program("""
            import random
            var s: u16 = $1234
            var n: u16 = $5678
            var first: u16
            var second: u16
            fn main() {
                first = random.at(s, n)
                second = random.at(s, n)
            }
            """);
        Assert.Equal((0x1234, 0x5678, 16949, 16949), (r.U16("s"), r.U16("n"), r.U16("first"), r.U16("second")));
    }

    [Fact]
    public void Main_and_a_handler_may_both_use_it()
    {
        // No private variable: no error, as for the generators (RandomTests). Its parameters' memory is shared (spec 8.1).
        GrousyCompiler.Compile("""
            import random
            var a: u16
            var b: u16
            interrupt fn h() { b = random.at(1, 2) }
            fn main() { a = random.at(3, 4) }
            """);
    }

    private static readonly int[] Seeds = [0, 1, 2, 3, 7, 42, 255, 256, 777, 1000, 0x1234, 0x5555, 0x8000, 0xBEEF, 0xFFFF];

    /// <summary>The first of 0 to 4,095's results that differ too little or too much from a neighbour's, or null.</summary>
    private static string? Related(Func<int, int, ushort> at)
    {
        var neighbours = new (string Name, int Seed, int N)[]
        {
            ("n + 1", 0, 1), ("n + 2", 0, 2), ("n + 8", 0, 8), ("n + 256", 0, 256), ("seed + 1", 1, 0), ("seed + 2", 2, 0),
            ("seed + 256", 256, 0), ("seed + 1, n + 1", 1, 1), ("seed + 1, n - 1", 1, -1),
        };
        foreach (int seed in Seeds)
            foreach (var (name, ds, dn) in neighbours)
            {
                var changed = new int[16];
                for (int n = 0; n < 4096; n++)
                {
                    int difference = at(seed, n) ^ at(seed + ds & 0xFFFF, n + dn & 0xFFFF);
                    for (int bit = 0; bit < 16; bit++) changed[bit] += difference >> bit & 1;
                }
                // Half is 2,048, with a standard deviation of 32.
                for (int bit = 0; bit < 16; bit++)
                    if (Math.Abs(changed[bit] - 2048) > 192) return $"seed {seed}, {name}: bit {bit} changes in {changed[bit]} of 4096";
            }
        return null;
    }

    /// <summary>The first byte whose values are not spread evenly over the first positions, or null.</summary>
    private static string? Uneven(Func<int, int, ushort> at)
    {
        foreach (int seed in Seeds)
            foreach (int step in new[] { 1, 8 })
                foreach (int count in new[] { 256, 4096 })
                    foreach (int shift in new[] { 0, 8 })
                    {
                        var seen = new int[256];
                        for (int n = 0; n < count; n++) seen[at(seed, n * step) >> shift & 0xFF]++;
                        // Chi-square with 255 degrees of freedom: 255 on average, with a standard deviation of 22.6.
                        double each = count / 256.0, chi = seen.Sum(s => (s - each) * (s - each) / each);
                        if (chi > 255 + 6 * 22.6) return $"seed {seed}, step {step}: chi-square {chi:F0} for the byte at bit {shift} over {count}";
                    }
        return null;
    }

    [Fact]
    public void Neighbouring_positions_and_seeds_look_unrelated() => Assert.Null(Related(At));

    [Fact]
    public void Each_bytes_values_are_spread_evenly() => Assert.Null(Uneven(At));

    [Fact]
    public void The_checks_of_the_values_find_a_formula_that_is_too_simple()
    {
        // The position and the seed joined, and one step of next16's generator: neighbours differ in the same bits each time.
        static ushort Xorshift(int seed, int n)
        {
            int x = seed ^ n;
            x ^= x << 7 & 0xFFFF;
            x ^= x >> 9;
            return (ushort)(x ^ x << 8);
        }
        Assert.NotNull(Related(Xorshift));
        Assert.NotNull(Uneven((seed, n) => (ushort)(seed + 3 * n)));
    }

    [Fact]
    public void The_cost_of_a_call()
    {
        // The numbers in docs/status.md and the skill. Nothing branches, so every call takes the same: 132 cycles with the
        // jsr and rts, and here 24 for the arguments and the result.
        static CompileResult Compile(string body) => Run.Compile($"import random\nvar v: u16\nfn main() {{\n{body}\n}}\n", platform: Targets.C64);
        static long Cycles(string body) => Run.Of(Compile(body)).Cpu.Cycles;
        const string call = "v = random.at(1, 2)\n";
        Assert.Equal((77, 156L), (Compile(call).Sections.Single(s => s.Name == "random.at").Size, Cycles(call + call) - Cycles(call)));
    }
}
