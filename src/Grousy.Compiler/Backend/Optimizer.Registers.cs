using Grousy.Compiler.Semantics;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Backend;

/// <summary>Register contents (redundant loads and transfers), and bit test and shift.</summary>
internal static partial class Optimizer
{
    // ---------- Register contents ----------

    private enum Reg { A, X, Y }

    /// <summary>
    /// What is known before an instruction: for each register, the operands it equals (immediates
    /// and bytes of ordinary memory), which register N and Z were last set from, and what the carry is (V2 fixes 2).
    /// </summary>
    private sealed class State
    {
        public readonly HashSet<Operand>[] Regs = [[], [], []];
        public Reg? Flags;
        /// <summary>The carry, where a <c>sec</c>, a <c>clc</c> or the way a branch went shows it.</summary>
        public bool? Carry;
        /// <summary>The compare that the carry comes from, and the one that N and Z come from: a register with a value, neither changed since.</summary>
        public (Reg Register, Operand Value)? CarryFrom, FlagsFrom;

        /// <summary>The values that N and Z are those of (V2 fixes 4): registers, as <see cref="Held"/>, and memory.</summary>
        public HashSet<Operand> FlagsOf = [];
        /// <summary>Z, where a value or the way a branch went shows it.</summary>
        public bool? Zero;
        /// <summary>The carry is the bit that a shift just moved out of A, which has not changed since.</summary>
        public bool CarryOfA;

        /// <summary>Decimal mode may be on: a sum is not the binary one, and Z is not that of the value.</summary>
        public bool Decimal;

        /// <summary>The values that the carry is a bit of, after a shift (V2 fixes 3).</summary>
        public HashSet<CarryBit> CarryBits = [];

        public State Copy()
        {
            var s = new State { Flags = Flags, Carry = Carry, CarryFrom = CarryFrom, FlagsFrom = FlagsFrom, CarryBits = [.. CarryBits], FlagsOf = [.. FlagsOf], Zero = Zero, CarryOfA = CarryOfA, Decimal = Decimal };
            for (int r = 0; r < 3; r++) s.Regs[r].UnionWith(Regs[r]);
            return s;
        }

        /// <summary>Keeps only what both paths know. Returns true if this state changed.</summary>
        public bool Meet(State other)
        {
            bool changed = false;
            for (int r = 0; r < 3; r++)
            {
                int before = Regs[r].Count;
                Regs[r].IntersectWith(other.Regs[r]);
                changed |= Regs[r].Count != before;
            }
            changed |= CarryBits.RemoveWhere(b => !other.CarryBits.Contains(b)) > 0;
            changed |= FlagsOf.RemoveWhere(o => !other.FlagsOf.Contains(o)) > 0;
            if (Zero != other.Zero && Zero is not null) { Zero = null; changed = true; }
            if (CarryOfA && !other.CarryOfA) { CarryOfA = false; changed = true; }
            if (!Decimal && other.Decimal) { Decimal = true; changed = true; }
            if (Flags != other.Flags && Flags is not null) { Flags = null; changed = true; }
            if (Carry != other.Carry && Carry is not null) { Carry = null; changed = true; }
            if (CarryFrom != other.CarryFrom && CarryFrom is not null) { CarryFrom = null; changed = true; }
            if (FlagsFrom != other.FlagsFrom && FlagsFrom is not null) { FlagsFrom = null; changed = true; }
            return changed;
        }

        public void Forget(Func<Operand, bool> which)
        {
            foreach (var set in Regs) set.RemoveWhere(o => Rests(o, which));
            FlagsOf.RemoveWhere(o => Rests(o, which));
            CarryBits.RemoveWhere(b => which(b.Value));
            if (CarryFrom is var (_, c) && which(c)) CarryFrom = null;
            if (FlagsFrom is var (_, f) && which(f)) FlagsFrom = null;
        }

        /// <summary>Forgets what <paramref name="r"/> holds and was compared with: it changes.</summary>
        public void Change(Reg r)
        {
            Regs[(int)r].Clear();
            // What was worked out from it is no longer what it holds.
            Forget(o => o is Held h && h.Register == r);
            if (r == Reg.A) CarryOfA = false;
            CarryBits.RemoveWhere(b => b.Value is Held h && h.Register == r);
            if (CarryFrom?.Register == r) CarryFrom = null;
            if (FlagsFrom?.Register == r) FlagsFrom = null;
        }

        /// <summary>Forgets everything but <see cref="Decimal"/>, which no value depends on.</summary>
        public void Clear()
        {
            foreach (var set in Regs) set.Clear();
            (Flags, Carry, CarryFrom, FlagsFrom) = (null, null, null, null);
            CarryBits.Clear();
            FlagsOf.Clear();
            Zero = null;
            CarryOfA = false;
        }

