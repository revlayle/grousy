using Grousy.Compiler.Backend;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler;

/// <summary>
/// One overlay's file (spec 8.5): its modules' code, data and variables with initial values, loading at the start of its area.
/// It is named after the overlay's own module.
/// <see cref="File"/> is the file in the platform's format (<c>name.prg</c>, or <c>name.xex</c> without a run address).
/// </summary>
public sealed record OverlayFile(string Name, string Area, int LoadAddress, byte[] Image, byte[] File)
{
    /// <summary>The modules in the file: the overlay's own, then those placed in it (<c>import song1 @ level1</c>) that have code or data.</summary>
    public IReadOnlyList<string> Modules { get; init; } = [Name];
}

/// <summary>A variable's place: its type as written (<c>u16</c>, <c>[u8; 10]</c>), and the function whose frame holds it (null for a global).</summary>
/// <param name="InChr">Tile data in a NES chr area: <paramref name="Address"/> is in the PPU's memory, not the CPU's.</param>
public sealed record VariableInfo(string Name, int Address, int Size, string Type, string? Function, bool IsData, bool InChr = false)
{
    /// <summary>The type itself, which <see cref="Type"/> spells: read by the tools instead of the text (review code-quality-tools 7).</summary>
    internal Semantics.GrousyType? Of { get; init; }
}

public sealed class CompileResult
{
    /// <summary>
    /// The program file in the platform's kind (<see cref="Platform.Writer"/>): a .prg, or a .xex with
    /// one load segment per run of bytes and the run address (none for a binary without main).
    /// </summary>
    public required byte[] File { get; init; }
    /// <summary>The bytes from <see cref="LoadAddress"/> to the highest address used, gaps as zeros.</summary>
    public required byte[] Image { get; init; }
    /// <summary>The runs of bytes the program loads, by address (the .xex's load segments).</summary>
    public required IReadOnlyList<(int Address, byte[] Bytes)> Segments { get; init; }
    public required int LoadAddress { get; init; }
    /// <summary>The machine the program was compiled for.</summary>
    public required Platform Platform { get; init; }
    /// <summary>The program file's extension: the cartridge board's (<see cref="Board.FileExtension"/>), else the platform's.</summary>
    public required string FileExtension { get; init; }
    /// <summary>Where execution starts.</summary>
    public required int Entry { get; init; }
    /// <summary>The address main returns to; -1 for a binary, which has no main, and <see cref="NeverHalts"/> for a main that never returns.</summary>
    public required int HaltAddress { get; init; }
    /// <summary>A <see cref="HaltAddress"/> that the program counter never has: past the end of memory.</summary>
    public const int NeverHalts = 0x10000;
    public required string Listing { get; init; }
    /// <summary>Variable and function addresses by name (locals as "function.name").</summary>
    public required IReadOnlyDictionary<string, int> Symbols { get; init; }
    /// <summary>The label file's format: the platform's (<see cref="Platform.Labels"/>), or the one <see cref="CompileOptions.Labels"/> chose.</summary>
    public required LabelFormat LabelFormat { get; init; }
    /// <summary>The label file, in <see cref="LabelFormat"/>; for a format with a file per place, every file's text, one after another.</summary>
    public required string Labels { get; init; }
    /// <summary>The label files, each with its name (<see cref="LabelFile.PathFor"/>): one, unless the format names a file per place (FCEUX's).</summary>
    public IReadOnlyList<LabelFile> LabelFiles { get; init; } = [];
    public required string Report { get; init; }
    /// <summary>Every function, data item and the startup code, with the address it was placed at.</summary>
    public required IReadOnlyList<PlacedSection> Sections { get; init; }
    /// <summary>The program areas the compiler filled and how much of each is used.</summary>
    public required IReadOnlyList<PlacedArea> Areas { get; init; }
    /// <summary>One file for each overlay (<c>import m @ area</c>) that has code or data in the program; the file is <c>name.prg</c> or <c>name.xex</c>.</summary>
    public IReadOnlyList<OverlayFile> Overlays { get; init; } = [];
    /// <summary>For a binary without <c>main</c>: the jump table, <c>setup</c> first, then the exports, each with its address.</summary>
    public IReadOnlyList<(string Name, int Address)> Entries { get; init; } = [];
    /// <summary>For a binary without <c>main</c>: the text of its interface module (spec 12.3), or null.</summary>
    public string? ApiModule { get; init; }
    /// <summary>The module's name, such as <c>player_api</c>; the file is <c>player_api.grousy</c>.</summary>
    public string? ApiModuleName { get; init; }
    /// <summary>Every instruction with the source line it belongs to (the source map; <see cref="Tools.LineTable"/>).</summary>
    public IReadOnlyList<PlacedInstruction> Instructions { get; init; } = [];
    /// <summary>Every global, data item, local and parameter with its address and size (locals as "function.name").</summary>
    public IReadOnlyDictionary<string, VariableInfo> Variables { get; init; } = new Dictionary<string, VariableInfo>();
    /// <summary>Every function declared in the program and its modules ("module.name"), compiled or not.</summary>
    public IReadOnlySet<string> DeclaredFunctions { get; init; } = new HashSet<string>();
    /// <summary>What <c>grousy run</c>'s machines read of the build beyond its image (architecture review finding 14).</summary>
    public RunFacts Run { get; init; } = new();
    /// <summary>The warnings (spec 13), sorted by place; none with <see cref="WarningMode.Off"/>.</summary>
    public IReadOnlyList<CompileError> Warnings { get; internal set; } = [];
    /// <summary>The files the compile read: the main file and every module it imports, the library's included. No output may replace one.</summary>
    public IReadOnlyList<string> SourceFiles { get; init; } = [];
}

