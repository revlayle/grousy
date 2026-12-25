using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>
/// Generates instructions for each function. Variables are referred to symbolically; their
/// addresses are assigned afterwards by the <see cref="Allocator"/>.
/// </summary>
internal sealed partial class CodeGen
{
    /// <summary>A two-byte location in memory: <see cref="Var"/> + <see cref="Offset"/>.</summary>
    private readonly record struct Loc(VariableSymbol Var, int Offset = 0)
    {
        public VarOperand Lo => CodeGen.Var(Var, Offset);
        public VarOperand Hi => CodeGen.Var(Var, Offset + 1);
    }

    private readonly CheckedProgram _program;
    /// <summary>The lines of each source file, by path ("" for source given without one).</summary>
    private readonly Dictionary<string, string[]> _sourceLines = new();
    private readonly string? _mainFile;
    private readonly Dictionary<FunctionSymbol, Label> _functionLabels = new();
    private List<AsmItem> _out = [];
    private FunctionContext _ctx = null!;

    /// <summary>
    /// The function being generated (review code-quality-backend 14): a function, or the copy of an inline
    /// function inside one, which <see cref="GenInline"/> gives a context of its own.
    /// </summary>
    /// <param name="Function">The function whose body is generated.</param>
    /// <param name="FrameOwner">The function whose code is generated: the one whose frame holds the variables of the inline copies in it.</param>
    private sealed class FunctionContext(FunctionSymbol Function, FunctionSymbol FrameOwner)
    {
        public FunctionSymbol Function { get; } = Function;
        public FunctionSymbol FrameOwner { get; } = FrameOwner;
        /// <summary>Free temporaries of this function's frame.</summary>
        public List<VariableSymbol> FreeTemps { get; } = [];
        /// <summary>Where a <c>return</c> in an interrupt handler goes: the code that restores the registers.</summary>
        public Label? InterruptExit { get; set; }
        /// <summary>Where a <c>return</c> goes in the copy of an inline function: its end.</summary>
        public Label? InlineExit { get; set; }
        /// <summary>The <c>using A</c> or <c>using AX</c> parameter, and where the body's code starts.</summary>
        public (VariableSymbol Parameter, int From)? AParameter { get; set; }
    }
    private int _labelCounter;
    private SourcePos _lastSource;
    private int _loopDepth;
    private readonly List<(Label Break, Label Continue)> _loops = [];
    private readonly HashSet<Register> _reserved = [];
    /// <summary>The registers the functions being generated keep (<c>keeps</c>, spec 6.1), checked after each statement.</summary>
    private readonly List<(FunctionSymbol Function, Register Register, bool Reserved)> _keeping = [];
    /// <summary>The largest value each enclosing <c>for</c> counter can have in the body, where its bounds prove one (spec 3.2).</summary>
    private readonly Dictionary<VariableSymbol, long> _counterMax = [];
    private int _tempCounter;

    /// <summary>False when the program is compiled without the optimizer (<see cref="GrousyCompiler.Compile"/>).</summary>
    private readonly bool _optimize;

    /// <summary>The target CPU's instructions, for the optimizer.</summary>
    private readonly InstructionSet _instructions;

    public CodeGen(CheckedProgram program, InstructionSet instructions, bool optimize = true)
    {
        _program = program;
        _instructions = instructions;
        _optimize = optimize;
        foreach (var m in program.Modules)
            _sourceLines[m.Path ?? ""] = m.Source.Split('\n');
        _mainFile = program.Modules[^1].Path;
        // A routine at a fixed address is never placed: its label already has its address.
        foreach (var f in program.Functions)
            _functionLabels[f] = new Label(f.Name) { Address = f.FixedAddress ?? -1, Function = f };
        bool decimalMode = instructions.DecimalMode && program.Functions.Any(MayLeaveDecimalOn);
        foreach (var f in program.Functions) f.MayBeDecimal = decimalMode;
    }

    /// <summary>
    /// True if <paramref name="f"/>'s assembly may leave decimal mode on: any with a <c>sed</c>, but a library's only where no <c>cld</c>
    /// comes after it, since the library's routines turn it off again (spec 10.1).
    /// </summary>
    private static bool MayLeaveDecimalOn(FunctionSymbol f)
    {
        var modes = f.Declaration?.Body.Descendants().OfType<AsmInstruction>().Select(i => i.Mnemonic).Where(m => m is Mnemonic.Sed or Mnemonic.Cld).ToList() ?? [];
        return f.Module?.IsLibrary == true ? modes.LastOrDefault() == Mnemonic.Sed : modes.Contains(Mnemonic.Sed);
    }

    public Label LabelOf(FunctionSymbol f) => _functionLabels[f];

    /// <summary>
    /// True if main never returns (spec 11, V2 fixes 4): its end is never reached, as in the warning for an unreachable statement (spec 13), no
    /// <c>return</c> leaves it, and no assembly in it could, or uses the return address of a call. Known once the functions are generated.
    /// </summary>
    public bool MainNeverReturns => _program.Main is { Declaration.Body: var body } main
        && Checker.NeverFinishes(body, constantConditions: false) is not null && !body.Descendants().Any(n => n is ReturnStmt)
        && !UsesItsReturnAddress(main) && !FunctionItems[main].Any(i => i is Instr { AsmPos: not null } a && Instructions.Of(a.Mnemonic).Flow is Flow.Return or Flow.ReturnFromInterrupt);