        /// <summary>N and Z are now those of <paramref name="values"/>.</summary>
        public void SetFlagsOf(IEnumerable<Operand> values)
        {
            FlagsOf = [.. values.Where(o => o is not Same)];
            Zero = FlagsOf.OfType<Imm>().FirstOrDefault() is { } known ? (known.Value & 0xFF) == 0 : null;
        }
    }

    /// <summary>
    /// "These two registers hold the same value", as left by a transfer, whatever that value is. It stays
    /// in both registers' sets until one of them is changed (which clears its set), so a transfer back
    /// can be removed, also around a loop. It is only ever in the sets of those two registers.
    /// </summary>
    private sealed record Same(Reg First, Reg Second) : Operand;

    /// <summary>
    /// What <paramref name="Base"/> holds plus <paramref name="N"/>, as a byte (V2 fixes 1): X after <c>ldx i / inx</c>. It is known
    /// while the memory (or, for <see cref="Same"/>, the other register) does not change.
    /// </summary>
    private sealed record Plus(Operand Base, int N) : Operand;

    /// <summary>
    /// An element read or written through an index register (<c>lda e,x</c>, <c>sta e,x</c>): known
    /// while neither the register nor the array changes (F5).
    /// </summary>
    private sealed record Element(VarOperand Base, Reg Index) : Operand;

    /// <summary>The element <paramref name="i"/> reads or writes through X or Y, if it can be remembered: ordinary memory, not at a fixed address.</summary>
    private static Element? ElementOf(Instr i) =>
        i.Operand is VarOperand { Variable: var v } b && !v.IsVolatile && v.FixedAddress is null && v.Storage.FixedAddress is null
            ? i.Mode switch { AbsoluteX or ZeroPageX => new Element(b, Reg.X), AbsoluteY or ZeroPageY => new Element(b, Reg.Y), _ => null }
            : null;

    /// <summary>The value <paramref name="i"/> loads or stores, if it can be remembered.</summary>
    private static Operand? Value(Instr i) => Trackable(i) ? i.Operand : ElementOf(i);

    /// <summary>Forgets the elements read through <paramref name="r"/>, which has changed.</summary>
    private static void ForgetIndex(State s, Reg r) => s.Forget(op => op is Element { Index: var x } && x == r);

    /// <summary>The register <paramref name="s"/> names, if it names exactly one of A, X and Y.</summary>
    private static Reg? RegOf(CpuState? s) => (s & CpuState.Registers) switch { CpuState.A => Reg.A, CpuState.X => Reg.X, CpuState.Y => Reg.Y, _ => null };

    // Loads, stores and transfers, from the instruction table.
    private static Reg? Loaded(Mnemonic m) => RegOf(Instructions.Loaded(m));
    private static Reg? Stored(Mnemonic m) => RegOf(Instructions.Stored(m));
    private static (Reg From, Reg To)? Transfer(Mnemonic m) =>
        Instructions.Transfer(m) is { } t ? (RegOf(t.From)!.Value, RegOf(t.To)!.Value) : null;

    /// <summary>An operand whose value can be remembered: an immediate, or a byte of ordinary memory.</summary>
    private static bool Trackable(Instr i) => i.Mode switch
    {
        Immediate => i.Operand is Imm or ImmVarByte or ImmLabelByte,
        Absolute or ZeroPage => i.Operand is VarOperand { Variable.IsVolatile: false },
        _ => false,
    };

    /// <summary>
    /// Forgets what registers know about memory that a write to <paramref name="written"/> may change.
    /// Variables placed by the compiler never overlap within a function's view, except frames of the
    /// functions it calls (they may share memory with each other) and fixed-address variables (which
    /// may overlap each other).
    /// </summary>
    /// <param name="offset">The byte written, for a write to a fixed byte (<c>inc v+1</c> leaves what is known of <c>v</c>); null for an indexed write.</param>
    private static void ForgetWrite(State s, VariableSymbol written, FunctionSymbol function, int? offset = null)
    {
        bool callee = written.Owner is { } o && o != function;
        bool fixedAt = written.FixedAddress is not null;
        if (fixedAt && written.Storage.InOverlayArea)
        {
            // RAM that something else shares, e.g. an overlay's file (spec 8.5): like a write through a pointer.
            s.Forget(op => op is VarOperand or Element or ElementAt);
            return;
        }
        bool Shared(VariableSymbol v) => (callee && v.Owner is { } vo && vo != function) || (fixedAt && v.FixedAddress is not null);
        // An element of the variable may be any of its bytes.
        s.Forget(op => op switch
        {
            VarOperand { Variable: var v, Offset: var at } => (v == written && (offset is null || at == offset)) || Shared(v),
            Element { Base.Variable: var v } => v == written || Shared(v),
            ElementAt { Table.Variable: var v } => v == written || Shared(v),
            _ => false,
        });
    }

