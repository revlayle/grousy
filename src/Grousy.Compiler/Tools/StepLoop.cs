using System.Text;
using Grousy.Cpu;

namespace Grousy.Compiler.Tools;

/// <summary>A bus that raises IRQs itself (the tests' <c>C64Chips</c>): <see cref="StepLoop"/> asks it before each instruction.</summary>
internal interface IIrqSource
{
    /// <summary>True while the IRQ line is held; the CPU takes it when interrupts are allowed.</summary>
    bool IrqPending();
}

/// <summary>A bus that raises NMIs itself (the tests' <c>AtariChips</c>, <c>NesChips</c>): <see cref="StepLoop"/> asks it before each instruction.</summary>
internal interface INmiSource
{
    /// <summary>True once for each NMI: the CPU takes it at once.</summary>
    bool NmiPending();
}

/// <summary>Why a <see cref="StepLoop"/> run stopped.</summary>
internal enum StepStop
{
    /// <summary>The program reached its halt address: main returned.</summary>
    Halted,
    /// <summary>The <see cref="StepLoop.Until"/> condition was met.</summary>
    Until,
    /// <summary>The cycle limit was reached.</summary>
    Cycles,
    /// <summary>A stand-in for a ROM routine stopped the run (<see cref="StepLoop.Why"/>).</summary>
    StandIn,
    /// <summary>The run reached a ROM address that has no stand-in.</summary>
    Rom,
    /// <summary>A <c>brk</c>, on a machine that does not run it.</summary>
    Brk,
    /// <summary>An indexed match value outside its span: its jump goes to an address no one chose.</summary>
    Index,
    /// <summary>An undocumented opcode.</summary>
    Illegal,
}

/// <summary>
/// Runs the CPU on a machine, instruction by instruction, until the program halts or a stop condition: the one step loop of
/// <c>grousy run</c> and <c>grousy bench</c> (<see cref="Runner"/>) and of the tests' runs (review architecture-solid 3).
/// Each step: the interrupts the machine's chips or the IRQ timer raise; a test's trap or a stand-in for a ROM routine
/// in place of the routine (returning as <c>rts</c> would); the index check; the instruction; the machine's work after it.
/// What a caller does not use is null or off, so that it costs a test of a field on each step and no call.
/// </summary>
internal sealed class StepLoop(Machine machine, Cpu6502 cpu, Ram ram, int haltAddress)
{
    /// <summary>The run stops before an instruction once the CPU's cycles reach this (<c>grousy run</c>'s limit).</summary>
    public long MaxCycles { get; init; } = long.MaxValue;
    /// <summary>The run stops right after an instruction that takes the CPU's cycles past this (the tests' limit).</summary>
    public long LimitAfterStep { get; init; } = long.MaxValue;
    /// <summary>Stops the run before the next instruction when it returns true; null for none.</summary>
    public Func<bool>? Until { get; init; }
    /// <summary>A bus that raises IRQs (a chip), asked before each instruction; null for none.</summary>
    public IIrqSource? IrqSource { get; init; }
    /// <summary>A bus that raises NMIs (a chip), asked before each instruction; null for none.</summary>
    public INmiSource? NmiSource { get; init; }
    /// <summary>If above 0, an IRQ is raised this many cycles after the last one was taken (<c>--irq</c>), held until the CPU takes it.</summary>
    public long IrqEvery { get; init; }
    /// <summary>A test's stand-ins for ROM routines by address, run in place of the routine before any of the machine's; null for none.</summary>
    public IReadOnlyDictionary<int, Action>? Traps { get; init; }
    /// <summary>Call the machine's stand-ins wherever the CPU reaches one (the tests' runs); see also <see cref="Rom"/>.</summary>
    public bool StandIns { get; init; }
    /// <summary>
    /// <c>grousy run</c>'s ROM: the platform's ROM areas less the program's sections. Reaching an address there calls the
    /// machine's stand-in for it, or stops the run. Null: the ROM is not checked (the tests' runs).
    /// </summary>
    public ((int First, int Last)[] Areas, (int First, int End)[] Program)? Rom { get; init; }
    /// <summary>Stop at a <c>brk</c> unless the machine runs it (<see cref="Machine.RunsBrk"/>), and at an undocumented opcode.</summary>
    public bool StopOnBadCode { get; init; }
    /// <summary>The index check (M20), asked before each instruction; null for none.</summary>
    public IndexChecker? Checker { get; init; }
    /// <summary><c>grousy run</c>'s cycles by place and by function; null when not counted.</summary>
    public RunTimes? Times { get; init; }
    /// <summary>Text the stand-ins print.</summary>
    public StringBuilder Output { get; init; } = new();

    /// <summary>The interrupts the CPU took: the IRQ timer's, the chips' IRQs and NMIs, and the machine's (the NES's NMI).</summary>
    public int Interrupts { get; private set; }
    /// <summary>Why the stand-in stopped the run (<see cref="StepStop.StandIn"/>).</summary>
    public string? Why { get; private set; }
    /// <summary>The undocumented opcode and its address (<see cref="StepStop.Illegal"/>).</summary>
    public IllegalOpcodeException? Illegal { get; private set; }

