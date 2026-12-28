using System.Text;
using Grousy.Compiler.Backend;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler;

/// <summary>Allocation, code generation and layout: <see cref="Builder"/> and the results passed between its steps.</summary>
public static partial class GrousyCompiler
{
    /// <summary>Allocation, code generation and layout, for a program whose checks found no error.</summary>
    private static CompileResult Build(CheckedProgram program, Platform platform, string? sourcePath, bool optimize, LabelFormat labelFormat) =>
        new Builder(program, platform, sourcePath, optimize, labelFormat).Run();

    /// <summary>The assembled program: the variables' plan and the items it was assembled from.</summary>
    private sealed record Assembled(RamPlan Plan, List<AsmItem> Items, AssembledCode Code);

    /// <summary>The program file and its image: every byte from <see cref="LoadAddress"/> to <see cref="End"/>, gaps as zeros.</summary>
    /// <param name="Banks">The modules in banks, in the order the main file imports them (the order a bank is filled in, spec 8.5).</param>
    private sealed record ProgramFile(byte[] File, byte[] Image, int LoadAddress, int End, List<Module> Banks);

    /// <summary>One entry of a binary's or a program's table: its routine, its address, and the registers it changes.</summary>
    private sealed record TableEntry(string Name, FunctionSymbol? Function, int Address, CpuState Changed);

    /// <summary>
    /// The steps of a build, in order (<see cref="Run"/>). What every step reads (the program, the
    /// platform, the startup code's labels) is set once here; what a step makes is its return value.
    /// </summary>
    private sealed partial class Builder(CheckedProgram program, Platform platform, string? sourcePath, bool optimize, LabelFormat labelFormat)
    {
        private readonly CodeGen gen = new(program, platform.InstructionSet, optimize);
        private readonly MemoryLayout layout = program.Layout;
        private readonly bool binary = program.IsBinary;

        private readonly Label start = new("start"), halt = new("halt"), setup = new("setup"), setupValues = new("setup_values");

        private OutputBuild? output;
        /// <summary>
        /// What the program's kind of file adds to the build (<see cref="OutputFormat"/>): the platform's, or for a
        /// binary without main the plain one, with no startup code of its own.
        /// </summary>
        private OutputBuild Output => output ??= (binary ? PlainFormat : Format).Begin(new OutputBuild.Inputs(program, platform, binary ? PlainFormat : Format, gen.LabelOf, start, f => gen.FunctionItems[f]));

        private OutputFormat? format, plainFormat;
        /// <summary>The program file's writer and the plain files' (overlays, a binary without main), from the plug-ins.</summary>
        /// A platform without a writer of its own requires a board (question 242 (c)), which the checks found, and each board names its writer.
        private OutputFormat Format => format ??= PluginLoader.Writer(platform, (layout.Cartridge?.Board.Writer ?? platform.Writer)!);
        private OutputFormat PlainFormat => plainFormat ??= platform.PlainWriter is { } plain ? PluginLoader.Writer(platform, plain) : Format;

        private RegisterUse? use;
        /// <summary>The registers each function changes, made once the code is generated.</summary>
        private RegisterUse Use => use ??= new RegisterUse(gen, program.Functions);

