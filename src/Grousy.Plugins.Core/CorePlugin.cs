using Grousy.Plugins;

namespace Grousy.Plugins.Core;

/// <summary>
/// The core plug-in: the file writers of the four built-in platforms (<c>prg</c>, <c>crt</c>, <c>xex</c>, <c>car</c>,
/// <c>prodos</c>, <c>ines</c>, <c>raw</c>) and the core library of ROM routines (<see cref="RomRoutines"/>), named without a plug-in's prefix, which any
/// package may name.
/// </summary>
public sealed class CorePlugin : IPlugin
{
    /// <inheritdoc/>
    public string Name => "core";

    /// <inheritdoc/>
    public int InterfaceVersion => PluginInterface.Version;

    /// <inheritdoc/>
    public IReadOnlyList<IFileWriter> Writers { get; } = [new PrgWriter(), new CrtWriter(), new XexWriter(), new CarWriter(), new ProDosWriter(), new InesWriter(), new RawWriter()];

    /// <inheritdoc/>
    public IReadOnlyList<IRomRoutine> Routines => RomRoutines.Library;
}

/// <summary>Commodore: a 2-byte load address, then every byte from the lowest to the highest address used, gaps as zeros.</summary>
internal sealed class PrgWriter : IFileWriter
{
    public string Name => "prg";
    public bool HoldsGaps => true;
    public byte[] Write(FileImage image) => [(byte)image.First, (byte)(image.First >> 8), .. image.Image];
}

/// <summary>
/// VICE's C64 cartridge image (spec 12.2), its numbers high byte first: a 64-byte header with the hardware type (the setting
/// <c>type</c>; 0 is a cartridge without a bank register) and the EXROM and GAME lines, then a CHIP packet with the ROM, or for any other type one for each bank of 8 KB. Both
/// lines are low for ROM up to $BFFF, and only EXROM for ROM up to $9FFF, unless the settings <c>exrom</c> and <c>game</c> give
/// them. EXROM 1 and GAME 0 is the Ultimax mode: ROM at $E000, and with 16 KB another packet before it, at $8000.
/// </summary>
internal sealed class CrtWriter : IFileWriter
{
    /// <summary>The cartridge's name in the header, at most 32 characters: the writer does not know the program's.</summary>
    private const string CartridgeName = "GROUSY CARTRIDGE";

    public string Name => "crt";
    public bool HoldsGaps => false;

    /// <summary>A power of two of banks, as Magic Desk's register counts them; the cartridges of type 0 have one or two units of 8 KB.</summary>
    public int BankCount(int needed)
    {
        int count = 1;
        while (count < needed) count *= 2;
        return count;
    }

    public byte[] Write(FileImage image)
    {
        var rom = image.Image;
        int type = image.Settings.GetValueOrDefault("type");
        int exrom = image.Settings.GetValueOrDefault("exrom"), game = image.Settings.TryGetValue("game", out int line) ? line : image.First + rom.Length > 0xA000 ? 0 : 1;
        if (type != 0)
            return [.. Header(type, exrom, game), .. rom.Chunk(Bank).SelectMany((bytes, n) => Chip(image.First, bytes, n)).ToArray()];
        bool two = exrom == 1 && game == 0 && rom.Length > UltimaxChip;
        return
        [
            .. Header(type, exrom, game),
            .. two ? Chip(image.First, rom[..UltimaxChip]) : Chip(image.First, rom),
            .. two ? Chip(0xE000, rom[UltimaxChip..]) : [],
        ];
    }

    /// <summary>The size of a bank of a cartridge with a bank register: 8 KB, a packet each.</summary>
    private const int Bank = 0x2000;

    private static byte[] Header(int type, int exrom, int game) =>
    [
        .. Text("C64 CARTRIDGE", 16, ' '),
        .. Big(0x40, 4),                    // the header's length
        .. Big(0x0100, 2),                  // version 1.0
        .. Big(type, 2),
        (byte)exrom, (byte)game,
        .. new byte[6],
        .. Text(CartridgeName, 32, '\0'),
    ];

    /// <summary>The size of a ROM chip in the Ultimax mode, which has two at most: the first at $8000, the last at $E000.</summary>
    private const int UltimaxChip = 0x2000;

    private static byte[] Chip(int address, byte[] rom, int bank = 0) =>
    [
        .. Text("CHIP", 4, ' '),
        .. Big(rom.Length + 0x10, 4),       // the packet's length, with its header
        .. Big(0, 2),                       // ROM
        .. Big(bank, 2),
        .. Big(address, 2),
        .. Big(rom.Length, 2),
        .. rom,
    ];