    /// <summary>The state after <paramref name="i"/>, given the state before it.</summary>
    private static void Step(State s, Instr i, FunctionSymbol function, bool selfModifying)
    {
        // A call may turn decimal mode on where some assembly does, and plp too.
        if (i.Mnemonic is Sed or Cld) s.Decimal = i.Mnemonic == Sed;
        else if (function.MayBeDecimal && (i.Mnemonic == Plp || ChangesAnything(i))) s.Decimal = true;
        if (selfModifying && FromAsm(i))
        {
            // Assembly that patches its own code (sta .label+1): a later instruction may not be what it says.
            s.Clear();
            return;
        }
        if (ChangesAnything(i))
        {
            // A call may change any register and any ordinary memory. Other instructions of an asm
            // block are followed like compiler-generated ones: they change what AsmEffects says.
            s.Clear();
            return;
        }
        var m = i.Mnemonic;
        if (Loaded(m) is Reg load)
        {
            s.Change(load);
            ForgetIndex(s, load);
            if (Value(i) is { } loaded)
            {
                // An element is known by what its index holds too, which stays true when the index register changes.
                if (loaded is Element { Base: var table, Index: var x })
                    s.Regs[(int)load].UnionWith(s.Regs[(int)x].Where(o => o is not (Same or ElementAt)).Append(new Held(x)).Select(at => new ElementAt(table, at)).ToList());
                if (loaded is not Element { Index: var own } || own != load) s.Regs[(int)load].Add(loaded);
            }
            CopyCarryBits(i.Operand!, new Held(load));
            (s.Flags, s.FlagsFrom) = (load, null);
            s.SetFlagsOf(s.Regs[(int)load].Append(new Held(load)));
            return;
        }
        if (Transfer(m) is var (from, to))
        {
            // The registers now hold the same value, known or not.
            var same = new Same((Reg)Math.Min((int)from, (int)to), (Reg)Math.Max((int)from, (int)to));
            s.Regs[(int)from].Add(same);
            s.Change(to);
            // Other markers are not copied: "A and X are the same" says nothing about the register copied to.
            s.Regs[(int)to].UnionWith(s.Regs[(int)from].Where(o => o is not Same || o == same));
            ForgetIndex(s, to);
            CopyCarryBits(new Held(from), new Held(to));
            (s.Flags, s.FlagsFrom) = (to, null);
            s.SetFlagsOf(s.Regs[(int)to].Append(new Held(to)).Append(new Held(from)));
            return;
        }

        var (_, writes) = Instructions.Effects(m, i.Mode);
        if (writes.HasFlag(CpuState.C)) s.CarryBits = ShiftedOut(s, i);
        // One bit of what A holds, which the carry may be.
        var computed = ComputedInA(s, i);
        bool maskedIsCarry = false;
        if (i is { Mnemonic: And, Mode: Immediate, Operand: Imm { Value: var bit } } && bit is 1 or 0x80)
            maskedIsCarry = CarryIsBitOf(s, Reg.A, bit);
        var use = MemoryUse.Of(i);
        if (use.Writes)
        {
            switch (use.Target)
            {
                case MemoryTarget.Byte:
                    ForgetWrite(s, use.Operand!.Variable, function, use.Operand.Offset);
                    if (Stored(m) is Reg st && Trackable(i))
                    {
                        s.Regs[(int)st].Add(i.Operand!);
                        if (s.FlagsOf.Contains(new Held(st))) s.FlagsOf.Add(i.Operand!);
                        CopyCarryBits(new Held(st), i.Operand!);
                    }
                    break;
                case MemoryTarget.Element:
                    // An indexed write changes only the array (an index outside it is not supported,
                    // provisional); fixed-address arrays may overlap other fixed-address variables.
                    ForgetWrite(s, use.Operand!.Variable, function);
                    if (Stored(m) is Reg st2 && ElementOf(i) is { } element) s.Regs[(int)st2].Add(element);
                    break;
                default:
                    // Through a pointer, at a fixed numeric address, or into code: any memory may change.
                    s.Forget(op => op is VarOperand or Element or ElementAt);
                    break;
            }
        }

        foreach (var (reg, flag) in new[] { (Reg.A, CpuState.A), (Reg.X, CpuState.X), (Reg.Y, CpuState.Y) })
        {
            if (!writes.HasFlag(flag)) continue;
            // inx / dex / iny / dey keep a known immediate known.
            int delta = m is Inx or Iny ? 1 : m is Dex or Dey ? -1 : 0;
            // And a copy of memory is then that memory plus 1.
            List<Operand> known = delta == 0 ? [] : [.. s.Regs[(int)reg].Select(o => o switch
            {
                Imm c => new Imm((c.Value + delta) & 0xFF),
                Same or ImmVarByte or ImmLabelByte => (Operand?)null,
                _ => Added(o, delta),
            }).OfType<Operand>()];
            s.Change(reg);
            ForgetIndex(s, reg);
            s.Regs[(int)reg].UnionWith(known.Where(o => !Rests(o, b => b is Element { Index: var x } && x == reg || b is Held h && h.Register == reg)));
        }
        s.Regs[(int)Reg.A].UnionWith(computed);
        if (writes.HasFlag(CpuState.C)) s.CarryOfA = i is { Mnemonic: Asl or Lsr, Mode: Accumulator };
        if (maskedIsCarry) s.CarryBits.Add(new(new Held(Reg.A), AnyBit));
        // N and Z come from the one register the instruction writes (none: cmp, bit, plp, a shift in memory).
        var compared = Compared(m) is Reg c && Value(i) is { } with ? (c, with) : ((Reg, Operand)?)null;
        if (s.Decimal && m is (Adc or Sbc))
        {
            // Z is that of the binary sum, on an NMOS 6502.
            (s.Flags, s.FlagsFrom) = (null, null);
            s.SetFlagsOf([]);
        }
        else if (writes.HasFlag(CpuState.Z))
        {
            (s.Flags, s.FlagsFrom) = (RegOf(writes), compared);
            s.SetFlagsOf(RegOf(writes) is Reg written ? s.Regs[(int)written].Append(new Held(written))
                : m is Inc or Dec or Asl or Lsr or Rol or Ror && Value(i) is { } changed ? [changed] : []);
        }
        if (writes.HasFlag(CpuState.C))
            (s.Carry, s.CarryFrom) = (m == Sec || compared?.Item2 is Imm { Value: 0 } ? true : m == Clc ? false : null, compared);

        // The value goes on into another place, where the carry is the same bit of it.
        void CopyCarryBits(Operand from, Operand to)
        {
            if (s.CarryBits.Count == 0) return;
            foreach (var b in s.CarryBits.Where(b => b.Value == from).ToList()) s.CarryBits.Add(b with { Value = to });
        }
    }

