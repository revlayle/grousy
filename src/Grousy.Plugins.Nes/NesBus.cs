using Grousy.Plugins;

namespace Grousy.Plugins.Nes;

/// <summary>
/// The NES as <c>grousy run</c> models it (spec 12.2): PPU memory and OAM, not pixels. CPU RAM ($0000-$07FF,
/// mirrored to $1FFF) is the run's memory (<see cref="DeviceStart.Memory"/>), so tests read variables as on the other targets; the
/// visible PRG ROM is copied there too, at $8000-$FFFF, and a write to the UxROM latch copies the bank it
/// selects to $8000-$BFFF. MMC1 (<see cref="WriteMmc1"/>) has its shift register, PRG modes, mirroring and the
/// PRG RAM at $6000-$7FFF with its enable bits, but not CHR banks: CHR RAM is always the same 8 KB. Writes through $2006/$2007 go to <see cref="Ppu"/>, 16 KB with the nametable
/// mirroring of the board and the palette's mirrors; OAM DMA ($4014) copies a page to <see cref="Oam"/>.
/// <see cref="AfterStep"/> starts a frame every 29,781 cycles: it sets the vblank flag that $2002 reports, which
/// a read clears and the end of vblank (<see cref="VblankCycles"/> later) clears too, and with bit 7 of
/// $2000 set raises an NMI; setting that bit while the flag is set raises one at once. $2006 takes the
/// address on its second write (decision 2026-11-15). The controllers read as no buttons, or as
/// <see cref="Buttons"/> gives them for a frame. Not modelled: rendering, sprite 0 hits, sprite overflow,
/// sound, other timing within a frame.
/// </summary>
internal sealed class NesBus : IDevices
{
    /// <summary>CPU cycles in one NTSC frame.</summary>
    public const int FrameCycles = 29_781;
    /// <summary>CPU cycles from the start of vblank to its end (20 scan lines), when the PPU clears the flag.</summary>
    public const int VblankCycles = 2_273;
    private const int Bank = 0x4000;

    private readonly byte[] _ram;
    private readonly byte[] _prg;
    private readonly bool _chrRam;
    /// <summary>MMC1's numbers: 0 and 1 for one nametable, 2 vertical, 3 horizontal.</summary>
    private int _mirroring;
    private readonly int _mapper;
    // MMC1 at power-on: its state is not known, so it is one in which a program needs the reset stub and the
    // whole setup: bits left in the shift register, the first bank fixed at $8000 and bank 0 at $C000,
    // one nametable, and the RAM off.
    private int _shift = 0x05, _shiftCount = 3;
    private int _control = 0x08, _chrBank = 0x10, _prgBank = 0x10;
    /// <summary>The cycle count at the last write to MMC1: of two writes by one instruction, it takes the first.</summary>
    private long _lastWrite = -1;
    private long _nextFrame = FrameCycles;
    private bool _vblank;
    /// <summary>The cycle at which the current vblank ends.</summary>
    private long _vblankEnd;
    /// <summary>Bit 7 of $2000 was set during vblank: an NMI at the end of the instruction.</summary>
    private bool _nmiNow;
    private bool _latch;
    private int _address;
    /// <summary>The high byte of the first $2006 write, until the second.</summary>
    private int _addressHigh;
    private byte _readBuffer;
    private byte _oamAddress;
    private int _shift1, _shift2;
    private bool _strobe;

    /// <summary>The PPU's 16 KB: pattern tables (CHR ROM or RAM), nametables, palette.</summary>
    public byte[] Ppu { get; } = new byte[0x4000];
    /// <summary>Sprite memory: 64 sprites of y, tile, attributes, x.</summary>
    public byte[] Oam { get; } = new byte[256];
    /// <summary>Frames started so far.</summary>
    public long Frame { get; private set; }
    /// <summary>The NMIs raised.</summary>
    public int Nmis { get; private set; }
    public byte Control { get; private set; }
    public byte Mask { get; private set; }
    public byte ScrollX { get; private set; }
    public byte ScrollY { get; private set; }
    /// <summary>The bank visible at $8000-$BFFF on UxROM and MMC1.</summary>
    public int SelectedBank { get; private set; }
    /// <summary>The OAM DMA copies made.</summary>
    public int Dmas { get; private set; }
    /// <summary>
    /// The buttons of pad 1 or 2 (the second argument) in a frame, as <c>nes.pad</c> returns them: bit 7 A,
    /// then B, Select, Start, Up, Down, Left, bit 0 Right. Null: no buttons.
    /// </summary>
    public Func<long, int, byte>? Buttons { get; set; }
    /// <summary>The CPU on the bus, for its clock and the cycles an OAM DMA takes; null until one is made with this bus.</summary>
    public ICpu? Cpu { get; private set; }

    public void Attach(ICpu cpu) => Cpu = cpu;