        public CompileResult Run()
        {
            gen.BuildLabel = BuildLabel;
            if (Output.StartupBank is not null)
                foreach (var m in program.Modules.Where(m => m.Role != ModuleRole.Ordinary)) m.StartsInBank = true;
            var functionCode = gen.GenerateFunctions();
            var assembled = AssembleWithRetries(functionCode);
            var binaryTable = binary ? BinaryTable(assembled.Items) : null;
            CheckKeeps(binaryTable);
            var file = WriteFile(assembled);
            var (symbols, variables) = SymbolTables();
            // The emulators accept dots inside labels, so names stay as in the listing and cannot clash (util.bump, util_bump).
            var labelFiles = labelFormat.WriteFiles(symbols, Output.LabelPlaces(file.Banks));
            var (entries, apiName, apiModule) = InterfaceModule(binaryTable, assembled, file);
            var overlayFiles = OverlayFiles(assembled.Code);
            var code = assembled.Code;
            return new CompileResult
            {
                Warnings = gen.Warnings,
                File = file.File,
                Image = file.Image,
                Segments = code.Segments,
                LoadAddress = file.LoadAddress,
                Platform = platform,
                FileExtension = (layout.Cartridge?.Board.FileExtension ?? platform.FileExtension)!,
                Entry = Output.Entry,
                HaltAddress = !binary && gen.MainNeverReturns ? CompileResult.NeverHalts : halt.Address,
                SourceFiles = program.Modules.Where(m => m.Path is not null).Select(m => m.Path!).ToList(),
                Listing = code.Listing,
                Symbols = symbols,
                Labels = string.Concat(labelFiles.Select(f => f.Text)), LabelFiles = labelFiles, LabelFormat = labelFormat,
                Report = Report(assembled, file, entries, overlayFiles),
                Sections = code.Sections,
                Areas = code.Areas,
                Entries = entries,
                Overlays = overlayFiles,
                ApiModule = apiModule,
                ApiModuleName = apiName,
                Instructions = code.Instructions,
                Variables = variables,
                DeclaredFunctions = program.Modules.SelectMany(m => m.Scope.Values.OfType<FunctionSymbol>()).Select(f => f.Name).ToHashSet(),
                Run = new RunFacts
                {
                    TextEncoding = program.TextEncoding,
                    BankWindows = Output.StartupBank is null ? [.. layout.Banks.Values.Select(b => layout.Cartridge!.Board.WindowOf(b).Area)] : [.. layout.Cartridge!.Board.BankWindows.Select(w => w.Area)],
                    SetsIrqVector = Output.SetsIrqVector,
                    Board = layout.Cartridge?.Board,
                    Rom = Output.Rom,
                    Banks = Output.Banks,
                },
            };
        }

        /// <summary>
        /// Allocates the variables and assembles the program, again until it fits. It repeats for three reasons:
        /// the variables placed by page did not fit (then one after another), the output joins its program areas
        /// (NROM's two), or the output's startup code depends on where the code went (the Apple II's copies).
        /// </summary>
        private Assembled AssembleWithRetries(List<AsmItem> functionCode)
        {
            // Indexed arrays placed so that they do not cross a page, with the variables starting on one;
            // if the program areas have no room for that, the variables are placed one after another (F12).
            var indexed = IndexedReads(functionCode);
            IReadOnlyList<AddressRange> codeAreas = layout.Program;
            for (bool byPage = true; ;)
            {
                var plan = Allocator.Allocate(program, byPage, indexed);
                Output.Allocated(plan);
                CheckPlan(plan);
                Output.Planned(plan);
                var (items, imageLabels) = Items(functionCode, plan);
                // Each overlay, and each bank (its modules together), is laid out from its area's start.
                var overlayAreas = program.Modules.Where(m => m.OverlayArea is not null).GroupBy(m => m.Unit!)
                    .ToDictionary(g => g.Key, g => layout.PlacedArea(g.First().OverlayArea!)!.Value);
                if (Output.StartupBank is { } startupBank) overlayAreas[startupBank.Unit] = startupBank.Area;
                // Placed by page, the variables may not fit, or may now overlap a fixed-address variable
                // (review M18 part 3, finding 1): then place them one after another. That try reports
                // any error as before. Only errors whose reason says they depend on the layout are retried
                // (review code-quality-backend 15); any other is the program's, whatever the layout.
                bool retryPlain = byPage && plan.Blocks.Any(b => b.PageArrays.Count > 0);
                AssembledCode? code;
                try
                {
                    code = Assembler.Assemble(items, Output.CodeAreas(codeAreas, plan), platform.InstructionSet, () =>
                    {
                        foreach (var (g, label) in imageLabels) g.Address = label.Address;
                        foreach (var block in plan.Blocks)
                            foreach (var (v, offset) in block.Variables) v.Address = block.Start.Address + offset;
                    }, overlayAreas, program.Modules.Where(m => m.ImportedBy is not null && m.OverlayArea is not null).GroupBy(m => m.Unit!).ToDictionary(g => g.Key, g => (g.First().Host ?? g.First()).ImportedBy!.Pos), layout.KeptFree.Select(k => k.Range).ToList());
                    if (code is not null) Output.CheckVariables(code);
                    if (code is not null) CheckFixedAddresses(program, platform, code, plan);
                    if (code is not null) CheckKeptFree(code, plan.CopiedSections);
                }
                catch (CompileError e) when (e.Reason is AreasFull && Output.Rejoined(codeAreas) is { } joined)
                {
                    codeAreas = joined;
                    byPage = true;
                    continue;
                }
                catch (CompileError e) when (e.Reason is AreasFull or OverlapsPlaced && retryPlain)
                {
                    byPage = false;
                    continue;
                }
                catch (CompileError e) when (e.Parts.Code == Assembler.NoRoomCode && Output.Full(e) is { } full)
                {
                    throw full;
                }
                if (code is null)
                {
                    // The variables placed by page have no start: one after another, unless only aligned variables are left to place the block for.
                    if (retryPlain) { byPage = false; continue; }
                    var widest = plan.Blocks.SelectMany(b => b.Globals).Select(e => e.Var).MaxBy(v => v.Alignment)!;
                    throw new CompileError(widest.Pos,
                        $"The variables after the program ({plan.Blocks.Sum(b => b.TotalSize)} bytes) must start where '{widest.Name}' is at a multiple of ${widest.Alignment:X}, and no program area has room for them there.", "Make a program area larger, or use a smaller alignment", "E0101");
                }
                if (!Output.Settled(code)) continue;
                return new Assembled(plan, items, code);
            }
        }

