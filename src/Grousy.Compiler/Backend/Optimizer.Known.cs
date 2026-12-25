using Grousy.Compiler.Semantics;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>What is already known: a value worked out before that a register still holds, and flags that need no instruction (spec 11, V2 fixes 4).</summary>
internal static partial class Optimizer
{
    /// <summary>
    /// The value that <paramref name="Base"/> gives after <paramref name="N"/> shifts <c>asl</c> or <c>lsr</c>, or one <c>and</c>, <c>ora</c> or
    /// <c>eor</c> with N: X after <c>lda i / asl / asl / tax</c> is i shifted twice. <c>Adc</c> adds N and the carry of the last shift. A base that is
    /// <see cref="Held"/> is what that register holds.
    /// </summary>
    private sealed record Computed(Operand Base, Mnemonic Op, int N) : Operand;

    /// <summary>An element of <paramref name="Table"/> at the place <paramref name="Index"/>: Y after <c>ldx i / ldy t,x</c>, also when X has changed since.</summary>
    private sealed record ElementAt(VarOperand Table, Operand Index) : Operand;

    /// <summary>Whether <paramref name="which"/> is true of <paramref name="value"/> or of anything that it is worked out from.</summary>
    private static bool Rests(Operand value, Func<Operand, bool> which) => which(value) || value switch
    {
        Plus p => Rests(p.Base, which),
        Masked m => Rests(m.Base, which),
        Computed c => Rests(c.Base, which),
        ElementAt e => Rests(e.Index, which),
        _ => false,
    };

    /// <summary>
    /// What A holds after <paramref name="i"/>, from what it held (<paramref name="s"/>, the state before): each value that A had, shifted, masked or
    /// added to. Only for a shift of A and an operation with a constant; for an add or a subtract the carry must be known, and decimal mode off.
    /// </summary>
    private static List<Operand> ComputedInA(State s, Instr i)
    {
        int n = i.Operand is Imm { Value: var v } && i.Mode == Immediate ? v & 0xFF : -1;
        if (i.Mode != Accumulator && n < 0 || i.Mnemonic is not (Asl or Lsr or And or Ora or Eor or Adc or Sbc)) return [];
        if (s.Decimal && i.Mnemonic is (Adc or Sbc)) return [];
        int? add = i.Mnemonic is Adc or Sbc && s.Carry is bool c ? i.Mnemonic == Adc ? n + (c ? 1 : 0) : -n - (c ? 0 : 1) : null;
        var values = new List<Operand>();
        foreach (var held in s.Regs[(int)Reg.A])
        {
            var o = held is Same same ? new Held(same.First == Reg.A ? same.Second : same.First) : held;
            if (o is Imm || Depth(o) > 6) continue;
            Operand? now = i.Mnemonic switch
            {
                Asl or Lsr when i.Mode == Accumulator => o is Computed x && x.Op == i.Mnemonic ? x with { N = x.N + 1 } : new Computed(o, i.Mnemonic, 1),
                And => new Masked(o, n),
                Ora or Eor => new Computed(o, i.Mnemonic, n),
                // With the carry of the shift just before: the same shifts and the same add give the same value.
                Adc when add is null => s.CarryOfA && o is Computed { Op: Asl or Lsr } ? new Computed(o, Adc, n) : null,
                _ => add is int more ? Added(o, more) : null,
            };
            if (now is not null) values.Add(now);
        }
        return values;

        static int Depth(Operand o) => o switch { Plus p => 1 + Depth(p.Base), Masked m => 1 + Depth(m.Base), Computed c => 1 + Depth(c.Base), ElementAt e => 1 + Depth(e.Index), _ => 0 };
    }

    /// <summary><paramref name="o"/> plus <paramref name="n"/>, as a byte.</summary>
    private static Operand Added(Operand o, int n) =>
        o is Plus p ? Added(p.Base, p.N + n) : (n & 0xFF) == 0 ? o : new Plus(o, n & 0xFF);

