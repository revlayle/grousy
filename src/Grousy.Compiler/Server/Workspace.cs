using System.Text.RegularExpressions;
using Grousy.Compiler.Projects;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Server;

/// <summary>A file open in the editor: the text it has there, which the checks use in place of the file on disk.</summary>
internal sealed class Document(string uri, string path, string text, long opened)
{
    public string Uri { get; } = uri;
    public string Path { get; } = path;
    public string Text { get; set; } = text;
    /// <summary>When it was opened, to find the main file opened most recently (spec 13).</summary>
    public long Opened { get; } = opened;
}

/// <summary>
/// A program as the server checks it (spec 13): its main file, the target, and the project's build that gives them
/// and the map, or null for a program with no build. <see cref="Synthetic"/> when a module that no main file imports
/// is checked alone, through a main file the server makes up, which imports it and is never shown.
/// </summary>
internal sealed record ProgramRef(string Main, Platform Platform, bool Synthetic, ProjectBuild? Build)
{
    /// <summary>What tells programs apart: the main file, the target and the build.</summary>
    public string Key => Main + "|" + Platform.Name + "|" + Build?.Name;
}

/// <summary>A placement name of a build's map (spec 13): its kind, its range, and where the project file gives it.</summary>
internal sealed record Placement(string Name, string Kind, string Range, SourcePos Pos);

/// <summary>One check of a program (spec 13, M28b): the program and what the lexer, parser and checker found.</summary>
internal sealed class ProgramCheck(ProgramRef program, string main, CheckResult result)
{
    public string Main { get; } = main;
    public ProgramRef Program { get; } = program;
    public bool Synthetic => Program.Synthetic;
    public Platform Platform => Program.Platform;
    public CheckResult Result { get; } = result;

    /// <summary>The file at <paramref name="path"/> as this check read it, or null when the program does not use it.</summary>
    public Module? ModuleOf(string path) =>
        Result.Modules.FirstOrDefault(m => m.Path is not null && Workspace.SamePath(Workspace.Normalize(m.Path), path));

    /// <summary>Every file of the program, the made-up main file left out.</summary>
    public IEnumerable<string> Files => Result.Modules.Where(m => m.Path is not null && !(Synthetic && m.IsMain))
        .Select(m => Workspace.Normalize(m.Path!));

    /// <summary>
    /// The region, overlay, bank and chr names of the build's map, with their ranges: as the checks computed them
    /// when they found no error, else as the project file writes them.
    /// </summary>
    public IReadOnlyList<Placement> Placements()
    {
        if (Program.Build?.Memory is not { } map) return [];
        var layout = Result.Program?.Layout;
        return map.Lines.Where(l => l.Name is not null).Select(l =>
        {
            var areas = l.Kind switch
            {
                MemoryKind.Region => layout?.Regions,
                MemoryKind.Overlay => layout?.Overlays,
                MemoryKind.Bank => layout?.Banks,
                _ => layout?.Chr,
            };
            string range = areas is not null && areas.TryGetValue(l.Name!, out var r) ? $"${r.First:X4}–${r.Last:X4}" : l.Range?.Text ?? "";
            return new Placement(l.Name!, l.Kind.Word(), range, l.Pos);
        }).ToList();
    }
}

/// <summary>
/// The files open in the editor, which program each belongs to and its target, and the checks of those programs
/// (spec 13: "Which program a file belongs to", "Which target"). The main files that can import a module are found
/// beside it (and above a platform folder), as imports are, and through the builds of the nearest project file, so
/// the server needs no list of the workspace's folders.
/// </summary>
internal sealed class Workspace(string libraryDirectory, PlatformCatalog platforms)
{
    private PlatformCatalog _platforms = platforms;

    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private static readonly Regex MainLine = new(@"^\s*(fn\s+main\s*\(|export\b)", RegexOptions.Multiline);

    private readonly Dictionary<string, Document> _open = new(PathComparer);
    private readonly Dictionary<string, (ProgramCheck Latest, ProgramCheck? LastOk)> _checks = new(PathComparer);
    private readonly Dictionary<string, string> _chosen = new(PathComparer);
    /// <summary>For each project file, the build the status-bar menu chose.</summary>
    private readonly Dictionary<string, string> _chosenBuild = new(PathComparer);
    /// <summary>Each project file read, and what reading it found: the project, or its errors.</summary>
    private readonly Dictionary<string, (Project? Project, IReadOnlyList<CompileError> Errors)> _projects = new(PathComparer);
    private long _opened;

    /// <summary>The editor's setting <c>grousy.target</c>, or null.</summary>
    public string? SettingTarget { get; set; }