    /// <summary>The code of each compiled function, after optimization (for the register use of a binary's entries).</summary>
    public Dictionary<FunctionSymbol, List<AsmItem>> FunctionItems { get; } = [];

    /// <summary>The function a label belongs to, or null for a label inside a function.</summary>
    public FunctionSymbol? FunctionOf(Label label) => _functionLabels.FirstOrDefault(p => ReferenceEquals(p.Value, label)).Key;

    /// <summary>The label a <c>build</c> name in a startup or per-bank file stands for (spec 12.2), given the operand's place; set by the build.</summary>
    public Func<string, SourcePos, Label>? BuildLabel { get; set; }

    /// <summary>
    /// The functions of every file, in the program's order; those the build places itself (the startup file's reset, the
    /// per-bank file's functions) are only in <see cref="FunctionItems"/>.
    /// </summary>
    public List<AsmItem> GenerateFunctions()
    {
        var all = new List<AsmItem>();
        var placedByBuild = _program.EachBank.Append(_program.Reset).ToHashSet();
        // The build's functions last, so that the program's labels are numbered as without a startup file.
        foreach (var f in _program.Functions.Where(f => f.FixedAddress is null && !f.IsInline).OrderBy(placedByBuild.Contains))
        {
            GenFunction(f);
            if (placedByBuild.Contains(f))
            {
                FunctionItems[f] = _out.ToList();
                continue;
            }
            all.Add(new SectionStart(f.Name, Overlay: f.OverlayUnit, Module: f.Module?.Name));
            // An interrupt handler's body is optimized before its saving code is added.
            // main runs once, right after the startup code has cleared memory.
            bool startsProgram = f == _program.Main && !_program.IsBinary && !f.AddressTaken;
            if (_optimize && !f.Declaration!.IsAsm && !(f.IsInterrupt && !f.IsPart)) Optimizer.Run(_out, f, _instructions, startsProgram);
            if (!f.Declaration!.IsAsm && !(f.IsInterrupt && !f.IsPart)) CheckKeptAfterOptimizer(f);
            if (_optimize && !f.Declaration!.IsAsm && !(f.IsInterrupt && !f.IsPart)) Optimizer.JumpToLastCalls(_out, jsr => Callee(jsr) is { } callee && !UsesItsReturnAddress(callee));
            if (_optimize && !f.Declaration!.IsAsm && !f.CodePatched) MarkLastJump();
            FunctionItems[f] = _out.ToList();
            all.AddRange(_out);
        }
        // An inline function has no frame of its own: what it used is in its callers' frames.
        foreach (var f in _program.Functions.Where(f => f.IsInline)) f.FrameVariables.Clear();
        DropUnnamedFrameVariables(all);
        foreach (var ((_, original), copy) in _instances) (copy.Weight, copy.Dereferenced) = (original.Weight, original.Dereferenced);
        return all;
    }

    /// <summary>
    /// Marks the <c>jmp</c> to another function that ends this one (<see cref="Instr.GoesOnInto"/>). Not where it is the only
    /// instruction: every function keeps an address of its own, by which <c>grousy run</c>'s profile knows it.
    /// </summary>
    private void MarkLastJump()
    {
        int last = _out.FindLastIndex(i => i is Instr);
        if (last > _out.FindIndex(i => i is Instr) && _out[last] is Instr { Mnemonic: Mnemonic.Jmp, Mode: Absolute, AsmPos: null, Operand: LabelOperand { Offset: 0, Label.IsFunction: true } } jump)
            _out[last] = jump with { GoesOnInto = true };
    }

    /// <summary>
    /// A temporary or register parameter that no instruction names once the optimizer is done (a parameter
    /// in A kept in X, a temporary whose value stayed in A) gets no memory (V1 fixes 2). A parameter in memory
    /// keeps its byte, since callers store into it; so do locals, which a run can dump, and anything whose
    /// address is taken or that is placed at an address.
    /// </summary>
    private void DropUnnamedFrameVariables(List<AsmItem> all)
    {
        var named = new HashSet<VariableSymbol>();
        foreach (var item in all)
        {
            if (item is not Instr i) continue;
            if (i.Operand is VarOperand o) named.Add(o.Variable.Storage);
            else if (i.Operand is ImmVarByte b) named.Add(b.Variable.Storage);
        }
        foreach (var f in _program.Functions)
            f.FrameVariables.RemoveAll(v => !named.Contains(v.Storage) && !v.AddressTaken && !v.Storage.AddressTaken && v.Storage.FixedAddress is null
                && (v.Kind == VariableKind.Temp || (v.Kind == VariableKind.Parameter && v.PassedIn is not null)));
    }

    // ---------- Emission helpers ----------

