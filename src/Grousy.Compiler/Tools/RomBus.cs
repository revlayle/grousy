using Grousy.Cpu;
using Grousy.Plugins;

namespace Grousy.Compiler.Tools;

/// <summary>
/// The bus of a machine with a cartridge and no model of its chips (the C64, the Atari; spec 12.2): the cartridge's ROM, which a
/// store does not change, and RAM elsewhere. Its banks show in the board's bank windows, as the board's bank register selects them. The
/// ROM's bytes are put in the run's memory, so that a dump and the index check read what the CPU does; the RAM that a real machine has
/// under the ROM is not modelled, nor what takes the ROM away (the C64's $01, AtariMax's $D580).
/// </summary>
internal sealed class RomBus : IBus
{
    private readonly Ram _ram;
    private readonly bool[] _rom = new bool[0x10000];
    private readonly byte[] _banks;
    private readonly IBankRegister? _register;
    /// <summary>The board's bank windows, each with the bank shown there; none without banks.</summary>
    private readonly List<(BankWindow Window, int Shown)> _windows = [];

    /// <param name="rom">The ROM that is always visible.</param>
    /// <param name="banks">The image's banks in order; empty for a board without them.</param>
    /// <param name="register">The board's bank register, or null without banks.</param>
    public RomBus(Ram ram, IReadOnlyList<(int Address, byte[] Bytes)> rom, byte[] banks, Board board, IBankRegister? register)
    {
        (_ram, _banks, _register) = (ram, banks, register);
        foreach (var (address, bytes) in rom)
        {
            ram.Load((ushort)address, bytes);
            Array.Fill(_rom, true, address, bytes.Length);
        }
        if (register is null) return;
        _windows.AddRange(DeviceMachine.Windows(board).Select(w => (w, -1)));
        foreach (var (w, _) in _windows) Array.Fill(_rom, true, w.First, w.Size);
        ShowBanks();
    }

    public bool HasBanks => _windows.Count > 0;

    /// <summary>The bank shown in the window that <paramref name="address"/> is in; 0 outside the windows.</summary>
    public int BankAt(int address)
    {
        foreach (var (window, shown) in _windows)
            if (window.Contains(address)) return Math.Max(shown, 0);
        return 0;
    }

    public byte Read(ushort address)
    {
        if (_register is { } r && address >= r.First && address <= r.Last && r.Read(address, -1)) ShowBanks();
        return _ram.Read(address);
    }

    public void Write(ushort address, byte value)
    {
        if (_register is { } r && address >= r.First && address <= r.Last && r.Write(address, value, -1)) ShowBanks();
        if (!_rom[address]) _ram.Write(address, value);
    }

    private void ShowBanks()
    {
        for (int i = 0; i < _windows.Count; i++)
        {
            var (window, shown) = _windows[i];
            int bank = _register!.BankAt(window.First);
            if (bank < 0 || bank == shown) continue;
            _windows[i] = (window, bank);
            _ram.Load((ushort)window.First, _banks[(bank * window.Size)..((bank + 1) * window.Size)]);
        }
    }
}