    /// <summary>Called each time a project file is read: its path and its errors (none when it reads).</summary>
    public Action<string, IReadOnlyList<CompileError>>? ProjectRead { get; set; }

    public static string Normalize(string path) => System.IO.Path.GetFullPath(path);
    public static bool SamePath(string a, string b) => PathComparer.Equals(a, b);

    public IEnumerable<Document> OpenDocuments => _open.Values;
    public Document? Open(string path) => _open.GetValueOrDefault(path);

    public Document OpenDocument(string uri, string path, string text) => _open[path] = new Document(uri, path, text, ++_opened);
    public void Close(string path) => _open.Remove(path);

    /// <summary>The status-bar menu's target for the program with no build whose main file is <paramref name="main"/>; null goes back to the default.</summary>
    public void Choose(string main, string? target)
    {
        if (target is null) _chosen.Remove(main);
        else _chosen[main] = target;
    }

    /// <summary>The status-bar menu's build for the files of the project nearest <paramref name="path"/>; null goes back to the default.</summary>
    public void ChooseBuild(string path, string? build)
    {
        if (ProjectNear(path) is not { } project) return;
        if (build is null) _chosenBuild.Remove(project.Path);
        else _chosenBuild[project.Path] = build;
    }

    /// <summary>A file's text: the editor's, else the file on disk, else null.</summary>
    public string? TextOf(string path)
    {
        if (_open.TryGetValue(path, out var d)) return d.Text;
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch (IOException) { return null; }
    }

    public bool IsMain(string path) => TextOf(path) is { } text && MainLine.IsMatch(text);

    /// <summary>
    /// The platform of a folder: a platform package's, read from its <c>platform.json</c>, so that a package being edited is
    /// checked against its own files; else the platform the folder is named after (a platform folder, spec 2.2); else null.
    /// </summary>
    public Platform? PlatformOfFolder(string folder) => PackageAt(folder) ?? _platforms.OfProgramFolder(folder);

    /// <summary>The package whose folder <paramref name="folder"/> is, read as a project's own; null when it is none or its description has errors.</summary>
    private static Platform? PackageAt(string folder)
    {
        if (!File.Exists(System.IO.Path.Combine(folder, PlatformFile.FileName))) return null;
        try { return PlatformFile.Read(folder, PackageSource.Project); }
        catch (Exception e) when (e is CompileError or IOException) { return null; }
    }

    // ---------- Project files ----------

    /// <summary>
    /// The project file nearest <paramref name="path"/> (spec 12.4), read once until <see cref="ForgetProjects"/>; null
    /// when there is none or it has errors, which <see cref="ProjectRead"/> receives.
    /// </summary>
    public Project? ProjectNear(string path)
    {
        if (Project.Find(path) is not { } file) return null;
        file = Normalize(file);
        if (!_projects.TryGetValue(file, out var read))
        {
            try { read = (Project.Read(file, _platforms), []); }
            catch (CompileError e) { read = (null, e.All); }
            catch (IOException) { read = (null, []); }
            _projects[file] = read;
            ProjectRead?.Invoke(file, read.Errors);
        }
        return read.Project;
    }

    /// <summary>A project file changed: each project is read again when next needed, and the checks made with a build are dropped.</summary>
    public void ForgetProjects()
    {
        _projects.Clear();
        foreach (string key in _checks.Where(c => c.Value.Latest.Program.Build is not null).Select(c => c.Key).ToList()) _checks.Remove(key);
    }

    /// <summary>
    /// The installed platforms changed (spec 13): the projects, which name them, are read again when next needed, and
    /// every check is dropped.
    /// </summary>
    public void UsePlatforms(PlatformCatalog platforms)
    {
        _platforms = platforms;
        _projects.Clear();
        _checks.Clear();
    }

    /// <summary>A source file was opened or saved: the projects that had errors are read again when next needed, since a main file they named may exist now.</summary>
    public void ForgetProjectsWithErrors()
    {
        foreach (string file in _projects.Where(p => p.Value.Project is null).Select(p => p.Key).ToList()) _projects.Remove(file);
    }

    /// <summary>
    /// The builds of the nearest project whose main file is <paramref name="path"/> or imports it, for the platform
    /// folder's target when the file is in one (spec 13), in the order the status bar tries them: the menu's choice,
    /// the project's default, then the file's order. <paramref name="first"/> stops at the first.
    /// </summary>
    public List<ProgramRef> BuildsOf(string path, bool first = false)
    {
        var found = new List<ProgramRef>();
        if (ProjectNear(path) is not { } project) return found;
        var folder = PlatformOfFolder(System.IO.Path.GetDirectoryName(path)!);
        bool isMain = IsMain(path);
        string? chosen = _chosenBuild.GetValueOrDefault(project.Path);
        foreach (var build in project.Builds.OrderBy(b => b.Name == chosen ? 0 : b == project.Default ? 1 : 2))
        {
            if (folder is not null && build.Platform.Name != folder.Name) continue;
            var program = new ProgramRef(Normalize(build.Main), build.Platform, false, build);
            bool uses = SamePath(program.Main, path) || !isMain && (Known(program) ?? Check(program)).ModuleOf(path) is not null;
            if (!uses) continue;
            found.Add(program);
            if (first) break;
        }
        return found;
    }

