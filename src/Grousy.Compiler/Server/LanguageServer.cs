using System.Text.Json.Nodes;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Server;

/// <summary>Positions, ranges and URIs as the Language Server Protocol writes them: lines and characters from 0.</summary>
internal static class Lsp
{
    public static JsonObject Position(SourcePos pos) => new() { ["line"] = Math.Max(0, pos.Line - 1), ["character"] = Math.Max(0, pos.Column - 1) };
    public static JsonObject Range(SourcePos start, SourcePos end) => new() { ["start"] = Position(start), ["end"] = Position(end) };
    public static string PathOf(string uri)
    {
        // VS Code writes a drive's colon as %3A (file:///c%3A/dir), which LocalPath leaves as "/c:/dir".
        string path = new Uri(uri).LocalPath;
        if (OperatingSystem.IsWindows() && path.Length >= 3 && path[0] == '/' && char.IsAsciiLetter(path[1]) && path[2] == ':')
            path = path[1..];
        return Workspace.Normalize(path);
    }
    public static string UriOf(string path) => new Uri(path).AbsoluteUri;
}

/// <summary>
/// <c>grousy lsp</c> (spec 13, M28b): errors and warnings as you type, from a check about 300 ms after the last
/// change; hover; go to definition; signature help; the document outline; completion (M28c). It runs the lexer, the parser and the
/// checker, never the build. Messages come in through <see cref="Handle"/>, one at a time; what the server sends
/// goes to <paramref name="send"/>. Checks run on a timer, or, with a check delay below 0 (tests), only in
/// <see cref="RunPendingChecks"/>.
/// </summary>
public sealed class LanguageServer
{
    /// <summary>How long after the last change a check starts (spec 13: about 300 ms).</summary>
    internal const int DefaultCheckDelay = 300;

    /// <param name="send">Takes each message the server sends.</param>
    /// <param name="libraryDirectory">The standard library's folder.</param>
    /// <param name="platforms">The platforms installed (spec 13, "Platform packages").</param>
    /// <param name="userFolder">
    /// The user's folder whose installed packages <paramref name="platforms"/> holds, read again before a check when they
    /// change (spec 13); null: the platforms stay.
    /// </param>
    internal LanguageServer(Action<JsonObject> send, string libraryDirectory, PlatformCatalog platforms, string? userFolder = null)
    {
        _send = send;
        _platforms = platforms;
        _userFolder = userFolder;
        if (userFolder is not null) _installed = PlatformCatalog.InstalledStamp(userFolder);
        _workspace = new(libraryDirectory, platforms) { ProjectRead = ProjectRead };
    }

    /// <summary>Takes each message the server sends.</summary>
    private readonly Action<JsonObject> _send;

    private static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private readonly object _gate = new();
    private readonly Workspace _workspace;
    private PlatformCatalog _platforms;
    private readonly string? _userFolder;
    /// <summary>The installed packages' folder as <see cref="_platforms"/> was read from it (<see cref="PlatformCatalog.InstalledStamp"/>).</summary>
    private string? _installed;
    private readonly HashSet<string> _pending = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    /// <summary>For each program and target, the files it last reported errors or warnings in, to clear them when they are gone.</summary>
    private readonly Dictionary<string, HashSet<string>> _reported = new(Paths);
    /// <summary>For each project file, its errors and warnings from each source: its reading, and each program's check.</summary>
    private readonly Dictionary<string, Dictionary<string, JsonArray>> _projectDiagnostics = new(Paths);
    /// <summary>For each open file, the program it was last checked through (<see cref="ProgramRef.Key"/>).</summary>
    private readonly Dictionary<string, string> _programOf = new(Paths);
    private int _checkDelay = DefaultCheckDelay;
    private Timer? _timer;

    /// <summary><c>exit</c> came: the server stops reading.</summary>
    internal bool Exited { get; private set; }

