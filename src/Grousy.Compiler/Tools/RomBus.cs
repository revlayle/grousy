using Grousy.Cpu;

namespace Grousy.Compiler.Tools;

/// <summary>
/// The bus of a machine with a cartridge and no model of its chips (the C64, the Atari; spec 12.2): the cartridge's ROM, which a
/// store does not change, and RAM elsewhere. The ROM's bytes are put in the run's memory, so that a dump and the index check read what
/// the CPU does; the RAM that a real machine has under the ROM is not modelled.
/// </summary>
internal sealed class RomBus : IBus
{
    private readonly Ram _ram;
    private readonly bool[] _rom = new bool[0x10000];

    public RomBus(Ram ram, IReadOnlyList<(int Address, byte[] Bytes)> rom)
    {
        _ram = ram;
        foreach (var (address, bytes) in rom)
        {
            ram.Load((ushort)address, bytes);
            Array.Fill(_rom, true, address, bytes.Length);
        }
    }

    public byte Read(ushort address) => _ram.Read(address);

    public void Write(ushort address, byte value)
    {
        if (!_rom[address]) _ram.Write(address, value);
    }
}
