using System.Text.Json;

namespace Grousy.Compiler.Tests;

/// <summary>
/// <c>grousy --check</c> (spec 13; M28a): the lexer, the parser and the checker, with the build's messages,
/// <c>--json</c> format, warning switches and exit code, and no files written. Errors only a build finds
/// are not reported.
/// Spec 13 (compiler design: the tools).
/// </summary>
[Trait("EveryOs", "true")]
public sealed class CheckToolTests : TempFolderTest
{
    private static (int Code, string Output, string Error) Grousy(params string[] args) => Command.Grousy(Command.C64(args));

    private string Write(string source)
    {
        var path = Path.Combine(_dir.FullName, "main.grousy");
        File.WriteAllText(path, source);
        return path;
    }

    /// <summary>Only the source: no program, listing or label file.</summary>
    private void NoFilesWritten() => Assert.Equal(["main.grousy"], _dir.GetFiles().Select(f => f.Name));

    private const string TwoErrors = "var out: u8\nfn main() {\n out = nosuch\n out = 1 + true\n}\n";

    [Fact]
    public void A_program_that_checks_gives_nothing_and_writes_no_files()
    {
        var (code, output, error) = Grousy("--check", Write("var out: u8\nfn main() { out = 1 }\n"));
        Assert.Equal((0, "", ""), (code, output, error));
        NoFilesWritten();
    }

    [Fact]
    public void Errors_are_the_builds_errors()
    {
        string path = Write(TwoErrors);
        var build = Grousy(path);
        var check = Grousy("--check", path);
        Assert.Equal(1, check.Code);
        Assert.Equal(build.Error, check.Error);
        Assert.Contains("2 errors", check.Error);
        NoFilesWritten();
    }

    [Fact]
    public void Json_gives_the_builds_diagnostics_with_no_files_and_no_report()
    {
        string path = Write(TwoErrors);
        var build = JsonDocument.Parse(Grousy("--json", path).Output).RootElement;
        var (code, output, _) = Grousy("--check", "--json", path);
        var check = JsonDocument.Parse(output).RootElement;
        Assert.Equal(1, code);
        Assert.False(check.GetProperty("ok").GetBoolean());
        Assert.Equal(0, check.GetProperty("files").GetArrayLength());
        Assert.Equal(0, check.GetProperty("report").GetArrayLength());
        Assert.Equal(build.GetProperty("diagnostics").ToString(), check.GetProperty("diagnostics").ToString());
    }

    [Fact]
    public void Json_of_a_program_that_checks_is_ok()
    {
        var (code, output, _) = Grousy("--check", "--json", Write("fn main() { var unused: u8 = 1 }\n"));
        var json = JsonDocument.Parse(output).RootElement;
        Assert.Equal(0, code);
        Assert.True(json.GetProperty("ok").GetBoolean());
        Assert.Equal("warning", Assert.Single(json.GetProperty("diagnostics").EnumerateArray()).GetProperty("severity").GetString());
        NoFilesWritten();
    }

    [Fact]
    public void Warnings_and_their_switches_are_a_builds()
    {
        string path = Write("var out: u8\nfn main() {\n var unused: u8 = 1\n out = 7\n}\n");
        var (code, _, error) = Grousy("--check", path);
        Assert.Equal(0, code);
        Assert.Equal($"{path}:3:6: warning: 'unused' is never used. Remove it, or start its name with '_' to keep it{Environment.NewLine}1 warning", error.Trim());

        Assert.Equal((0, ""), (Grousy("--check", "--no-warnings", path) is var off ? (off.Code, off.Error) : default));
        var strict = Grousy("--check", "--warnings-as-errors", path);
        Assert.Equal(1, strict.Code);
        Assert.EndsWith("1 error", strict.Error.Trim());
        NoFilesWritten();
    }

    [Fact]
    public void Max_errors_is_a_builds()
    {
        var (code, _, error) = Grousy("--check", "--max-errors", "1", Write(TwoErrors));
        Assert.Equal(1, code);
        Assert.EndsWith("1 error; more errors were not reported (--max-errors 1)", error.Trim());
    }

    [Fact]
    public void The_call_graph_is_checked()
    {
        var (code, _, error) = Grousy("--check", Write("fn main() { f() }\nfn f() { g() }\nfn g() { f() }\n"));
        Assert.Equal(1, code);
        Assert.Contains("Recursion is not allowed: f -> g -> f", error);
    }

    [Fact]
    public void An_error_only_the_build_finds_is_not_reported()
    {
        // Data fixed at an address outside the program's areas: the layout's error, after the checks.
        string path = Write("data screen: [u8; 2] @ $0400 = [1, 2]\nfn main() { }\n");
        Assert.Equal(1, Grousy(path).Code);
        var (code, _, error) = Grousy("--check", path);
        Assert.Equal((0, ""), (code, error));
    }

    [Fact]
    public void A_missing_file_is_an_error()
    {
        string path = Path.Combine(_dir.FullName, "nosuch.grousy");
        var (code, _, error) = Grousy("--check", path);
        Assert.Equal(1, code);
        Assert.Equal($"Cannot read {path}: the file does not exist. Check the path", error.Trim());
    }

    [Fact]
    public void Check_is_not_an_option_of_run()
    {
        var (code, _, error) = Command.Grousy("run", "--target", "c64", "--check", Write("fn main() { }\n"));
        Assert.Equal(1, code);
        Assert.StartsWith("--check is an option of grousy <file.grousy>, not of grousy run", error.Trim());
    }
}
