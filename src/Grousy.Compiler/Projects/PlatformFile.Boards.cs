using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Projects;

/// <summary>
/// <c>platform.json</c>'s <c>boards</c> (decision 2026-12-15, "boards in platform.json"): an object from each board's
/// name to the board, the default first.
/// </summary>
internal static partial class PlatformFile
{
    private static readonly string[] BoardFields = ["title", "rom", "program", "joinRom", "banks", "variables", "ram", "zeropage", "module", "options", "required", "startup", "eachBank", "vectors", "file", "run", "rules"];

    private sealed partial class Reader
    {
        /// <summary>The boards; a board with an error is left out, and its errors are reported.</summary>
        private IReadOnlyList<Board> Boards(JsonValue value)
        {
            if (value.Kind != JsonKind.Object)
            {
                Try(() => Expect("boards", value, JsonKind.Object, "an object from each board's name to the board"));
                return [];
            }
            var boards = new List<Board>();
            foreach (var (name, _, item) in value.Fields)
                if (Try(() => Board(name, item)) is { } board) boards.Add(board);
            return boards;
        }

        private static AddressRange BoardRange(JsonValue value)
        {
            var (first, last) = Range(value);
            return new AddressRange(first, last);
        }

        private Board Board(string name, JsonValue value)
        {
            string at = $"boards.{name}";
            Expect(at, value, JsonKind.Object, "an object with the board's fields");
            if (!NamePattern().IsMatch(name))
                throw new CompileError(value.Pos, $"'{name}' is not a board name.", "Use a lowercase letter, then lowercase letters, digits, '_' and '-'", "E0882");
            var fields = new Dictionary<string, JsonValue>();
            foreach (var (field, pos, item) in value.Fields)
            {
                if (!BoardFields.Contains(field)) throw NoBoardField(at, pos, field, List(BoardFields));
                fields[field] = item;
            }
            bool inRam = fields.TryGetValue("program", out var program);
            if (!fields.TryGetValue(inRam ? "program" : "rom", out var rom))
                throw new CompileError(value.Pos, $"The board '{name}' has no 'rom' and no 'program': the compiler has nowhere to put the program.", "Add \"rom\": [ \"first..=last\" ], the ROM the program fills", "E0883");
            Expect($"{at}.{(inRam ? "program" : "rom")}", rom, JsonKind.Array, "a list of ranges");
            if (rom.Items.Count == 0)
                throw new CompileError(rom.Pos, $"'{at}.{(inRam ? "program" : "rom")}' lists no range: the compiler has nowhere to put the program.", $"Add \"first..=last\", the {(inRam ? "RAM the program runs in" : "ROM the program fills")}", "E0934");
            var windows = fields.TryGetValue("banks", out var banks) ? Banks(at, banks) : [];
            if (inRam) CheckProgramInRam(at, program!, value, windows.Count);
            var (head, tail, eachBankFile) = fields.TryGetValue("eachBank", out var each) ? EachBank(at, each, windows.Count, inRam) : (0, 0, null);
            var (vectorDefault, requiredVectors) = fields.TryGetValue("vectors", out var vectors) ? Vectors(at, vectors) : (null, []);
            var groups = fields.TryGetValue("options", out var options) ? Options(at, options) : [];
            if (fields.TryGetValue("required", out var required)) groups = RequiredGroups(at, required, groups);
            var (register, runStart) = fields.TryGetValue("run", out var run) ? BoardRun(at, run, windows.Count > 0, inRam ? 1 : rom.Items.Count) : ((BankRun?)null, []);
            var (writer, extension, settings) = fields.TryGetValue("file", out var file) ? BoardFile(at, file) : (null, null, new Dictionary<string, int>());
            return new Board
            {
                Name = name,
                Title = fields.TryGetValue("title", out var title) ? String($"{at}.title", title) : null,
                CodeAreas = inRam ? [] : [.. rom.Items.Select(BoardRange)],
                Program = inRam ? [.. rom.Items.Select(BoardRange)] : [],
                JoinRom = fields.TryGetValue("joinRom", out var join) && Bool($"{at}.joinRom", join),
                BankWindows = windows,
                BankModule = fields.TryGetValue("module", out var module) ? String($"{at}.module", module) : null,
                Variables = fields.TryGetValue("variables", out var variables) ? ForEachSize($"{at}.variables", variables, rom.Items.Count, BoardRange) : [],
                WorkRam = fields.TryGetValue("ram", out var ram) ? BoardRange(ram) : null,
                ZeroPage = fields.TryGetValue("zeropage", out var zeroPage) ? ZeroPage($"{at}.zeropage", zeroPage) : null,
                Options = groups,
                BankHead = head, BankTail = tail,
                Writer = writer, FileExtension = extension, FileSettings = settings,
                Rules = fields.TryGetValue("rules", out var rules) ? Rules(at, rules) : new BoardRules(),
                Startup = fields.TryGetValue("startup", out var startup) ? SourceFileName($"{at}.startup", startup) : null,
                EachBankFile = eachBankFile,
                VectorDefault = vectorDefault, RequiredVectors = requiredVectors,
                Run = register, RunStart = runStart,
            };
        }

