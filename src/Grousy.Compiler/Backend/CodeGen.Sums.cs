using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>A 16-bit sum with a term whose high byte is known to be 0: the term's byte added with the carry into the high byte (spec 11).</summary>
internal sealed partial class CodeGen
{
    /// <summary>The unsigned byte of a widened term (a <c>u8</c>, or a <c>u8</c> cast to 16 bits), or null.</summary>
    private static Expr? NarrowByte(Expr e) =>
        e.Type is { Size: 1, IsSigned: false } ? e
        : e is CastExpr { Type.IsSigned: false, Operand.Type: { Size: 1, IsSigned: false } } c ? c.Operand : null;

    /// <summary>
    /// True for a 16-bit term whose high byte is known to be 0 and that is not a constant: a widened
    /// unsigned byte, or an unsigned <c>v &gt;&gt; k</c> (k from 8 to 15) of a v that needs no code.
    /// </summary>
    private bool IsZeroHigh(Expr e) =>
        e.ConstValue is null
        && (NarrowByte(e) is not null
            || e is BinaryExpr { Op: TokenKind.Shr, Type: { Size: 2, IsSigned: false }, Right.ConstValue: >= 8 and <= 15 } s && Simple2(s.Left) is not null);

    /// <summary>
    /// The low byte of a zero-high term (<see cref="IsZeroHigh"/>) into A. True if the carry is clear after it
    /// (<c>v &gt;&gt; 15</c>: <c>lda v+1 / asl / lda #0 / rol</c>, whose <c>rol</c> takes bit 7 of 0).
    /// </summary>
    private bool ZeroHighIntoA(Expr e)
    {
        if (NarrowByte(e) is { } small)
        {
            GenA(small);
            return CarryClearAfter(small);
        }
        var s = (BinaryExpr)e;
        int k = (int)s.Right.ConstValue!.Value;
        var (lo, hi) = Simple2(s.Left)!.Value;
        LoadOneByte(lo, hi, high: true);
        if (k == 15)
        {
            Emit(Asl, Accumulator); Op(Lda, Byte(0)); Emit(Rol, Accumulator);
            return true;
        }
        for (int i = 8; i < k; i++) Emit(Lsr, Accumulator);
        return false;
    }

    /// <summary>A zero-high term used in place as an instruction's operand (<c>adc b</c>, <c>sbc (p),y</c>), or null.</summary>
    private Action<Mnemonic>? ZeroHighOperand(Expr e)
    {
        if (NarrowByte(e) is not { } small) return null;
        if (Simple1(small) is { } op) return m => Op(m, op);
        return IndexedOperand(small) is { } element ? m => element(m, 0) : null;
    }

    /// <summary>
    /// <c>a + e</c>, <c>e + a</c> or <c>a - e</c> (16-bit) with e a term whose high byte is known to be 0
    /// (<see cref="IsZeroHigh"/>), also within a longer sum (spec 11, V1 fixes 4): e's byte goes into the add
    /// from where it is, with no 16-bit temporary. With a in place, <c>e in A / clc / adc a / sta d / lda a+1 /
    /// adc #0 / sta d+1</c>; otherwise a goes into d first and e is added to it, <c>lda (p),y / clc / adc d /
    /// sta d / bcc + / inc d+1</c>. A term that needs code and must be read before a goes into d (it reads d, or
    /// it is subtracted) goes through one byte temporary. False if the expression is not of this form.
    /// </summary>
    private bool ByteTermSum(BinaryExpr b, Loc d)
    {
        if (b.Op is not (TokenKind.Plus or TokenKind.Minus) || b.Type.Size != 2 || d.Offset != 0) return false;
        Expr term, other;
        if (IsZeroHigh(b.Right)) (term, other) = (b.Right, b.Left);
        else if (b.Op == TokenKind.Plus && IsZeroHigh(b.Left)) (term, other) = (b.Left, b.Right);
        else return false;
        if (other.ConstValue is not null) return false;
        bool plus = b.Op == TokenKind.Plus;

        if (InPlace16(other, d.Var) is { } a)
        {
            // Each operand is read before the low byte's store, so both may read d.
            if (plus)
            {
                if (!ZeroHighIntoA(term)) Emit(Clc);
                a(Adc, 0);
            }
            else
            {
                var sub = ZeroHighOperand(term);
                VariableSymbol? t = null;
                if (sub is null)
                {
                    t = AcquireTemp(1);
                    ZeroHighIntoA(term);
                    Op(Sta, Var(t));
                    sub = m => Op(m, Var(t));
                }
                a(Lda, 0); Emit(Sec); sub(Sbc);
                if (t is not null) Release(t);
            }
            Op(Sta, d.Lo);
            if (other is NameExpr { Symbol: { } ov } && ov == d.Var && !d.Var.IsVolatile) CarryIntoHigh(plus, d);
            else { a(Lda, 1); Op(plus ? Adc : Sbc, Byte(0)); Op(Sta, d.Hi); }
            return true;
        }

        // a needs code: into d first, then the term added to d. A term read after that must not read d,
        // and a subtracted one must be an operand.
        var operand = ZeroHighOperand(term);
        bool after = !ReadsVar(term, d.Var) && (plus || operand is not null);
        VariableSymbol? temp = null;
        if (!after)
        {
            temp = AcquireTemp(1);
            ZeroHighIntoA(term);
            Op(Sta, Var(temp));
            operand = m => Op(m, Var(temp));
        }
        Gen16(other, d);
        if (plus)
        {
            bool clear = after ? ZeroHighIntoA(term) : false;
            if (!after) operand!(Lda);
            if (!clear) Emit(Clc);
            Op(Adc, d.Lo);
        }
        else
        {
            Op(Lda, d.Lo); Emit(Sec); operand!(Sbc);
        }
        Op(Sta, d.Lo);
        CarryIntoHigh(plus, d);
        if (temp is not null) Release(temp);
        return true;
    }

