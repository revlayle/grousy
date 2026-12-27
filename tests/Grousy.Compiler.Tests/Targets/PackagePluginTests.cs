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
    private Platform Package(string writer, bool dll = false, string run = "", string plugin = "")
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.FullName, "vic20"));
        File.WriteAllText(Path.Combine(dir.FullName, PlatformFile.FileName), $$"""
            {
              "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/platform-1.json",
              "name": "vic20", "title": "VIC-20", "description": "Commodore VIC-20", "cpu": "nmos6502", "load": "$1001",
              "memory": { "program": [ "$1001..=$1DFF" ], "zeropage": [ "$02..=$8F" ], "rom": [ "$E000..=$FFFF" ] },
              "file": { "writer": "{{writer}}", "extension": ".prg" }, "labels": "vice"{{run}}{{(dll ? ", \"plugin\": \"Grousy.TestPlugin.dll\"" : plugin)}}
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
            foreach (var name in new[] { platform.Writer, platform.PlainWriter }.Concat(platform.Boards.Select(b => b.Writer)).OfType<PluginName>())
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
    public void A_packages_own_plugin_provides_the_devices_a_run_goes_through()
    {
        var platform = Package("prg", dll: true, run: """, "run": { "devices": "sample.devices" }""");
        // A few instructions (the startup code's and two nops) before the read of $9000.
        var result = GrousyCompiler.Compile("var out: u8\nfn main() {\n asm {\n nop\n nop\n lda $9000\n sta out\n }\n}\n", new() { Platform = platform });
        var run = Tools.Runner.Run(result);
        Assert.True(run.Returned, run.Stop);
        byte steps = run.Ram.Bytes[result.Variables["out"].Address];
        Assert.InRange(steps, 2, 20);
        Assert.Equal(["SAMPLE"], Tools.Runner.ScreenText(run));
        Assert.Equal((0x9000, 6, 1), Tools.Runner.Screen(run));
        Assert.Equal("Grousy.TestPlugin", run.Chips<Grousy.Plugins.IDevices>()!.GetType().Assembly.GetName().Name);
    }

    [Fact]
    public void The_nes_devices_come_from_the_nes_packages_plugin()
    {
        var model = PluginLoader.Devices(Targets.Nes, Targets.Nes.Run.Devices!);
        Assert.Equal("nes.devices", model.Name);
        Assert.Equal("Grousy.Plugins.Nes", model.GetType().Assembly.GetName().Name);
        Assert.Equal(Path.Combine(Targets.Nes.Folder, "Grousy.Plugins.Nes.dll"), Targets.Nes.Plugin!.Name);
        // The tests reference the plug-in to read its chips, so the loader uses their copy (PluginLoader.FromCompiler).
        Assert.Same(typeof(Grousy.Plugins.Nes.NesBus).Assembly, model.GetType().Assembly);
        Assert.True(Targets.Nes.HasPlugin);
    }

    [Fact]
    public void Devices_no_plugin_provides_are_an_error_at_their_name_when_a_run_starts()
    {
        var platform = Package("prg", dll: true, run: """, "run": { "devices": "sample.ppu" }""");
        var result = GrousyCompiler.Compile(Program, new() { Platform = platform });
        var e = Assert.Throws<CompileError>(() => Tools.Runner.Run(result));
        Assert.Equal(("E0881", "Unknown run.devices 'sample.ppu'.", "Use 'sample.devices'"), (e.Parts.Code, e.Parts.Problem, e.Parts.Fix));
        Assert.Equal(5, e.Pos.Line);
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
        Assert.Equal("Use 'prg', 'crt', 'xex', 'car', 'prodos', 'ines' or 'raw'", e.Parts.Fix);
    }

    [Fact]
    public void A_dll_that_does_not_load_is_an_error_of_the_build_at_the_plugin_field()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.FullName, "vic20"));
        File.WriteAllText(Path.Combine(dir.FullName, "broken.dll"), "not a DLL");
        var platform = Package("prg", plugin: ",\n\"plugin\": \"broken.dll\"");
        var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile(Program, new() { Platform = platform }));
        Assert.Equal("E0876", e.Parts.Code);
        Assert.StartsWith("The plug-in broken.dll in ", e.Parts.Problem);
        Assert.Equal((6, 11), (e.Pos.Line, e.Pos.Column));
    }

    [Fact]
    public void Only_the_dll_the_plugin_field_names_is_loaded()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.FullName, "vic20"));
        File.WriteAllText(Path.Combine(dir.FullName, "notes.dll"), "not a DLL, and not the plug-in");
        var platform = Package("prg");
        Assert.False(platform.HasPlugin);
        var result = GrousyCompiler.Compile(Program, new() { Platform = platform });
        Assert.Equal([0x01, 0x10], result.File[..2]);
    }

    [Fact]
    public void The_shipped_and_sample_plugins_use_only_the_parts_of_net_the_release_keeps()
    {
        Assert.Null(PluginReferences.NotKept(Path.Combine(PluginLoader.BuiltInFolder, "Grousy.Plugins.Core.dll")));
        Assert.Null(PluginReferences.NotKept(Path.Combine(AppContext.BaseDirectory, "test-plugin", "Grousy.TestPlugin.dll")));
        Assert.Null(PluginReferences.NotKept(Targets.Nes.Plugin!.Name));
        Assert.Equal("System.IO (System.Runtime)", PluginReferences.Problem("System.Runtime", "System.IO", "File"));
        Assert.Equal("System.Reflection (System.Runtime)", PluginReferences.Problem("System.Runtime", "System.Reflection", "Assembly"));
        Assert.Null(PluginReferences.Problem("System.Runtime", "System.Reflection", "AssemblyVersionAttribute"));
        Assert.Null(PluginReferences.Problem("System.Runtime", "System.Text", "StringBuilder"));
        Assert.Null(PluginReferences.Problem("System.Collections", "System.Collections.Generic", "Stack`1"));
    }

    private sealed class Fake(string name, int version, params string[] writers) : IPlugin
    {
        public string Name => name;
        public int InterfaceVersion => version;
        public IReadOnlyList<IFileWriter> Writers { get; } = [.. writers.Select(w => new FakeWriter(w))];
        public IReadOnlyList<IRomRoutine> Routines { get; init; } = [];
        public IReadOnlyList<IDeviceModel> Devices { get; init; } = [];
        public IReadOnlyList<IBankModel> BankModels { get; init; } = [];
    }

    private sealed class FakeDevices(string name) : IDeviceModel
    {
        public string Name => name;
        public bool BrkRunsIrqHandler => false;
        public IDevices Start(DeviceStart start) => throw new NotSupportedException();
    }

    private sealed class FakeBanks(string name) : IBankModel
    {
        public string Name => name;
        public IBankRegister Start(BankStart start) => throw new NotSupportedException();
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
        // Device and bank models too (guide 15.11: the prefix is for all four kinds).
        Assert.Null(PluginLoader.Problem(new Fake("sample", PluginInterface.Version) { Devices = [new FakeDevices("sample.vic")], BankModels = [new FakeBanks("sample.latch")] }, builtIn: false, "sample.dll"));
        Assert.Equal("The plug-in 'sample' (sample.dll) names a device model 'vic', and a package's plug-in starts each name with its own and a dot ('sample.vic').",
            PluginLoader.Problem(new Fake("sample", PluginInterface.Version) { Devices = [new FakeDevices("vic")] }, builtIn: false, "sample.dll"));
        Assert.Equal("The plug-in 'sample' (sample.dll) names a bank model 'latch', and a package's plug-in starts each name with its own and a dot ('sample.latch').",
            PluginLoader.Problem(new Fake("sample", PluginInterface.Version) { BankModels = [new FakeBanks("latch")] }, builtIn: false, "sample.dll"));
    }
}