        /// <summary>
        /// A board whose program runs from RAM (<c>program</c>): the program is in the banks of its one window, which a startup file copies
        /// it from, and the fields about a program in ROM have no meaning.
        /// </summary>
        private static void CheckProgramInRam(string at, JsonValue program, JsonValue board, int windows)
        {
            foreach (var (field, pos, _) in board.Fields)
                if (field is "rom" or "joinRom" or "variables" or "ram" or "vectors")
                    throw new CompileError(pos, $"'{at}' gives 'program', the RAM that the program runs in with its variables, and '{field}', which is for a program in ROM.", "Remove one of them", "E1026");
            if (windows != 1 || !board.Fields.Any(f => f.Name == "startup"))
                throw new CompileError(program.Pos, $"'{at}.program' is RAM that the board's startup file copies the program to, from the banks of the board's one bank window.", "Add \"banks\", one window, and \"startup\"", "E1027");
        }

        /// <summary>
        /// A field whose value may depend on the image's size (<c>variables</c>, <c>run.start</c>): one value, or a list with one
        /// for an image of one ROM area, of two, and so on, at most as many as the board has.
        /// </summary>
        private static List<T> ForEachSize<T>(string at, JsonValue value, int areas, Func<JsonValue, T> read)
        {
            if (value.Kind != JsonKind.Array) return [read(value)];
            if (value.Items.Count == 0 || value.Items.Count > areas)
                throw new CompileError(value.Pos, $"'{at}' lists {GrousyCompiler.Plural(value.Items.Count, "value", "values")}, one for each size of the image, and the board's 'rom' gives {GrousyCompiler.Plural(areas, "size", "sizes")}.",
                    "Write one value for every size, or a list with one for the first area of 'rom', one for the first two, and so on", "E1015");
            return [.. value.Items.Select(read)];
        }

        /// <summary><c>zeropage</c>: a list of ranges in $00-$FF, which replaces the platform's with the board in the machine.</summary>
        private static List<AddressRange> ZeroPage(string at, JsonValue value)
        {
            Expect(at, value, JsonKind.Array, "a list of ranges");
            List<AddressRange> ranges = [.. value.Items.Select(BoardRange)];
            int beyond = ranges.FindIndex(r => r.Last > 0xFF);
            return beyond < 0 ? ranges
                : throw new CompileError(value.Items[beyond].Pos, $"'{at}' gives zero page, $00-$FF, and {ranges[beyond]} is not in it.", "Use addresses below $100", "E1025");
        }

        /// <summary>A board of a platform with program files says where its variables go: after the code, as a program file's, is ROM.</summary>
        private static void CheckBoardVariables(JsonValue value, IReadOnlyList<Board> boards)
        {
            foreach (var (name, _, item) in value.Fields)
                if (boards.Any(b => b.Name == name && !b.InRamMachine && !b.RunsFromRam))
                    throw new CompileError(item.Pos, $"The board '{name}' has no 'variables': a program file's variables follow its code, which on the board is in ROM.",
                        "Add \"variables\": \"first..=last\", the machine's RAM that is free with the board in it", "E1014");
        }