    /// <summary>
    /// The place of an element, or a sum, worked out again while a register still has it (<c>list[i].f = v</c> then, later, <c>list[i].g = w</c>;
    /// <c>b = y + 8</c> then <c>c = y + 8</c>): two or more instructions that load a value and shift it, mask it or add to it are left out, or are one
    /// transfer. Every register and flag that is read after them has the same value then. A value that no register holds any more is worked
    /// out again. True if code was removed (one place at a time).
    /// </summary>
    private static bool ReuseComputedValue(List<AsmItem> code, FunctionSymbol function)
    {
        bool selfModifying = SelfModifying(code, function);
        State?[]? before = null;
        Dictionary<Label, int>? positions = null;
        CpuState[]? live = null;
        for (int k = 0; k + 1 < code.Count; k++)
        {
            if (code[k] is not Instr { AsmPos: null } first || !(Transfer(first.Mnemonic) is not null || first.Mode != Immediate && Loaded(first.Mnemonic) is not null && Value(first) is not null)
                || code[k + 1] is not Instr { AsmPos: null } second || !Goes(second)) continue;
            before ??= Analyse(code, function);
            if (before[k] is not { } s) continue;
            var after = s.Copy();
            Step(after, first, function, selfModifying);
            var written = Instructions.Effects(first.Mnemonic, first.Mode).Writes;
            (int End, Instr? Put)? found = null;
            for (int j = k + 1; j < code.Count && code[j] is Instr { AsmPos: null } i && Goes(i); j++)
            {
                Step(after, i, function, selfModifying);
                written |= Instructions.Effects(i.Mnemonic, i.Mode).Writes;
                if (i.Mnemonic is Clc or Sec || RegOf(Instructions.Effects(i.Mnemonic, i.Mode).Writes) is not Reg to || !after.Regs[(int)to].Any(o => o is not Same)) continue;
                foreach (var put in Puts)
                {
                    var now = s;
                    if (put is not null)
                    {
                        now = s.Copy();
                        Step(now, put, function, selfModifying);
                    }
                    var changed = put is null ? written : written | Instructions.Effects(put.Mnemonic, put.Mode).Writes;
                    if (!Alike(now, after, to, changed)) continue;
                    positions ??= Positions(code);
                    live ??= RegistersLive(code, function, positions);
                    if (!Replaces(now, after, j, changed)) continue;
                    found = (j, put);
                    break;
                }
                if (Transfer(i.Mnemonic) is not null || Loaded(i.Mnemonic) is not null) break;
            }
            if (found is not var (end, instead)) continue;
            code.RemoveRange(k, end - k + 1);
            if (instead is not null) code.Insert(k, instead);
            return true;
        }
        return false;

        // What the value may be worked out with; a second load only as ldy t,x after ldx i.
        static bool Goes(Instr i) =>
            i.Mnemonic is Clc or Sec or Tax or Tay
            || i.Mnemonic is Asl or Lsr && i.Mode == Accumulator
            || i.Mnemonic is And or Ora or Eor or Adc or Sbc && i is { Mode: Immediate, Operand: Imm }
            || i.Mnemonic is Ldx or Ldy && i.Mode is AbsoluteX or AbsoluteY && Value(i) is not null;

        // What a register that the code changes held before it is another value than what it holds after it.
        static bool Lasts(Operand value, CpuState changed) =>
            value is not Same && !Rests(value, o => o is Held h && (changed & Flag(h.Register)) != 0 || o is Element { Index: var x } && (changed & Flag(x)) != 0);

        static bool Alike(State x, State y, Reg r, CpuState changed) => x.Regs[(int)r].Any(o => Lasts(o, changed) && y.Regs[(int)r].Contains(o));

        // Every register and flag that is read after the code, and that it or the transfer changes, has its value.
        bool Replaces(State now, State after, int end, CpuState written)
        {
            foreach (var r in new[] { Reg.A, Reg.X, Reg.Y })
                if (written.HasFlag(Flag(r)) && live![end + 1].HasFlag(Flag(r)) && !Alike(now, after, r, written)) return false;
            if (written.HasFlag(CpuState.C) && !(now.Carry is not null && now.Carry == after.Carry) && FlagsLiveAfter(code, end, function, positions!, CpuState.C)) return false;
            if (written.HasFlag(CpuState.V) && FlagsLiveAfter(code, end, function, positions!, CpuState.V)) return false;
            return now.FlagsOf.Any(o => Lasts(o, written) && after.FlagsOf.Contains(o)) || !NzLiveAfter(code, end, function, positions!);
        }
    }

