using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Backend;

/// <summary>
/// In the copy of an <c>inline fn</c>, a pointer parameter that stands for an address known at compile time is replaced by that
/// address (spec 6.2, V2 fixes 2): <c>p[i]</c> is <c>lda x,y</c>, not <c>lda (p),y</c>, <c>p.lo</c> is the variable's own byte, and the
/// pointer takes no memory. So is an integer or <c>bool</c> parameter that stands for a constant (V2 fixes 3), and what it is then
/// part of is worked out at compile time, and a parameter that stands for a variable that nothing in the body changes (V2 fixes 4).
/// A known address is used directly outside an <c>inline fn</c> too: <c>addr(x)[i]</c>, <c>(p + 32)[i]</c>.
/// </summary>
internal sealed partial class CodeGen
{
    /// <summary>
    /// The parameters of the inline function <paramref name="f"/> that this call lets the copy do without, each with its argument:
    /// one in memory that the body never assigns, nor names in assembly, nor takes the address of, and that is a pointer given
    /// <c>addr()</c> of a variable, a field or an element with a constant index, or a constant address, plus or minus a constant, or
    /// an integer or <c>bool</c> given a constant, which has the parameter's type, or any of these given a variable (<see cref="StandsFor"/>).
    /// </summary>
    private Dictionary<VariableSymbol, Expr> KnownArguments(FunctionSymbol f, CallExpr call)
    {
        var known = new Dictionary<VariableSymbol, Expr>();
        for (int i = 0; i < call.Args.Count; i++)
        {
            var p = f.Parameters[i];
            var arg = call.Args[i];
            var at = p.Type.IsPointer && Lowering.ConstantAddress(arg) is null ? VariableAt(arg) : null;
            var variable = at is null && StandsFor(f, p, arg) ? ((NameExpr)arg).Symbol : null;
            if (p.AddressTaken || p.AsmZeroPage || !(variable is not null || (p.Type.IsPointer ? Lowering.ConstantAddress(arg) is not null || at is not null
                    : (p.Type.IsInteger || p.Type.Kind == TypeKind.Bool) && p.PassedIn is null && arg.ConstValue is not null))) continue;
            if (f.Declaration!.Body.Descendants().Any(n => n switch
                {
                    AssignStmt a => a.Target is NameExpr { Symbol: { } s } && s == p || a.Target is MemberExpr { Target: NameExpr { Symbol: { } m } } && m == p,
                    AsmStmt asm => asm.Effects!.VariablesRead.Contains(p) || asm.Effects.VariablesWritten.Contains(p)
                        || asm.Lines.OfType<AsmInstruction>().Any(l => l.Value?.Variable == p),
                    _ => false,
                })) continue;
            // Its uses are uses of the variable, for zero page (spec 8.2).
            if ((variable ?? at?.Variable) is { } used) used.Weight += p.Weight * (long)Math.Pow(8, Math.Min(_loopDepth, 5));
            if (variable is not null)
            {
                variable.Dereferenced |= p.Dereferenced;
                known[p] = arg;
                continue;
            }
            known[p] = !p.Type.IsPointer ? Constant(arg.Pos, arg.ConstValue!.Value, p.Type) : arg.Type == p.Type ? arg : new CastExpr(arg.Pos, arg, new NamedTypeSyntax(arg.Pos, "u16")) { Type = p.Type, ConstValue = arg.ConstValue };
        }
        return known;
    }

    /// <summary>
    /// True if the parameter <paramref name="p"/> of the inline function <paramref name="f"/> may be the variable <paramref name="arg"/> itself: one of the
    /// same type, not volatile, that nothing in the body changes (<see cref="MayChange"/>). A pointer that the body reads through is one that
    /// can be in zero page, where it then goes as if the source read through it by name (spec 8.2): not a field. A variable of a bank or an
    /// overlay is copied outside it, since the body may show another bank there.
    /// </summary>
    private bool StandsFor(FunctionSymbol f, VariableSymbol p, Expr arg) =>
        p.PassedIn is null && arg is NameExpr { ConstValue: null, Symbol: { IsVolatile: false } v } && arg.Type.SameAs(p.Type)
        && (p.Type.IsInteger || p.Type.IsPointer || p.Type.Kind == TypeKind.Bool)
        && (!p.Dereferenced || DirectPointer(arg) is not null && v.FixedAddress is null)
        && (v.Storage.OverlayArea is null && !v.Storage.InOverlayArea || v.Storage.Module == _ctx.FrameOwner.Module)
        && !MayChange(f, v);

