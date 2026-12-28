using Grousy.Compiler.Syntax;
using Grousy.Cpu;

namespace Grousy.Compiler.Semantics;

internal sealed class CheckedProgram(
    List<Module> modules, List<VariableSymbol> globals, List<FunctionSymbol> functions, FunctionSymbol main)
{
    /// <summary>The main file and the modules it imports.</summary>
    public List<Module> Modules { get; } = modules;
    /// <summary>The main file's globals, and the globals of modules used by the functions in <see cref="Functions"/>.</summary>
    public List<VariableSymbol> Globals { get; } = globals;
    /// <summary>Functions reachable from <c>main</c>, then from each interrupt handler; callers before callees.</summary>
    public List<FunctionSymbol> Functions { get; } = functions;
    public FunctionSymbol Main { get; } = main;
    /// <summary>The memory the program may use (spec 8.4).</summary>
    public MemoryLayout Layout { get; init; } = null!;
    /// <summary>What lowered the bodies: it keeps the arrays that stand for the memory at constant pointers.</summary>
    public Lowering Lowering { get; init; } = null!;
    /// <summary>The exported functions of a binary without <c>main</c> (spec 12.3), in jump table order; empty for a program.</summary>
    public List<FunctionSymbol> Exports { get; init; } = [];
    /// <summary>For <c>export level_api</c>: each export's routine in the interface module, which gives its address.</summary>
    public Dictionary<FunctionSymbol, FunctionSymbol> ExportedAs { get; init; } = [];
    /// <summary>The address of a program's export table (<c>export f, g @ $0900</c>), or null.</summary>
    public int? ExportTableAddress { get; init; }
    /// <summary>The encoding of the program's literals without a prefix: its 'default encoding', or the platform's; null when neither (the NES).</summary>
    public CharEncoding? TextEncoding { get; init; }
    /// <summary>A binary without <c>main</c>, which starts with its jump table.</summary>
    public bool IsBinary => Exports.Count > 0 && ExportTableAddress is null;
    /// <summary>The entries of the overlays' interface tables (<c>implements</c>, spec 8.5).</summary>
    public List<Implementation> Implementations { get; init; } = [];
    /// <summary>The startup file's <c>asm fn reset()</c>, which the build places first (spec 12.2); null when the program starts in the compiler's part.</summary>
    public FunctionSymbol? Reset { get; init; }
    /// <summary>The per-bank file's functions, in the file's order, which the build places at the end of the fixed bank and copies to every bank.</summary>
    public List<FunctionSymbol> EachBank { get; init; } = [];
    /// <summary>The function an interrupt vector the program does not set points to (the board's <c>vectors.default</c>), or null.</summary>
    public FunctionSymbol? VectorDefault { get; init; }
    /// <summary>The <c>build</c> names the startup and per-bank files use (<c>setup</c>, <c>setup_values</c>, ...).</summary>
    public IReadOnlySet<string> BuildNamesUsed { get; init; } = new HashSet<string>();

    /// <summary>
    /// The shortest way from a function of the program's own (no library's) to the first one for which <paramref name="uses"/> is true, each
    /// called by the one before it, or its address used there; null when there is none. For an error about what a library function does, at the program's code.
    /// </summary>
    public List<FunctionSymbol>? PathFromOwnCode(Func<FunctionSymbol, bool> uses)
    {
        var from = Functions.Where(f => f.Module is not { IsLibrary: true } && f.FixedAddress is null).ToDictionary(f => f, _ => (FunctionSymbol?)null);
        var next = new Queue<FunctionSymbol>(from.Keys);
        while (next.TryDequeue(out var f))
        {
            if (uses(f))
            {
                List<FunctionSymbol> path = [f];
                while (from[path[0]] is { } caller) path.Insert(0, caller);
                return path;
            }
            foreach (var named in f.Callees.Concat(AddressesUsedBy(f)))
                if (from.TryAdd(named, f)) next.Enqueue(named);
        }
        return null;
    }

    /// <summary>The functions whose addresses <paramref name="f"/> takes, or finds in the initial value of a global it uses.</summary>
    private static IEnumerable<FunctionSymbol> AddressesUsedBy(FunctionSymbol f) =>
        f.UsedAddresses.Concat(f.UsedInterrupts)
            .Concat(f.UsedGlobals.SelectMany(g => Checker.GlobalsNamedBy(g.Storage)).SelectMany(g => g.AddressFills).Select(a => a.Function).OfType<FunctionSymbol>());
}

/// <summary>
/// Resolves names, assigns types, folds constants and builds the call graph.
/// Reports the first error as a <see cref="CompileError"/>.
/// </summary>
internal sealed partial class Checker
{
    /// <summary>The built-in functions (spec 6.5, 6.6), which no declaration may be named: one list for every check (review code-quality-semantics 20).</summary>
    internal static readonly IReadOnlySet<string> BuiltinNames = new HashSet<string> { "addr", "len", "sizeof", "offset", "include_bytes" };

    private readonly List<Dictionary<string, Symbol>> _scopes = [];
    private readonly List<VariableSymbol> _globals = [];
    /// <summary>The file being checked.</summary>
    private Module _module = null!;