    /// <summary>The register that <c>cmp</c>, <c>cpx</c> or <c>cpy</c> compares, or null.</summary>
    private static Reg? Compared(Mnemonic m) => m switch { Cmp => Reg.A, Cpx => Reg.X, Cpy => Reg.Y, _ => null };

    /// <summary>
    /// The state where Z is set: the register N and Z were set from is 0 (after <c>iny / bne loop</c>
    /// falls through, Y is 0), or the two values of a compare are equal, and its carry is set.
    /// </summary>
    private static State IsZero(State s)
    {
        var z = s.Copy();
        z.Zero = true;
        if (s.Flags is Reg f) z.Regs[(int)f].Add(new Imm(0));
        foreach (var held in s.FlagsOf.OfType<Held>()) z.Regs[(int)held.Register].Add(new Imm(0));
        if (s.FlagsFrom is var (r, value))
        {
            z.Regs[(int)r].Add(value);
            if (s.CarryFrom == s.FlagsFrom) z.Carry = true;
        }
        return z;
    }

    /// <summary>The state where Z is clear.</summary>
    private static State IsNotZero(State s)
    {
        var known = s.Copy();
        known.Zero = false;
        return known;
    }

    /// <summary>The state where the carry is known to be <paramref name="set"/>: where a branch on it went.</summary>
    private static State CarryIs(State s, bool set)
    {
        var known = s.Copy();
        known.Carry = set;
        return known;
    }

    /// <summary>An asm instruction writes to a code label, so it changes the code itself (or another function patches this one).</summary>
    private static bool SelfModifying(List<AsmItem> code, FunctionSymbol function) =>
        function.CodePatched || code.Any(item => item is Instr { AsmPos: not null, Operand: LabelOperand } w && MemoryUse.Of(w).Writes);

    /// <summary>The state before each item, from the start of the function and every jump into a label.</summary>
    private static State?[] Analyse(List<AsmItem> code, FunctionSymbol function)
    {
        bool selfModifying = SelfModifying(code, function);
        var positions = Positions(code);
        var unknown = UnknownEntries(code);
        var before = new State?[code.Count + 1];
        before[0] = new State { Decimal = function.MayBeDecimal };
        bool decimalInside = function.MayBeDecimal || code.Any(i => i is Instr { Mnemonic: Sed });
        foreach (var l in unknown)
            if (positions.TryGetValue(l, out int p)) before[p] = new State { Decimal = decimalInside };

        var work = new Stack<int>();
        void Join(int k, State s)
        {
            if (before[k] is null) { before[k] = s.Copy(); work.Push(k); }
            else if (before[k]!.Meet(s)) work.Push(k);
        }
        for (int k = 0; k < code.Count; k++) if (before[k] is not null) work.Push(k);
        while (work.Count > 0)
        {
            int k = work.Pop();
            if (k >= code.Count) continue;
            var s = before[k]!.Copy();
            if (code[k] is LabelDef d && unknown.Contains(d.Label)) s.Clear();
            if (code[k] is Instr i)
            {
                Step(s, i, function, selfModifying);
                // A branch on Z: where it goes with Z set, the register N and Z came from is 0. On C: the carry.
                var row = Instructions.Of(i.Mnemonic);
                bool onZero = row is { Flow: Flow.Branch, Condition: CpuState.Z }, onCarry = row is { Flow: Flow.Branch, Condition: CpuState.C };
                if (ExitsOf(code, k, positions).Inside is int tp) Join(tp, onZero ? row.WhenSet ? IsZero(s) : IsNotZero(s) : onCarry ? CarryIs(s, row.WhenSet) : s);
                if (onZero) s = row.WhenSet ? IsNotZero(s) : IsZero(s);
                if (onCarry) s = CarryIs(s, !row.WhenSet);
            }
            if (FallsThrough(code[k])) Join(k + 1, s);
        }
        return before;
    }

