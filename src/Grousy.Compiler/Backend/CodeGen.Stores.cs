using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>A 16-bit store into an element, a struct field or a pointer's target, one byte at a time (spec 11).</summary>
internal sealed partial class CodeGen
{
    /// <summary>
    /// <c>a[i] = (a[i] + 1) &amp; 511</c> and other 16-bit stores into an element or a pointer's target of a chain of
    /// <c>+ - &amp; | ^</c> over operands used in place (spec 11, V1 fixes 4): the index is loaded once and each byte is
    /// stored as soon as it is worked out, the low byte first, with no temporary pair:
    /// <c>ldx i / lda a,x / clc / adc #1 / sta a,x / lda a+n,x / adc #0 / and #1 / sta a+n,x</c>. The high byte reads only
    /// high bytes, so storing the low byte first changes nothing it reads: the operands are the place itself,
    /// constants, widened bytes and (not through a pointer, whose target may be any memory) 16-bit values that do
    /// not share memory with the place. At most one <c>+</c> or <c>-</c>, whose carry goes from the low byte to the
    /// high byte past the other operations. Not for a volatile place, whose bytes are written together (spec 4),
    /// nor an index that calls a function or reads volatile memory. False, with no code, otherwise.
    /// </summary>
    private bool StoreByteWise(IndexExpr place, Expr value)
    {
        if (value is not BinaryExpr || place.Type.Size != 2 || ContainsCall(place.Index) || ReadsVolatile(place.Index)) return false;
        bool pointer = IsPointerIndex(place);
        var storage = pointer ? DirectPointer(place.Target) : ArrayOf(place);
        if (storage is null || storage.IsVolatile) return false;
        // Through a pointer, the second byte must be one further on (iny) or a constant offset, which keep the carry.
        if (pointer && place.SecondByte != 1 && place.Index.ConstValue is null) return false;

        var chain = new List<(TokenKind? Op, Expr Leaf)>();
        if (!Chain(value) || chain.Count(c => c.Op is TokenKind.Plus or TokenKind.Minus) > 1) return false;

        // The index once, into its register (or Y through a pointer); then each byte.
        Action<Mnemonic, int> at;
        if (pointer)
        {
            LoadPointerIndex(place, 0);
            at = (m, _) => Emit(m, IndirectIndexed, Var(storage));
        }
        else if (place.Index.ConstValue is long ci)
            at = (m, b) => Op(m, Var(storage, (b == 0 ? 0 : HighTable(storage)) + (int)ci));
        else
        {
            var (index, shift) = FoldIndexOffset(place.Index, storage);
            var reg = LoadIndex(index);
            var mode = reg == Register.X ? AbsoluteX : AbsoluteY;
            at = (m, b) => Emit(m, mode, Indexed(storage, b == 0 ? 0 : HighTable(storage), shift, index));
        }
        for (int b = 0; b < 2; b++)
        {
            if (b == 1 && pointer) NextPointerByte(place);
            foreach (var (op, leaf) in chain)
            {
                if (op is { } o)
                {
                    if (o is TokenKind.Amp && ByteOf(leaf, b) is Imm { Value: 0xFF }) continue;
                    if (o is TokenKind.Pipe or TokenKind.Caret && ByteOf(leaf, b) is Imm { Value: 0 }) continue;
                    if (b == 0) CarryFor(o);
                }
                var m = op is { } k ? ArithMnemonic(k) : Lda;
                if (ByteOf(leaf, b) is { } operand) Op(m, operand);
                else at(m, b);
            }
            at(Sta, b);
        }
        return true;

        // value as a chain: the first operand, then each operation with its operand, in the order they are done.
        bool Chain(Expr e)
        {
            if (IsLeaf(e)) { chain.Add((null, e)); return true; }
            if (e is not BinaryExpr { Op: TokenKind.Plus or TokenKind.Minus or TokenKind.Amp or TokenKind.Pipe or TokenKind.Caret, Type.Size: 2 } bin)
                return false;
            int count = chain.Count;
            if (IsLeaf(bin.Right) && Chain(bin.Left)) { chain.Add((bin.Op, bin.Right)); return true; }
            chain.RemoveRange(count, chain.Count - count);
            if (bin.Op != TokenKind.Minus && IsLeaf(bin.Left) && Chain(bin.Right)) { chain.Add((bin.Op, bin.Left)); return true; }
            chain.RemoveRange(count, chain.Count - count);
            return false;
        }

        bool IsLeaf(Expr e) =>
            e.ConstValue is not null || SamePlace(e, place)
            || NarrowByte(e) is { } small && Simple1(small) is not null
            || !pointer && e.Type.Size == 2 && Simple2(e) is not null && !ReadsVar(e, storage);
    }

    /// <summary>Byte b of a chain's operand that needs no code (a constant, a widened byte's 0), or null for the place itself.</summary>
    private Operand? ByteOf(Expr leaf, int b)
    {
        if (leaf.ConstValue is long c) return Byte(c >> (8 * b));
        if (NarrowByte(leaf) is { } small) return b == 0 ? Simple1(small) : Byte(0);
        return Simple2(leaf) is { } pair ? (b == 0 ? pair.Lo : pair.Hi) : null;
    }

    /// <summary>True if two expressions with no calls name the same place: the same variable, field, or element with the same index.</summary>
    private static bool SamePlace(Expr x, Expr y) => (x, y) switch
    {
        _ when x.ConstValue is long a => y.ConstValue == a,
        (NameExpr { Symbol: { } s }, NameExpr { Symbol: { } t }) => s == t,
        (IndexExpr p, IndexExpr q) => p.Offset == q.Offset && p.Stride == q.Stride && p.SecondByte == q.SecondByte
            && SamePlace(p.Target, q.Target) && SamePlace(p.Index, q.Index),
        (MemberExpr p, MemberExpr q) => p.Member == q.Member && SamePlace(p.Target, q.Target),
        (BinaryExpr p, BinaryExpr q) => p.Op == q.Op && SamePlace(p.Left, q.Left) && SamePlace(p.Right, q.Right),
        (CastExpr p, CastExpr q) => p.Type == q.Type && SamePlace(p.Operand, q.Operand),
        _ => false,
    };
}
