using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>
/// 16-bit values worked out a byte at a time where a byte is known (V2 fixes 1, spec 11): a term whose low byte is 0,
/// trees of bitwise operators, and bits moved from one variable to the next.
/// </summary>
internal sealed partial class CodeGen
{
    // ---------- A term whose low byte is 0 ----------

    /// <summary>
    /// A 16-bit term whose low byte is known to be 0: how its high byte gets into A, and, when that needs no
    /// code, the high byte as an operand.
    /// </summary>
    private readonly record struct ZeroLowTerm(Action IntoA, Action<Mnemonic>? Operand);

    /// <summary>
    /// <c>b &lt;&lt; k</c> with k from 8 to 15, <c>x &amp; K</c> with K's low byte 0, or such a constant, as a
    /// <see cref="ZeroLowTerm"/>; null for anything else, and for volatile 16-bit memory, whose two bytes are each read as
    /// written (spec 4).
    /// </summary>
    private ZeroLowTerm? ZeroLow(Expr e)
    {
        if (e.Type.Size != 2) return null;
        if (e.ConstValue is long c)
            return (c & 0xFF) != 0 ? null : new(() => Op(Lda, Byte(c >> 8)), m => Op(m, Byte(c >> 8)));
        if (e is CastExpr { Operand.Type.Size: 2 } cast) return ZeroLow(cast.Operand);
        if (e is BinaryExpr { Op: TokenKind.Shl, Right.ConstValue: >= 8 and <= 15 and long k } shift)
        {
            // The byte that is moved up: a widened byte, or the low byte of a 16-bit value.
            Expr low = shift.Left is CastExpr { Operand.Type.Size: 1 } widened ? widened.Operand
                : shift.Left.Type.Size == 1 ? shift.Left
                : new CastExpr(shift.Left.Pos, shift.Left, new NamedTypeSyntax(shift.Left.Pos, "u8")) { Type = GrousyType.U8 };
            if (shift.Left.Type.Size == 2 && low is CastExpr && ReadsVolatile(shift.Left)) return null;
            Action<Mnemonic>? operand = k != 8 ? null
                : Simple1(low) is { } op ? m => Op(m, op)
                : IndexedOperand(low) is { } element ? m => element(m, 0) : null;
            return new(() => { GenA(low); ShiftA(TokenKind.Shl, k - 8, signed: false); }, operand);
        }
        if (MaskOf(e) is var (x, mask) && (mask & 0xFF) == 0 && !ReadsVolatile(x) && Simple2(x) is { } pair)
        {
            int high = (int)(mask >> 8) & 0xFF;
            return new(() => { Op(Lda, pair.Hi); if (high != 0xFF) Op(And, Byte(high)); }, high == 0xFF ? m => Op(m, pair.Hi) : null);
        }
        return null;
    }

    /// <summary>
    /// <c>a + (b &lt;&lt; k)</c>, also <c>-</c>, <c>|</c> and <c>^</c>, with a term whose low byte is 0 (<see cref="ZeroLow"/>):
    /// a's low byte passes through and only the high bytes are combined, <c>lda a / sta t / lda a+1 / clc / adc b /
    /// sta t+1</c>, with no 16-bit temporary. An a that needs code goes into d first; one whose high byte is known to
    /// be 0 leaves the term's byte alone (<c>(h as u16) &lt;&lt; 8 | l</c> is two byte copies). False if the expression
    /// is not of this form.
    /// </summary>
    private bool ZeroLowTermInto(BinaryExpr b, Loc d)
    {
        if (b.Op is not (TokenKind.Plus or TokenKind.Minus or TokenKind.Pipe or TokenKind.Caret) || b.Type.Size != 2
            || d.Offset != 0 || d.Var.IsVolatile) return false;
        Expr other, termExpr;
        ZeroLowTerm term;
        if (ZeroLow(b.Right) is { } r) (term, termExpr, other) = (r, b.Right, b.Left);
        else if (b.Op != TokenKind.Minus && ZeroLow(b.Left) is { } l) (term, termExpr, other) = (l, b.Left, b.Right);
        else return false;
        // A constant with + or - keeps its own shape (HighByteConstant), and two constants are folded.
        if (other.ConstValue is not null && termExpr.ConstValue is not null) return false;
        if (termExpr.ConstValue is not null && b.Op is TokenKind.Plus or TokenKind.Minus) return false;
        if (ReadsVolatile(other)) return false;

        var m = ArithMnemonic(b.Op);
        bool otherIsD = other is NameExpr { Symbol: { } ov } && ov == d.Var;
        var small = NarrowByte(other);
        var a = InPlace16(other, d.Var);
        // Work out the term before d changes when it reads d or calls a function, which may read d.
        bool termFirst = ReadsVar(termExpr, d.Var) || ContainsCall(termExpr);

        // (h << 8) | l: the two bytes are copies.
        if (small is not null && b.Op != TokenKind.Minus)
        {
            VariableSymbol? t = null;
            if (termFirst)
            {
                t = AcquireTemp(1);
                term.IntoA(); Op(Sta, Var(t));
            }
            GenA(small); Op(Sta, d.Lo);
            if (t is null) term.IntoA();
            else { Op(Lda, Var(t)); Release(t); }
            Op(Sta, d.Hi);
            return true;
        }

        VariableSymbol? temp = null;
        if (a is null)
        {
            if (termFirst)
            {
                temp = AcquireTemp(1);
                term.IntoA(); Op(Sta, Var(temp));
                var held = temp;
                term = new(() => Op(Lda, Var(held)), n => Op(n, Var(held)));
                termFirst = false;
            }
            Gen16(other, d);
            otherIsD = true;
            a = (n, i) => Op(n, i == 0 ? d.Lo : d.Hi);
        }
        void Low() { if (!otherIsD) { a!(Lda, 0); Op(Sta, d.Lo); } }

        if (!termFirst) Low();
        if (term.Operand is { } operand)
        {
            a(Lda, 1); CarryFor(b.Op); operand(m);
        }
        else
        {
            term.IntoA();
            // a - t is a + ~t + 1, so t needs no temporary.
            if (b.Op == TokenKind.Minus) { Op(Eor, Byte(0xFF)); Emit(Sec); a(Adc, 1); }
            else { CarryFor(b.Op); a(m, 1); }
        }
        Op(Sta, d.Hi);
        if (termFirst) Low();
        if (temp is not null) Release(temp);
        return true;
    }
}
