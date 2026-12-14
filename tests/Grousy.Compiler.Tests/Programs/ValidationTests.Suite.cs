using Grousy.Compiler;

namespace Grousy.Compiler.Tests;

/// <summary>
/// V1 batch 6: the programs written for the suite, in <c>validation/all/</c>, each built for all four machines. The
/// logic is shared and a small front end per machine shows the result on the text screen. The known result is
/// memory after main returns, checked against results computed here, the same on every machine.
/// </summary>
public partial class ValidationTests
{
    /// <summary>Boots a disk in AppleWin on an enhanced IIe and takes a shot every 3 s until one matches the expected
    /// one, for at most <paramref name="shotCount"/> shots; GROUSY_UPDATE_VALIDATION=1 writes the shot at
    /// <paramref name="updateSeconds"/>, which must be looked at. <paramref name="hint"/> ends the failure message.</summary>
    private static void ExpectAppleWinScreenshot(Xunit.Abstractions.ITestOutputHelper output, string disk, string shots, string expected, int updateSeconds = 30, int shotCount = 40, string hint = "")
    {
        string script = Path.Combine(FindRepositoryFolder("tests"), "tools", "applewin-shot.ps1");
        if (Environment.GetEnvironmentVariable("GROUSY_UPDATE_VALIDATION") == "1")
        {
            RunScript(script, disk, shots + ".png", updateSeconds.ToString(), "-model", "apple2ee");
            ExpectScreenshot(shots + ".png", expected);
            return;
        }
        Assert.True(File.Exists(expected), $"{expected} is missing: run the tests with GROUSY_UPDATE_VALIDATION=1 to write it, and look at it");
        double closest = 1;
        int? matched = null;
        int[] seconds = [.. Enumerable.Range(1, shotCount).Select(i => 3 * i)];
        void Compare(string line)
        {
            if (matched is not null || !line.StartsWith("saved ")) return;
            string shot = line["saved ".Length..];
            double difference = Png.Difference(shot, expected);
            closest = Math.Min(closest, difference);
            if (difference > ScreenshotTolerance) return;
            matched = int.Parse(Path.GetFileNameWithoutExtension(shot).Split('-')[^1]);
            File.WriteAllText(shots + ".stop", "");
        }
        RunScript(script, TimeSpan.FromSeconds(seconds[^1] + 60), Compare,
            disk, shots + ".png", string.Join(",", seconds), "-model", "apple2ee");
        Assert.True(matched is not null, $"no shot in {seconds[^1]} s matched {expected}: the closest differs in {closest:P2} of its "
            + $"pixels (at most {ScreenshotTolerance:P0} may){hint}");
        output.WriteLine($"matched at {matched} s, {closest:P2} of the pixels different");
    }

    public sealed class Suite(Xunit.Abstractions.ITestOutputHelper output)
    {
        public static TheoryData<string> SuiteTargets => new() { "c64", "atari", "apple2", "nes" };

        /// <summary>Compiles a suite program for a target: <c>src/main.grousy</c>, or on the NES <c>src/nes/main.grousy</c>, which has its memory block.</summary>
        private static CompileResult CompileSuite(string program, string target)
        {
            string src = Path.Combine(FindValidation("all", program), "src");
            string path = target == "nes" ? Path.Combine(src, "nes", "main.grousy") : Path.Combine(src, "main.grousy");
            var result = GrousyCompiler.Compile(File.ReadAllText(path), new() { Platform = Platform.ByName(target)!, SourcePath = path });
            Assert.Empty(result.Warnings);
            return result;
        }

        /// <summary>Runs a suite program until main returns, with grousy run's stand-ins for the ROM routines.</summary>
        private static Run RunSuite(string program, string target, long maxCycles = 20_000_000) =>
            Run.Of(CompileSuite(program, target), maxCycles: maxCycles, standIns: true);

        [Theory]
        [MemberData(nameof(SuiteTargets))]
        public void Sieve_finds_the_primes_below_4096(string target)
        {
            // Odd numbers only: bit k of composite is 2k + 1, set when it is not prime.
            var r = RunSuite("sieve", target);
            var prime = new bool[4096];
            for (int n = 2; n < 4096; n++) prime[n] = true;
            for (int n = 2; n * n < 4096; n++)
                if (prime[n]) for (int m = n * n; m < 4096; m += n) prime[m] = false;
            var primes = Enumerable.Range(0, 4096).Where(n => prime[n]).ToArray();
            for (int i = 0; i < 256; i++)
            {
                int bits = 0;
                for (int b = 0; b < 8; b++) if (!prime[(i * 8 + b) * 2 + 1]) bits |= 1 << b;
                Assert.True(bits == r.U8("sieve.composite", i), $"composite[{i}]: expected ${bits:X2}, found ${r.U8("sieve.composite", i):X2}");
            }
            Assert.Equal(primes.Length, r.U16("sieve.count"));
            Assert.Equal(primes[^1], r.U16("sieve.largest"));
            Assert.Equal(primes.Take(36), Enumerable.Range(0, 36).Select(i => (int)r.U16At("sieve.first", i, 36)));
        }

