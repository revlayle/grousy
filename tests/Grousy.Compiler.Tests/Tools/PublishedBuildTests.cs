using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The release download (roadmap: release package): the CLI published as a self-contained, trimmed single file
/// for this machine, with lib/ and platforms/ beside it, compiles a program and writes --json. Trimming drops what reflection
/// would need, so this checks that the JSON is source-generated (<c>JsonOutputContext</c>). The release
/// workflow runs it on Windows, Linux and macOS.
/// </summary>
[Trait("EveryOs", "true")]
public sealed class PublishedBuildTests : TempFolderTest
{
    [FactWhen("GROUSY_PUBLISHED", "it publishes the trimmed CLI with dotnet publish, which takes about a minute")]
    public void The_trimmed_single_file_compiles_and_writes_json()
    {
        string publish = Path.Combine(_dir.FullName, "grousy");
        var (code, output) = Start("dotnet", _dir.FullName, "publish", Path.Combine(ValidationTests.FindRepositoryFolder("src"), "Grousy.Cli"),
            "-c", "Release", "-r", RuntimeInformation.RuntimeIdentifier, "-p:DebugType=none", "-o", publish,
            "--disable-build-servers"); // a build server left running would hold the output pipe open, and Start would wait for it
        Assert.True(code == 0, output);
        Assert.DoesNotContain("warning IL", output); // a trim warning: something the trimmed build may lack

        string exe = Path.Combine(publish, OperatingSystem.IsWindows() ? "grousy.exe" : "grousy");
        Assert.Equal(["labels", "lib", "platforms"], Directory.GetDirectories(publish).Select(Path.GetFileName).Order());
        Assert.True(File.Exists(Path.Combine(publish, "lib", "math.grousy")), "lib/ is beside the executable");
        Assert.True(File.Exists(Path.Combine(publish, "platforms", "c64", "c64.grousy")), "platforms/ is beside the executable");

        // A program that imports the library, compiled from another folder: lib/ and platforms/ are found next to the executable.
        string source = Path.Combine(_dir.FullName, "hello.grousy");
        File.WriteAllText(source, "import c64\nvar out: u8\nfn main() { out = 1 }\n");
        (code, output) = Start(exe, _dir.FullName, "--json", "--target", "c64", "hello.grousy");
        Assert.True(code == 0, output);
        var json = JsonDocument.Parse(output).RootElement;
        Assert.True(json.GetProperty("ok").GetBoolean());
        Assert.True(File.Exists(Path.Combine(_dir.FullName, "hello.prg")));

        // An error: the diagnostics, with the enum written as a word.
        File.WriteAllText(source, "fn main() { nosuch = 1 }\n");
        (code, output) = Start(exe, _dir.FullName, "--json", "--target", "c64", "hello.grousy");
        Assert.Equal(1, code);
        var d = Assert.Single(JsonDocument.Parse(output).RootElement.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("error", d.GetProperty("severity").GetString());

        // grousy run --json and the version.
        File.WriteAllText(source, "var out: u8\nfn main() { out = 7 }\n");
        (code, output) = Start(exe, _dir.FullName, "run", "--json", "--target", "c64", "hello.grousy", "--dump", "out");
        Assert.True(code == 0, output);
        Assert.Equal(7, JsonDocument.Parse(output).RootElement.GetProperty("memory")[0].GetProperty("value").GetInt32());
        (code, output) = Start(exe, _dir.FullName, "--version");
        Assert.Equal(0, code);
        Assert.Equal($"grousy {Cli.Version}", output.Trim());
    }

    /// <summary>Runs a program; returns its exit code and standard output, followed by its standard error if it wrote any.</summary>
    private static (int Code, string Output) Start(string program, string folder, params string[] args)
    {
        var info = new ProcessStartInfo(program) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, error.Result.Length == 0 ? output : $"{output}\nstandard error:\n{error.Result}");
    }
}
