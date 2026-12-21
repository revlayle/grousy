using Grousy.Compiler.Tools;
using Grousy.Cpu;
using Grousy.Plugins.Nes;

namespace Grousy.Compiler.Tests;

/// <summary>
/// What a NES game's run needs from the PPU's timing that <c>grousy run</c>'s machine (<see cref="NesBus"/>, inside this
/// one) does not have, on the CPU's clock. Frame 0 starts at cycle 0. Each frame starts with its vblank; one line later
/// come the lines that are shown, 0-239:
/// <list type="bullet">
/// <item>The frame's length, its vblank and its NMI at 60 Hz (<see cref="Ntsc"/>), at 50 Hz (<see cref="Pal"/>) or on a
/// 50 Hz clone (<see cref="Dendy"/>). The inner machine's own NMI, always at 60 Hz, is kept off.</item>
/// <item>Sprite 0's hit in bit 6 of <c>$2002</c>: from the first pixel where sprite 0 (8 x 16) and the background are
/// both not transparent, until the end of the next vblank. It is worked out once a frame, from PPU memory and the scroll
/// when <c>$2002</c> is first read after the vblank, so a scroll set later in the frame does not move it.</item>
/// <item><see cref="Late"/>: writes to <c>$2006</c>, <c>$2007</c> or <c>$4014</c> with rendering on outside the vblank,
/// which a PPU would not take as meant. <see cref="LastWrite"/> is the latest such a write came in a vblank.</item>
/// <item><see cref="Scrolls"/>: each pair of writes to <c>$2005</c>, with its line and the nametable.</item>
/// </list>
/// Not modelled: pixels, the sprites left out of a line, and the cycle less that some frames have.
/// </summary>
public sealed class NesChips(IBus inner, NesChips.Timing timing) : IBus, INmiSource
{
    /// <summary>The CPU's cycles in a line, and the lines of a frame and of its vblank.</summary>
    public sealed record Timing(double LineCycles, int Lines, int VblankLines)
    {
        public double FrameCycles => LineCycles * Lines;
        public double VblankCycles => LineCycles * VblankLines;
    }

    public static readonly Timing Ntsc = new(341 / 3.0, 262, 20), Pal = new(341 / 3.2, 312, 70), Dendy = new(341 / 3.0, 312, 20);

    private const int Rendering = 0x18;
    private readonly NesBus _nes = (NesBus)((DeviceBus)inner).Devices;
    private Cpu6502? _cpu;
    private byte _control;
    private bool _vblankRead, _nmiNow;
    private long _nmiFrame, _flagFrame;
    /// <summary>The frame that <see cref="_hit"/> is for: its hit's cycle from its start, or none.</summary>
    private long _hitFrame = -1;
    private double? _hit;
    private byte? _scrollX;

    public long Frame => (long)(_cpu!.Cycles / timing.FrameCycles);

    /// <summary>The cycles since the frame's start.</summary>
    private double Offset => _cpu!.Cycles - Frame * timing.FrameCycles;

    /// <summary>The line being drawn; below 0 before the first.</summary>
    private int Line => (int)(Offset / timing.LineCycles) - timing.VblankLines - 1;

    public List<string> Late { get; } = [];
    public double LastWrite { get; private set; }
    public List<(long Frame, int Line, int Nametable, byte X, byte Y)> Scrolls { get; } = [];

    public bool NmiPending()
    {
        bool due = _nmiNow;
        _nmiNow = false;
        if (Frame > _nmiFrame)
        {
            _nmiFrame = Frame;
            due |= (_control & 0x80) != 0;
        }
        return due;
    }

    /// <summary>The vblank flag: set at each frame's start but the first's, clear after a read or at the vblank's end.</summary>
    private bool InVblank()
    {
        if (Frame > _flagFrame) (_flagFrame, _vblankRead) = (Frame, false);
        return !_vblankRead && Frame > 0 && Offset < timing.VblankCycles;
    }

    public byte Read(ushort address)
    {
        if (address is < 0x2000 or >= 0x4000 || (address & 7) != 2) return inner.Read(address);
        inner.Read(address);                    // resets the latch of $2005 and $2006
        _scrollX = null;
        bool vblank = InVblank();
        _vblankRead = true;
        return (byte)((vblank ? 0x80 : 0) | (Hit() ? 0x40 : 0));
    }

    private bool Hit()
    {
        if (Offset < timing.VblankCycles) return _hitFrame == Frame - 1 && _hit is not null;
        if (_hitFrame != Frame) (_hitFrame, _hit) = (Frame, FindHit());
        return Offset >= _hit;
    }

    /// <summary>When the PPU draws the first pixel of sprite 0 that is over the background's, in cycles from the frame's start.</summary>
    private double? FindHit()
    {
        if ((_nes.Mask & Rendering) != Rendering) return null;
        var (top, tile, left) = (_nes.Oam[0] + 1, _nes.Oam[1], _nes.Oam[3]);
        for (int y = 0; y < 16 && top + y < 240; y++)
            for (int x = 0; x < 8 && left + x < 255; x++)
                if (Pixel((tile & 1) * 0x1000 + (tile & 0xFE) * 16 + y / 8 * 16 + y % 8, x) && Background(left + x, top + y))
                    return (timing.VblankLines + 1 + top + y + (left + x) / 341.0) * timing.LineCycles;
        return null;
    }

    /// <summary>Whether pixel x of a row of a tile is not transparent; the row is its address in the tile's first plane.</summary>
    private bool Pixel(int row, int x) => ((_nes.Ppu[row] | _nes.Ppu[row + 8]) >> (7 - x) & 1) != 0;

    /// <summary>Whether the background's pixel at a place on the screen is not transparent.</summary>
    private bool Background(int x, int y)
    {
        x += _nes.ScrollX + (_control & 1) * 256;
        y = (y + _nes.ScrollY) % 240;
        int tile = _nes.Ppu[_nes.Map(0x2000 + (x >> 8 & 1) * 0x400 + y / 8 * 32 + (x & 255) / 8)];
        return Pixel((_control & 0x10) * 0x100 + tile * 16 + y % 8, x & 7);
    }

    public void Write(ushort address, byte value)
    {
        int register = address is >= 0x2000 and < 0x4000 ? address & 7 : address == 0x4014 ? 0x14 : -1;
        switch (register)
        {
            case 0:
                if ((_control & 0x80) == 0 && (value & 0x80) != 0 && InVblank()) _nmiNow = true;
                _control = value;
                value &= 0x7F;                  // the inner machine raises no NMI
                break;
            case 5:
                if (_scrollX is { } x) Scrolls.Add((Frame, Line, _control & 1, x, value));
                _scrollX = _scrollX is null ? value : null;
                break;
            case 6 or 7 or 0x14 when (_nes.Mask & Rendering) != 0:
                if (Offset < timing.VblankCycles) LastWrite = Math.Max(LastWrite, Offset);
                else Late.Add($"frame {Frame}, line {Line}: ${address:X4} = ${value:X2} at ${_cpu!.PC:X4}");
                break;
        }
        inner.Write(address, value);
    }

    public void Attach(Cpu6502 cpu)
    {
        _cpu = cpu;
        inner.Attach(cpu);
    }
}