    private void Emit(Mnemonic m, AddressingMode mode = Implied, Operand? op = null) => _out.Add(new Instr(m, mode, op));

    /// <summary>An instruction with a value operand: immediate or memory.</summary>
    private void Op(Mnemonic m, Operand op) => Emit(m, op is Imm or ImmLabelByte or ImmVarByte ? Immediate : Absolute, op);

    private void Place(Label l) => _out.Add(new LabelDef(l));
    private void Jmp(Label l) => Emit(Mnemonic.Jmp, Absolute, new LabelOperand(l));
    private void Branch(Mnemonic m, Label l) => Emit(m, Relative, new LabelOperand(l));
    private Label NewLabel(string hint) => new($"{_ctx.Function.Name}.{hint}{_labelCounter++}");
    /// <summary>A byte of a variable. A view (a struct field, a field table) is a byte of the variable it is part of.</summary>
    private static VarOperand Var(VariableSymbol v, int offset = 0) =>
        v.AliasOf is { } storage ? new(storage, v.AliasOffset + offset) : new(v, offset);

    /// <summary>
    /// An indexed operand into one table of an array (its low bytes, or the high bytes at
    /// <paramref name="table"/>), with a folded offset <paramref name="shift"/>, indexed by <paramref name="index"/>. It names the table,
    /// so the emulator can report an index outside it (M20, spec 3.2); the code is the same.
    /// </summary>
    private static VarOperand Indexed(VariableSymbol arr, int table, int shift, Expr index)
    {
        var storage = arr.AliasOf ?? arr;
        // Whole records (linear or indexed struct arrays): the index is the record's offset.
        bool records = arr.AliasOf is { Type: { IsArray: true, Element.IsStruct: true } } s && (s.Type.Linear || s.IsIndexed);
        int stride = records ? storage.Type.Element!.Size : arr.Type.Linear ? 2 : 1;
        int length = records ? arr.Type.Length : arr.Type.Linear ? arr.Type.Size : arr.Type.Length;
        string name = storage == arr || records ? storage.QualifiedName : arr.Name;
        return Var(arr, table + shift) with { Check = new IndexCheck(name, shift, length, records ? storage.Type.Length : arr.Type.Length, stride) { At = index.Pos } };
    }

    /// <summary>The check of an indexed match's jump table: values from <paramref name="low"/> to low + span - 1.</summary>
    private static IndexCheck MatchCheck(int span, int low, bool signed) => new("", 0, span, span, MatchLow: low, Signed: signed);

    /// <summary>
    /// The distance from the low-byte table of a split array to its high-byte table; 1 for a linear
    /// array, whose index the checker has already doubled.
    /// </summary>
    private static int HighTable(VariableSymbol arr) => arr.HighTable ?? (arr.Type.Linear ? 1 : arr.Type.Length);
    private static Imm Byte(long v) => new((int)(v & 0xFF));

    /// <param name="zeroPage">The temporary must be in zero page, e.g. to hold a pointer for (zp),y.</param>
    private VariableSymbol AcquireTemp(int size, bool zeroPage = false)
    {
        int i = _ctx.FreeTemps.FindIndex(t => t.Type.Size == size && t.Dereferenced == zeroPage);
        VariableSymbol temp;
        if (i >= 0)
        {
            temp = _ctx.FreeTemps[i];
            _ctx.FreeTemps.RemoveAt(i);
        }
        else
            temp = NewTemp(size, zeroPage);
        temp.Weight += 2 * (long)Math.Pow(8, Math.Min(_loopDepth, 5));
        return temp;
    }

    /// <summary>
    /// A temporary of its own, never taken from or given back to the free ones: like a local, its only
    /// store is the one the caller writes, so the optimizer can read its value from where it came from.
    /// </summary>
    private VariableSymbol NewTemp(int size, bool zeroPage = false)
    {
        var temp = new VariableSymbol($"_t{_tempCounter++}", _lastSource, size == 1 ? GrousyType.U8 : GrousyType.U16, VariableKind.Temp, _ctx.Function)
        {
            Dereferenced = zeroPage,
        };
        _ctx.Function.FrameVariables.Add(temp);
        return temp;
    }

    private void Release(VariableSymbol temp) => _ctx.FreeTemps.Add(temp);

    /// <summary>True if the last instruction left N and Z matching the value in A.</summary>
    private bool FlagsMatchA()
    {
        if (_out.Count == 0 || _out[^1] is not Instr i || Instructions.Of(i.Mnemonic).Flow != Flow.Next) return false;
        // An instruction that writes A sets N and Z from it (lda, adc, txa, pla, asl a, ...).
        var writes = Instructions.Effects(i.Mnemonic, i.Mode).Writes;
        // But for a decimal sum, whose Z is that of the binary one.
        if (i.Mnemonic is Adc or Sbc && _ctx.Function.MayBeDecimal) return false;
        return writes.HasFlag(CpuState.A) && writes.HasFlag(CpuState.N) && writes.HasFlag(CpuState.Z);
    }