        /// <summary>Code or data where a routine at a fixed address writes (<c>changes</c>, spec 6.6): the build's map, or the data's own address, puts it there.</summary>
        private void CheckKeptFree(AssembledCode code, IEnumerable<PlacedSection> copied)
        {
            foreach (var kept in layout.KeptFree)
                if (code.Sections.Concat(copied).FirstOrDefault(s => s.Size > 0 && kept.Range.Overlaps(new AddressRange(s.Address, s.Address + s.Size - 1))) is { } section)
                {
                    var at = new AddressRange(section.Address, section.Address + section.Size - 1);
                    throw new CompileError(kept.Pos, section.IsFixed
                        ? new Message($"'{kept.Routine.Name}' writes to {kept.Range}, where the program places '{section.Name}' ({at}).", $"Move '{section.Name}'", "E0985")
                        : new Message($"'{kept.Routine.Name}' writes to {kept.Range}, where the build's memory map puts '{section.Name}' ({at}).", "Add a \"reserved\" range for it to the build's \"memory\" in grousy.json", "E0986"));
                }
        }

        /// <summary>The offsets each variable is read at with an index. Indexed reads only: a store or a read-modify-write takes the same cycles across a page.</summary>
        private static Dictionary<VariableSymbol, List<int>> IndexedReads(List<AsmItem> functionCode)
        {
            var indexed = new Dictionary<VariableSymbol, List<int>>();
            foreach (var i in functionCode.OfType<Instr>())
                if (MemoryUse.Of(i) is { Target: MemoryTarget.Element, Reads: true, Writes: false, Operand: { Variable: var v } o })
                    (indexed.TryGetValue(v.Storage, out var list) ? list : indexed[v.Storage] = []).Add(v.AliasOffset + o.Offset);
            return indexed;
        }

