using System.Security.Cryptography;
using Grousy.Compiler;
using Grousy.Cpu;

namespace Grousy.Compiler.Tests;

/// <summary>Smashy smashy's known result across the machines (question 189).</summary>
public partial class ValidationTests
{
    /// <summary>The memory block that a small program with smashy smashy's modules needs: on the NES, the game's board.</summary>
    private static string? SmashyBuild(string machine) => machine == "nes" ? """{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] } }""" : null;

    public sealed class SmashyEveryMachine
    {
        // Generates a level and its platform map from each of SEEDS seeds, and stops at done() after each.
        private const string SmashyLevels = """
            import levelgen
            import nav

            const SEEDS: u8 = 20
            data level: [u8; 5] = [1, 2, 5, 9, 15]

            var seed: u8

            asm fn done() {
                nop
            }

            fn main() {
                var l: u8 = 0
                for s in 0..SEEDS {
                    seed = s
                    levelgen.rnd_x = s
                    levelgen.rnd_c = $C2
                    levelgen.rnd_a = s << 3
                    levelgen.rnd_b = $37
                    levelgen.generate(level[l])
                    nav.new_level()
                    done()
                    l += 1
                    if l == len(level) {
                        l = 0
                    }
                }
            }
            """;

        public static TheoryData<string> SmashyMachines => ["c64", "atari", "apple2", "nes"];

        [Theory]
        [MemberData(nameof(SmashyMachines))]
        public void Smashy_smashy_generates_the_same_levels_on_every_machine(string machine)
        {
            // What does not depend on timing: the levels generated from a set of seeds, and the finished platform map and
            // route tables of each. Every machine is compared with one file.
            string dir = FindExample("smashy-smashy");
            string path = Path.Combine(dir, "src", "levels.grousy");
            var platform = Platform.ByName(machine)!;
            var result = GrousyCompiler.Compile(SmashyLevels, new() { Platform = platform, SourcePath = path, Build = TestTarget.Build("", platform, SmashyBuild(machine), path) });
            int done = result.Symbols["done"];
            var parts = new List<(string, IEnumerable<string>)>();
            var r = Run.Of(result, maxCycles: 200_000_000, until: run =>
            {
                if (run.Cpu.PC == done) parts.Add(SmashyLevel(run));
                return false;
            });
            Assert.Equal(20, parts.Count);
            Assert.Empty(r.IndexErrors);
            Expect(Path.Combine(dir, "expected", "levels.txt"), "Smashy smashy's generated levels and their route tables, the same on every machine", [.. parts]);
        }

        /// <summary>The level's tiles, its platforms with their links, and a hash of the map's other tables.</summary>
        private static (string, IEnumerable<string>) SmashyLevel(Run run)
        {
            int count = run.U8("nav.f_count"), set = run.U8("nav.fp");
            var platforms = Enumerable.Range(0, count).Select(p =>
            {
                int first = run.U8("nav.plat_link", set + p);
                var links = Enumerable.Range(first, run.U8("nav.plat_nlinks", set + p)).Select(l =>
                    $"{run.U8("nav.link_col", l)}/{run.U8("nav.link_kind", l)}/{run.U8("nav.link_to", l)}");
                return $"platform {p}: row {run.U8("nav.plat_row", set + p)}, columns {run.U8("nav.plat_start", set + p)}-{run.U8("nav.plat_end", set + p)}, "
                    + $"links from {first} (column/kind/to): {string.Join(" ", links)}";
            });
            // platform_of for every cell of rows 0-10, then next_link and hops for each pair of platforms
            var tables = new List<byte>(run.Ram.Bytes.AsSpan(run.U16("nav.f_pof"), 11 * 20).ToArray());
            foreach (string table in new[] { "nav.f_next", "nav.f_hops" })
                for (int p = 0; p < count; p++)
                    tables.AddRange(run.Ram.Bytes.AsSpan(run.U16(table) + 32 * p, count).ToArray());
            string hash = Convert.ToHexString(SHA256.HashData([.. tables]))[..16];
            return ($"seed {run.U8("seed")}: {run.U8("levelgen.attempts")} tries, route tables {hash}",
                [.. Rows(run.Ram, run.Address("tilemap.tiles"), 240, 20, 0xFF), .. platforms]);
        }
    }
}