    /// <summary>Where the checker is inside a function body (review code-quality-semantics 18). <see cref="Recover"/> copies it whole.</summary>
    private sealed class BodyContext
    {
        /// <summary>The function whose body is checked; null for a top-level declaration.</summary>
        public FunctionSymbol? Function;
        public int LoopDepth;
        /// <summary>Inside a branch that a constant condition never takes: nothing in it keeps a function or variable in the program.</summary>
        public bool Dead;
        /// <summary>The registers that enclosing <c>for ... using</c> loops hold.</summary>
        public HashSet<Register> LoopRegisters = [];
        /// <summary>The largest value of each enclosing loop counter whose bounds are constants (for index checks).</summary>
        public Dictionary<VariableSymbol, long> LoopMax = [];

        public BodyContext Copy() => new() { Function = Function, LoopDepth = LoopDepth, Dead = Dead, LoopRegisters = [.. LoopRegisters], LoopMax = new(LoopMax) };
    }

    private BodyContext _body = new();
    private int _hiddenCounter;
    private readonly Platform _platform;
    /// <summary>The target CPU's instructions: the modes assembly may use, and the indirect jump's page wrap.</summary>
    private readonly InstructionSet _instructions;

    private MemoryLayout _layout;
    /// <summary>Where <c>include_bytes</c> reads its files.</summary>
    private readonly SourceFiles _files;

    private Checker(Platform platform, SourceFiles files, ErrorList? errors)
    {
        _platform = platform;
        _files = files;
        _instructions = platform.InstructionSet;
        _errors = errors;
        _layout = MemoryLayout.Default(platform);
    }

    /// <summary>Takes the warnings (spec 13), found once the checks found no error; null: none are worked out.</summary>
    private List<CompileError>? _warnings;
    private bool _warnLibrary;

    /// <param name="modules">The main file and its modules, each module before the files that import it.</param>
    /// <param name="errors">
    /// Takes every error found by the checks, which go on at the next statement or declaration (spec 13);
    /// if there is any, the first is thrown, carrying all, before the call graph is worked out. Null: the first error is thrown.
    /// </param>
    /// <param name="warnings">
    /// Takes the warnings (spec 13), in the order found, before the call graph is worked out, so they are there
    /// also when it throws an error. Null: none are worked out.
    /// </param>
    /// <param name="warnLibrary">Warn about library modules too, which programs never are (for the repository's test of its library).</param>
    /// <param name="files">Where <c>include_bytes</c> reads its files.</param>
    public static CheckedProgram Check(List<Module> modules, Platform platform, SourceFiles files, ErrorList? errors = null, List<CompileError>? warnings = null, bool warnLibrary = false) =>
        new Checker(platform, files, errors) { _warnings = warnings, _warnLibrary = warnLibrary }.Run(modules);

    private CheckedProgram Run(List<Module> modules)
    {
        _mainModule = modules[^1];
        DeclareNames(modules);
        // Declarations file by file. A constant (or, for len(), a global) that another declaration
        // uses before its turn is declared then (Demand).
        foreach (var module in modules) DeclareFile(module);
        CheckMemoryNames(_mainModule);
        CheckPlacedImports(_mainModule);
        CheckBoardModules(modules);
        var implementations = CheckImplements(modules);
        CheckExcludes(modules);
        MarkFixedGlobals();
        CheckHalfOverlaps();
        var entry = FindEntry(_mainModule);
        CheckBodies(modules);
        var startup = new StartupEntry(null, [], null);
        Recover(() => startup = FindStartup(modules));
        // The call graph and what follows need a program without errors (spec 13).
        _errors?.ThrowIfAny();
        _warnings?.AddRange(FindWarnings(modules, _warnLibrary, entry.Exports));
        return BuildCallGraph(modules, entry, implementations, startup);
    }

    /// <summary>The names every declaration may need first: broken names, const fns and encodings, struct names and module parameters.</summary>
    private void DeclareNames(List<Module> modules)
    {
        // Names whose declaration (or import) had a syntax error: their uses add no errors (spec 13).
        foreach (var module in modules)
            foreach (var (name, pos) in module.Syntax.BrokenNames)
                module.Scope.TryAdd(name, new ErrorSymbol(name, pos));

        // Const fns and encodings first: declaring one needs no other declaration, and constants of any
        // file may call them or use them in a literal (spec 4.1, 2.1).
        foreach (var module in modules)
        {
            _module = module;
            foreach (var f in module.Syntax.ConstFns) Declaring(f.Name, f.Pos, () => DeclareConstFn(f));
            foreach (var e in module.Syntax.Encodings) Declaring(e.Name, e.Pos, () => DeclareEncoding(e));
        }

        // Struct names and module parameters of every file first, so that a constant can be worked out
        // when it is first used, in any module, also across an import ring (spec 2.2, 4).
        foreach (var module in modules)
        {
            _module = module;
            var program = module.Syntax;
            if (!module.IsMain && program.Functions.FirstOrDefault(f => f.Name == "main") is { } wrongMain)
                Recover(() => throw new CompileError(wrongMain, $"Only the program's main file has 'fn main()'; '{module.Name}' is a module.", "Rename the function", "E0262"));
            foreach (var s in program.Structs) Declaring(s.Name, s.Pos, () => DeclareStruct(s));
            // After an error, the parameters not declared yet accept every use.
            if (!Recover(() => DeclareParameters(module, modules[^1])))
                foreach (var p in program.Header?.Parameters ?? []) module.Scope.TryAdd(p.Name, new ErrorSymbol(p.Name, p.Pos));
        }
    }