        /// <summary>The checks of an allocation that come before assembly.</summary>
        private void CheckPlan(RamPlan plan)
        {
            foreach (var v in program.Globals.Concat(program.Functions.SelectMany(f => f.FrameVariables)))
                if (v.Address is >= 0 and < 0x100 && v.FixedAddress is null)
                    foreach (int o in v.JumpVectorOffsets)
                        if (((v.Address + o) & 0xFF) == 0xFF)
                            throw new CompileError(v.Pos, $"'{v.Name}' is used as jmp ({v.Name}{o:+0;-0;''}) and was placed so that the vector starts at $FF, where the 6502 reads it wrongly.", "Place it at a fixed address whose low byte is not $FF", "E0102");

            // The C64's BASIC line must be where the file loads; a .xex names its run address, and a cartridge has no such header.
            if (!binary && layout.Cartridge is null && platform.Header.Length > 0 && layout.Program[0].First != platform.LoadAddress)
                throw new CompileError(program.Main.Pos,
                    $"A program with 'main' starts at ${platform.LoadAddress:X4}, where the {platform.Title} {platform.HeaderName} goes, but its first program area begins at ${layout.Program[0].First:X4}.",
                    layout.ProgramReplaced ? $"Start the build's first \"program\" range at ${platform.LoadAddress:X4}" : "Move the 'reserved' or 'region' range that covers it", "E0715");
            CheckFixedData(program, plan);
            Assembler.CheckFixedOverlaps(plan.CopiedSections);
            if (program.ExportTableAddress is int tableAt)
                CheckExportTable(program, new AddressRange(tableAt, tableAt + 3 * program.Exports.Count - 1));
        }

        /// <summary>
        /// What the assembler places: the startup code or the jump table, the functions, the tables after them,
        /// the globals' bytes, and the variables' blocks. The labels are those of the globals in the image.
        /// </summary>
        private (List<AsmItem> Items, Dictionary<VariableSymbol, Label> ImageLabels) Items(List<AsmItem> functionCode, RamPlan plan)
        {
            var items = binary ? JumpTable(plan) : Startup(plan);
            items.AddRange(binary || !gen.MainNeverReturns ? functionCode : MainFirst(functionCode));
            items.AddRange(Output.AfterCode());
            // Code in ROM (Platform.VariableRam): the initial values the startup code copies to RAM.
            foreach (var block in plan.Blocks.Where(b => b.CopiedSize > 0)) items.AddRange(InitialValues(block, gen.LabelOf));
            foreach (var run in plan.CopiedRuns) items.AddRange(CopiedData(run, gen.LabelOf));
            // implements (spec 8.5): a jmp at each interface routine's address, in the overlay's file; its code goes around them.
            foreach (var entry in program.Implementations)
            {
                items.Add(new SectionStart($"{entry.Interface.Name}.{entry.Name}", entry.Routine.FixedAddress, Overlay: entry.Module.Unit, Module: entry.Module.Name));
                items.Add(new Instr(Jmp, Absolute, new LabelOperand(gen.LabelOf(entry.Function))));
            }
            if (program.ExportTableAddress is int table)
            {
                // A program's export table: one jmp per function, in the order listed (spec 12.3).
                items.Add(new SectionStart("export table", table, Kind: SectionKind.ExportTable));
                foreach (var export in program.Exports)
                    items.Add(new Instr(Jmp, Absolute, new LabelOperand(gen.LabelOf(export))));
            }
            var imageLabels = ImageItems(items, plan);
            items.AddRange(plan.Blocks.Select(b => b.Reserve()));
            return (items, imageLabels);
        }

        /// <summary>
        /// A program's startup code (spec 12.2, "Startup files"): the startup file's <c>reset</c> first, with what the build adds
        /// after it (the Apple II's moves), then the compiler's part, <c>build.setup</c> or <c>build.setup_values</c> or both, as
        /// the file names them: the variables' setup, <c>jsr main</c> and the halt loop. Without a startup file the program starts
        /// in the compiler's part, with <c>cld</c>.
        /// </summary>
        private List<AsmItem> Startup(RamPlan plan)
        {
            // A cartridge is not loaded as a file: no header (spec 12.2). Its board's own is the startup file's data.
            var (header, name) = layout.Cartridge is null ? (platform.Header, platform.HeaderName) : ([], null);
            List<AsmItem> items = [new SectionStart("startup", Kind: SectionKind.Head, Title: name is null ? "startup code" : $"{name} and startup code"), new DataBytes(header)];
            if (Output.StartupBank is null) items.AddRange([new LabelDef(start), new Comment("startup")]);
            if (program.Reset is not { } reset)
            {
                items.AddRange(GrousyCompiler.Startup(plan, gen.LabelOf));
                CallMain(items, first: true);
                return items;
            }
            if (Output.StartupBank is null)
            {
                items.AddRange(gen.FunctionItems[reset]);
                items.AddRange(Output.AfterReset());
            }
            bool values = program.BuildNamesUsed.Contains("setup_values"), full = program.BuildNamesUsed.Contains("setup") || !values;
            if (full)
            {
                items.Add(new Comment("the compiler's part: the variables, then main"));
                items.Add(new LabelDef(setup));
                items.AddRange(GrousyCompiler.Startup(plan, gen.LabelOf, cld: false));
                CallMain(items, first: true);
            }
            if (values)
            {
                items.Add(new Comment("the compiler's part after a startup that cleared RAM: the initial values, then main"));
                items.Add(new LabelDef(setupValues));
                items.AddRange(GrousyCompiler.Startup(plan, gen.LabelOf, ramCleared: true, cld: false));
                CallMain(items, first: !full);
            }
            return items;
        }

