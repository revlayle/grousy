using System.Text;
using System.Text.RegularExpressions;
using Grousy.Compiler.Syntax;
using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Every message is made as its parts (spec 13, M28a): the problem, the fix, a sentence that starts with a fix
/// verb (CLAUDE.md), so that <c>grousy --json</c> gives a suggestion, and a code. The test reads the compiler's
/// source: each call that ends with a code (<c>"E0042"</c>), with each branch of a <c>?:</c> as its own message
/// and the values put in (<c>{...}</c>) shown as <c>{}</c>. A message with no fix (<c>null</c>) is listed in
/// <see cref="NoFix"/> with the reason. A code names one kind of message: it is written once.
/// Spec 13 (compiler design).
/// </summary>
public class FixSentenceTests
{
    /// <summary>Messages that have no fix sentence that helps, and why.</summary>
    private static readonly Dictionary<string, string> NoFix = new()
    {
        ["Cannot write {}: {}"] = "the system's reason, which says what is wrong with the path",
        // The message names what to write; a fix sentence would only say it again.
        ["Expected {}, found {}"] = "the parser's general error, which names what to write",
        ["Expected an expression, found {}"] = "a value is missing; which one depends on what the line was meant to say",
        // Made before M28a without a fix sentence the old scan found; their text is kept as it was (M28a changes no text).
        ["{}() needs a number, not {}"] = "the function's name and the type found say what to pass",
        // A failed assert's text is the program's (Message.OfAssert finds a fix sentence in it, if it has one).
        [$"{AssertText}"] = "the program's own assert text",
        [$"{AssertText} (assert at {{}})"] = "the program's own assert text, with where the assert is",
    };

    /// <summary>How the scan shows the text of a program's own assert (<c>Message.OfAssert(text, code)</c>).</summary>
    private const string AssertText = "{the assert's text}";

    /// <summary>Codes written more than once, each for one kind of message made in two places.</summary>
    private static readonly Dictionary<string, string> SharedCodes = new()
    {
        ["E0707"] = "an assert that fails: at the top level and in a const fn",
        ["E0768"] = "no source file given: to grousy and to grousy run",
    };

    /// <summary>Messages that fit none of the stages, which wait for question 252 (docs/status.md), and why.</summary>
    private static readonly (string Codes, string Why)[] NoStage =
    [
        ("E0012-0020 E0716-0717",
            "code generation: a free index register, and what a function keeps"),
        ("E0733-0769 E0811 E0813-0818 E0824 E0855-0861 E0909 E0936-0939 E0944",
            "the command line, grousy run, grousy bench, grousy platform, reading and writing files"),
        ("""
            E0770-0773 E0777-0797 E0799 E0801-0808 E0819-0820 E0823 E0825-0835 E0837-0854 E0862-0863 E0865-0879
            E0881-0892 E0894-0900 E0903-0904 E0906-0908 E0910 E0918-0920 E0923-0924 E0926-0928 E0930-0934 E0941-0943
            E0945-0946
            """,
            "grousy.json, platform.json, label formats and plug-ins: files that describe a build or a machine"),
    ];

    [Fact]
    public void Every_message_has_a_fix_that_starts_with_a_fix_verb_or_is_listed()
    {
        var wrong = new List<string>();
        var found = new HashSet<string>();
        foreach (var m in Messages())
        {
            if (m.Fixes is null)
            {
                foreach (var problem in m.Problems)
                {
                    found.Add(problem);
                    if (!NoFix.ContainsKey(problem)) wrong.Add($"{m.Place}: no fix: {problem}");
                }
                continue;
            }
            foreach (var fix in m.Fixes.Where(f => f != "{}" && !f.StartsWith("{}") && !Diagnostic.StartsWithFixVerb(f)))
                wrong.Add($"{m.Place}: the fix does not start with a fix verb: {fix}");
            foreach (var problem in m.Problems.Where(p => !p.EndsWith('.') && !p.EndsWith(';') && !p.EndsWith("{}")))
                wrong.Add($"{m.Place}: the problem does not end with '.' or ';' before its fix: {problem}");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} messages:\n" + string.Join("\n", wrong));
        var stale = NoFix.Keys.Where(k => !found.Contains(k)).ToList();
        Assert.True(stale.Count == 0, "Listed in NoFix but no longer in the compiler:\n" + string.Join("\n", stale));
    }