    /// <summary>
    /// True if N or Z may be read after item <paramref name="k"/> before something sets both. Follows
    /// jumps and both ways of a branch; gives up (true) on anything it cannot follow, and after a
    /// fixed number of steps.
    /// </summary>
    private static bool NzLiveAfter(List<AsmItem> code, int k, FunctionSymbol function, Dictionary<Label, int> positions, int branchAt = -1) =>
        FlagsLiveAfter(code, k, function, positions, CpuState.N | CpuState.Z, branchAt);

    /// <summary>As <see cref="NzLiveAfter"/>, for any of <paramref name="flags"/>: true if one may be read before something sets them all.</summary>
    /// <param name="branchAt">A branch that is to test another flag: what it reads does not count, only what follows it both ways.</param>
    private static bool FlagsLiveAfter(List<AsmItem> code, int k, FunctionSymbol function, Dictionary<Label, int> positions, CpuState flags, int branchAt = -1)
    {
        // A bool returned in a flag (-> bool using zero, a bool in the carry) is read after rts.
        bool returnsInNz = function.ReturnRegister switch
        {
            Register.Zero or Register.Negative => (flags & (CpuState.N | CpuState.Z)) != 0,
            Register.Carry => flags.HasFlag(CpuState.C),
            Register.Overflow => flags.HasFlag(CpuState.V),
            _ => false,
        };
        var visited = new HashSet<int>();
        var paths = new Stack<int>();
        paths.Push(k + 1);
        int steps = 0;
        while (paths.Count > 0)
        {
            for (int j = paths.Pop(); j < code.Count; j++)
            {
                if (!visited.Add(j)) break;
                if (++steps > 200) return true;
                if (code[j] is LabelTable or DataBytes) return true;
                if (code[j] is not Instr i) continue;
                // A call and rti set N and Z (the callee, the flags pulled).
                var (reads, writes) = Instructions.Effects(i.Mnemonic, i.Mode);
                if ((reads & flags) != 0 && j != branchAt) return true;
                // A routine at an address may take the carry as a fixed input (spec 6.6), which the instruction does not say.
                if (flags.HasFlag(CpuState.C) && i is { Mnemonic: Jsr or Mnemonic.Jmp, Mode: Absolute, Operand: AddrOperand }) return true;
                if ((writes & flags) == flags) break;
                // So does a routine that never returns, entered with jmp (spec 6.6).
                if (EntersFunction(i)) break;
                var exits = ExitsOf(code, j, positions);
                if (exits.Elsewhere) return true;
                if (exits.Returns)
                {
                    // The caller reads N and Z of a bool returned in them; a jump table's dispatch enters an arm.
                    if (FromAsm(i) || returnsInNz) return true;
                    foreach (var l in UnknownEntries(code)) if (positions.TryGetValue(l, out int u)) paths.Push(u);
                    break;
                }
                if (exits.Inside is int at)
                {
                    if (!exits.Next) { j = at - 1; continue; }
                    paths.Push(at);
                }
            }
        }
        return false;
    }

    /// <summary>The compiler's <c>jmp</c> to a function or a routine at an address: a call of one that never returns. Only a routine at an address can take a flag, the carry.</summary>
    private static bool EntersFunction(Instr i) =>
        i is { Mnemonic: Mnemonic.Jmp, Mode: Absolute, AsmPos: null, Operand: AddrOperand or LabelOperand { Label.IsFunction: true } };

    /// <summary>
    /// Removes loads, stores, transfers, compares, <c>sec</c> and <c>clc</c> that change nothing: the register, the memory or the
    /// flag already holds the value, also past a branch (V2 fixes 2). Flags that an instruction sets must already be
    /// right, or not be needed. Returns true if anything was removed; the caller analyses again until nothing is.
    /// </summary>
    /// <remarks>
    /// One analysis serves many removals (review M7, finding 2: one removal per analysis made the time grow with the
    /// cube of the function's size), so no removal may rest on a flag that another one changes. Hence two passes: the
    /// first removes only what sets flags nobody needs, and trusts no flag; the second, when the first finds nothing,
    /// removes only what changes no register and no flag at all. A compare with one flag right and the others not needed
    /// is removed on its own, last.
    /// </remarks>
    private static bool RemoveRedundant(List<AsmItem> code, FunctionSymbol function)
    {
        var positions = Positions(code);
        var before = Analyse(code, function);
        return RemoveRedundant(code, function, before, positions, trustFlags: false)
            || RemoveRedundant(code, function, before, positions, trustFlags: true)
            || RemoveCompare(code, function, before, positions);
    }