    /// <param name="ram">The CPU's 64 KB.</param>
    /// <param name="image">The .nes file: the iNES header, PRG ROM, CHR ROM.</param>
    /// <exception cref="ProgramNotModelledException">A mapper other than 0 (NROM), 1 (MMC1) and 2 (UxROM), which the model does not have.</exception>
    public NesBus(byte[] ram, byte[] image)
    {
        _ram = ram;
        int prgSize = image[4] * Bank, chrSize = image[5] * 0x2000;
        _prg = image[16..(16 + prgSize)];
        _chrRam = chrSize == 0;
        _mirroring = (image[6] & 1) != 0 ? 2 : 3;
        _mapper = image[6] >> 4 | (image[7] & 0xF0);
        if (_mapper is not (0 or 1 or 2))
            throw new ProgramNotModelledException($"The cartridge has mapper {_mapper}, which grousy run does not model: it runs mappers 0 (NROM), 1 (MMC1) and 2 (UxROM).", "Use an emulator such as Mesen to run it");
        Array.Copy(image, 16 + prgSize, Ppu, 0, chrSize);
        // NROM-128 is seen twice; otherwise the first bank at $8000 and the last at $C000.
        Array.Copy(_prg, 0, ram, 0x8000, Bank);
        Array.Copy(_prg, prgSize - Bank, ram, 0xC000, Bank);
        if (_mapper == 1) ApplyMmc1();
    }

    /// <summary>
    /// Starts the frames that are due by the CPU's cycle count: vblank, and the NMI if it is on. Returns whether it raised
    /// an NMI.
    /// </summary>
    public bool AfterStep()
    {
        var cpu = Cpu!;
        int nmis = Nmis;
        if (_nmiNow)
        {
            _nmiNow = false;
            Nmis++;
            cpu.Nmi();
        }
        while (cpu.Cycles >= _nextFrame)
        {
            _vblankEnd = _nextFrame + VblankCycles;
            _nextFrame += FrameCycles;
            Frame++;
            _vblank = true;
            if ((Control & 0x80) != 0)
            {
                Nmis++;
                cpu.Nmi();
            }
        }
        return Nmis > nmis;
    }

    /// <summary>The vblank flag as $2002 reports it: set at the start of vblank, clear after its end or a read.</summary>
    private bool InVblank => _vblank && (Cpu is null || Cpu.Cycles < _vblankEnd);

    public byte Read(ushort address)
    {
        if (address < 0x2000) return _ram[address & 0x07FF];
        if (address < 0x4000)
        {
            switch (address & 7)
            {
                case 2:
                    byte status = (byte)(InVblank ? 0x80 : 0);
                    _vblank = false;
                    _latch = false;
                    return status;
                case 4: return Oam[_oamAddress];
                case 7:
                    int at = _address & 0x3FFF;
                    byte value = _readBuffer;
                    _readBuffer = Ppu[Map(at)];
                    // The palette is read at once; the buffer then holds the nametable byte under it.
                    if (at >= 0x3F00) { value = _readBuffer; _readBuffer = Ppu[Map(at - 0x1000)]; }
                    Step();
                    return value;
                default: return 0;
            }
        }
        if (address == 0x4016) return Serial(ref _shift1);
        if (address == 0x4017) return Serial(ref _shift2);
        // Only MMC1 has PRG RAM, at $6000-$7FFF: elsewhere in $4020-$7FFF nothing answers.
        if (address < 0x8000 && !IsWorkRam(address)) return 0;
        return _ram[address];
    }

    public void Write(ushort address, byte value)
    {
        if (address < 0x2000) { _ram[address & 0x07FF] = value; return; }
        if (address < 0x4000)
        {
            switch (address & 7)
            {
                case 0:
                    if ((Control & 0x80) == 0 && (value & 0x80) != 0 && InVblank) _nmiNow = true;
                    Control = value;
                    break;
                case 1: Mask = value; break;
                case 3: _oamAddress = value; break;
                case 4: Oam[_oamAddress++] = value; break;
                case 5:
                    if (!_latch) ScrollX = value; else ScrollY = value;
                    _latch = !_latch;
                    break;
                case 6:
                    if (!_latch) _addressHigh = value & 0x3F;
                    else _address = _addressHigh << 8 | value;
                    _latch = !_latch;
                    break;
                case 7:
                    int at = Map(_address & 0x3FFF);
                    if (at >= 0x2000 || _chrRam) Ppu[at] = value;
                    Step();
                    break;
            }
            return;
        }
        if (address == 0x4014)
        {
            for (int i = 0; i < 256; i++) Oam[(byte)(_oamAddress + i)] = Read((ushort)(value << 8 | i));
            Dmas++;
            // 513 cycles, and one more on an odd cycle (counted from the start of the instruction).
            Cpu?.Stall(513 + (int)(Cpu.Cycles & 1));
            return;
        }
        if (address == 0x4016)
        {
            _strobe = (value & 1) != 0;
            if (_strobe) Latch();
            return;
        }
        if (address < 0x8000)
        {
            if (IsWorkRam(address)) _ram[address] = value;
            return;
        }
        if (_mapper == 1) WriteMmc1(address, value);
        // UxROM's latch sees the ROM's byte at the address as well as the CPU's (bus conflicts).
        else if (_mapper == 2) ShowLow(value & _ram[address]);
    }