    /// <summary>
    /// The declarations of the top-level <paramref name="name"/> in the module at <paramref name="file"/> and in the
    /// modules that platform folders put in its place (spec 2.2, 13): in each platform folder beside the shared module,
    /// then the shared one. The platforms are those of the builds of the project nearest <paramref name="near"/>, or with
    /// no project the platform folders present; the file's own is always one. Each file is only parsed, so the list
    /// does not depend on a target. A version without the name is left out.
    /// </summary>
    public List<(string File, Platform? Platform, System.Text.Json.Nodes.JsonObject Range)> Versions(string file, string name, string near)
    {
        string dir = System.IO.Path.GetDirectoryName(file)!;
        var own = PlatformOfFolder(dir);
        string shared = own is null ? dir : System.IO.Path.GetDirectoryName(dir)!;
        string fileName = System.IO.Path.GetFileName(file);
        var named = ProjectNear(near) is { } project
            ? project.Builds.Select(b => b.Platform.Name).ToHashSet()
            : _platforms.All.Where(p => Directory.Exists(System.IO.Path.Combine(shared, p.Name))).Select(p => p.Name).ToHashSet();
        if (own is not null) named.Add(own.Name);
        var candidates = _platforms.All.Where(p => named.Contains(p.Name))
            .Select(p => (Path: System.IO.Path.Combine(shared, p.Name, fileName), Platform: (Platform?)p))
            .Append((System.IO.Path.Combine(shared, fileName), null));
        var found = new List<(string, Platform?, System.Text.Json.Nodes.JsonObject)>();
        foreach (var (path, platform) in candidates)
        {
            if (TextOf(path) is not { } text) continue;
            var symbol = Outline.Of(text, path).FirstOrDefault(s => (string?)s!["name"] == name);
            if (symbol is not null) found.Add((path, platform, symbol["selectionRange"]!.AsObject()));
        }
        return found;
    }

    // ---------- Programs and their checks ----------

    /// <summary>
    /// The program <paramref name="path"/> belongs to (spec 13): the first of <see cref="BuildsOf"/>; else itself when it
    /// is a main file; else a main file that imports it, the one opened most recently, or else the first found; else
    /// none, and it is checked alone. A file in a platform folder is checked for that platform; any other for
    /// <see cref="TargetOf"/>. For a file in a platform folder, the main files in that folder (the platform's program,
    /// spec 2.2) come before those in the folder above. Candidates are checked in that order, and the first that
    /// imports the file is its program.
    /// </summary>
    public ProgramRef ProgramOf(string path)
    {
        if (BuildsOf(path, first: true) is [var build]) return build;
        string dir = System.IO.Path.GetDirectoryName(path)!;
        var folder = PlatformOfFolder(dir);
        if (IsMain(path)) return new(path, folder ?? TargetOf(path), false, null);
        var dirs = folder is not null ? new[] { dir, System.IO.Path.GetDirectoryName(dir)! } : [dir];
        foreach (string d in dirs)
        {
            var candidates = MainsIn(d).Where(m => !SamePath(m, path))
                .OrderByDescending(m => Open(m)?.Opened ?? 0).ThenBy(m => m, PathComparer);
            foreach (string main in candidates)
            {
                var program = new ProgramRef(main, folder ?? TargetOf(main), false, null);
                if ((Known(program) ?? Check(program)).ModuleOf(path) is not null) return program;
            }
        }
        return new(path, folder ?? TargetOf(path), true, null);
    }

    /// <summary>
    /// The target of a program with no build, outside a platform folder: the status-bar menu's choice; else the setting
    /// <c>grousy.target</c>; otherwise the C64 (spec 13).
    /// </summary>
    public Platform TargetOf(string main)
    {
        if (_chosen.TryGetValue(main, out var chosen) && _platforms.ByName(chosen) is { } c) return c;
        return SettingTarget is not null && _platforms.ByName(SettingTarget) is { } s ? s : _platforms.Default;
    }

    /// <summary>The latest check of the program, and the latest one that found no error.</summary>
    public (ProgramCheck Latest, ProgramCheck? LastOk)? Checks(ProgramRef program) =>
        _checks.TryGetValue(program.Key, out var c) ? c : null;