    private static readonly Instr?[] Puts = [null, new(Tax), new(Tay), new(Txa), new(Tya)];

    /// <summary>
    /// <c>clc / adc #n</c> where the carry is known to be set is <c>adc #n-1</c>, and <c>sec / sbc #n</c> where it is known to be clear is
    /// <c>sbc #n-1</c> (<c>if a >= 4 { a += 4 }</c>). The result and the carry are the same, but not in decimal mode. V is not where n is $80, which is left alone. True if any changed.
    /// </summary>
    private static bool AddWithKnownCarry(List<AsmItem> code, FunctionSymbol function)
    {
        State?[]? before = null;
        bool changed = false;
        for (int k = code.Count - 1; k >= 0; k--)
        {
            if (code[k] is not Instr { Mnemonic: Clc or Sec, AsmPos: null } carry) continue;
            int j = NextReal(code, k + 1);
            // Loads and the like between them leave the carry.
            while (j < code.Count && code[j] is Instr { AsmPos: null } i && Straight(i) && Effects(i) is var (reads, writes) && ((reads | writes) & CpuState.C) == 0) j = NextReal(code, j + 1);
            if (j >= code.Count || code[j] is not Instr { Mode: Immediate, AsmPos: null, Operand: Imm { Value: var value } } sum || sum.Mnemonic != (carry.Mnemonic == Clc ? Adc : Sbc)
                || (value & 0xFF) is 0 or 0x80) continue;
            before ??= Analyse(code, function);
            if (before[k] is not { Decimal: false } s || s.Carry != (carry.Mnemonic == Clc)) continue;
            // Going from the end; each change leaves the carry after the add as it was.
            code[j] = sum with { Operand = new Imm((value & 0xFF) - 1) };
            code.RemoveAt(k);
            changed = true;
        }
        return changed;

        static (CpuState Reads, CpuState Writes) Effects(Instr i) => Instructions.Effects(i.Mnemonic, i.Mode);
    }

    /// <summary>
    /// <c>lda b / cmp a / bcs</c> after a compare of a with b whose flags are still there (<c>if a == b { } else if a > b { } else { }</c>): the carry of
    /// the compare turned round is known from them. Where a and b are not equal it is the opposite one, and where a >= b it is Z. True if one was changed.
    /// </summary>
    private static bool ReuseTurnedCompare(List<AsmItem> code, FunctionSymbol function)
    {
        State?[]? before = null;
        for (int k = 0; k + 2 < code.Count; k++)
        {
            if (code[k] is not Instr { AsmPos: null } load || Loaded(load.Mnemonic) is not Reg r || Value(load) is not { } b
                || code[k + 1] is not Instr { AsmPos: null } compare || Compared(compare.Mnemonic) != r || Value(compare) is not { } a
                || code[k + 2] is not Instr { Mnemonic: Bcc or Bcs, AsmPos: null } branch || Target(branch) is not { } to) continue;
            before ??= Analyse(code, function);
            if (before[k] is not { CarryFrom: var (held, with) } s || with != b || s.FlagsFrom != s.CarryFrom || !s.Regs[(int)held].Contains(a)) continue;
            bool set = branch.Mnemonic == Bcs;
            // b >= a: never where a > b, always where a < b.
            Mnemonic? instead = s.Zero == false ? set ? Bcc : Bcs : s.Carry == true ? set ? Beq : Bne : null;
            if (instead is not { } mnemonic) continue;
            var positions = Positions(code);
            if (!positions.TryGetValue(to, out int at) || (RegistersLive(code, function, positions)[k + 2] & Flag(r)) != 0
                || FlagsLiveAfter(code, k + 2, function, positions, CpuState.C) || FlagsLiveAfter(code, at, function, positions, CpuState.C)
                || NzLiveAfter(code, k + 2, function, positions) || NzLiveAfter(code, at, function, positions)) continue;
            code[k + 2] = branch with { Mnemonic = mnemonic };
            code.RemoveRange(k, 2);
            return true;
        }
        return false;
    }