    /// <summary>The declarations of one file, in the order their checks need: constants, the build's map, structs, functions, globals, routines, asserts, encodings.</summary>
    private void DeclareFile(Module module)
    {
        _module = module;
        var program = module.Syntax;
        foreach (var c in program.Consts) Declaring(c.Name, c.Pos, () => DeclareConst(c));
        if (!module.IsMain && program.Exports.Count > 0)
            Recover(() => throw new CompileError(program.Exports[0], $"Only the program's main file may export functions; '{module.Name}' is a module.", "Move the 'export' line to the main file", "E0264"));
        if (module.IsMain) Recover(EnsureMemoryLayout);
        foreach (var s in program.Structs)
            if (module.Scope.GetValueOrDefault(s.Name) is StructSymbol st && st.Declaration == s)
                Declaring(s.Name, s.Pos, () => LayOut(st));
        foreach (var f in program.Functions)
            if (!Declaring(f.Name, f.Pos, () => DeclareFunction(f))) _brokenFunctions.Add(f);
        foreach (var g in program.Globals.Where(g => g.Symbol is null)) Declaring(g.Name, g.Pos, () => DeclareGlobal(g));
        // Initial values with addresses after all of the file's globals, so they can name globals declared below.
        // Only this file's: a global declared early for another module's constant waits for its own
        // module's turn, when the functions and globals it names are declared.
        foreach (var (decl, v, _) in _addressInits.Where(a => a.Module == module).ToList())
            Declaring(decl.Name, decl.Pos, () => v.InitialBytes = ConstantBytes(decl.Init!, v.Type, v));
        _addressInits.RemoveAll(a => a.Module == module);
        // After the globals, so that a variable named as an address gets the right error.
        foreach (var f in program.Functions.Where(f => f.Address is not null && !_brokenFunctions.Contains(f)))
            if (!Declaring(f.Name, f.Pos, () => DeclareRoutine(f, f.Symbol!))) _brokenFunctions.Add(f);
        foreach (var a in program.Asserts) Recover(() => CheckAssert(a, module));
        // Encodings no literal used yet, so that their errors are reported too.
        foreach (var e in program.Encodings)
            if (module.Scope.GetValueOrDefault(e.Name) is EncodingSymbol es && es.Declaration == e)
                Declaring(e.Name, e.Pos, () => Resolve(es, e.Pos));
        CheckDefaultEncodingLines(module);
        module.Declared = true;
    }

    /// <summary>
    /// A program for the build's board has <c>main</c> (the board's <c>rules.needsMain</c>); without a board, on a platform where
    /// every program is a cartridge, it will have one, since the build's missing board is an error of its own.
    /// </summary>
    private bool NeedsMain => _layout.Cartridge is { } cartridge ? cartridge.Board.Rules.NeedsMain : _platform.CartridgeRequired;

    /// <summary>The build's map: a NES program needs one, and a region's name must not be another name of the file (spec 8.4).</summary>
    private void CheckMemoryNames(Module mainModule)
    {
        // Every NES program is a cartridge, so its build names the board (spec 8.4).
        if (_platform.CartridgeRequired && mainModule.Syntax.Memory is null && !mainModule.Syntax.HasSyntaxErrors)
            Recover(() => throw new CompileError(new SourcePos(1, 1, mainModule.Path), MemoryLayout.NeedsCartridge(_platform)));

        // "@ name" means a region or an address, an area or a module, never either depending on other declarations (spec 8.4).
        foreach (var line in mainModule.Syntax.Memory?.Lines.Where(l => l.Kind.HasName()) ?? [])
            if (mainModule.Scope.TryGetValue(line.Name!, out var clash) && clash is not ErrorSymbol || mainModule.Imports.ContainsKey(line.Name!))
                Recover(() => throw new CompileError(line,
                    $"The {(line.Kind == MemoryKind.Region ? "region" : $"{line.Kind.Word()} area")} '{line.Name}' has the name of {(clash is null ? "an imported module" : $"a {KindName(clash)} of the main file (line {clash.Pos.Line})")}, so '@ {line.Name}' would be ambiguous.", $"Rename the {(line.Kind == MemoryKind.Region ? "region" : "area")}", "E0268"));
    }