    /// <summary>
    /// True if the body of <paramref name="f"/> may change <paramref name="v"/>: it assigns it, by name or in assembly, or calls a function that does; or v can
    /// be reached through a pointer (its address is taken, or fixed) and the body writes through one, has assembly or calls a function.
    /// </summary>
    private bool MayChange(FunctionSymbol f, VariableSymbol v)
    {
        bool reachable = v.AddressTaken || v.Storage.AddressTaken || v.Storage.FixedAddress is not null;
        return AssignedBy(f).Any(w => Overlap(w, v))
            || reachable && (f.Callees.Count > 0 || f.Declaration!.Body.Descendants().Any(n => n is AsmStmt or CallExpr { Function: not null }
                || n is AssignStmt { Target: var to } && to.Descendants().Any(t => t is IndexExpr ix && IsPointerIndex(ix))));
    }

    private readonly Dictionary<FunctionSymbol, HashSet<VariableSymbol>> _assignedBy = [];

    /// <summary>The variables that a function and those it calls assign, by name or in assembly. What is written through a pointer is not among them.</summary>
    private HashSet<VariableSymbol> AssignedBy(FunctionSymbol f)
    {
        if (_assignedBy.TryGetValue(f, out var known)) return known;
        var assigned = _assignedBy[f] = [];
        foreach (var n in f.Declaration?.Body.Descendants() ?? [])
        {
            if (n is AssignStmt a && BaseVar(a.Target) is { } target) assigned.Add(target);
            if (n is AsmStmt { Effects: { } effects }) assigned.UnionWith(effects.VariablesWritten);
        }
        foreach (var callee in f.Callees) assigned.UnionWith(AssignedBy(callee));
        return assigned;
    }

    private static NumberExpr Constant(SourcePos pos, long value, GrousyType type)
    {
        value = Checker.Normalize(value, type);
        return new NumberExpr(pos, value) { Type = type, ConstValue = value };
    }

    /// <summary>The value of an expression that a constant in place of a parameter makes constant, wrapped to its type as at run time; null for any other.</summary>
    private static long? Folded(Expr e)
    {
        long? value = e switch
        {
            UnaryExpr { Operand.ConstValue: long v } u => u.Op switch { TokenKind.Bang => v == 0 ? 1 : 0, TokenKind.Minus => -v, TokenKind.Tilde => ~v, _ => v },
            MemberExpr { Target.ConstValue: long w } m => m.Member == "hi" ? w >> 8 & 0xFF : w & 0xFF,
            CastExpr { Operand.ConstValue: long v } => v,
            BinaryExpr { Left.ConstValue: long l, Right.ConstValue: long r } b => b.Op switch
            {
                TokenKind.Plus => l + r, TokenKind.Minus => l - r, TokenKind.Amp => l & r, TokenKind.Pipe => l | r, TokenKind.Caret => l ^ r,
                TokenKind.Shl => l << (int)r, TokenKind.Shr => l >> (int)r,
                TokenKind.EqEq => Bit(l == r), TokenKind.NotEq => Bit(l != r), TokenKind.Less => Bit(l < r), TokenKind.LessEq => Bit(l <= r),
                TokenKind.Greater => Bit(l > r), TokenKind.GreaterEq => Bit(l >= r),
                _ => null,
            },
            _ => null,
        };
        return value is long known ? Checker.Normalize(known, e.Type) : null;

        static long Bit(bool b) => b ? 1 : 0;
    }

    /// <summary>The variable whose memory <c>addr(x)</c>, plus or minus constants, points to, and the offset in it; null for anything else.</summary>
    private (VariableSymbol Variable, int Offset)? VariableAt(Expr address) =>
        AddressBytes(address, 0) is (ImmVarByte { Variable: var v, Offset: var offset }, _) && !v.InChr ? (v, offset) : null;

    /// <summary>The views that stand for the memory at a known pointer, so that the same place is the same symbol.</summary>
    private readonly Dictionary<(VariableSymbol Variable, int Offset, GrousyType Type, int SecondByte), VariableSymbol> _pointedAt = [];