    /// <summary>Runs until the program halts or a stop condition; returns which.</summary>
    public StepStop Run()
    {
        // The loop reads locals, not fields: this is the emulator's inner loop (rule 4 of the architecture review's brief).
        var (m, c, r, halt) = (machine, cpu, ram, haltAddress);
        var (until, nmis, irqs, traps, checker, times) = (Until, NmiSource, IrqSource, Traps, Checker, Times);
        var (maxCycles, limitAfterStep, irqEvery, standIns, stopOnBadCode) = (MaxCycles, LimitAfterStep, IrqEvery, StandIns, StopOnBadCode);
        var romAreas = Rom?.Areas;
        var program = Rom?.Program;
        long nextIrq = irqEvery;
        while (true)
        {
            if (c.PC == halt) return StepStop.Halted;
            if (until is not null && until()) return StepStop.Until;
            if (c.Cycles >= maxCycles) return StepStop.Cycles;
            // A chip's NMI (the tests' AtariChips: vertical blank and display-list interrupts), taken whatever I is.
            if (nmis is not null && nmis.NmiPending())
            {
                c.Nmi();
                Interrupts++;
            }
            // A chip's IRQ (the tests' C64Chips: the raster interrupt), held until the program acknowledges it.
            if (irqs is not null && irqs.IrqPending() && c.Irq()) Interrupts++;
            if (irqEvery > 0 && c.Cycles >= nextIrq && m.TakesIrq(r))
            {
                long beforeIrq = c.Cycles;
                // The IRQ line stays raised until the CPU takes it, as a VIC-II raster interrupt does.
                if (c.Irq())
                {
                    Interrupts++;
                    times?.Interrupted(c.Cycles - beforeIrq, c.PC);
                    nextIrq = c.Cycles + irqEvery;
                }
            }
            int pc = c.PC;
            if (traps is not null && traps.TryGetValue(pc, out var trap))
            {
                trap();
                ReturnFromRoutine();
                continue;
            }
            bool inRom = romAreas is not null && InRom(romAreas, program!, pc);
            if (inRom || standIns)
            {
                if (m.Has(pc))
                {
                    if (m.Call(pc, c, r, Output) is { } why) { Why = why; return StepStop.StandIn; }
                    ReturnFromRoutine();
                    times?.Calls.Left();
                    times?.Calls.Jumped(c.PC);
                    continue;
                }
                if (inRom) return StepStop.Rom;
            }
            byte opcode = 0;
            if (stopOnBadCode || times is not null)
            {
                opcode = m.Peek(r, pc);
                if (stopOnBadCode && opcode == 0x00 && !m.RunsBrk) return StepStop.Brk;
            }
            times?.Before(pc, c.Cycles);
            if (checker is not null && checker.Before(c)) return StepStop.Index;
            long before = c.Cycles;
            int place = times is null ? 0 : m.PlaceOf(pc);
            try { c.Step(); }
            catch (IllegalOpcodeException e) when (stopOnBadCode)
            {
                Illegal = e;
                return StepStop.Illegal;
            }
            long beforeNmi = c.Cycles;
            bool interrupted = m.AfterStep(c);
            if (interrupted) Interrupts++;
            if (times is not null)
            {
                // The instruction's cycles; an NMI the NES takes after it is counted apart.
                times.Profile.Add(place, beforeNmi - before);
                times.Profile.InterruptCycles += c.Cycles - beforeNmi;
                if (interrupted) times.Calls.Entered(c.PC);
                if (opcode is 0x20 or 0x00) times.Calls.Entered(c.PC);   // jsr, or brk into the IRQ handler
                times.Calls.Left();
                // jmp, a call in last place (spec 11) or of a routine that never returns; or on into the function placed next,
                // from its caller's last instruction or from the routine that instruction called.
                if (opcode is 0x4C or 0x60 || opcode is not (0x20 or 0x00 or 0x40) && (uint)(c.PC - pc - 1) < 3) times.Calls.Jumped(c.PC);
            }
            if (c.Cycles > limitAfterStep) return StepStop.Cycles;
        }
    }

    /// <summary>Returns from a routine a stand-in or trap did the work of, as <c>rts</c> would.</summary>
    private void ReturnFromRoutine()
    {
        ushort low = ram.Bytes[0x100 + (byte)(cpu.SP + 1)], high = ram.Bytes[0x100 + (byte)(cpu.SP + 2)];
        cpu.SP += 2;
        cpu.PC = (ushort)((high << 8 | low) + 1);
    }

    private static bool InRom((int First, int Last)[] areas, (int First, int End)[] program, int pc)
    {
        for (int i = 0; i < areas.Length; i++)
            if (pc >= areas[i].First && pc <= areas[i].Last)
            {
                for (int j = 0; j < program.Length; j++)
                    if (pc >= program[j].First && pc < program[j].End) return false;
                return true;
            }
        return false;
    }
}
