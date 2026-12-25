namespace Grousy.Compiler;

/// <summary>
/// The platforms a build can name (spec 12.2, 13 "Platform packages"), each a package folder, and the layout of their
/// folders: which folder holds a platform's library, and which folder of a program is a platform folder (spec 2.2).
/// Made once where the target's name arrives (the CLI, the language server, a test) and passed on (architecture
/// review findings 6 and 7).
/// </summary>
public sealed class PlatformCatalog
{
    private PlatformCatalog(IReadOnlyList<Platform> all, IReadOnlyList<BrokenPackage>? broken = null) => (All, Broken) = (all, broken ?? []);

    /// <summary>The platforms, in the order the help and messages list them.</summary>
    public IReadOnlyList<Platform> All { get; }

    /// <summary>The installed packages whose description has errors, by folder name: no platform, and an error only for a build that needs one (<see cref="ErrorOf"/>).</summary>
    public IReadOnlyList<BrokenPackage> Broken { get; }

    /// <summary>
    /// Why the platform <paramref name="name"/> cannot be used: the errors of its installed package, or of one it extends; null when
    /// they read, or when there is no such platform. Or a package missing on the way (<see cref="ParentError"/>), or the parameters
    /// it sets that no package it extends has, or what its <c>startupUses</c> names that is not there.
    /// </summary>
    /// <param name="inProject">A project names the platform, so a parent may be one of its packages.</param>
    public Syntax.CompileError? ErrorOf(string name, bool inProject = false)
    {
        var seen = new HashSet<string>();
        for (string? n = name; n is not null && seen.Add(n); n = ByName(n)?.Extends)
            if (ByName(n) is null && Broken.FirstOrDefault(b => b.Name == n) is { } broken) return broken.Error;
        return ByName(name) is { } platform ? ParentError(platform, inProject) ?? OutsideError(platform) : null;
    }

    /// <summary>
    /// The errors in what <paramref name="platform"/>'s <c>platform.json</c> says of other files, at their places in it: the parameters
    /// that its variants and board options set of its parents' modules (decision 2026-12-20, question 248 (g); E0898, E0899 and E0946),
    /// then its <c>startupUses</c> (E0992 to E0994). Null for none, and when a parent is not there, which is another error (<see cref="ParentError"/>).
    /// </summary>
    internal Syntax.CompileError? OutsideError(Platform platform)
    {
        if (LibraryPackages(platform) is not [.., { Extends: null }] packages) return null;
        try
        {
            Projects.PlatformFile.CheckParentParameters(platform, packages);
            Projects.PlatformFile.CheckStartupUses(platform, [.. packages.Select(p => p.Folder), GrousyCompiler.DefaultLibraryDirectory]);
        }
        catch (Syntax.CompileError e) { return e; }
        return null;
    }

    /// <summary>The platform named <paramref name="name"/>, or null.</summary>
    public Platform? ByName(string name) => All.FirstOrDefault(p => p.Name == name);

    /// <summary>The target of a program that names none, with no <c>--target</c> and no build: the C64 (spec 12).</summary>
    public Platform Default => ByName("c64") ?? All[0];

    /// <summary>The platforms' names, for messages: "c64, atari, apple2 or nes".</summary>
    public string Names => Or(All.Select(p => p.Name));

    /// <summary>"--target c64, --target atari, --target apple2 or --target nes", for messages that name the choices.</summary>
    public string Choices => Or(All.Select(p => "--target " + p.Name));

