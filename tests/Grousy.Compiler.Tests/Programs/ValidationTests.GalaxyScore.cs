using Grousy.Compiler;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Roadmap "Galaxy Stars' score on bcd": the shared <c>validation/all/galaxy-stars/src/score.grousy</c> adds its BCD
/// values with the <c>bcd</c> library on every machine. Its adds are checked against C# with both of the library's
/// versions: the C64's, in decimal mode, and the NES's, without it.
/// </summary>
public partial class ValidationTests
{
    public sealed class GalaxyScore
    {
        private static readonly string ScorePath = Path.Combine(FindValidation("all", "galaxy-stars"), "src", "score.grousy");

        /// <summary>A function of a .grousy file, from its first line to the first line that is a closing brace.</summary>
        private static string FunctionText(string name) =>
            string.Join("\n", File.ReadAllLines(ScorePath).SkipWhile(l => !l.StartsWith($"fn {name}(")).TakeWhile(l => l != "}").Append("}"));

        /// <summary>The score module's lines that start with one of the prefixes, without <c>private</c>.</summary>
        private static string Lines(params string[] prefixes) =>
            string.Join("\n", File.ReadAllLines(ScorePath).Select(l => l.StartsWith("private ") ? l["private ".Length..] : l)
                .Where(l => prefixes.Any(l.StartsWith)));

        private static string Program(string declarations, string functions, string main) => $$"""
            import bcd
            {{Lines("struct Bcd")}}
            {{declarations}}
            {{functions}}
            fn main() {
            {{main}}
            }
            """;

        private static int Decimal(int bcd) => bcd == 0 ? 0 : Decimal(bcd >> 4) * 10 + (bcd & 15);
        private static int Bcd(int n) => n == 0 ? 0 : Bcd(n / 10) << 4 | n % 10;
        private static int Bytes3(Run r, string name) => r.U8(name, 2) << 16 | r.U8(name, 1) << 8 | r.U8(name);

        [Theory]
        [InlineData("c64", 0x000000, 0x0001)]
        [InlineData("c64", 0x000999, 0x1001)]
        [InlineData("c64", 0x009999, 0x0001)]
        [InlineData("c64", 0x123456, 0x8765)]
        [InlineData("c64", 0x999950, 0x0050)]
        [InlineData("c64", 0x999950, 0x9999)]
        [InlineData("c64", 0x999999, 0x0001)]
        [InlineData("nes", 0x000000, 0x0001)]
        [InlineData("nes", 0x000999, 0x1001)]
        [InlineData("nes", 0x009999, 0x0001)]
        [InlineData("nes", 0x123456, 0x8765)]
        [InlineData("nes", 0x999950, 0x0050)]
        [InlineData("nes", 0x999950, 0x9999)]
        [InlineData("nes", 0x999999, 0x0001)]
        public void Galaxy_stars_adds_scores_in_bcd(string platform, int points, int add)
        {
            // add_once: points += a 4-digit BCD value, stopping at 999999.
            string source = Program(
                $"var points: Bcd3 = Bcd3 {{ lo = ${points & 0xFF:X2}, mid = ${(points >> 8) & 0xFF:X2}, hi = ${points >> 16:X2} }}\nvar addend: Bcd3",
                FunctionText("add_once"),
                $"    addend.lo = ${add & 0xFF:X2}\n    addend.mid = ${add >> 8:X2}\n    add_once()");
            var r = Run.Program(source, platform: Platform.ByName(platform));
            Assert.Equal(Bcd(Math.Min(Decimal(points) + Decimal(add), 999999)), Bytes3(r, "points"));
        }

        [Theory]
        [InlineData("c64", 0x001000)]
        [InlineData("c64", 0x009000)]
        [InlineData("c64", 0x096999)]
        [InlineData("c64", 0x996999)]
        [InlineData("c64", 0x997000)]
        [InlineData("c64", 0x998123)]
        [InlineData("nes", 0x001000)]
        [InlineData("nes", 0x009000)]
        [InlineData("nes", 0x096999)]
        [InlineData("nes", 0x996999)]
        [InlineData("nes", 0x997000)]
        [InlineData("nes", 0x998123)]
        public void Galaxy_stars_raises_the_next_extra_life_in_bcd(string platform, int next)
        {
            // raise_next: next += EXTRA_LIFE_EVERY in BCD, returning true when it passes 999999 (then no more extra lives).
            string consts = Lines("const EXTRA_LIFE_EVERY", "const EVERY_");
            int every = Convert.ToInt32(System.Text.RegularExpressions.Regex.Match(consts, @"EXTRA_LIFE_EVERY: u16 = \$([0-9A-F]+)").Groups[1].Value, 16);
            string source = Program(
                $"{consts}\n{Lines("data every")}\nvar next: Bcd3 = Bcd3 {{ lo = ${next & 0xFF:X2}, mid = ${(next >> 8) & 0xFF:X2}, hi = ${next >> 16:X2} }}\nvar over: bool",
                FunctionText("raise_next"),
                "    over = raise_next()");
            var r = Run.Program(source, platform: Platform.ByName(platform));
            int sum = Decimal(next) + Decimal(every);
            Assert.Equal(Bcd(sum % 1000000), Bytes3(r, "next"));
            Assert.Equal(sum >= 1000000 ? 1 : 0, r.U8("over"));
        }

        [Theory]
        [InlineData("c64", 0x0000, 0x0001)]
        [InlineData("c64", 0x0999, 0x0001)]
        [InlineData("c64", 0x0060, 0x0060)]
        [InlineData("c64", 0x1234, 0x8765)]
        [InlineData("c64", 0x4321, 0x0959)]
        [InlineData("c64", 0x9999, 0x0001)]
        [InlineData("nes", 0x0000, 0x0001)]
        [InlineData("nes", 0x0999, 0x0001)]
        [InlineData("nes", 0x0060, 0x0060)]
        [InlineData("nes", 0x1234, 0x8765)]
        [InlineData("nes", 0x4321, 0x0959)]
        [InlineData("nes", 0x9999, 0x0001)]
        public void Galaxy_stars_adds_the_bonus_in_bcd(string platform, int bonus, int add)
        {
            // add_acc: bonus += a 4-digit BCD value (the time bonus and the score table), the carry out of 9999 dropped.
            string source = Program(
                $"var bonus: Bcd2 = Bcd2 {{ lo = ${bonus & 0xFF:X2}, mid = ${bonus >> 8:X2} }}\nvar addend: Bcd3",
                FunctionText("add_acc"),
                $"    addend.lo = ${add & 0xFF:X2}\n    addend.mid = ${add >> 8:X2}\n    add_acc()");
            var r = Run.Program(source, platform: Platform.ByName(platform));
            Assert.Equal(Bcd((Decimal(bonus) + Decimal(add)) % 10000), r.U8("bonus", 1) << 8 | r.U8("bonus"));
        }

        [Fact]
        public void Galaxy_stars_has_one_score_module_for_every_machine()
        {
            // The NES's own copy (src/nes/score.grousy, with its BCD adds in plain Grousy) is gone: the shared module uses
            // the bcd library, which has a NES version, and no assembly of its own.
            string src = Path.Combine(FindValidation("all", "galaxy-stars"), "src");
            Assert.Empty(Directory.GetFiles(src, "score.grousy", SearchOption.AllDirectories).Where(f => f != ScorePath));
            string text = File.ReadAllText(ScorePath);
            Assert.Contains("import bcd", text);
            Assert.DoesNotContain("asm", text);
        }
    }
}