    /// <summary>The areas and modules named by the main file's imports (<c>import m @ area</c>, <c>@ area[n]</c>, <c>@ module</c>, spec 8.5).</summary>
    private void CheckPlacedImports(Module mainModule)
    {
        // Those that name a module last: their messages give a bank's number.
        foreach (var import in mainModule.Syntax.Imports.Where(i => i.Area is not null).OrderBy(i => mainModule.Imports.ContainsKey(i.Area!)))
        {
            // The block had an error: its areas are not known (review M27, suggestion 9).
            if (_memoryFailed) break;
            if (_layout.Overlays.ContainsKey(import.Area!))
            {
                if (import.Bank is not null)
                    Recover(() => throw new CompileError(import.Bank,
                        $"'{import.Area}' is an overlay area, which holds one overlay at a time, loaded from disk; it has no banks.", "Remove '[...]'", "E0269"));
                continue;
            }
            if (_layout.Banks.ContainsKey(import.Area!))
            {
                Recover(() => InModule(mainModule, () => import.BankNumber = BankNumber(import)));
                continue;
            }
            if (mainModule.Imports.ContainsKey(import.Area!))
            {
                Recover(() => CheckHost(mainModule, import));
                continue;
            }
            Recover(() => throw new CompileError(import.AreaPos, _layout.Regions.ContainsKey(import.Area!) ? new Message($"'{import.Area}' is a region, not an overlay area; '@' on an import names an area of the build's \"overlays\".", "Use the name of an overlay area", "E0270") : new Message($"The build's map has no overlay area '{import.Area}'.", $"Add \"overlays\": {{ \"{import.Area}\": \"first..=last\" }} to the build's \"memory\"", "E0271")));
        }
        CheckSharedRom(mainModule);
    }

    /// <summary><c>import song1 @ level1</c>: level1 is a module that the main file places in an overlay area directly.</summary>
    private void CheckHost(Module mainModule, ImportDecl import)
    {
        ImportDecl? HostOf(ImportDecl i) => mainModule.Syntax.Imports.Find(h => h.Name == i.Area);
        var host = HostOf(import)!;
        if (import.Bank is not null)
            throw new CompileError(import.Bank, $"'{import.Area}' is a module, which has no banks.", "Remove '[...]'", "E1006");
        // The module whose own import names an area, through the names on the way: none when they go round.
        var last = host;
        for (var seen = new HashSet<ImportDecl> { import }; seen.Add(last) && last.Area is not null && HostOf(last) is { } next;) last = next;
        if (last == import || last.Area is not null && HostOf(last) is not null)
            throw new CompileError(import.AreaPos, $"'@ {import.Area}' puts '{import.Name}' in its own overlay, so no area is named.", "Write the name of an overlay area, or of a module that is placed in one", "E1007");
        if (host.Area is null)
            throw new CompileError(import.AreaPos, $"'{import.Area}' is a resident module, not an overlay.", $"Place it with 'import {import.Area} @ area', or remove '@ {import.Area}'", "E1008");
        if (last.Area is null || !_layout.Banks.ContainsKey(last.Area) && !_layout.Overlays.ContainsKey(last.Area)) throw new FollowOnError();   // that import has the error
        if (_layout.Banks.ContainsKey(last.Area))
            throw new CompileError(import.AreaPos, $"'{import.Area}' is in a bank of '{last.Area}', whose modules share it by its number.", $"Write '@ {last.Area}[{last.BankNumber?.ToString() ?? "n"}]'", "E1009");
        if (last != host)
            throw new CompileError(import.AreaPos, $"'{import.Area}' is in the overlay '{last.Name}'.", $"Write '@ {last.Name}'", "E1010");
        if (import.Implements.Count > 0)
            throw new CompileError(import.Implements[0].Pos, $"'{import.Name}' is in the overlay '{host.Name}', and the table of an interface belongs to the overlay's own module.", $"Write 'implements' on the import of '{host.Name}'", "E1011");
    }

    /// <summary>Marks the fixed-address globals in a volatile or an overlay area.</summary>
    private void MarkFixedGlobals()
    {
        foreach (var g in _globals)
        {
            if (g.FixedAddress is not int fixedAt) continue;
            var span = new AddressRange(fixedAt, fixedAt + g.Type.Size - 1);
            if (_layout.IsVolatile(fixedAt, span.Last)) g.InVolatileArea = true;
            if (_layout.Overlays.Values.Any(a => a.Overlaps(span))) g.InOverlayArea = true;
        }
    }

    /// <summary>
    /// Two 16-bit variables at fixed addresses one byte apart are an error (spec 4, decision 2026-12-24): 16-bit code stores
    /// one byte before it reads the other operand's second byte. Two overlays of one area are never loaded together; the
    /// variables of two banks are resident, so they count.
    /// </summary>
    private void CheckHalfOverlaps()
    {
        var seen = new List<VariableSymbol>();
        foreach (var g in _globals.Where(g => g is { FixedAddress: not null, IsData: false, Type: { Size: 2, IsArray: false, IsStruct: false } }))
        {
            if (seen.Find(o => Math.Abs(o.FixedAddress!.Value - g.FixedAddress!.Value) == 1 && !NeverTogether(o.Module!, g.Module!)) is { } other)
                Recover(() => throw new CompileError(g.Pos,
                    $"'{g.Name}' at ${g.FixedAddress:X4} and '{other.Name}' at ${other.FixedAddress:X4} are 16-bit variables one byte apart, so they share only the byte at ${Math.Max(g.FixedAddress!.Value, other.FixedAddress!.Value):X4}.", "Move one of them", "E0963"));
            seen.Add(g);
        }

        static bool NeverTogether(Module a, Module b) =>
            a.OverlayArea is { } area && area == b.OverlayArea && !a.InBank && a.Unit != b.Unit;
    }

    /// <summary>Where the program starts: its main, or the root of a binary's entries, and what it exports (spec 12.3).</summary>
    /// <param name="Main">The program's main, or the root of a binary's entries; not set after an error, which the call graph's step never reaches.</param>
    private sealed record Entry(FunctionSymbol Main, List<FunctionSymbol> Exports, Dictionary<FunctionSymbol, FunctionSymbol> ExportedAs, int? ExportTable);