    private bool EndsWithJump() => _out.Count > 0 && _out[^1] is Instr i && !Instructions.FallsThrough(i.Mnemonic);

    private void Source(Node node) => Source(node.Pos);

    private void Source(SourcePos pos)
    {
        if ((pos.Line == _lastSource.Line && pos.File == _lastSource.File)
            || !_sourceLines.TryGetValue(pos.File ?? "", out var lines) || pos.Line <= 0 || pos.Line > lines.Length) return;
        _lastSource = pos;
        // Lines from a module show its file name.
        var file = pos.File == _mainFile ? null : Path.GetFileName(pos.File);
        _out.Add(new SourceLine(pos.Line, lines[pos.Line - 1].TrimEnd('\r'), file));
    }

    private Register FreeIndexRegister(SourcePos pos) =>
        !_reserved.Contains(Register.X) ? Register.X
        : !_reserved.Contains(Register.Y) ? Register.Y
        : throw new CompileError(pos, _keeping.Any(k => k.Register is Register.X or Register.Y) ? new Message("No free index register: X and Y are both held, by a loop variable or a function's 'keeps'.", "Remove 'using' from the loop or a register from 'keeps'", "E0014") : new Message("No free index register: X and Y are both used by loop variables.", "Remove 'using' from one of the loops", "E0015"));

    // ---------- Functions ----------

    private void GenFunction(FunctionSymbol f)
    {
        _ctx = new FunctionContext(f, f);
        _out = [];
        _lastSource = default;

        Source(f.Declaration!);
        Place(_functionLabels[f]);

        // An asm fn: register parameters stay where they arrive. An rts is added unless the
        // block ends with rts, rti or jmp, or with bytes after one, or the function never returns (spec 6.6).
        if (f.Declaration!.IsAsm)
        {
            var block = (AsmStmt)f.Declaration.Body.Statements[0];
            GenAsm(block);
            var end = block.Lines.LastOrDefault() is AsmBytes ? block.Lines.FindLast(l => l is AsmInstruction) : block.Lines.LastOrDefault();
            if (!f.NeverReturns && (end is not AsmInstruction last || Instructions.FallsThrough(last.Mnemonic))) Emit(Rts);
            return;
        }

        bool handler = f.IsInterrupt && !f.IsPart;
        var kept = handler ? null : KeptRegister(f);
        StoreRegisterParameters(f);

        if (handler)
        {
            if (f.Declaration.Keeps.Count > 0)
                throw new CompileError(f.Declaration.Keeps[0].Pos,
                    $"'{f.Name}' is an interrupt fn that only the CPU runs, and it saves and restores what it changes, so 'keeps' has no use.", "Remove 'keeps'", "E0016");
            GenInterrupt(f);
            return;
        }
        if (kept is { } k) _reserved.Add(k);
        var inA = f.Parameters.FirstOrDefault(p => p.InMemory && p.PassedIn is Register.A or Register.AX);
        _ctx.AParameter = inA is null ? null : (inA, _out.Count);
        int bodyStart = _out.Count;
        int keeps = StartKeeping(f);
        using (ArgumentsReplaced(f.Declaration!.Body, [])) GenBlock(f.Declaration.Body);
        EndKeeping(keeps);
        CheckHeld(bodyStart, _out.Count, kept is null ? null : f.Parameters.First(p => p.Register == kept), f.Declaration!.Body);
        _ctx.AParameter = null;
        if (kept is { } r) _reserved.Remove(r);
        if (!EndsWithJump())
        {
            Source(f.Declaration!); // the closing rts belongs to the function's line (source map)
            Emit(Rts);
        }
    }


    /// <summary>
    /// True if its registers (A, or A and X) hold <paramref name="e"/> here: it is the <c>using A</c>
    /// or <c>using AX</c> parameter, and the body's code so far is straight-line code (no label) that
    /// changes neither those registers nor the parameter.
    /// </summary>
    private bool AHolds(Expr e) =>
        _ctx.AParameter is var (p, from) && e is NameExpr { Symbol: VariableSymbol v } && v == p
        && _out.Skip(from).All(item => item is Comment or SourceLine
            || (item is Instr { AsmPos: null } i && !Instructions.ChangesAnything(i.Mnemonic)
                && (Instructions.Effects(i.Mnemonic, i.Mode).Writes & (p.PassedIn == Register.AX ? CpuState.A | CpuState.X : CpuState.A)) == 0
                && !(MemoryUse.Of(i) is { Writes: true, Target: MemoryTarget.Byte or MemoryTarget.Element, Operand.Variable: var w } && w.Storage == p)));

    /// <summary>Functions already decided by <see cref="KeptRegister"/>, with the register kept (or null).</summary>
    private readonly Dictionary<FunctionSymbol, Register?> _keptRegisters = new();

