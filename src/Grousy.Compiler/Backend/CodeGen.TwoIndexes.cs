using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;

namespace Grousy.Compiler.Backend;

/// <summary>Two indexes in memory, kept in X and Y over several statements (spec 11, Game fixes 1).</summary>
internal sealed partial class CodeGen
{
    /// <summary>
    /// The register that each of two index variables is loaded into, while the statements that use them are generated; empty elsewhere.
    /// It is only the choice of a register (<see cref="LoadIndex"/>): the optimizer drops the loads of a value already there.
    /// </summary>
    private readonly Dictionary<(VariableSymbol Storage, int Offset), Register> _indexIn = [];

    private static (VariableSymbol Storage, int Offset) PlaceOf(VariableSymbol v) => (v.Storage, v.AliasOf is null ? 0 : v.AliasOffset);

    /// <summary>The register chosen for <paramref name="index"/> while the statements around it use two indexes, or null.</summary>
    private Register? ChosenRegister(Expr index) =>
        _indexIn.Count > 0 && index is NameExpr { Symbol: VariableSymbol { InMemory: true } v } && _indexIn.TryGetValue(PlaceOf(v), out var r)
            && !_reserved.Contains(r) ? r : null;

    /// <summary>The code is a handler's own, or copied into one, which saves the registers it changes; a part and a function it calls save none.</summary>
    private bool InHandler => _ctx.FrameOwner is { IsInterrupt: true, IsPart: false };

    /// <summary>
    /// False in a handler whose <c>saves</c> leaves Y out (spec 6.3): the compiler obeys the list, so it does not choose Y where X would do.
    /// </summary>
    private bool HandlerMayTakeY => !InHandler || _ctx.FrameOwner.Declaration?.Saves is not { } saves || saves.Any(s => s.Register == Register.Y);

    /// <summary>
    /// The handler being generated saves Y whatever its code uses: its <c>saves</c> lists Y, or, with no list, it has a <c>jsr</c>,
    /// which counts as changing every register (spec 6.3).
    /// </summary>
    private bool HandlerSavesY => _ctx.FrameOwner.Declaration?.Saves is { } saves ? saves.Any(s => s.Register == Register.Y) : HasJsr(_ctx.FrameOwner);

    /// <summary>True if the code of <paramref name="f"/>, with the inline functions copied into it, has a <c>jsr</c>.</summary>
    private static bool HasJsr(FunctionSymbol f) => f.HasJsr || f.Callees.Any(c => c.IsInline && HasJsr(c));

    /// <summary>
    /// The code being generated is code that an interrupt may leave out: in an <c>if</c> or a <c>match</c>, or after a <c>return</c> or a
    /// <c>continue</c> in one. Kept only in a handler. A loop counts as run, and what follows a <c>break</c> or a <c>return</c> in it as done.
    /// </summary>
    private bool _mayBeLeftOut;

    /// <summary>Generates code that runs only for some values of a condition (<see cref="_mayBeLeftOut"/>).</summary>
    private void Sometimes(Action gen)
    {
        bool outside = _mayBeLeftOut;
        _mayBeLeftOut = true;
        gen();
        _mayBeLeftOut = outside;
    }

    /// <summary>True if <paramref name="s"/> may leave out the statements after it: it has a <c>continue</c>, or, outside a loop, a <c>return</c>.</summary>
    private bool MayLeaveOutTheRest(Stmt? s) => s switch
    {
        ContinueStmt => true,
        ReturnStmt => _loops.Count == 0,
        BlockStmt b => b.Code.Any(MayLeaveOutTheRest),
        IfStmt { Condition.ConstValue: long constant } i => MayLeaveOutTheRest(constant != 0 ? i.Then : i.Else),
        IfStmt i => MayLeaveOutTheRest(i.Then) || MayLeaveOutTheRest(i.Else),
        MatchStmt m => m.Arms.Any(a => MayLeaveOutTheRest(a.Body)),
        WhileStmt or ForStmt => _loops.Count == 0 && s.Descendants().Any(n => n is ReturnStmt),
        _ => false,
    };

    /// <summary>
    /// The statements of <paramref name="run"/> get X and Y. Not with fewer than three turns, since each index is loaded once in X too,
    /// nor in a handler that would save and restore Y only for this, 13 cycles, when what every interrupt does of them saves fewer.
    /// </summary>
    private bool TakesBothRegisters(IndexRun run) =>
        run.Turns >= 3 && (!InHandler || HandlerSavesY || !_mayBeLeftOut && 3 * (run.TurnsOfEveryPass - 2) > 13);

