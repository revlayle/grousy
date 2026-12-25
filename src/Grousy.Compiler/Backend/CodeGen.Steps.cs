using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>The shorter forms of <c>x += v</c> and <c>x -= v</c>: steps of memory and registers in place, and a signed byte added to a word (spec 11).</summary>
internal sealed partial class CodeGen
{
    /// <summary>x += 1 / x -= 1 on a variable held in a register for a loop: inx / dex / iny / dey; x += 2 / x -= 2 twice (spec 11). False when it does not apply.</summary>
    private bool StepHeldRegister(AssignStmt a)
    {
        var target = a.Target;
        if (!(a.Op is TokenKind.PlusEq or TokenKind.MinusEq && a.Value.ConstValue is 1 or 2
            && target is NameExpr { Symbol.Register: Register.X or Register.Y } held))
            return false;
        bool x = held.Symbol!.Register == Register.X;
        for (long k = 0; k < a.Value.ConstValue; k++) Emit(a.Op == TokenKind.PlusEq ? (x ? Inx : Iny) : (x ? Dex : Dey));
        return true;
    }

    /// <summary>
    /// x += 1 / x -= 1 on memory at an address known at compile time: inc / dec. x is a variable, an element with a constant
    /// index, a field, or a half of a 16-bit one of these. False when it does not apply.
    /// </summary>
    private bool StepMemory(AssignStmt a)
    {
        var target = a.Target;
        bool byOne = a.Value.ConstValue == 1 && a.Op is TokenKind.PlusEq or TokenKind.MinusEq;
        if (!byOne) return false;
        if (target.Type.Size == 1)
        {
            if (Simple1(target) is not VarOperand place) return false;
            Op(a.Op == TokenKind.PlusEq ? Inc : Dec, place);
            return true;
        }
        if (Simple2(target) is not (VarOperand lo, VarOperand hi)) return false;
        if (lo.Variable.IsVolatile)
        {
            // inc / bne / inc would write the high byte only on a carry, and lda / bne / dec / dec would read
            // the low byte twice: every byte is read and written once (spec 4), so the add or subtraction instead.
            Assign(target, new BinaryExpr(a.Pos, a.Op == TokenKind.PlusEq ? TokenKind.Plus : TokenKind.Minus, target, a.Value) { Type = target.Type });
        }
        else if (a.Op == TokenKind.PlusEq)
        {
            var done = NewLabel("inc");
            Op(Inc, lo);
            Branch(Bne, done);
            Op(Inc, hi);
            Place(done);
        }
        else
        {
            var done = NewLabel("dec");
            Op(Lda, lo);
            Branch(Bne, done);
            Op(Dec, hi);
            Place(done);
            Op(Dec, lo);
        }
        return true;
    }

    /// <summary>x += 2 / x -= 2 on a byte in memory: two inc / dec, shorter than the add at the same cycles (spec 11). Not on a volatile byte, where the value in between would be written to the hardware. False when it does not apply.</summary>
    private bool StepByteTwice(AssignStmt a)
    {
        var target = a.Target;
        if (!(a.Op is TokenKind.PlusEq or TokenKind.MinusEq && a.Value.ConstValue == 2
            && target is NameExpr { Symbol: { InMemory: true, Type.Size: 1, IsVolatile: false } v2 }))
            return false;
        Op(a.Op == TokenKind.PlusEq ? Inc : Dec, Var(v2));
        Op(a.Op == TokenKind.PlusEq ? Inc : Dec, Var(v2));
        return true;
    }

