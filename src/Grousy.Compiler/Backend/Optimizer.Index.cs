using Grousy.Compiler.Semantics;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>An index worked out once and kept in its register across statements (spec 11, V1 fixes 4).</summary>
internal static partial class Optimizer
{
    /// <summary>
    /// <c>list[i].f = v</c> then <c>list[i].g = w</c>: the code that works out the index into X or Y
    /// (<c>lda i / asl / asl / tay</c>, <c>txa / asl / asl / tay</c>, <c>ldx i / ldy list.offsets,x</c>) is left out
    /// when the same code ran before it on the way there, with no label in between, and nothing since changed the
    /// register, what the code reads (memory, or the register it starts from), or anything a call, an <c>asm</c>
    /// instruction or a write through a pointer or to a fixed address could change. Only where the other registers
    /// and flags the code sets are not read before they are set again. True if code was removed (one at a time).
    /// </summary>
    private static bool KeepComputedIndex(List<AsmItem> code, FunctionSymbol function)
    {
        List<Instr>? held = null;
        CpuState heldReg = CpuState.None, depends = CpuState.None;
        var reads = new List<VariableSymbol>();
        Dictionary<Label, int>? positions = null;
        CpuState[]? live = null;
        for (int k = 0; k < code.Count; k++)
        {
            if (code[k] is not (Instr or SourceLine or Comment)) { held = null; continue; }
            if (code[k] is not Instr i) continue;
            if (IndexCode(code, k) is var (seq, reg, regs, vars))
            {
                if (held is not null && reg == heldReg && seq.SequenceEqual(held))
                {
                    int end = k + seq.Count - 1;
                    var written = seq.Aggregate(CpuState.None, (w, s) => w | Instructions.Effects(s.Mnemonic, s.Mode).Writes) & ~reg;
                    positions ??= Positions(code);
                    live ??= RegistersLive(code, function, positions);
                    if ((live[end + 1] & written & CpuState.Registers) == 0
                        && !FlagsLiveAfter(code, end, function, positions, written & CpuState.Flags))
                    {
                        code.RemoveRange(k, seq.Count);
                        return true;
                    }
                }
                (held, heldReg, depends) = (seq, reg, regs);
                reads.Clear();
                reads.AddRange(vars);
                k += seq.Count - 1;
                continue;
            }
            if (held is null) continue;
            var effects = Instructions.Effects(i.Mnemonic, i.Mode);
            var memory = MemoryUse.Of(i);
            if (i.AsmPos is not null || Instructions.Of(i.Mnemonic).Flow is Flow.Call
                || (effects.Writes & (heldReg | depends)) != 0
                || memory.Writes && (memory.Target is not (MemoryTarget.Byte or MemoryTarget.Element)
                    || reads.Any(v => v.Storage == memory.Operand!.Variable.Storage)))
                held = null;
        }
        return false;
    }

    /// <summary>
    /// <c>a[i]</c> then <c>a[i + 1]</c> (or <c>+ 2</c>; V2 fixes 1, spec 11): <c>lda i / clc / adc #1 / tax</c>, or the same from <c>txa</c> or
    /// <c>tya</c>, while the register it goes to still holds i, is <c>inx</c> (twice for 2); likewise into Y with <c>iny</c>.
    /// The index wraps at 256 in both. Only where A, the carry and V are not read before they are set again. True if any
    /// code was changed; a third element (<c>a[i + 2]</c>) is found by the next pass.
    /// </summary>
    private static bool StepIndex(List<AsmItem> code, FunctionSymbol function)
    {
        Instr? At(int j) => j < code.Count && code[j] is Instr { AsmPos: null } x ? x : null;
        var found = new List<(int At, Reg To, int Add)>();
        for (int k = 0; k < code.Count; k++)
            if (At(k) is { } first && (first.Mnemonic is Txa or Tya || first.Mnemonic == Lda && Value(first) is VarOperand or Element)
                && At(k + 1) is { Mnemonic: Clc } && At(k + 2) is { Mnemonic: Adc, Mode: Immediate, Operand: Imm add } && At(k + 3) is { Mnemonic: Tax or Tay } to)
                found.Add((k, to.Mnemonic == Tax ? Reg.X : Reg.Y, add.Value));
        if (found.Count == 0) return false;

        var before = Analyse(code, function);
        var positions = Positions(code);
        var live = RegistersLive(code, function, positions);
        bool changed = false;
        foreach (var (k, to, add) in Enumerable.Reverse(found))
        {
            if (before[k] is not { } s || Distance(s, (Instr)code[k], to) is not { } n) continue;
            int step = (n + add) & 0xFF;
            if (step is not (1 or 2)) continue;
            int end = k + 3;
            if ((live[end + 1] & CpuState.A) != 0 || FlagsLiveAfter(code, end, function, positions, CpuState.C) || FlagsLiveAfter(code, end, function, positions, CpuState.V)) continue;
            code.RemoveRange(k, 4);
            for (int j = 0; j < step; j++) code.Insert(k, new Instr(to == Reg.X ? Inx : Iny));
            // The items before k have not moved, but their label positions after it have.
            positions = Positions(code);
            changed = true;
        }
        return changed;

        // How much more the value that starts the sequence is than what the register holds, when that is known.
        static int? Distance(State s, Instr first, Reg to)
        {
            if (first.Mnemonic == Txa && to == Reg.X || first.Mnemonic == Tya && to == Reg.Y) return 0;
            static (Operand Base, int N) Split(Operand o) => o is Plus p ? (p.Base, p.N) : (o, 0);
            var from = first.Mnemonic == Lda ? [Value(first)!] : s.Regs[(int)(first.Mnemonic == Txa ? Reg.X : Reg.Y)].AsEnumerable();
            foreach (var x in from.Select(Split))
                foreach (var y in s.Regs[(int)to].Select(Split))
                    if (x.Base == y.Base) return x.N - y.N;
            return null;
        }
    }

