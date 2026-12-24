namespace Grousy.Compiler.Tests;

/// <summary>The report's innermost loops whose branch back crosses a page (spec 13, V2 fixes 2).</summary>
public class LoopPageReportTests
{
    /// <summary>A program whose loops start at an offset set by the padding in front of them.</summary>
    private static CompileResult Padded(int bytes) => Run.Compile($$"""
        var a: [u8; 200]
        var x: u8
        const fn pad(n: int) { for _ in 0..n { emit { nop } } }
        fn main() {
            asm { pad({{bytes}}) }
            for i in 0..200 using X { x += i }
            for j in 0..3 {
                for i in 0..200 { a[i] = 1 }
            }
        }
        """);

    private static List<string> Loops(CompileResult r) =>
        [.. r.Report.Split('\n').Select(l => l.TrimEnd('\r')).SkipWhile(l => !l.StartsWith("Loops whose")).Skip(1).TakeWhile(l => l.StartsWith("  "))];

    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Fact]
    public void Each_innermost_loop_that_crosses_a_page_is_named_with_its_line()
    {
        // Lines 6 and 8 are innermost loops; line 7 is around the second.
        bool inner = false, none = false;
        for (int bytes = 140; bytes <= 220; bytes++)
        {
            var r = Padded(bytes);
            // The branches back, from the listing's instructions: bne with a target above them.
            var back = r.Instructions.Where(i => i.Section == "main" && i.Text.StartsWith("bne")).ToList();
            var expected = new List<string>();
            foreach (var (b, line) in back.Zip(new[] { 6, 8, 7 }))
            {
                int to = b.Address + 2 + (sbyte)r.Image[b.Address + 1 - r.LoadAddress];
                if (line != 7 && (b.Address + 2) >> 8 != to >> 8) expected.Add($"  main, line {line}: ${b.Address:X4} to ${to:X4}");
                inner |= line == 8 && expected.Count > 0 && expected[^1].Contains("line 8");
            }
            Assert.Equal(expected, Loops(r));
            none |= expected.Count == 0;
            if (expected.Count == 0) Assert.DoesNotContain("Loops whose", r.Report);
        }
        Assert.True(inner && none);
    }

    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_loop_in_a_module_is_named_with_its_file()
    {
        var found = Enumerable.Range(0, 86).Select(n => Run.Compile($$"""
            import text
            const fn pad(n: int) { for _ in 0..n { emit { nop } } }
            var out: [u8; 5]
            fn main() {
                asm { pad({{n * 3}}) }
                text.dec16(addr(out), 1234)
            }
            """)).SelectMany(Loops).Where(l => l.StartsWith("  text.dec16, text.grousy:")).ToList();
        Assert.NotEmpty(found);
    }

    /// <summary>
    /// An inner loop that a <c>jmp</c> closes costs no more across a page, and the loop around it is not innermost (review
    /// V2 fixes 2, finding 2); also when both start at the same address.
    /// </summary>
    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("y = 0")]
    [InlineData("")]
    public void A_loop_around_one_that_a_jmp_closes_is_not_named(string first)
    {
        bool crosses = false;
        for (int bytes = 190; bytes <= 250; bytes++)
        {
            var r = Run.Compile($$"""
                var a: [u8; 200]
                var x: u8
                var y: u8
                const fn pad(n: int) { for _ in 0..n { emit { nop } } }
                fn main() {
                    asm { pad({{bytes}}) }
                    while true {
                        {{first}}
                        while true {
                            y += 1
                            if y == 9 { break }
                            a[y] = y
                        }
                        x += 1
                        if x == 5 { break }
                    }
                }
                """);
            var code = r.Instructions.Where(i => i.Section == "main").ToList();
            Assert.Contains(code, i => i.Text.StartsWith("jmp"));
            crosses |= code.Any(i => i.BranchTarget is int to && to < i.Address && (i.Address + 2) >> 8 != to >> 8);
            Assert.Empty(Loops(r));
        }
        Assert.True(crosses);
    }

    /// <summary>
    /// The inner loop's branch back is named when it crosses a page; the outer loop's never is, also when both start at the
    /// same address, or when a <c>jmp</c> closes the outer one and its <c>continue</c> branches back.
    /// </summary>
    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Theory]
    [InlineData("", "")]
    [InlineData("x += 1", "")]
    [InlineData("x += 1\nif x == 3 { continue }", "a[x] = x")]
    public void Only_the_inner_of_two_loops_is_named(string first, string last)
    {
        bool inner = false, outer = false;
        for (int bytes = 180; bytes <= 255; bytes++)
        {
            var r = Run.Compile($$"""
                var a: [u8; 200]
                var x: u8
                var y: u8
                const fn pad(n: int) { for _ in 0..n { emit { nop } } }
                fn main() {
                    asm { pad({{bytes}}) }
                    while true {
                        {{first}}
                        while true {
                            y += 1
                            if y == 9 { break }
                        }
                        x += 1
                        if x == 6 { break }
                        {{last}}
                    }
                }
                """);
            // The inner loop's label is the second one, main.while3.
            var crossing = r.Instructions.Where(i => i.Section == "main" && i.BranchTarget is int to && to < i.Address && (i.Address + 2) >> 8 != to >> 8).ToList();
            var expected = crossing.Where(i => i.Text.EndsWith("main.while3")).ToList();
            Assert.Equal(expected.Select(i => $"  main, line {i.Line}: ${i.Address:X4} to ${i.BranchTarget:X4}"), Loops(r));
            inner |= expected.Count > 0;
            outer |= crossing.Count > expected.Count;
        }
        Assert.True(inner && outer);
    }
}
