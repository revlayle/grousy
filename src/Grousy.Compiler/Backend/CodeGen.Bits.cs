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
    /// <see cref="ZeroLowTerm"/>; null for anything else. Both bytes of volatile 16-bit memory are read (spec 4): a shift reads
    /// the other one too (<see cref="LowOfBoth"/>), and a mask of it is null.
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
            // Memory reached through a pointer is volatile too.
            if (shift.Left.Type.Size == 2 && low is CastExpr && (ReadsVolatile(shift.Left) || shift.Left.Descendants().Any(n => n is IndexExpr ix && IsPointerIndex(ix))))
                return new(() => { LowOfBoth(shift.Left); ShiftA(TokenKind.Shl, k - 8, signed: false); }, null);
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
            // a - t is a + ~t + 1, so t needs no temporary; not in decimal mode.
            if (b.Op == TokenKind.Minus && _ctx.Function.MayBeDecimal)
            {
                var t = AcquireTemp(1);
                Op(Sta, Var(t));
                a(Lda, 1); Emit(Sec); Op(Sbc, Var(t));
                Release(t);
            }
            else if (b.Op == TokenKind.Minus) { Op(Eor, Byte(0xFF)); Emit(Sec); a(Adc, 1); }
            else { CarryFor(b.Op); a(m, 1); }
        }
        Op(Sta, d.Hi);
        if (termFirst) Low();
        if (temp is not null) Release(temp);
        return true;
    }

    // ---------- Bits moved from one variable to the next ----------

    /// <summary>
    /// The operands of <c>a &lt;&lt; k | b &gt;&gt; (n - k)</c> (either order), with n the bits of the type: a, b and k. Null
    /// for anything else, and for volatile operands, which these shapes read in another order (spec 4). Also <c>a &lt;&lt; k | b &gt;&gt; (8 - k)</c>
    /// with a 16-bit a and an 8-bit b (V2 fixes 2).
    /// </summary>
    private static (Expr A, Expr B, int K)? MovedBits(BinaryExpr e)
    {
        if (e.Op != TokenKind.Pipe || e.Type.IsSigned || ReadsVolatile(e)) return null;
        int bits = 8 * e.Type.Size;
        foreach (var (x, y) in new[] { (e.Left, e.Right), (e.Right, e.Left) })
        {
            if (x is not BinaryExpr { Op: TokenKind.Shl, Right.ConstValue: long k and > 0 } up || up.Type.Size != e.Type.Size) continue;
            if (y is BinaryExpr { Op: TokenKind.Shr, Right.ConstValue: long j and > 0, Type.IsSigned: false } down && k + j == bits && down.Type.Size == e.Type.Size)
                return (up.Left, down.Left, (int)k);
            if (bits == 16 && NarrowByte(y) is BinaryExpr { Op: TokenKind.Shr, Right.ConstValue: long i and > 0 } small && k + i == 8)
                return (up.Left, small.Left, (int)k);
        }
        return null;
    }

    /// <summary>
    /// 16 bits taken out of the 32 of a:b (<see cref="MovedBits"/>, spec 11): the two bytes nearest to the result go into d and
    /// are shifted there, with the bits that enter from the third byte in A through the carry; <c>lo = lo &gt;&gt; 1 | hi
    /// &lt;&lt; 15</c> is <c>lda hi / lsr / ror lo+1 / ror lo</c>. The way with fewer cycles is taken, up from the lower bytes or
    /// down from the higher ones. False if the expression is not of this form or an operand needs code.
    /// </summary>
    private bool MovedBits16(BinaryExpr e, Loc d)
    {
        if (d.Offset != 0 || d.Var.IsVolatile || MovedBits(e) is not var (a, b, k) || Simple2(a) is not { } high) return false;
        // A byte is the high byte of a word whose low byte is 0.
        if ((b.Type.Size == 2 ? Simple2(b) : Simple1(b) is { } only ? (Byte(0), only) : null) is not { } low) return false;
        // A word at a fixed address that shares one byte with d changes when that byte of d is stored.
        if (e.Descendants().Any(n => n is NameExpr { Symbol: { } s } && s != d.Var && Overlap(s, d.Var))) return false;
        Operand[] bytes = [low.Lo, low.Hi, high.Lo, high.Hi];
        int down = 16 - k, at = down / 8, r = down % 8;
        var dummy = new VariableSymbol("", e.Pos, GrousyType.U8, VariableKind.Temp, null);
        var best = Code(at, r, up: false, () => dummy);
        bool up = false;
        if (r != 0 && Cycles(Code(at + 1, 8 - r, up: true, () => dummy)) < Cycles(best)) up = true;

        var temps = new List<VariableSymbol>();
        foreach (var i in up ? Code(at + 1, 8 - r, true, NewTemp) : Code(at, r, false, NewTemp)) _out.Add(i);
        foreach (var t in temps) Release(t);
        return true;

        VariableSymbol NewTemp()
        {
            temps.Add(AcquireTemp(1));
            return temps[^1];
        }

        static int Cycles(List<Instr> code) => code.Sum(i => i.Mode is Implied or Accumulator or Immediate ? 2 : i.Mnemonic is Lda or Sta ? 3 : 5);

        // The bytes from on and one more, shifted by n: up (<<) with the byte below entering, or down (>>) with the one above.
        List<Instr> Code(int from, int n, bool up, Func<VariableSymbol> temp)
        {
            var code = new List<Instr>();
            void Load(Operand o) => code.Add(new(Lda, o is VarOperand ? Absolute : Immediate, o));
            void Store(Operand o) => code.Add(new(Sta, Absolute, o));
            void Turn(Operand? o) => code.Add(o is null ? new(up ? Rol : Ror, Accumulator) : new(up ? Rol : Ror, Absolute, o));
            void Out() => code.Add(new(up ? Asl : Lsr, Accumulator));
            Operand lo = bytes[from], hi = bytes[from + 1];
            Operand enters = n == 0 ? lo : bytes[up ? from - 1 : from + 2];
            bool inPlace = lo == d.Lo && hi == d.Hi;
            // The byte the carry comes into first, and the other.
            var (first, firstTo, second, secondTo) = up ? (lo, (Operand)d.Lo, hi, (Operand)d.Hi) : (hi, d.Hi, lo, d.Lo);
            if (!inPlace && n <= 1)
            {
                if (n == 1) { Load(enters); Out(); }
                Load(first); if (n == 1) Turn(null);
                // The second byte is still to be read from where the first one goes.
                Operand? held = second == firstTo ? Var(temp()) : null;
                Store(held ?? firstTo);
                Load(second); if (n == 1) Turn(null);
                Store(secondTo);
                if (held is not null) { Load(held); Store(firstTo); }
                return code;
            }
            if (!inPlace)
            {
                if (enters == firstTo && first != firstTo || enters == secondTo && second != secondTo)
                {
                    var kept = Var(temp());
                    Load(enters); Store(kept);
                    enters = kept;
                }
                if (second == firstTo)
                {
                    var held = Var(temp());
                    Load(second); Store(held);
                    second = held;
                }
                if (first != firstTo) { Load(first); Store(firstTo); }
                if (second != secondTo) { Load(second); Store(secondTo); }
            }
            Load(enters);
            for (int i = 0; i < n; i++) { Out(); Turn(firstTo); Turn(secondTo); }
            return code;
        }
    }

    /// <summary>
    /// 8 bits taken out of the 16 of a:b (<see cref="MovedBits"/>), into A: by 1, <c>lda b / asl / lda a / rol</c> (the load
    /// keeps the carry), by 2 with one byte in a temporary. The same for the other way, by 7 and 6. False for the other
    /// counts, where the shifts and the <c>ora</c> are as fast, and for operands that need code.
    /// </summary>
    private bool MovedBitsIntoA(BinaryExpr e)
    {
        if (e.Type.Size != 1 || MovedBits(e) is not var (a, b, k)) return false;
        bool up = k <= 4;
        int n = up ? k : 8 - k;
        if (n > 2) return false;
        // What stays, and where its new bits come from.
        var (stays, enters) = up ? (a, b) : (b, a);
        if (InPlace(stays) is not { } load || InPlace(enters) is not { } from) return false;
        from(Lda);
        if (n == 1)
        {
            Emit(up ? Asl : Lsr, Accumulator);
            load(Lda);
            Emit(up ? Rol : Ror, Accumulator);
            return true;
        }
        var t = AcquireTemp(1);
        Op(Sta, Var(t));
        load(Lda);
        for (int i = 0; i < n; i++) { Op(up ? Asl : Lsr, Var(t)); Emit(up ? Rol : Ror, Accumulator); }
        Release(t);
        return true;

        Action<Mnemonic>? InPlace(Expr x) =>
            Simple1(x) is { } op ? m => Op(m, op) : IndexedOperand(x) is { } element ? m => element(m, 0) : null;
    }

    /// <summary>
    /// <c>x = x &lt;&lt; k | y &gt;&gt; (8 - k)</c> with x a byte in memory: <c>lda y</c> / k times <c>asl</c> / <c>rol x</c>, or with y as
    /// the target, <c>lda x</c> / k times <c>asl y</c> / <c>rol</c>, then <c>sta y</c>; the mirror with <c>lsr</c> and <c>ror</c>. Only for the
    /// counts where that is neither longer nor slower than the shifts and the <c>ora</c>. False otherwise.
    /// </summary>
    private bool MovedBitsInPlace(Expr target, Expr value)
    {
        if (value is not BinaryExpr { Type.Size: 1 } e || MovedBits(e) is not var (a, b, k)
            || Simple1(target) is not VarOperand { Variable: { IsVolatile: false } v } place
            || Simple1(a) is not { } high || Simple1(b) is not { } low) return false;
        bool up = k <= 4;
        int n = up ? k : 8 - k;
        // By 4 both ways take up to 4 turns; the target may be what stays in either.
        if (k == 4 && high != place && low == place) up = false;
        var (stays, enters) = up ? (high, low) : (low, high);
        // Outside zero page a rol takes a cycle more than the load and store it saves.
        bool absolute = v.FixedAddress > 0xFF || v.Type.Size > 2;
        if (stays == place && (n <= 3 || !absolute))
        {
            Op(Lda, enters);
            for (int i = 0; i < n; i++) { Emit(up ? Asl : Lsr, Accumulator); Op(up ? Rol : Ror, place); }
            return true;
        }
        if (enters == place && n <= 3)
        {
            Op(Lda, stays);
            for (int i = 0; i < n; i++) { Op(up ? Asl : Lsr, place); Emit(up ? Rol : Ror, Accumulator); }
            Op(Sta, place);
            return true;
        }
        return false;
    }

    // ---------- Trees of bitwise operators ----------

    /// <summary>One byte of a tree of 16-bit bitwise operators, with its constants folded.</summary>
    private abstract record ByteTree
    {
        public sealed record Known(int Value) : ByteTree;
        /// <param name="Use">The byte as an instruction's operand, which keeps A.</param>
        /// <param name="IsPlace">It is the byte the result goes to.</param>
        public sealed record Leaf(Action<Mnemonic> Use, bool IsPlace) : ByteTree;
        public sealed record Not(ByteTree Of) : ByteTree;
        public sealed record Pair(TokenKind Op, ByteTree Left, ByteTree Right) : ByteTree;
    }

    /// <summary>
    /// A tree of two or more <c>&amp;</c>, <c>|</c>, <c>^</c> and <c>~</c> on 16-bit values used in place (spec 11): one byte at a time,
    /// each kept in A from start to end, <c>lda a / eor b / and c / eor b / sta d</c>, then the high bytes. A byte of a
    /// constant that decides the result needs no instructions. Not when a term is volatile, calls a function, or reads
    /// a byte of d after it was stored. False if the expression is not of this form.
    /// </summary>
    private bool BitwiseByBytes(Expr e, Loc d)
    {
        if (d.Offset != 0 || d.Var.IsVolatile || ReadsVolatile(e) || ContainsCall(e)) return false;
        int operators = 0;
        if (Build(e, 0) is not { } low || (operators < 2 && e is not UnaryExpr) || Build(e, 1) is not { } high) return false;
        foreach (var (tree, to) in new[] { (low, d.Lo), (high, d.Hi) })
        {
            if (tree is ByteTree.Leaf { IsPlace: true }) continue;
            TreeIntoA(tree);
            Op(Sta, to);
        }
        return true;

        ByteTree? Build(Expr x, int b)
        {
            if (x.ConstValue is long c) return new ByteTree.Known(ByteOf(c, b));
            if (x.Type.Size == 2 || !x.Type.IsSigned && x.Type.Size == 1)
            {
                if (Simple2(x) is { } pair && (b == 0 ? pair.Lo : pair.Hi) is Imm known) return new ByteTree.Known(known.Value);
                if (InPlace16(x, d.Var) is { } use) return new ByteTree.Leaf(m => use(m, b), x is NameExpr { Symbol: { } s } && s == d.Var);
            }
            switch (x)
            {
                case CastExpr { Type.Size: 2, Operand.Type.Size: 2 } cast:
                    return Build(cast.Operand, b);
                case UnaryExpr { Op: TokenKind.Tilde, Type.Size: 2 } u:
                    operators++;
                    return Build(u.Operand, b) switch { null => null, ByteTree.Known k => new ByteTree.Known(k.Value ^ 0xFF), ByteTree.Not n => n.Of, var t => new ByteTree.Not(t) };
                // A byte moved up or down is 0 and the other byte.
                case BinaryExpr { Op: TokenKind.Shl, Right.ConstValue: 8 } up when !ReadsVar(up.Left, d.Var) && Simple2(up.Left) is { } from:
                    return b == 0 ? new ByteTree.Known(0) : new ByteTree.Leaf(m => Op(m, from.Lo), false);
                case BinaryExpr { Op: TokenKind.Shr, Right.ConstValue: 8, Type.IsSigned: false } down when !ReadsVar(down.Left, d.Var) && Simple2(down.Left) is { } from:
                    return b == 1 ? new ByteTree.Known(0) : new ByteTree.Leaf(m => Op(m, from.Hi), false);
                case BinaryExpr { Op: TokenKind.Amp or TokenKind.Pipe or TokenKind.Caret, Type.Size: 2 } n:
                    operators++;
                    return Build(n.Left, b) is { } l && Build(n.Right, b) is { } r ? Fold(n.Op, l, r) : null;
                default:
                    return null;
            }
        }

        static ByteTree Fold(TokenKind op, ByteTree l, ByteTree r)
        {
            if (l is ByteTree.Known) (l, r) = (r, l);
            if (r is not ByteTree.Known { Value: var k }) return new ByteTree.Pair(op, l, r);
            if (l is ByteTree.Known { Value: var j })
                return new ByteTree.Known(op switch { TokenKind.Amp => j & k, TokenKind.Pipe => j | k, _ => j ^ k });
            return (op, k) switch
            {
                (TokenKind.Amp, 0) or (TokenKind.Pipe, 0xFF) => r,
                (TokenKind.Amp, 0xFF) or (TokenKind.Pipe or TokenKind.Caret, 0) => l,
                (TokenKind.Caret, 0xFF) => new ByteTree.Not(l),
                _ => new ByteTree.Pair(op, l, r),
            };
        }
    }

    /// <summary>A tree's byte into A; a side that is a tree of its own beside another goes through a one-byte temporary.</summary>
    private void TreeIntoA(ByteTree tree)
    {
        static Action<Mnemonic>? Operand(ByteTree t, Action<Mnemonic, Operand> op) => t switch
        {
            ByteTree.Leaf leaf => leaf.Use,
            ByteTree.Known k => m => op(m, Byte(k.Value)),
            _ => null,
        };
        if (Operand(tree, Op) is { } load) { load(Lda); return; }
        if (tree is ByteTree.Not not) { TreeIntoA(not.Of); Op(Eor, Byte(0xFF)); return; }
        var (op, l, r) = (ByteTree.Pair)tree;
        var use = Operand(r, Op);
        if (use is null && Operand(l, Op) is { } left) (l, use) = (r, left);
        VariableSymbol? t = null;
        if (use is null)
        {
            t = AcquireTemp(1);
            TreeIntoA(r);
            Op(Sta, Var(t));
            use = m => Op(m, Var(t));
        }
        TreeIntoA(l);
        use(ArithMnemonic(op));
        if (t is not null) Release(t);
    }
}
