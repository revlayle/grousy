using System.Globalization;
using System.Text.RegularExpressions;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;

namespace Grousy.Compiler.Projects;

/// <summary>
/// Reads a platform package's description, <c>platform.json</c> (roadmap "Platform packages: design", decision
/// 2026-12-14): JSON with comments, addresses and bytes as strings of one Grousy number literal (decision 2026-12-16, "number
/// strings in <c>platform.json</c>"), its map a <c>memory</c> object of literal ranges.
/// Every error in the file is reported at its line and column, as for a project file (spec 12.4).
/// </summary>
internal static partial class PlatformFile
{
    public const string FileName = "platform.json";

    /// <summary>The interface versions this compiler reads: <c>platform-1.json</c> in <c>$schema</c>.</summary>
    public const int Version = 1;

    /// <summary>Reads the package in <paramref name="folder"/>, found as <paramref name="source"/>.</summary>
    /// <param name="anyFolder">Its folder need not have the platform's name (a package being installed, which is copied to one that has).</param>
    /// <exception cref="CompileError">Every error in the file, sorted by place.</exception>
    public static Platform Read(string folder, PackageSource source = PackageSource.BuiltIn, bool anyFolder = false)
    {
        string path = Path.Combine(folder, FileName);
        return Parse(File.ReadAllText(path), path, source, anyFolder);
    }