/// <summary>What the compiler does with warnings (spec 13).</summary>
public enum WarningMode { Report, Off, AsErrors }

/// <summary>
/// How <see cref="GrousyCompiler.Compile"/> and <see cref="GrousyCompiler.Check"/> run: the target, the paths, the limits,
/// the warnings, the optimizer and the files. Every member has a default, so <c>new()</c> is a compile of source given
/// without a path, for the C64, with the standard library.
/// </summary>
public sealed record CompileOptions
{
    /// <summary>The target; null for the build's (<see cref="Build"/>), or the C64 when there is none.</summary>
    public Platform? Platform { get; init; }
    /// <summary>
    /// The platforms installed (spec 13, "Platform packages"): their library folders, and the names of the program's
    /// platform folders (spec 2.2); <see cref="PlatformCatalog.BuiltIn"/> if null.
    /// </summary>
    public PlatformCatalog? Platforms { get; init; }
    /// <summary>The label file's format (<c>--labels</c>, one of <see cref="Platform.LabelFormats"/>); null for the platform's own.</summary>
    public LabelFormat? Labels { get; init; }
    /// <summary>The source file's path. <c>include_bytes</c> paths and imports of your own modules are relative to its directory.</summary>
    public string? SourcePath { get; init; }
    /// <summary>The program's folder for a source without a <see cref="SourcePath"/>; the current folder if null.</summary>
    internal string? SourceFolder { get; init; }
    /// <summary>Where <c>import</c> looks first; <see cref="GrousyCompiler.DefaultLibraryDirectory"/> if null.</summary>
    public string? LibraryDirectory { get; init; }
    /// <summary>Report only the first this many errors (<c>--max-errors</c>); null for no limit.</summary>
    public int? MaxErrors { get; init; }
    /// <summary>Report warnings (spec 13), leave them out (<c>--no-warnings</c>), or report each as an error (<c>--warnings-as-errors</c>).</summary>
    public WarningMode Warnings { get; init; } = WarningMode.Report;
    /// <summary>Warn about library modules too, which programs never are (for the repository's test of its library).</summary>
    public bool WarnLibrary { get; init; }
    /// <summary>Run the optimizer over each function (<see cref="GrousyCompiler.Compile"/> only). Off only in tests, which compare a program's results both ways.</summary>
    public bool Optimize { get; init; } = true;
    /// <summary>
    /// The text of a module open in an editor, by its full path, used in place of the file on disk; null for a file that
    /// is not open (a language server's unsaved text, M28). The main file's text is the source itself.
    /// </summary>
    public Func<string, string?>? OpenFile { get; init; }
    /// <summary>
    /// The project's build this compile is (spec 12.4): its target, used when <see cref="Platform"/> is null, and its map and
    /// cartridge, which take the place of a <c>memory</c> block. Null for a source built with its platform's map.
    /// </summary>
    internal Projects.ProjectBuild? Build { get; init; }

    /// <summary>The target: <see cref="Platform"/>, the build's, or the C64.</summary>
    internal Platform TargetFor() => Platform ?? Build?.Platform ?? Catalog.Default;

    /// <summary>
    /// <see cref="Platforms"/>, or the built-in platforms; with <see cref="Platform"/> itself when it is not one of them, so that
    /// its package's modules are library modules, whose parameters its variants set.
    /// </summary>
    internal PlatformCatalog Catalog
    {
        get
        {
            var catalog = Platforms ?? Build?.Platforms ?? PlatformCatalog.BuiltIn;
            return Platform is { } own && catalog.All.All(p => p.Folder != own.Folder) ? catalog.WithProject([own]) : catalog;
        }
    }
}

/// <summary>
/// What the checks found (<see cref="GrousyCompiler.Check"/>), without building: the files as parsed and
/// declared, also when they have errors, and every error and warning.
/// </summary>
public sealed record CheckResult
{
    internal CheckResult(IReadOnlyList<Module> modules, CheckedProgram? program, IReadOnlyList<CompileError> all, bool moreNotReported) =>
        (Modules, Program, All, MoreNotReported) = (modules, program, all, moreNotReported);