    /// <summary>
    /// Looks for statements from <paramref name="k"/> on that use two indexes in turn and nothing else that needs X or Y:
    /// <c>lx[e] = vx[v]</c> and <c>ly[e] = vy[v]</c>. Fills <see cref="_indexIn"/> when it finds them. Returns the statement to look at next.
    /// </summary>
    private int ChooseIndexRegisters(IReadOnlyList<Stmt> s, int k)
    {
        if (!_optimize || _reserved.Count > 0 || !HandlerMayTakeY) return k + 1;
        var run = new IndexRun(this);
        int end = k, lastOfFirst = k;
        while (end < s.Count && run.Add(s[end]))
        {
            if (run.UsedFirst) lastOfFirst = end;
            end++;
        }
        // A run that starts after the first index's last use may still go on further.
        if (run.Turns < 3) return Math.Max(k + 1, end == s.Count ? end : lastOfFirst + 1);
        if (!TakesBothRegisters(run)) return end;
        var (first, second) = run.InX == run.Indexes[1] ? (Register.Y, Register.X) : (Register.X, Register.Y);
        _indexIn[run.Indexes[0]] = first;
        _indexIn[run.Indexes[1]] = second;
        return end;
    }

    /// <summary>
    /// True when the statements of a loop's body use two indexes, neither of them the counter, so often in turn that X and Y serve them better:
    /// a load of an index is 3 cycles or more, and the counter in memory takes 6 to 8 more on each pass, and 2 more for each time the
    /// body reads it. Only the loads that every pass does count: not those in an <c>if</c>, or after a <c>continue</c>.
    /// </summary>
    private bool TwoIndexesSaveMore(BlockStmt body, VariableSymbol counter)
    {
        if (!_optimize || !HandlerMayTakeY) return false;
        var s = body.Code;
        int saved = 0;
        bool afterContinue = false;
        for (int k = 0; k < s.Count;)
        {
            var run = new IndexRun(this) { AfterContinue = afterContinue };
            int end = k;
            while (end < s.Count && run.Add(s[end])) end++;
            if (run.Indexes.Contains(PlaceOf(counter))) return false;
            if (TakesBothRegisters(run)) saved += 3 * Math.Max(0, run.TurnsOfEveryPass - 2);
            end = Math.Max(end, k + 1);
            afterContinue |= s.Take(end).Skip(k).Any(stmt => stmt.Descendants().Any(n => n is ContinueStmt));
            k = end;
        }
        return saved > 8 + 2 * body.Descendants().Count(n => n is NameExpr { Symbol: { } read } && read == counter);
    }

    /// <summary><c>t[e] = q[v]</c> of 16-bit elements with e and v in X and Y: each byte straight from one to the other. False when it does not apply.</summary>
    private bool CopyBetweenIndexes(IndexExpr to, Expr value)
    {
        if (WithoutCasts(value) is not IndexExpr from || IsPointerIndex(from) || from.Type.Size != 2 || ArrayOf(to).IsVolatile || ArrayOf(from).IsVolatile) return false;
        var (toIndex, fromIndex) = (FoldIndexOffset(to.Index, ArrayOf(to)).Index, FoldIndexOffset(from.Index, ArrayOf(from)).Index);
        if (ChosenRegister(toIndex) is not { } x || ChosenRegister(fromIndex) is not { } y || x == y) return false;
        var (read, write) = (IndexedOperand(from, 2)!, IndexedOperand(to, 2)!);
        for (int b = 0; b < 2; b++) { read(Mnemonic.Lda, b); write(Mnemonic.Sta, b); }
        return true;
    }

    /// <summary>The index variables of statements in a row: at most two, neither changed, and no other use of X and Y.</summary>
    private sealed class IndexRun(CodeGen gen)
    {
        /// <summary>The index variables, in the order used.</summary>
        public List<(VariableSymbol Storage, int Offset)> Indexes { get; private set; } = [];
        /// <summary>How often the code goes from one index to another, with the first one.</summary>
        public int Turns { get; private set; }
        /// <summary>As <see cref="Turns"/>, without the code that a pass may leave out: in an <c>if</c>, after a <c>continue</c>, right of <c>&amp;&amp;</c>.</summary>
        public int TurnsOfEveryPass { get; private set; }
        /// <summary>The index that <c>inc</c> or <c>dec</c> needs in X, or null.</summary>
        public (VariableSymbol Storage, int Offset)? InX { get; private set; }
        /// <summary>The statement added last uses the first index.</summary>
        public bool UsedFirst { get; private set; }
        private (VariableSymbol Storage, int Offset)? _last, _lastOfEveryPass;
        /// <summary>The code looked at is in an <c>if</c> or right of <c>&amp;&amp;</c>.</summary>
        private bool _conditional;
        /// <summary>A <c>continue</c> before the code looked at may leave it out.</summary>
        public bool AfterContinue { get; set; }