        /// <summary>The functions with main before the others, so that the startup code goes on into it.</summary>
        private List<AsmItem> MainFirst(List<AsmItem> functions)
        {
            int at = functions.FindIndex(i => i is SectionStart s && s.Name == program.Main.Name);
            int end = functions.FindIndex(at + 1, i => i is SectionStart);
            if (end < 0) end = functions.Count;
            return [.. functions[at..end], .. functions[..at], .. functions[end..]];
        }

        /// <summary>
        /// <c>jsr main</c>, then the halt loop: the first time it is placed, else a jump to it. A main that never returns is entered with
        /// <c>jmp</c>, which the assembler leaves out where main follows, and there is no halt loop.
        /// </summary>
        private void CallMain(List<AsmItem> items, bool first)
        {
            if (gen.MainNeverReturns)
            {
                items.Add(new Instr(Jmp, Absolute, new LabelOperand(gen.LabelOf(program.Main))) { GoesOnInto = true });
                return;
            }
            items.Add(new Instr(Jsr, Absolute, new LabelOperand(gen.LabelOf(program.Main))));
            if (first) items.Add(new LabelDef(halt));
            items.Add(new Instr(Jmp, Absolute, new LabelOperand(halt)));
        }

        /// <summary>
        /// The label a <c>build</c> name stands for (spec 12.2): <c>build.start</c> is the startup's first byte, <c>build.move_areas</c>
        /// the build's routine.
        /// </summary>
        private Label BuildLabel(string name, SourcePos pos) => name switch
        {
            "start" => start,
            "setup" => setup,
            "setup_values" => setupValues,
            "moves" => Output.Moves ?? throw new CompileError(pos, "'build.moves' has no value: only on a board whose program runs from RAM does the startup code copy it there.", "Remove it", "E1040"),
            _ => Output.MoveAreas ?? throw new CompileError(pos, $"'build.move_areas' has no value: a {platform.Title} build moves no areas into place.", "Remove the call", "E0916"),
        };

        /// <summary>
        /// A binary starts with its jump table: setup, then the exports in the order they were listed,
        /// or at their routines' addresses in the interface module, with zeros between (spec 12.3). Then setup itself.
        /// </summary>
        private List<AsmItem> JumpTable(RamPlan plan)
        {
            List<AsmItem> items = [new SectionStart("jump table", Kind: SectionKind.Head), new LabelDef(start), new Instr(Jmp, Absolute, new LabelOperand(setup))];
            int at = layout.Program[0].First + 3;
            foreach (var export in program.Exports)
            {
                if (program.ExportedAs.TryGetValue(export, out var routine))
                {
                    if (routine.FixedAddress > at) items.Add(new DataBytes(new byte[routine.FixedAddress!.Value - at]));
                    at = routine.FixedAddress!.Value;
                }
                items.Add(new Instr(Jmp, Absolute, new LabelOperand(gen.LabelOf(export))));
                at += 3;
            }
            items.Add(new SectionStart("setup"));
            items.Add(new LabelDef(setup));
            items.AddRange(GrousyCompiler.Startup(plan, gen.LabelOf));
            items.Add(new Instr(Rts));
            return items;
        }