    /// <param name="trustFlags">Remove what leaves the flags as they are; false: what sets only flags that nobody needs.</param>
    private static bool RemoveRedundant(List<AsmItem> code, FunctionSymbol function, State?[] before, Dictionary<Label, int> positions, bool trustFlags)
    {
        var kept = new List<AsmItem>(code.Count);
        bool replaced = false;
        for (int k = 0; k < code.Count; k++)
        {
            if (code[k] is not Instr i || FromAsm(i) || before[k] is not { } s)
            {
                kept.Add(code[k]);
                continue;
            }
            // The value is there already; N and Z are then right, or not needed.
            HashSet<Operand>? value = null;
            bool same = false;
            if (Loaded(i.Mnemonic) is Reg load && Value(i) is { } loaded)
                (same, value) = (s.Regs[(int)load].Contains(loaded), [loaded]);
            else if (Transfer(i.Mnemonic) is var (from, to))
                (same, value) = (s.Regs[(int)from].Overlaps(s.Regs[(int)to]), s.Regs[(int)from]);
            else if (Stored(i.Mnemonic) is Reg st && Value(i) is { } stored)
                same = s.Regs[(int)st].Contains(stored);
            if (same)
            {
                bool right = value is null || s.Flags is Reg f && s.Regs[(int)f].Overlaps(value) || s.FlagsOf.Overlaps(value);
                if (trustFlags ? right : value is null || !NzLiveAfter(code, k, function, positions)) continue;
                if (right) { kept.Add(i); continue; }
            }
            else if (trustFlags && (i.Mnemonic == Sec && s.Carry == true || i.Mnemonic == Clc && s.Carry == false || CompareIsDone(i, s) is (true, true)))
                continue;
            if (Shorter(i, s) is { } shorter) { kept.Add(shorter); replaced = true; }
            else kept.Add(i);
        }
        if (kept.Count == code.Count && !replaced) return false;
        code.Clear();
        code.AddRange(kept);
        return true;
    }

    /// <summary>For a compare: whether the carry, and N and Z, are already what it gives. Null for anything else.</summary>
    private static (bool Carry, bool Nz)? CompareIsDone(Instr i, State s)
    {
        if (Compared(i.Mnemonic) is not Reg r || Value(i) is not { } value) return null;
        bool zero = value is Imm { Value: 0 };
        return (s.CarryFrom == (r, value) || zero && s.Carry == true, s.FlagsFrom == (r, value) || zero && (s.Flags == r || s.FlagsOf.Contains(new Held(r)) || s.FlagsOf.Overlaps(s.Regs[(int)r])));
    }

    /// <summary>One compare whose flags are each already right or not needed. True if one was removed.</summary>
    private static bool RemoveCompare(List<AsmItem> code, FunctionSymbol function, State?[] before, Dictionary<Label, int> positions)
    {
        for (int k = 0; k < code.Count; k++)
        {
            if (code[k] is not Instr { AsmPos: null } i || before[k] is not { } s || CompareIsDone(i, s) is not var (carry, nz)
                || !carry && FlagsLiveAfter(code, k, function, positions, CpuState.C)
                || !nz && NzLiveAfter(code, k, function, positions)) continue;
            code.RemoveAt(k);
            return true;
        }
        return false;
    }

    /// <summary>
    /// A load of memory that A already holds, there only for N and Z (<c>if v == 5 { } else if v != 0 { }</c>): <c>tax</c> or <c>tay</c>
    /// where that register is free, else <c>ora #0</c>, which take 2 cycles and no address. After the other changes, which
    /// may use what X and Y hold. An interrupt handler saves each register it changes, so it only takes one it changes
    /// already. True if one was changed (one at a time, since <c>tax</c> changes X).
    /// </summary>
    private static bool TestHeldValue(List<AsmItem> code, FunctionSymbol function)
    {
        var before = Analyse(code, function);
        CpuState[]? live = null;
        var unused = function.IsInterrupt && !function.IsPart
            ? ~code.OfType<Instr>().Aggregate(CpuState.None, (w, i) => w | Instructions.Effects(i.Mnemonic, i.Mode).Writes) : CpuState.None;
        bool Free(int k, CpuState r) => ((live![k + 1] | unused) & r) == 0;
        for (int k = 0; k < code.Count; k++)
        {
            if (code[k] is not Instr { Mnemonic: Lda, AsmPos: null } i || i.Mode == Immediate || Value(i) is not { } value
                || before[k] is not { } s || !s.Regs[(int)Reg.A].Contains(value)) continue;
            live ??= RegistersLive(code, function, Positions(code));
            code[k] = Free(k, CpuState.X) ? new Instr(Tax) : Free(k, CpuState.Y) ? new Instr(Tay) : new Instr(Ora, Immediate, new Imm(0));
            return true;
        }
        return false;
    }

