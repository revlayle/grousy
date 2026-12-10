using System.Text.RegularExpressions;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Server;

/// <summary>A file open in the editor: the text it has there, which the checks use in place of the file on disk.</summary>
public sealed class Document(string uri, string path, string text, long opened)
{
    public string Uri { get; } = uri;
    public string Path { get; } = path;
    public string Text { get; set; } = text;
    /// <summary>When it was opened, to find the main file opened most recently (spec 13).</summary>
    public long Opened { get; } = opened;
}

/// <summary>
/// One check of a program (spec 13, M28b): its main file, the target, and what the lexer, parser and checker
/// found. <see cref="Synthetic"/> when a module that no main file imports is checked alone, through a main file
/// the server makes up, which imports it and is never shown.
/// </summary>
public sealed class ProgramCheck(string main, bool synthetic, Platform platform, CheckResult result)
{
    public string Main { get; } = main;
    public bool Synthetic { get; } = synthetic;
    public Platform Platform { get; } = platform;
    public CheckResult Result { get; } = result;

    /// <summary>The file at <paramref name="path"/> as this check read it, or null when the program does not use it.</summary>
    public Module? ModuleOf(string path) =>
        Result.Modules.FirstOrDefault(m => m.Path is not null && Workspace.SamePath(Workspace.Normalize(m.Path), path));

    /// <summary>Every file of the program, the made-up main file left out.</summary>
    public IEnumerable<string> Files => Result.Modules.Where(m => m.Path is not null && !(Synthetic && m.IsMain))
        .Select(m => Workspace.Normalize(m.Path!));
}

/// <summary>
/// The files open in the editor, which program each belongs to and its target, and the checks of those programs
/// (spec 13: "Which program a file belongs to", "Which target"). The main files that can import a module are found
/// beside it (and above a platform folder), as imports are, so the server needs no list of the workspace's folders.
/// </summary>
public sealed class Workspace(string libraryDirectory)
{
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private static readonly Regex MainLine = new(@"^\s*(fn\s+main\s*\(|export\b)", RegexOptions.Multiline);

    private readonly Dictionary<string, Document> _open = new(PathComparer);
    private readonly Dictionary<string, (ProgramCheck Latest, ProgramCheck? LastOk)> _checks = new(PathComparer);
    private readonly Dictionary<string, string> _chosen = new(PathComparer);
    private long _opened;

    /// <summary>The editor's setting <c>grousy.target</c>, or null.</summary>
    public string? SettingTarget { get; set; }

    public static string Normalize(string path) => System.IO.Path.GetFullPath(path);
    public static bool SamePath(string a, string b) => PathComparer.Equals(a, b);

    public IEnumerable<Document> OpenDocuments => _open.Values;
    public Document? Open(string path) => _open.GetValueOrDefault(path);

    public Document OpenDocument(string uri, string path, string text) => _open[path] = new Document(uri, path, text, ++_opened);
    public void Close(string path) => _open.Remove(path);

    /// <summary>The status-bar menu's choice for the program whose main file is <paramref name="main"/>; null goes back to the default.</summary>
    public void Choose(string main, string? target)
    {
        if (target is null) _chosen.Remove(main);
        else _chosen[main] = target;
    }

    /// <summary>A file's text: the editor's, else the file on disk, else null.</summary>
    public string? TextOf(string path)
    {
        if (_open.TryGetValue(path, out var d)) return d.Text;
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch (IOException) { return null; }
    }

    public bool IsMain(string path) => TextOf(path) is { } text && MainLine.IsMatch(text);

    /// <summary>The platform a folder is named after (a platform folder, spec 2.2), or null.</summary>
    public static Platform? PlatformOfFolder(string folder) => Platform.ByName(System.IO.Path.GetFileName(folder.TrimEnd('/', '\\')));