    /// <summary>
    /// The main file (last) and the modules it imports, with their syntax trees and scopes; empty if the main file could not be loaded.
    /// Internal, as the syntax tree is: for the language server (architecture review finding 12).
    /// </summary>
    internal IReadOnlyList<Module> Modules { get; }
    /// <summary>The checked program, or null when there are errors. Internal, as the symbols are: for the language server.</summary>
    internal CheckedProgram? Program { get; }
    /// <summary>The errors and warnings, sorted by place (spec 13).</summary>
    public IReadOnlyList<CompileError> All { get; }
    /// <summary><c>--max-errors</c> stopped the checks: more errors were not reported.</summary>
    public bool MoreNotReported { get; }
    public IReadOnlyList<CompileError> Errors => All.Where(e => !e.IsWarning).ToList();
    public IReadOnlyList<CompileError> Warnings => All.Where(e => e.IsWarning).ToList();
    /// <summary>The checks found no error. The build may still find one (allocation, code generation, layout): see <see cref="GrousyCompiler.Check"/>.</summary>
    public bool Ok => Program is not null;

    /// <summary>The errors and warnings as tools report them (<c>grousy --json</c>); <paramref name="defaultFile"/> for source given without a path.</summary>
    public IReadOnlyList<Tools.Diagnostic> Diagnostics(string defaultFile) => All.Select(e => Tools.Diagnostic.From(e, defaultFile)).ToList();
}

public static partial class GrousyCompiler
{
    /// <summary>The standard library: the <c>lib</c> folder next to the compiler.</summary>
    public static string DefaultLibraryDirectory => Path.Combine(AppContext.BaseDirectory, "lib");

    /// <exception cref="CompileError">
    /// The first error. Errors found by the parser and the checks are all reported (spec 13): <see cref="CompileError.All"/>
    /// has them sorted by place. Allocation, code generation and layout run only without them, and report one error.
    /// </exception>
    /// <param name="options">The target, the paths, the limits and the warnings (<see cref="CompileOptions"/>); null for the defaults.</param>
    public static CompileResult Compile(string source, CompileOptions? options = null) =>
        OnLargeStack(() => CompileHere(source, options ?? new()));

    /// <summary>
    /// Parses and checks a program without building it, and never throws a <see cref="CompileError"/>:
    /// the errors and warnings are in the result, with the files as far as they were understood (for a
    /// language server, M28). The checks are those of <see cref="Compile"/>, with the same errors. Errors that
    /// only allocation, code generation and layout find (zero page full, an area too small, a fixed address
    /// over the program) come from <see cref="Compile"/> only.
    /// </summary>
    /// <param name="options">The target, the paths, the limits and the warnings (<see cref="CompileOptions"/>); null for the defaults.</param>
    public static CheckResult Check(string source, CompileOptions? options = null) =>
        OnLargeStack(() =>
        {
            options ??= new();
            var checking = new Checking(options.TargetFor(), options);
            try
            {
                var program = checking.Run(source);
                return new CheckResult(checking.Modules, program, checking.Warnings, false);
            }
            catch (CompileError e)
            {
                return new CheckResult(checking.Modules, null, e.WithWarnings, e.MoreNotReported);
            }
        });

    /// <summary>
    /// The stack a compile runs on. The passes walk the syntax tree by recursion, up to
    /// <see cref="Parser.MaxDepth"/> levels deep, which takes a few kilobytes a level in the checker; the
    /// caller's stack (1 MB on Windows) is too small for that. Reserved, not committed.
    /// </summary>
    private const int StackSize = 64 * 1024 * 1024;

