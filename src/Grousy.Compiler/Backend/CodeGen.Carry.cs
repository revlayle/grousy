using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>An add whose overflow the next statement asks for (V2 fixes 1, spec 11).</summary>
internal sealed partial class CodeGen
{
    /// <summary>
    /// A number in memory that a carry chain adds to or adds: a variable, a field or an array element (V2 fixes 2).
    /// <paramref name="Use"/> emits an instruction on its byte 0 or 1, and changes neither A nor the carry.
    /// </summary>
    private readonly record struct ChainPlace(VariableSymbol Variable, Expr? Index, Action<Mnemonic, int> Use);

    /// <summary>
    /// <paramref name="e"/> as a <see cref="ChainPlace"/>; null when it is not in ordinary memory (also when it is reached
    /// through a pointer), is signed, or has an index that needs code or that changes with the element itself.
    /// </summary>
    private ChainPlace? PlaceInChain(Expr e)
    {
        if (e.ConstValue is not null || e.Type.IsSigned || ReadsVolatile(e)) return null;
        var (variable, index) = e switch
        {
            NameExpr { Symbol: { InMemory: true } v } => (v, null),
            IndexExpr ix when !IsPointerIndex(ix) => (ArrayOf(ix), ix.Index),
            _ => ((VariableSymbol?)null, null),
        };
        if (variable is null || index is not null && ReadsVar(index, variable)) return null;
        return InPlaceBytes(e) is { } use ? new(variable, index, use) : null;
    }

    /// <summary>The bytes of an 8- or 16-bit value used in place without changing A or the carry, or null.</summary>
    private Action<Mnemonic, int>? InPlaceBytes(Expr e)
    {
        if (e.Type.Size == 2) return Simple2(e) is var (lo, hi) ? (m, b) => Op(m, b == 0 ? lo : hi) : IndexedOperand(e, 2);
        return Simple1(e) is { } op ? (m, _) => Op(m, op) : IndexedOperand(e);
    }

    /// <summary>True if storing into <paramref name="place"/> may change what <paramref name="e"/> gives.</summary>
    private bool MayChange(ChainPlace place, Expr e)
    {
        if (!ReadsVar(e, place.Variable)) return false;
        // Two elements of one array, each with a constant index of its own.
        return !(e is IndexExpr { Index.ConstValue: long i } ix && place.Index?.ConstValue is long j && i != j && ArrayOf(ix) == place.Variable);
    }

    /// <summary>
    /// <c>x += y</c> then <c>if x &lt; y { ... }</c> (or <c>y &gt; x</c>), unsigned: the sum is below y exactly when the add
    /// carried, so the test is <c>bcc skip</c> right after the add. When the body is only <c>z += 1</c> and the next
    /// statement is <c>z += w</c>, the three are one carry chain: the second add takes the carry, with no <c>clc</c> and no
    /// branch. x, y, z and w are variables, fields or elements (<see cref="PlaceInChain"/>), y also a loop's register and w
    /// any value used in place. x and y are not the same memory, and an index is not changed by the statements.
    /// </summary>
    /// <returns>How many statements from <paramref name="k"/> on were generated; 0 when they are not of this form.</returns>
    private int AddThenTestCarry(IReadOnlyList<Stmt> s, int k)
    {
        if (k + 1 >= s.Count
            || s[k] is not AssignStmt { Op: TokenKind.PlusEq, Target: var sum, Value: { ConstValue: null } addend } add
            || s[k + 1] is not IfStmt { Condition: BinaryExpr c } test
            || !(c.Op == TokenKind.Less && SameValue(c.Left, sum) && SameValue(c.Right, addend)
                || c.Op == TokenKind.Greater && SameValue(c.Left, addend) && SameValue(c.Right, sum))
            || sum.Type.Size != addend.Type.Size || PlaceInChain(sum) is not { } x)
            return 0;
        var held = addend is NameExpr { Symbol.Register: not null } && !addend.Type.IsSigned;
        ChainPlace y = default;
        if (!held)
        {
            if (PlaceInChain(addend) is not { } other || MayChange(x, addend)) return 0;
            y = other;
        }

        int from = _out.Count;
        Source(add);
        Emit(Clc);
        if (held) { GenA(addend); x.Use(Adc, 0); x.Use(Sta, 0); }
        else for (int b = 0; b < sum.Type.Size; b++) { x.Use(Lda, b); y.Use(Adc, b); x.Use(Sta, b); }
        if (_keeping.Count > 0) CheckKeeps(add, from);

        if (AddsCarryTo(test, k + 2 < s.Count ? s[k + 2] : null) is var (z, w, size))
        {
            from = _out.Count;
            Source(test);
            Source(s[k + 2]);
            for (int b = 0; b < size; b++) { z(Lda, b); w(Adc, b); z(Sta, b); }
            if (_keeping.Count > 0) CheckKeeps(s[k + 2], from);
            return 3;
        }

        Source(test);
        var end = NewLabel("endif");
        var otherwise = test.Else is null ? end : NewLabel("else");
        Branch(Bcc, otherwise);
        Sometimes(() => GenBlock(test.Then));
        if (test.Else is not null)
        {
            if (!EndsWithJump()) Jmp(end);
            Place(otherwise);
            Sometimes(() => GenStmt(test.Else));
        }
        Place(end);
        return 2;
    }

    /// <summary>
    /// For <c>if ... { z += 1 }</c> followed by <c>z += w</c>: the bytes of z and of w, used in place without changing the
    /// carry, and z's size. w must not read z, which would hold the 1 already. Null otherwise.
    /// </summary>
    private (Action<Mnemonic, int> Z, Action<Mnemonic, int> W, int Size)? AddsCarryTo(IfStmt test, Stmt? next)
    {
        if (test.Else is not null
            || test.Then.Code is not [AssignStmt { Op: TokenKind.PlusEq, Value.ConstValue: 1, Target: var target }]
            || next is not AssignStmt { Op: TokenKind.PlusEq, Target: var again, Value: var w } || !SameValue(target, again)
            || PlaceInChain(target) is not { } z || MayChange(z, w) || ReadsVolatile(w) || ContainsCall(w)) return null;
        // A byte added to a word is widened in place; one that needs code is not.
        var use = target.Type.Size == 2 && w.Type.Size == 1 ? Simple2(w) is var (lo, hi) ? (m, b) => Op(m, b == 0 ? lo : hi) : null : InPlaceBytes(w);
        return use is null ? null : (z.Use, use, target.Type.Size);
    }
}
