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
        Assert.Equal(["labels", "lib", "platforms", "plugins"], Directory.GetDirectories(publish).Select(Path.GetFileName).Order());
        Assert.True(File.Exists(Path.Combine(publish, "plugins", "Grousy.Plugins.Core.dll")), "the core plug-in is in plugins/");
        Assert.True(File.Exists(Path.Combine(publish, "platforms", "nes", "Grousy.Plugins.Nes.dll")), "the NES's devices are in its package");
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

        // A project's package with a plug-in of its own (PackagePluginTests' sample): the trimmed build loads it through the interface.
        string vic20 = Directory.CreateDirectory(Path.Combine(_dir.FullName, "vic20")).FullName;
        File.WriteAllText(Path.Combine(vic20, "platform.json"), """
            {
              "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/platform-1.json",
              "name": "vic20", "title": "VIC-20", "description": "Commodore VIC-20", "cpu": "nmos6502", "load": "$1001",
              "memory": { "program": [ "$1001..=$1DFF" ], "zeropage": [ "$02..=$8F" ] },
              "file": { "writer": "sample.tagged", "extension": ".prg" }, "labels": "vice", "plugin": "Grousy.TestPlugin.dll"
            }
            """);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "test-plugin", "Grousy.TestPlugin.dll"), Path.Combine(vic20, "Grousy.TestPlugin.dll"));
        File.WriteAllText(Path.Combine(_dir.FullName, "vic.grousy"), "var out: u8\nfn main() { out = 1 }\n");
        File.WriteAllText(Path.Combine(_dir.FullName, "grousy.json"), """{ "platforms": [ "vic20" ], "builds": { "vic": { "target": "vic20", "main": "vic.grousy" } } }""");
        (code, output) = Start(exe, _dir.FullName, "grousy.json");
        Assert.True(code == 0, output);
        Assert.Equal("GRSY"u8.ToArray(), File.ReadAllBytes(Path.Combine(_dir.FullName, "build", "vic", "vic.prg"))[..4]);
        File.Delete(Path.Combine(_dir.FullName, "grousy.json"));

        // The sample package (examples/packages), installed: its project's two builds, and a run that waits on its plug-in's clock.
        (code, output) = Start(exe, _dir.FullName, "platform", "install", Targets.SampleFolder);
        Assert.True(code == 0, output);
        string hello = Directory.CreateDirectory(Path.Combine(_dir.FullName, "hello")).FullName;
        File.Copy(Path.Combine(ValidationTests.FindRepositoryFolder("examples"), "packages", "hello", "hello.grousy"), Path.Combine(hello, "hello.grousy"));
        File.WriteAllText(Path.Combine(hello, "grousy.json"), """{ "target": "vic20", "main": "hello.grousy", "builds": { "unexpanded": { }, "expanded": { "variants": [ "8k", "ntsc" ] } } }""");
        (code, output) = Start(exe, hello, "grousy.json");
        Assert.True(code == 0, output);
        foreach (var (build, standard) in new[] { ("unexpanded", "PAL"), ("expanded", "NTSC") })
        {
            (code, output) = Start(exe, hello, "run", "--screen", "grousy.json", build);
            Assert.True(code == 0, output);
            Assert.Contains($"|{standard,-22}|", output);
        }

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

        // A NES run goes through the NES package's plug-in (its devices), loaded in the trimmed build.
        string nes = Directory.CreateDirectory(Path.Combine(_dir.FullName, "nesrun")).FullName;
        File.WriteAllText(Path.Combine(nes, "frame.grousy"), "var out: u8\nfn main() { out = 7 }\n");
        File.WriteAllText(Path.Combine(nes, "grousy.json"), """{ "builds": { "frame": { "target": "nes", "main": "frame.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }""");
        (code, output) = Start(exe, nes, "run", "--json", "--target", "nes", "frame.grousy", "--dump", "out");
        Assert.True(code == 0, output);
        Assert.Equal(7, JsonDocument.Parse(output).RootElement.GetProperty("memory")[0].GetProperty("value").GetInt32());
        // Cartridges of the C64 and the Atari: the core plug-in's crt and car writers.
        string carts = Directory.CreateDirectory(Path.Combine(_dir.FullName, "carts")).FullName;
        File.WriteAllText(Path.Combine(carts, "cart.grousy"), "var out: u8 = 6\nfn main() { out += 1 }\n");
        File.WriteAllText(Path.Combine(carts, "grousy.json"), """{ "main": "cart.grousy", "builds": { "c64": { "target": "c64", "cartridge": { "board": "standard" } }, "atari": { "target": "atari", "cartridge": { "board": "standard" } }, "md": { "target": "c64", "cartridge": { "board": "magicdesk" } }, "am": { "target": "atari", "cartridge": { "board": "atarimax" } } } }""");
        (code, output) = Start(exe, carts, "grousy.json");
        Assert.True(code == 0, output);
        foreach (var (build, extension, length) in new[] { ("c64", ".crt", 0x2050), ("atari", ".car", 0x2010), ("md", ".crt", 0x2050), ("am", ".car", 0x100010) })
        {
            Assert.Equal(length, new FileInfo(Path.Combine(carts, "build", build, "cart" + extension)).Length);
            (code, output) = Start(exe, carts, "run", "--json", "--dump", "out", "grousy.json", build);
            Assert.True(code == 0, output);
            Assert.Equal(7, JsonDocument.Parse(output).RootElement.GetProperty("memory")[0].GetProperty("value").GetInt32());
        }
        (code, output) = Start(exe, _dir.FullName, "--version");
        Assert.Equal(0, code);
        Assert.Equal($"grousy {Cli.Version}", output.Trim());
    }

    /// <summary>Runs a program; returns its exit code and standard output, followed by its standard error if it wrote any.</summary>
    private (int Code, string Output) Start(string program, string folder, params string[] args)
    {
        var info = new ProcessStartInfo(program) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        info.Environment["GROUSY_HOME"] = Path.Combine(_dir.FullName, "home");
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, error.Result.Length == 0 ? output : $"{output}\nstandard error:\n{error.Result}");
    }
}