        /// <summary>An unknown field in a board, or in one of its objects.</summary>
        private static CompileError NoBoardField(string where, SourcePos pos, string name, string choices) =>
            new(pos, $"'{where}' has no field '{name}'.", $"Use {choices}", "E0884");

        /// <summary><c>banks</c>: one bank window or a list of them, which do not overlap.</summary>
        private static List<BoardWindow> Banks(string at, JsonValue value)
        {
            if (value.Kind != JsonKind.Array) return [Window(at, value)];
            if (value.Items.Count == 0)
                throw new CompileError(value.Pos, $"'{at}.banks' lists no bank window.", "Add { \"area\": \"first..=last\", \"max\": 16 }, or remove \"banks\"", "E0933");
            var windows = new List<BoardWindow>();
            foreach (var item in value.Items)
            {
                var window = Window(at, item);
                if (windows.FirstOrDefault(w => w.Area.Overlaps(window.Area)) is { } other)
                    throw new CompileError(item.Pos, $"Two bank windows of '{at}.banks' overlap: {other.Area} and {window.Area}.", "Give each window its own addresses", "E0930");
                windows.Add(window);
            }
            return windows;
        }

        /// <summary>
        /// A bank window: its addresses (<c>area</c>), the most banks of its size an image may have (<c>max</c>), the fixed area's included,
        /// and the fewest (<c>min</c>).
        /// </summary>
        private static BoardWindow Window(string at, JsonValue value)
        {
            Expect($"{at}.banks", value, JsonKind.Object, "an object with 'area' and 'max', or a list of them");
            AddressRange? area = null;
            int max = 0, min = 1;
            foreach (var (field, pos, item) in value.Fields)
            {
                if (field == "area") area = BoardRange(item);
                else if (field == "max") max = Number($"{at}.banks.max", item, 2, 256);
                else if (field == "min") min = Number($"{at}.banks.min", item, 1, 256);
                else throw NoBoardField($"{at}.banks", pos, field, "'area', 'max' or 'min'");
            }
            if (area is null || max == 0)
                throw new CompileError(value.Pos, $"'{at}.banks' gives the bank window and the most banks an image may have.", "Add \"area\" and \"max\"", "E0885");
            if (min > max)
                throw new CompileError(value.Pos, $"'{at}.banks' gives {min} banks as the fewest an image has, and {max} as the most.", "Use a 'min' that is not above 'max'", "E1029");
            return new BoardWindow(area.Value, max) { Min = min };
        }

        /// <summary>
        /// <c>eachBank</c>: the last bytes of every bank (<c>last</c>, a count), or on a board whose program runs from RAM the first
        /// (<c>first</c>), and the file that fills them (<c>file</c>).
        /// </summary>
        private static (int First, int Last, string? File) EachBank(string at, JsonValue value, int windows, bool inRam)
        {
            Expect($"{at}.eachBank", value, JsonKind.Object, "an object with 'last' and 'file'");
            int last = 0, first = 0;
            string? file = null;
            foreach (var (field, pos, item) in value.Fields)
            {
                if (field == "last") last = Number($"{at}.eachBank.last", item, 1, 255);
                else if (field == "first") first = Number($"{at}.eachBank.first", item, 1, 255);
                else if (field == "file") file = SourceFileName($"{at}.eachBank.file", item);
                else throw NoBoardField($"{at}.eachBank", pos, field, "'last', 'first' or 'file'");
            }
            if (windows > 1)
                throw new CompileError(value.Pos, $"'{at}.eachBank' gives bytes at the end of every bank, and the board has {windows} bank windows: which of their banks the CPU could start in is not known.", "Remove \"eachBank\", or use one window", "E0931");
            if (windows == 0)
                throw new CompileError(value.Pos, $"'{at}.eachBank' gives bytes at the end of every bank, and the board has no 'banks'.", "Remove \"eachBank\", or add \"banks\"", "E0886");
            if (first > 0 && (last > 0 || !inRam))
                throw new CompileError(value.Pos, $"'{at}.eachBank.first' is for a board whose program runs from RAM ('program'), in place of 'last'.", "Use \"last\", the bytes at the end of every bank", "E1028");
            if (last == 0 && first == 0)
                throw new CompileError(value.Pos, $"'{at}.eachBank' gives how many bytes at the end of every bank the compiler fills.", "Add \"last\": 16, or the board's count", "E0894");
            return (first, last, file);
        }