    /// <summary>The program's main, or a binary's entries, and its exports (spec 12.3).</summary>
    private Entry FindEntry(Module mainModule)
    {
        var exports = new List<FunctionSymbol>();
        var exportedAs = new Dictionary<FunctionSymbol, FunctionSymbol>();
        int? exportTable = null;
        FunctionSymbol main = null!;
        Recover(() =>
        {
            // A main whose declaration had an error: the checks below would report it missing.
            if (mainModule.Scope.GetValueOrDefault("main") is ErrorSymbol) throw new FollowOnError();
            bool hasMain = mainModule.Scope.TryGetValue("main", out var mainSymbol) && mainSymbol is FunctionSymbol;
            if (NeedsMain && !hasMain && mainModule.Syntax.Exports.Count > 0)
                throw NoMainOnCartridge(mainModule);
            if (mainModule.Syntax.ExportTable is { } table)
            {
                // export f, g @ $0900 in a program with main (spec 12.3).
                if (!hasMain)
                    throw new CompileError(table,
                        "A binary's jump table is at the start of its first program area, so its 'export' line has no address.", "Remove the '@' and the address, or add 'fn main()' for a program whose table plug-ins call", "E0272");
                exportTable = ExportTableAddress(table, mainModule);
            }
            if (mainModule.Syntax.Exports.Count > 0 && exportTable is null)
            {
                // A binary for another program to call (spec 12.3): its entries are one root.
                if (hasMain)
                    throw ExportWithoutAddress(mainModule);
                if (ExportedModule(mainModule) is { } api)
                {
                    exportedAs = MatchInterface(mainModule, api);
                    exports = exportedAs.Keys.OrderBy(f => exportedAs[f].FixedAddress).ToList();
                }
                else
                    exports = ResolveExports(mainModule);
                main = new FunctionSymbol(EntriesRoot, mainModule.Syntax.Exports[0].Pos);
                foreach (var e in exports) main.Callees.Add(e);
            }
            else
            {
                if (!mainModule.Scope.TryGetValue("main", out var m) || m is not FunctionSymbol realMain)
                {
                    // main may be in a declaration the parser dropped.
                    if (mainModule.Syntax.HasSyntaxErrors) throw new FollowOnError();
                    throw new CompileError(new SourcePos(1, 1, mainModule.Path),
                        "The program has no 'fn main()'.", "Add 'fn main() { }'" + (NeedsMain ? "" : ", or an 'export' line for a binary that another program calls"), "E0721");
                }
                main = realMain;
                if (main.Parameters.Count > 0 || main.ReturnType.Kind != TypeKind.Void)
                    throw new CompileError(main.Pos, "'main' must have no parameters and no return value.", "Remove them", "E0273");
                if (main.FixedAddress is not null)
                    throw new CompileError(main.Pos, "'main' must have a body.", "Remove the address and write the body", "E0274");
                if (main.IsInterrupt)
                    throw new CompileError(main.Pos, "'main' cannot be an interrupt handler;", "Give the handler another name", "E0275");
                if (main.IsInline)
                    throw new CompileError(main.Pos, "'main' cannot be inline: nothing calls it.", "Remove 'inline'", "E0276");
                if (exportTable is not null)
                {
                    if (ExportedModule(mainModule) is { } api)
                        throw ModuleWithMain(mainModule, api, orRemoveMain: false);
                    // Plug-ins call the entries, so their callers are unknown, as for functions whose address is taken (6.5).
                    exports = ResolveExports(mainModule, inProgram: true);
                    foreach (var e in exports)
                    {
                        e.AddressTaken = true;
                        main.UsedAddresses.Add(e);
                    }
                }
            }
        });
        return new Entry(main, exports, exportedAs, exportTable);
    }

    /// <summary>
    /// The error for <c>export</c> without <c>main</c> where every program is a cartridge, which no program
    /// loads as a binary (spec 12.3). Following the fix does not lead to the errors for an <c>export</c>
    /// without an address, or of a module, in a program with <c>main</c>; the table's address and its
    /// functions can still have errors of their own.
    /// </summary>
    private CompileError NoMainOnCartridge(Module mainModule)
    {
        // main may be in a declaration the parser dropped.
        if (mainModule.Syntax.HasSyntaxErrors) throw new FollowOnError();
        var exports = mainModule.Syntax.Exports;
        // A program with main cannot export a module (export level_api), with or without an address.
        bool namesModule = ModuleOnExportLine(mainModule) is not null;
        return new CompileError(exports[0],
            $"A {_platform.Title} program is a cartridge that starts in 'main', so it cannot be a binary without one.",
            "Add 'fn main()'" + (namesModule ? ", and remove the 'export' line"
                : mainModule.Syntax.ExportTable is null ? ", and remove the 'export' line or give its table an address" : ""), "E0722");
    }