    /// <summary>
    /// A one-byte instruction that loads the same value and sets N and Z the same way, or null:
    /// <c>lda v</c> as <c>txa</c> when X holds v (also <c>tya</c>, <c>tax</c>, <c>tay</c>), and
    /// <c>ldy #c</c> as <c>iny</c> when Y holds c - 1 (<c>dey</c> for c + 1; also X).
    /// </summary>
    private static Instr? Shorter(Instr i, State s)
    {
        if (Loaded(i.Mnemonic) is not Reg load || Value(i) is not { } op) return null;
        Mnemonic? transfer = load switch
        {
            Reg.A when s.Regs[(int)Reg.X].Contains(op) => Txa,
            Reg.A when s.Regs[(int)Reg.Y].Contains(op) => Tya,
            Reg.X when s.Regs[(int)Reg.A].Contains(op) => Tax,
            Reg.Y when s.Regs[(int)Reg.A].Contains(op) => Tay,
            _ => null,
        };
        if (transfer is { } t) return new Instr(t);
        if (load != Reg.A && op is Imm { Value: var c })
        {
            var held = s.Regs[(int)load];
            if (held.Contains(new Imm((c - 1) & 0xFF))) return new Instr(load == Reg.X ? Inx : Iny);
            if (held.Contains(new Imm((c + 1) & 0xFF))) return new Instr(load == Reg.X ? Dex : Dey);
        }
        return null;
    }

    // ---------- Bit test and shift ----------

    /// <summary>The index of the next instruction or label at or after <paramref name="k"/>, skipping comments and source lines.</summary>
    private static int NextReal(List<AsmItem> code, int k)
    {
        while (k < code.Count && code[k] is Comment or SourceLine) k++;
        return k;
    }

    private static int PreviousReal(List<AsmItem> code, int k)
    {
        while (k >= 0 && code[k] is Comment or SourceLine) k--;
        return k;
    }

    /// <summary>
    /// <c>bpl else</c>, with N from A, followed on both paths by <c>asl a</c> (or <c>lda x</c> / <c>asl a</c>, where A
    /// already holds x): the shift tests bit 7 itself. The two shifts become one, before the branch,
    /// and the branch tests the carry (<c>asl a</c> / <c>bcc else</c>). Every register and flag has the
    /// value it had after the shifts it replaces. For <c>if x &amp; $80 != 0 { x = x &lt;&lt; 1 ... } else { x = x &lt;&lt; 1 }</c> (CRC loops).
    /// </summary>
    private static bool FoldShiftTests(List<AsmItem> code, FunctionSymbol function)
    {
        var positions = new Dictionary<Label, int>();
        var references = new Dictionary<Label, int>();
        for (int k = 0; k < code.Count; k++)
        {
            if (code[k] is LabelDef d) positions[d.Label] = k;
            if (code[k] is Instr i && Target(i) is { } t) references[t] = references.GetValueOrDefault(t) + 1;
        }
        var unknown = UnknownEntries(code);
        State?[]? before = null;

        for (int k = 0; k < code.Count; k++)
        {
            if (code[k] is not Instr { Mnemonic: Bpl or Bmi } branch || FromAsm(branch)) continue;
            if (Target(branch) is not { } label || references[label] != 1 || unknown.Contains(label) || !positions.TryGetValue(label, out int p)) continue;

            // The first path must not run on into the label, or the second shift would be needed there.
            int before2 = PreviousReal(code, p - 1);
            if (before2 < 0 || code[before2] is not Instr last || FallsThrough(last)) continue;
            before ??= Analyse(code, function);
            // N is that of A, whatever A holds; a load of it again, where one is left, goes too.
            if (before[k] is not { Flags: Reg.A } state || ShiftAt(k + 1, state) is not var (l1, a1) || ShiftAt(p + 1, state) is not var (l2, a2)) continue;

            code[k] = new Instr(branch.Mnemonic == Bpl ? Bcc : Bcs, branch.Mode, branch.Operand);
            var removed = new[] { a2, l2, a1, l1 }.Where(r => r >= 0).OrderByDescending(r => r).ToList();
            foreach (int remove in removed) code.RemoveAt(remove);
            // Before the branch, which has moved back where its label is before it.
            code.Insert(k - removed.Count(r => r < k), new Instr(Asl, Accumulator));
            return true;
        }
        return false;

        // asl a at j, or after a load of what A holds there: the places of the load (or -1) and the asl.
        (int Load, int Shift)? ShiftAt(int j, State state)
        {
            int load = -1;
            j = NextReal(code, j);
            if (j < code.Count && code[j] is Instr { Mnemonic: Lda, AsmPos: null } l && Trackable(l) && state.Regs[(int)Reg.A].Contains(l.Operand!))
                (load, j) = (j, NextReal(code, j + 1));
            return j < code.Count && code[j] is Instr { Mnemonic: Asl, Mode: Accumulator, AsmPos: null } ? (load, j) : null;
        }
    }

