using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Semantics;

/// <summary>
/// Replaces every checked expression that has a <see cref="Expr.Lowered"/> form with that form, and a condition that has a constant
/// part with the rest of it.
/// </summary>
/// <param name="layout">The memory map, for the volatile and overlay areas a constant pointer may reach.</param>
internal sealed class Lowering(MemoryLayout layout)
{
    /// <summary>Lowers the body of <paramref name="function"/>.</summary>
    public void Apply(FunctionSymbol function, BlockStmt body)
    {
        _function = function;
        Apply(body);
    }

    private FunctionSymbol _function = null!;

    private void Apply(Stmt stmt)
    {
        switch (stmt)
        {
            case VarDecl v: if (v.Init is not null) v.Init = Lower(v.Init); break;
            case AssignStmt a: a.Target = Lower(a.Target); a.Value = Lower(a.Value); break;
            case ExprStmt e: e.Expr = Lower(e.Expr); break;
            case BlockStmt b: foreach (var s in b.Statements) Apply(s); break;
            case IfStmt i:
                i.Condition = Lower(i.Condition);
                Apply(i.Then);
                if (i.Else is not null) Apply(i.Else);
                break;
            case WhileStmt w: w.Condition = Lower(w.Condition); Apply(w.Body); break;
            case ForStmt f:
                f.From = Lower(f.From);
                f.To = Lower(f.To);
                if (f.Step is not null) f.Step = Lower(f.Step);
                Apply(f.Body);
                break;
            case MatchStmt m:
                m.Subject = Lower(m.Subject);
                foreach (var arm in m.Arms) Apply(arm.Body);
                break;
            case ReturnStmt r: if (r.Value is not null) r.Value = Lower(r.Value); break;
            // Nothing to lower: compile-time code, assembly, and statements with no expression.
            case BreakStmt or ContinueStmt or ErrorStmt or ConstDecl or AsmStmt or EmitStmt or AssertStmt: break;
            default: throw new InvalidOperationException($"Lowering does not know a {stmt.GetType().Name}");
        }
    }

    private Expr Lower(Expr e)
    {
        e = e.Lowered ?? e;
        switch (e)
        {
            case UnaryExpr u: u.Operand = Lower(u.Operand); return WithoutConstantPart(u);
            case BinaryExpr b: b.Left = Lower(b.Left); b.Right = Lower(b.Right); return WithoutConstantPart(b);
            case CallExpr c:
                for (int i = 0; i < c.Args.Count; i++) c.Args[i] = Lower(c.Args[i]);
                break;
            case IndexExpr ix:
                ix.Target = Lower(ix.Target);
                ix.Index = Lower(ix.Index);
                if (ix.Target.Type.IsPointer && ConstantAddress(ix.Target) is { } address) return AtConstantAddress(ix, address, _function);
                break;
            case MemberExpr m: m.Target = Lower(m.Target); break;
            case CastExpr c: c.Operand = Lower(c.Operand); break;
            // Leaves, and values the checker has already made constant.
            case NumberExpr or RealExpr or CharExpr or StringExpr or BoolExpr or NameExpr or AsmLabelExpr
                or ArrayLiteralExpr or StructLiteralExpr or ListForExpr: break;
            default: throw new InvalidOperationException($"Lowering does not know a {e.GetType().Name}");
        }
        return e;
    }

