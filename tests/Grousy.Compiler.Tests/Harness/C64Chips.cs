using Grousy.Cpu;

namespace Grousy.Compiler.Tests;

/// <summary>A bus that raises IRQs itself: <see cref="Run"/> asks it before each instruction.</summary>
public interface IIrqSource
{
    /// <summary>True while the IRQ line is held; the CPU takes it when interrupts are allowed.</summary>
    bool IrqPending();
}

/// <summary>
/// What a C64 game's run needs from the chips that <c>grousy run</c>'s machine leaves as plain RAM, on one clock, the
/// CPU's cycles (PAL: 63 cycles a line, 312 lines a frame, frame 0 starting at cycle 0):
/// <list type="bullet">
/// <item>The VIC-II's raster line, <c>$D012</c> and bit 8 in <c>$D011</c>, so a wait for a raster line ends.</item>
/// <item>Its raster interrupt: when the line reaches the compare line the program wrote (<c>$D012</c>, bit 8 from
/// <c>$D011</c>) the interrupt is latched, and while the raster interrupt is enabled (<c>$D01A</c> bit 0) the IRQ line
/// is held until the program acknowledges it by writing bit 0 of <c>$D019</c>. The enable starts clear, as after the
/// KERNAL's reset (the run's memory starts with seeded bytes), so no IRQ comes before the program enables it (the
/// KERNAL's CIA timer interrupt is not modelled).</item>
/// <item>CIA 1's ports as a joystick in port 2 and no keys. Port A reads what the program drives (its keyboard
/// row selection) ANDed with the joystick, which pulls its lines low, so the joystick is held through a keyboard
/// scan (smashy smashy's gap 2); port B reads no keys, which a joystick in port 2 does not touch.</item>
/// </list>
/// With <c>exact</c>, for raster timing (roadmap "C64 stable raster"), the cycles within a line count too, cycle 0
/// of a line being the VIC-II's cycle 1:
/// <list type="bullet">
/// <item>Bad lines: on a line from <c>$30</c> to <c>$F7</c> whose low 3 bits are <c>$D011</c>'s vertical scroll, with
/// the screen on (<c>$D011</c> bit 4), the VIC-II stops the CPU at its first read from cycle 11 (the VIC-II's 12;
/// writes go on for 3 cycles) until cycle 54 (its 55), so the CPU loses 40 to 43 cycles.</item>
/// <item>The interrupt is taken as the 6502 takes it: the CPU looks at the IRQ line in an instruction's next-to-last
/// cycle, so an interrupt that comes later waits for the next instruction too; after <c>cli</c> or <c>plp</c> it
/// waits for one more instruction, since the look came before the flag changed. The raster interrupt comes in
/// cycle 0 of its line (cycle 1 on line 0).</item>
/// <item>A <c>$D012</c> read sees the line of the cycle it happens in (<see cref="Cpu6502.BusCycle"/>), and every
/// write to the VIC-II's registers is logged with its cycle (<see cref="Stores"/>).</item>
/// </list>
/// Sprites' DMA is not modelled.
/// </summary>
/// <param name="joystick">The joystick bits held in a frame (1 = up, 2 = down, 4 = left, 8 = right, 16 = fire).</param>
public sealed class C64Chips(IBus inner, Func<long, byte> joystick, bool exact = false) : IBus, IIrqSource
{
    public const int FrameCycles = 63 * 312;

    /// <summary>With <c>exact</c>: the writes to the VIC-II's registers (<c>$D000-$D03F</c>), with their cycles.</summary>
    public List<(long Cycle, ushort Address, byte Value)> Stores { get; } = [];

    /// <summary>The line of the frame and the cycle within the line (0-62) of a cycle of the run.</summary>
    public static (int Line, int Cycle) Beam(long cycle) => ((int)(cycle % FrameCycles / 63), (int)(cycle % 63));

    private byte _opcode;               // with exact: the current instruction's opcode
    private bool _iBefore;              // and the I flag before it

    private Cpu6502? _cpu;
    private long _checked;              // the cycle up to which the compare line was looked for
    private bool _latched;              // the raster interrupt happened and was not acknowledged
    private bool _enabled;              // $D01A bit 0, as the program last wrote it

    private long Cycles => _cpu!.Cycles;
    private int Line => (int)((exact ? _cpu!.BusCycle : Cycles) % FrameCycles / 63);

    public byte Read(ushort address)
    {
        if (exact)
        {
            bool opcode = _cpu!.BusCycle == Cycles;
            if (opcode) _iBefore = _cpu.I;
            Steal(write: false);
            if (opcode) _opcode = inner.Read(address);
        }
        return address switch
        {
            0xD012 => (byte)Line,
            0xD011 => (byte)(inner.Read(address) & 0x7F | (Line >= 256 ? 0x80 : 0)),
            0xDC00 => (byte)(inner.Read(address) & (~joystick(Cycles / FrameCycles) & 0x1F | 0xE0)),
            0xDC01 => 0xFF,
            _ => inner.Read(address),
        };
    }

    public void Write(ushort address, byte value)
    {
        if (exact)
        {
            Steal(write: true);
            if (address is >= 0xD000 and < 0xD040) Stores.Add((_cpu!.BusCycle, address, value));
        }
        if (address == 0xD019 && (value & 1) != 0) _latched = false;
        if (address == 0xD01A) _enabled = (value & 1) != 0;
        inner.Write(address, value);
    }

    /// <summary>With exact: on a bad line, stops the CPU from cycle 11 (writes from 14) until cycle 54.</summary>
    private void Steal(bool write)
    {
        var (line, cycle) = Beam(_cpu!.BusCycle);
        byte control = inner.Read(0xD011);
        bool bad = line is >= 0x30 and <= 0xF7 && (control & 0x10) != 0 && (line & 7) == (control & 7);
        if (bad && cycle is >= 11 and < 54 && (!write || cycle >= 14)) _cpu.Stall(54 - cycle);
    }

    public bool IrqPending()
    {
        // The compare line as written: $D012 and bit 7 of $D011 (the reads above give the raster instead).
        int compare = inner.Read(0xD012) | (inner.Read(0xD011) & 0x80) << 1;
        long at = compare * 63L;        // its first cycle within a frame
        long now = Cycles;
        if (exact)
        {
            if (compare == 0) at = 1;
            now -= 2;                   // the CPU looked in the last instruction's next-to-last cycle
        }
        if (FrameIndex(now - at) > FrameIndex(_checked - at)) _latched = true;
        _checked = now;
        // After cli or plp the look saw I as it was before.
        if (exact && _opcode is 0x58 or 0x28 && _iBefore) return false;
        return _latched && _enabled;
    }

    private static long FrameIndex(long cycle) => cycle < 0 ? -1 : cycle / FrameCycles;

    public void Attach(Cpu6502 cpu)
    {
        _cpu = cpu;
        inner.Attach(cpu);
    }
}
