using System.Runtime.Loader;
using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;
using Grousy.Plugins;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Plug-ins (P1; decision 2026-12-14, "file writers are C# plug-ins"): the built-in platforms' writers come from the core
/// plug-in in plugins/, loaded through the published interface; a package's own DLL adds writers named with its name; a
/// writer no plug-in provides is an error of the build, never of a check, since checks do not load plug-ins.
/// </summary>
public sealed class PackagePluginTests : TempFolderTest
{
    private const string Program = "var out: u8\nfn main() { out = 7 }\n";

    /// <summary>A VIC-20-like package whose program file is written by <paramref name="writer"/>, with the sample plug-in's DLL when <paramref name="dll"/>.</summary>
    private Platform Package(string writer, bool dll = false, string run = "")
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.FullName, "vic20"));
        File.WriteAllText(Path.Combine(dir.FullName, PlatformFile.FileName), $$"""
            {
              "$schema": "https://grousy.dev/schema/platform-1.json",
              "name": "vic20", "title": "VIC-20", "description": "Commodore VIC-20", "cpu": "nmos6502", "load": "$1001",
              "memory": { "program": [ "$1001..=$1DFF" ], "zeropage": [ "$02..=$8F" ], "rom": [ "$E000..=$FFFF" ] },
              "file": { "writer": "{{writer}}", "extension": ".prg" }, "labels": "vice"{{run}}
            }
            """);
        if (dll) File.Copy(Path.Combine(AppContext.BaseDirectory, "test-plugin", "Grousy.TestPlugin.dll"), Path.Combine(dir.FullName, "Grousy.TestPlugin.dll"));
        return PlatformFile.Read(dir.FullName);
    }

    [Fact]
    public void The_built_in_platforms_writers_come_from_the_core_plugin_through_the_interface()
    {
        foreach (var platform in Targets.Catalog.All)
        {
            foreach (var name in new[] { platform.Writer, platform.PlainWriter })
            {
                var writer = PluginLoader.Writer(platform, name).Writer;
                Assert.Equal(name.Name, writer.Name);
                Assert.Equal("Grousy.Plugins.Core", writer.GetType().Assembly.GetName().Name);
                Assert.NotSame(AssemblyLoadContext.Default, AssemblyLoadContext.GetLoadContext(writer.GetType().Assembly));
            }
        }
        Assert.False(AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Grousy.Plugins.Core" && AssemblyLoadContext.GetLoadContext(a) == AssemblyLoadContext.Default),
            "the compiler does not reference the core plug-in");
    }

    [Fact]
    public void A_packages_own_plugin_writes_its_program_file()
    {
        var platform = Package("sample.tagged", dll: true);
        Assert.True(platform.HasPlugin);
        var result = GrousyCompiler.Compile(Program, new() { Platform = platform });
        Assert.Equal([(byte)'G', (byte)'R', (byte)'S', (byte)'Y', 0x01, 0x10, .. result.Image], result.File);
        // The DLL was read into memory, so the package can be removed while the compiler runs.
        File.Delete(Path.Combine(platform.Folder, "Grousy.TestPlugin.dll"));
    }

    [Fact]
    public void A_packages_own_plugin_provides_a_rom_routine_that_grousy_run_calls()
    {
        var platform = Package("prg", dll: true, run: """, "run": { "routines": { "$FFD2": { "routine": "sample.answer", "name": "ANSWER" } } }""");
        var result = GrousyCompiler.Compile("var out: u8\nfn main() {\n asm {\n jsr $FFD2\n jsr $FFD2\n sta out\n }\n}\n", new() { Platform = platform });
        var run = Tools.Runner.Run(result);
        Assert.True(run.Returned, run.Stop);
        Assert.Equal(42, run.Ram.Bytes[result.Variables["out"].Address]);
        Assert.Equal(2, run.Ram.Bytes[0x03FF]);
    }

    [Fact]
    public void The_built_in_platforms_routines_come_from_the_core_plugin()
    {
        foreach (var platform in Targets.Catalog.All.Where(p => p.Run.Routines.Count > 0))
        {
            var routines = PluginLoader.Routines(platform, default);
            Assert.All(platform.Run.Routines, r => Assert.Equal("Grousy.Plugins.Core", routines[r.Routine].GetType().Assembly.GetName().Name));
        }
    }

    [Fact]
    public void A_writer_no_plugin_provides_is_an_error_of_the_build_at_its_name_and_not_of_a_check()
    {
        var platform = Package("tap");
        Assert.True(GrousyCompiler.Check(Program, new() { Platform = platform }).Ok);
        var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile(Program, new() { Platform = platform }));
        Assert.Equal("E0877", e.Parts.Code);
        Assert.Equal((5, 23), (e.Pos.Line, e.Pos.Column));
        Assert.EndsWith(PlatformFile.FileName, e.Pos.File);
        Assert.Equal("Unknown file.writer 'tap'.", e.Parts.Problem);
        Assert.Equal("Use 'prg', 'xex', 'prodos', 'ines' or 'raw'", e.Parts.Fix);
    }

    [Fact]
    public void A_dll_that_does_not_load_is_an_error_of_the_build()
    {
        var platform = Package("prg");
        File.WriteAllText(Path.Combine(platform.Folder, "broken.dll"), "not a DLL");
        var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile(Program, new() { Platform = platform }));
        Assert.Equal("E0876", e.Parts.Code);
        Assert.StartsWith("The plug-in broken.dll in ", e.Parts.Problem);
    }

    private sealed class Fake(string name, int version, params string[] writers) : IPlugin
    {
        public string Name => name;
        public int InterfaceVersion => version;
        public IReadOnlyList<IFileWriter> Writers { get; } = [.. writers.Select(w => new FakeWriter(w))];
        public IReadOnlyList<IRomRoutine> Routines { get; init; } = [];
    }

    private sealed class FakeWriter(string name) : IFileWriter
    {
        public string Name => name;
        public bool HoldsGaps => false;
        public byte[] Write(FileImage image) => [];
    }

    [Fact]
    public void A_plugin_for_another_interface_version_or_with_a_name_not_its_own_is_refused()
    {
        Assert.Null(PluginLoader.Problem(new Fake("sample", PluginInterface.Version, "sample.tagged"), builtIn: false, "sample.dll"));
        Assert.Equal("The plug-in 'sample' (sample.dll) is built for version 2 of the plug-in interface, and this compiler supports version 1.",
            PluginLoader.Problem(new Fake("sample", 2, "sample.tagged"), builtIn: false, "sample.dll"));
        Assert.Equal("The plug-in 'sample' (sample.dll) names a writer 'tap', and a package's plug-in starts each name with its own and a dot ('sample.tap').",
            PluginLoader.Problem(new Fake("sample", PluginInterface.Version, "tap"), builtIn: false, "sample.dll"));
        Assert.Null(PluginLoader.Problem(new Fake("core", PluginInterface.Version, "prg"), builtIn: true, "core.dll"));
    }
}
