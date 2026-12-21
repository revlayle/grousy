using Grousy.Plugins;

namespace Grousy.Plugins.Core;

/// <summary>
/// The core plug-in: the file writers of the four built-in platforms (<c>prg</c>, <c>xex</c>, <c>prodos</c>, <c>ines</c>,
/// <c>raw</c>) and the core library of ROM routines (<see cref="RomRoutines"/>), named without a plug-in's prefix, which any
/// package may name.
/// </summary>
public sealed class CorePlugin : IPlugin
{
    /// <inheritdoc/>
    public string Name => "core";

    /// <inheritdoc/>
    public int InterfaceVersion => PluginInterface.Version;

    /// <inheritdoc/>
    public IReadOnlyList<IFileWriter> Writers { get; } = [new PrgWriter(), new XexWriter(), new ProDosWriter(), new InesWriter(), new RawWriter()];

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
