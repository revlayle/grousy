namespace Grousy.Compiler;

/// <summary>
/// The platforms a build can name (spec 12.2, 13 "Platform packages"), each a package folder, and the layout of their
/// folders: which folder holds a platform's library, and which folder of a program is a platform folder (spec 2.2).
/// Made once where the target's name arrives (the CLI, the language server, a test) and passed on (architecture
/// review findings 6 and 7).
/// </summary>
public sealed class PlatformCatalog
{
    private PlatformCatalog(IReadOnlyList<Platform> all) => All = all;

    /// <summary>The platforms, in the order the help and messages list them.</summary>
    public IReadOnlyList<Platform> All { get; }

    /// <summary>The platform named <paramref name="name"/>, or null.</summary>
    public Platform? ByName(string name) => All.FirstOrDefault(p => p.Name == name);

    /// <summary>The target of a program that names none, with no <c>--target</c> and no build: the C64 (spec 12).</summary>
    public Platform Default => ByName("c64") ?? All[0];

    /// <summary>The platforms' names, for messages: "c64, atari, apple2 or nes".</summary>
    public string Names => Or(All.Select(p => p.Name));

    /// <summary>"--target c64, --target atari, --target apple2 or --target nes", for messages that name the choices.</summary>
    public string Choices => Or(All.Select(p => "--target " + p.Name));

    private static string Or(IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count == 1 ? list[0] : string.Join(", ", list.Take(list.Count - 1)) + " or " + list[^1];
    }

    /// <summary>The platforms that ship with the compiler: the packages in <c>platforms/</c> next to it (spec 13).</summary>
    public static PlatformCatalog BuiltIn => _builtIn.Value;

    private static readonly Lazy<PlatformCatalog> _builtIn = new(() => From(Path.Combine(AppContext.BaseDirectory, "platforms")));

    /// <summary>The platforms whose packages are the folders in <paramref name="root"/>, each named after its platform.</summary>
    public static PlatformCatalog From(string root) =>
        new([.. Platform.Descriptions.Select(p => p with { Folder = Path.GetFullPath(Path.Combine(root, p.Name)) })]);

    /// <summary>The platform a program's folder is named after (a platform folder, spec 2.2), or null.</summary>
    public Platform? OfProgramFolder(string folder) =>
        ByName(Path.GetFileName(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));

    /// <summary>The platform whose package folder <paramref name="folder"/> is, or null.</summary>
    public Platform? OfPackageFolder(string folder)
    {
        var dir = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return All.FirstOrDefault(p => string.Equals(p.Folder.TrimEnd(Path.DirectorySeparatorChar), dir, StringComparison.OrdinalIgnoreCase));
    }
}