    /// <summary>
    /// Replaces the parameters <paramref name="known"/> in <paramref name="body"/>, which is shared by every copy, and each element at an address known at
    /// compile time (<c>addr(x)[i]</c>), until the result is disposed.
    /// </summary>
    private Replaced ArgumentsReplaced(BlockStmt body, Dictionary<VariableSymbol, Expr> known)
    {
        var undo = new Replaced();
        Visit(body);
        return undo;

        void Visit(Node node)
        {
            switch (node)
            {
                case VarDecl { Init: { } init } v: Put(init, e => v.Init = e); break;
                case AssignStmt a: Put(a.Target, e => a.Target = e); Put(a.Value, e => a.Value = e); break;
                case ExprStmt s: Put(s.Expr, e => s.Expr = e); break;
                case IfStmt i: Put(i.Condition, e => i.Condition = e); break;
                case WhileStmt w: Put(w.Condition, e => w.Condition = e); break;
                case ForStmt f:
                    Put(f.From, e => f.From = e);
                    Put(f.To, e => f.To = e);
                    if (f.Step is { } step) Put(step, e => f.Step = e);
                    break;
                case MatchStmt m: Put(m.Subject, e => m.Subject = e); break;
                case ReturnStmt { Value: { } value } r: Put(value, e => r.Value = e); break;
            }
            foreach (var child in node.Children) if (child is not Expr) Visit(child);
        }

        void Put(Expr old, Action<Expr> set)
        {
            var now = Replace(old);
            if (ReferenceEquals(now, old)) return;
            set(now);
            undo.Add(() => set(old));
        }

        Expr Replace(Expr e)
        {
            switch (e)
            {
                case NameExpr { Symbol: { } p } when known.TryGetValue(p, out var address): return address;
                case UnaryExpr u: Put(u.Operand, x => u.Operand = x); break;
                case BinaryExpr b: Put(b.Left, x => b.Left = x); Put(b.Right, x => b.Right = x); break;
                case CallExpr c:
                    for (int i = 0; i < c.Args.Count; i++) { int at = i; Put(c.Args[at], x => c.Args[at] = x); }
                    break;
                case MemberExpr m: Put(m.Target, x => m.Target = x); break;
                case CastExpr c: Put(c.Operand, x => c.Operand = x); break;
                case IndexExpr ix:
                    Put(ix.Target, x => ix.Target = x);
                    Put(ix.Index, x => ix.Index = x);
                    if (!IsPointerIndex(ix)) break;
                    if (Lowering.ConstantAddress(ix.Target) is { } constant) return _program.Lowering.AtConstantAddress(ix, constant, _ctx.FrameOwner);
                    if (VariableAt(ix.Target) is var (variable, offset)) return InVariable(ix, variable, offset);
                    break;
            }
            if (known.Count == 0) return e;
            if (e.ConstValue is null && Folded(e) is long value)
            {
                e.ConstValue = value;
                undo.Add(() => e.ConstValue = null);
            }
            return Lowering.WithoutConstantPart(e);
        }
    }

    /// <summary>
    /// <c>p[i]</c> with p the address of <paramref name="v"/> plus <paramref name="offset"/>: with a constant index a variable, else an
    /// element of an array, that is a view of v's bytes there. The index counts bytes, as for a pointer.
    /// </summary>
    private Expr InVariable(IndexExpr ix, VariableSymbol v, int offset)
    {
        int stride = Stride(ix), second = ix.Type.Size == 2 ? ix.SecondByte : 1;
        offset += ix.Offset;
        if (ix.Index.ConstValue is long c)
        {
            offset += (int)c * stride;
            if (second == 1) return new NameExpr(ix.Pos, v.Name) { Symbol = View(ix.Type), Type = ix.Type };
        }
        var u8 = GrousyType.U8;
        var index = ix.Index.ConstValue is not null ? new NumberExpr(ix.Index.Pos, 0) { Type = u8, ConstValue = 0 }
            : stride == 2 ? new BinaryExpr(ix.Index.Pos, TokenKind.Shl, ix.Index, new NumberExpr(ix.Index.Pos, 1) { Type = u8, ConstValue = 1 }) { Type = u8 }
            : ix.Index;
        var array = View(GrousyType.ArrayOf(ix.Type, 256));
        return new IndexExpr(ix.Pos, new NameExpr(ix.Target.Pos, v.Name) { Symbol = array, Type = array.Type }, index) { Type = ix.Type };

        VariableSymbol View(GrousyType type)
        {
            // Two arrays of one element type are one view, though their types are made for each access.
            var key = (v, offset, type.IsArray ? type.Element! : type, type.IsArray ? 256 + second : 0);
            if (_pointedAt.TryGetValue(key, out var view)) return view;
            return _pointedAt[key] = new VariableSymbol(v.Name, v.Pos, type, v.Kind, v.Owner) { AliasOf = v, AliasOffset = offset, HighTable = type.IsArray ? second : null, FixedAddress = v.FixedAddress + offset };
        }
    }

    /// <summary>What <see cref="ArgumentsReplaced"/> changed in a body, put back when disposed.</summary>
    private sealed class Replaced : IDisposable
    {
        private readonly List<Action> _undo = [];
        public void Add(Action undo) => _undo.Add(undo);
        public void Dispose()
        {
            for (int i = _undo.Count - 1; i >= 0; i--) _undo[i]();
        }
    }
}