        /// <summary>The bytes of the globals the program image holds: data and initial values, fixed-address data, and overlay modules' variables.</summary>
        private Dictionary<VariableSymbol, Label> ImageItems(List<AsmItem> items, RamPlan plan)
        {
            var imageLabels = new Dictionary<VariableSymbol, Label>();
            foreach (var g in plan.ImageGlobals)
            {
                var label = new Label(g.Name);
                imageLabels[g] = label;
                // A bank's data is in the bank, with its code (spec 8.5); its variables with initial values are resident.
                items.Add(new SectionStart(g.Name, Overlay: g.IsData && g.Module is { InBank: true } or { StartsInBank: true } ? g.OverlayUnit : null, Module: g.Module?.Name));
                if (ImagePadding(g, Output.Padding) is { } padding) items.Add(padding);
                items.Add(new LabelDef(label));
                items.AddRange(ImageBytes(g, gen.LabelOf));
            }
            foreach (var g in plan.FixedImageGlobals)
            {
                items.Add(new SectionStart(g.Name, g.Address, Overlay: g.OverlayUnit, Module: g.Module?.Name));
                items.AddRange(ImageBytes(g, gen.LabelOf));
            }
            // Overlay modules: their variables are bytes of the file, zeros where there is no initial value.
            foreach (var g in plan.OverlayGlobals)
            {
                var label = new Label(g.Name);
                imageLabels[g] = label;
                items.Add(new SectionStart(g.Name, Overlay: g.OverlayUnit, Module: g.Module!.Name));
                if (ImagePadding(g) is { } padding) items.Add(padding);
                items.Add(new LabelDef(label));
                items.AddRange(ImageBytes(g, gen.LabelOf));
            }
            return imageLabels;
        }

        /// <summary>A binary's jump table: setup (with the registers its startup code changes), then the exports.</summary>
        private List<TableEntry> BinaryTable(List<AsmItem> items)
        {
            var setupChange = items.SkipWhile(i => i is not LabelDef { Label: var l } || l != setup).OfType<Instr>()
                .TakeWhile(i => i.Mnemonic != Rts)
                .Aggregate(CpuState.None, (acc, i) => acc | (Instructions.Effects(i.Mnemonic, i.Mode).Writes & (CpuState.A | CpuState.X | CpuState.Y)));
            var table = new List<TableEntry> { new("setup", null, start.Address, setupChange) };
            for (int i = 0; i < program.Exports.Count; i++)
            {
                var f = program.Exports[i];
                table.Add(new(f.Name, f, program.ExportedAs.GetValueOrDefault(f)?.FixedAddress ?? start.Address + 3 * (i + 1), Use.Changed(f)));
            }
            return table;
        }

        /// <summary>
        /// The registers an interface routine promises to keep (spec 12.3): a binary's entries for <c>export level_api</c>,
        /// and an overlay's implementations for <c>implements</c>, on which the code around a call to the routine relies.
        /// </summary>
        private void CheckKeeps(List<TableEntry>? binaryTable)
        {
            if (binaryTable is not null && program.ExportedAs.Count > 0)
            {
                var api = program.ExportedAs.Values.First().Module!;
                var interfaceSetup = (FunctionSymbol)api.Scope["setup"];
                foreach (var (name, f, _, changed) in binaryTable)
                    foreach (var reg in Changed(f is null ? interfaceSetup : program.ExportedAs[f], changed))
                        throw new CompileError(f?.Pos ?? program.Main.Pos,
                            f is null
                                ? new Message($"'{api.Name}.setup' promises to keep {reg}, but the binary's startup code changes it.", $"Remove {reg} from its 'keeps' list", "E0716")
                                : KeepsMessage(name, reg, $"{api.Name}.{name}"));
            }
            foreach (var entry in program.Implementations)
                foreach (var reg in Changed(entry.Routine, Use.Changed(entry.Function)))
                    throw new CompileError(entry.Function.Pos, KeepsMessage(entry.Function.Name, reg, $"{entry.Interface.Name}.{entry.Name}"));

            static IEnumerable<Register> Changed(FunctionSymbol routine, CpuState changed) =>
                routine.Keeps.OrderBy(r => r).Where(reg => changed.HasFlag(reg switch { Register.A => CpuState.A, Register.X => CpuState.X, _ => CpuState.Y }));
            static Message KeepsMessage(string name, Register reg, string routine) =>
                new($"'{name}' changes {reg}, which '{routine}' promises to keep.", $"Change the function so that it leaves {reg} alone, or remove {reg} from the routine's 'keeps' list", "E0717");
        }