    /// <summary>
    /// <c>p[t[i]]</c> (V2 fixes 2, spec 11): <c>lda t,x / tay</c> is <c>ldy t,x</c>, and <c>lda t,y / tax</c> is <c>ldx t,y</c>, where A is not read
    /// before it is set again and the instruction has the mode. N and Z end the same. True if any code was changed.
    /// </summary>
    private static bool LoadIndexDirectly(List<AsmItem> code, FunctionSymbol function, InstructionSet instructions)
    {
        CpuState[]? live = null;
        bool changed = false;
        for (int k = code.Count - 2; k >= 0; k--)
        {
            if (code[k] is not Instr { Mnemonic: Lda, AsmPos: null } load) continue;
            int t = NextReal(code, k + 1);
            if (t >= code.Count || code[t] is not Instr { Mnemonic: Tax or Tay, AsmPos: null } to) continue;
            var direct = to.Mnemonic == Tax ? Ldx : Ldy;
            if (!instructions.TryGet(direct, load.Mode, out _)) continue;
            // Going from the end, the positions before k stay as they were.
            live ??= RegistersLive(code, function, Positions(code));
            if ((live[t + 1] & CpuState.A) != 0) continue;
            code[k] = load with { Mnemonic = direct };
            code.RemoveAt(t);
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// The code at <paramref name="k"/> that works out an index into X or Y: <c>lda m</c>, <c>txa</c> or <c>tya</c>, then
    /// shifts and adds or masks of constants, then <c>tax</c> or <c>tay</c>; or <c>ldy t,x</c>, after <c>ldx m</c> or not.
    /// With the register it sets, the registers it starts from and the memory it reads. Null for anything else.
    /// </summary>
    private static (List<Instr> Seq, CpuState Reg, CpuState From, List<VariableSymbol> Reads)? IndexCode(List<AsmItem> code, int k)
    {
        static VariableSymbol? Memory(Instr i) =>
            i is { AsmPos: null, Mode: ZeroPage or Absolute, Operand: VarOperand { Variable: { IsVolatile: false } v } } ? v : null;
        var seq = new List<Instr>();
        var reads = new List<VariableSymbol>();
        Instr? At(int j) => j < code.Count && code[j] is Instr { AsmPos: null } x ? x : null;
        var first = At(k);
        if (first is null) return null;

        // ldx m / ldy t,x, or ldy t,x on its own (the offset table of an indexed record array).
        int j = k;
        if (first.Mnemonic == Ldx && Memory(first) is { } m0 && At(k + 1) is { Mnemonic: Ldy, Mode: AbsoluteX })
        {
            seq.Add(first); reads.Add(m0); j++;
        }
        if (At(j) is { Mnemonic: Ldy, Mode: AbsoluteX, Operand: VarOperand { Variable: { IsVolatile: false } t } } table)
        {
            seq.Add(table); reads.Add(t);
            return (seq, CpuState.Y, seq.Count == 1 ? CpuState.X : CpuState.None, reads);
        }
        if (seq.Count > 0) return null;

        CpuState from;
        if (first.Mnemonic == Lda && Memory(first) is { } m) { reads.Add(m); from = CpuState.None; }
        else if (first.Mnemonic == Txa) from = CpuState.X;
        else if (first.Mnemonic == Tya) from = CpuState.Y;
        else return null;
        seq.Add(first);
        // An adc or sbc counts only once the sequence itself has set the carry (clc, sec, a shift or an
        // earlier adc/sbc), so two equal sequences always compute the same index.
        bool carrySet = false;
        for (j = k + 1; At(j) is { } x; j++)
        {
            bool sets = x is { Mnemonic: Asl or Lsr, Mode: Accumulator } or { Mnemonic: Clc or Sec };
            bool step = sets || x is { Mnemonic: And or Ora or Eor, Mode: Immediate, Operand: Imm }
                || (carrySet && x is { Mnemonic: Adc or Sbc, Mode: Immediate, Operand: Imm });
            if (step) { seq.Add(x); carrySet |= sets || x.Mnemonic is Adc or Sbc; continue; }
            var to = x.Mnemonic switch { Tax => CpuState.X, Tay => CpuState.Y, _ => CpuState.None };
            if (to == CpuState.None || to == from || seq.Count < 2) return null;
            seq.Add(x);
            return (seq, to, from, reads);
        }
        return null;
    }
}
