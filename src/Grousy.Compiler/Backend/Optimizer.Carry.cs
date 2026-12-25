using Grousy.Compiler.Semantics;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>A bit that a shift moved into the carry, tested there (spec 11, V2 fixes 3).</summary>
internal static partial class Optimizer
{
    /// <summary>What a register holds, whatever that is, as the value of a <see cref="CarryBit"/>: known until the register changes.</summary>
    private sealed record Held(Reg Register) : Operand;

    /// <summary>What <paramref name="Base"/> holds with only the bits of <paramref name="Mask"/>: A after <c>lda x / and #1</c>. One of the values of <see cref="ComputedInA"/>.</summary>
    private sealed record Masked(Operand Base, int Mask) : Operand;

    /// <summary>The carry is set exactly when <paramref name="Value"/> has a bit of <paramref name="Mask"/> set (<see cref="AnyBit"/>: when it is not 0).</summary>
    private sealed record CarryBit(Operand Value, int Mask);

    private const int AnyBit = 0xFF;

    /// <summary>
    /// What the carry will be after <paramref name="i"/>, which changes it: after <c>lsr</c> bit 0, and after <c>asl</c> bit 7, of the
    /// value from before the shift, which other memory or another register may still hold. Nothing for any other instruction, also
    /// the <c>ror</c> of a signed shift.
    /// </summary>
    private static HashSet<CarryBit> ShiftedOut(State s, Instr i)
    {
        var bits = new HashSet<CarryBit>();
        if (i.Mnemonic is not (Lsr or Asl)) return bits;
        int mask = i.Mnemonic == Lsr ? 1 : 0x80;
        if (i.Mode == Accumulator)
        {
            foreach (var o in s.Regs[(int)Reg.A])
                if (o is Same same) bits.Add(new(new Held(same.First == Reg.A ? same.Second : same.First), mask));
                else if (o is VarOperand or Element) bits.Add(new(o, mask));
        }
        else if (Value(i) is { } memory)
        {
            foreach (var r in new[] { Reg.A, Reg.X, Reg.Y })
            {
                var held = s.Regs[(int)r];
                // A register with the value itself, or with that one bit of it (b = x & 1 != 0).
                int? m = held.Contains(memory) ? mask : held.Contains(new Masked(memory, mask)) ? AnyBit : null;
                if (m is not int known) continue;
                bits.Add(new(new Held(r), known));
                foreach (var o in held) if (o is VarOperand or Element) bits.Add(new(o, known));
            }
        }
        return bits;
    }

    /// <summary>True if the carry is known to be set exactly when <paramref name="r"/> has a bit of <paramref name="mask"/> set.</summary>
    private static bool CarryIsBitOf(State s, Reg r, int mask) =>
        s.CarryBits.Count > 0 && s.CarryBits.Any(b => b.Mask == mask && (b.Value is Held h ? h.Register == r : s.Regs[(int)r].Contains(b.Value)));

    /// <summary>
    /// <c>lda old / and #1 / beq else</c> where the carry is still the bit that a shift moved out of the same value: <c>bcc else</c>
    /// (<c>bne</c>: <c>bcs</c>; <c>bpl</c> and <c>bmi</c> for bit 7), and the test goes. Only where neither the register nor N and Z are read
    /// after the branch. True if one was changed.
    /// </summary>
    private static bool TestShiftedBit(List<AsmItem> code, FunctionSymbol function)
    {
        if (!code.Any(i => i is Instr { Mnemonic: Lsr or Asl })) return false;
        var before = Analyse(code, function);
        CpuState[]? live = null;
        Dictionary<Label, int>? positions = null;
        bool changed = false;
        for (int k = 0; k < code.Count; k++)
        {
            if (code[k] is not Instr { Mnemonic: Beq or Bne or Bpl or Bmi, AsmPos: null } branch || before[k] is not { Flags: Reg r } s
                || !CarryIsBitOf(s, r, branch.Mnemonic is Beq or Bne ? AnyBit : 0x80)) continue;
            positions ??= Positions(code);
            live ??= RegistersLive(code, function, positions);
            if ((live[k] & Flag(r)) != 0 || NzLiveAfter(code, k - 1, function, positions, branchAt: k)) continue;
            code[k] = branch with { Mnemonic = branch.Mnemonic is Beq or Bpl ? Bcc : Bcs };
            // What is known after the branch of a value that goes was not read, so it does no harm there.
            if (RemoveValueBefore(code, k, r)) changed = true;
            else code[k] = branch;
        }
        if (changed) code.RemoveAll(i => ReferenceEquals(i, Removed));
        return changed;
    }