    [Fact]
    public void Each_code_names_one_kind_of_message()
    {
        var codes = Messages().GroupBy(m => m.Code).Where(g => g.Count() > 1 && !SharedCodes.ContainsKey(g.Key))
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(m => m.Place))}").ToList();
        Assert.True(codes.Count == 0, "Codes written twice:\n" + string.Join("\n", codes));
    }

    [Fact]
    public void The_scan_finds_the_messages()
    {
        var all = Messages().ToList();
        Assert.True(all.Count > 700, $"only {all.Count} messages found");
        var problems = all.SelectMany(m => m.Problems).ToHashSet();
        Assert.Contains("'{}' is not declared.", problems);
        Assert.Contains("Expected {}, found {}.", problems);
        // Both branches of a ?: are messages.
        Assert.Contains("Only the program's main file has 'fn main()'; '{}' is a module.", problems);
        Assert.Contains(all, m => m.Code == "W0001");
        Assert.Contains(all, m => m.Code == "E0707" && m.Problems.SequenceEqual([AssertText]));
    }

    /// <summary>Every code written in the compiler's source is one the scan finds, so that none is missing from codes.md.</summary>
    [Fact]
    public void The_scan_finds_every_code_in_the_source()
    {
        var scanned = Messages().Select(m => m.Code).ToHashSet();
        var missing = Directory.GetFiles(CompilerSource(), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(path => CodeAhead.Matches(File.ReadAllText(path)).Select(c => c.Value.Trim('"')))
            .Where(code => !scanned.Contains(code)).Distinct().Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "Codes in the source that the scan does not find:\n" + string.Join("\n", missing));
    }

    /// <summary>
    /// Every message has a stage (spec 13; decision 2026-12-20), but those <see cref="NoStage"/> lists; and the table of
    /// stages has no code the compiler does not use.
    /// </summary>
    [Fact]
    public void Every_message_has_a_stage()
    {
        var messages = Messages().ToList();
        var waiting = NoStage.SelectMany(n => MessageStages.Expand(n.Codes)).ToHashSet();
        var wrong = messages.Where(m => MessageStages.Of(m.Code) is null && !waiting.Contains(m.Code))
            .Select(m => $"{m.Place}: {m.Code} has no stage: {m.Problems[0]}").ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} messages have no stage (add their codes in MessageStages.cs):\n" + string.Join("\n", wrong));
        var codes = messages.Select(m => m.Code).ToHashSet();
        Assert.Equal([], MessageStages.Codes.Concat(waiting).Except(codes));
        Assert.Equal([], MessageStages.Codes.Intersect(waiting));
        Assert.Equal(["syntax", "check", "compile-time", "layout", "platform", "write"], MessageStages.All);
    }

    /// <summary>
    /// The skill's <c>codes.md</c> lists every code with its message (M28a: "the guide lists the codes"), made from the
    /// source; <c>GROUSY_UPDATE_SKILL=1</c> writes it.
    /// </summary>
    [Fact]
    public void The_skill_lists_every_code()
    {
        var text = new StringBuilder("""
            # Message codes

            Every error and warning has a code (`"code"` in `grousy --json`): `E` for errors, `W` for warnings. A code
            names one kind of message and is never used for another. `{}` stands for a value the message puts in: a
            name, a type, a number. `{the assert's text}` is the text a program's own `assert` gives. The fix, when the
            message has one, follows the problem.

            The stage (`"stage"` in `--json`) is the part of a build that finds the message: `syntax` (the text),
            `check` (names, types, calls, `asm` operands), `compile-time` (`const fn`, generators, `assert`), `layout`
            (placing code and variables in memory), `platform` (a rule of the machine or the cartridge board) or
            `write` (a rule of the program file's format). `grousy --check` stops before layout, so it does not
            report messages of `layout` and `write`. `-` is a message with no stage (`null` in `--json`).

            | Code | Stage | Message |
            |---|---|---|

            """.Replace("\r\n", "\n"));
        foreach (var m in Messages().GroupBy(m => m.Code).OrderBy(g => g.Key[0] == 'W').ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            var first = m.First();
            string fix = first.Fixes is { Count: > 0 } f ? " " + f[0] : "";
            text.Append($"| {m.Key} | {MessageStages.Of(m.Key) ?? "-"} | {(first.Problems[0] + fix).Replace("|", "\\|").Replace("\n", " ")} |\n");
        }
        string path = Path.Combine(CompilerSource(), "..", "..", ".claude", "skills", "grousy", "codes.md");
        if (Environment.GetEnvironmentVariable("GROUSY_UPDATE_SKILL") == "1") File.WriteAllText(path, text.ToString());
        Assert.Equal(text.ToString(), File.ReadAllText(path).Replace("\r\n", "\n"));
    }

    // ---------- Reading the messages from the compiler's source ----------

    private static string CompilerSource()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "src", "Grousy.Compiler");
            if (Directory.Exists(path)) return path;
        }
        throw new DirectoryNotFoundException("src/Grousy.Compiler not found");
    }

    /// <summary>A call that makes a message: where it is, the problem's texts, the fix's (null for <c>null</c>) and the code.</summary>
    private sealed record Made(string Place, List<string> Problems, List<string>? Fixes, string Code);

    /// <summary>Calls whose last argument may be a message's code: the problem and the fix are the two arguments before it.</summary>
    private static readonly Regex CallStart = new(@"\b(?:new\s+[A-Za-z]+|new|[A-Za-z]+)\(");
    private static readonly Regex Code = new(@"^""[EW]\d{4}""$");
    private static readonly Regex CodeAhead = new(@"""[EW]\d{4}""");

    private static IEnumerable<Made> Messages()
    {
        var root = CompilerSource();
        foreach (var path in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            var src = File.ReadAllText(path);
            foreach (Match m in CallStart.Matches(src))
            {
                if (!CodeAhead.IsMatch(src.AsSpan(m.Index, Math.Min(3000, src.Length - m.Index)))) continue;
                // A match inside a comment or a string may not read as code: it makes no message.
                if (TryArguments(src, m.Index + m.Length) is not { } tokens) continue;
                var args = new List<List<Token>> { new() };
                int depth = 0;
                foreach (var t in tokens)
                {
                    depth += t.Kind switch { '(' => 1, ')' => -1, _ => 0 };
                    if (t.Kind == ',' && depth == 0) args.Add([]);
                    else args[^1].Add(t);
                }
                string place = $"{Path.GetRelativePath(root, path)}:{src[..m.Index].Count(c => c == '\n') + 1}";
                if (m.Value == "OfAssert(" && args is [var text, [{ Kind: '"' } assertCode]] && Code.IsMatch($"\"{assertCode.Text}\""))
                {
                    // Message.OfAssert(text, code): the text is the program's; {} at its start stands for it.
                    int a = 0;
                    var texts = Expression(text, ref a).Select(t => t.StartsWith("{}") ? AssertText + t[2..] : t).Distinct().ToList();
                    yield return new Made(place, texts, null, assertCode.Text);
                    continue;
                }
                if (args.Count < 3 || args[^1] is not [{ Kind: '"' } code] || !Code.IsMatch($"\"{code.Text}\"")) continue;
                int p = 0, f = 0;
                var problems = Expression(args[^3], ref p).Distinct().ToList();
                var fixes = string.Concat(args[^2].Select(t => t.Text)) == "null" ? null : Expression(args[^2], ref f).Distinct().ToList();
                yield return new Made(place, problems, fixes, code.Text);
            }
        }
    }

    private static List<Token>? TryArguments(string s, int i)
    {
        try { return Arguments(s, i); }
        catch (IndexOutOfRangeException) { return null; }
    }

    /// <summary>A token of a C# expression: '"' a string (Text: its characters, {} for each value), '(' ')' '?' ':' '+' ',', or 'x' anything else.</summary>
    private readonly record struct Token(char Kind, string Text = "");

    /// <summary>The tokens of an argument list from <paramref name="i"/> to its closing ')', at the top level of it.</summary>
    private static List<Token> Arguments(string s, int i)
    {
        var tokens = new List<Token>();
        int depth = 0, braces = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '"' || (c is '$' or '@' && i + 1 < s.Length && s[i + 1] is '"' or '$' or '@'))
            {
                tokens.Add(new Token('"', ReadString(s, ref i)));
                continue;
            }
            if (c == '\'') { SkipChar(s, ref i); tokens.Add(new Token('x')); continue; }
            i++;
            // A property pattern (e is CallExpr { Name: "label" }) is one value.
            if (c == '{') braces++;
            if (braces > 0)
            {
                if (c == '}') braces--;
                tokens.Add(new Token('x'));
                continue;
            }
            switch (c)
            {
                case '(': depth++; tokens.Add(new Token('(')); break;
                case ')':
                    if (depth-- == 0) return tokens;
                    tokens.Add(new Token(')'));
                    break;
                case '?' when i < s.Length && s[i] is '?' or '.': i++; tokens.Add(new Token('x')); break;
                case ',' when depth > 0: tokens.Add(new Token('x')); break;   // inside the first argument: new SourcePos(1, 1)
                case '?' or ':' or '+' or ',': tokens.Add(new Token(c)); break;
                default:
                    if (!char.IsWhiteSpace(c)) tokens.Add(new Token('x', c.ToString()));
                    break;
            }
        }
        return tokens;
    }

    private static void SkipChar(string s, ref int i)
    {
        i++;
        if (s[i] == '\\') i++;
        i++;
        while (s[i] != '\'') i++;
        i++;
    }

    /// <summary>Reads a string literal at <paramref name="i"/> ($"...", @"...", "..."); a value put in is {}.</summary>
    private static string ReadString(string s, ref int i)
    {
        bool interpolated = false, verbatim = false;
        while (s[i] is '$' or '@') { if (s[i] == '$') interpolated = true; else verbatim = true; i++; }
        i++;   // the quote
        var sb = new StringBuilder();
        while (true)
        {
            char c = s[i++];
            if (c == '"')
            {
                if (verbatim && s[i] == '"') { sb.Append('"'); i++; continue; }
                return sb.ToString();
            }
            if (c == '\\' && !verbatim) { sb.Append(s[i] switch { 'n' => '\n', var e => e }); i++; continue; }
            if (interpolated && c == '{')
            {
                if (s[i] == '{') { sb.Append('{'); i++; continue; }
                SkipHole(s, ref i);
                sb.Append("{}");
                continue;
            }
            if (interpolated && c == '}' && s[i] == '}') { sb.Append('}'); i++; continue; }
            sb.Append(c);
        }
    }

    /// <summary>Skips a value put into an interpolated string, to after its '}'.</summary>
    private static void SkipHole(string s, ref int i)
    {
        int depth = 0;
        while (true)
        {
            char c = s[i];
            if (c == '"' || (c is '$' or '@' && s[i + 1] is '"' or '$' or '@')) { ReadString(s, ref i); continue; }
            if (c == '\'') { SkipChar(s, ref i); continue; }
            i++;
            if (c == ':' && depth == 0)
            {
                // A format, such as X4 or +0;-0;'': text up to the '}'. (A ?: in a value needs parentheses.)
                while (s[i++] != '}') { }
                return;
            }
            if (c is '(' or '{' or '[') depth++;
            else if (c is ')' or ']') depth--;
            else if (c == '}' && depth-- == 0) return;
        }
    }

    // A small parser for the message expression: each result is one message it can give.
    // expr := concat ('?' expr ':' expr)?    concat := primary ('+' primary)*
    // primary := string | '(' expr ')' | other tokens, with call arguments, which give {}

    private static List<string> Expression(List<Token> t, ref int p)
    {
        var condition = Concat(t, ref p);
        // A condition with more in it (e is CallExpr { Name: "label" }): up to its '?'.
        int q = p, depth = 0;
        for (; q < t.Count && !(depth == 0 && t[q].Kind is '?' or ':' or ')'); q++) depth += t[q].Kind switch { '(' => 1, ')' => -1, _ => 0 };
        if (q > p && q < t.Count && t[q].Kind == '?') p = q;
        if (p < t.Count && t[p].Kind == '?')
        {
            p++;
            var yes = Expression(t, ref p);
            if (p < t.Count && t[p].Kind == ':') p++;
            var no = Expression(t, ref p);
            return [.. yes, .. no];
        }
        return condition;
    }

    private static List<string> Concat(List<Token> t, ref int p)
    {
        var result = Primary(t, ref p);
        while (p < t.Count && t[p].Kind == '+')
        {
            p++;
            var next = Primary(t, ref p);
            result = result.SelectMany(a => next.Select(b => a + b)).ToList();
        }
        return result;
    }

    private static List<string> Primary(List<Token> t, ref int p)
    {
        if (p >= t.Count) return [""];
        switch (t[p].Kind)
        {
            case '"':
                return [t[p++].Text];
            case '(':
            {
                p++;
                var inner = Expression(t, ref p);
                if (p < t.Count && t[p].Kind == ')') p++;
                return inner;
            }
            default:
                // A name, a call, a member: its value.
                while (p < t.Count && t[p].Kind is 'x' or '(')
                {
                    if (t[p].Kind == '(')
                    {
                        int depth = 0;
                        do depth += t[p].Kind switch { '(' => 1, ')' => -1, _ => 0 }; while (++p < t.Count && depth > 0);
                    }
                    else p++;
                }
                return ["{}"];
        }
    }
}
