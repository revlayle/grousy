using System.Globalization;
using System.Text.RegularExpressions;
using Grousy.Compiler;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Roadmap "Timing loop page checks" (decision 2026-12-12, question 230): smashy smashy's and Galaxy Stars' Apple II
/// <c>input.read_stick</c> time the paddles with a loop whose pass, <c>STICK_LOOP</c> cycles, is taken from the listing.
/// That holds only while no branch in the loop crosses a page, which a change anywhere before it can make happen.
/// </summary>
public partial class ValidationTests
{
    private static readonly Regex ListedInstruction = new(@"^\$([0-9A-F]{4})\s+(?:[0-9A-F]{2} ){1,3}\s*(\w+)\s+([^;]*?)\s*;");
    private static readonly string[] Branches = ["bcc", "bcs", "beq", "bne", "bmi", "bpl", "bvc", "bvs"];

    /// <summary>
    /// Fails if a branch in <c>input.read_stick</c>'s loop (from the target of its branch back to the branch) crosses a
    /// page: a pass that takes it is then one cycle longer than <c>STICK_LOOP</c>.
    /// </summary>
    private static void CheckStickLoopStaysInAPage(CompileResult result, string function = "input.read_stick")
    {
        var labels = new Dictionary<string, int>();
        var pending = new List<string>();
        var branches = new List<(int Address, string Text, string Target)>();
        foreach (string line in Listing.Lines(result, function))
        {
            string text = line.Trim();
            if (text.EndsWith(':') && !text.StartsWith(';'))
            {
                pending.Add(text[..^1]);
                continue;
            }
            var m = ListedInstruction.Match(text);
            if (!m.Success) continue;
            int address = int.Parse(m.Groups[1].Value, NumberStyles.HexNumber);
            foreach (string label in pending) labels[label] = address;
            pending.Clear();
            if (Branches.Contains(m.Groups[2].Value))
                branches.Add((address, $"{m.Groups[2].Value} {m.Groups[3].Value}", m.Groups[3].Value));
        }
        var back = branches.Where(b => labels.TryGetValue(b.Target, out int t) && t < b.Address).ToList();
        Assert.True(back.Count == 1, $"{function}: expected one loop (one branch back), found {back.Count}");
        int start = labels[back[0].Target], end = back[0].Address;
        var inLoop = branches.Where(b => b.Address >= start && b.Address <= end).ToList();
        var unknown = inLoop.Where(b => !labels.ContainsKey(b.Target)).Select(b => $"${b.Address:X4} {b.Text}").ToList();
        Assert.True(unknown.Count == 0,
            $"{function}'s loop has a branch to a target outside its labels ({string.Join(", ", unknown)}), which the check "
            + "cannot follow: branch to one of the function's labels, so that the check can see whether it crosses a page");
        var crossing = inLoop
            .Where(b => (b.Address + 2) >> 8 != labels[b.Target] >> 8)
            .Select(b => $"${b.Address:X4} {b.Text}")
            .ToList();
        Assert.True(crossing.Count == 0,
            $"{function}'s loop has a branch that crosses a page ({string.Join(", ", crossing)}), so a pass that takes it is "
            + "one cycle longer than STICK_LOOP: move code so that the loop's branches stay in a page");
    }

    /// <summary>
    /// Review timing-loop-pages, finding 1: a branch in the loop whose target the check cannot find among the
    /// function's labels (an offset, or a label outside it) fails, rather than going unchecked.
    /// </summary>
    [Fact]
    public void A_loop_branch_the_page_check_cannot_follow_fails()
    {
        var result = GrousyCompiler.Compile("""
            var a: u8
            fn main() {
                asm {
                    ldx #3
                .loop:
                    inc a
                    cpx #9
                    beq .loop+2
                    dex
                    bne .loop
                }
            }
            """, null);
        var e = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => CheckStickLoopStaysInAPage(result, "main"));
        Assert.Contains("main's loop has a branch to a target outside its labels ($", e.Message);
        Assert.Contains("which the check cannot follow", e.Message);
    }
}