        /// <summary>The suite programs' generator: xorshift with shifts 7, 9 and 8 on 16 bits.</summary>
        private static ushort Xorshift(ushort x)
        {
            x ^= (ushort)(x << 7);
            x ^= (ushort)(x >> 9);
            x ^= (ushort)(x << 8);
            return x;
        }

        [Theory]
        [MemberData(nameof(SuiteTargets))]
        public void Sort_sorts_256_numbers(string target)
        {
            // The same numbers, sorted, and the same count of moves as a shell sort with Ciura's gaps in C#.
            var r = RunSuite("sort", target);
            var values = new ushort[256];
            ushort x = 0xACE1, sum = 0;
            for (int i = 0; i < 256; i++) sum += values[i] = x = Xorshift(x);
            int moves = 0;
            foreach (int gap in new[] { 132, 57, 23, 10, 4, 1 })
                for (int i = gap; i < 256; i++)
                {
                    ushort v = values[i];
                    int j = i;
                    for (; j >= gap && values[j - gap] > v; j -= gap, moves++) values[j] = values[j - gap];
                    values[j] = v;
                }
            Assert.Equal(values.Order(), values);
            Assert.Equal(values.Select(v => (int)v), Enumerable.Range(0, 256).Select(i => (int)r.U16At("sort.values", i, 256)));
            Assert.Equal(sum, r.U16("sort.sum_before"));
            Assert.Equal(sum, r.U16("sort.sum_after"));
            Assert.Equal(moves, r.U16("sort.moves"));
            Assert.Equal(1, r.U8("sort.in_order"));
        }

        /// <summary>CRC-16/CCITT-FALSE: polynomial $1021, starting value $FFFF, not reflected.</summary>
        private static ushort Crc16(IEnumerable<byte> bytes)
        {
            int crc = 0xFFFF;
            foreach (byte b in bytes)
            {
                crc ^= b << 8;
                for (int i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1;
                crc &= 0xFFFF;
            }
            return (ushort)crc;
        }

        [Theory]
        [MemberData(nameof(SuiteTargets))]
        public void Crc16_gives_the_check_value_both_ways(string target)
        {
            // "123456789" gives $29B1, the check value of CRC-16/CCITT-FALSE; the bytes 0-255 what C# gives.
            var r = RunSuite("crc16", target);
            Assert.Equal(0x29B1, Crc16("123456789"u8.ToArray()));
            Assert.Equal(0x29B1, r.U16("crc.check_bits"));
            Assert.Equal(0x29B1, r.U16("crc.check_table"));
            ushort bytes = Crc16(Enumerable.Range(0, 256).Select(i => (byte)i));
            Assert.Equal(bytes, r.U16("crc.bytes_bits"));
            Assert.Equal(bytes, r.U16("crc.bytes_table"));
        }

        [Theory]
        [MemberData(nameof(SuiteTargets))]
        public void Life_runs_64_generations(string target)
        {
            // A glider, an R-pentomino and a blinker on a 32 x 16 torus, 64 generations in C#.
            var r = RunSuite("life", target);
            var cells = new byte[16, 32];
            int[] start = [0, 2, 1, 3, 2, 1, 2, 2, 2, 3, 7, 16, 7, 17, 8, 15, 8, 16, 9, 16, 12, 27, 12, 28, 12, 29];
            for (int i = 0; i < start.Length; i += 2) cells[start[i], start[i + 1]] = 1;
            for (int g = 0; g < 64; g++)
            {
                var next = new byte[16, 32];
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 32; x++)
                    {
                        int n = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                                if (dx != 0 || dy != 0) n += cells[(y + dy) & 15, (x + dx) & 31];
                        next[y, x] = (byte)(n == 3 || n == 2 && cells[y, x] != 0 ? 1 : 0);
                    }
                cells = next;
            }
            var expected = new List<string>();
            var actual = new List<string>();
            for (int y = 0; y < 16; y++)
            {
                expected.Add(string.Concat(Enumerable.Range(0, 32).Select(x => cells[y, x] != 0 ? '#' : '.')));
                actual.Add(string.Concat(Enumerable.Range(0, 32).Select(x => r.U8("life.cells", y * 32 + x) switch { 0 => '.', 1 => '#', _ => '?' })));
            }
            Assert.Equal(string.Join('\n', expected), string.Join('\n', actual));
            Assert.Equal(64, r.U8("life.generation"));
            Assert.Equal(cells.Cast<byte>().Sum(c => c), r.U16("life.population"));
        }

