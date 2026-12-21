using Grousy.Compiler.Syntax;
namespace Grousy.Compiler.Tests;

/// <summary>The built-in platforms (<see cref="PlatformCatalog.BuiltIn"/>), by name, for tests that name one.</summary>
public static class Targets
{
    public static PlatformCatalog Catalog => PlatformCatalog.BuiltIn;
    public static Platform C64 => Catalog.ByName("c64")!;
    public static Platform Atari => Catalog.ByName("atari")!;
    public static Platform Apple2 => Catalog.ByName("apple2")!;
    public static Platform Nes => Catalog.ByName("nes")!;
    public static IReadOnlyList<Platform> All => Catalog.All;
    public static Platform? ByName(string name) => Catalog.ByName(name);
    public static string Choices => Catalog.Choices;
    public static Platform Default => Catalog.Default;

    /// <summary>The folder of the sample package, the VIC-20's (<c>examples/packages/</c>), as building its plug-in puts it together.</summary>
    public static string SampleFolder => Path.Combine(ValidationTests.FindRepositoryFolder("examples"), "packages", "build", "vic20");

    /// <summary>The sample package's platform, the VIC-20: unexpanded and PAL, with no variant chosen.</summary>
    public static Platform Vic20 { get; } = Projects.PlatformFile.Read(SampleFolder, PackageSource.Project);

    /// <summary>
    /// The built-in platforms with their packages in <paramref name="root"/> (<c>root/c64/</c>, ...): each package's
    /// <c>platform.json</c> (and its plug-in's DLL) copied there and none of its modules, so that a test writes the platform's modules itself.
    /// </summary>
    public static PlatformCatalog In(string root)
    {
        foreach (var p in All)
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, p.Name));
            File.Copy(Path.Combine(p.Folder, Projects.PlatformFile.FileName), Path.Combine(folder.FullName, Projects.PlatformFile.FileName), overwrite: true);
            if (p.Plugin is { } plugin) File.Copy(plugin.Name, Path.Combine(folder.FullName, Path.GetFileName(plugin.Name)), overwrite: true);
            // The startup and per-bank files: the build's, not modules a test writes.
            foreach (var file in p.BuildFileNames)
            {
                File.Copy(Path.Combine(p.Folder, file), Path.Combine(folder.FullName, file), overwrite: true);
                // And the package's modules it imports (the Apple II's startup imports apple2).
                foreach (var import in Parser.Parse(File.ReadAllText(Path.Combine(p.Folder, file)), file).Imports)
                    if (Path.Combine(p.Folder, import.Name + ".grousy") is var module && File.Exists(module))
                        File.Copy(module, Path.Combine(folder.FullName, import.Name + ".grousy"), overwrite: true);
            }
        }
        File.Copy(Path.Combine(Path.GetDirectoryName(Catalog.Default.Folder)!, "order.json"), Path.Combine(root, "order.json"), overwrite: true);
        return PlatformCatalog.From(root);
    }
}