    /// <summary>Shows a bank at $8000-$BFFF.</summary>
    private void ShowLow(int bank)
    {
        SelectedBank = bank % (_prg.Length / Bank);
        Array.Copy(_prg, SelectedBank * Bank, _ram, 0x8000, Bank);
    }

    /// <summary>MMC1's PRG RAM, when bit 4 of the PRG register and (on SNROM) of the CHR register is 0.</summary>
    private bool IsWorkRam(int address) => _mapper == 1 && address is >= 0x6000 and < 0x8000 && ((_prgBank | _chrBank) & 0x10) == 0;

    /// <summary>
    /// A write to MMC1's shift register. With bit 7 set it is reset, and the last bank is fixed at $C000; otherwise it
    /// takes bit 0, and the fifth such write sets the register that its address names: control ($8000),
    /// CHR bank 0 ($A000), CHR bank 1 ($C000, not modelled) or the PRG bank ($E000).
    /// </summary>
    private void WriteMmc1(int address, byte value)
    {
        if (Cpu is not null && Cpu.Cycles == _lastWrite) return;
        _lastWrite = Cpu?.Cycles ?? -1;
        if ((value & 0x80) != 0)
        {
            (_shift, _shiftCount) = (0, 0);
            _control |= 0x0C;
        }
        else
        {
            _shift |= (value & 1) << _shiftCount++;
            if (_shiftCount < 5) return;
            switch (address >> 13 & 3)
            {
                case 0: _control = _shift; break;
                case 1: _chrBank = _shift; break;
                case 3: _prgBank = _shift; break;
            }
            (_shift, _shiftCount) = (0, 0);
        }
        ApplyMmc1();
    }

    /// <summary>The mirroring and the PRG banks that MMC1's registers give: 32 KB at once (PRG modes 0 and 1), the first bank fixed (2) or the last (3).</summary>
    private void ApplyMmc1()
    {
        _mirroring = _control & 3;
        int bank = _prgBank & 0x0F, last = _prg.Length / Bank - 1;
        var (low, high) = (_control >> 2 & 3) switch { 2 => (0, bank), 3 => (bank, last), _ => (bank & ~1, bank | 1) };
        ShowLow(low);
        Array.Copy(_prg, high % (last + 1) * Bank, _ram, 0xC000, Bank);
    }

    /// <summary>The RAM is mirrored up to $1FFF.</summary>
    public byte Peek(int address) => _ram[address < 0x2000 ? address & 0x07FF : address];

    /// <summary>Nametable 0, in PPU memory.</summary>
    public DeviceScreen Screen { get; } = new(0x2000, 32, 30);

    /// <summary>The characters of tile numbers, from the program's default encoding (<see cref="DeviceStart.Characters"/>).</summary>
    public IReadOnlyDictionary<int, char> Characters { get; init; } = new Dictionary<int, char>();

    /// <summary>
    /// Nametable 0 as 30 lines of 32 tiles, without trailing spaces: each tile as the character that the program's
    /// default encoding gives that tile number, else a space for tile 0 and '#' for the others.
    /// </summary>
    public IReadOnlyList<string> ScreenText() =>
        [.. Nametable(0).Select(row => new string([.. row.Select(b => Characters.TryGetValue(b, out var c) ? c : b == 0 ? ' ' : '#')]).TrimEnd())];

    /// <summary>The nametable at <paramref name="table"/> (0-3) as 30 rows of 32 tile numbers.</summary>
    public byte[][] Nametable(int table) =>
        Enumerable.Range(0, 30).Select(r => Enumerable.Range(0, 32).Select(c => Ppu[Map(0x2000 + table * 0x400 + r * 32 + c)]).ToArray()).ToArray();

    /// <summary>Where a PPU address is stored: the nametables with the board's mirroring, the palette with its mirrors.</summary>
    public int Map(int at)
    {
        at &= 0x3FFF;
        if (at >= 0x3F00)
        {
            at &= 0x3F1F;
            if ((at & 0x13) == 0x10) at -= 0x10;
            return at;
        }
        if (at >= 0x3000) at -= 0x1000;
        if (at >= 0x2000)
            at = _mirroring switch
            {
                2 => at & ~0x0800,
                3 => (at & ~0x0C00) | (at & 0x0800) >> 1,
                var table => (at & ~0x0C00) | table << 10,
            };
        return at;
    }

    private void Step() => _address = (_address + ((Control & 0x04) != 0 ? 32 : 1)) & 0x3FFF;

    private void Latch()
    {
        _shift1 = Buttons?.Invoke(Frame, 1) ?? 0;
        _shift2 = Buttons?.Invoke(Frame, 2) ?? 0;
    }

    /// <summary>The next button of a pad, A first; 1 after the eighth.</summary>
    private byte Serial(ref int shift)
    {
        if (_strobe) Latch();
        byte bit = (byte)((shift & 0x80) != 0 ? 1 : 0);
        shift = (shift << 1 | 1) & 0xFF;
        return bit;
    }
}