        [Theory]
        [MemberData(nameof(SuiteTargets))]
        public void Maze_makes_the_same_maze(string target)
        {
            // The depth-first search in C#, with the same generator and the same order of neighbours (north, south,
            // west, east), and the choice taken from the low two bits, less the count until it is below it.
            const int width = 15, height = 10, cells = width * height;
            const int north = 1, south = 2, west = 4, east = 8, visited = 0x80;
            var r = RunSuite("maze", target);
            var walls = Enumerable.Repeat(north | south | west | east, cells).ToArray();
            var stack = new Stack<int>();
            ushort seed = 0x1D2C;
            walls[0] |= visited;
            stack.Push(0);
            int deepest = 1;
            while (stack.Count > 0)
            {
                int c = stack.Peek();
                var choices = new List<(int Cell, int Side, int Opposite)>();
                void Note(int n, int side, int opposite) { if ((walls[n] & visited) == 0) choices.Add((n, side, opposite)); }
                if (c >= width) Note(c - width, north, south);
                if (c < cells - width) Note(c + width, south, north);
                if (c % width != 0) Note(c - 1, west, east);
                if (c % width != width - 1) Note(c + 1, east, west);
                if (choices.Count == 0)
                {
                    stack.Pop();
                    continue;
                }
                seed = Xorshift(seed);
                var (cell, wall, back) = choices[(seed & 3) % choices.Count];
                walls[c] &= ~wall;
                walls[cell] &= ~back;
                walls[cell] |= visited;
                stack.Push(cell);
                deepest = Math.Max(deepest, stack.Count);
            }
            for (int i = 0; i < cells; i++) walls[i] &= ~visited;
            Assert.Equal(walls, Enumerable.Range(0, cells).Select(i => (int)r.U8("maze.walls", i)));
            Assert.Equal(walls.Count(w => int.PopCount(w) == 3), r.U8("maze.dead_ends"));
            Assert.Equal(deepest, r.U8("maze.deepest"));
            Assert.Equal(0, r.U8("maze.depth"));
        }

        public static TheoryData<string, string> SuiteOnEmulators()
        {
            var data = new TheoryData<string, string>();
            foreach (string program in new[] { "sieve", "sort", "crc16", "life", "maze" })
                foreach (string target in new[] { "c64", "atari", "apple2", "nes" })
                    data.Add(program, target);
            return data;
        }

        [TheoryWhen("GROUSY_REAL", "it runs the suite's programs on the machines' emulators and compares the screenshots")]
        [MemberData(nameof(SuiteOnEmulators))]
        public void Suite_program_shows_its_result_on_the_emulator(string program, string target)
        {
            // The result stays on the screen once main returns, so each shot is taken well after the program ends: VICE
            // at 20 million cycles (Life, the longest, ends at about 12 million with the start), Altirra at 20 s on an 800
            // with 48 KB (PAL), Mesen at frame 600 (Life ends at about frame 330), AppleWin on an enhanced IIe, whose
            // speed varies (see the smashy smashy check): a shot every 3 s until one matches.
            var result = CompileSuite(program, target);
            string expected = Path.Combine(FindValidation("all", program), "expected"), tools = Path.Combine(FindRepositoryFolder("tests"), "tools");
            string work = Directory.CreateTempSubdirectory("grousy-real-").FullName;
            string file = Path.Combine(work, program + target switch { "c64" => ".prg", "atari" => ".xex", "apple2" => ".system", _ => ".nes" });
            File.WriteAllBytes(file, result.File);
            string shot = Path.Combine(work, "shot.png");
            switch (target)
            {
                case "c64":
                    RunVice(file, 20_000_000, shot);
                    ExpectScreenshot(shot, Path.Combine(expected, "vice.png"));
                    break;
                case "atari":
                    RunAltirra(file, "20", shot, "/hardware:800", "/memsize:48K", "/pal");
                    ExpectScreenshot(shot, Path.Combine(expected, "altirra-800-pal.png"));
                    break;
                case "nes":
                    RunScript(Path.Combine(tools, "mesen-shot.ps1"), file, shot, "600");
                    ExpectScreenshot(shot, Path.Combine(expected, "mesen.png"));
                    break;
                default:
                    string disk = Path.Combine(work, program + ".po");
                    RunScript(Path.Combine(tools, "apple2-disk.ps1"), file, disk);
                    ExpectAppleWinScreenshot(output, disk, Path.Combine(work, "applewin"), Path.Combine(expected, "applewin-iie.png"));
                    break;
            }
            Directory.Delete(work, recursive: true);   // kept when the check fails, to look at
        }

    }
}