    /// <summary>
    /// The error for <c>export</c> without an address in a program with <c>main</c> (spec 12.3). A module is
    /// an error with an address too, so its fix does not add one. Removing <c>main</c> makes a binary, which
    /// a cartridge cannot be, and which cannot export anything else with the module.
    /// </summary>
    private CompileError ExportWithoutAddress(Module mainModule)
    {
        var exports = mainModule.Syntax.Exports;
        if (ModuleOnExportLine(mainModule) is { } api)
            return ModuleWithMain(mainModule, api, orRemoveMain: exports.Count == 1 && !NeedsMain);
        return new CompileError(exports[0], NeedsMain ? new Message("A program with 'main' cannot export functions without an address.", "Give the table an address in ROM ('export f @ $E000'), or remove the 'export' line", "E0277") : new Message("A program with 'main' cannot export functions without an address: 'export' alone builds a binary for another program to call, which has no 'main'.", "Give the table an address for plug-ins to call ('export f @ $0900'), or remove 'main'", "E0278"));
    }

    /// <summary>The error for <c>export level_api</c> in a program with <c>main</c>.</summary>
    private static CompileError ModuleWithMain(Module mainModule, Module api, bool orRemoveMain) =>
        new CompileError(mainModule.Syntax.Exports[0],
            $"'export {api.Name}' builds a binary that plugs into {api.Name}'s jump table, which a program with 'main' does not.",
            "Write the program's own functions instead: 'export f, g @ address'" + (orRemoveMain ? ", or remove 'main'" : ""), "E0723");

    /// <summary>The bodies of every file's functions.</summary>
    private void CheckBodies(List<Module> modules)
    {
        foreach (var module in modules)
        {
            _module = module;
            foreach (var f in module.Syntax.Functions.Where(f => f.Address is null && !_brokenFunctions.Contains(f))) Recover(() => CheckFunctionBody(f));
        }
        Recover(CheckInlineCallsBetweenOverlays);
    }

    /// <summary>
    /// Lowers the bodies and keeps only what main and the interrupt handlers can reach, callers before
    /// callees, with the globals they use.
    /// </summary>
    private CheckedProgram BuildCallGraph(List<Module> modules, Entry entry, List<Implementation> implementations, StartupEntry startup)
    {
        var (main, exports, exportedAs, exportTable) = entry;
        var mainModule = _mainModule;
        // Struct fields become plain variables, arrays and pointers for the code generator.
        var lowering = new Lowering(_layout);
        foreach (var module in modules)
            foreach (var f in module.Syntax.Functions) lowering.Apply(f.Symbol!, f.Body);

        // Only what main and the interrupt handlers can reach goes into the program, so unused parts
        // of a module cost nothing. The main file's globals are all kept.
        // An overlay's interface table points to its functions, so they are compiled even if nothing calls the interface.
        var tableTargets = implementations.Select(i => i.Function).ToList();
        var kept = KeptGlobals(mainModule);
        MarkParts(main, mainModule, tableTargets, kept);
        var reachable = OrderRoots(main, mainModule, tableTargets, kept, startup.Roots);
        CheckExcludedParts();
        if (exports.Count > 0 && exportTable is null) reachable.Remove(main);   // the root of a binary's entries has no code
        CheckPrivateGlobalsPerRoot(modules, reachable);
        CheckBankSelection(modules, reachable);
        CheckHandlersInBanks(reachable);
        MarkGlobalsUsedFromTwoRoots(reachable);
        var used = reachable.SelectMany(f => f.UsedGlobals).Concat(kept).Concat(_tableData).ToHashSet();
        // A kept global keeps the globals whose addresses are in its initial value.
        foreach (var g in used.ToList()) used.UnionWith(GlobalsNamedBy(g.Storage));
        _layout.KeepFree(reachable.SelectMany(f => f.Changes.Select(c => (c.Range, f, c.Pos))));
        return new CheckedProgram(modules, _globals.Where(used.Contains).ToList(), reachable, main) { Layout = _layout, Lowering = lowering, Exports = exports, ExportedAs = exportedAs, ExportTableAddress = exportTable, Implementations = implementations, TextEncoding = _programDefault ?? _platform.DefaultEncoding,
            Reset = startup.Reset, EachBank = startup.EachBank, VectorDefault = startup.VectorDefault, BuildNamesUsed = _buildNamesUsed };
    }

    /// <summary>A global and the globals whose addresses are in its initial value, and in theirs (spec 4).</summary>
    /// <summary>
    /// The globals kept whether or not compiled code names them: the main file's, and <c>data</c> with a
    /// placement in any module, which hardware may read where no code names it (decision 2026-11-14).
    /// </summary>
    private List<VariableSymbol> KeptGlobals(Module mainModule) =>
        mainModule.Scope.Values.OfType<VariableSymbol>()
            .Concat(_globals.Where(g => IsPlacedData(g) && g.Module != mainModule))
            .ToList();

    /// <summary><c>data</c> with an address or a region, which is in the program whether or not code names it.</summary>
    private static bool IsPlacedData(VariableSymbol g) => g.IsData && (g.FixedAddress is not null || g.Region is not null);

    internal static List<VariableSymbol> GlobalsNamedBy(VariableSymbol g)
    {
        var all = new List<VariableSymbol> { g };
        for (int i = 0; i < all.Count; i++)
            foreach (var fill in all[i].AddressFills)
                if (fill.Variable is { } v && !all.Contains(v)) all.Add(v);
        return all;
    }