    /// <summary>Runs <paramref name="work"/> on a thread with a <see cref="StackSize"/> stack and returns its result or throws its exception.</summary>
    private static T OnLargeStack<T>(Func<T> work)
    {
        T result = default!;
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? error = null;
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        var uiCulture = System.Globalization.CultureInfo.CurrentUICulture;
        var thread = new Thread(() =>
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
            System.Globalization.CultureInfo.CurrentUICulture = uiCulture;
            try { result = work(); }
            catch (Exception e) { error = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e); }
        }, StackSize);
        thread.Start();
        thread.Join();
        error?.Throw();
        return result;
    }

    private static CompileResult CompileHere(string source, CompileOptions options)
    {
        var platform = options.TargetFor();
        var checking = new Checking(platform, options);
        var program = checking.Run(source);
        try
        {
            var result = Build(program, platform, options.SourcePath, options.Optimize, options.Labels ?? platform.Labels);
            result.Warnings = checking.WithBuildWarnings(result.Warnings);
            return result;
        }
        catch (CompileError e) when (checking.HasWarnings)
        {
            throw checking.WithWarnings(e);
        }
    }

    /// <summary>
    /// The first half of a compile, shared by <see cref="Compile"/> and <see cref="Check"/>: loading, parsing
    /// and the checks, with every error and warning they find (spec 13).
    /// </summary>
    private sealed class Checking(Platform platform, CompileOptions options)
    {
        private readonly ErrorList _errors = new(options.MaxErrors);
        private readonly List<CompileError>? _found = options.Warnings == WarningMode.Off ? null : [];

        /// <summary>The files loaded, as far as they were (see <see cref="CheckResult.Modules"/>).</summary>
        public List<Module> Modules { get; private set; } = [];
        public bool HasWarnings => _found is { Count: > 0 };
        /// <summary>The warnings, sorted by place.</summary>
        public IReadOnlyList<CompileError> Warnings => _found is null ? [] : _errors.Sort(_found);

        /// <summary><see cref="Warnings"/> with those the build found, thrown as errors with <c>--warnings-as-errors</c>.</summary>
        public IReadOnlyList<CompileError> WithBuildWarnings(IReadOnlyList<CompileError> build)
        {
            _found?.AddRange(build);
            if (options.Warnings == WarningMode.AsErrors && HasWarnings) ThrowWarningsAsErrors();
            return Warnings;
        }

        /// <exception cref="CompileError">The first error, carrying all of them and the warnings.</exception>
        public CheckedProgram Run(string source)
        {
            var files = new SourceFiles(options.OpenFile);
            Modules = ModuleLoader.Load(source, options.SourcePath, platform, options.Catalog, options.LibraryDirectory ?? DefaultLibraryDirectory, files, _errors, BuildFiles, options.SourceFolder);
            if (options.Build?.Memory is { } map && Modules.Count > 0) UseBuildMap(Modules[^1].Syntax, map);
            CheckedProgram program;
            // Warnings are found only when the checks found no error; a later error (the call graph's, allocation,
            // layout) is reported with them, sorted by place (spec 13).
            try { program = Checker.Check(Modules, platform, files, _errors, _found, options.WarnLibrary); }
            catch (CompileError e) when (HasWarnings)
            {
                throw WithWarnings(e);
            }
            if (options.Warnings == WarningMode.AsErrors && HasWarnings) ThrowWarningsAsErrors();
            return program;
        }

        /// <summary>
        /// The startup and per-bank files (spec 12.2, "Startup files"): the build's own startup, else the board's, else the
        /// platform's; and the board's per-bank file. A package's file is found in its folder, then its parents'.
        /// </summary>
        private IReadOnlyList<BuildFile> BuildFiles(ProgramSyntax main)
        {
            // A binary without main is called by another program, which started the machine (spec 12.3).
            if (!main.Functions.Any(f => f.Name == "main")) return [];
            var line = options.Build?.Memory is { } map ? map.Cartridge : main.Memory?.Cartridge;
            var board = line is null ? null : platform.Boards.FirstOrDefault(b => b.Name == line.Board);
            var files = new List<BuildFile>();
            string InPackage(string name) =>
                options.Catalog.LibraryFolders(platform).Select(f => Path.Combine(f, name)).FirstOrDefault(File.Exists) ?? Path.Combine(platform.Folder, name);
            var startup = options.Build?.Startup ?? ((board?.Startup ?? platform.Startup) is { } file ? InPackage(file) : null);
            if (startup is not null) files.Add(new BuildFile(startup, ModuleRole.Startup));
            if (board?.EachBankFile is { } each) files.Add(new BuildFile(InPackage(each), ModuleRole.EachBank));
            return files;
        }

        /// <summary>The build's map and cartridge are the main file's (spec 8.4, 12.4), its ranges read with the main file's imports.</summary>
        private static void UseBuildMap(ProgramSyntax main, MemoryDecl map) =>
            main.Memory = Projects.MemoryMap.ForProgram(map, main.Imports.Select(i => i.Name));

        /// <summary>
        /// A later error with the warnings found before it, as a new error (it is not changed); with
        /// <c>--warnings-as-errors</c>, the warnings are thrown as errors instead.
        /// </summary>
        public CompileError WithWarnings(CompileError e)
        {
            if (options.Warnings == WarningMode.AsErrors) ThrowWarningsAsErrors();
            return e.Carrying(e.All.Skip(1).ToList(), e.MoreNotReported, copy => _errors.Sort(copy.All.Concat(_found!)));
        }

        // --warnings-as-errors: each warning is an error, and the build stops (spec 13).
        private void ThrowWarningsAsErrors()
        {
            foreach (var w in _found!) _errors.Add(new CompileError(w.Pos, w.Parts) { End = w.End });
            _errors.ThrowIfAny();
        }
    }

    private static string Bytes(int n) => n == 1 ? "1 byte" : $"{n} bytes";

    internal static string Plural(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";

    /// <summary>A program's export table is placed like fixed data: in a program or reserved area (spec 12.3).</summary>
    private static void CheckExportTable(CheckedProgram program, AddressRange range)
    {
        var layout = program.Layout;
        if (layout.Program.Concat(layout.Reserved).Any(a => a.Contains(range))) return;
        throw new CompileError(program.Modules[^1].Syntax.ExportTable!.Address,
            $"The export table at {range} is not in a program or reserved area. " + $"Program areas: {MemoryLayout.List(layout.Program)}; reserved: {(layout.Reserved.Count == 0 ? "none" : MemoryLayout.List(layout.Reserved))}.", "Give it an address in one of them", "E0104");
    }

    /// <summary>
    /// Data placed with <c>@ address</c> must lie in a program or reserved area (spec 8.4): anywhere
    /// else is memory the program was not given.
    /// </summary>
    private static void CheckFixedData(CheckedProgram program, RamPlan plan)
    {
        var layout = program.Layout;
        foreach (var g in plan.FixedImageGlobals.Where(g => g.FixedAddress is not null && g.Module is not { StartsInBank: true }))
        {
            var range = new AddressRange(g.Address, g.Address + g.Type.Size - 1);
            if (g.OverlayArea is { } areaName)
            {
                if (layout.PlacedArea(areaName) is { } own && own.Contains(range)) continue;
                throw new CompileError(g.Pos,
                    $"'{g.Name}' at {range} is outside the {(g.Module!.InBank ? "bank" : "overlay")} area {areaName}" +
                    (layout.PlacedArea(areaName) is { } a0 ? $" ({a0})" : "") +
                    ", where its module is loaded. Fixed data of an overlay module must lie in its own area;", "Put data for the resident program in the main file or a resident module", "E0718");
            }
            foreach (var (areaName2, area2) in layout.Overlays.Concat(layout.Banks))
                    if (area2.Overlaps(range))
                        throw new CompileError(g.Pos,
                            $"'{g.Name}' at {range} is in the overlay area {areaName2} ({area2}), but it belongs to the resident program. Fixed data in an overlay area belongs in an overlay module, which is loaded there.", "Move it to that module", "E0105");
            if (InGivenArea(range)) continue;
            // The startup file's data is not the user's: what they can move is their range.
            if (g.Module?.Role == ModuleRole.Startup && layout.MapRangeOver(range) is var (covering, line))
                throw new CompileError(line,
                    $"{covering} ({MemoryLayout.Describe(line)}) overlaps {range}, where the startup file places '{g.Name}'.", "Move the range, or make it smaller", "E1020");
            throw new CompileError(g.Pos,
                $"'{g.Name}' at {range} is not in a program or reserved area. " + $"Program areas: {MemoryLayout.List(layout.Program)}; reserved: {(layout.Reserved.Count == 0 ? "none" : MemoryLayout.List(layout.Reserved))}.", "Add a \"reserved\" range for it to the build's \"memory\" in grousy.json", "E0106");
        }
        // Data that a cartridge's startup code copies may also go in the RAM for variables, as in a program file.
        foreach (var g in plan.CopiedData.Where(g => g.FixedAddress is not null))
            if (new AddressRange(g.Address, g.Address + g.Type.Size - 1) is var range && !InGivenArea(range) && !layout.VariableRam.Any(m => m.Any(a => a.Contains(range))))
                throw new CompileError(g.Pos,
                    $"'{g.Name}' at {range} is not in the RAM for variables or a reserved area. RAM: {MemoryLayout.List(layout.VariableRam.SelectMany(m => m))}; reserved: {(layout.Reserved.Count == 0 ? "none" : MemoryLayout.List(layout.Reserved))}.", "Add a \"reserved\" range for it to the build's \"memory\" in grousy.json", "E1018");

        bool InGivenArea(AddressRange range) => layout.Program.Concat(layout.Reserved).Any(a => a.Contains(range));
    }

    /// <summary>
    /// A fixed-address variable must not overlap the program, its data or the variables the compiler
    /// places (spec 4); a growing program would otherwise overwrite it silently. Fixed-address
    /// variables may overlap each other (but two 16-bit ones by one byte: <c>Checker.CheckHalfOverlaps</c>).
    /// </summary>
    private static void CheckFixedAddresses(CheckedProgram program, Platform platform, AssembledCode code, RamPlan plan)
    {
        var inZeroPage = program.Globals.Where(g => g.FixedAddress is null && g.Region is null)
            .Concat(program.Functions.SelectMany(f => f.FrameVariables))
            .Where(v => v.Address is >= 0 and < 0x100).ToList();
        var zeroPage = program.Layout.ZeroPage;
        foreach (var g in program.Globals)
        {
            if (g.FixedAddress is not int first || g.IsData) continue;
            var range = new AddressRange(first, first + g.Type.Size - 1);
            foreach (var area in code.Areas)
            {
                var used = new AddressRange(area.Free.First, area.UsedEnd - 1);
                // Memory kept free for a routine at a fixed address has none of them: the program may place its own variable there (spec 6.6).
                if (area.UsedEnd > area.Free.First && program.Layout.WithoutKeptFree([used]).Any(range.Overlaps))
                    throw new CompileError(g.Pos,
                        $"'{g.Name}' at {range} overlaps the program and its variables at {used}.", $"Move '{g.Name}', or make the program smaller", "E0107") { Reason = new OverlapsPlaced() };
            }
            // In a machine with RAM under the cartridge, a bank is ROM over that RAM, which a variable may use (decision 2026-12-27).
            foreach (var module in code.Sections.Where(s => s.Overlay is not null && s.Size > 0 && program.Layout.Cartridge?.Board is not ({ RunsFromRam: true } or { InRamMachine: true })).GroupBy(s => s.Overlay!))
            {
                var file = new AddressRange(module.Min(s => s.Address), module.Max(s => s.Address + s.Size - 1));
                if (!g.DeclaredVolatile && module.Any(s => range.Overlaps(new AddressRange(s.Address, s.Address + s.Size - 1))))
                    throw new CompileError(g.Pos,
                        $"'{g.Name}' at {range} overlaps the overlay {module.Key} at {file}, which is loaded there.", $"Declare it 'volatile var {g.Name}' if the overlap is intended; otherwise name the overlay's own variable ({module.Key}.name) or move '{g.Name}' out of the overlay's area", "E0108") { Reason = new OverlapsPlaced() };
            }
            foreach (var (regionName, use) in plan.RegionUse)
                if (range.Overlaps(use))
                    throw new CompileError(g.Pos,
                        $"'{g.Name}' at {range} overlaps the variables the compiler placed in region '{regionName}' at {use}.", $"Move '{g.Name}', or place it with the region", "E0109") { Reason = new OverlapsPlaced() };
            foreach (var section in code.Sections.Concat(plan.CopiedSections).Where(s => s.IsFixed && s.Size > 0 && (s.Overlay is null || (g.Module?.OverlayArea is not null && g.Module.Unit == s.Overlay))))
                if (range.Overlaps(new AddressRange(section.Address, section.Address + section.Size - 1)))
                    throw new CompileError(g.Pos,
                        $"'{g.Name}' at {range} overlaps the data '{section.Name}' at {new AddressRange(section.Address, section.Address + section.Size - 1)}.", "Move one of them", "E0110") { Reason = new OverlapsPlaced() };
            foreach (var v in inZeroPage)
                if (first <= v.Address + v.Type.Size - 1 && range.Last >= v.Address)
                    throw new CompileError(g.Pos,
                        $"'{g.Name}' at {range} overlaps '{v.QualifiedName}' at {new AddressRange(v.Address, v.Address + v.Type.Size - 1)}, " + "which the compiler placed in zero page.", $"Move '{g.Name}' out of {MemoryLayout.ListZeroPage(zeroPage)}", "E0111") { Reason = new OverlapsPlaced() };
        }
    }

    /// <summary>
    /// The compiler's part of the startup code: set up zero-page globals and clear the uninitialized ones in RAM
    /// (except noinit ones).
    /// </summary>
    /// <param name="ramCleared">The startup file cleared all of RAM (<c>build.setup_values</c>): zeros are not stored again.</param>
    /// <param name="cld">Starts with <c>cld</c>: there is no startup file, whose own steps clear the decimal flag.</param>
    private static List<AsmItem> Startup(RamPlan plan, Func<FunctionSymbol, Label> labelOf, bool ramCleared = false, bool cld = true)
    {
        var items = new List<AsmItem>();
        if (cld) items.Add(new Instr(Cld));

        int? a = null;
        foreach (var g in plan.ZeroPageGlobals.Where(g => !g.NoInit && !(ramCleared && g.InitialBytes is null)))
        {
            var bytes = ByteLayout(g, g.InitialBytes ?? new byte[g.Type.Size]);
            var addresses = AddressBytes(g);
            // Four zeros or more: ldx #n / sta a-1,x / dex / bne is 7 bytes, a sta for each byte 2n (V2 fixes 1).
            // Not where a-1 is not in zero page.
            if (bytes.Length is >= 4 and <= 255 && addresses.Count == 0 && g.Address > 0 && bytes.All(b => b == 0))
            {
                if (a != 0) items.Add(new Instr(Lda, Immediate, new Imm(0)));
                a = 0;
                var loop = new Label($"clear_{g.QualifiedName}");
                items.Add(new Instr(Ldx, Immediate, new Imm(bytes.Length)));
                items.Add(new LabelDef(loop));
                items.Add(new Instr(Sta, AbsoluteX, new VarOperand(g, -1)));
                items.Add(new Instr(Dex));
                items.Add(new Instr(Bne, Relative, new LabelOperand(loop)));
                continue;
            }
            for (int i = 0; i < bytes.Length; i++)
            {
                if (addresses.TryGetValue(i, out var f))
                {
                    Operand half = f.Fill.Function is { } fn
                        ? new ImmLabelByte(labelOf(fn), f.High, f.Fill.Offset)
                        : new ImmVarByte(f.Fill.Variable!, f.High, f.Fill.Offset);
                    items.Add(new Instr(Lda, Immediate, half));
                    a = null;
                }
                else if (a != bytes[i])
                {
                    items.Add(new Instr(Lda, Immediate, new Imm(bytes[i])));
                    a = bytes[i];
                }
                items.Add(new Instr(Sta, Absolute, new VarOperand(g, i)));
            }
        }

        foreach (var run in plan.CopiedRuns)
        {
            items.Add(new Comment($"copy {run.Names} to ${run.Address:X4}"));
            CopyData(items, run);
        }
        foreach (var block in plan.Blocks.Where(b => b.CopiedSize > 0))
        {
            items.Add(new Comment("copy the initial values from ROM"));
            CopyBlock(items, block.CopiedSize, p => new LabelOperand(block.Initial, p), p => new LabelOperand(block.Start, block.CopiedStart + p), "copy");
        }
        if (ramCleared) return items;
        foreach (var block in plan.Blocks.Where(b => b.AlignedZeroedSize > 0))
            ClearBlock(items, block.AlignedZeroedSize, p => new LabelOperand(block.Start, block.AlignedZeroedStart + p), "clear_aligned");
        foreach (var block in plan.Blocks.Where(b => b.ZeroedSize > 0))
            ClearBlock(items, block.ZeroedSize, p => new LabelOperand(block.Start, block.ZeroedStart + p), "clear");
        foreach (var block in plan.RegionClears)
            ClearBlock(items, block.Size, p => new AddrOperand(block.First + p), $"clear_{block.First:X4}_");
        return items;
    }

    /// <summary>Zeroes <paramref name="size"/> bytes, 256 at a time; <paramref name="at"/> gives the address of byte <c>p</c>.</summary>
    private static void ClearBlock(List<AsmItem> items, int size, Func<int, Operand> at, string name)
    {
        items.Add(new Instr(Lda, Immediate, new Imm(0)));
        for (int p = 0; p < size / 256; p++)
        {
            var loop = new Label($"{name}{p}");
            items.Add(new Instr(Ldx, Immediate, new Imm(0)));
            items.Add(new LabelDef(loop));
            items.Add(new Instr(Sta, AbsoluteX, at(p * 256)));
            items.Add(new Instr(Inx));
            items.Add(new Instr(Bne, Relative, new LabelOperand(loop)));
        }
        int rest = size % 256;
        if (rest > 0)
        {
            var loop = new Label(name);
            items.Add(new Instr(Ldx, Immediate, new Imm(rest)));
            items.Add(new LabelDef(loop));
            items.Add(new Instr(Sta, AbsoluteX, at(size / 256 * 256 - 1)));
            items.Add(new Instr(Dex));
            items.Add(new Instr(Bne, Relative, new LabelOperand(loop)));
        }
    }

    /// <summary>
    /// Copies <paramref name="size"/> bytes from <paramref name="from"/> to <paramref name="to"/>, 256 at a time,
    /// as <see cref="ClearBlock"/> clears: the startup code's copy of the initial values from ROM to RAM.
    /// </summary>
    private static void CopyBlock(List<AsmItem> items, int size, Func<int, Operand> from, Func<int, Operand> to, string name)
    {
        for (int p = 0; p < size / 256; p++)
        {
            var loop = new Label($"{name}{p}");
            items.Add(new Instr(Ldx, Immediate, new Imm(0)));
            items.Add(new LabelDef(loop));
            items.Add(new Instr(Lda, AbsoluteX, from(p * 256)));
            items.Add(new Instr(Sta, AbsoluteX, to(p * 256)));
            items.Add(new Instr(Inx));
            items.Add(new Instr(Bne, Relative, new LabelOperand(loop)));
        }
        int rest = size % 256;
        if (rest > 0)
        {
            var loop = new Label(name);
            items.Add(new Instr(Ldx, Immediate, new Imm(rest)));
            items.Add(new LabelDef(loop));
            items.Add(new Instr(Lda, AbsoluteX, from(size / 256 * 256 - 1)));
            items.Add(new Instr(Sta, AbsoluteX, to(size / 256 * 256 - 1)));
            items.Add(new Instr(Dex));
            items.Add(new Instr(Bne, Relative, new LabelOperand(loop)));
        }
    }

    /// <summary>
    /// Copies data to its place in RAM: its whole pages in one loop, 6 bytes for each, since a screen or a character set has several;
    /// then the rest, as <see cref="CopyBlock"/> does.
    /// </summary>
    private static void CopyData(List<AsmItem> items, CopiedRun run)
    {
        string name = $"copy_{run.Bytes.Name}";
        int pages = run.Size / 256;
        if (pages > 0)
        {
            var loop = new Label($"{name}_pages");
            items.Add(new Instr(Ldx, Immediate, new Imm(0)));
            items.Add(new LabelDef(loop));
            for (int p = 0; p < pages; p++)
            {
                items.Add(new Instr(Lda, AbsoluteX, new LabelOperand(run.Bytes, p * 256)));
                items.Add(new Instr(Sta, AbsoluteX, new AddrOperand(run.Address + p * 256)));
            }
            items.Add(new Instr(Inx));
            items.Add(new Instr(Bne, Relative, new LabelOperand(loop)));
        }
        CopyBlock(items, run.Size % 256, p => new LabelOperand(run.Bytes, pages * 256 + p), p => new AddrOperand(run.Address + pages * 256 + p), name);
    }

    /// <summary>The bytes in ROM of data that the startup code copies to RAM.</summary>
    private static List<AsmItem> CopiedData(CopiedRun run, Func<FunctionSymbol, Label> labelOf) =>
        [new SectionStart(run.Names), new LabelDef(run.Bytes), .. run.Data.SelectMany(g => ImageBytes(g, labelOf))];

    /// <summary>The initial values of the variables the startup code copies to RAM: their bytes in the block's order, gaps as zeros.</summary>
    private static List<AsmItem> InitialValues(RamBlock block, Func<FunctionSymbol, Label> labelOf)
    {
        var items = new List<AsmItem> { new SectionStart("initial values"), new LabelDef(block.Initial) };
        int at = block.CopiedStart;
        foreach (var (g, offset) in block.CopiedGlobals.OrderBy(e => e.Offset))
        {
            if (offset > at) items.Add(new DataBytes(new byte[offset - at]));
            items.AddRange(ImageBytes(g, labelOf));
            at = offset + g.Type.Size;
        }
        return items;
    }

    /// <summary>
    /// The initial value of a global in the program image. Addresses in it (spec 4) are filled in
    /// by the assembler from the functions' labels and the variables' addresses.
    /// </summary>
    internal static IEnumerable<AsmItem> ImageBytes(VariableSymbol g, Func<FunctionSymbol, Label> labelOf)
    {
        var bytes = ByteLayout(g, g.InitialBytes ?? new byte[g.Type.Size]);
        int start = 0;
        foreach (var (at, (fill, high)) in AddressBytes(g).OrderBy(f => f.Key))
        {
            if (at > start) yield return new DataBytes(bytes[start..at]);
            yield return new AddressByte(fill.Function is { } f ? labelOf(f) : null, fill.Variable, fill.Offset, high, fill.Name);
            start = at + 1;
        }
        if (start < bytes.Length) yield return new DataBytes(bytes[start..]);
    }

    /// <summary>Where the bytes of addresses are in a global's memory layout, and which half of the address each is.</summary>
    private static Dictionary<int, (AddressFill Fill, bool High)> AddressBytes(VariableSymbol g)
    {
        var bytes = new Dictionary<int, (AddressFill, bool)>();
        foreach (var fill in g.AddressFills)
        {
            if (fill.Part == AddressPart.Word)
            {
                bytes[LayoutIndex(g, fill.Index)] = (fill, false);
                bytes[LayoutIndex(g, fill.Index + 1)] = (fill, true);
            }
            else bytes[LayoutIndex(g, fill.Index)] = (fill, fill.Part == AddressPart.High);
        }
        return bytes;
    }

    /// <summary>Where byte <paramref name="i"/> of a value is in its memory layout (see <see cref="ByteLayout"/>).</summary>
    internal static int LayoutIndex(VariableSymbol v, int i)
    {
        if (!v.Type.IsArray || v.Type.Element!.Size == 1 || v.Type.Linear) return i;
        int size = v.Type.Element.Size;
        return i % size * v.Type.Length + i / size;
    }

    /// <summary>
    /// Converts a value's bytes (elements in order, each little endian or in its record's layout) to
    /// its layout in memory: an array of 16-bit values or of structs, unless linear, is split into one
    /// table per element byte (spec 3.2, 3.3): byte k of element i is at k * length + i.
    /// </summary>
    internal static byte[] ByteLayout(VariableSymbol v, byte[] bytes)
    {
        if (!v.Type.IsArray || v.Type.Element!.Size == 1 || v.Type.Linear) return bytes;
        var split = new byte[bytes.Length];
        for (int i = 0; i < bytes.Length; i++) split[LayoutIndex(v, i)] = bytes[i];
        return split;
    }
}

