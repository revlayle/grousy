using System.Text.RegularExpressions;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Projects;

/// <summary>One build of a project (spec 12.4): a target, a main file, and the build's map and cartridge.</summary>
internal sealed record ProjectBuild
{
    public required string Name { get; init; }
    /// <summary>Where the build's name is in the project file.</summary>
    public required SourcePos Pos { get; init; }
    public required Platform Platform { get; init; }
    /// <summary>The platforms of its project, with the project's own packages; null for a build given with its source.</summary>
    public PlatformCatalog? Platforms { get; init; }
    /// <summary>The main file's full path.</summary>
    public required string Main { get; init; }
    /// <summary>The build's map and cartridge, at their places in the project file; null when it gives neither.</summary>
    public MemoryDecl? Memory { get; init; }
    /// <summary>The build's own startup file's full path (<c>startup</c>, spec 12.4), used before the board's and the platform's; null for none.</summary>
    public string? Startup { get; init; }
    /// <summary>The name of the build's files without an extension; null for the main file's.</summary>
    public string? Output { get; init; }
    /// <summary>The build's own <c>warnings</c>, or null for the project's.</summary>
    public WarningMode? Warnings { get; init; }
    public string? Description { get; init; }

    /// <summary>The build's folder's full path, <c>build/&lt;name&gt;</c> in the project file's folder (spec 12.4).</summary>
    public required string Folder { get; init; }

    /// <summary>The build's files without their extension: in <see cref="Folder"/>, named <see cref="Output"/> or after the main file.</summary>
    public string OutputBase => Path.Combine(Folder, Output ?? Path.GetFileNameWithoutExtension(Main));
}

/// <summary>A project file, <c>grousy.json</c> (spec 12.4): what is built from a program.</summary>
internal sealed partial class Project
{
    /// <summary>The project file's name.</summary>
    public const string FileName = "grousy.json";
    /// <summary>The folder in the project file's folder that holds a folder per build (spec 12.4).</summary>
    public const string BuildFolder = "build";
    /// <summary>The format's version, which <c>$schema</c>'s address ends in (<c>project-1.json</c>).</summary>
    public const int Version = 1;

    /// <summary>The project file's full path.</summary>
    public required string Path { get; init; }
    /// <summary>The platforms its builds may name: the installed ones, with the project's own packages (spec 12.4, <c>platforms</c>).</summary>
    public PlatformCatalog Platforms { get; init; } = PlatformCatalog.BuiltIn;
    public string? Description { get; init; }
    public WarningMode? Warnings { get; init; }
    public required IReadOnlyList<ProjectBuild> Builds { get; init; }
    /// <summary>The build used where one is needed and none is named: <c>default</c>, or the only build; null otherwise.</summary>
    public ProjectBuild? Default { get; init; }

    /// <summary>The warnings of <paramref name="build"/>: its own, or the project's, or <see cref="WarningMode.Report"/>.</summary>
    public WarningMode WarningsOf(ProjectBuild build) => build.Warnings ?? Warnings ?? WarningMode.Report;