    /// <summary>The name of the root that stands for a binary's entries (spec 12.3); it has no code.</summary>
    private const string EntriesRoot = "(entries)";

    /// <summary>The functions named by <c>export</c> lines, in order. Each must be callable with registers alone.</summary>
    private static List<FunctionSymbol> ResolveExports(Module mainModule, bool inProgram = false)
    {
        var result = new List<FunctionSymbol>();
        foreach (var e in mainModule.Syntax.Exports)
        {
            if (mainModule.Scope.GetValueOrDefault(e.Name) is ErrorSymbol) throw new FollowOnError();
            if (!mainModule.Scope.TryGetValue(e.Name, out var symbol) || symbol is not FunctionSymbol f)
                throw new CompileError(e, mainModule.Scope.ContainsKey(e.Name) ? new Message($"'{e.Name}' is not a function, so it cannot be exported.", "Remove it from the export line", "E0279") : new Message($"'{e.Name}' is not declared; 'export' names functions of the main file.", "Declare it there, or remove it from the export line", "E0280"));
            if (e.Name == "setup" && !inProgram)
                throw new CompileError(e, "'setup' is the name of the binary's startup entry (entry 0 of the jump table).", "Rename the function", "E0281");
            if (e.Name == "main")
                throw new CompileError(e, "'main' is where the program starts; plug-ins cannot call it.", "Remove it from the export line", "E0282");
            if (result.Contains(f))
                throw new CompileError(e, $"'{e.Name}' is exported twice.", "Remove one", "E0283");
            CheckExportable(f, e.Name, e.Pos, inProgram ? "a plug-in" : "the caller of a binary");
            result.Add(f);
        }
        return result;
    }

    /// <summary>An entry of a jump table is called with registers alone, and has code of its own (spec 12.3).</summary>
    private static void CheckExportable(FunctionSymbol f, string name, SourcePos pos, string caller)
    {
        if (f.IsInterrupt)
            throw new CompileError(pos, $"'{name}' is an interrupt handler, which the CPU calls through a vector; it cannot be an entry of the jump table.", "Export a plain function that does the work", "E0284");
        if (f.IsInline)
            throw new CompileError(pos, $"'{name}' is inline: it has no code of its own to put in the jump table.", "Remove 'inline'", "E0285");
        if (f.FixedAddress is not null)
            throw new CompileError(pos, $"'{name}' is a routine at a fixed address, not part of this binary.", "Remove it from the export line", "E0286");
        if (f.Parameters.FirstOrDefault(p => p.PassedIn is null) is { } memoryParam)
            throw new CompileError(pos,
                $"'{name}' takes '{memoryParam.Name}' in memory, which {caller} cannot set.", $"Pass it in a register ({memoryParam.Name}: {memoryParam.Type} using A)", "E0287");
    }

    /// <summary>The address of a program's export table, a constant (spec 12.3).</summary>
    private int ExportTableAddress(ExportTable table, Module mainModule)
    {
        _module = mainModule;
        CheckExpr(table.Address);
        if (table.Address.ConstValue is not long a)
            throw new CompileError(table.Address, "The address of the export table must be known at compile time.", "Use a constant, such as $0900", "E0288");
        int size = 3 * mainModule.Syntax.Exports.Count;
        if (a < 0 || a + size - 1 > 0xFFFF)
            throw new CompileError(table.Address, $"The export table ({size} bytes) at ${a:X} does not fit in memory.", "Use a lower address", "E0289");
        return (int)a;
    }

    /// <summary>The first name on the export line that is a module the main file imports, or null.</summary>
    private static Module? ModuleOnExportLine(Module mainModule) =>
        mainModule.Syntax.Exports.Select(e => mainModule.Scope.ContainsKey(e.Name) ? null : mainModule.Imports.GetValueOrDefault(e.Name)).FirstOrDefault(m => m is not null);

    /// <summary><c>export level_api</c>: the module on the export line, which must be its only name (spec 12.3).</summary>
    private static Module? ExportedModule(Module mainModule)
    {
        var names = mainModule.Syntax.Exports;
        if (ModuleOnExportLine(mainModule) is not { } module) return null;
        if (names.Count > 1)
        {
            var other = names.Skip(names.FindIndex(e => e.Name == module.Name) == 0 ? 1 : 0).First();
            throw new CompileError(other,
                $"'export {module.Name}' takes the entries and their addresses from {module.Name}, so the export line names nothing else.",
                other.Name == module.Name ? $"Remove the second '{module.Name}'" : $"Declare a routine for '{other.Name}' in {module.Name} instead", "E0724");
        }
        return module;
    }