/// <summary>
/// What <c>grousy run</c>'s machines read of a build beyond its image and entry (architecture review finding 14): the
/// bank window, the encoding its screen shows in, and whether it sets the IRQ vector. A machine's new need goes here,
/// not onto <see cref="CompileResult"/>.
/// </summary>
public sealed record RunFacts
{
    /// <summary>The windows where the program switches banks (UxROM's $8000-$BFFF): code there is told apart by the bank selected.</summary>
    public IReadOnlyList<AddressRange> BankWindows { get; init; } = [];
    /// <summary>The place (<see cref="CodePlace"/>) of the code at <paramref name="address"/>, with the bank <paramref name="bankAt"/> gives in a window.</summary>
    public int PlaceOf(int address, Func<int, int> bankAt)
    {
        foreach (var w in BankWindows)
            if (address >= w.First && address <= w.Last) return CodePlace.Of(address, bankAt(address));
        return address;
    }
    /// <summary>The encoding of the program's literals without a prefix, for showing its screen as text (NES: its nametable); null when it has none.</summary>
    public CharEncoding? TextEncoding { get; init; }
    /// <summary>On a cartridge: the program sets the IRQ vector, so <c>grousy run</c> runs its handler on <c>brk</c> (spec 12.2).</summary>
    public bool SetsIrqVector { get; init; }
    /// <summary>The cartridge's board, whose bank register (<see cref="Board.Run"/>) the run models; null without a cartridge.</summary>
    public Board? Board { get; init; }
    /// <summary>A cartridge's ROM as the CPU sees it, by address; empty for a program loaded into RAM, and where the machine's chips lay out the file.</summary>
    public IReadOnlyList<(int Address, byte[] Bytes)> Rom { get; init; } = [];
    /// <summary>A cartridge's banks in order, for a machine without chips, which shows them in <see cref="Board.BankWindows"/>; empty without banks.</summary>
    public byte[] Banks { get; init; } = [];
}