        /// <summary>
        /// <c>vectors</c>: <c>default</c>, the function of the startup or per-bank file that an interrupt vector the program does
        /// not set points to; and <c>required</c>, the vectors that <c>data</c> must set (decision 2026-12-20, question 245).
        /// </summary>
        private static (string Default, List<string> Required) Vectors(string at, JsonValue value)
        {
            Expect($"{at}.vectors", value, JsonKind.Object, "an object with 'default' and 'required'");
            string? name = null;
            var required = new List<string>();
            foreach (var (field, pos, item) in value.Fields)
            {
                if (field == "default") name = String($"{at}.vectors.default", item);
                else if (field == "required")
                {
                    Expect($"{at}.vectors.required", item, JsonKind.Array, "a list of vectors");
                    foreach (var vector in item.Items)
                    {
                        string which = String($"{at}.vectors.required", vector);
                        if (!OutputBuild.Vectors.Any(v => v.Name == which))
                            throw new CompileError(vector.Pos, $"'{which}' is not a vector of the CPU.", $"Use {List(OutputBuild.Vectors.Select(v => v.Name))}", "E0932");
                        required.Add(which);
                    }
                }
                else throw NoBoardField($"{at}.vectors", pos, field, "'default' or 'required'");
            }
            return name is not null ? (name, required) : throw new CompileError(value.Pos, $"'{at}.vectors' names the function a vector the program does not set points to.", "Add \"default\": \"rti\", a function of the startup file", "E0920");
        }

        /// <summary>
        /// <c>run</c>: the bank register <c>grousy run</c> models, a plug-in's model by name (<c>"nes.mmc1"</c>) or one of the two
        /// data forms, <c>{ "write": range, "mask": byte }</c> or <c>{ "access": range }</c> (decision 2026-12-20, question 241 (f)).
        /// </summary>
        /// <remarks>
        /// The object may also give memory at the start of a run with the board (<c>start</c>, one for each size of the
        /// image); a board with only that has no register.
        /// </remarks>
        private static (BankRun? Register, List<List<MemoryBytes>> Start) BoardRun(string at, JsonValue value, bool hasBanks, int areas)
        {
            if (value.Kind == JsonKind.String) return (new BankRun { Model = new PluginName($"{at}.run", String($"{at}.run", value), value.Pos) }, []);
            Expect($"{at}.run", value, JsonKind.Object, "a model's name, or an object with 'write' and 'mask', or with 'access'");
            var run = new BankRun();
            bool mask = false;
            List<List<MemoryBytes>> start = [];
            foreach (var (field, pos, item) in value.Fields)
            {
                if (field == "write") run = run with { Write = BoardRange(item) };
                else if (field == "access") run = run with { Access = BoardRange(item) };
                else if (field == "mask") (run, mask) = (run with { Mask = Byte(item) }, true);
                else if (field == "start") start = ForEachSize($"{at}.run.start", item, areas, v => Bytes($"{at}.run.start", v));
                else throw NoBoardField($"{at}.run", pos, field, "'write', 'mask', 'access' or 'start'");
            }
            if (run.Write is null && run.Access is null && !mask && value.Fields.Count > 0) return (null, start);
            if (run.Write is null == run.Access is null || mask && run.Access is not null)
                throw new CompileError(value.Pos, $"'{at}.run' is one of two forms: a write to a range selects the bank written, under a mask, or an access to a range selects the bank its offset gives.",
                    "Write { \"write\": \"first..=last\", \"mask\": \"$0F\" } or { \"access\": \"first..=last\" }", "E0926");
            if (!hasBanks)
                throw new CompileError(value.Pos, $"'{at}.run' selects banks, and the board has no 'banks' to show them in.", "Add \"banks\", or remove \"run\"", "E0927");
            return (run, start);
        }