        /// <summary>The program file in its kind (<see cref="OutputBuild.File"/>), and the image it was made from.</summary>
        private ProgramFile WriteFile(Assembled assembled)
        {
            var segments = assembled.Code.Segments;
            // The file covers every byte from the lowest to the highest address used; gaps are zeros.
            int loadAddress = segments.Min(s => s.Address);
            int fileEnd = segments.Max(s => s.Address + s.Bytes.Length);
            var image = new byte[fileEnd - loadAddress];
            foreach (var (address, bytes) in segments) bytes.CopyTo(image, address - loadAddress);
            // In the order the main file imports them, which is the order a bank is filled in (spec 8.5).
            var banks = program.Modules.Where(m => m.InBank).OrderBy(m => m.ImportedBy!.Pos.Line).ThenBy(m => m.ImportedBy!.Pos.Column).ToList();
            var file = Output.File(assembled.Code, assembled.Plan, loadAddress, image, banks);
            return new ProgramFile(file, image, loadAddress, fileEnd, banks);
        }

        /// <summary>The addresses of the globals, functions and locals (locals as "function.name"), and the variables' places.</summary>
        private (Dictionary<string, int> Symbols, Dictionary<string, VariableInfo> Variables) SymbolTables()
        {
            var symbols = new Dictionary<string, int>();
            var variables = new Dictionary<string, VariableInfo>();
            foreach (var g in program.Globals)
            {
                symbols[g.Name] = g.Address;
                variables[g.Name] = new VariableInfo(g.Name, g.Address, g.Type.Size, g.Type.ToString(), null, g.IsData, g.InChr) { Of = g.Type };
            }
            foreach (var f in program.Functions)
            {
                // An inline function has no code of its own, only a frame.
                if (!f.IsInline) symbols[f.Name] = gen.LabelOf(f).Address;
                foreach (var v in f.FrameVariables.Where(v => v.Kind != VariableKind.Temp))
                {
                    symbols[v.QualifiedName] = v.Address;
                    variables[v.QualifiedName] = new VariableInfo(v.QualifiedName, v.Address, v.Type.Size, v.Type.ToString(), f.Name, false) { Of = v.Type };
                }
            }
            return (symbols, variables);
        }

        /// <summary>The entries of a binary's jump table or a program's export table, and the interface module made from them (spec 12.3).</summary>
        private (List<(string Name, int Address)> Entries, string? ApiName, string? ApiModule) InterfaceModule(List<TableEntry>? binaryTable, Assembled assembled, ProgramFile file)
        {
            var entries = new List<(string Name, int Address)>();
            string? apiModule = null, apiName = null;
            if (binaryTable is not null)
            {
                entries.AddRange(binaryTable.Select(t => (t.Name, t.Address)));
                var fileRange = new AddressRange(file.LoadAddress, file.End - 1);
                string baseName = sourcePath is null ? "binary" : Path.GetFileNameWithoutExtension(sourcePath);
                apiName = baseName + "_api";
                apiModule = BinaryInterface.Generate(baseName + platform.BinaryExtension, apiName, Tuples(binaryTable), fileRange, BinaryRanges(fileRange, assembled));
            }
            if (program.ExportTableAddress is int tableAddress)
            {
                // The program's table, for plug-ins: no setup, no memory ranges (spec 12.3).
                var table = program.Exports.Select((f, i) => new TableEntry(f.Name, f, tableAddress + 3 * i, Use.Changed(f))).ToList();
                entries.AddRange(table.Select(t => (t.Name, t.Address)));
                string baseName = sourcePath is null ? "program" : Path.GetFileNameWithoutExtension(sourcePath);
                apiName = baseName + "_api";
                apiModule = BinaryInterface.GenerateTable(baseName + platform.FileExtension, apiName, Tuples(table));
            }
            return (entries, apiName, apiModule);

            static List<(string, FunctionSymbol?, int, CpuState)> Tuples(List<TableEntry> table) =>
                table.Select(t => (t.Name, t.Function, t.Address, t.Changed)).ToList();
        }