    /// <summary>Stands in for a removed item until the pass ends, so that the positions it uses stay right.</summary>
    private static readonly Comment Removed = new("removed");

    /// <summary>
    /// A load, an <c>and</c>, an <c>ora</c> or an <c>eor</c> whose register and N and Z are not read on any way from there: what a
    /// <c>bool</c> was made from, once nothing reads it. <see cref="RemoveDeadLoads"/> follows straight code only. Not a read of a fixed
    /// address, as there. True if one was removed.
    /// </summary>
    private static bool RemoveDeadValues(List<AsmItem> code, FunctionSymbol function)
    {
        CpuState[]? live = null;
        Dictionary<Label, int>? positions = null;
        bool changed = false;
        for (int k = code.Count - 1; k >= 0; k--)
        {
            if (code[k] is not Instr { AsmPos: null } i || Value(i) is null
                || i.Operand is VarOperand { Variable.FixedAddress: not null } or VarOperand { Variable.Storage.FixedAddress: not null }
                || (i.Mnemonic is And or Ora or Eor ? Reg.A : Loaded(i.Mnemonic)) is not Reg r) continue;
            positions ??= Positions(code);
            live ??= RegistersLive(code, function, positions);
            if ((live[k + 1] & Flag(r)) != 0 || NzLiveAfter(code, k, function, positions)) continue;
            code[k] = Removed;
            changed = true;
        }
        if (changed) code.RemoveAll(i => ReferenceEquals(i, Removed));
        return changed;
    }

    /// <summary>
    /// Removes the code right before <paramref name="k"/> that only gives <paramref name="r"/> its value, which nothing reads from
    /// there on, nor N and Z: operations on it, and then its load or transfer. They become <see cref="Removed"/>. True if there was any.
    /// </summary>
    private static bool RemoveValueBefore(List<AsmItem> code, int k, Reg r)
    {
        bool removed = false;
        while (PreviousReal(code, k - 1) is >= 0 and var t && code[t] is Instr { AsmPos: null } i)
        {
            bool loads = Loaded(i.Mnemonic) == r && Value(i) is not null || Transfer(i.Mnemonic) is var (_, to) && to == r;
            if (!loads && !(r == Reg.A && i.Mnemonic is And or Ora or Eor && Value(i) is not null)) break;
            code[t] = Removed;
            removed = true;
            if (loads) break;
        }
        return removed;
    }

    /// <summary>
    /// <c>lda x / lsr a / sta x</c>, where A is not read after it, is <c>lsr x</c> (also <c>asl</c>, and an element <c>a,x</c>): shorter and
    /// faster, with the same flags. Not for volatile memory. True if any was changed.
    /// </summary>
    private static bool ShiftInMemory(List<AsmItem> code, FunctionSymbol function, InstructionSet instructions)
    {
        CpuState[]? live = null;
        bool changed = false;
        for (int k = code.Count - 3; k >= 0; k--)
        {
            if (code[k] is not Instr { Mnemonic: Lda, AsmPos: null } load || load.Mode == Immediate || Value(load) is null) continue;
            int s = NextReal(code, k + 1), t = NextReal(code, s + 1);
            if (t >= code.Count || code[s] is not Instr { Mnemonic: Lsr or Asl, Mode: Accumulator, AsmPos: null } shift
                || code[t] is not Instr { Mnemonic: Sta, AsmPos: null } store || store.Mode != load.Mode || store.Operand != load.Operand
                || !instructions.TryGet(shift.Mnemonic, load.Mode, out _)) continue;
            // Going from the end, the positions before k stay as they were.
            live ??= RegistersLive(code, function, Positions(code));
            if ((live[t + 1] & CpuState.A) != 0) continue;
            code[k] = load with { Mnemonic = shift.Mnemonic };
            code.RemoveAt(t);
            code.RemoveAt(s);
            changed = true;
        }
        return changed;
    }
}
