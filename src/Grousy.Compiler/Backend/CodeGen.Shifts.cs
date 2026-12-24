using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>16-bit shifts by a constant: by bytes, through the carry, of a widened byte, and as an operand (spec 11).</summary>
internal sealed partial class CodeGen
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
    /// either store, so w may be v. A volatile v is copied into w first, low byte first (spec 4), and shifted there.
    /// </summary>
    private void ShiftBySeven(BinaryExpr b, Loc d)
    {
        Operand lo, hi;
        if (Simple2(b.Left) is { } s && !ReadsVolatile(b.Left)) (lo, hi) = s;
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
    /// b is read once where the shape allows it; read twice only when it needs no code, is not volatile (spec 4)
    /// and does not read t, otherwise it is kept in t's low byte between the two.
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
        if (!readsDest && !ReadsVolatile(e) && Simple1(e) is { } simple)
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

    /// <summary>
    /// <c>x op (y &gt;&gt; k)</c> (or <c>&lt;&lt;</c>, either side unless op is <c>-</c>) with y and x
    /// needing no code: the shifted low byte stays in A and only its high byte goes to a temporary,
    /// <c>lda y+1 / sta t / lda y / lsr t / ror a ... / clc / adc x / sta d / lda t / adc x+1 / sta d+1</c>.
    /// y may be a widened byte (<c>(b as u16) &lt;&lt; k</c>), whose bytes are made from b on its own. By 7 the bits
    /// come round through the carry; with <c>&amp;</c>, <c>|</c> or <c>^</c> there is no temporary, each byte used while
    /// it is in A (<c>x ^= x &lt;&lt; 7</c>). Not for a signed <c>&gt;&gt;</c>, nor a volatile y, whose bytes these shapes
    /// read out of order or twice (spec 4); a volatile x by <c>&lt;&lt; 7</c> with <c>&amp;</c>, <c>|</c> or <c>^</c> takes the
    /// temporary, so it is read low byte first. False if the expression is not of this form.
    /// </summary>
    private bool ShiftedOperand16(BinaryExpr b, Loc d)
    {
        if (b.Op is not (TokenKind.Plus or TokenKind.Minus or TokenKind.Amp or TokenKind.Pipe or TokenKind.Caret) || d.Offset != 0)
            return false;
        static bool IsShift(Expr e) =>
            e is BinaryExpr { Op: TokenKind.Shl or TokenKind.Shr, Type.Size: 2, Right.ConstValue: not null } s
            && !(s.Op == TokenKind.Shr && s.Type.IsSigned);
        Expr shift, other;
        if (IsShift(b.Right) && b.Op != TokenKind.Minus) (shift, other) = (b.Right, b.Left);
        else if (IsShift(b.Left)) (shift, other) = (b.Left, b.Right);
        else return false;
        var s = (BinaryExpr)shift;
        if (ReadsVolatile(s.Left)) return false;
        // A widened byte is the byte and 0 (V1 fixes 3).
        var pair = Simple2(s.Left) ?? (WidenedByte(s) is { } wb && Simple1(wb) is { } wop ? (wop, Byte(0)) : null);
        if (pair is not { } y || InPlace16(other, d.Var) is not { } x) return false;
        int k = (int)s.Right.ConstValue!.Value;
        bool zeroHigh = y.Hi is Imm { Value: 0 };
        bool left = s.Op == TokenKind.Shl;

        // By 7 the bits come round through the carry (spec 11): << 7 gives the high byte in A and the
        // low byte's bit 7 in the carry, >> 7 the low byte and the high byte's bit 0.
        void SevenIntoA()
        {
            if (left && zeroHigh) { Op(Lda, y.Lo); Emit(Lsr, Accumulator); return; }
            Op(Lda, left ? y.Hi : y.Lo);
            Emit(left ? Lsr : Asl, Accumulator);
            Op(Lda, left ? y.Lo : y.Hi);
            Emit(left ? Ror : Rol, Accumulator);
        }
        // For << this shape uses x high byte first, so a volatile x takes the temporary path below (spec 4).
        if (k == 7 && b.Op is TokenKind.Amp or TokenKind.Pipe or TokenKind.Caret && !(left && ReadsVolatile(other)))
        {
            // No carry between the bytes: each byte is used while it is in A, with no temporary (x ^= x << 7).
            var lm = ArithMnemonic(b.Op);
            SevenIntoA();
            x(lm, left ? 1 : 0); Op(Sta, left ? d.Hi : d.Lo);
            Op(Lda, Byte(0)); Emit(left ? Ror : Rol, Accumulator);
            x(lm, left ? 0 : 1); Op(Sta, left ? d.Lo : d.Hi);
            return true;
        }

        var t = AcquireTemp(1);
        if (k >= 8)
        {
            // A byte moves first: << puts the shifted low byte in t and 0 in A; >> 0 in t and the shifted high byte in A.
            if (s.Op == TokenKind.Shr) { Op(Lda, Byte(0)); Op(Sta, Var(t)); }
            Op(Lda, s.Op == TokenKind.Shl ? y.Lo : y.Hi);
            for (int i = 8; i < k; i++) Emit(s.Op == TokenKind.Shl ? Asl : Lsr, Accumulator);
            if (s.Op == TokenKind.Shl) { Op(Sta, Var(t)); Op(Lda, Byte(0)); }
        }
        else if (k == 7 && left)
        {
            SevenIntoA();
            Op(Sta, Var(t));
            Op(Lda, Byte(0)); Emit(Ror, Accumulator);
        }
        else if (k == 7)
        {
            Op(Lda, Byte(0)); Op(Sta, Var(t));
            SevenIntoA();
            Op(Rol, Var(t));
        }
        else if (left && zeroHigh && k >= 3)
        {
            // A widened byte: each byte made from it on its own.
            Op(Lda, y.Lo); ShiftA(TokenKind.Shr, 8 - k, signed: false); Op(Sta, Var(t));
            Op(Lda, y.Lo); ShiftA(TokenKind.Shl, k, signed: false);
        }
        else
        {
            Op(Lda, y.Hi); Op(Sta, Var(t)); Op(Lda, y.Lo);
            for (int i = 0; i < k; i++)
            {
                if (s.Op == TokenKind.Shl) { Emit(Asl, Accumulator); Op(Rol, Var(t)); }
                else { Op(Lsr, Var(t)); Emit(Ror, Accumulator); }
            }
        }
        var m = ArithMnemonic(b.Op);
        CarryFor(b.Op);
        x(m, 0); Op(Sta, d.Lo);
        Op(Lda, Var(t)); x(m, 1); Op(Sta, d.Hi);
        Release(t);
        return true;
    }

    /// <summary>
    /// The byte of a 16-bit value that a shift by 8 or more keeps, into A. Both bytes of a volatile value are read, the
    /// low one first (spec 4): <c>lda v / lda v+1</c> for the high byte, <c>lda v / bit v+1</c> for the low one.
    /// </summary>
    private void LoadOneByte(Operand lo, Operand hi, bool high)
    {
        bool both = lo is VarOperand { Variable.IsVolatile: true } && hi is VarOperand;
        if (!high || both) Op(Lda, lo);
        if (high) Op(Lda, hi);
        else if (both) Op(Bit, hi);
    }

    /// <summary>The low byte of a 16-bit value into A, with both bytes read.</summary>
    private void LowOfBoth(Expr e)
    {
        if (Simple2(e) is var (lo, hi))
        {
            LoadOneByte(lo, hi, high: false);
            return;
        }
        var t = AcquireTemp(2);
        Gen16(e, new Loc(t));
        Op(Lda, Var(t));
        Release(t);
    }

    /// <summary>
    /// A 16-bit shift by k = 8 to 15 moves a byte first (spec 11): <c>w = v &lt;&lt; 8</c> is
    /// <c>lda v / sta w+1 / lda #0 / sta w</c>, <c>w = v &gt;&gt; 8</c> is <c>lda v+1 / sta w / lda #0 / sta w+1</c>,
    /// with k - 8 more shifts of the moved byte in A before its store. A signed <c>&gt;&gt;</c> shifts with
    /// <c>cmp #$80 / ror</c> and fills the high byte from the sign. A volatile v also has its other byte read (<see cref="LoadOneByte"/>).
    /// </summary>
    private void ShiftByBytes(BinaryExpr b, int k, Loc d)
    {
        Operand lo, hi;
        if (Simple2(b.Left) is { } s) (lo, hi) = s;
        else { Gen16(b.Left, d); (lo, hi) = (d.Lo, d.Hi); }
        if (k == 15 && !(b.Op == TokenKind.Shr && b.Type.IsSigned))
        {
            // The one bit kept comes round through the carry (spec 11): >> 15 is lda v+1 / asl / lda #0 / rol,
            // << 15 is lda v / lsr / lda #0 / ror, into the byte that keeps it; the other byte is 0.
            bool left = b.Op == TokenKind.Shl;
            LoadOneByte(lo, hi, high: !left);
            Emit(left ? Lsr : Asl, Accumulator);
            Op(Lda, Byte(0));
            Emit(left ? Ror : Rol, Accumulator);
            Op(Sta, left ? d.Hi : d.Lo);
            Op(Lda, Byte(0));
            Op(Sta, left ? d.Lo : d.Hi);
            return;
        }
        if (b.Op == TokenKind.Shl)
        {
            LoadOneByte(lo, hi, high: false);
            for (int i = 8; i < k; i++) Emit(Asl, Accumulator);
            Op(Sta, d.Hi);
            Op(Lda, Byte(0)); Op(Sta, d.Lo);
            return;
        }
        LoadOneByte(lo, hi, high: true);
        for (int i = 8; i < k; i++)
        {
            if (b.Type.IsSigned) { Op(Cmp, Byte(0x80)); Emit(Ror, Accumulator); }
            else Emit(Lsr, Accumulator);
        }
        Op(Sta, d.Lo);
        if (b.Type.IsSigned)
        {
            var positive = NewLabel("sx");
            Op(Ora, Byte(0x7F));
            Branch(Bmi, positive);
            Op(Lda, Byte(0));
            Place(positive);
        }
        else
            Op(Lda, Byte(0));
        Op(Sta, d.Hi);
    }
}