    /// <summary>Checks a program now: lexer, parser and checker, never the build (spec 13).</summary>
    public ProgramCheck Check(ProgramRef program)
    {
        string main = program.Main;
        string dir = System.IO.Path.GetDirectoryName(main)!;
        string source, sourcePath;
        var build = program.Build;
        if (program.Synthetic)
        {
            // A main file made up to import the module alone, with its parameters' defaults; a startup or per-bank file
            // is no module, and is checked in a build for the board that names it (spec 12.2). A package's module is checked in
            // a build for its board, as install checks it.
            sourcePath = System.IO.Path.Combine(dir, "grousy-check-" + Guid.NewGuid().ToString("N") + ".grousy");
            string module = System.IO.Path.GetFileNameWithoutExtension(main);
            build = BuildFileBuild(program.Platform, main, sourcePath);
            source = build is not null ? "fn main() { }\n" : $"import {module}\nfn main() {{ }}\n";
            build ??= program.Build ?? (InPackage(program.Platform, main) ? Project.ForModule(program.Platform, module, sourcePath).First() : null);
        }
        else
        {
            sourcePath = main;
            source = TextOf(main) ?? "";
        }
        // The build's project knows its own packages, which a package of the project may extend; for a module of a package
        // that no build uses, the nearest project does when it names the package.
        var platforms = program.Build?.Platforms
            ?? (ProjectNear(main)?.Platforms is { } near && near.OfPackageFolder(dir) is not null ? near : _platforms);
        var result = GrousyCompiler.Check(source, new()
        {
            // A package read from the folder being edited takes the place of the installed one of its name.
            Platform = program.Platform, Platforms = platforms.All.Contains(program.Platform) ? platforms : platforms.WithProject([program.Platform]), Build = build, SourcePath = sourcePath, LibraryDirectory = LibraryFor(main),
            OpenFile = p => Open(Normalize(p))?.Text,
        });
        var check = new ProgramCheck(program, program.Synthetic ? main : sourcePath, result);
        var last = _checks.TryGetValue(program.Key, out var before) ? before.LastOk : null;
        _checks[program.Key] = (check, result.Ok ? check : last);
        return check;
    }

    private ProgramCheck? Known(ProgramRef program) => Checks(program)?.Latest;

    /// <summary>
    /// A build that uses <paramref name="file"/> when it is one of its package's startup or per-bank files: for the board
    /// that names it, with the first option of each group the board requires, else the platform's own; null for a module.
    /// </summary>
    private static ProjectBuild? BuildFileBuild(Platform platform, string file, string mainPath)
    {
        string name = System.IO.Path.GetFileName(file);
        if (!platform.BuildFileNames.Contains(name) || !InPackage(platform, file)) return null;
        var board = platform.Boards.FirstOrDefault(b => b.Startup == name || b.EachBankFile == name)
            ?? platform.Boards.FirstOrDefault(b => b.Startup is null);
        return Project.ForBoard(platform, board, mainPath);
    }

    /// <summary>Whether <paramref name="file"/> is in <paramref name="platform"/>'s package folder.</summary>
    private static bool InPackage(Platform platform, string file) =>
        SamePath(System.IO.Path.GetFullPath(System.IO.Path.GetDirectoryName(file)!), System.IO.Path.GetFullPath(platform.Folder).TrimEnd(System.IO.Path.DirectorySeparatorChar));

    /// <summary>
    /// The library a file is checked with: the compiler's, or the folder the file is in when that is a library
    /// folder being edited (<c>lib/</c>), so that its modules are the ones open. For a module in a package folder, a
    /// <c>lib/</c> beside the folder that holds the packages (this repository's <c>platforms/</c> and <c>lib/</c>).
    /// </summary>
    private string LibraryFor(string path)
    {
        string dir = System.IO.Path.GetDirectoryName(path)!;
        if (PackageAt(dir) is not null && System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(dir)!) is { } above
            && System.IO.Path.Combine(above, "lib") is var beside && Directory.Exists(beside))
            return beside;
        if (PlatformOfFolder(dir) is not null) dir = System.IO.Path.GetDirectoryName(dir)!;
        return System.IO.Path.GetFileName(dir) == "lib" ? dir : libraryDirectory;
    }

    /// <summary>
    /// The main files in <paramref name="dir"/>, on disk or open, that could import a module beside them or, for a
    /// platform folder below, in their platform's folder (spec 2.2).
    /// </summary>
    private IEnumerable<string> MainsIn(string dir) =>
        (Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*.grousy").Select(Normalize) : [])
            .Concat(_open.Keys.Where(p => SamePath(System.IO.Path.GetDirectoryName(p)!, dir)))
            .Distinct(PathComparer).Where(IsMain).ToList();
}