    /// <summary>
    /// A condition with a constant part (<c>c || (K &amp;&amp; d)</c>) as what is left of it (spec 11, V2 fixes 3): <c>c</c> when K is false. The
    /// right side of <c>&amp;&amp;</c> or <c>||</c> decides only where the left one has nothing to do: no call, and no read of volatile memory.
    /// </summary>
    public static Expr WithoutConstantPart(Expr e)
    {
        switch (e)
        {
            case { ConstValue: not null }: return e;
            case UnaryExpr { Op: TokenKind.Bang, Operand.ConstValue: long v }: return Truth(v == 0);
            case BinaryExpr { Op: TokenKind.AmpAmp or TokenKind.PipePipe } b:
                bool and = b.Op == TokenKind.AmpAmp;
                if (b.Left.ConstValue is long l) return (l != 0) == and ? b.Right : Truth(!and);
                if (b.Right.ConstValue is long r) return (r != 0) == and ? b.Left : HasNoEffect(b.Left) ? Truth(!and) : e;
                return e;
            default: return e;
        }

        BoolExpr Truth(bool value) => new(e.Pos, value) { Type = GrousyType.Bool, ConstValue = value ? 1 : 0 };

        static bool HasNoEffect(Expr x) => !x.Descendants().Any(n => n
            is CallExpr { Function: not null } or NameExpr { Symbol.IsVolatile: true } or IndexExpr { Target.Type.IsPointer: true });
    }

    /// <summary>The address a pointer expression of constants gives (<c>P</c>, <c>P + 40</c>), or null.</summary>
    public static int? ConstantAddress(Expr e) => e switch
    {
        { ConstValue: long c } => (int)c & 0xFFFF,
        BinaryExpr { Op: TokenKind.Plus } b when ConstantAddress(b.Left) is { } l && ConstantAddress(b.Right) is { } r => (l + r) & 0xFFFF,
        BinaryExpr { Op: TokenKind.Minus } b when ConstantAddress(b.Left) is { } l && ConstantAddress(b.Right) is { } r => (l - r) & 0xFFFF,
        CastExpr { Type.Size: 2 } c => ConstantAddress(c.Operand),
        _ => null,
    };

    /// <summary>The arrays that stand for the memory at constant pointers, by address, element type and place of the second byte.</summary>
    private readonly Dictionary<(int Address, GrousyType Element, int SecondByte), VariableSymbol> _constantPlaces = [];

    /// <summary>
    /// <c>P[i]</c> with P a constant pointer (V2 fixes 1, spec 11): an element of an array at that address, so it needs
    /// no copy of the pointer in zero page. The index counts bytes (doubled for a 16-bit element), and a constant one
    /// is part of the address. The array is always addressed with a 16-bit address, since the index may leave zero page.
    /// </summary>
    /// <param name="function">The function whose code reaches the memory.</param>
    public IndexExpr AtConstantAddress(IndexExpr ix, int address, FunctionSymbol function)
    {
        var u8 = GrousyType.U8;
        int stride = ix.Stride != 0 ? ix.Stride : ix.Type.Size;
        address += ix.Offset;
        Expr index = ix.Index;
        if (index.ConstValue is long c)
        {
            address += (int)c * stride;
            index = new NumberExpr(index.Pos, 0) { Type = u8, ConstValue = 0 };
        }
        else if (stride == 2)
            index = new BinaryExpr(index.Pos, TokenKind.Shl, index, new NumberExpr(index.Pos, 1) { Type = u8, ConstValue = 1 }) { Type = u8 };
        address &= 0xFFFF;
        var key = (address, ix.Type, ix.SecondByte);
        if (!_constantPlaces.TryGetValue(key, out var place))
        {
            int last = Math.Min(0xFFFF, address + 255 + ix.SecondByte);
            _constantPlaces[key] = place = new VariableSymbol($"${address:X4}", ix.Pos, GrousyType.ArrayOf(ix.Type, 256), VariableKind.Global, null)
            {
                FixedAddress = address,
                Address = address,
                HighTable = ix.SecondByte,
                IsConstantPlace = true,
                InOverlayArea = layout.Overlays.Values.Any(a => a.Overlaps(new AddressRange(address, last))),
            };
        }
        function.UsedGlobals.Add(place);
        return new IndexExpr(ix.Pos, new NameExpr(ix.Target.Pos, place.Name) { Symbol = place, Type = place.Type }, index) { Type = ix.Type };
    }
}