        /// <summary>Every range a binary uses outside its file, once: a host may not reserve overlapping ranges.</summary>
        private List<(string Prefix, string What, AddressRange Range)> BinaryRanges(AddressRange fileRange, Assembled assembled)
        {
            var others = new List<(string Prefix, string What, AddressRange Range)>();
            var emitted = new List<AddressRange> { fileRange };
            var counts = new Dictionary<string, int>();
            void Emit(string prefix, string what, AddressRange range)
            {
                foreach (var piece in MemoryLayout.Subtract([range], emitted))
                {
                    int n = counts[prefix] = counts.GetValueOrDefault(prefix) + 1;
                    others.Add((n == 1 ? prefix : prefix + n, what, piece));
                    emitted.Add(piece);
                }
            }
            foreach (var block in assembled.Code.Variables.Where(v => v.Block.Size > 0)) Emit("VARS", "variables, zeroed by setup", block.Range);
            foreach (var (name, use2) in assembled.Plan.RegionUse) Emit(name.ToUpperInvariant(), $"region {name}", use2);
            var zpUsed = program.Globals.Where(g => g.FixedAddress is null && g.Region is null)
                .Concat(program.Functions.SelectMany(f => f.FrameVariables))
                .Where(v => v.AliasOf is null && v.Address is >= 0 and < 0x100 && v.Register is null).ToList();
            foreach (var zr in layout.ZeroPage.OrderBy(r => r.First))
            {
                var inRange = zpUsed.Where(v => v.Address >= zr.First && v.Address <= zr.Last).ToList();
                if (inRange.Count > 0)
                    Emit("ZP", "zero page used by the binary", new AddressRange(inRange.Min(v => v.Address), inRange.Max(v => v.Address + v.Type.Size - 1)));
            }
            foreach (var g in program.Globals.Where(g => g.FixedAddress is not null && !g.IsData && !g.InVolatileArea).OrderBy(g => g.FixedAddress))
                Emit("FIXED", $"'{g.Name}', at a fixed address", new AddressRange(g.FixedAddress!.Value, g.FixedAddress.Value + g.Type.Size - 1));
            foreach (var r in layout.Reserved.OrderBy(r => r.First)) Emit("RESERVED", "reserved in the binary's build", r);
            return others;
        }

        /// <summary>One file for each overlay that has code or data, named after its own module (spec 8.5), loading at its area's start.</summary>
        private List<OverlayFile> OverlayFiles(AssembledCode code)
        {
            var overlayFiles = new List<OverlayFile>();
            foreach (var module in program.Modules.Where(m => m.OverlayArea is not null && !m.InBank && m.Host is null))
            {
                if (!code.Overlays.TryGetValue(module.Name, out var segments)) continue;
                int first = Math.Min(segments.Min(s => s.Address), layout.Overlays[module.OverlayArea!].First);
                var overlayImage = new byte[segments.Max(s => s.Address + s.Bytes.Length) - first];
                foreach (var (address, bytes) in segments) bytes.CopyTo(overlayImage, address - first);
                overlayFiles.Add(new OverlayFile(module.Name, module.OverlayArea!, first, overlayImage,
                    PlainFormat.FileOf(first, overlayImage, [(first, overlayImage)], null))
                {
                    Modules = [module.Name, .. program.Modules.Where(m => m.Host == module && code.Sections.Any(s => s.Module == m.Name && s.Size > 0)).Select(m => m.Name)],
                });
            }
            return overlayFiles;
        }
    }
}