    /// <summary>
    /// <c>inc x / inc x / lda x</c> (<c>x += 2</c> where x is loaded next) is <c>lda x / clc / adc #2 / sta x</c>, and with <c>dec</c> <c>lda x / sec /
    /// sbc #2 / sta x</c>: 3 cycles less in zero page. Only where the carry and V are not read before they are set again, and not in decimal mode, which <c>inc</c> and
    /// <c>dec</c> do not follow. True if any changed.
    /// </summary>
    private static bool AddWhereLoadedNext(List<AsmItem> code, FunctionSymbol function)
    {
        Dictionary<Label, int>? positions = null;
        State?[]? before = null;
        bool changed = false;
        for (int k = code.Count - 3; k >= 0; k--)
        {
            if (code[k] is not Instr { Mnemonic: Inc or Dec, Mode: Absolute, AsmPos: null, Operand: VarOperand { Variable.IsVolatile: false } x } step) continue;
            int second = NextReal(code, k + 1), load = NextReal(code, second + 1);
            if (load >= code.Count || code[second] is not Instr again || !again.Equals(step) || code[load] is not Instr { Mnemonic: Lda, Mode: Absolute, AsmPos: null } next || next.Operand != x) continue;
            // Going from the end, the states up to k stay as they were.
            before ??= Analyse(code, function);
            if (before[k] is not { Decimal: false }) continue;
            // Going from the end, the positions after k are looked up again.
            positions = Positions(code);
            if (FlagsLiveAfter(code, load, function, positions, CpuState.C) || FlagsLiveAfter(code, load, function, positions, CpuState.V)) continue;
            bool up = step.Mnemonic == Inc;
            code[load] = new Instr(Sta, Absolute, x);
            code.RemoveAt(second);
            code[k] = new Instr(up ? Adc : Sbc, Immediate, new Imm(2));
            code.Insert(k, new Instr(up ? Clc : Sec));
            code.Insert(k, new Instr(Lda, Absolute, x));
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// A <c>jmp</c> where Z or the carry is known is a branch that always goes (<see cref="Instr.Always"/>): a byte less, and the assembler makes it
    /// a <c>jmp</c> again where the label is out of reach. After every other change, which look for jumps. Not a <c>jmp</c> to a function.
    /// </summary>
    private static void JumpsToBranches(List<AsmItem> code, FunctionSymbol function)
    {
        State?[]? before = null;
        var positions = Positions(code);
        for (int k = 0; k < code.Count; k++)
        {
            if (code[k] is not Instr { Mnemonic: Mnemonic.Jmp, AsmPos: null } jump || Target(jump) is not { } to || !positions.ContainsKey(to)) continue;
            before ??= Analyse(code, function);
            Mnemonic? branch = before[k]?.Zero is bool z ? z ? Beq : Bne : before[k]?.Carry is bool c ? c ? Bcs : Bcc : null;
            if (branch is { } always) code[k] = new Instr(always, Relative, jump.Operand) { Always = true };
        }
    }
}
