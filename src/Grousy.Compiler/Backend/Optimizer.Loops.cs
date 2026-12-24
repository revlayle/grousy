using Grousy.Compiler.Semantics;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>A value loaded once, before the loop that stores it (spec 11, V2 fixes 2).</summary>
internal static partial class Optimizer
{
    /// <summary>
    /// A loop in which A is changed only by loads of one constant or variable, which the loop does not change
    /// (<c>for i in 0..200 { a[i] = v }</c>): one <c>lda v</c> goes before the loop, and the loads in it go. The loop is the code
    /// from a label to the last jump back to it, entered only from above, with no call. Where A holds something that is
    /// read after the loop is entered, or N and Z of a load are read, it stays. A store through a pointer may change
    /// any variable but the function's own whose address is not taken. True if a loop was changed.
    /// </summary>
    private static bool LoadBeforeLoop(List<AsmItem> code, FunctionSymbol function)
    {
        if (SelfModifying(code, function)) return false;
        var positions = Positions(code);
        var unknown = UnknownEntries(code);
        CpuState[]? live = null;
        for (int h = 0; h < code.Count; h++)
        {
            if (code[h] is not LabelDef { Label: var head }) continue;
            int last = code.FindLastIndex(item => item is Instr i && Target(i) == head);
            if (last < h || !EnteredFromAbove(h, last)) continue;

            // The loads, all of one value; nothing else changes A.
            var loads = new List<int>();
            Instr? load = null;
            bool only = true;
            for (int k = h; k <= last && only; k++)
            {
                if (code[k] is not Instr i) { only = code[k] is LabelDef or SourceLine or Comment; continue; }
                if (ChangesAnything(i)) only = false;
                else if (Instructions.Effects(i.Mnemonic, i.Mode).Writes.HasFlag(CpuState.A))
                {
                    only = i is { Mnemonic: Lda, AsmPos: null } && Trackable(i) && (load is null || i.Equals(load));
                    load = i;
                    loads.Add(k);
                }
            }
            if (!only || load is null || !Stays(load.Operand!, h, last)) continue;

            live ??= RegistersLive(code, function, positions);
            if ((live[h] & CpuState.A) != 0 || NzLiveAfter(code, h - 1, function, positions) || loads.Any(k => NzLiveAfter(code, k, function, positions))) continue;
            foreach (int k in Enumerable.Reverse(loads)) code.RemoveAt(k);
            code.Insert(h, load);
            return true;
        }
        return false;

        bool EnteredFromAbove(int from, int to)
        {
            for (int k = from; k <= to; k++)
                if (code[k] is LabelDef { Label: var l } && (unknown.Contains(l) || code.Where((item, at) => (at < from || at > to) && item is Instr i && Target(i) == l).Any()))
                    return false;
            return true;
        }

        // The value is the same all through the loop.
        bool Stays(Operand value, int from, int to)
        {
            bool own = value is VarOperand { Variable: var v } && OwnMemory(v, function);
            var s = new State();
            s.Regs[(int)Reg.A].Add(value);
            for (int k = from; k <= to; k++)
            {
                if (code[k] is not Instr i || i.Mnemonic == Lda || own && MemoryUse.Of(i).Target == MemoryTarget.Pointer) continue;
                Step(s, i, function, selfModifying: false);
            }
            return s.Regs[(int)Reg.A].Contains(value);
        }
    }
}
