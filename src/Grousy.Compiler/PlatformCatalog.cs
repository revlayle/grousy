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

    private static readonly Lazy<PlatformCatalog> _builtIn = new(() => From(BuiltInFolder));

    /// <summary>The built-in packages' folder: <c>platforms/</c> next to the compiler.</summary>
    public static string BuiltInFolder => Path.Combine(AppContext.BaseDirectory, "platforms");

    /// <summary>
    /// The user's folder (spec 13): <c>GROUSY_HOME</c>, or <c>Grousy</c> in .NET's local application data (<c>grousy</c> on Linux,
    /// where the folders are lowercase). Installed packages are in its <c>platforms/</c>.
    /// </summary>
    public static string UserFolder => Environment.GetEnvironmentVariable("GROUSY_HOME") is { Length: > 0 } home ? home
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), OperatingSystem.IsLinux() ? "grousy" : "Grousy");

    /// <summary>The installed packages' folder: <c>platforms/</c> in <see cref="UserFolder"/>.</summary>
    public static string InstalledFolder => Path.Combine(UserFolder, "platforms");

    /// <summary>
    /// The built-in platforms, then the installed ones by name (spec 13): what the CLI and the language server offer. An
    /// installed package with a built-in name is skipped, since install never makes one.
    /// </summary>
    /// <exception cref="CompileError">A package's description has errors: every error in its file.</exception>
    /// <param name="userFolder">The user's folder; <see cref="UserFolder"/> if null.</param>
    public static PlatformCatalog Installed(string? userFolder = null)
    {
        var builtIn = BuiltIn.All;
        var installed = Packages(Path.Combine(userFolder ?? UserFolder, "platforms"), PackageSource.Installed).Where(p => builtIn.All(b => b.Name != p.Name));
        return new([.. builtIn, .. installed]);
    }

    /// <summary>The installed platforms for the language server, which must start even when an installed package is broken: then the built-in ones.</summary>
    /// <param name="userFolder">The user's folder; <see cref="UserFolder"/> if null.</param>
    public static PlatformCatalog ForServer(string? userFolder = null)
    {
        try { return Installed(userFolder); }
        catch (Syntax.CompileError) { return BuiltIn; }
    }

    /// <summary>
    /// What the installed packages' folder holds, for the language server to see when it changes (spec 13: "the server
    /// reads it at start and when the folders change"): each package folder's name, and its <c>platform.json</c>'s time
    /// and size. Equal stamps: <see cref="Installed"/> would read the same platforms.
    /// </summary>
    /// <param name="userFolder">The user's folder; <see cref="UserFolder"/> if null.</param>
    public static string InstalledStamp(string? userFolder = null)
    {
        string root = Path.Combine(userFolder ?? UserFolder, "platforms");
        if (!Directory.Exists(root)) return "";
        var files = Directory.GetDirectories(root).Order(StringComparer.Ordinal)
            .Select(d => new FileInfo(Path.Combine(d, Projects.PlatformFile.FileName))).Where(f => f.Exists);
        return string.Join("\n", files.Select(f => $"{f.FullName} {f.LastWriteTimeUtc.Ticks} {f.Length}"));
    }

    /// <summary>
    /// The platforms whose packages are the folders in <paramref name="root"/> that hold a <c>platform.json</c>: first those
    /// that <c>order.json</c> there lists, in its order, then the others by name.
    /// </summary>
    /// <exception cref="CompileError">A package's description has errors: every error in its file.</exception>
    public static PlatformCatalog From(string root) => new(Packages(root, PackageSource.BuiltIn));

    private static List<Platform> Packages(string root, PackageSource source)
    {
        var folders = Directory.Exists(root)
            ? Directory.GetDirectories(root).Where(d => File.Exists(Path.Combine(d, Projects.PlatformFile.FileName))).Order(StringComparer.Ordinal).ToList()
            : [];
        string orderFile = Path.Combine(root, "order.json");
        var order = File.Exists(orderFile) ? Projects.JsonTree.Read(File.ReadAllText(orderFile), orderFile).Items.Select(i => i.Text).ToList() : [];
        int Rank(string folder) => order.IndexOf(Path.GetFileName(folder)) is var i and >= 0 ? i : order.Count;
        return [.. folders.OrderBy(Rank).Select(f => Projects.PlatformFile.Read(f, source))];
    }

    /// <summary>
    /// These platforms with a project's own packages (spec 12.4, <c>platforms</c>): each replaces an installed package of
    /// its name, or comes after the others. One with a built-in platform's name is an error.
    /// </summary>
    internal PlatformCatalog WithProject(IReadOnlyList<Platform> packages)
    {
        var all = All.ToList();
        foreach (var p in packages)
        {
            int i = all.FindIndex(q => q.Name == p.Name);
            if (i < 0) all.Add(p);
            else all[i] = p;
        }
        return new(all);
    }

    /// <summary>
    /// Where <c>import</c> looks for <paramref name="platform"/>'s modules, before the standard library: its package's folder,
    /// then the folders of the packages it extends (decision 2026-12-15, "<c>extends</c> inherits the library only"), as far as
    /// they are in this catalog.
    /// </summary>
    public IReadOnlyList<string> LibraryFolders(Platform platform)
    {
        var folders = new List<string> { platform.Folder };
        for (var p = platform; p.Extends is { } parent && ByName(parent) is { } next && !folders.Contains(next.Folder); p = next)
            folders.Add(next.Folder);
        return folders;
    }

    /// <summary>The error for a package whose <c>extends</c> leads back to it (<see cref="BrokenParent"/>).</summary>
    internal static Syntax.Message ExtendsItself(Platform package) =>
        new($"The package {package.Name} extends '{package.Extends}', which leads back to {package.Name} through the packages it extends.", "Remove \"extends\" from one of them", "E0908");

    /// <summary>
    /// The first package whose <c>extends</c> names a package this catalog lacks (<c>Cycle</c> false), or leads back to a
    /// package already on the way (<c>Cycle</c> true); null when every parent is there.
    /// </summary>
    internal (Platform Package, bool Cycle)? BrokenParent()
    {
        foreach (var platform in All.Where(p => p.Extends is not null))
        {
            if (ByName(platform.Extends!) is null) return (platform, false);
            var seen = new HashSet<string> { platform.Name };
            for (var p = platform; p.Extends is { } parent && ByName(parent) is { } next; p = next)
                if (!seen.Add(next.Name)) return (platform, true);
        }
        return null;
    }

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