    /// <summary>
    /// Reads messages from <paramref name="input"/> until <c>exit</c> or the end of the input. With a
    /// <paramref name="userFolder"/>, a change in it checks the open files again, which reads the installed packages again.
    /// </summary>
    public static int Run(Stream input, Stream output, string libraryDirectory, PlatformCatalog platforms, string? userFolder = null)
    {
        var rpc = new JsonRpc(input, output);
        var server = new LanguageServer(rpc.Write, libraryDirectory, platforms, userFolder);
        using var watcher = userFolder is not null && Directory.Exists(userFolder)
            ? new FileSystemWatcher(userFolder) { IncludeSubdirectories = true, EnableRaisingEvents = true } : null;
        if (watcher is not null)
        {
            FileSystemEventHandler changed = (_, _) => server.CheckOpenFiles();
            watcher.Changed += changed;
            watcher.Created += changed;
            watcher.Deleted += changed;
            watcher.Renamed += (_, _) => server.CheckOpenFiles();
        }
        while (!server.Exited)
        {
            JsonObject? message;
            try { message = rpc.Read(); }
            catch (System.Text.Json.JsonException e)
            {
                // JSON-RPC's parse error, with no id since none could be read; the server reads the next message.
                rpc.Write(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = null, ["error"] = new JsonObject { ["code"] = -32700, ["message"] = e.Message } });
                continue;
            }
            if (message is null) break;
            server.Handle(message);
        }
        return 0;
    }

    internal void Handle(JsonObject message)
    {
        lock (_gate)
        {
            var id = message["id"]?.DeepClone();
            string method = (string?)message["method"] ?? "";
            var p = message["params"] as JsonObject ?? [];
            try
            {
                var result = Dispatch(method, p, out bool known);
                if (id is null) return;
                if (!known) Respond(id, error: new JsonObject { ["code"] = -32601, ["message"] = $"'{method}' is not supported." });
                else Respond(id, result);
            }
            catch (Exception e)
            {
                // A bug in the compiler: the request fails, or the notification is dropped; the server goes on.
                if (id is not null) Respond(id, error: new JsonObject { ["code"] = -32603, ["message"] = e.Message });
                else Log($"Internal error in {method} ({e.GetType().Name}): {e.Message}");
            }
        }
    }

    /// <summary>Checks every open file again, after the usual pause.</summary>
    private void CheckOpenFiles()
    {
        lock (_gate)
            foreach (var d in _workspace.OpenDocuments) Changed(d.Path);
    }

    /// <summary>
    /// Reads the installed platforms again when their folder changed (spec 13), tells the editor the new list of targets
    /// (<c>grousy/targets</c>, for the status-bar menu), and checks every open file again.
    /// </summary>
    private void ReadPlatformsIfChanged()
    {
        if (_userFolder is null) return;
        string installed = PlatformCatalog.InstalledStamp(_userFolder);
        if (installed == _installed) return;
        _installed = installed;
        _platforms = PlatformCatalog.Installed(_userFolder);
        _workspace.UsePlatforms(_platforms);
        _send(Notification("grousy/targets", new JsonObject { ["targets"] = Targets() }));
        foreach (var d in _workspace.OpenDocuments) _pending.Add(d.Path);
    }

    private JsonArray Targets() => [.. _platforms.All.Select(t => (JsonNode)t.Name)];

    /// <summary>Runs the checks that changes asked for, now.</summary>
    internal void RunPendingChecks()
    {
        lock (_gate)
        {
            ReadPlatformsIfChanged();
            var paths = _pending.ToList();
            _pending.Clear();
            var programs = new List<ProgramRef>();
            var left = new List<string>();
            foreach (string path in paths)
            {
                if (_workspace.Open(path) is null) continue;
                try
                {
                    var program = _workspace.ProgramOf(path);
                    programs.Add(program);
                    string key = program.Key;
                    if (_programOf.TryGetValue(path, out string? before) && !Paths.Equals(before, key)) left.Add(before);
                    _programOf[path] = key;
                }
                catch (Exception e) { Log($"Internal error checking {path} ({e.GetType().Name}): {e.Message}"); }
            }
            // A program or target no open file is checked through any more (another target was chosen, or another
            // main file took the file): its errors go, or they would stay until the server restarts.
            foreach (string key in left.Where(k => !_programOf.Values.Contains(k, Paths)))
                Clear(key);
            var done = new HashSet<string>();
            foreach (var program in programs)
            {
                try
                {
                    if (done.Add(program.Key)) Publish(_workspace.Check(program));
                }
                catch (Exception e) { Log($"Internal error checking {program.Main} ({e.GetType().Name}): {e.Message}"); }
            }
        }
    }

    private JsonNode? Dispatch(string method, JsonObject p, out bool known)
    {
        known = true;
        switch (method)
        {
            case "initialize": return Initialize(p);
            case "initialized" or "$/cancelRequest" or "$/setTrace": return null;
            case "shutdown": return null;
            case "exit": Exited = true; return null;
            case "textDocument/didOpen":
                var opened = _workspace.OpenDocument((string)p["textDocument"]!["uri"]!, PathOf(p), (string?)p["textDocument"]!["text"] ?? "");
                // A project that named a main file missing then may read now.
                _workspace.ForgetProjectsWithErrors();
                Changed(opened.Path);
                return null;
            case "textDocument/didChange":
                if (_workspace.Open(PathOf(p)) is { } doc && p["contentChanges"] is JsonArray { Count: > 0 } changes)
                {
                    doc.Text = (string?)changes[^1]!["text"] ?? doc.Text;
                    Changed(doc.Path);
                }
                return null;
            case "textDocument/didSave":
                _workspace.ForgetProjectsWithErrors();
                Changed(PathOf(p));
                return null;
            case "textDocument/didClose":
                _workspace.Close(PathOf(p));
                _programOf.Remove(PathOf(p));
                // A project file's errors stay shown while it is closed, as they were before it was opened.
                if (Path.GetFileName(PathOf(p)) != Projects.Project.FileName)
                    _send(Notification("textDocument/publishDiagnostics", new JsonObject { ["uri"] = (string)p["textDocument"]!["uri"]!, ["diagnostics"] = new JsonArray() }));
                return null;
            case "workspace/didChangeConfiguration":
                _workspace.SettingTarget = (string?)p["settings"]?["grousy"]?["target"];
                foreach (var d in _workspace.OpenDocuments) Changed(d.Path);
                return null;
            case "workspace/didChangeWatchedFiles":
                // A project file changed (spec 13): it is read again, and the open files are checked again.
                foreach (var change in p["changes"] as JsonArray ?? [])
                {
                    string changed = Lsp.PathOf((string)change!["uri"]!);
                    if (Path.GetFileName(changed) != Projects.Project.FileName) continue;
                    _workspace.ForgetProjects();
                    if ((int?)change["type"] == 3) ProjectRead(changed, []);   // deleted: its errors go
                }
                foreach (var d in _workspace.OpenDocuments) Changed(d.Path);
                return null;
            case "grousy/setTarget":
                // The status-bar menu (spec 13): the build of the file's project, or with none the target of the
                // program the file belongs to; null goes back to the default.
                if (p.ContainsKey("build")) _workspace.ChooseBuild(PathOf(p), (string?)p["build"]);
                else _workspace.Choose(_workspace.ProgramOf(PathOf(p)).Main, (string?)p["target"]);
                foreach (var d in _workspace.OpenDocuments) Changed(d.Path);
                return null;
            case "grousy/builds": return Builds(p);
            case "textDocument/implementation": return Implementations(p);
            case "textDocument/hover": return Hover(p);
            case "textDocument/definition": return Definition(p);
            case "textDocument/signatureHelp": return SignatureHelp(p);
            case "textDocument/completion": return Completion(p);
            case "textDocument/documentSymbol":
                string path = PathOf(p);
                return _workspace.TextOf(path) is { } text ? Outline.Of(text, path) : new JsonArray();
            default:
                known = method.StartsWith("$/", StringComparison.Ordinal);
                return null;
        }
    }

    private JsonObject Initialize(JsonObject p)
    {
        var options = p["initializationOptions"] as JsonObject;
        _workspace.SettingTarget = (string?)options?["target"];
        if (options?["checkDelay"] is JsonValue delay) _checkDelay = (int)delay;
        return new JsonObject
        {
            ["capabilities"] = new JsonObject
            {
                ["textDocumentSync"] = new JsonObject { ["openClose"] = true, ["change"] = 1, ["save"] = true },
                ["hoverProvider"] = true,
                ["definitionProvider"] = true,
                ["implementationProvider"] = true,
                ["signatureHelpProvider"] = new JsonObject { ["triggerCharacters"] = new JsonArray("(", ",") },
                ["completionProvider"] = new JsonObject { ["triggerCharacters"] = new JsonArray(".") },
                ["documentSymbolProvider"] = true,
                ["experimental"] = new JsonObject { ["targets"] = Targets() },
            },
            ["serverInfo"] = new JsonObject { ["name"] = "grousy", ["version"] = Tools.Cli.Version },
        };
    }

    // ---------- Checks and their diagnostics ----------

    private void Changed(string path)
    {
        // A project file open in the editor (for hover on its builds) is not a source; its changes come as watched files.
        if (Path.GetFileName(path) == Projects.Project.FileName) return;
        _pending.Add(path);
        if (_checkDelay < 0) return;
        _timer?.Dispose();
        _timer = new Timer(_ => RunPendingChecks(), null, _checkDelay, Timeout.Infinite);
    }

    /// <summary>Sends each file's errors and warnings from a check, and clears those of files that have none now.</summary>
    private void Publish(ProgramCheck check)
    {
        string key = check.Program.Key;
        var byFile = new Dictionary<string, JsonArray>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (string file in check.Files.Where(f => _workspace.Open(f) is not null)) byFile[file] = [];
        foreach (var e in check.Result.All)
        {
            string file = Workspace.Normalize(e.Pos.File ?? check.Main);
            if (check.Synthetic && !check.Files.Any(f => Workspace.SamePath(f, file))) continue;   // the made-up main file's
            if (!byFile.TryGetValue(file, out var list)) byFile[file] = list = [];
            list.Add((JsonNode)Diagnostic(e));
        }
        if (_reported.TryGetValue(key, out var before))
            foreach (string file in before) byFile.TryAdd(file, []);
        // An open file checked through another program shows that program's errors and target, not this one's: a
        // shared module shows one build's at a time (spec 13).
        foreach (string file in byFile.Keys.Where(f => _workspace.Open(f) is not null && _programOf.TryGetValue(f, out var k) && !Paths.Equals(k, key)).ToList())
            byFile.Remove(file);
        _reported[key] = byFile.Where(f => f.Value.Count > 0).Select(f => f.Key).ToHashSet();
        foreach (var (file, diagnostics) in byFile)
        {
            string uri = _workspace.Open(file)?.Uri ?? Lsp.UriOf(file);
            SendDiagnostics(file, key, diagnostics);
            if (_workspace.Open(file) is not null)
                _send(Notification("grousy/status", new JsonObject
                {
                    ["uri"] = uri,
                    ["target"] = check.Platform.Name,
                    ["build"] = check.Program.Build?.Name,
                    // A file in a platform folder is always checked for that platform: the menu cannot change it.
                    ["fixed"] = _workspace.PlatformOfFolder(Path.GetDirectoryName(file)!) is not null,
                    ["main"] = check.Synthetic ? null : check.Main,
                }));
        }
    }

    /// <summary>Clears the errors and warnings a program last reported.</summary>
    private void Clear(string key)
    {
        if (!_reported.Remove(key, out var files)) return;
        foreach (string file in files) SendDiagnostics(file, key, []);
    }

    /// <summary>
    /// Sends a file's errors and warnings from one source (<paramref name="key"/>). A project file's come from its
    /// reading and from each program whose map it gives, so it gets all of them together; any other file only the
    /// latest source's, as before.
    /// </summary>
    private void SendDiagnostics(string file, string key, JsonArray diagnostics)
    {
        if (Path.GetFileName(file) == Projects.Project.FileName)
        {
            if (!_projectDiagnostics.TryGetValue(file, out var bySource)) _projectDiagnostics[file] = bySource = new(StringComparer.Ordinal);
            if (diagnostics.Count == 0) bySource.Remove(key);
            else bySource[key] = diagnostics;
            diagnostics = [.. bySource.Values.SelectMany(list => list).Select(d => d!.DeepClone())];
        }
        _send(Notification("textDocument/publishDiagnostics", new JsonObject { ["uri"] = _workspace.Open(file)?.Uri ?? Lsp.UriOf(file), ["diagnostics"] = diagnostics }));
    }

    /// <summary>A project file was read (spec 13): its own errors are reported in it, or cleared.</summary>
    private void ProjectRead(string file, IReadOnlyList<CompileError> errors) =>
        SendDiagnostics(file, "project", [.. errors.Select(e => (JsonNode)Diagnostic(e))]);

    /// <summary>An error or warning, in the <c>--json</c> format's parts (spec 13): the range, the text, the code and the fix.</summary>
    private static JsonObject Diagnostic(CompileError e)
    {
        var d = Tools.Diagnostic.From(e, "");
        var diagnostic = new JsonObject
        {
            ["range"] = Lsp.Range(new SourcePos(d.Line, d.Column), new SourcePos(d.EndLine, d.EndColumn)),
            ["severity"] = e.IsWarning ? 2 : 1,
            ["code"] = d.Code,
            ["source"] = "grousy",
            ["message"] = e.Parts.Text,
        };
        if (d.Suggestion is not null) diagnostic["data"] = new JsonObject { ["suggestion"] = d.Suggestion };
        return diagnostic;
    }

    // ---------- Hover, definition, signature help ----------

    /// <summary>
    /// The first answer from navigators over the file's current text and the checked versions of its program (spec 13):
    /// the latest, then, when it found an error and has no answer, the last that found none ("where the name is
    /// still in it"). The latest comes first, so its positions match the text and names added since are found.
    /// </summary>
    private T? Ask<T>(JsonObject p, Func<Navigator, int, int, T?> ask)
    {
        int line = (int)p["position"]!["line"]! + 1;
        int column = (int)p["position"]!["character"]! + 1;
        string path = PathOf(p);
        if (_workspace.TextOf(path) is not { } text) return default;
        var program = _workspace.ProgramOf(path);
        var checks = _workspace.Checks(program) ?? (_workspace.Check(program), null);
        foreach (var check in new[] { checks.Latest, checks.LastOk }.Distinct())
            if (check?.ModuleOf(path) is { Declared: true } module
                && ask(new Navigator(module, check.Result.Modules, text, path, check.Placements()), line, column) is { } answer)
                return answer;
        return default;
    }

    private JsonNode? Hover(JsonObject p)
    {
        if (Path.GetFileName(PathOf(p)) == Projects.Project.FileName) return BuildHover(p);
        if (NamedAt(p) is not var (found, name))
            return null;
        string hover = found.Hover;
        // A name in a module that platform folders replace: the other platforms that have it (spec 13).
        var others = VersionsOf(found, name, PathOf(p)).Select(v => v.Platform).OfType<Platform>()
            .Where(v => found.File is null || _workspace.PlatformOfFolder(Path.GetDirectoryName(Workspace.Normalize(found.File))!)?.Name != v.Name)
            .Select(v => v.Name).ToList();
        if (others.Count > 0) hover += $"\n\nAlso in: {string.Join(", ", others)}";
        return new JsonObject { ["contents"] = new JsonObject { ["kind"] = "markdown", ["value"] = hover } };
    }

    /// <summary>
    /// Hover on a build's name in a project file (spec 13): its target, main file, files and warnings, with the
    /// defaults at the top of the file applied (decision 2026-12-15). Null elsewhere, or when the file has errors.
    /// </summary>
    private JsonNode? BuildHover(JsonObject p)
    {
        int line = (int)p["position"]!["line"]! + 1;
        int column = (int)p["position"]!["character"]! + 1;
        string path = PathOf(p);
        if (_workspace.ProjectNear(path) is not { } project || !Workspace.SamePath(project.Path, path)) return null;
        // The name's place is its opening quote; the hover covers the name and both quotes.
        if (project.Builds.FirstOrDefault(b => b.Pos.Line == line && column >= b.Pos.Column && column < b.Pos.Column + b.Name.Length + 2) is not { } build)
            return null;
        string folder = Path.GetDirectoryName(project.Path)!;
        string Relative(string file) => Path.GetRelativePath(folder, file).Replace('\\', '/');
        string text = $"build `{build.Name}`{(build.Description is { } d ? $": {d}" : "")}\n"
            + $"- target: {build.Platform.Name}\n"
            + $"- main: {Relative(build.Main)}\n"
            + $"- files: {Relative(build.OutputBase)}{BoardOf(build)?.FileExtension ?? build.Platform.FileExtension}\n"
            + $"- warnings: {project.WarningsOf(build) switch { WarningMode.Off => "off", WarningMode.AsErrors => "errors", _ => "report" }}";
        return new JsonObject { ["contents"] = new JsonObject { ["kind"] = "markdown", ["value"] = text } };
    }

    /// <summary>The board a build names in its cartridge, or null (its file's extension is the board's when it gives one).</summary>
    private static Board? BoardOf(Projects.ProjectBuild build) =>
        build.Memory?.Cartridge is { } line ? build.Platform.Boards.FirstOrDefault(b => b.Name == line.Board) : null;

    /// <summary>What the name at the place is, with the name itself.</summary>
    private (Declared Found, string Name)? NamedAt(JsonObject p) =>
        Ask(p, (n, line, column) => n.At(line, column) is { } d && n.NameAt(line, column) is { } name ? (d, name) : default((Declared, string)?));

    /// <summary>
    /// Go to Implementations (spec 13): every version of a name in a module that platform folders replace, the one the
    /// cursor is on left out.
    /// </summary>
    private JsonNode Implementations(JsonObject p)
    {
        var locations = new JsonArray();
        if (NamedAt(p) is not var (found, name))
            return locations;
        string path = PathOf(p);
        int line = (int)p["position"]!["line"]!;
        int character = (int)p["position"]!["character"]!;
        foreach (var (file, _, range) in VersionsOf(found, name, path))
        {
            bool here = Workspace.SamePath(file, path) && (int)range["start"]!["line"]! == line
                && (int)range["start"]!["character"]! <= character && character <= (int)range["end"]!["character"]!;
            if (!here) locations.Add((JsonNode)new JsonObject { ["uri"] = _workspace.Open(file)?.Uri ?? Lsp.UriOf(file), ["range"] = range.DeepClone() });
        }
        return locations;
    }

    /// <summary>
    /// The versions of the name <paramref name="found"/> declares, when it is a top-level name of a module (its
    /// declaration is one of them); else none.
    /// </summary>
    private List<(string File, Platform? Platform, JsonObject Range)> VersionsOf(Declared found, string name, string near)
    {
        if (found.File is null || found.Start is not { } start) return [];
        string file = Workspace.Normalize(found.File);
        if (Path.GetFileName(file) == Projects.Project.FileName) return [];
        var versions = _workspace.Versions(file, name, near);
        bool topLevel = versions.Any(v => Workspace.SamePath(v.File, file) && (int)v.Range["start"]!["line"]! == start.Line - 1);
        return topLevel ? versions : [];
    }

    /// <summary>The builds of the file's project that the status-bar menu offers (spec 13), in the project file's order.</summary>
    private JsonNode Builds(JsonObject p)
    {
        var builds = new JsonArray();
        var found = _workspace.BuildsOf(PathOf(p)).Select(b => b.Build!).ToList();
        foreach (var build in _workspace.ProjectNear(PathOf(p))?.Builds.Where(found.Contains) ?? [])
        {
            var item = new JsonObject { ["name"] = build.Name, ["target"] = build.Platform.Name };
            if (build.Description is not null) item["description"] = build.Description;
            builds.Add((JsonNode)item);
        }
        return new JsonObject { ["builds"] = builds };
    }

    private JsonNode? Definition(JsonObject p)
    {
        if (Ask(p, (n, line, column) => n.At(line, column)) is not { File: { } file, Start: { } start, End: { } end }) return null;
        string full = Workspace.Normalize(file);
        return new JsonObject { ["uri"] = _workspace.Open(full)?.Uri ?? Lsp.UriOf(full), ["range"] = Lsp.Range(start, end) };
    }

    private JsonNode? SignatureHelp(JsonObject p)
    {
        if (Ask(p, (n, line, column) => n.Signature(line, column)) is not var (signature, active)) return null;
        var parameters = new JsonArray();
        foreach (var (start, end, doc) in signature.Parameters)
        {
            var parameter = new JsonObject { ["label"] = new JsonArray(start, end) };
            if (doc is not null) parameter["documentation"] = new JsonObject { ["kind"] = "markdown", ["value"] = doc };
            parameters.Add((JsonNode)parameter);
        }
        var info = new JsonObject { ["label"] = signature.Label, ["parameters"] = parameters };
        if (!string.IsNullOrEmpty(signature.Doc)) info["documentation"] = new JsonObject { ["kind"] = "markdown", ["value"] = signature.Doc };
        return new JsonObject { ["signatures"] = new JsonArray(info), ["activeSignature"] = 0, ["activeParameter"] = Math.Min(active, Math.Max(0, parameters.Count - 1)) };
    }

    /// <summary>The completion list (spec 13, M28c): an empty list where nothing fits.</summary>
    private JsonNode Completion(JsonObject p)
    {
        var items = new JsonArray();
        foreach (var entry in Ask(p, (n, line, column) => n.Complete(line, column)) ?? [])
        {
            var item = new JsonObject { ["label"] = entry.Label, ["kind"] = entry.Kind };
            if (entry.Detail is not null) item["detail"] = entry.Detail;
            if (entry.Doc is not null) item["documentation"] = new JsonObject { ["kind"] = "markdown", ["value"] = entry.Doc };
            items.Add((JsonNode)item);
        }
        return items;
    }

    // ---------- Messages ----------

    private static string PathOf(JsonObject p) => Lsp.PathOf((string)p["textDocument"]!["uri"]!);

    private void Respond(JsonNode id, JsonNode? result = null, JsonObject? error = null)
    {
        var message = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id };
        if (error is not null) message["error"] = error;
        else message["result"] = result;
        _send(message);
    }

    /// <summary>A message for the editor's output panel (window/logMessage, type 1: an error).</summary>
    private void Log(string text) => _send(Notification("window/logMessage", new JsonObject { ["type"] = 1, ["message"] = text }));

    private static JsonObject Notification(string method, JsonObject p) => new() { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = p };
}