    /// <summary>The carry of a byte add (or the borrow of a subtract) into d's high byte: <c>bcc + / inc d+1</c> (<c>bcs + / dec d+1</c>); <c>lda d+1 / adc #0 / sta d+1</c> for a volatile d, whose bytes are both written (spec 4).</summary>
    private void CarryIntoHigh(bool plus, Loc d)
    {
        if (d.Var.IsVolatile)
        {
            Op(Lda, d.Hi); Op(plus ? Adc : Sbc, Byte(0)); Op(Sta, d.Hi);
            return;
        }
        var done = NewLabel("c");
        Branch(plus ? Bcc : Bcs, done);
        Op(plus ? Inc : Dec, d.Hi);
        Place(done);
    }

    /// <summary>
    /// <c>(a &lt;&lt; 1) | (b &gt;&gt; 1) | (c &lt;&lt; 2)</c> and other sums (<c>|</c>, <c>&amp;</c>, <c>^</c>, <c>+</c>) with three or more parts that each need A
    /// (spec 11, V2 fixes 4): each part is joined to the result as soon as it is worked out, so there is one temporary. The parts that need A run
    /// in the order written. False for any other expression, and where a part that is an operand would be read out of its order (spec 5).
    /// Also for an add that may be decimal: with a digit above 9 its value depends on how the parts are grouped.
    /// </summary>
    private bool JoinParts(BinaryExpr b, bool one)
    {
        if (b.Op is not (TokenKind.Plus or TokenKind.Pipe or TokenKind.Amp or TokenKind.Caret) || b.Type.Size != 1) return false;
        if (b.Op == TokenKind.Plus && _ctx.Function.MayBeDecimal) return false;
        var parts = new List<Expr>();
        Split(b);
        var operands = parts.Where(p => Simple1(p) is not null || IndexedOperand(p) is not null).ToList();
        var needA = parts.Except(operands).ToList();
        if (needA.Count < 3 || operands.Any(HasEffect) && parts.Count(HasEffect) > 1) return false;

        var m = ArithMnemonic(b.Op);
        GenA(needA[0]);
        for (int i = 0; i < operands.Count; i++)
        {
            Carry(i == 0 ? needA[0] : null);
            if (Simple1(operands[i]) is { } simple) Op(m, simple);
            else IndexedOperand(operands[i])!(m, 0);
        }
        var temp = AcquireTemp(1);
        foreach (var p in needA.Skip(1))
        {
            Op(Sta, Var(temp));
            GenA(p);
            Carry(p);
            Op(m, Var(temp));
        }
        Release(temp);
        return true;

        void Split(Expr e)
        {
            if (e is BinaryExpr x && x.Op == b.Op && x.Type.Size == 1 && x.ConstValue is null && MovedBits(x) is null) { Split(x.Left); Split(x.Right); }
            else parts.Add(e);
        }

        // For an add: the carry it starts with, after the code for last. The 1 goes in with the first.
        void Carry(Expr? last)
        {
            if (one) Emit(Sec);
            else if (last is null) CarryFor(b.Op);
            else CarryFor(b.Op, last);
            one = false;
        }
    }
}