    // Arrays, not sequences: the compiler makes the file's array from sequences with a part of .NET the release does not keep.
    private static byte[] Text(string text, int length, char pad) => text.PadRight(length, pad).Select(c => (byte)c).ToArray();

    /// <summary><paramref name="value"/> in <paramref name="count"/> bytes, high byte first.</summary>
    internal static byte[] Big(int value, int count) => Enumerable.Range(1, count).Select(i => (byte)(value >> 8 * (count - i))).ToArray();
}

/// <summary>Atari DOS: $FF $FF, then load segments (first address, last address, bytes), then the run address in RUNAD.</summary>
internal sealed class XexWriter : IFileWriter
{
    /// <summary>The Atari's run address vector, RUNAD.</summary>
    private const int Runad = 0x02E0;

    public string Name => "xex";
    public bool HoldsGaps => false;

    /// <summary>One load segment per run of bytes and, with a run address, a last segment that writes it to RUNAD.</summary>
    public byte[] Write(FileImage image)
    {
        var file = new List<byte> { 0xFF, 0xFF };
        void Segment(int address, byte[] bytes)
        {
            int last = address + bytes.Length - 1;
            file.AddRange([(byte)address, (byte)(address >> 8), (byte)last, (byte)(last >> 8)]);
            file.AddRange(bytes);
        }
        foreach (var segment in image.Segments.OrderBy(s => s.Address)) Segment(segment.Address, segment.Bytes);
        if (image.Run is int at) Segment(Runad, [(byte)at, (byte)(at >> 8)]);
        return file.ToArray();
    }
}

/// <summary>
/// The Atari emulators' cartridge image (spec 12.2): <c>CART</c>, the type and the sum of the ROM's bytes, 32-bit numbers with the
/// high byte first, and four zeros; then the ROM. The type is the setting <c>type</c>, or without it the standard cartridge's: 1
/// for 8 KB, 2 for 16 KB.
/// </summary>
internal sealed class CarWriter : IFileWriter
{
    public string Name => "car";
    public bool HoldsGaps => false;
    public byte[] Write(FileImage image)
    {
        int type = image.Settings.TryGetValue("type", out int given) ? given : image.Image.Length <= 0x2000 ? 1 : 2;
        return [(byte)'C', (byte)'A', (byte)'R', (byte)'T', .. CrtWriter.Big(type, 4), .. CrtWriter.Big(image.Image.Sum(b => b), 4), .. new byte[4], .. image.Image];
    }
}

/// <summary>
/// A ProDOS 8 system file: one block of bytes, loaded at $2000 and started there. The compiler lays the program's areas out
/// one after another in the image, the startup code first, and the startup code moves them into place (spec 12.2).
/// </summary>
internal sealed class ProDosWriter : IFileWriter
{
    public string Name => "prodos";
    public bool HoldsGaps => false;
    public byte[] Write(FileImage image) => image.Image;
}

/// <summary>
/// An iNES 1.0 cartridge image (spec 12.2): a 16-byte header (PRG ROM in 16 KB units, CHR ROM in 8 KB units, the mapper and
/// the mirroring), PRG ROM (the image: banks in order, the fixed bank last), then CHR ROM (the part <c>chr</c>).
/// </summary>
internal sealed class InesWriter : IFileWriter
{
    private const int PrgBank = 0x4000, ChrBank = 0x2000;

    public string Name => "ines";
    public bool HoldsGaps => false;

    /// <summary>A power of two of banks: NROM is 16 or 32 KB, a banked board 2, 4, 8 or 16 banks.</summary>
    public int BankCount(int needed)
    {
        int count = 1;
        while (count < needed) count *= 2;
        return count;
    }

    public byte[] Write(FileImage image)
    {
        // Banks smaller than the format's unit (one 8 KB bank): the image again, as the console sees a small ROM.
        var prg = image.Image;
        while (prg.Length is > 0 and < PrgBank) prg = [.. prg, .. prg];
        var chr = image.Parts.GetValueOrDefault("chr") ?? [];
        int mapper = image.Settings.GetValueOrDefault("mapper");
        return
        [
            (byte)'N', (byte)'E', (byte)'S', 0x1A,
            (byte)(prg.Length / PrgBank), (byte)(chr.Length / ChrBank),
            (byte)((mapper & 0x0F) << 4 | (image.Settings.GetValueOrDefault("mirroring") & 1)),
            (byte)(mapper & 0xF0),
            0, 0, 0, 0, 0, 0, 0, 0,
            .. prg, .. chr,
        ];
    }
}

/// <summary>The bytes from the lowest to the highest address, with no header: the Apple II's overlays and binaries (".bin").</summary>
internal sealed class RawWriter : IFileWriter
{
    public string Name => "raw";
    public bool HoldsGaps => false;
    public byte[] Write(FileImage image) => image.Image;
}