    internal static string Or(IEnumerable<string> items)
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
    /// installed package with a built-in name is skipped, since install never makes one. One whose description has errors is
    /// in <see cref="Broken"/>, so that it stops only the builds that need it.
    /// </summary>
    /// <param name="userFolder">The user's folder; <see cref="UserFolder"/> if null.</param>
    public static PlatformCatalog Installed(string? userFolder = null)
    {
        var builtIn = BuiltIn.All;
        var broken = new List<BrokenPackage>();
        var installed = Packages(Path.Combine(userFolder ?? UserFolder, "platforms"), PackageSource.Installed, broken).Where(p => builtIn.All(b => b.Name != p.Name));
        return new([.. builtIn, .. installed], [.. broken.Where(p => builtIn.All(b => b.Name != p.Name))]);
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

    /// <param name="broken">Gets each package whose description has errors, which are thrown when it is null.</param>
    private static List<Platform> Packages(string root, PackageSource source, List<BrokenPackage>? broken = null)
    {
        var folders = Directory.Exists(root)
            ? Directory.GetDirectories(root).Where(d => File.Exists(Path.Combine(d, Projects.PlatformFile.FileName))).Order(StringComparer.Ordinal).ToList()
            : [];
        string orderFile = Path.Combine(root, "order.json");
        var order = source == PackageSource.BuiltIn && File.Exists(orderFile) ? Projects.JsonTree.Read(File.ReadAllText(orderFile), orderFile, "a list of the platforms' names").Items.Select(i => i.Text).ToList() : [];
        int Rank(string folder) => order.IndexOf(Path.GetFileName(folder)) is var i and >= 0 ? i : order.Count;
        var platforms = new List<Platform>();
        foreach (var folder in folders.OrderBy(Rank))
        {
            try { platforms.Add(Projects.PlatformFile.Read(folder, source)); }
            catch (Syntax.CompileError e) when (broken is not null) { broken.Add(new(Path.GetFileName(folder), folder, e)); }
        }
        return platforms;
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
        return new(all, [.. Broken.Where(b => packages.All(p => p.Name != b.Name))]);
    }

    /// <summary>
    /// Where <c>import</c> looks for <paramref name="platform"/>'s modules, before the standard library: its package's folder,
    /// then the folders of the packages it extends (decision 2026-12-15, "<c>extends</c> inherits the library only"), as far as
    /// they are in this catalog.
    /// </summary>
    public IReadOnlyList<string> LibraryFolders(Platform platform) => [.. LibraryPackages(platform).Select(p => p.Folder)];

    /// <summary>The packages whose folders are <see cref="LibraryFolders"/>: <paramref name="platform"/>, then those it extends.</summary>
    private List<Platform> LibraryPackages(Platform platform)
    {
        var packages = new List<Platform> { platform };
        for (var p = platform; p.Extends is { } parent && ByName(parent) is { } next && packages.All(q => q.Folder != next.Folder); p = next)
            packages.Add(next);
        return packages;
    }

    /// <summary>
    /// What is wrong with the chain of packages that <paramref name="platform"/> extends, at the <c>extends</c> that is wrong: one
    /// names a package this catalog lacks, or leads back to a package already on the way, given at the cycle's first package in
    /// the catalog, so that each package that leads to it gives the same error. Null when every parent is there, and when one
    /// has errors in its description (<see cref="ErrorOf"/>).
    /// </summary>
    /// <param name="inProject">A project's packages are read, so a parent may be one of them too.</param>
    internal Syntax.CompileError? ParentError(Platform platform, bool inProject)
    {
        var way = new List<Platform> { platform };
        while (way[^1].Extends is { } parent)
        {
            var child = way[^1];
            if (ByName(parent) is not { } next)
                return Broken.Any(b => b.Name == parent) ? null : new(child.ExtendsAt, inProject
                    ? new($"The package {child.Name} extends '{parent}', which is neither installed nor one of the project's packages.", $"Install {parent}, or add its folder to \"platforms\"", "E0910")
                    : new($"The package {child.Name} extends '{parent}', which is not installed.", $"Install {parent} first, then {platform.Name}", "E0907"));
            if (way.FindIndex(p => p.Name == next.Name) is var i and >= 0)
            {
                var first = All.First(p => way.Skip(i).Any(q => q.Name == p.Name));
                return new(first.ExtendsAt, new($"The package {first.Name} extends '{first.Extends}', which leads back to {first.Name} through the packages it extends.", "Remove \"extends\" from one of them", "E0908"));
            }
            way.Add(next);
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

/// <summary>An installed package whose <c>platform.json</c> has errors.</summary>
/// <param name="Name">Its folder's name, which install makes the platform's.</param>
/// <param name="Error">Every error in the file.</param>
public sealed record BrokenPackage(string Name, string Folder, Syntax.CompileError Error);
