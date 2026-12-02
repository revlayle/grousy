using Tern.Compiler.Semantics;
using Tern.Compiler.Syntax;
using static Tern.Cpu.AddressingMode;
using static Tern.Cpu.Mnemonic;

namespace Tern.Compiler.Backend;

/// <summary>16-bit shifts by a constant that go through the carry or work on one byte (V1 fixes 3; spec 11).</summary>
public sealed partial class CodeGen
{
    /// <summary>
    /// A 16-bit <c>v &lt;&lt; 7</c>, or an unsigned <c>v &gt;&gt; 7</c>, that is not a widened byte (which
    /// <see cref="WidenedByte"/> takes): one shift the other way with the bytes moved one place. False otherwise.
    /// </summary>
    private static bool IsShiftBySeven(BinaryExpr b) =>
        b is { Op: TokenKind.Shl or TokenKind.Shr, Right.ConstValue: 7 } && !(b.Op == TokenKind.Shr && b.Type.IsSigned)
        && WidenedByte(b) is null;

    /// <summary>
    /// <c>w = v &lt;&lt; 7</c>: <c>lda v+1 / lsr / lda v / ror / sta w+1 / lda #0 / ror / sta w</c>; <c>w = v &gt;&gt; 7</c>:
    /// <c>lda v / asl / lda v+1 / rol / sta w / lda #0 / rol / sta w+1</c>. Both bytes of v are read before
    /// either store, so w may be v.
    /// </summary>
    private void ShiftBySeven(BinaryExpr b, Loc d)
    {
        Operand lo, hi;
        if (Simple2(b.Left) is { } s) (lo, hi) = s;
        else { Gen16(b.Left, d); (lo, hi) = (d.Lo, d.Hi); }
        bool left = b.Op == TokenKind.Shl;
        Op(Lda, left ? hi : lo);
        Emit(left ? Lsr : Asl, Accumulator);
        Op(Lda, left ? lo : hi);
        Emit(left ? Ror : Rol, Accumulator);
        Op(Sta, left ? d.Hi : d.Lo);
        Op(Lda, Byte(0));
        Emit(left ? Ror : Rol, Accumulator);
        Op(Sta, left ? d.Lo : d.Hi);
    }

    /// <summary>The byte b of <c>(b as u16) &lt;&lt; k</c> (b unsigned, k from 1 to 7), or null.</summary>
    private static Expr? WidenedByte(BinaryExpr b) =>
        b is { Op: TokenKind.Shl, Type.Size: 2, Right.ConstValue: >= 1 and <= 7, Left: CastExpr { Operand.Type: { Size: 1, IsSigned: false } } c }
            ? c.Operand : null;

    /// <summary>
    /// <c>t = (b as u16) &lt;&lt; k</c>: the high byte is known to start at 0 (spec 11). k = 1 or 2:
    /// <c>lda #0 / sta t+1 / lda b / (asl / rol t+1) k times / sta t</c>. k from 3 to 7: each byte from b on its own,
    /// <c>b &gt;&gt; (8 - k)</c> and <c>b &lt;&lt; k</c> (k = 7: <c>lda b / lsr / sta t+1 / lda #0 / ror / sta t</c>).
    /// b is read once where the shape allows it; read twice only when it needs no code and does not read t,
    /// otherwise it is kept in t's low byte between the two.
    /// </summary>
    private void WidenedShift(Expr e, int k, Loc d)
    {
        bool readsDest = ReadsVar(e, d.Var);
        if (k <= 2 && !readsDest)
        {
            Op(Lda, Byte(0)); Op(Sta, d.Hi);
            GenA(e);
            for (int i = 0; i < k; i++) { Emit(Asl, Accumulator); Op(Rol, d.Hi); }
            Op(Sta, d.Lo);
            return;
        }
        if (k <= 2)
        {
            // b reads t: the widened copy, shifted in place.
            Widen16(e, d);
            for (int i = 0; i < k; i++) { Op(Asl, d.Lo); Op(Rol, d.Hi); }
            return;
        }
        if (k == 7)
        {
            GenA(e);
            Emit(Lsr, Accumulator); Op(Sta, d.Hi);
            Op(Lda, Byte(0)); Emit(Ror, Accumulator); Op(Sta, d.Lo);
            return;
        }
        Operand again;
        if (!readsDest && Simple1(e) is { } simple)
        {
            Op(Lda, simple);
            again = simple;
        }
        else
        {
            GenA(e);
            Op(Sta, d.Lo);
            again = d.Lo;
        }
        ShiftA(TokenKind.Shr, 8 - k, signed: false);
        Op(Sta, d.Hi);
        Op(Lda, again);
        ShiftA(TokenKind.Shl, k, signed: false);
        Op(Sta, d.Lo);
    }

    /// <summary>
    /// For <c>((b as u16) &lt;&lt; k) + e</c> (either order) with e an unsigned byte that is not a constant and
    /// does not read d: the shift and e, so the shift goes into d and e is added with the carry into the
    /// high byte (<see cref="AddByte16"/>), with no 16-bit temporary. Null otherwise.
    /// </summary>
    private (BinaryExpr Shift, Expr Small)? WidenedShiftPlusByte(BinaryExpr b, Loc d)
    {
        static Expr? Narrow(Expr e) =>
            e.Type is { Size: 1, IsSigned: false } ? e
            : e is CastExpr { Operand.Type: { Size: 1, IsSigned: false } } c ? c.Operand : null;
        if (b is not { Op: TokenKind.Plus, Type.Size: 2 }) return null;
        foreach (var (q, e) in new[] { (b.Left, b.Right), (b.Right, b.Left) })
            if (q is BinaryExpr shift && WidenedByte(shift) is not null && Narrow(e) is { ConstValue: null } small && !ReadsVar(small, d.Var))
                return (shift, small);
        return null;
    }
}