    // ---------- Flags ----------

    /// <summary>
    /// <c>inc</c>, <c>dec</c>, <c>lsr</c> or <c>asl</c> of a byte in memory, then a load of the same byte that is there only for N and Z
    /// (the register it loads is not read after it): the load goes, since the first instruction
    /// set N and Z for the same value (spec 11: <c>x -= 1</c> then <c>if x == 0</c> is <c>dec x / bne skip</c>).
    /// Not for volatile memory, which covers hardware (the platform's volatile areas); a fixed address outside
    /// them is ordinary memory (spec 4), such as a table at <c>@ $C600</c>. Returns true if a load was removed.
    /// </summary>
    private static bool ReuseIncDecFlags(List<AsmItem> code, FunctionSymbol function)
    {
        Dictionary<Label, int>? positions = null;
        CpuState[]? live = null;
        for (int k = 0; k < code.Count; k++)
        {
            if (code[k] is not Instr { Mnemonic: Inc or Dec or Lsr or Asl, AsmPos: null } step || step.Mode == Accumulator
                || step.Operand is not VarOperand { Variable.IsVolatile: false })
                continue;
            int j = NextReal(code, k + 1);
            if (j >= code.Count || code[j] is not Instr { AsmPos: null } load || Loaded(load.Mnemonic) is not Reg r
                || load.Mode != step.Mode || load.Operand != step.Operand)
                continue;
            positions ??= Positions(code);
            live ??= RegistersLive(code, function, positions);
            if ((live[j + 1] & Flag(r)) != 0) continue;
            code.RemoveAt(j);
            return true;
        }
        return false;
    }

    /// <summary>
    /// <c>lda #0 / rol a / beq else</c>: a bool in the carry made 0 or 1 only to be tested (<c>if f()</c>
    /// through a bool variable held in A). When A, the carry, N and Z are not read on either path after
    /// the branch, the three become <c>bcc else</c> (<c>bne</c>: <c>bcs</c>). Returns true if any changed.
    /// </summary>
    private static bool TestCarryDirectly(List<AsmItem> code, FunctionSymbol function)
    {
        const CpuState flags = CpuState.C | CpuState.N | CpuState.Z;
        for (int k = 0; k < code.Count; k++)
        {
            if (code[k] is not Instr { Mnemonic: Lda, Mode: Immediate, Operand: Imm { Value: 0 }, AsmPos: null }) continue;
            int r = NextReal(code, k + 1);
            if (r >= code.Count || code[r] is not Instr { Mnemonic: Rol, Mode: Accumulator, AsmPos: null }) continue;
            int b = NextReal(code, r + 1);
            if (b >= code.Count || code[b] is not Instr { Mnemonic: Beq or Bne, AsmPos: null } branch
                || Target(branch) is not { } label) continue;
            var positions = Positions(code);
            if (!positions.TryGetValue(label, out int at)
                || (RegistersLive(code, function, positions)[b] & CpuState.A) != 0
                || FlagsLiveAfter(code, b, function, positions, flags) || FlagsLiveAfter(code, at, function, positions, flags))
                continue;
            code[b] = new Instr(branch.Mnemonic == Beq ? Bcc : Bcs, branch.Mode, branch.Operand);
            code.RemoveAt(r);
            code.RemoveAt(k);
            return true;
        }
        return false;
    }

    /// <summary>
    /// A transfer (<c>tax</c>, <c>tay</c>, <c>txa</c>, <c>tya</c>) whose register and N and Z are not read
    /// after it: a parameter moved on entry to X that the code read from A after all. Returns true if
    /// any was removed.
    /// </summary>
    private static bool RemoveDeadTransfers(List<AsmItem> code, FunctionSymbol function)
    {
        Dictionary<Label, int>? positions = null;
        CpuState[]? live = null;
        for (int k = 0; k < code.Count; k++)
        {
            if (code[k] is not Instr { Mnemonic: Tax or Tay or Txa or Tya, AsmPos: null } i || Transfer(i.Mnemonic) is not var (_, to)) continue;
            positions ??= Positions(code);
            live ??= RegistersLive(code, function, positions);
            if ((live[k + 1] & Flag(to)) != 0 || NzLiveAfter(code, k, function, positions)) continue;
            code.RemoveAt(k);
            return true;
        }
        return false;
    }
}