    /// <summary>
    /// The program <paramref name="path"/> belongs to (spec 13): itself when it is a main file; else a main file that
    /// imports it, the one opened most recently, or else the first found; else none, and it is checked alone.
    /// A file in a platform folder is checked for that platform; any other for <see cref="TargetOf"/>.
    /// </summary>
    public (string Main, Platform Platform, bool Synthetic) ProgramOf(string path)
    {
        string dir = System.IO.Path.GetDirectoryName(path)!;
        var folder = PlatformOfFolder(dir);
        if (IsMain(path)) return (path, folder ?? TargetOf(path), false);
        var candidates = MainsNear(dir, folder is not null).Where(m => !SamePath(m, path)).ToList();
        var owners = candidates.Select(m => (Main: m, Platform: folder ?? TargetOf(m)))
            .Where(c => (Known(c.Main, c.Platform) ?? Check(c.Main, c.Platform)).ModuleOf(path) is not null).ToList();
        if (owners.Count > 0)
        {
            var (main, platform) = owners.OrderByDescending(o => Open(o.Main)?.Opened ?? 0).First();
            return (main, platform, false);
        }
        return (path, folder ?? TargetOf(path), true);
    }

    /// <summary>
    /// The target of a program outside a platform folder: the status-bar menu's choice, which starts at the main file's
    /// <c>default target</c>; with no such line, the setting <c>grousy.target</c>; otherwise the C64 (spec 13).
    /// </summary>
    public Platform TargetOf(string main)
    {
        if (_chosen.TryGetValue(main, out var chosen) && Platform.ByName(chosen) is { } c) return c;
        if (TextOf(main) is { } text && GrousyCompiler.DefaultTargetName(text) is { } name && Platform.ByName(name) is { } d) return d;
        return SettingTarget is not null && Platform.ByName(SettingTarget) is { } s ? s : Platform.C64;
    }

    /// <summary>The latest check of the program, and the latest one that found no error.</summary>
    public (ProgramCheck Latest, ProgramCheck? LastOk)? Checks(string main, Platform platform) =>
        _checks.TryGetValue(Key(main, platform), out var c) ? c : null;

    /// <summary>Checks a program now: lexer, parser and checker, never the build (spec 13).</summary>
    public ProgramCheck Check(string main, Platform platform, bool synthetic = false)
    {
        string dir = System.IO.Path.GetDirectoryName(main)!;
        string source, sourcePath;
        if (synthetic)
        {
            // A main file made up to import the module alone, with its parameters' defaults.
            sourcePath = System.IO.Path.Combine(dir, "grousy-check-" + Guid.NewGuid().ToString("N") + ".grousy");
            source = $"import {System.IO.Path.GetFileNameWithoutExtension(main)}\nfn main() {{ }}\n";
        }
        else
        {
            sourcePath = main;
            source = TextOf(main) ?? "";
        }
        var result = GrousyCompiler.Check(source, platform, sourcePath, LibraryFor(main), openFile: p => Open(Normalize(p))?.Text);
        var check = new ProgramCheck(synthetic ? main : sourcePath, synthetic, platform, result);
        string key = Key(main, platform);
        var last = _checks.TryGetValue(key, out var before) ? before.LastOk : null;
        _checks[key] = (check, result.Ok ? check : last);
        return check;
    }

    private ProgramCheck? Known(string main, Platform platform) => Checks(main, platform)?.Latest;

    private static string Key(string main, Platform platform) => main + "|" + platform.Name;

    /// <summary>
    /// The library a file is checked with: the compiler's, or the folder the file is in when that is a library
    /// folder being edited (<c>lib/</c>, or a platform folder inside one), so that its modules are the ones open.
    /// </summary>
    private string LibraryFor(string path)
    {
        string dir = System.IO.Path.GetDirectoryName(path)!;
        if (PlatformOfFolder(dir) is not null) dir = System.IO.Path.GetDirectoryName(dir)!;
        return System.IO.Path.GetFileName(dir) == "lib" ? dir : libraryDirectory;
    }

    /// <summary>
    /// Main files that could import a module in <paramref name="dir"/>: those beside it, and, for a platform folder,
    /// those in the folder above (spec 2.2: a module is found beside the file that imports it, or in its platform's folder).
    /// </summary>
    private IEnumerable<string> MainsNear(string dir, bool platformFolder)
    {
        var dirs = platformFolder ? new[] { dir, System.IO.Path.GetDirectoryName(dir)! } : [dir];
        return dirs.Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.grousy").Select(Normalize))
            .Concat(_open.Keys.Where(p => dirs.Any(d => SamePath(System.IO.Path.GetDirectoryName(p)!, d))))
            .Distinct(PathComparer).Order(PathComparer).Where(IsMain).ToList();
    }
}