        /// <summary>Adds a statement; false, with nothing changed, when it is not of this kind.</summary>
        public bool Add(Stmt stmt)
        {
            var before = (Indexes, Turns, TurnsOfEveryPass, InX, _last, _lastOfEveryPass);
            Indexes = [.. Indexes];
            UsedFirst = false;
            if (Statement(stmt)) return true;
            (Indexes, Turns, TurnsOfEveryPass, InX, _last, _lastOfEveryPass) = before;
            return false;
        }

        private bool Statement(Stmt stmt) => stmt switch
        {
            BlockStmt b => b.Code.All(Statement),
            IfStmt i => Value(i.Condition) && Conditional(() => Statement(i.Then) && (i.Else is null || Statement(i.Else))),
            VarDecl { Init: { } value, Symbol: { InMemory: true } v } => Value(value) && Unchanged(v),
            VarDecl { Init: null } or BreakStmt => true,
            ContinueStmt => AfterContinue = true,
            AssignStmt a => Assignment(a),
            _ => false,
        };

        /// <summary>Looks at code that a pass may leave out.</summary>
        private bool Conditional(Func<bool> look)
        {
            bool outside = _conditional;
            _conditional = true;
            bool fits = look();
            _conditional = outside;
            return fits;
        }

        private bool Assignment(AssignStmt a)
        {
            // x op= v reads the place first, then v, and writes the place.
            if (BaseVar(a.Target) is not { InMemory: true } changed) return false;
            return (a.Op == TokenKind.Eq || Value(a.Target)) && Value(a.Value) && Value(a.Target) && Unchanged(changed) && StepInX(a);
        }

        /// <summary>The place that <c>inc</c> and <c>dec</c> step has its index in X; false when the other index needs X already.</summary>
        private bool StepInX(AssignStmt a)
        {
            var element = a.Target as IndexExpr ?? (a.Target as MemberExpr)?.Target as IndexExpr;
            if (element is not { Index.ConstValue: null }) return true;
            bool steps = a.Op is TokenKind.PlusEq or TokenKind.MinusEq
                && (a.Value.ConstValue == (a.Target.Type.Size == 1 ? 1 : 256) || a.Op == TokenKind.PlusEq && a.Target.Type.Size == 2 && SignedByte(a.Value) is not null)
                || a.Op == TokenKind.Eq && a.Target.Type.Size == 2 && SignedAddend(a.Value, x => SamePlace(WithoutCasts(x), a.Target)) is not null;
            if (!steps) return true;
            var index = Index(element)!.Value;
            if (InX is { } other && other != index) return false;
            InX = index;
            return true;
        }

        private bool Unchanged(VariableSymbol changed) => !Indexes.Any(i => i.Storage == changed.Storage || Overlap(i.Storage, changed));

        /// <summary>A value (or the place of a store): its indexes, in the order read; false when it needs X or Y for something else.</summary>
        private bool Value(Expr e)
        {
            if (e.ConstValue is not null) return true;
            switch (e)
            {
                case NameExpr { Symbol: VariableSymbol { InMemory: true } }: return true;
                case IndexExpr { Index.ConstValue: not null } constant: return !IsPointerIndex(constant);
                case IndexExpr element: return Index(element) is { } index && Use(index);
                case MemberExpr m: return Value(m.Target);
                case CastExpr c: return Value(c.Operand);
                case UnaryExpr u: return Value(u.Operand);
                case BinaryExpr { Op: TokenKind.AmpAmp or TokenKind.PipePipe } b: return Value(b.Left) && Conditional(() => Value(b.Right));
                case BinaryExpr b: return Value(b.Left) && Value(b.Right);
                default: return false;
            }
        }

        /// <summary>The variable that is the index of <paramref name="element"/>, or null for a pointer's element, a volatile index or one that needs code.</summary>
        private (VariableSymbol Storage, int Offset)? Index(IndexExpr element) =>
            !IsPointerIndex(element) && gen.FoldIndexOffset(element.Index, ArrayOf(element)).Index is NameExpr { Symbol: VariableSymbol { InMemory: true, IsVolatile: false } v }
                ? PlaceOf(v) : null;

        private bool Use((VariableSymbol Storage, int Offset) index)
        {
            if (!Indexes.Contains(index))
            {
                if (Indexes.Count == 2) return false;
                Indexes.Add(index);
            }
            UsedFirst |= index == Indexes[0];
            if (_last != index) Turns++;
            _last = index;
            if (_conditional || AfterContinue) return true;
            if (_lastOfEveryPass != index) TurnsOfEveryPass++;
            _lastOfEveryPass = index;
            return true;
        }
    }
}
