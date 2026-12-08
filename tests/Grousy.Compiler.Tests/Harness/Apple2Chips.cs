using Grousy.Cpu;

namespace Grousy.Compiler.Tests;

/// <summary>
/// What an Apple II game's run needs from the machine that <c>grousy run</c> leaves as plain RAM, on the CPU's
/// clock (65 cycles a line; 262 lines a frame at 60 Hz, or <see cref="FrameLines"/>; frame 0 starts at cycle 0):
/// <list type="bullet">
/// <item>On a IIe, the vertical blank in bit 7 of <c>$C019</c>: 0 from line 192 to the frame's end. On a IIgs
/// (<see cref="Gs"/>) it is the other way round, and on a II+ it always reads 0.</item>
/// <item>The keyboard: <c>$C000</c> has the last key, with bit 7 set from its press until <c>$C010</c> is
/// accessed; on a IIe <c>$C010</c>'s bit 7 says a key is down. Buttons 0 and 1 (<c>$C061</c>, <c>$C062</c>).</item>
/// <item>The joystick, if there is one: an access to <c>$C070</c> starts the paddle timers that are not running, and
/// bit 7 of <c>$C064</c> (x) and <c>$C065</c> (y) is set until 11 cycles a count have passed. With no joystick they
/// never time out.</item>
/// <item>The speaker: <see cref="Clicks"/> has the cycle of each read of <c>$C030</c>. There is no sound.</item>
/// </list>
/// <see cref="Rom"/> puts the ROM's machine bytes and its WAIT routine in memory.
/// </summary>
/// <param name="key">The code of the last key pressed while any key is down in a frame, or 0: a key let go while
/// another stays down changes nothing. Bit 7 set where it was clear: the same key pressed again, or a repeat.</param>
/// <param name="button">Whether button 0 (Open Apple) is down in a frame.</param>
/// <param name="stick">The joystick's position in a frame (0-255 each way, 128 the centre); null: no joystick.</param>
/// <param name="button1">Whether button 1 (Solid Apple) is down in a frame; null: it is always up.</param>
public sealed class Apple2Chips(IBus inner, bool iie, Func<long, byte> key, Func<long, bool> button,
    Func<long, (byte X, byte Y)>? stick = null, Func<long, bool>? button1 = null) : IBus
{
    public const int LineCycles = 65, Lines = 262, FrameCycles = LineCycles * Lines, BlankLine = 192, PaddleCount = 11;

    /// <summary>Lines a frame: 262 at 60 Hz, 312 at 50 Hz. <see cref="FrameCycles"/> is 60 Hz's frame.</summary>
    public int FrameLines { get; init; } = Lines;

    /// <summary>The CPU's cycles in a line: more than 65 on a faster CPU (182 on a IIgs at 2.8 MHz).</summary>
    public int CpuLineCycles { get; init; } = LineCycles;

    /// <summary>A IIgs's vertical blank bit: 1 in the blank.</summary>
    public bool Gs { get; init; }

    private Cpu6502? _cpu;
    private byte _down, _code;
    private readonly long[] _timeout = new long[2];     // the cycle each paddle timer runs until

    public List<long> Clicks { get; } = [];

    public long Frame => _cpu!.Cycles / (CpuLineCycles * FrameLines);

    /// <summary>The ROM's machine bytes ($FBB3, $FBC0: an enhanced IIe or a II+; a IIgs has the IIe's), WAIT ($FCA8),
    /// and the routine that tells a IIgs ($FE1F: it clears the carry there, and is an rts on the others).</summary>
    public static void Rom(Ram ram, bool iie, bool gs = false)
    {
        ram.Load(0xFE1F, gs ? [0x18, 0x60] : [0x60]);
        ram.Bytes[0xFBB3] = (byte)(iie ? 0x06 : 0xEA);
        ram.Bytes[0xFBC0] = (byte)(iie ? 0xE0 : 0xEA);
        // sec / pha / sbc #1 / bne -4 / pla / sbc #1 / bne -10 / rts
        ram.Load(0xFCA8, [0x38, 0x48, 0xE9, 0x01, 0xD0, 0xFC, 0x68, 0xE9, 0x01, 0xD0, 0xF6, 0x60]);
    }

    public byte Read(ushort address)
    {
        switch (address)
        {
            case 0xC000: Keys(); return _code;
            case 0xC010:
                Keys();
                _code &= 0x7F;
                return (byte)(iie && _down != 0 ? _code | 0x80 : _code);
            case 0xC019: return (byte)(iie && _cpu!.Cycles / CpuLineCycles % FrameLines < BlankLine != Gs ? 0x80 : 0);
            case 0xC030: Clicks.Add(_cpu!.Cycles); return 0;
            case 0xC061: return (byte)(button(Frame) ? 0x80 : 0);
            case 0xC062: return (byte)(button1?.Invoke(Frame) == true ? 0x80 : 0);
            case 0xC064 or 0xC065: return (byte)(stick is null || _cpu!.Cycles < _timeout[address - 0xC064] ? 0x80 : 0);
            case 0xC070: StartPaddles(); return 0;
            default: return inner.Read(address);
        }
    }

    public void Write(ushort address, byte value)
    {
        if (address == 0xC010) _code &= 0x7F;
        if (address == 0xC070) StartPaddles();
        inner.Write(address, value);
    }

    private void StartPaddles()
    {
        if (stick is null) return;
        var (x, y) = stick(Frame);
        long now = _cpu!.Cycles;
        if (now >= _timeout[0]) _timeout[0] = now + x * PaddleCount;
        if (now >= _timeout[1]) _timeout[1] = now + y * PaddleCount;
    }

    /// <summary>Takes a press since the last look at the keyboard.</summary>
    private void Keys()
    {
        byte now = key(Frame);
        bool again = now >= 0x80 && _down < 0x80;
        if (now != 0 && (again || (now & 0x7F) != (_down & 0x7F))) _code = (byte)(now | 0x80);
        _down = now;
    }

    public void Attach(Cpu6502 cpu)
    {
        _cpu = cpu;
        inner.Attach(cpu);
    }
}
