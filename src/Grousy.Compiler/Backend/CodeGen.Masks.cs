using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>A 16-bit <c>&amp;</c> with a constant, and its test against 0, one byte at a time (V1 fixes 3; spec 11, <c>w &amp; K</c>).</summary>
internal sealed partial class CodeGen
{
    /// <summary>The operand and the constant of <c>x &amp; K</c> or <c>K &amp; x</c> (16-bit), or null.</summary>
    private static (Expr X, long K)? MaskOf(Expr e) => e switch
    {
        BinaryExpr { Op: TokenKind.Amp, Type.Size: 2, Right.ConstValue: long k, Left.ConstValue: null } b => (b.Left, k),
        BinaryExpr { Op: TokenKind.Amp, Type.Size: 2, Left.ConstValue: long k, Right.ConstValue: null } b => (b.Right, k),
        _ => null,
    };

    private static int ByteOf(long k, int b) => (int)(k >> (8 * b)) & 0xFF;

    /// <summary>
    /// <c>d = x &amp; K</c> with a byte of K that is <c>$00</c> or <c>$FF</c>: a <c>$00</c> byte gives 0 with no
    /// instructions on x, an <c>$FF</c> byte gives x's byte with no <c>and</c>. x is used in place, or computed
    /// into d first. False when K has neither byte, and for a volatile x, whose bytes are each read as written.
    /// </summary>
    private bool MaskByBytes(BinaryExpr b, Loc d)
    {
        if (MaskOf(b) is not var (x, k) || d.Offset != 0 || ReadsVolatile(x)) return false;
        if (!Enumerable.Range(0, 2).Any(i => ByteOf(k, i) is 0 or 0xFF)) return false;
        var use = InPlace16(x, d.Var);
        bool inD = use is null;
        if (inD)
        {
            Gen16(x, d);
            use = (m, i) => Op(m, i == 0 ? d.Lo : d.Hi);
        }
        bool isD = inD || x is NameExpr { Symbol: { } v } && v == d.Var;
        for (int i = 0; i < 2; i++)
        {
            int kb = ByteOf(k, i);
            if (kb == 0xFF && isD) continue;
            if (kb == 0) Op(Lda, Byte(0));
            else
            {
                use!(Lda, i);
                if (kb != 0xFF) Op(And, Byte(kb));
            }
            Op(Sta, i == 0 ? d.Lo : d.Hi);
        }
        return true;
    }

    /// <summary>
    /// <c>x &amp; K == 0</c> or <c>!= 0</c> (16-bit) with x used in place: only the bytes where K is not 0 are
    /// loaded, with no temporary (<c>lda w+1 / and #&gt;K / beq</c>); an <c>$FF</c> byte needs no <c>and</c>, and a
    /// <c>$80</c> byte is tested with <c>bmi</c> / <c>bpl</c>. Not for a volatile x, whose bytes are each read as
    /// written. False when the comparison is not of this form.
    /// </summary>
    private bool MaskTest(Expr left, Expr right, TokenKind op, Label target)
    {
        if (op is not (TokenKind.EqEq or TokenKind.NotEq)) return false;
        if (left.ConstValue == 0) (left, right) = (right, left);
        if (right.ConstValue != 0 || MaskOf(left) is not var (x, k) || x.Type.Size != 2 || ReadsVolatile(x)) return false;
        Action<Mnemonic, int>? use = Simple2(x) is { } p ? (m, i) => Op(m, i == 0 ? p.Lo : p.Hi) : IndexedOperand(x, 2);
        if (use is null) return false;

        var bytes = Enumerable.Range(0, 2).Where(i => ByteOf(k, i) != 0).ToList();
        if (bytes.Count == 0)
        {
            if (op == TokenKind.EqEq) Jmp(target);
            return true;
        }
        // Loads byte i of x & K, and gives the branches taken when it is not 0 and when it is.
        (Mnemonic NonZero, Mnemonic Zero) Load(int i)
        {
            int kb = ByteOf(k, i);
            use(Lda, i);
            if (kb == 0x80) return (Bmi, Bpl);
            if (kb != 0xFF) Op(And, Byte(kb));
            return (Bne, Beq);
        }
        if (op == TokenKind.NotEq)
        {
            foreach (int i in bytes) Branch(Load(i).NonZero, target);
            return true;
        }
        if (bytes.Count == 1)
        {
            Branch(Load(bytes[0]).Zero, target);
            return true;
        }
        var skip = NewLabel("ne");
        Branch(Load(0).NonZero, skip);
        Branch(Load(1).Zero, target);
        Place(skip);
        return true;
    }
}