    /// <summary>
    /// <c>export level_api</c> (spec 12.3): one function of the main file for each routine of the interface
    /// module, by name, with the same registers; <c>setup</c> at entry 0; each fixed variable of the module
    /// defined as <c>data</c> of the same name, type and address. Returns each function's routine.
    /// </summary>
    private Dictionary<FunctionSymbol, FunctionSymbol> MatchInterface(Module mainModule, Module api)
    {
        var pos = mainModule.Syntax.Exports[0].Pos;
        int start = _layout.Program[0].First;
        var routines = InterfaceRoutines(api);
        var binary = new Implementer(mainModule, "this binary", "the main file", $"every binary of {api.Name}", "the caller of a binary");

        if (routines.FirstOrDefault(r => r.Name == "setup").Routine is not { } setup)
            throw new CompileError(pos,
                $"{api.Name} has no 'setup' routine. The host calls setup first, at entry 0 of the jump table.", $"Declare 'fn setup() @ ${start:X4}' in {api.Name}", "E0290");
        if (setup.FixedAddress != start)
            throw new CompileError(pos,
                $"'{api.Name}.setup' is at ${setup.FixedAddress:X4}, but setup is entry 0 of the jump table, at the start of the binary's first program area (${start:X4}).", $"Move setup to ${start:X4} in {api.Name}, or start the first program area at ${setup.FixedAddress:X4}", "E0291");
        if (setup.Parameters.Count > 0 || setup.FixedInputs.Count > 0 || setup.ReturnType.Kind != TypeKind.Void)
            throw new CompileError(setup.Pos, $"'{api.Name}.setup' must take nothing and return nothing: it is the binary's startup code.", "Remove its parameters and return value", "E0292");
        if (mainModule.Scope.TryGetValue("setup", out var ownSetup))
            throw new CompileError(ownSetup.Pos, "'setup' is the name of the binary's startup entry (entry 0 of the jump table).", "Rename the function", "E0293");

        var result = new Dictionary<FunctionSymbol, FunctionSymbol>();
        int next = start + 3;
        foreach (var (name, r) in routines.Where(r => r.Routine != setup))
        {
            if (r.FixedAddress < next)
                throw new CompileError(r.Pos,
                    $"'{api.Name}.{name}' at ${r.FixedAddress:X4} overlaps the entry before it: each entry of the jump table is a 3-byte jmp, from ${start:X4}.", $"Move it to ${next:X4} or later", "E0294");
            next = r.FixedAddress!.Value + 3;
            if (next - 1 > _layout.Program[0].Last)
                throw new CompileError(r.Pos,
                    $"'{api.Name}.{name}' at ${r.FixedAddress:X4} is outside the binary's first program area {_layout.Program[0]}, where the jump table is.", $"Move it in {api.Name} to the table, after the entry before it", "E0295");
            if (r.FixedInputs.Count > 0)
                throw new CompileError(r.Pos,
                    $"'{api.Name}.{name}' has fixed inputs, which a function of the binary cannot receive.", "Declare them as parameters in registers", "E0296");
            result[ImplementingFunction(api, name, r, binary, pos)] = r;
        }

        // Data every binary provides at a fixed address, such as a level's header. A plain fixed variable
        // is memory of the host, which levels may use.
        foreach (var (name, v) in InterfaceData(api))
        {
            ImplementingData(api, name, v, binary, pos);
            _binaryData[v] = name;
        }
        return result;
    }

    /// <summary>For <c>export level_api</c>: the interface's volatile variables, each with the name of the binary's own data at its address.</summary>
    private readonly Dictionary<VariableSymbol, string> _binaryData = [];

    /// <summary>
    /// The binary names its own data, not the interface's variable at the same address (spec 12.3, question 92);
    /// so does a module that implements the interface, inside that module (spec 8.5, decision 120).
    /// </summary>
    private void CheckNotBinaryData(VariableSymbol v, SourcePos pos)
    {
        if (_binaryData.TryGetValue(v, out var own))
            throw new CompileError(pos, $"'{v.QualifiedName}' is this binary's data '{own}'.", $"Use '{own}'", "E0297");
        if (_moduleData.TryGetValue((_module, v), out var mine))
            throw new CompileError(pos, $"'{v.QualifiedName}' is this module's data '{mine}'.", $"Use '{mine}'", "E0298");
    }

    // ---------- Going on after an error (spec 13) ----------

    /// <summary>Where errors go; null: the first error is thrown and checking stops.</summary>
    private readonly ErrorList? _errors;
    /// <summary>Functions whose declaration had an error: their bodies are not checked.</summary>
    private readonly HashSet<FnDecl> _brokenFunctions = [];

    /// <summary>
    /// Runs the check of one declaration or statement. On an error, reports it and returns false, with
    /// the checker's state as before; a use of a broken name (<see cref="FollowOnError"/>) is not reported.
    /// A name that is not declared stays so: each use is reported (spec 13, decision 107).
    /// </summary>
    private bool Recover(Action check)
    {
        if (_errors is null)
        {
            check();
            return true;
        }
        var (module, body, scopes) = (_module, _body.Copy(), _scopes.Count);
        try
        {
            check();
            return true;
        }
        catch (CompileError e)
        {
            _errors.Add(e);
        }
        catch (FollowOnError) { }
        (_module, _body) = (module, body);
        if (_scopes.Count > scopes) _scopes.RemoveRange(scopes, _scopes.Count - scopes);
        return false;
    }

    /// <summary>
    /// Runs the check of a top-level declaration of <paramref name="name"/>. After an error, the name
    /// is broken: its uses add no errors. Not when the error was that another declaration has the name.
    /// </summary>
    private bool Declaring(string name, SourcePos pos, Action declare)
    {
        var module = _module;
        if (Recover(declare)) return true;
        if (!module.Scope.TryGetValue(name, out var s) || s.Pos == pos) module.Scope[name] = new ErrorSymbol(name, pos);
        return false;
    }
}
