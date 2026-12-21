using System.Text.Json.Serialization;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tools;

/// <summary>Whether a <see cref="Diagnostic"/> stops the build. JSON writes it as "error" or "warning".</summary>
public enum Severity { Error, Warning }

/// <summary>
/// One compiler message for tools (<c>grousy --json</c>): where it is, what is wrong, how to fix it, its code and
/// where its range ends. <see cref="Message"/> followed by <see cref="Suggestion"/> is the whole text of the error.
/// </summary>
public sealed record Diagnostic(string File, int Line, int Column, Severity Severity, string Message, string? Suggestion)
{
    /// <summary>
    /// An error of the tool, not at a place in the source (a path, an option, a run): line and column 0, and its
    /// end too.
    /// </summary>
    public static Diagnostic Error(string file, Message message) =>
        new(file, 0, 0, Severity.Error, message.Shown, message.Fix) { Code = message.Code };

    /// <summary>The errors of a failed compile and the warnings found before it, sorted by place (spec 13): the one conversion for every tool.</summary>
    public static List<Diagnostic> All(CompileError e, string defaultFile) => e.WithWarnings.Select(x => From(x, defaultFile)).ToList();

    /// <summary>"error" or "warning", as the text output and JSON write it.</summary>
    [JsonIgnore] public string SeverityWord => Severity == Severity.Error ? "error" : "warning";

    /// <summary>
    /// For an error in a const fn or in generated code: the line that called it (spec 4.1), also named
    /// in the message. Null for other errors.
    /// </summary>
    public Location? CalledFrom { get; init; }

    /// <summary>Where the message's range ends (spec 13; exclusive): its line, and the column after its last character.</summary>
    public int EndLine { get; init; }
    public int EndColumn { get; init; }

    /// <summary>The message's code (spec 13), such as <c>E0042</c> or <c>W0003</c>: the same for every message of its kind.</summary>
    public string Code { get; init; } = "";

    /// <summary>The stage that finds messages of this kind (spec 13): <c>syntax</c>, <c>check</c>, <c>compile-time</c>, <c>layout</c>, <c>platform</c> or <c>write</c>; null for one with no stage yet.</summary>
    public string? Stage => MessageStages.Of(Code);

    /// <summary>A place in a source file.</summary>
    public sealed record Location(string File, int Line, int Column);

    /// <summary>
    /// The words a fix starts with (CLAUDE.md): a message's fix (<see cref="Syntax.Message.Fix"/>) is a sentence whose first
    /// word is one of them.
    /// </summary>
    public static readonly IReadOnlySet<string> FixVerbs = new HashSet<string>(StringComparer.Ordinal)
    {
        "Add", "Assign", "Call", "Change", "Check", "Choose", "Compare", "Convert", "Create", "Declare", "Define", "Export", "Fill", "Free", "Give",
        "Import", "Install", "Join", "Keep", "Leave", "Make", "Mark", "Match", "Measure", "Move", "Name", "Pass", "Place", "Prefer", "Put",
        "Read", "Remove", "Rename", "Replace", "Report", "Return", "Select", "Separate", "Set", "Split", "Start", "Store", "Take", "Use", "Write",
    };

    /// <summary>Whether <paramref name="fix"/> starts with one of <see cref="FixVerbs"/>, as a fix must.</summary>
    public static bool StartsWithFixVerb(string fix)
    {
        int end = 0;
        while (end < fix.Length && char.IsLetter(fix[end])) end++;
        return FixVerbs.Contains(fix[..end]);
    }

    public static Diagnostic From(CompileError e, string defaultFile)
    {
        var end = e.End ?? e.Pos with { Column = e.Pos.Column + 1 };
        return new Diagnostic(e.Pos.File ?? defaultFile, e.Pos.Line, e.Pos.Column, e.IsWarning ? Severity.Warning : Severity.Error, e.Parts.Shown, e.Parts.Fix)
        {
            CalledFrom = e.CalledFrom is { } call ? new Location(call.File ?? defaultFile, call.Line, call.Column) : null,
            EndLine = end.Line, EndColumn = end.Column, Code = e.Parts.Code,
        };
    }

    /// <summary>The line that ends the text output of a compile with errors or warnings: "3 errors", "1 error, 2 warnings" (spec 13).</summary>
    /// <param name="more">--max-errors stopped the compile before every error was found.</param>
    public static string Count(int count, bool more, int maxErrors, int warnings = 0) =>
        string.Join(", ", new[] { Plural(count, "error"), Plural(warnings, "warning") }.Where(p => p.Length > 0))
        + (more ? $"; more errors were not reported (--max-errors {maxErrors})" : "");

    private static string Plural(int n, string what) => n switch { 0 => "", 1 => $"1 {what}", _ => $"{n} {what}s" };

    /// <summary>
    /// The output of <c>grousy --json</c>: <c>ok</c>, the files written, the report's lines and the
    /// diagnostics (an empty list when the program compiled).
    /// </summary>
    public static string ToJson(bool ok, IReadOnlyList<string> files, string? report, IReadOnlyList<Diagnostic> diagnostics) =>
        JsonOutput.Write(Output(ok, files, report, diagnostics));

    /// <summary>The record <see cref="ToJson"/> writes, for a project's list of results (spec 12.4).</summary>
    internal static CompileOutput Output(bool ok, IReadOnlyList<string> files, string? report, IReadOnlyList<Diagnostic> diagnostics) =>
        new(ok, files, report?.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToArray() ?? [], diagnostics);
}