    /// <summary>
    /// w += 256 / w -= 256 on a 16-bit variable, field or element: inc or dec of its high byte (<c>ldx i / dec hi,x</c>); another
    /// multiple of 256, or an element with its index in Y, adds to the high byte only. Not on a volatile place, whose low byte
    /// is read and written too (spec 4). False when it does not apply.
    /// </summary>
    private bool StepHighByte(AssignStmt a)
    {
        var target = a.Target;
        if (!(a.Op is TokenKind.PlusEq or TokenKind.MinusEq && target.Type.Size == 2
            && a.Value.ConstValue is long whole && (whole & 0xFF) == 0 && whole is > 0 and <= 0xFF00))
            return false;
        bool plus = a.Op == TokenKind.PlusEq, inPlace = whole == 256;
        Action<Mnemonic> high;
        if (Simple2(target) is (VarOperand { Variable.IsVolatile: false }, VarOperand hi)) high = m => Op(m, hi);
        else if (target is IndexExpr { Index.ConstValue: null } ix && !IsPointerIndex(ix) && ArrayOf(ix) is { IsVolatile: false } arr)
        {
            var (index, shift) = FoldIndexOffset(ix.Index, arr);
            var reg = LoadIndex(index);
            inPlace &= reg == Register.X;
            high = m => Emit(m, reg == Register.X ? AbsoluteX : AbsoluteY, Indexed(arr, HighTable(arr), shift, index));
        }
        else return false;
        if (inPlace) high(plus ? Inc : Dec);
        else
        {
            high(Lda);
            CarryFor(plus ? TokenKind.Plus : TokenKind.Minus);
            Op(plus ? Adc : Sbc, Byte(whole >> 8));
            high(Sta);
        }
        return true;
    }

    /// <summary>
    /// w += 128 / w -= 128 on a 16-bit place at an address known at compile time (spec 11, V2 fixes 3): the add turns bit 7 of the low
    /// byte over, and carries exactly when it was set, <c>lda w / eor #$80 / sta w / bmi + / inc w+1</c>. Not on a volatile one, whose
    /// bytes are both read and written (spec 4). False when it does not apply.
    /// </summary>
    private bool StepByHalfPage(AssignStmt a)
    {
        if (!(a.Op is TokenKind.PlusEq or TokenKind.MinusEq && a.Value.ConstValue == 128 && a.Target.Type.Size == 2)
            || Simple2(a.Target) is not (VarOperand { Variable.IsVolatile: false } lo, VarOperand hi)) return false;
        bool plus = a.Op == TokenKind.PlusEq;
        var done = NewLabel(plus ? "inc" : "dec");
        Op(Lda, lo); Op(Eor, Byte(0x80)); Op(Sta, lo);
        Branch(plus ? Bmi : Bpl, done);
        Op(plus ? Inc : Dec, hi);
        Place(done);
        return true;
    }

    /// <summary>
    /// a[i] += 1 / a[i] -= 1 with the index in X: inc a,x / dec a,x (there is no inc a,y). Also on one byte of a 16-bit element that
    /// is not volatile, t[i].hi -= 1. False when it does not apply.
    /// </summary>
    private bool StepElementInX(AssignStmt a)
    {
        if (!(a.Value.ConstValue == 1 && a.Op is TokenKind.PlusEq or TokenKind.MinusEq)) return false;
        int table = 0;
        if (a.Target is MemberExpr { Target: IndexExpr { Type.Size: 2 } word } m && !IsPointerIndex(word) && !ArrayOf(word).IsVolatile)
            table = m.Member == "hi" ? HighTable(ArrayOf(word)) : 0;
        else if (a.Target is IndexExpr { Type.Size: 1 } element && !IsPointerIndex(element)) word = element;
        else return false;
        if (word.Index.ConstValue is not null) return false;
        var arr = ArrayOf(word);
        var (index, shift) = FoldIndexOffset(word.Index, arr);
        if (!IndexesInX(index)) return false;
        LoadIndexInX(index);
        Emit(a.Op == TokenKind.PlusEq ? Inc : Dec, AbsoluteX, Indexed(arr, table, shift, index));
        return true;
    }

    /// <summary>True if <paramref name="index"/> loads into X without changing A (<see cref="LoadIndex"/>).</summary>
    private bool IndexesInX(Expr index) =>
        IndexIsCheap(index) && (index is NameExpr { Symbol.Register: { } held } ? held == Register.X
            : !_reserved.Contains(Register.X) && ChosenRegister(index) != Register.Y);

    private void LoadIndexInX(Expr index)
    {
        // Not inside the check's arguments, which a release build leaves out with it.
        var reg = LoadIndex(index);
        CheckRegister(reg, Register.X, "the index of inc a,x loads into X");
    }

    /// <summary>The signed byte of a value widened to 16 bits (<c>v as i16</c>, also <c>as u16</c>), or null. Not a constant.</summary>
    private static Expr? SignedByte(Expr e) =>
        e is CastExpr { Type.Size: 2 } cast ? SignedByte(cast.Operand) : e is { Type: { Size: 1, IsSigned: true }, ConstValue: null } ? e : null;