        /// <summary>
        /// <c>options</c>: an object from each group to an object from each option's name to the option, whose
        /// <c>settings</c> are the file writer's. Names are unique in a board, since a build lists names alone.
        /// </summary>
        private List<BoardOptionGroup> Options(string at, JsonValue value)
        {
            Expect($"{at}.options", value, JsonKind.Object, "an object from each group to its options");
            var groups = new List<BoardOptionGroup>();
            var seen = new HashSet<string>();
            foreach (var (group, _, options) in value.Fields)
            {
                Expect($"{at}.options.{group}", options, JsonKind.Object, "an object from each option's name to the option");
                var list = new List<BoardOption>();
                foreach (var (name, pos, option) in options.Fields)
                {
                    if (!seen.Add(name))
                        throw new CompileError(pos, $"The board has two options named '{name}', and a build names an option alone.", "Rename one of them", "E0887");
                    list.Add(Option($"{at}.options.{group}.{name}", name, group, option));
                }
                groups.Add(new BoardOptionGroup(group, list, Required: false));
            }
            return groups;
        }

        private BoardOption Option(string at, string name, string group, JsonValue value)
        {
            Expect(at, value, JsonKind.Object, "an object with 'settings' and 'parameters'");
            var settings = new Dictionary<string, int>();
            var parameters = new Dictionary<string, Dictionary<string, VariantParameter>>();
            foreach (var (field, pos, item) in value.Fields)
            {
                if (field == "settings") settings = Settings($"{at}.settings", item);
                else if (field == "parameters")
                    foreach (var (module, parameter, setting) in Parameters($"{at}.parameters", name, item))
                        (parameters.TryGetValue(module, out var set) ? set : parameters[module] = [])[parameter] = setting;
                else throw NoBoardField(at, pos, field, "'settings' or 'parameters'");
            }
            return new BoardOption(name, group, settings)
            {
                Parameters = parameters.ToDictionary(p => p.Key, p => (IReadOnlyDictionary<string, VariantParameter>)p.Value),
            };
        }

        /// <summary><c>required</c>: the groups a build must name an option of, since they have no default.</summary>
        private static List<BoardOptionGroup> RequiredGroups(string at, JsonValue value, List<BoardOptionGroup> groups)
        {
            Expect($"{at}.required", value, JsonKind.Array, "a list of option groups");
            foreach (var item in value.Items)
            {
                string name = String($"{at}.required", item);
                int i = groups.FindIndex(g => g.Name == name);
                if (i < 0)
                    throw new CompileError(item.Pos, $"'{at}.required' names the group '{name}', which the board's options do not have.",
                        groups.Count == 0 ? "Remove it, or add the group to \"options\"" : $"Use {List(groups.Select(g => g.Name))}", "E0888");
                groups[i] = groups[i] with { Required = true };
            }
            return groups;
        }

        /// <summary>The board's <c>file</c>: its <c>writer</c> and <c>extension</c> when they are not the platform's, and the writer's <c>settings</c>.</summary>
        private static (PluginName? Writer, string? Extension, Dictionary<string, int> Settings) BoardFile(string at, JsonValue value)
        {
            Expect($"{at}.file", value, JsonKind.Object, "an object with 'writer', 'extension' and 'settings'");
            PluginName? writer = null;
            string? extension = null;
            var settings = new Dictionary<string, int>();
            foreach (var (field, pos, item) in value.Fields)
            {
                if (field == "writer") writer = new PluginName($"{at}.file.writer", String($"{at}.file.writer", item), item.Pos);
                else if (field == "extension") extension = String($"{at}.file.extension", item);
                else if (field == "settings") settings = Settings($"{at}.file.settings", item);
                else throw NoBoardField($"{at}.file", pos, field, "'writer', 'extension' or 'settings'");
            }
            if ((writer is null) != (extension is null))
                throw new CompileError(value.Pos, $"'{at}.file' names a writer and its extension together, or neither for the platform's.", "Add the one that is missing", "E0889");
            return (writer, extension, settings);
        }

