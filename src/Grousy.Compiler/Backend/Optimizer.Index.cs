using Grousy.Compiler.Semantics;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>An index one or two more than the one before it, or read from a table (spec 11). One kept for a later statement is <see cref="ReuseComputedValue"/>.</summary>
internal static partial class Optimizer
{
    /// <summary>
    /// <c>a[i]</c> then <c>a[i + 1]</c> (or <c>+ 2</c>; V2 fixes 1, spec 11): <c>lda i / clc / adc #1 / tax</c>, or the same from <c>txa</c> or
    /// <c>tya</c>, while the register it goes to still holds i, is <c>inx</c> (twice for 2); likewise into Y with <c>iny</c>.
    /// The index wraps at 256 in both. Not where decimal mode may be on. Only where A, the carry and V
    /// are not read before they are set again. True if any code was changed; a third element (<c>a[i + 2]</c>) is found by the next pass.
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
            if (before[k] is not { Decimal: false } s || Distance(s, (Instr)code[k], to) is not { } n) continue;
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
}