    /// <summary>The signed byte that <paramref name="e"/> adds to a place (<paramref name="isPlace"/>), <c>w + v</c> or <c>v + w</c>, or null.</summary>
    private static Expr? SignedAddend(Expr e, Func<Expr, bool> isPlace) =>
        e is not BinaryExpr { Op: TokenKind.Plus } b ? null
        : isPlace(b.Left) ? SignedByte(b.Right)
        : isPlace(b.Right) ? SignedByte(b.Left) : null;

    /// <summary>
    /// <c>w += v as i16</c> with v, an i8, in A and its sign in N (spec 11, Game fixes 1): the high byte loses 1 when v is negative and
    /// takes the carry, <c>bpl + / dec w+1 / + clc / adc w / sta w / bcc + / inc w+1</c>.
    /// </summary>
    private void AddSignedByte(Action<Mnemonic, int> place)
    {
        Label positive = NewLabel("sx"), done = NewLabel("c");
        Branch(Bpl, positive);
        place(Dec, 1);
        Place(positive);
        Emit(Clc); place(Adc, 0); place(Sta, 0);
        Branch(Bcc, done);
        place(Inc, 1);
        Place(done);
    }

    /// <summary>
    /// <c>t[i] += v as i16</c> with the index in X (<see cref="AddSignedByte"/>). Not for a volatile element, nor a v that calls a function.
    /// False, with no code, when it does not apply.
    /// </summary>
    private bool AddSignedByteToElement(IndexExpr ix, Expr value)
    {
        if (SignedAddend(value, e => SamePlace(WithoutCasts(e), ix)) is not { } v || ContainsCall(v)) return false;
        var arr = ArrayOf(ix);
        if (arr.IsVolatile || ReadsVolatile(ix.Index)) return false;
        void Element(Mnemonic m, int b, Expr index, int shift) => Emit(m, AbsoluteX, Indexed(arr, b == 0 ? 0 : HighTable(arr), shift, index));

        if (ix.Index.ConstValue is long at)
        {
            SignedIntoA(v);
            AddSignedByte((m, b) => Op(m, Var(arr, (b == 0 ? 0 : HighTable(arr)) + (int)at)));
            return true;
        }
        var (index, shift) = FoldIndexOffset(ix.Index, arr);
        if (!IndexesInX(index)) return false;
        // v from memory, itself with an index in Y: after the index, so that its load sets N.
        bool sameIndex = v is IndexExpr vx && !IsPointerIndex(vx) && SamePlace(vx.Index, ix.Index);
        bool inPlace = Simple1(v) is not null || sameIndex || IndexedOperand(v) is not null && !_reserved.Contains(Register.Y) && HandlerMayTakeY;
        if (inPlace)
        {
            LoadIndexInX(index);
            bool reserved = !sameIndex && _reserved.Add(Register.X);
            SignedIntoA(v);
            if (reserved) _reserved.Remove(Register.X);
        }
        else
        {
            GenA(v);
            LoadIndexInX(index);
            if (!FlagsMatchA()) Op(Cmp, Byte(0));
        }
        AddSignedByte((m, b) => Element(m, b, index, shift));
        return true;
    }

    /// <summary>A signed byte into A, with its sign in N.</summary>
    private void SignedIntoA(Expr v)
    {
        GenA(v);
        if (!FlagsMatchA()) Op(Cmp, Byte(0));
    }

    /// <summary>
    /// Shifts of a memory byte: shift in place. A volatile byte only by one, so no value in between is written.
    /// Not by 6 or 7, which go through A and the carry (spec 11). False when it does not apply.
    /// </summary>
    private bool ShiftInPlace(AssignStmt a)
    {
        var target = a.Target;
        if (!(a.Op is TokenKind.ShlEq or TokenKind.ShrEq && target is NameExpr { Symbol: { InMemory: true } sv }
            && sv.Type.Size == 1 && !(a.Op == TokenKind.ShrEq && sv.Type.IsSigned) && !(sv.IsVolatile && a.Value.ConstValue != 1)
            && a.Value.ConstValue is not (6 or 7)))
            return false;
        for (int i = 0; i < a.Value.ConstValue; i++) Op(a.Op == TokenKind.ShlEq ? Asl : Lsr, Var(sv));
        return true;
    }
}
