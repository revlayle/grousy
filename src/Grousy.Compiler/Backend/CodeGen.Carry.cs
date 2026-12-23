using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>An add whose overflow the next statement asks for (V2 fixes 1, spec 11).</summary>
internal sealed partial class CodeGen
{
    /// <summary>
    /// <c>x += y</c> then <c>if x &lt; y { ... }</c> (or <c>y &gt; x</c>), unsigned: the sum is below y exactly when the add
    /// carried, so the test is <c>bcc skip</c> right after the add. When the body is only <c>z += 1</c> and the next
    /// statement is <c>z += w</c>, the three are one carry chain: the second add takes the carry, with no <c>clc</c> and no
    /// branch. x and y are different variables in memory and neither is volatile; nor is z.
    /// </summary>
    /// <returns>How many statements from <paramref name="k"/> on were generated; 0 when they are not of this form.</returns>
    private int AddThenTestCarry(IReadOnlyList<Stmt> s, int k)
    {
        if (k + 1 >= s.Count
            || s[k] is not AssignStmt { Op: TokenKind.PlusEq, Target: NameExpr { Symbol: { InMemory: true, IsVolatile: false } x } sum, Value: NameExpr { ConstValue: null, Symbol: { IsVolatile: false } y } addend } add
            || x.Type.IsSigned || y.Type.IsSigned || x.Type.Size != y.Type.Size || ReadsVar(addend, x)
            || s[k + 1] is not IfStmt { Condition: BinaryExpr c } test
            || !(c.Op == TokenKind.Less && SameValue(c.Left, sum) && SameValue(c.Right, addend)
                || c.Op == TokenKind.Greater && SameValue(c.Left, addend) && SameValue(c.Right, sum)))
            return 0;
        // A word (or pointer) in memory, or a byte there or in a loop's register.
        Action<Mnemonic, int> other;
        if (x.Type.Size == 2)
        {
            if (InPlace16(addend, x) is not { } word) return 0;
            other = word;
        }
        else if (Simple1(addend) is { } op) other = (m, _) => Op(m, op);
        else other = (_, _) => { };

        int from = _out.Count;
        Source(add);
        Emit(Clc);
        if (y.InMemory)
            for (int b = 0; b < x.Type.Size; b++) { Op(Lda, Var(x, b)); other(Adc, b); Op(Sta, Var(x, b)); }
        else { GenA(addend); Op(Adc, Var(x)); Op(Sta, Var(x)); }
        if (_keeping.Count > 0) CheckKeeps(add, from);

        if (AddsCarryTo(test, k + 2 < s.Count ? s[k + 2] : null) is var (z, w))
        {
            from = _out.Count;
            Source(test);
            Source(s[k + 2]);
            for (int b = 0; b < z.Type.Size; b++) { Op(Lda, Var(z, b)); w(Adc, b); Op(Sta, Var(z, b)); }
            if (_keeping.Count > 0) CheckKeeps(s[k + 2], from);
            return 3;
        }

        Source(test);
        var end = NewLabel("endif");
        var otherwise = test.Else is null ? end : NewLabel("else");
        Branch(Bcc, otherwise);
        GenBlock(test.Then);
        if (test.Else is not null)
        {
            if (!EndsWithJump()) Jmp(end);
            Place(otherwise);
            GenStmt(test.Else);
        }
        Place(end);
        return 2;
    }

    /// <summary>
    /// For <c>if ... { z += 1 }</c> followed by <c>z += w</c>: z and the bytes of w, used in place without changing the
    /// carry. w must not read z, which would hold the 1 already. Null otherwise.
    /// </summary>
    private (VariableSymbol Z, Action<Mnemonic, int> W)? AddsCarryTo(IfStmt test, Stmt? next)
    {
        if (test.Else is not null
            || test.Then.Code is not [AssignStmt { Op: TokenKind.PlusEq, Value.ConstValue: 1, Target: NameExpr { Symbol: { InMemory: true, IsVolatile: false } z } }]
            || next is not AssignStmt { Op: TokenKind.PlusEq, Target: NameExpr { Symbol: { } again }, Value: var w } || again != z
            || ReadsVar(w, z) || ReadsVolatile(w) || ContainsCall(w)) return null;
        if (z.Type.Size == 2) return InPlace16(w, z) is { } word ? (z, word) : null;
        if (Simple1(w) is { } op) return (z, (m, _) => Op(m, op));
        return IndexedOperand(w) is { } element ? (z, element) : null;
    }
}