        /// <summary>A file writer's settings: an object from each name to a whole number.</summary>
        private static Dictionary<string, int> Settings(string at, JsonValue value)
        {
            Expect(at, value, JsonKind.Object, "an object from each setting to a number");
            return value.Fields.ToDictionary(f => f.Name, f => Number($"{at}.{f.Name}", f.Value, 0, 0xFFFF));
        }

        /// <summary>
        /// <c>rules</c>: <c>needsMain</c>; <c>selectOnlyInMain</c>, why an interrupt handler may not reach the board module's
        /// <c>select</c>; and <c>forbid</c>, a list of map kinds and imports, each with the reason the message gives and its fix.
        /// </summary>
        private static BoardRules Rules(string at, JsonValue value)
        {
            Expect($"{at}.rules", value, JsonKind.Object, "an object with 'needsMain', 'selectOnlyInMain' or 'forbid'");
            var rules = new BoardRules();
            foreach (var (field, pos, item) in value.Fields)
            {
                if (field == "needsMain") rules = rules with { NeedsMain = Bool($"{at}.rules.needsMain", item) };
                else if (field == "selectOnlyInMain") rules = rules with { SelectOnlyInMain = String($"{at}.rules.selectOnlyInMain", item) };
                else if (field == "forbid")
                {
                    Expect($"{at}.rules.forbid", item, JsonKind.Array, "a list of objects with 'kind' or 'import', 'reason' and 'fix'");
                    rules = rules with { Forbid = [.. item.Items.Select(f => Forbid($"{at}.rules.forbid", f))] };
                }
                else throw NoBoardField($"{at}.rules", pos, field, "'needsMain', 'selectOnlyInMain' or 'forbid'");
            }
            return rules;
        }

        /// <summary>A message's fix, which starts with one of the fix verbs.</summary>
        private static string Fix(string at, JsonValue value)
        {
            string fix = String(at, value);
            if (!Tools.Diagnostic.StartsWithFixVerb(fix))
                throw new CompileError(value.Pos, $"A fix is a sentence that starts with a verb such as Use, Remove or Write, and \"{fix}\" does not.", "Start the fix with one of the verbs of the guide's chapter on platform packages", "E0891");
            return fix;
        }

        private static BoardForbid Forbid(string at, JsonValue value)
        {
            Expect(at, value, JsonKind.Object, "an object with 'kind' or 'import', and 'reason' and 'fix'");
            string? kind = null, import = null, reason = null, fix = null;
            foreach (var (field, pos, item) in value.Fields)
            {
                switch (field)
                {
                    case "kind":
                        kind = String($"{at}.kind", item);
                        if (!MemoryMap.Fields.Contains(kind))
                            throw new CompileError(item.Pos, $"A build's map has no kind '{kind}'.", $"Use {List(MemoryMap.Fields)}", "E0890");
                        break;
                    case "import": import = String($"{at}.import", item); break;
                    case "reason": reason = String($"{at}.reason", item); break;
                    case "fix": fix = Fix($"{at}.fix", item); break;
                    default: throw NoBoardField(at, pos, field, "'kind', 'import', 'reason' or 'fix'");
                }
            }
            if ((kind is null) == (import is null) || reason is null || fix is null)
                throw new CompileError(value.Pos, $"Each entry of '{at}' names a map kind or an import, with the reason and the fix its message gives.", "Write { \"kind\": \"chr\", \"reason\": \"...\", \"fix\": \"...\" }", "E0892");
            return new BoardForbid(kind, import, reason, fix);
        }
    }
}
