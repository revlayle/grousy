using Grousy.Plugins;

namespace Grousy.Plugins.Nes;

/// <summary>
/// The NES as <c>grousy run</c> models it (spec 12.2): PPU memory and OAM, not pixels. CPU RAM ($0000-$07FF,
/// mirrored to $1FFF) is the run's memory (<see cref="DeviceStart.Memory"/>), so tests read variables as on the other targets; the
/// visible PRG ROM is copied there too, at $8000-$FFFF, and when the board's bank register (<see cref="DeviceStart.Banks"/>)
/// selects other banks, they are copied to the board's windows, each of its own size (<see cref="DeviceStart.BankWindows"/>); the register may drive the mirroring and turn on the
/// board's RAM at $6000-$7FFF (its lines <c>mirroring</c> and <c>ram</c>). Writes through $2006/$2007 go to <see cref="Ppu"/>, 16 KB with the nametable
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
    /// <summary>The iNES header counts PRG ROM in 16 KB.</summary>
    private const int PrgUnit = 0x4000;
    /// <summary>The PRG ROM the CPU sees.</summary>
    private const int RomFirst = 0x8000, RomSize = 0x8000;

    private readonly byte[] _ram;
    private readonly byte[] _prg;
    private readonly bool _chrRam;
    /// <summary>The nametables: 0 and 1 for one nametable, 2 vertical, 3 horizontal; the header's, or the bank register's line.</summary>
    private int _mirroring;
    /// <summary>The board's bank register, or null (NROM).</summary>
    private readonly IBankRegister? _banks;
    /// <summary>The parts of $8000-$FFFF the bank register may switch, the board's windows first, each with the bank shown there (-1: as at the start).</summary>
    private readonly List<(BankWindow Part, int Shown)> _parts = [];
    /// <summary>The board's RAM at $6000-$7FFF answers (the register's line <c>ram</c>).</summary>
    private bool _workRam;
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
    /// <summary>The bank visible in the board's first bank window; 0 without banks.</summary>
    public int SelectedBank => _parts.Count > 0 ? Math.Max(_parts[0].Shown, 0) : 0;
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
    /// <param name="banks">The board's bank register, or null.</param>
    /// <param name="windows">The board's bank windows; with a register, one or more.</param>
    /// <exception cref="ProgramNotModelledException">A mapper other than 0 (NROM) without a bank register.</exception>
    public NesBus(byte[] ram, byte[] image, IBankModel? banks = null, IReadOnlyList<BankWindow>? windows = null)
    {
        _ram = ram;
        int prgSize = image[4] * PrgUnit, chrSize = image[5] * 0x2000;
        _prg = image[16..(16 + prgSize)];
        _chrRam = chrSize == 0;
        _mirroring = (image[6] & 1) != 0 ? 2 : 3;
        int mapper = image[6] >> 4 | (image[7] & 0xF0);
        if (mapper != 0 && banks is null)
            throw new ProgramNotModelledException($"The cartridge has mapper {mapper}, and grousy run has no model of its bank register: the board names none in its \"run\".", "Use an emulator such as Mesen to run it");
        Array.Copy(image, 16 + prgSize, Ppu, 0, chrSize);
        // The end of the ROM at $FFFF; NROM-128 is seen twice.
        for (int i = 0; i < RomSize; i++) ram[RomFirst + i] = _prg[(prgSize > RomSize ? prgSize - RomSize : 0) + i % prgSize];
        if (banks is null || windows is not { Count: > 0 }) return;
        _parts.AddRange(windows.Concat(Outside(windows)).Select(w => (w, -1)));
        _banks = banks.Start(new BankStart(prgSize / windows[0].Size, windows));
        ShowBanks();
    }

    /// <summary>The parts of the ROM outside <paramref name="windows"/>: a fixed bank, which a register such as MMC1's can switch too.</summary>
    private static IEnumerable<BankWindow> Outside(IReadOnlyList<BankWindow> windows)
    {
        int at = RomFirst;
        foreach (var w in windows.Where(w => w.First >= RomFirst).OrderBy(w => w.First))
        {
            if (w.First > at) yield return new BankWindow(at, w.First - 1);
            at = w.Last + 1;
        }
        if (at < RomFirst + RomSize) yield return new BankWindow(at, RomFirst + RomSize - 1);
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
        if (_banks is not null && address >= _banks.First && address <= _banks.Last && _banks.Read(address, Cpu?.Cycles ?? -1)) ShowBanks();
        // Only the board's RAM answers in $4020-$7FFF, at $6000-$7FFF when it is on.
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
        if (_banks is not null && address >= _banks.First && address <= _banks.Last && _banks.Write(address, value, Cpu?.Cycles ?? -1)) ShowBanks();
        if (address is >= 0x4020 and < 0x8000 && IsWorkRam(address)) _ram[address] = value;
    }

    /// <summary>The banks, the mirroring and the board's RAM as the bank register sets them: a bank it selects none for stays.</summary>
    private void ShowBanks()
    {
        for (int i = 0; i < _parts.Count; i++)
        {
            var (part, shown) = _parts[i];
            if (_banks!.BankAt(part.First) is not (>= 0 and var bank)) continue;
            bank %= Math.Max(_prg.Length / part.Size, 1);
            if (bank == shown) continue;
            _parts[i] = (part, bank);
            Array.Copy(_prg, bank * part.Size, _ram, part.First, Math.Min(part.Size, _prg.Length));
        }
        if (_banks!.Line("mirroring") is int mirroring) _mirroring = mirroring;
        _workRam = _banks.Line("ram") == 1;
    }

    /// <summary>The bank shown in the window <paramref name="address"/> is in, for the profile's places.</summary>
    public int BankAt(int address)
    {
        foreach (var (part, shown) in _parts)
            if (part.Contains(address)) return Math.Max(shown, 0);
        return 0;
    }

    /// <summary>The board's PRG RAM, when the bank register turns it on.</summary>
    private bool IsWorkRam(int address) => _workRam && address is >= 0x6000 and < 0x8000;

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
