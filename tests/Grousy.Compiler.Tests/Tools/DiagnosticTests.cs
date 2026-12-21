using System.Text.Json;
using Grousy.Compiler.Syntax;
using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>M19: diagnostics for tools, the output of <c>grousy --json</c>. Spec 13 (compiler design: the tools).</summary>
public class DiagnosticTests
{
    private static Diagnostic Error(string source, string file = "game.grousy")
    {
        var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile(source));
        return Diagnostic.From(e, file);
    }

    [Fact]
    public void An_error_gives_its_place_what_is_wrong_and_the_fix()
    {
        var d = Error("var v: u8\nfn main() {\n    v = 300\n}");
        Assert.Equal("game.grousy", d.File);
        Assert.Equal(3, d.Line);
        Assert.Equal(9, d.Column);
        Assert.Equal(Severity.Error, d.Severity);
        Assert.Equal("300 does not fit in u8 (0 to 255).", d.Message);
        Assert.Equal("Use a value in that range, or a wider type", d.Suggestion);
    }

    [Fact]
    public void The_message_and_the_suggestion_are_the_whole_text()
    {
        var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile("var w: u16\nfn main() { match w { 0 => w = 1 } }"));
        var d = Diagnostic.From(e, "x.grousy");
        Assert.Equal("'match' on a 16-bit value is not supported yet.", d.Message);
        Assert.Equal("Match on .lo or .hi, or use if / else if", d.Suggestion);
        Assert.Equal(e.Description, d.Message + " " + d.Suggestion);
    }

    [Fact]
    public void A_fix_after_a_semicolon_is_a_suggestion()
    {
        var d = Error("fn addr() { }\nfn main() { }");
        Assert.Equal("'addr' is a built-in function", d.Message);
        Assert.Equal("Choose another name", d.Suggestion);
    }

    [Fact]
    public void A_string_in_code_suggests_declaring_it_as_data()
    {
        var d = Error("import c64\nfn main() { c64.print(\"HI\", 2) }");
        Assert.Equal("A string can only be the value of data or a global array.", d.Message);
        Assert.Equal("Declare it as data, e.g. 'data HI = \"HI\"', and pass addr(HI), len(HI)", d.Suggestion);
        Assert.Equal(2, d.Line);
        Assert.Equal(23, d.Column);
    }

    [Fact]
    public void An_error_with_no_fix_has_no_suggestion()
    {
        var d = Error("var x: u8\nfn main() { x = ) }");   // listed in FixSentenceTests.NoFix
        Assert.Null(d.Suggestion);
        Assert.Contains("')'", d.Message);
    }

    /// <summary>A message's parts make its text (M28a): the fix after the problem's '.', or after its ';' with a small letter.</summary>
    [Theory]
    [InlineData("Something is wrong", null, "Something is wrong", "Something is wrong")]
    [InlineData("A is wrong. It is bad.", "Write b instead", "A is wrong. It is bad. Write b instead", "A is wrong. It is bad.")]
    [InlineData("x is wrong;", "Use y", "x is wrong; use y", "x is wrong")]
    public void A_messages_parts_make_its_text(string problem, string? fix, string text, string shown)
    {
        var m = new Syntax.Message(problem, fix, "E0001");
        Assert.Equal(text, m.Text);
        Assert.Equal(shown, m.Shown);
    }

    [Theory]
    [InlineData("Use another", true)]
    [InlineData("Write 'n += 1'", true)]
    [InlineData("Usually fine", false)]
    [InlineData("use another", false)]
    public void A_fix_starts_with_a_fix_verb(string fix, bool starts) => Assert.Equal(starts, Diagnostic.StartsWithFixVerb(fix));

    [Fact]
    public void The_json_of_an_error()
    {
        var d = Error("var w: u16\nfn main() { match w { 0 => w = 1 } }");
        using var doc = JsonDocument.Parse(Diagnostic.ToJson(false, [], null, [d]));
        var root = doc.RootElement;
        Assert.False(root.GetProperty("ok").GetBoolean());
        Assert.Equal(0, root.GetProperty("files").GetArrayLength());
        Assert.Equal(0, root.GetProperty("report").GetArrayLength());
        var e = root.GetProperty("diagnostics")[0];
        Assert.Equal("game.grousy", e.GetProperty("file").GetString());
        Assert.Equal(2, e.GetProperty("line").GetInt32());
        Assert.Equal(19, e.GetProperty("column").GetInt32());
        Assert.Equal("error", e.GetProperty("severity").GetString());
        Assert.Equal("'match' on a 16-bit value is not supported yet.", e.GetProperty("message").GetString());
        Assert.Equal("Match on .lo or .hi, or use if / else if", e.GetProperty("suggestion").GetString());
    }

    /// <summary>M28a: three fields after the others, which keep their names and order: the range's end and the code; then the stage.</summary>
    [Fact]
    public void The_json_of_an_error_ends_with_its_range_its_code_and_its_stage()
    {
        var d = Error("var total: u16\nvar small: u8\nfn main() {\n    small = total\n}");
        using var doc = JsonDocument.Parse(Diagnostic.ToJson(false, [], null, [d]));
        var e = doc.RootElement.GetProperty("diagnostics")[0];
        Assert.Equal(["file", "line", "column", "severity", "message", "suggestion", "calledFrom", "endLine", "endColumn", "code", "stage"],
            e.EnumerateObject().Select(p => p.Name));
        // 'total' at column 13: the range ends after its last character.
        Assert.Equal((4, 13, 4, 18), (e.GetProperty("line").GetInt32(), e.GetProperty("column").GetInt32(),
            e.GetProperty("endLine").GetInt32(), e.GetProperty("endColumn").GetInt32()));
        Assert.Matches("^E[0-9]{4}$", e.GetProperty("code").GetString());
    }

    /// <summary>
    /// One message of each stage that a program's text can give (decision 2026-12-20, "message stages"), through <c>grousy --json</c>. <c>--check</c>,
    /// which stops before layout, gives the same message, or none when <paramref name="found"/> is false.
    /// </summary>
    [Theory]
    [InlineData("syntax", "E0677", "c64", "fn main() {", true)]
    [InlineData("check", "E0305", "c64", "fn main() { nosuch = 1 }", true)]
    [InlineData("check", "W0008", "c64", "fn main() { var unused: u8 = 1 }", true)]
    [InlineData("compile-time", "E0042", "c64", "const fn f(n: int) -> int { return 1 / n }\nconst K = f(0)\nfn main() { }", true)]
    [InlineData("compile-time", "E0707", "c64", "assert 1 > 2, \"No.\"\nfn main() { }", true)]
    [InlineData("layout", "E0003", "c64", "var big: [u8; 200] @ zp\nfn main() { }", false)]
    [InlineData("layout", "E0015", "c64", "var a: [u8; 4]\nvar n: u8\nfn main() { for i in 0..4 using X { for j in 0..4 using Y { a[i] = j\na[n] = 1 } } }", false)]
    [InlineData("platform", "E0729", "nes", "fn main() { }", true)]
    [InlineData("write", "E0116", "apple2", null, false)]
    public void The_json_gives_the_stage_that_finds_the_message(string stage, string code, string target, string? source, bool found)
    {
        var dir = Directory.CreateTempSubdirectory("grousy-stage");
        try
        {
            string path = Path.Combine(dir.FullName, "main.grousy");
            File.WriteAllText(path, source ?? TooBigForProDos);
            List<string> args = ["--target", target, "--json", path];
            if (source is null)
            {
                // The areas hold the program, but the system file's place does not.
                string project = Path.Combine(dir.FullName, "grousy.json");
                File.WriteAllText(project, """{ "builds": { "a": { "target": "apple2", "main": "main.grousy", "memory": { "program": [ "$0800..=$1FFF", "$2000..=$BEFF" ] } } } }""");
                args = ["--json", project];
            }
            Assert.Equal([(code, stage)], Stages(Command.Grousy([.. args]).Output));
            Assert.Equal(found ? [(code, stage)] : [], Stages(Command.Grousy(["--check", .. args]).Output));
        }
        finally { dir.Delete(recursive: true); }
    }

    /// <summary>A <c>platform</c> message can come after the checks, so <c>--check</c> does not find it: the skill says so.</summary>
    [Fact]
    public void Check_does_not_find_a_platform_message_that_comes_after_the_checks()
    {
        var dir = Directory.CreateTempSubdirectory("grousy-stage");
        try
        {
            string path = Path.Combine(dir.FullName, "grousy.json");
            File.WriteAllText(path, """{ "builds": { "a": { "target": "nes", "main": "main.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }""");
            File.WriteAllText(Path.Combine(dir.FullName, "main.grousy"), "fn f() { }\ndata nmi_vector: u16 @ $FFFA = addr(f)\nfn main() { }");
            Assert.Equal([("E0719", "platform")], Stages(Command.Grousy(["--json", path]).Output));
            Assert.Equal([], Stages(Command.Grousy(["--check", "--json", path]).Output));
        }
        finally { dir.Delete(recursive: true); }
    }

    /// <summary>The stages of messages that are not about the program (decision 2026-12-21, question 252): the command, and a description file.</summary>
    [Theory]
    [InlineData("command", "E0753", """{ "builds": { "a": { "target": "c64", "main": "main.grousy" } } }""", "--nosuch")]
    [InlineData("command", "E0813", """{ "builds": { "a": { "target": "c64", "main": "main.grousy" } } }""", "b")]
    [InlineData("project", "E0772", """{ "builds" }""", null)]
    [InlineData("project", "E0795", """{ "builds": { "a": { "target": "c64", "main": "main.grousy", "nosuch": 1 } } }""", null)]
    public void The_json_gives_the_stage_of_a_message_that_is_not_about_the_program(string stage, string code, string project, string? argument)
    {
        var dir = Directory.CreateTempSubdirectory("grousy-stage");
        try
        {
            string path = Path.Combine(dir.FullName, "grousy.json");
            File.WriteAllText(path, project);
            File.WriteAllText(Path.Combine(dir.FullName, "main.grousy"), "fn main() { }");
            string[] args = argument is null ? ["--json", path] : ["--json", path, argument];
            Assert.Equal([(code, stage)], Stages(Command.Grousy(args).Output));
            Assert.Equal([(code, stage)], Stages(Command.Grousy(["--check", .. args]).Output));
        }
        finally { dir.Delete(recursive: true); }
    }

    private static readonly string TooBigForProDos =
        string.Concat(Enumerable.Range(0, 160).Select(k => $"data T{k}: [u8; 256] = repeat({k}, 256)\n"))
        + "var n: u8\nfn main() {\n" + string.Concat(Enumerable.Range(0, 160).Select(k => $"    n += T{k}[1]\n")) + "}\n";

    /// <summary>The code and the stage of each diagnostic in <paramref name="json"/>, a program's or a project's.</summary>
    private static List<(string?, string?)> Stages(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var outputs = root.TryGetProperty("builds", out var builds) ? [root, .. builds.EnumerateArray()] : new List<JsonElement> { root };
        return outputs.SelectMany(o => o.GetProperty("diagnostics").EnumerateArray())
            .Select(d => (d.GetProperty("code").GetString(), d.TryGetProperty("stage", out var s) ? s.GetString() : "no field")).ToList();
    }

    [Theory]
    [InlineData("var v: u8\nfn main() {\n    v = 300\n}", 3, 9, 12)]                 // a constant: its digits
    [InlineData("fn main() {\n    nosuch = 1\n}", 2, 5, 11)]                         // a name
    [InlineData("var a: u8\nfn main() {\n    a = a + true\n}", 3, 11, 17)]          // an operation: from its operator
    [InlineData("var r: u8\nfn helper(x: u8) -> u8 {\n    x = 1\n}\nfn main() {\n    r = helper(1)\n}", 2, 4, 10)]   // a declaration: its name (question 220)
    [InlineData("var r: u8\nfn main() {\n    indexed match r {  \n        _ => { r = 1 }\n    }\n}", 3, 13, 22)]   // a node over lines: its first line
    [InlineData("var r: u8\nfn main() {\n    indexed match r { // note\n        _ => { r = 1 }\n    }\n}", 3, 13, 22)]   // ... without a comment at its end
    [InlineData("var r: u8\nfn main() {\n    indexed match r { /* note */\n        _ => { r = 1 }\n    }\n}", 3, 13, 22)]
    public void A_range_covers_what_is_wrong(string source, int line, int column, int endColumn)
    {
        var d = Error(source);
        Assert.Equal((line, column, line, endColumn), (d.Line, d.Column, d.EndLine, d.EndColumn));
    }

    [Theory]
    [InlineData("x = \"a//b\" // note", 11)]        // a comment mark inside a string is text
    [InlineData("x = 'a\\'//' /* note */", 12)]     // ... after an escaped quote too
    [InlineData("x = \"open\\", 11)]               // an unclosed string ends with its line
    public void A_line_ends_before_its_comment(string line, int endColumn)
    {
        SourceTexts.Add("line-end.grousy", line + "\nnext");
        Assert.Equal(endColumn, SourceTexts.LineEnd(new SourcePos(1, 1, "line-end.grousy"))?.Column);
    }

    [Fact]
    public void An_error_at_a_place_with_no_end_covers_one_character()
    {
        var e = new CompileError(new SourcePos(3, 7, "not-parsed.grousy"), "Wrong.", "Use another", "E0001");
        var d = Diagnostic.From(e, "game.grousy");
        Assert.Equal((3, 8), (d.EndLine, d.EndColumn));
    }

    [Fact]
    public void The_same_kind_of_error_has_the_same_code_and_another_kind_another()
    {
        var a = Error("var v: u8\nfn main() {\n    v = 300\n}");
        var b = Error("var v: u8\nfn main() {\n    v = 1000\n}");
        var c = Error("fn main() {\n    nosuch = 1\n}");
        Assert.Equal(a.Code, b.Code);
        Assert.NotEqual(a.Code, c.Code);
    }

    [Fact]
    public void A_warnings_code_starts_with_w()
    {
        var w = Assert.Single(GrousyCompiler.Compile("fn main() { var unused: u8 = 1 }").Warnings);
        var d = Diagnostic.From(w, "game.grousy");
        Assert.Matches("^W[0-9]{4}$", d.Code);
        Assert.Equal((1, 17, 1, 23), (d.Line, d.Column, d.EndLine, d.EndColumn));
    }

    [Fact]
    public void A_command_line_error_has_a_code_and_no_place()
    {
        var (code, output, _) = Command.Grousy("--json", "--target", "c64", "--nosuch");
        Assert.Equal(1, code);
        var e = JsonDocument.Parse(output).RootElement.GetProperty("diagnostics")[0];
        Assert.Equal("Unknown option --nosuch.", e.GetProperty("message").GetString());
        Assert.Matches("^E[0-9]{4}$", e.GetProperty("code").GetString());
        Assert.Equal((0, 0), (e.GetProperty("endLine").GetInt32(), e.GetProperty("endColumn").GetInt32()));
    }

    [Fact]
    public void The_json_of_a_compiled_program_lists_the_files_and_the_report()
    {
        var result = GrousyCompiler.Compile("var x: u8\nfn main() { x = 1 }");
        string json = Diagnostic.ToJson(true, ["game.prg", "game.lst"], result.Report, []);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.True(root.GetProperty("ok").GetBoolean());
        Assert.Equal(["game.prg", "game.lst"], root.GetProperty("files").EnumerateArray().Select(f => f.GetString()));
        Assert.StartsWith("Code and data: $0801-", root.GetProperty("report")[0].GetString());
        Assert.Equal(0, root.GetProperty("diagnostics").GetArrayLength());
    }

    [Fact]
    public void A_missing_suggestion_is_null_in_the_json()
    {
        var d = Error("var x: u8\nfn main() { x = ) }");   // listed in FixSentenceTests.NoFix
        using var doc = JsonDocument.Parse(Diagnostic.ToJson(false, [], null, [d]));
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("diagnostics")[0].GetProperty("suggestion").ValueKind);
    }

    // ---------- The call's location (spec 4.1, decision 2026-11-11, question 102) ----------

    private static JsonElement Json(Diagnostic d)
    {
        using var doc = JsonDocument.Parse(Diagnostic.ToJson(false, [], null, [d]));
        return doc.RootElement.GetProperty("diagnostics")[0].Clone();
    }

    [Fact]
    public void An_error_in_a_const_fn_gives_the_calls_location_as_a_field()
    {
        var d = Error("const fn f(n: int) -> int {\n    return 10 / n\n}\nconst A = 1\nconst K = f(0)\nfn main() { }");
        var e = Json(d);
        Assert.Equal(2, e.GetProperty("line").GetInt32());
        Assert.Equal("Division by zero (called from line 5).", e.GetProperty("message").GetString());
        var call = e.GetProperty("calledFrom");
        Assert.Equal("game.grousy", call.GetProperty("file").GetString());
        Assert.Equal(5, call.GetProperty("line").GetInt32());
        Assert.Equal(11, call.GetProperty("column").GetInt32());
    }

    [Fact]
    public void A_failing_assert_in_a_const_fn_gives_the_calls_location_as_a_field()
    {
        var d = Error("const fn f(n: int) -> int {\n    assert n < 10, \"f: n must be below 10\"\n    return n\n}\nconst K = f(12)\nfn main() { }");
        var e = Json(d);
        Assert.Equal(2, e.GetProperty("line").GetInt32());
        Assert.Equal("f: n must be below 10 (called from line 5)", e.GetProperty("message").GetString());
        Assert.Equal(5, e.GetProperty("calledFrom").GetProperty("line").GetInt32());
        Assert.Equal(11, e.GetProperty("calledFrom").GetProperty("column").GetInt32());
    }

    [Fact]
    public void An_error_in_generated_code_gives_the_generator_calls_location()
    {
        // A branch out of range, found by the assembler, and an operand the checker rejects.
        var far = Error("const fn h() {\n    var end = label()\n    emit { beq end }\n    for _ in 0..200 { emit { nop } }\n    emit { end: }\n}\nfn main() {\n    asm {\n        h()\n    }\n}");
        Assert.Equal(3, far.Line);
        Assert.Contains("(generated by the call at line 9)", far.Message);
        Assert.Equal(9, Json(far).GetProperty("calledFrom").GetProperty("line").GetInt32());
        var bad = Error("const fn g() {\n    emit { lda #300 }\n}\nfn main() {\n    asm {\n        nop\n        g()\n    }\n}");
        Assert.Equal(2, bad.Line);
        Assert.Equal(7, Json(bad).GetProperty("calledFrom").GetProperty("line").GetInt32());
        Assert.Contains("(generated by the call at line 7)", bad.Message);
    }

    [Fact]
    public void An_error_in_a_module_const_fn_gives_the_main_files_call()
    {
        var dir = Directory.CreateTempSubdirectory("grousy");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "tables.grousy"), "const fn f() -> int {\n    return 1 / 0\n}\n");
            string main = Path.Combine(dir.FullName, "main.grousy");
            var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile("import tables\nconst K = tables.f()\nfn main() { }", new() { SourcePath = main }));
            var json = Json(Diagnostic.From(e, main));
            Assert.EndsWith("tables.grousy", json.GetProperty("file").GetString());
            Assert.Equal(main, json.GetProperty("calledFrom").GetProperty("file").GetString());
            Assert.Equal(2, json.GetProperty("calledFrom").GetProperty("line").GetInt32());
        }
        finally { dir.Delete(recursive: true); }
    }

    [Fact]
    public void Other_errors_have_no_call_location()
    {
        Assert.Equal(JsonValueKind.Null, Json(Error("fn main() { x = 1 }")).GetProperty("calledFrom").ValueKind);
        // An error at the top level of a constant is not inside a const fn.
        Assert.Equal(JsonValueKind.Null, Json(Error("const K = 1 / 0.0\nfn main() { }")).GetProperty("calledFrom").ValueKind);
    }
}