    /// <summary>The builds whose main file is <paramref name="mainFile"/>, in the file's order.</summary>
    public List<ProjectBuild> BuildsOf(string mainFile)
    {
        string full = System.IO.Path.GetFullPath(mainFile);
        return Builds.Where(b => string.Equals(b.Main, full, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>
    /// The project file nearest to <paramref name="sourceFile"/>: <c>grousy.json</c> in its folder, then in each folder
    /// above it, the first found (spec 12.4); null when there is none.
    /// </summary>
    public static string? Find(string sourceFile)
    {
        for (var dir = new DirectoryInfo(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(sourceFile))!); dir is not null; dir = dir.Parent)
        {
            string path = System.IO.Path.Combine(dir.FullName, FileName);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    /// <summary>Reads the project file at <paramref name="path"/>; its errors give the path as it is given.</summary>
    /// <exception cref="CompileError">Every error in the file, sorted by place.</exception>
    /// <param name="platforms">The platforms its builds may name; the built-in ones if null.</param>
    public static Project Read(string path, PlatformCatalog? platforms = null) => Parse(File.ReadAllText(path), System.IO.Path.GetFullPath(path), path, platforms);

    /// <summary>
    /// Reads <paramref name="text"/> as the project file at <paramref name="path"/>; main files are relative to its folder.
    /// Its errors name the file as <paramref name="shown"/>, or as <paramref name="path"/> without it.
    /// </summary>
    /// <exception cref="CompileError">Every error in the file, sorted by place.</exception>
    /// <param name="platforms">The platforms its builds may name; the built-in ones if null.</param>
    public static Project Parse(string text, string path, string? shown = null, PlatformCatalog? platforms = null)
    {
        var root = JsonTree.Read(text, shown ?? path, "an object with 'builds'");
        var errors = new ErrorList();
        var reader = new Reader(path, errors, platforms ?? PlatformCatalog.BuiltIn);
        var project = reader.ReadProject(root);
        errors.ThrowIfAny();
        return project!;
    }

    /// <summary>
    /// A build of a made-up program for <paramref name="board"/>, to check a package's files in: with the first option of each
    /// group the board requires, or for the platform alone without a board. Null when the description does not allow one.
    /// </summary>
    public static ProjectBuild? ForBoard(Platform platform, Board? board, string mainFile)
    {
        string json = board is null ? "{ }"
            : $$"""{ "cartridge": { "board": "{{board.Name}}", "options": [ {{string.Join(", ", board.Options.Where(g => g.Required).Select(g => $"\"{g.Options[0].Name}\""))}} ] } }""";
        try { return ForSource(platform, json, mainFile); }
        catch (CompileError) { return null; }
    }

    /// <summary>
    /// The builds to check a package's module <paramref name="module"/> in, the first the most likely: for the boards whose
    /// module it is; else without a board, where the platform allows that, then for each board, since a module may import a board's.
    /// </summary>
    public static IEnumerable<ProjectBuild?> ForModule(Platform platform, string module, string mainFile)
    {
        var own = platform.Boards.Where(b => b.BankModule == module).ToList();
        var boards = own.Count > 0 ? own : platform.CartridgeRequired ? platform.Boards : platform.Boards.Cast<Board?>().Prepend(null);
        return boards.Select(b => ForBoard(platform, b, mainFile));
    }

    /// <summary>
    /// A build of a source given without a project (the test harness; spec 12.4's build without its <c>target</c> and
    /// <c>main</c>): <paramref name="json"/> is a build's object with only <c>memory</c> and <c>cartridge</c>, read as the
    /// file <paramref name="path"/>, for <paramref name="platform"/>.
    /// </summary>
    /// <exception cref="CompileError">Every error in the text, sorted by place.</exception>
    public static ProjectBuild ForSource(Platform platform, string json, string mainFile, string path = FileName)
    {
        var root = JsonTree.Read(json, path, "an object with the build's fields");
        var errors = new ErrorList();
        MemoryDecl? map = null;
        string? startup = null;
        if (root.Kind != JsonKind.Object)
            errors.Add(new CompileError(root.Pos, $"The build is {root.Describe}, and it must be an object.", "Write it as { \"memory\": { ... } }", "E0819"));
        else
        {
            JsonValue? memory = null, cartridge = null;
            CartridgeLine? line = null;
            foreach (var (field, pos, value) in root.Fields)
            {
                if (field == "memory") memory = value;
                else if (field == "startup")
                {
                    try { startup = Reader.StartupFile(value, System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(mainFile))!); }
                    catch (CompileError e) { errors.Add(e); }
                }
                else if (field == "cartridge")
                {
                    cartridge = value;
                    try { line = Reader.Cartridge(value); }
                    catch (CompileError e) { errors.Add(e); }
                }
                else errors.Add(new CompileError(pos, $"A build given with its source has no field '{field}'.", "Use 'memory', 'cartridge' or 'startup'", "E0820"));
            }
            var lines = memory is null ? [] : MemoryMap.Read(memory, errors);
            if (memory is not null || cartridge is not null)
                map = new MemoryDecl(memory?.Pos ?? cartridge!.Pos, lines) { Cartridge = line };
        }
        errors.ThrowIfAny();
        return new ProjectBuild { Name = "test", Pos = root.Pos, Platform = platform, Main = mainFile, Memory = map, Startup = startup,
            Folder = System.IO.Path.GetDirectoryName(mainFile) ?? "" };
    }

    [GeneratedRegex(@"project-(\d+)\.json\z")]
    private static partial Regex SchemaVersion();

    [GeneratedRegex(@"^[A-Za-z0-9_-]+\z")]
    private static partial Regex BuildName();

    /// <summary>Reads the fields; each error goes to the list, and reading goes on with the next field.</summary>
    private sealed class Reader(string path, ErrorList errors, PlatformCatalog installed)
    {
        /// <summary>The platforms the builds may name: the installed ones with the project's own (<c>platforms</c>), read first.</summary>
        private PlatformCatalog platforms = installed;
        /// <summary>The platforms without the project's own packages.</summary>
        private readonly PlatformCatalog _installed = installed;
        private readonly string _folder = System.IO.Path.GetDirectoryName(path)!;
        /// <summary>The defaults for the builds at the top of the file (decision 2026-12-15), read before the builds.</summary>
        private Platform? _target;
        private string? _main, _output;
        /// <summary>The top's <c>variants</c>, checked against each build's target.</summary>
        private JsonValue? _variants;
        /// <summary>The defaults the top gives, with or without an error: a build without its own then has no error of its own.</summary>
        private readonly HashSet<string> _topFields = [];

        public Project? ReadProject(JsonValue root)
        {
            if (root.Kind != JsonKind.Object)
            {
                errors.Add(new CompileError(root.Pos, $"The project file holds {root.Describe}, and it must hold an object.", "Write an object with 'builds'", "E0784"));
                return null;
            }
            string? description = null, defaultName = null;
            SourcePos defaultPos = root.Pos;
            WarningMode? warnings = null;
            var builds = new List<ProjectBuild>();
            JsonValue? buildsValue = null;
            // The project's packages first: the targets of the top and of the builds are looked up among them.
            foreach (var (field, _, value) in root.Fields.Where(f => f.Name == "platforms"))
            {
                try
                {
                    var packages = Packages(value);
                    platforms = _installed.WithProject(packages);
                    // A project package's parent is installed or another of the project's packages.
                    if (packages.Select(p => (Child: p, Cycle: platforms.BrokenParent(p))).FirstOrDefault(p => p.Cycle is not null) is ({ } child, bool cycle))
                        errors.Add(new CompileError(child.ExtendsAt, cycle
                            ? PlatformCatalog.ExtendsItself(child)
                            : new Message($"The package {child.Name} extends '{child.Extends}', which is neither installed nor one of the project's packages.", $"Install {child.Extends}, or add its folder to \"platforms\"", "E0910")));
                    foreach (var package in packages)
                        if (platforms.ParentParameterError(package) is { } wrong) errors.Add(wrong);
                }
                catch (CompileError e) { errors.Add(e); }
            }
            foreach (var (field, namePos, value) in root.Fields)
            {
                try
                {
                    switch (field)
                    {
                        case "$schema": CheckSchema(value); break;
                        case "description": description = OneLine(field, value); break;
                        case "default": defaultName = String(field, value); defaultPos = value.Pos; break;
                        case "warnings": warnings = Warnings(value); break;
                        case "target": _topFields.Add(field); _target = Target(value); break;
                        case "main": _topFields.Add(field); _main = MainFile(value); break;
                        case "output": _output = Output(value); break;
                        case "variants": _variants = value; break;
                        case "builds": buildsValue = value; break;
                        case "platforms": break;
                        default:
                            throw new CompileError(namePos, $"A project file has no field '{field}'.", "Use '$schema', 'description', 'default', 'platforms', 'target', 'main', 'variants', 'output', 'warnings' or 'builds'", "E0785");
                    }
                }
                catch (CompileError e) { errors.Add(e); }
            }
            // The builds after the defaults, wherever the file gives them.
            if (buildsValue is null)
                errors.Add(new CompileError(root.Pos, "The project file has no 'builds'.", "Add 'builds', an object from each build's name to its target and main file", "E0786"));
            else
            {
                try { ReadBuilds(buildsValue, builds); }
                catch (CompileError e) { errors.Add(e); }
            }
            ProjectBuild? defaultBuild = builds.Count == 1 ? builds[0] : null;
            if (defaultName is not null)
            {
                defaultBuild = builds.FirstOrDefault(b => b.Name == defaultName);
                if (defaultBuild is null && errors.Count == 0)
                    errors.Add(new CompileError(defaultPos, $"'default' names the build '{defaultName}', which the project does not have.", $"Use one of: {string.Join(", ", builds.Select(b => b.Name))}", "E0787"));
            }
            return new Project { Path = path, Description = description, Warnings = warnings, Builds = builds, Default = defaultBuild, Platforms = platforms };
        }

        private static void CheckSchema(JsonValue value)
        {
            string address = String("$schema", value);
            var match = SchemaVersion().Match(address);
            if (!match.Success)
                throw new CompileError(value.Pos, $"The '$schema' address does not end in the format's version, as in 'project-{Version}.json'.", $"Write the address of the project format's schema, which ends in 'project-{Version}.json'", "E0788");
            if (match.Groups[1].Value != Version.ToString())
                throw new CompileError(value.Pos, $"The project file is version {match.Groups[1].Value} of the format, and this compiler reads version {Version}.", $"Use a compiler that reads version {match.Groups[1].Value}, or write the file in version {Version}", "E0789");
        }

        private void ReadBuilds(JsonValue value, List<ProjectBuild> builds)
        {
            if (value.Kind != JsonKind.Object)
                throw new CompileError(value.Pos, $"'builds' is {value.Describe}, and it must be an object from each build's name to the build.", "Write it as { \"c64\": { \"target\": \"c64\", \"main\": \"main.grousy\" } }", "E0790");
            if (value.Fields.Count == 0)
                throw new CompileError(value.Pos, "'builds' is empty.", "Add a build, as in \"c64\": { \"target\": \"c64\", \"main\": \"main.grousy\" }", "E0791");
            var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, namePos, build) in value.Fields)
            {
                try
                {
                    if (!BuildName().IsMatch(name))
                        throw new CompileError(namePos, $"'{name}' is not a build name.", "Use letters, digits, '-' and '_'", "E0792");
                    // Each build has a folder named after it, and Windows and macOS do not tell case apart in folder names.
                    if (!seen.TryAdd(name, name))
                        throw new CompileError(namePos, $"The builds '{seen[name]}' and '{name}' differ only in case, and would share one folder on Windows and macOS.", "Rename one of them", "E0825");
                    if (ReadBuild(name, namePos, build) is { } read) builds.Add(read);
                }
                catch (CompileError e) { errors.Add(e); }
            }
        }

        /// <summary>One build, or null when a field has an error (reported).</summary>
        private ProjectBuild? ReadBuild(string name, SourcePos namePos, JsonValue build)
        {
            if (build.Kind != JsonKind.Object)
                throw new CompileError(build.Pos, $"The build '{name}' is {build.Describe}, and it must be an object.", "Write it as { \"target\": \"c64\", \"main\": \"main.grousy\" }", "E0793");
            int before = errors.Count;
            Platform? platform = null;
            string? main = null, output = null, description = null, startup = null;
            WarningMode? warnings = null;
            JsonValue? memory = null, cartridge = null, variants = null;
            foreach (var (field, fieldPos, value) in build.Fields)
            {
                try
                {
                    switch (field)
                    {
                        case "target": platform = Target(value); break;
                        case "main": main = MainFile(value); break;
                        case "variants": variants = value; break;
                        case "memory": memory = value; break;
                        case "cartridge": cartridge = value; break;
                        case "startup": startup = StartupFile(value, _folder); break;
                        case "output": output = Output(value); break;
                        case "warnings": warnings = Warnings(value); break;
                        case "description": description = OneLine(field, value); break;
                        default:
                            throw new CompileError(fieldPos, $"A build has no field '{field}'.", "Use 'target', 'main', 'variants', 'memory', 'cartridge', 'startup', 'output', 'warnings' or 'description'", "E0795");
                    }
                }
                catch (CompileError e) { errors.Add(e); }
            }
            if (!build.Fields.Any(f => f.Name == "target")) platform = _target;
            if (!build.Fields.Any(f => f.Name == "main")) main = _main;
            if (!build.Fields.Any(f => f.Name == "output")) output = _output;
            if (platform is null && !build.Fields.Any(f => f.Name == "target") && !_topFields.Contains("target"))
                errors.Add(new CompileError(namePos, $"The build '{name}' has no 'target', and the project gives none at the top.",
                    $"Add \"target\" to the build or to the top of the project: one of {platforms.Names}", "E0796"));
            if (main is null && !build.Fields.Any(f => f.Name == "main") && !_topFields.Contains("main"))
                errors.Add(new CompileError(namePos, $"The build '{name}' has no 'main', and the project gives none at the top.",
                    "Add \"main\" to the build or to the top of the project: the program's main file, relative to the project file", "E0797"));
            if (platform is null) return null;
            if ((variants ?? _variants) is { } chosen)
            {
                try { platform = platform.WithVariants(Variants(chosen, platform)); }
                catch (CompileError e) { errors.Add(e); }
            }
            var lines = memory is null ? [] : MemoryMap.Read(memory, errors);
            var cartridgeLine = cartridge is null ? null : Cartridge(cartridge);
            if (cartridgeLine is null && cartridge is null && platform.CartridgeRequired)
                errors.Add(new CompileError(namePos,
                    $"A {platform.Title} program is a cartridge image, so the build names its board.",
                    $"Add {MemoryLayout.CartridgeExample(platform)} ({MemoryLayout.CartridgeChoices(platform)})", "E0798"));
            if (errors.Count > before || main is null) return null;
            return new ProjectBuild
            {
                Name = name, Pos = namePos, Platform = platform, Platforms = platforms, Main = main, Startup = startup, Output = output, Warnings = warnings, Description = description,
                Folder = System.IO.Path.Combine(_folder, BuildFolder, name),
                Memory = memory is null && cartridgeLine is null ? null
                    : new MemoryDecl(memory?.Pos ?? cartridge!.Pos, lines) { Cartridge = cartridgeLine },
            };
        }

        /// <summary>
        /// The packages <c>platforms</c> names (spec 12.4): folders relative to the project file's, each read as a platform
        /// package. A built-in platform's name is an error, since a project would then build differently on two machines.
        /// </summary>
        private List<Platform> Packages(JsonValue value)
        {
            if (value.Kind != JsonKind.Array)
                throw new CompileError(value.Pos, $"'platforms' is {value.Describe}, and it must be a list of package folders.", "Write it as [ \"vendor/f256\" ]", "E0852");
            var packages = new List<Platform>();
            foreach (var item in value.Items)
            {
                string folder = String("a package folder", item);
                string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(_folder, folder));
                if (!File.Exists(System.IO.Path.Combine(full, PlatformFile.FileName)))
                    throw new CompileError(item.Pos, $"The package folder '{folder}' has no platform.json ({full}).", "Give the package's folder, relative to the project file's", "E0853");
                var package = PlatformFile.Read(full, PackageSource.Project);
                if (_installed.ByName(package.Name) is { Source: PackageSource.BuiltIn })
                    throw new CompileError(item.Pos, $"The package in '{folder}' is named '{package.Name}', a platform that ships with Grousy.", "Rename the package, and give its platform.json \"name\" the folder's new name", "E0854");
                packages.Add(package);
            }
            return packages;
        }

        private Platform Target(JsonValue value)
        {
            string target = String("target", value);
            if (platforms.ErrorOf(target) is { } broken) throw broken;
            return platforms.ByName(target) ?? throw new CompileError(value.Pos, $"Unknown target '{target}'.", $"Use {platforms.Names}", "E0794");
        }

        /// <summary>A build's <c>startup</c> (spec 12.4): a file relative to <paramref name="folder"/>, the project file's.</summary>
        internal static string StartupFile(JsonValue value, string folder)
        {
            string file = String("startup", value);
            string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, file));
            if (!File.Exists(full))
                throw new CompileError(value.Pos, $"The startup file '{file}' does not exist ({full}).", "Give the startup file's path relative to the project file's folder", "E0918");
            return full;
        }

        private string MainFile(JsonValue value)
        {
            string main = String("main", value);
            string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(_folder, main));
            if (!File.Exists(full))
                throw new CompileError(value.Pos, $"The main file '{main}' does not exist ({full}).", "Give the main file's path relative to the project file's folder", "E0799");
            return full;
        }

        /// <summary>
        /// <c>variants</c> (decision 2026-12-15, "platform variants"): the platform's variants, at most one of each group; a group
        /// the list does not name keeps its default variant.
        /// </summary>
        private static List<string> Variants(JsonValue value, Platform platform)
        {
            if (value.Kind != JsonKind.Array)
                throw new CompileError(value.Pos, $"'variants' is {value.Describe}, and it must be a list of the target's variants.", "Write it as [ \"8k\", \"ntsc\" ]", "E0904");
            var names = new List<string>();
            var groups = new Dictionary<string, string>();
            foreach (var item in value.Items)
            {
                string name = String("a variant", item);
                var variant = platform.Variant(name) ?? throw new CompileError(item.Pos, platform.Variants.Count == 0
                    ? new Message($"The {platform.Title} has no variants, so a build names none.", "Remove \"variants\"", "E0905")
                    : new Message($"The {platform.Title} has no variant '{name}'.", $"Use one of: {string.Join(", ", platform.Variants.SelectMany(g => g.Variants).Select(v => v.Name))}", "E0800"));
                if (!groups.TryAdd(variant.Group, name))
                    throw new CompileError(item.Pos, $"The variants '{groups[variant.Group]}' and '{name}' are both of the group '{variant.Group}', and a build names one variant of each group.", $"Remove '{name}' or '{groups[variant.Group]}'", "E0902");
                names.Add(name);
            }
            return names;
        }

        private static string Output(JsonValue value)
        {
            string output = String("output", value);
            if (output.Length == 0 || output.IndexOfAny(['/', '\\', ':']) >= 0 || output.Contains('.'))
                throw new CompileError(value.Pos, $"'output' is the name of the build's files, without a folder or an extension, and '{output}' is not.", "Write a name such as \"game_cart\"", "E0801");
            return output;
        }

        /// <summary><c>{ "board": ..., "options": [...] }</c> (spec 8.4); the board and its options are checked with the map.</summary>
        public static CartridgeLine Cartridge(JsonValue value)
        {
            if (value.Kind != JsonKind.Object)
                throw new CompileError(value.Pos, $"'cartridge' is {value.Describe}, and it must be an object.", "Write it as { \"board\": \"uxrom\", \"options\": [ \"vertical\" ] }", "E0802");
            string? board = null;
            SourcePos boardPos = value.Pos;
            var options = new List<(string, SourcePos)>();
            foreach (var (field, fieldPos, item) in value.Fields)
            {
                switch (field)
                {
                    case "board": board = String(field, item); boardPos = item.Pos; break;
                    case "options":
                        if (item.Kind != JsonKind.Array)
                            throw new CompileError(item.Pos, $"'options' is {item.Describe}, and it must be a list of the board's options.", "Write it as [ \"vertical\" ]", "E0803");
                        foreach (var option in item.Items) options.Add((String("an option", option), option.Pos));
                        break;
                    default:
                        throw new CompileError(fieldPos, $"'cartridge' has no field '{field}'.", "Use 'board' or 'options'", "E0804");
                }
            }
            if (board is null)
                throw new CompileError(value.Pos, "'cartridge' has no 'board'.", "Add \"board\": the name of the cartridge's board", "E0805");
            return new CartridgeLine(value.Pos, board, boardPos, options);
        }

        private static WarningMode Warnings(JsonValue value) => String("warnings", value) switch
        {
            "report" => WarningMode.Report,
            "off" => WarningMode.Off,
            "errors" => WarningMode.AsErrors,
            var other => throw new CompileError(value.Pos, $"'warnings' is '{other}'.", "Use \"report\", \"off\" or \"errors\"", "E0806"),
        };

        private static string OneLine(string field, JsonValue value)
        {
            string text = String(field, value);
            if (text.IndexOfAny(['\n', '\r']) >= 0)
                throw new CompileError(value.Pos, $"'{field}' is one line, and this one has a line break.", "Write it on one line", "E0807");
            return text;
        }

        private static string String(string field, JsonValue value) =>
            value.Kind == JsonKind.String ? value.Text
            : throw new CompileError(value.Pos, $"{(field.StartsWith("an ") ? field : $"'{field}'")} is {value.Describe}, and it must be a string.", "Write it in quotes", "E0808");
    }
}