    /// <summary>
    /// A parameter passed in X or Y stays there when the body allows it, like a <c>for ... using X</c>
    /// counter (spec 6.1): everything in the body keeps the register (<see cref="KeepsRegister"/>), and the body never assigns
    /// the parameter or takes its address, and does not return a value in that register. One such
    /// parameter per function, so that the other index register stays free. Returns its register.
    /// </summary>
    private Register? KeptRegister(FunctionSymbol f)
    {
        if (_keptRegisters.TryGetValue(f, out var decided)) return decided;
        var body = f.Declaration!.Body;
        // Not when the function keeps the other index register (keeps, spec 6.1), which would leave none for the body.
        var p = f.Parameters.FirstOrDefault(p => p.PassedIn is Register.X or Register.Y && p.Type.Size == 1
            && !p.AddressTaken && !AssignsVar(body, p) && !(f.ReturnRegister is { } ret && ret.Uses(p.PassedIn!.Value))
            && !f.Keeps.Contains(p.PassedIn == Register.X ? Register.Y : Register.X));
        Register? kept = null;
        // In Y, every pointer access must be exactly p[param]; others need to load Y.
        if (p is not null && KeepsRegister(body, p) && (p.PassedIn != Register.Y || PointerIndexes(body, p).Other == 0))
        {
            kept = p.PassedIn!.Value;
            p.Register = kept;
            f.FrameVariables.Remove(p);
        }
        _keptRegisters[f] = kept;
        return kept;
    }

    /// <summary>
    /// True if the calls, assembly and loops in <paramref name="body"/> leave the register that <paramref name="p"/> is passed in alone (V2 fixes 3):
    /// each function called keeps it (<c>keeps</c>, spec 6.1) and takes nothing else in it, no assembly changes it or names
    /// <paramref name="p"/>, and a loop held in a register uses the other one and needs no index register besides the two.
    /// </summary>
    private bool KeepsRegister(BlockStmt body, VariableSymbol p)
    {
        var reg = p.PassedIn!.Value;
        return body.Descendants().All(n => n switch
        {
            CallExpr { Function: { } f } call => f.Keeps.Contains(reg) && !f.FixedInputs.Any(i => i.Register.Uses(reg))
                && !f.Parameters.Where((q, i) => q.PassedIn?.Uses(reg) == true && !(q.PassedIn == reg && call.Args[i] is NameExpr { Symbol: { } arg } && arg == p)).Any(),
            AsmStmt asm => (asm.Effects!.Writes & State(reg)) == 0 && !asm.Effects.VariablesRead.Contains(p)
                && !asm.Lines.OfType<AsmInstruction>().Any(l => l.Value?.Variable == p),
            ForStmt { UsingRegister: { } held } loop => held != reg && IndexesHeld(loop.Body, loop.Symbol!, p, reg)
                && !loop.Body.Descendants().Any(m => m is MatchStmt || m is IndexExpr ix && IsPointerIndex(ix)),
            _ => true,
        });
    }

    /// <summary>
    /// True if the code leaves X and Y alone apart from its own use of them: it calls nothing and has
    /// no asm block or loop held in a register. A parameter or counter may then stay in X or Y.
    /// </summary>
    private static bool KeepsIndexRegistersFree(Node node) => !node.Descendants().Any(n => n
        is CallExpr { Function: not null } or AsmStmt or ForStmt { UsingRegister: not null });

    /// <summary>
    /// Pointer accesses in the code: those that are exactly <c>p[v]</c> (Y = v, no ldy needed) and
    /// the others, which load Y themselves.
    /// </summary>
    private static (int Plain, int Other) PointerIndexes(Node node, VariableSymbol v)
    {
        var accesses = node.Descendants().OfType<IndexExpr>().Where(IsPointerIndex).ToList();
        int plain = accesses.Count(ix => PlainPointerIndex(ix) && ix.Index is NameExpr { Symbol: var s } && s == v);
        return (plain, accesses.Count - plain);
    }

    /// <summary>
    /// Register parameters are stored into the frame, so the body can use A, X and Y freely, except
    /// one that stays in its register (<see cref="KeptRegister"/>).
    /// </summary>
    private void StoreRegisterParameters(FunctionSymbol f, Dictionary<VariableSymbol, Expr>? known = null)
    {
        foreach (var p in f.Parameters.Where(p => p.InMemory && known?.ContainsKey(p) != true))
        {
            switch (p.PassedIn)
            {
                case Register.A: Op(Sta, Var(p)); break;
                case Register.X: Op(Stx, Var(p)); break;
                case Register.Y: Op(Sty, Var(p)); break;
                case Register.AX: Op(Sta, Var(p)); Op(Stx, Var(p, 1)); break;
                case Register.AY: Op(Sta, Var(p)); Op(Sty, Var(p, 1)); break;
                case Register.XY: Op(Stx, Var(p)); Op(Sty, Var(p, 1)); break;
            }
        }
    }

    /// <summary>Free temporaries of each inline function, kept between its copies, which never run at the same time.</summary>
    private readonly Dictionary<FunctionSymbol, List<VariableSymbol>> _inlineTemps = new();
    /// <summary>Each function's temporary for a compound assignment's computed index, and those in use (a nested one takes its own).</summary>
    private readonly Dictionary<FunctionSymbol, VariableSymbol> _indexTemps = new();
    private readonly HashSet<VariableSymbol> _indexTempsBusy = [];
    /// <summary>The copy of an inline function's variable in a caller's frame (spec 6.2), for each caller.</summary>
    private readonly Dictionary<(FunctionSymbol Owner, VariableSymbol Original), VariableSymbol> _instances = new();