    /// <summary>Reads <paramref name="text"/> as the <c>platform.json</c> at <paramref name="path"/>, whose folder is the package's.</summary>
    /// <exception cref="CompileError">Every error in the text, sorted by place.</exception>
    public static Platform Parse(string text, string path, PackageSource source = PackageSource.BuiltIn, bool anyFolder = false)
    {
        var root = JsonTree.Read(text, path, "an object with 'name', 'title' and the other fields of a platform");
        var errors = new ErrorList();
        var platform = new Reader(Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(path))!), errors, source, anyFolder).Read(root);
        errors.ThrowIfAny();
        return platform!;
    }

    [GeneratedRegex(@"platform-(\d+)\.json\z")]
    private static partial Regex SchemaVersion();

    /// <summary>A platform's name (decision 2026-12-15, question 236): a lowercase letter, then lowercase letters, digits, '_' and '-'.</summary>
    [GeneratedRegex(@"\A[a-z][a-z0-9_-]*\z")]
    public static partial Regex NamePattern();

    private static readonly Dictionary<string, CpuVariant> Cpus = new() { ["nmos6502"] = CpuVariant.Nmos6502, ["ricoh2a03"] = CpuVariant.Ricoh2A03 };

    private static readonly string[] Required = ["name", "title", "description", "cpu", "load", "memory", "labels"];
    private static readonly string[] Fields =
        ["$schema", "name", "version", "title", "description", "cpu", "load", "header", "memory", "encoding", "file", "plain", "boards", "labels", "plugin", "startup", "startupUses", "run", "variants", "extends"];

    /// <summary>The kinds of memory a platform's map has (spec 8.4): <c>rom</c> and <c>ram</c> only here.</summary>
    private static readonly string[] MemoryKinds = ["program", "zeropage", "volatile", "rom", "ram"];

    /// <summary>Checks a run section's routines against the plug-ins' (<see cref="Reader.CheckRoutines"/>), when a run binds them.</summary>
    internal static void CheckRoutines(RunSection run, IReadOnlyDictionary<string, Grousy.Plugins.IRomRoutine> library) => Reader.CheckRoutines(run, library);

    internal static string List(IEnumerable<string> items)
    {
        var all = items.Select(i => $"'{i}'").ToList();
        return all.Count == 1 ? all[0] : string.Join(", ", all.Take(all.Count - 1)) + " or " + all[^1];
    }

    /// <summary>
    /// Checks what <paramref name="package"/>'s <c>startupUses</c> names, also in the changes of its variants: a <c>bool</c> parameter of one of its
    /// startup files, and modules and names in them that a program can use.
    /// </summary>
    /// <param name="folders">The folders where <c>import</c> looks: the package's, its parents' and the standard library.</param>
    /// <exception cref="CompileError">Every error, sorted by place.</exception>
    public static void CheckStartupUses(Platform package, IReadOnlyList<string> folders)
    {
        var errors = new ErrorList();
        string? Find(string file) => folders.Select(f => Path.Combine(f, file)).FirstOrDefault(System.IO.File.Exists);
        // The case counts, as in an import (E0594), also where file names ignore it: ProgramUses compares the names exactly.
        string? FindModule(string file) => folders.SelectMany(f => Directory.GetFiles(f, "*.grousy")).FirstOrDefault(path => Path.GetFileName(path) == file);
        List<Platform> forms = [package, .. package.Variants.SelectMany(g => g.Variants).Select(v => package.WithVariants([v.Name]))];
        // A startup file that is not there is an error of the build that needs it (E0922).
        var startups = forms.SelectMany(p => p.Boards.Select(b => b.Startup).Append(p.Startup)).OfType<string>().Distinct().Select(Find).ToList();
        foreach (var (parameter, (names, pos)) in forms.SelectMany(p => p.StartupUses))
        {
            try
            {
                if (startups.All(file => file is not null && HeaderOf(file)?.Parameters.Any(p => p.Name == parameter && p.Type is NamedTypeSyntax { Name: "bool" }) != true))
                    errors.Add(new CompileError(pos, $"The package has no startup file with a bool parameter '{parameter}'.",
                        $"Declare it in the startup file's header, 'module startup({parameter}: bool = false)', or remove it from \"startupUses\"", "E0992"));
                foreach (var (name, namePos) in names)
                    if (WrongUse(name, namePos, FindModule) is { } error) errors.Add(error);
            }
            catch (CompileError e) { errors.Add(e); }
        }
        errors.ThrowIfAny();
    }

    /// <summary>The error for a <paramref name="name"/> in <c>startupUses</c>, <c>module</c> or <c>module.name</c>, that no program can use, or null.</summary>
    /// <param name="find">Finds a module's file, or gives null.</param>
    private static CompileError? WrongUse(string name, SourcePos pos, Func<string, string?> find)
    {
        var (module, member) = name.IndexOf('.') is var dot and >= 0 ? (name[..dot], name[(dot + 1)..]) : (name, null);
        if (find(module + ".grousy") is not { } file)
            return new CompileError(pos, $"There is no module '{module}' in the package, in a package it extends or in the standard library.", "Check the spelling, or remove it from \"startupUses\"", "E0993");
        if (member is null) return null;
        var syntax = Parser.Parse(System.IO.File.ReadAllText(file), file);
        bool declared = syntax.Consts.Select(c => c.Name).Concat(syntax.Globals.Select(g => g.Name)).Concat(syntax.Functions.Select(f => f.Name)).Concat(syntax.ConstFns.Select(f => f.Name))
            .Concat(syntax.Header?.Parameters.Select(p => p.Name) ?? []).Contains(member);
        return declared && !syntax.PrivateNames.Contains(member) ? null
            : new CompileError(pos, $"The module '{module}' has no constant, variable or function '{member}' that a program can name.", "Check the spelling, or remove it from \"startupUses\"", "E0994");
    }

    private sealed partial class Reader(string folder, ErrorList errors, PackageSource source, bool anyFolder)
    {
        private readonly Dictionary<string, (int First, int Last)[]> _memory = [];
        /// <summary>Where the description's object starts, for an error about a field it lacks.</summary>
        private SourcePos _root;
        /// <summary>The variants as read by <see cref="Build"/>, for <see cref="Read"/> to check their combinations.</summary>
        private List<List<VariantText>>? _readTexts;
        /// <summary>The package extends another: a module its folder lacks may be a parent's.</summary>
        private bool _extends;
        /// <summary>The parents' modules whose parameters the description sets, each at its place, also those in the changes of a variant.</summary>
        private Dictionary<SourcePos, ParentParameters> _parentParameters = [];

        public Platform? Read(JsonValue root)
        {
            if (root.Kind != JsonKind.Object)
            {
                errors.Add(new CompileError(root.Pos, $"platform.json holds {root.Describe}, and it must hold an object.", "Write an object with the platform's fields", "E0826"));
                return null;
            }
            _root = root.Pos;
            var values = new Dictionary<string, JsonValue>();
            foreach (var (field, pos, value) in root.Fields)
            {
                if (!Fields.Contains(field))
                    errors.Add(new CompileError(pos, $"platform.json has no field '{field}'.", $"Use {List(Fields)}", "E0827"));
                else values[field] = value;
            }
            foreach (var field in Required.Where(f => !values.ContainsKey(f)))
                errors.Add(new CompileError(root.Pos, $"platform.json has no '{field}'.", $"Add \"{field}\", which every platform gives", "E0828"));
            int before = errors.Count;
            var platform = Try(() => Build(values));
            // Every combination of variants after the description itself reads: their errors are the package's too.
            if (errors.Count == before && _readTexts is { Count: > 0 } texts) CheckCombinations(values, texts);
            return errors.Count > before ? null : platform;
        }

        private Platform? Build(Dictionary<string, JsonValue> v)
        {
            _extends = v.ContainsKey("extends");
            if (v.TryGetValue("$schema", out var schema)) Try(() => CheckSchema(schema));
            T? Field<T>(string field, Func<JsonValue, T> read) => v.TryGetValue(field, out var value) ? Try(() => read(value)) : default;
            string? name = Field("name", Name);
            string? version = v.TryGetValue("version", out var ver) ? Try(() => String("version", ver)) : null;
            string? title = Field("title", t => String("title", t));
            string? description = Field("description", d => String("description", d));
            CpuVariant cpu = Field("cpu", c => Choice("cpu", c, Cpus));
            int load = Field("load", l => Address("load", l));
            var (headerName, header) = v.TryGetValue("header", out var h) ? Try(() => Header(h)) : (null, []);
            int memoryErrors = errors.Count;
            if (v.TryGetValue("memory", out var memory)) Try(() => Memory(memory));
            bool memoryRead = memory is not null && errors.Count == memoryErrors;
            var encoding = v.TryGetValue("encoding", out var e) ? Try(() => Choice("encoding", e, CharEncoding.ByName)) : null;
            var (format, extension) = Field("file", f => File("file", f));
            var (plain, plainExtension) = v.TryGetValue("plain", out var p) ? Try(() => File("plain", p)) : (format, extension);
            var boards = v.TryGetValue("boards", out var b) ? Boards(b) : [];
            // A platform without a program file of its own requires a board, each with its writer (question 242 (c)).
            if (!v.ContainsKey("file"))
                Try(() => CheckBoardFiles(v.TryGetValue("boards", out var bs) ? bs : null, boards));
            var formats = LabelFormats();
            var labels = Field("labels", l => Choice("labels", l, formats));
            var run = v.TryGetValue("run", out var r) ? Try(() => Run(r)) : null;
            var plugin = v.TryGetValue("plugin", out var pl) ? Try(() => Plugin(pl)) : null;
            var startup = v.TryGetValue("startup", out var st) ? Try(() => SourceFileName("startup", st)) : null;
            var startupUses = v.TryGetValue("startupUses", out var uses) ? Try(() => StartupUses(uses)) : null;
            string? extends = v.TryGetValue("extends", out var ex) ? Try(() => Extends(ex, name)) : null;
            var texts = _variantTexts ?? (v.TryGetValue("variants", out var vs) ? Try(() => ReadVariants(vs)) ?? [] : []);
            _readTexts = texts;
            if (memoryRead) Try(() => CheckProgram(memory!, load));
            if (name is null || title is null || description is null || labels is null || (format is null && v.ContainsKey("file"))) return null;
            var program = _memory.GetValueOrDefault("program");
            var ram = _memory.GetValueOrDefault("ram");
            // A reader that applies variants gives their groups, and applies no more.
            var (groups, apply) = VariantMembers(v, texts);
            if (_variantTexts is not null) apply = null;
            return new Platform
            {
                Name = name, Version = version, Title = title, Description = description, Cpu = cpu,
                LoadAddress = load, Header = header ?? [], HeaderName = headerName,
                ZeroPage = _memory.GetValueOrDefault("zeropage") ?? [],
                RamEnd = program is { Length: > 0 } ? program[^1].Last : ram is { Length: > 0 } ? ram[^1].Last : load,
                VariableRam = program is null && ram is { Length: > 0 } ? ram[0] : null,
                VolatileAreas = _memory.GetValueOrDefault("volatile") ?? [],
                Rom = _memory.GetValueOrDefault("rom") ?? [],
                DefaultEncoding = encoding,
                Writer = format, FileExtension = extension, PlainWriter = plain, BinaryExtension = plainExtension,
                Boards = boards ?? [],
                Labels = labels, LabelFormats = formats, Run = run ?? RunSection.None, Folder = folder, Source = source,
                Plugin = plugin, Startup = startup, StartupUses = startupUses ?? new Dictionary<string, (IReadOnlyList<(string, SourcePos)>, SourcePos)>(),
                Variants = groups, ApplyVariants = apply, ChosenVariants = _chosen, Parameters = _parameters,
                Extends = extends, ExtendsAt = ex?.Pos ?? default, ParentParameters = _parentParameters.Values,
            };
        }

        /// <summary>The label formats the package may name: its own, in its <c>labels/</c> folder, then the built-in ones.</summary>
        private Dictionary<string, LabelFormat> LabelFormats()
        {
            var formats = new Dictionary<string, LabelFormat>(LabelFormat.BuiltIn);
            foreach (var (name, format) in LabelFormat.In(Path.Combine(folder, "labels"))) formats[name] = format;
            return formats;
        }

        /// <summary>Runs <paramref name="read"/>; an error goes to the list and the result is the default.</summary>
        private T? Try<T>(Func<T> read)
        {
            try { return read(); }
            catch (CompileError err) { errors.Add(err); return default; }
        }

        private void Try(Action read)
        {
            try { read(); }
            catch (CompileError err) { errors.Add(err); }
        }

        private static void CheckSchema(JsonValue value)
        {
            string address = String("$schema", value);
            var match = SchemaVersion().Match(address);
            if (!match.Success || match.Groups[1].Value != Version.ToString(CultureInfo.InvariantCulture))
                throw new CompileError(value.Pos, $"'$schema' names {(match.Success ? $"version {match.Groups[1].Value} of the platform format" : "no version of the platform format")}, and this compiler reads version {Version}.",
                    $"Write \"https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/platform-{Version}.json\"", "E0835");
        }

        private string Name(JsonValue value)
        {
            string name = PlatformName("name", value);
            string folderName = Path.GetFileName(folder);
            if (name != folderName && !anyFolder)
                throw new CompileError(value.Pos, $"The platform is named '{name}', and its package's folder '{folderName}'.", $"Write \"name\": \"{folderName}\", or rename the folder", "E0843");
            return name;
        }

        private static (string? Name, byte[] Bytes) Header(JsonValue value)
        {
            Expect("header", value, JsonKind.Object, "an object with 'name' and 'bytes'");
            string? name = null;
            byte[] bytes = [];
            foreach (var (field, pos, item) in value.Fields)
            {
                if (field == "name") name = String("header.name", item);
                else if (field == "bytes")
                {
                    Expect("header.bytes", item, JsonKind.Array, "a list of bytes");
                    bytes = [.. item.Items.Select(Byte)];
                }
                else throw new CompileError(pos, $"The header has no field '{field}'.", "Use 'name' or 'bytes'", "E0839");
            }
            return (name, bytes);
        }

        private static byte Byte(JsonValue value)
        {
            if (Numbers(value) is not [var b] || b > 0xFF)
                throw new CompileError(value.Pos, $"A byte is a string of one number from 0 to 255, and this is {Shown(value)}.", "Write it as \"$0B\", \"11\" or \"0b1011\"", "E0837");
            return (byte)b;
        }

        /// <summary>
        /// The numbers of a string of Grousy number literals (spec 2.1: decimal, <c>$</c> hex, <c>0b</c> binary, with <c>_</c>),
        /// read by the lexer's rule: one number, or two joined by <c>..=</c> (a range); null for anything else.
        /// </summary>
        private static long[]? Numbers(JsonValue value)
        {
            if (value.Kind != JsonKind.String) return null;
            List<Token> tokens;
            try { tokens = Lexer.Tokenize(value.Text); }
            catch (CompileError) { return null; }
            return tokens.Where(t => t.Kind is not (TokenKind.Newline or TokenKind.Eof)).ToList() switch
            {
                [{ Kind: TokenKind.Number } n] => [n.Value],
                [{ Kind: TokenKind.Number } first, { Kind: TokenKind.DotDotEq }, { Kind: TokenKind.Number } last] => [first.Value, last.Value],
                _ => null,
            };
        }

        /// <summary>A value as an error shows it: a string in quotes, else its kind.</summary>
        private static string Shown(JsonValue value) => value.Kind == JsonKind.String ? $"\"{value.Text}\"" : value.Describe;

        /// <summary>Whether <paramref name="place"/> is a range, two numbers joined by <c>..=</c>.</summary>
        private static bool IsRange(string place) => Numbers(new JsonValue(JsonKind.String, default) { Text = place }) is [_, _];

        private void Memory(JsonValue value)
        {
            Expect("memory", value, JsonKind.Object, "an object from each kind of memory to its ranges");
            foreach (var (kind, pos, ranges) in value.Fields)
            {
                if (!MemoryKinds.Contains(kind))
                {
                    errors.Add(new CompileError(pos, $"A platform's map has no kind '{kind}'.", $"Use {List(MemoryKinds)}", "E0834"));
                    continue;
                }
                Try(() =>
                {
                    Expect(kind, ranges, JsonKind.Array, "a list of ranges");
                    _memory[kind] = [.. ranges.Items.Select(Range)];
                });
            }
        }

        /// <summary>The program area is one range from the load address; a platform whose code is in ROM (the NES) gives its variables' <c>ram</c> instead.</summary>
        private void CheckProgram(JsonValue memory, int load)
        {
            var program = _memory.GetValueOrDefault("program");
            var pos = memory.Fields.Where(f => f.Name == "program").Select(f => f.NamePos).DefaultIfEmpty(memory.Pos).First();
            if (program is null && !_memory.ContainsKey("ram"))
                throw new CompileError(memory.Pos, "The map has neither 'program' nor 'ram': the compiler has nowhere to put the variables.", "Add \"program\": [ \"first..=last\" ], from the load address", "E0838");
            if (program is not null && (program.Length != 1 || program[0].First != load))
                throw new CompileError(pos, $"'program' is one range that starts at the load address, ${load:X4}.", $"Write \"program\": [ \"${load:X4}..=last\" ]", "E0844");
        }

        private static (int First, int Last) Range(JsonValue value)
        {
            if (Numbers(value) is not [var low, var high] || high > 0xFFFF)
                throw new CompileError(value.Pos, $"A range in platform.json is a string of two addresses, \"first..=last\", and this is {Shown(value)}.", "Write it as \"$C000..=$CFFF\" or \"49152..=53247\"", "E0831");
            int first = (int)low, last = (int)high;
            if (first > last)
                throw new CompileError(value.Pos, $"The range \"{value.Text}\" ends before it starts.", "Write the lower address first", "E0845");
            return (first, last);
        }

        private static int Address(string field, JsonValue value)
        {
            if (Numbers(value) is not [var address] || address > 0xFFFF)
                throw new CompileError(value.Pos, $"'{field}' is an address, a string of one number from 0 to $FFFF, and this is {Shown(value)}.", "Write it as \"$0801\" or \"2049\"", "E0830");
            return (int)address;
        }

        private static (PluginName Writer, string Extension) File(string field, JsonValue value)
        {
            Expect(field, value, JsonKind.Object, "an object with 'writer' and 'extension'");
            PluginName? writer = null;
            string? extension = null;
            foreach (var (name, pos, item) in value.Fields)
            {
                if (name == "writer") writer = new PluginName($"{field}.writer", String($"{field}.writer", item), item.Pos);
                else if (name == "extension") extension = String($"{field}.extension", item);
                else throw new CompileError(pos, $"'{field}' has no field '{name}'.", "Use 'writer' or 'extension'", "E0840");
            }
            if (writer is null || extension is null)
                throw new CompileError(value.Pos, $"'{field}' names its writer and its extension.", $"Write \"{field}\": {{ \"writer\": \"prg\", \"extension\": \".prg\" }}", "E0842");
            return (writer, extension);
        }

        /// <summary>A platform's name in <paramref name="field"/>, which follows the rule for platform names.</summary>
        private static string PlatformName(string field, JsonValue value)
        {
            string name = String(field, value);
            if (!NamePattern().IsMatch(name))
                throw new CompileError(value.Pos, $"'{name}' is not a platform name.", "Use a lowercase letter, then lowercase letters, digits, '_' and '-'", "E0833");
            return name;
        }

        /// <summary><c>extends</c>: the platform whose library this package's extends, by name (decision 2026-12-15).</summary>
        private static string Extends(JsonValue value, string? own)
        {
            string parent = PlatformName("extends", value);
            if (parent == own)
                throw new CompileError(value.Pos, $"The package '{parent}' extends itself.", "Remove \"extends\", or name the platform whose library this package adds to", "E0906");
            return parent;
        }

        /// <summary>Without the platform's <c>file</c>, every program is a board's: there are boards, and each names its writer.</summary>
        private void CheckBoardFiles(JsonValue? value, IReadOnlyList<Board>? boards)
        {
            if (value is null)
                throw new CompileError(_root, "platform.json has no 'file' and no 'boards', so a program has no file to be written to.", "Add \"file\", the program file's writer and extension, or boards that name theirs", "E0923");
            foreach (var board in boards ?? [])
                if (board.Writer is null)
                    throw new CompileError(value.Pos, $"The board '{board.Name}' names no writer, and the platform has no 'file' of its own.", $"Add \"file\": {{ \"writer\": ..., \"extension\": ... }} to the board '{board.Name}'", "E0924");
        }

        /// <summary>
        /// <c>startupUses</c> (provisional, question 257): from a bool parameter of the startup file to the names and modules whose use makes
        /// it true. Whether they are there is found when the packages it extends are known (<see cref="CheckStartupUses"/>).
        /// </summary>
        private static Dictionary<string, (IReadOnlyList<(string Name, SourcePos Pos)> Names, SourcePos Pos)> StartupUses(JsonValue value)
        {
            Expect("startupUses", value, JsonKind.Object, "an object from a parameter of the startup file to a list of names");
            var all = new Dictionary<string, (IReadOnlyList<(string, SourcePos)>, SourcePos)>();
            foreach (var (parameter, pos, names) in value.Fields)
            {
                Expect($"startupUses.{parameter}", names, JsonKind.Array, "a list of names, each 'module' or 'module.name'");
                all[parameter] = ([.. names.Items.Select(n => (String($"startupUses.{parameter}", n), n.Pos))], pos);
            }
            return all;
        }

        /// <summary>
        /// A startup or per-bank file (spec 12.2, "Startup files"): a <c>.grousy</c> file's name, in the package's folder or a
        /// parent's. Whether it is there is found when a build loads it (E0922).
        /// </summary>
        private static string SourceFileName(string at, JsonValue value)
        {
            string name = String(at, value);
            if (Path.GetFileName(name) != name || !name.EndsWith(".grousy", StringComparison.Ordinal))
                throw new CompileError(value.Pos, $"'{at}' names a source file in the package's folder, and '{name}' is not a .grousy file's name.", "Write the file's name alone, such as \"startup.grousy\"", "E0919");
            return name;
        }

        /// <summary>The package's plug-in: a DLL's file name, in the package's folder (decision 2026-12-16, question 239).</summary>
        private PluginName Plugin(JsonValue value)
        {
            string name = String("plugin", value);
            if (Path.GetFileName(name) != name || !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                throw new CompileError(value.Pos, $"'plugin' names a DLL in the package's folder, and '{name}' is not a DLL's file name.", "Write the file's name alone, such as \"vic20.dll\"", "E0879");
            // Whether the file is there is found when it loads (E0876): a package's folder is read and checked before its DLL is built.
            return new PluginName("plugin", Path.Combine(folder, name), value.Pos);
        }

        private static RunSection Run(JsonValue value)
        {
            Expect("run", value, JsonKind.Object, "an object");
            var run = new RunSection();
            foreach (var (name, pos, item) in value.Fields)
            {
                if (name == "devices") run = run with { Devices = new PluginName("run.devices", String("run.devices", item), item.Pos) };
                else if (name == "start") run = run with { Start = Bytes("run.start", item) };
                else if (name == "idle") run = run with { Idle = Bytes("run.idle", item) };
                else if (name == "help") run = RunHelp(item, run);
                else if (name == "screen") run = run with { Screen = Screen(item) };
                else if (name == "console") run = run with { Console = Console(item) };
                else if (name == "routines") run = run with { Routines = Routines(item) };
                else if (name == "load") run = run with { LoadsFile = Choice("run.load", item, LoadKinds) };
                else if (name == "startupCallsRom") run = run with { StartupCallsRom = Bool("run.startupCallsRom", item) };
                else throw NoField("run", pos, name, "'devices', 'load', 'startupCallsRom', 'start', 'idle', 'screen', 'console', 'routines' or 'help'");
            }
            if (run.Console is not null && run.Screen is null)
                throw new CompileError(value.Fields.First(f => f.Name == "console").NamePos, "'run.console' prints to the text screen, and 'run' has no 'screen'.", "Add \"screen\" to 'run'", "E0869");
            return run;
        }

        /// <summary>
        /// The ROM routines: an object from each routine's address to <c>{ "routine": name, ... }</c>, with <c>name</c> and
        /// <c>note</c> for the help, and the settings a routine may take: <c>set</c>, registers and flags to numbers;
        /// <c>write</c>, memory as <c>start</c>'s; <c>message</c>, why the run stops. Which routine the name is, and so which
        /// settings it takes, is known only from the plug-ins, which a run loads (<see cref="RoutineSettings"/>).
        /// </summary>
        private static List<RunRoutine> Routines(JsonValue value)
        {
            Expect("run.routines", value, JsonKind.Object, "an object from addresses to routines");
            var list = new List<RunRoutine>();
            foreach (var (place, pos, item) in value.Fields)
            {
                string field = $"run.routines.{place}";
                int address = Address("run.routines", new JsonValue(JsonKind.String, pos) { Text = place });
                Expect(field, item, JsonKind.Object, "an object with 'routine'");
                if (item.Fields.FirstOrDefault(f => f.Name == "routine") is not { Value: { } named })
                    throw Missing(field, item.Pos, "routine");
                var routine = new RunRoutine(address, String($"{field}.routine", named)) { At = named.Pos, Pos = item.Pos };
                string[] fields = ["routine", "name", "note", .. RoutineSettingNames];
                var given = new List<(string, SourcePos)>();
                foreach (var (name, namePos, setting) in item.Fields)
                {
                    if (RoutineSettingNames.Contains(name)) given.Add((name, namePos));
                    routine = name switch
                    {
                        _ when !fields.Contains(name) => throw NoField(field, namePos, name, List(fields)),
                        "routine" => routine,
                        "name" => routine with { Name = String($"{field}.name", setting) },
                        "note" => routine with { Note = String($"{field}.note", setting) },
                        "message" => routine with { Message = String($"{field}.message", setting) },
                        "write" => routine with { Write = Bytes($"{field}.write", setting) },
                        _ => routine with { Set = Registers($"{field}.set", setting) },
                    };
                }
                list.Add(routine with { Given = given });
            }
            return list;
        }

        /// <summary>The settings a routine may take beyond <c>routine</c>, <c>name</c> and <c>note</c>.</summary>
        private static readonly string[] RoutineSettingNames = ["set", "write", "message"];

        /// <summary>The registers and flags that <c>set</c> may give: a register a byte, a flag 0 or 1.</summary>
        private static readonly string[] SetRegisters = ["A", "X", "Y", "N", "V", "D", "I", "Z", "C"];

        /// <summary>
        /// The checks of the routines at <paramref name="run"/>'s addresses against the routines the plug-ins provide
        /// (<paramref name="library"/>), made when a run binds them: each name is one of them, it is given only the settings it
        /// takes and those it requires, and a routine that prints has a console to print on.
        /// </summary>
        internal static void CheckRoutines(RunSection run, IReadOnlyDictionary<string, Grousy.Plugins.IRomRoutine> library)
        {
            foreach (var routine in run.Routines)
            {
                string field = $"run.routines.${routine.Address:X4}";
                if (!library.TryGetValue(routine.Routine, out var kind))
                    throw new CompileError(routine.At, $"Unknown {field}.routine '{routine.Routine}'.", $"Use {List(library.Keys)}", "E0878");
                if (routine.Given.FirstOrDefault(g => !kind.Settings.Contains(g.Name)) is { Name: not null } extra)
                    throw NoField(field, extra.At, extra.Name, List(["routine", "name", "note", .. kind.Settings]));
                if (kind.Required.FirstOrDefault(r => !routine.Given.Any(g => g.Name == r)) is { } missing)
                    throw Missing(field, routine.Pos, missing);
                if (kind.Prints && run.Console is null)
                    throw new CompileError(routine.At, $"The routine '{routine.Routine}' at ${routine.Address:X4} prints to the text console, and 'run' has no 'console'.", "Add \"console\" to 'run'", "E0875");
            }
        }

        /// <summary>Registers to bytes, as number strings, and flags to 0 or 1, as JSON numbers.</summary>
        private static List<(string, byte)> Registers(string field, JsonValue value)
        {
            Expect(field, value, JsonKind.Object, "an object from registers and flags to numbers");
            var set = new List<(string, byte)>();
            foreach (var (name, pos, number) in value.Fields)
            {
                if (!SetRegisters.Contains(name)) throw NoField(field, pos, name, List(SetRegisters));
                // A register is a byte, a number string; a flag is the JSON number 0 or 1.
                set.Add((name, "AXY".Contains(name) ? Byte(number) : (byte)Number($"{field}.{name}", number, 0, 1)));
            }
            return set;
        }

        private static CompileError Missing(string field, SourcePos pos, string missing) =>
            new(pos, $"'{field}' needs '{missing}'.", $"Add \"{missing}\"", "E0874");

        /// <summary><c>run.load</c>: the image at its load address, or the whole file at the platform's.</summary>
        private static readonly Dictionary<string, bool> LoadKinds = new() { ["image"] = false, ["file"] = true };

        /// <summary>The names of <c>run.console.controls</c>' actions.</summary>
        private static readonly Dictionary<string, ConsoleControl> Controls = Enum.GetValues<ConsoleControl>()
            .ToDictionary(c => char.ToLowerInvariant(c.ToString()[0]) + c.ToString()[1..]);

        /// <summary>
        /// The text console (<see cref="RunConsole"/>): <c>cursor</c> (<c>row</c>, <c>column</c>, <c>columnHigh</c>,
        /// <c>line</c>), <c>window</c> (<c>left</c>, <c>right</c> or <c>width</c>, <c>top</c>, <c>bottom</c>),
        /// <c>rowsWrap</c>, <c>blank</c>, <c>mask</c> (<c>address</c>, <c>from</c>), <c>color</c> (<c>from</c>, <c>to</c>),
        /// <c>controls</c> (a code to an action) and <c>codes</c> (a code or a range of codes to the first screen code).
        /// </summary>
        private static RunConsole Console(JsonValue value)
        {
            Expect("run.console", value, JsonKind.Object, "an object");
            Dictionary<string, int> cursor = [], window = [];
            bool rowsWrap = false;
            byte? blank = null;
            (int, int)? mask = null, color = null;
            var controls = new Dictionary<int, ConsoleControl>();
            var codes = Enumerable.Repeat(-1, 256).ToArray();
            void Taken(int code, SourcePos pos)
            {
                if (codes[code] >= 0 || controls.ContainsKey(code))
                    throw new CompileError(pos, $"'run.console' gives code ${code:X2} twice.", "Remove one of them", "E0870");
            }
            foreach (var (name, pos, item) in value.Fields)
            {
                switch (name)
                {
                    case "cursor": cursor = Addresses("run.console.cursor", item, ["row", "column", "columnHigh", "line"], ["row", "column"]); break;
                    case "window":
                        window = Addresses("run.console.window", item, ["left", "right", "width", "top", "bottom"], []);
                        if (window.ContainsKey("right") && window.ContainsKey("width"))
                            throw new CompileError(item.Pos, "'run.console.window' gives its right edge twice, as 'right' and as 'width'.", "Remove one of them", "E0871");
                        break;
                    case "rowsWrap": rowsWrap = Bool("run.console.rowsWrap", item); break;
                    case "blank": blank = Byte(item); break;
                    case "mask":
                    {
                        var m = Addresses("run.console.mask", item, ["address", "from"], ["address", "from"]);
                        mask = (m["address"], m["from"]);
                        break;
                    }
                    case "color":
                    {
                        var c = Addresses("run.console.color", item, ["from", "to"], ["from", "to"]);
                        color = (c["from"], c["to"]);
                        break;
                    }
                    case "controls":
                        Expect("run.console.controls", item, JsonKind.Object, "an object from codes to actions");
                        foreach (var (code, codePos, action) in item.Fields)
                        {
                            int c = Byte(new JsonValue(JsonKind.String, codePos) { Text = code });
                            Taken(c, codePos);
                            controls[c] = Choice("run.console.controls action", action, Controls);
                        }
                        break;
                    case "codes":
                        Expect("run.console.codes", item, JsonKind.Object, "an object from codes to screen codes");
                        foreach (var (place, codePos, first) in item.Fields)
                        {
                            var key = new JsonValue(JsonKind.String, codePos) { Text = place };
                            var (from, to) = IsRange(place) ? Range(key) : (Byte(key), Byte(key));
                            if (to > 0xFF) Byte(new JsonValue(JsonKind.String, codePos) { Text = $"${to:X}" });
                            int screen = Byte(first);
                            if (screen + to - from > 0xFF)
                                throw new CompileError(first.Pos, $"The screen codes for \"{place}\" go past $FF: {to - from + 1} from ${screen:X2}.", "Write a lower first screen code, or a shorter range", "E0873");
                            for (int c = from; c <= to; c++)
                            {
                                Taken(c, codePos);
                                codes[c] = screen + c - from;
                            }
                        }
                        break;
                    default: throw NoField("run.console", pos, name, "'cursor', 'window', 'rowsWrap', 'blank', 'mask', 'color', 'controls' or 'codes'");
                }
            }
            if (cursor.Count == 0 || blank is null)
                throw new CompileError(value.Pos, "'run.console' gives the cursor's bytes and the blank screen code.", "Add \"cursor\" and \"blank\"", "E0872");
            return new RunConsole
            {
                Row = cursor["row"], Column = cursor["column"], ColumnHigh = Get(cursor, "columnHigh"), Line = Get(cursor, "line"),
                Left = Get(window, "left"), Right = Get(window, "right"), Width = Get(window, "width"), Top = Get(window, "top"), Bottom = Get(window, "bottom"),
                RowsWrap = rowsWrap, Blank = blank.Value, Mask = mask, Color = color, Controls = controls, Codes = codes,
            };

            static int? Get(Dictionary<string, int> fields, string name) => fields.TryGetValue(name, out var v) ? v : null;
        }

        /// <summary>An object of <paramref name="names"/>, each an address; <paramref name="required"/> must be there.</summary>
        private static Dictionary<string, int> Addresses(string field, JsonValue value, string[] names, string[] required)
        {
            Expect(field, value, JsonKind.Object, "an object");
            var found = new Dictionary<string, int>();
            foreach (var (name, pos, item) in value.Fields)
            {
                if (!names.Contains(name)) throw NoField(field, pos, name, List(names));
                found[name] = Address($"{field}.{name}", item);
            }
            if (required.FirstOrDefault(r => !found.ContainsKey(r)) is { } missing)
                throw Missing(field, value.Pos, missing);
            return found;
        }

        /// <summary>
        /// Memory as an object from places to bytes: an address or a range to one byte (the range filled with it), or an
        /// address to a list of bytes, written from there.
        /// </summary>
        private static List<MemoryBytes> Bytes(string field, JsonValue value)
        {
            Expect(field, value, JsonKind.Object, "an object from addresses and ranges to bytes");
            var list = new List<MemoryBytes>();
            foreach (var (place, pos, item) in value.Fields)
            {
                var key = new JsonValue(JsonKind.String, pos) { Text = place };
                bool range = IsRange(place);
                if (!range && Numbers(key) is not [_])
                    throw new CompileError(pos, $"A place in '{field}' is an address or a range, and this is \"{place}\".", "Write it as \"$0400\" or \"$0400..=$07E7\"", "E0863");
                var (first, last) = range ? Range(key) : (Address(field, key), -1);
                if (item.Kind == JsonKind.Array)
                {
                    if (range)
                        throw new CompileError(pos, $"A list of bytes in '{field}' goes at an address, and \"{place}\" is a range.", $"Write \"${first:X4}\" for the list, or one byte for the range", "E0862");
                    list.Add(new(first, [.. item.Items.Select(Byte)]));
                }
                else
                {
                    byte b = Byte(item);
                    list.Add(new(first, [.. Enumerable.Repeat(b, range ? last - first + 1 : 1)]));
                }
            }
            return list;
        }

        private static RunSection RunHelp(JsonValue value, RunSection run)
        {
            Expect("run.help", value, JsonKind.Object, "an object with 'screen', 'idle', 'unmodelled' and 'devices'");
            foreach (var (name, pos, item) in value.Fields)
            {
                string text = String($"run.help.{name}", item);
                run = name switch
                {
                    "screen" => run with { ScreenHelp = text },
                    "idle" => run with { IdleHelp = text },
                    "unmodelled" => run with { Unmodelled = text },
                    "devices" => run with { DevicesHelp = text },
                    _ => throw NoField("run.help", pos, name, "'screen', 'idle', 'unmodelled' or 'devices'"),
                };
            }
            return run;
        }

        /// <summary>An unknown field in the run section, or in one of its objects.</summary>
        private static CompileError NoField(string where, SourcePos pos, string name, string choices) =>
            new(pos, $"'{where}' has no field '{name}'.", $"Use {choices}", "E0841");

        /// <summary>
        /// The text screen that <c>--screen</c> reads: at an <c>address</c>, or at the address a <c>pointer</c> holds when the
        /// run ends (the Atari's SAVMSC); its <c>columns</c> and <c>rows</c>; <c>rowAddresses</c> when rows do not follow each
        /// other (the Apple II's); and <c>chars</c>, from a screen code to a string of the characters of that code and the
        /// ones after it. Other codes show as '#'.
        /// </summary>
        private static RunScreen Screen(JsonValue value)
        {
            Expect("run.screen", value, JsonKind.Object, "an object with 'address', 'columns', 'rows' and 'chars'");
            int? address = null;
            bool pointer = false;
            int columns = 0, rows = 0;
            int[]? rowAddresses = null;
            var chars = Enumerable.Repeat('#', 256).ToArray();
            foreach (var (name, pos, item) in value.Fields)
            {
                switch (name)
                {
                    case "address" or "pointer": address = Address($"run.screen.{name}", item); pointer = name == "pointer"; break;
                    case "columns": columns = Number("run.screen.columns", item, 1, 255); break;
                    case "rows": rows = Number("run.screen.rows", item, 1, 255); break;
                    case "rowAddresses":
                        Expect("run.screen.rowAddresses", item, JsonKind.Array, "a list of addresses");
                        rowAddresses = [.. item.Items.Select(i => Address("run.screen.rowAddresses", i))];
                        break;
                    case "chars":
                        Expect("run.screen.chars", item, JsonKind.Object, "an object from screen codes to characters");
                        foreach (var (code, codePos, text) in item.Fields)
                        {
                            int first = Byte(new JsonValue(JsonKind.String, codePos) { Text = code });
                            string s = String("run.screen.chars", text);
                            if (first + s.Length > 256)
                                throw new CompileError(text.Pos, $"The characters from screen code {code} go past $FF: {s.Length} from ${first:X2}.", $"Remove the last {first + s.Length - 256}", "E0865");
                            s.CopyTo(0, chars, first, s.Length);
                        }
                        break;
                    default: throw NoField("run.screen", pos, name, "'address', 'pointer', 'columns', 'rows', 'rowAddresses' or 'chars'");
                }
            }
            if (address is null || columns == 0 || rows == 0)
                throw new CompileError(value.Pos, "'run.screen' gives the screen's address (or a pointer to it), its columns and its rows.", "Add \"address\", \"columns\" and \"rows\"", "E0866");
            if (rowAddresses is not null && rowAddresses.Length != rows)
                throw new CompileError(value.Pos, $"'run.screen.rowAddresses' has {rowAddresses.Length} addresses, and the screen {rows} rows.", "Write an address for each row", "E0867");
            return new RunScreen(address.Value, pointer, columns, rows, rowAddresses, chars);
        }

        private static int Number(string field, JsonValue value, int min, int max)
        {
            Expect(field, value, JsonKind.Number, "a number");
            if (!int.TryParse(value.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < min || n > max)
                throw new CompileError(value.Pos, $"'{field}' is a whole number from {min} to {max}, and this is {value.Text}.", $"Write a number from {min} to {max}", "E0868");
            return n;
        }

        private static T Choice<T>(string field, JsonValue value, IReadOnlyDictionary<string, T> choices)
        {
            string name = String(field, value);
            return choices.TryGetValue(name, out var found) ? found
                : throw new CompileError(value.Pos, $"Unknown {field} '{name}'.", $"Use {List(choices.Keys)}", "E0832");
        }

        private static bool Bool(string field, JsonValue value)
        {
            if (value.Kind is not (JsonKind.True or JsonKind.False))
                throw new CompileError(value.Pos, $"'{field}' is {value.Describe}, and it must be true or false.", "Write true or false", "E0829");
            return value.Kind == JsonKind.True;
        }

        private static string String(string field, JsonValue value)
        {
            Expect(field, value, JsonKind.String, "a string");
            return value.Text;
        }

        private static void Expect(string field, JsonValue value, JsonKind kind, string what)
        {
            if (value.Kind != kind)
                throw new CompileError(value.Pos, $"'{field}' is {value.Describe}, and it must be {what}.", $"Write {what} there", "E0846");
        }
    }
}