    /// <summary>
    /// Moves the variables of the inline function <paramref name="f"/>, in the code from
    /// <paramref name="start"/> on (the arguments and the copy of the body), into the frame of the
    /// function being generated. All copies of <paramref name="f"/> in one caller share these
    /// variables, as the calls of an ordinary function share its frame; two callers have two sets,
    /// so an inline function may be used from main and from an interrupt handler.
    /// </summary>
    private void MoveInlineFrame(FunctionSymbol f, int start)
    {
        VariableSymbol InstanceOf(VariableSymbol original)
        {
            if (_instances.TryGetValue((_ctx.FrameOwner, original), out var copy)) return copy;
            copy = new VariableSymbol($"{f.Name}.{original.Name}", original.Pos, original.Type, original.Kind, _ctx.FrameOwner)
            {
                InlineOf = f,
                IsIndexed = original.IsIndexed,
                PassedIn = original.PassedIn,
                ReadOnly = original.ReadOnly,
                RequireZeroPage = original.RequireZeroPage,
                Dereferenced = original.Dereferenced,
                AddressTaken = original.AddressTaken,
                AsmZeroPage = original.AsmZeroPage,
                OffsetTable = original.OffsetTable,
            };
            copy.JumpVectorOffsets.UnionWith(original.JumpVectorOffsets);
            _instances[(_ctx.FrameOwner, original)] = copy;
            _ctx.FrameOwner.FrameVariables.Add(copy);
            return copy;
        }
        Operand? Moved(Operand operand) => operand switch
        {
            VarOperand v when v.Variable.Owner == f => v with { Variable = InstanceOf(v.Variable) },
            ImmVarByte v when v.Variable.Owner == f => v with { Variable = InstanceOf(v.Variable) },
            _ => null,
        };
        for (int i = start; i < _out.Count; i++)
        {
            if (_out[i] is Instr { Operand: { } operand } instr && Moved(operand) is { } moved)
            {
                bool endsHere = _endsHere.Contains(instr);
                _out[i] = instr with { Operand = moved };
                if (endsHere) _endsHere.Add(_out[i]);
            }
            else if (_out[i] is InlineBytes b) _out[i] = b with { Operands = [.. b.Operands.Select(o => Moved(o) ?? o)] };
        }
    }

    /// <summary>Leaves the function: <c>rts</c>, or a jump to the end of an inline copy or of an interrupt handler.</summary>
    private void ReturnJump()
    {
        if (_ctx.InlineExit is { } end) Jmp(end);
        else if (_ctx.InterruptExit is { } exit) Jmp(exit);
        else Emit(Rts);
    }

    /// <summary>
    /// The body of an inline function in place of <c>jsr</c>; the arguments are already in its
    /// parameters or registers, as for a call. Its parameters, locals and temporaries stay in its
    /// own frame, so the call graph and memory sharing are the same as for a call. Its temporaries
    /// are kept apart from the caller's, since they are in its frame.
    /// </summary>
    /// <param name="known">The parameters that stand for an address or a constant known at compile time, each with it.</param>
    private void GenInline(FunctionSymbol f, Dictionary<VariableSymbol, Expr> known)
    {
        var caller = _ctx;
        var callerSource = _lastSource;
        _ctx = new FunctionContext(f, caller.FrameOwner);
        if (_inlineTemps.TryGetValue(f, out var pool)) _ctx.FreeTemps.AddRange(pool);
        var end = NewLabel("inline_end");
        _ctx.InlineExit = end;
        _out.Add(new Comment($"inline {f.Name}"));
        // An inline asm fn keeps its register parameters where they arrive, as an asm fn does.
        bool isAsm = f.Declaration!.IsAsm;
        var kept = isAsm ? null : KeptRegister(f);
        if (!isAsm) StoreRegisterParameters(f, known);
        // A loop around the copy may hold the register already, and still does after it.
        bool reserved = kept is { } k && _reserved.Add(k);
        int keeps = isAsm ? 0 : StartKeeping(f);
        // The registers of its counters are chosen for each copy: with a variable for a pointer, others are free.
        var counters = isAsm ? [] : f.Declaration.Body.Descendants().OfType<ForStmt>().Select(l => l.Symbol!).Where(c => c.Register is null).ToList();
        using (ArgumentsReplaced(f.Declaration!.Body, known)) GenBlock(f.Declaration.Body);
        foreach (var c in counters) c.Register = null;
        EndKeeping(keeps);
        if (reserved) _reserved.Remove(kept!.Value);
        if (_out[^1] is Instr { Mnemonic: Mnemonic.Jmp, Operand: LabelOperand { Label: var l } } && l == end)
            _out.RemoveAt(_out.Count - 1);
        Place(end);
        _inlineTemps[f] = _ctx.FreeTemps.ToList();
        _ctx = caller;
        // The rest of the caller's statement belongs to the caller's line again (source map).
        if (_lastSource != callerSource)
        {
            _lastSource = default;
            Source(callerSource);
        }
    }

    /// <summary>
    /// An interrupt handler: the body, between code that saves and restores the registers it
    /// changes, then <c>rti</c> (the CPU saved the flags). A call may change every register. Saving
    /// X or Y goes through A, so A is saved whenever X or Y is. With <c>saves</c>, exactly the registers it lists.
    /// </summary>
    private void GenInterrupt(FunctionSymbol f)
    {
        int start = _out.Count;
        _ctx.InterruptExit = NewLabel("exit");
        using (ArgumentsReplaced(f.Declaration!.Body, [])) GenBlock(f.Declaration.Body);
        if (_out[^1] is Instr { Mnemonic: Mnemonic.Jmp, Operand: LabelOperand { Label: var l } } && l == _ctx.InterruptExit)
            _out.RemoveAt(_out.Count - 1);
        var body = _out.GetRange(start, _out.Count - start);
        if (_optimize) Optimizer.Run(body, f, _instructions);
        _out.RemoveRange(start, _out.Count - start);
        _out.AddRange(body);

        var changed = CpuState.None;
        foreach (var i in _out.Skip(start).OfType<Instr>())
            changed |= Instructions.Effects(i.Mnemonic, i.Mode).Writes;
        bool x = changed.HasFlag(CpuState.X), y = changed.HasFlag(CpuState.Y);
        bool a = x || y || changed.HasFlag(CpuState.A);
        if (f.Declaration.Saves is { } saves)
        {
            WarnUnchangedSaves(f, saves, changed, start);
            (a, x, y) = (Listed(Register.A), Listed(Register.X), Listed(Register.Y));
            bool Listed(Register r) => saves.Any(s => s.Register == r);
        }

        var save = new List<AsmItem>();
        if (a) save.Add(new Instr(Pha));
        if (x) { save.Add(new Instr(Txa)); save.Add(new Instr(Pha)); }
        if (y) { save.Add(new Instr(Tya)); save.Add(new Instr(Pha)); }
        if (save.Count > 0) save.Insert(0, new Comment($"save {string.Join(", ", new[] { a ? "A" : null, x ? "X" : null, y ? "Y" : null }.OfType<string>())}"));
        // Main may be in decimal mode when the interrupt arrives, and only what reads D cares (adc and sbc,
        // spec 6.3), or a routine it calls.
        if (_out.Skip(start).OfType<Instr>().Any(i => Instructions.Effects(i.Mnemonic, i.Mode).Reads.HasFlag(CpuState.D)
                || Instructions.Of(i.Mnemonic).Flow == Flow.Call))
            save.Insert(0, new Instr(Mnemonic.Cld));
        _out.InsertRange(start, save);

        // A handler that always leaves through a routine that never returns, or an asm jmp, has no exit of its own.
        if (EndsWithJump() && !_out.Any(i => i is Instr { Operand: LabelOperand { Label: var to } } && to == _ctx.InterruptExit))
        {
            _ctx.InterruptExit = null;
            return;
        }
        Place(_ctx.InterruptExit);
        if (y) { Emit(Pla); Emit(Tay); }
        if (x) { Emit(Pla); Emit(Tax); }
        if (a) Emit(Pla);
        Emit(Rti);
        _ctx.InterruptExit = null;
    }

    /// <summary>What code generation warns of (spec 13).</summary>
    public List<CompileError> Warnings { get; } = [];

    /// <summary>
    /// Warns of a register in <c>saves</c> that nothing in the handler changes. Not in a handler with a <c>jsr</c>, or one that jumps out
    /// of its code: code elsewhere may change or pull the register. Nor of A beside X or Y, whose saving changes it.
    /// </summary>
    /// <param name="changed">What the handler's code changes, from <paramref name="start"/>.</param>
    private void WarnUnchangedSaves(FunctionSymbol f, List<(Register Register, SourcePos Pos)> saves, CpuState changed, int start)
    {
        if (f.Module?.IsLibrary == true) return;
        var labels = _out.Skip(start).OfType<LabelDef>().Select(l => l.Label).Append(_ctx.InterruptExit).ToHashSet();
        if (_out.Skip(start).OfType<Instr>().Any(i => Instructions.Of(i.Mnemonic).Flow is Flow.Call
                || Instructions.Of(i.Mnemonic).Flow is Flow.Jump or Flow.Branch && !(i.Operand is LabelOperand l && labels.Contains(l.Label)))) return;
        var unused = saves.Where(s => !changed.HasFlag(State(s.Register)) && (s.Register != Register.A || saves.Count == 1)).ToList();
        foreach (var (register, pos) in unused)
            Warnings.Add(new CompileError(pos, $"'{f.Name}' saves {register}, which nothing in it changes.",
                unused.Count == saves.Count ? "Write 'saves none'" : $"Remove {register} from 'saves'", "W0013") { IsWarning = true });
    }

    // ---------- Tree queries: over Node.Descendants, so no expression kind is skipped (review code-quality-semantics 14) ----------

    /// <summary>True if <paramref name="e"/> calls a function (a built-in such as <c>addr</c> is not a call).</summary>
    private static bool ContainsCall(Expr e) => e.Descendants().Any(n => n is CallExpr { Function: not null });

    /// <summary>
    /// True if <paramref name="e"/> calls a function or reads <c>volatile</c> memory: the parts whose
    /// order can be seen, which run left to right (spec 5).
    /// </summary>
    private static bool HasEffect(Expr e) =>
        // A constant part is computed at compile time; a call's arguments run as part of the call.
        e.Descendants(enter: n => n is not (Expr { ConstValue: not null } or CallExpr))
            .Any(n => n is Expr { ConstValue: null } and (CallExpr { Function: not null } or NameExpr { Symbol.IsVolatile: true }));

    /// <summary>
    /// Spec 5: when <paramref name="first"/> and a part after it, <paramref name="later"/>, both call a
    /// function or read volatile memory, <paramref name="first"/> is computed into a temporary first,
    /// and <paramref name="gen"/> generates the code with the temporary in its place (<paramref name="put"/>
    /// swaps it in and back). The code generators may then order the parts as they like. False, with no
    /// code, otherwise.
    /// </summary>
    private bool InSourceOrder(Expr first, Expr later, Action<Expr> put, Action gen)
    {
        if (!HasEffect(first) || !HasEffect(later)) return false;
        var t = AcquireTemp(first.Type.Size);
        if (first.Type.Size == 1) { GenA(first); Op(Sta, Var(t)); }
        else Gen16(first, new Loc(t));
        put(new NameExpr(first.Pos, t.Name) { Symbol = t, Type = first.Type });
        try { gen(); }
        finally { put(first); }
        Release(t);
        return true;
    }

    /// <summary>
    /// True if <paramref name="e"/> may read any byte of <paramref name="v"/>'s memory: by name, in a function it calls,
    /// or through a pointer when one can point there, since the program takes v's address or v is at a fixed one.
    /// </summary>
    private bool ReadsVar(Expr e, VariableSymbol v)
    {
        bool reachable = v.AddressTaken || v.Storage.AddressTaken || v.Storage.FixedAddress is not null;
        return e.Descendants().Any(n => n switch
        {
            NameExpr { Symbol: { } s } => Overlap(s, v),
            IndexExpr ix => reachable && IsPointerIndex(ix),
            CallExpr { Function: { } f } => reachable || Names(f, v, []),
            _ => false,
        });
    }

    /// <summary>True if <paramref name="f"/> or a function it calls names a global that shares a byte with <paramref name="v"/>.</summary>
    private static bool Names(FunctionSymbol f, VariableSymbol v, HashSet<FunctionSymbol> seen) =>
        seen.Add(f) && (f.UsedGlobals.Any(g => Overlap(g, v)) || f.Callees.Any(c => Names(c, v, seen)));

    /// <summary>True if two variables share a byte. Different fields of one struct (views) do not.</summary>
    private static bool Overlap(VariableSymbol a, VariableSymbol b)
    {
        // Two names for fixed addresses, such as constant pointers, may reach the same bytes.
        if (a.Storage != b.Storage)
            return a.Storage.FixedAddress is int x && b.Storage.FixedAddress is int y && x < y + b.Storage.Type.Size && y < x + a.Storage.Type.Size;
        if (a.AliasOf is null || b.AliasOf is null) return true;
        return ByteRanges(a).Any(x => ByteRanges(b).Any(y => x.Start < y.End && y.Start < x.End));
    }

    /// <summary>The bytes of a view inside its storage: one range, or the low and high tables of a split array.</summary>
    private static IEnumerable<(int Start, int End)> ByteRanges(VariableSymbol view)
    {
        int at = view.AliasOffset;
        if (view.Type.IsArray && view.Type.Element!.Size == 2)
        {
            int n = view.Type.Length;
            yield return (at, at + n);
            yield return (at + HighTable(view), at + HighTable(view) + n);
        }
        else
            yield return (at, at + view.Type.Size);
    }

    private static bool AssignsVar(Stmt s, VariableSymbol v) => s switch
    {
        AssignStmt a => BaseVar(a.Target) == v,
        BlockStmt b => b.Statements.Any(x => AssignsVar(x, v)),
        IfStmt i => AssignsVar(i.Then, v) || (i.Else is not null && AssignsVar(i.Else, v)),
        WhileStmt w => AssignsVar(w.Body, v),
        ForStmt f => AssignsVar(f.Body, v),
        MatchStmt m => m.Arms.Any(a => AssignsVar(a.Body, v)),
        AsmStmt asm => asm.Effects!.VariablesWritten.Contains(v),
        _ => false,
    };

    private static VariableSymbol? BaseVar(Expr e) => e switch
    {
        NameExpr n => n.Symbol,
        IndexExpr ix => BaseVar(ix.Target),
        MemberExpr m => BaseVar(m.Target),
        _ => null,
    };
}
