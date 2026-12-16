using Grousy.Compiler.Semantics;

namespace Grousy.Compiler;

/// <summary>
/// A cartridge board, named by the <c>cartridge</c> line of the memory block (spec 8.4, 12.2): where its
/// ROM is, which bank area it switches, its options and the library module that selects banks.
/// </summary>
public sealed class Board
{
    public required string Name { get; init; }
    /// <summary>The iNES mapper number.</summary>
    public required int Mapper { get; init; }
    /// <summary>The ROM the resident program fills, in the order the compiler fills it.</summary>
    public required AddressRange[] CodeAreas { get; init; }
    /// <summary>The window in which one bank at a time is visible, or null for a board without banks.</summary>
    public AddressRange? BankArea { get; init; }
    /// <summary>Most banks of <see cref="BankArea"/>'s size the image may have, with the fixed one.</summary>
    public int MaxBanks { get; init; } = 1;
    /// <summary>The board has CHR ROM, declared as a <c>chr</c> area; without it, CHR RAM.</summary>
    public bool ChrRom { get; init; }
    /// <summary>The library module that selects banks, or null.</summary>
    public string? BankModule { get; init; }

    /// <summary>RAM on the board, for the variables that do not fit in the machine's, or null. The startup code clears it.</summary>
    public AddressRange? WorkRam { get; init; }
    /// <summary>
    /// The board's registers are set one bit at a time, by five writes to a shift register (MMC1). Its state at
    /// power-on is not known, so every bank ends with a reset stub (<see cref="BankTail"/>); the startup code
    /// sets the mirroring; and an interrupt between the writes breaks them, so only main selects banks.
    /// </summary>
    public bool SerialRegisters { get; init; }
    /// <summary>The last bytes of every bank that the compiler fills: with <see cref="SerialRegisters"/>, the reset stub and the vectors.</summary>
    public int BankTail => SerialRegisters ? 16 : 0;
    /// <summary>The part of <see cref="BankArea"/> that modules fill.</summary>
    public AddressRange? BankRoom => BankArea is { } area ? area with { Last = area.Last - BankTail } : null;

    /// <summary>The options of the NES boards: the mirroring, one of the two, required.</summary>
    public static readonly string[] Mirroring = ["vertical", "horizontal"];

    /// <summary>NROM (mapper 0): 16 or 32 KB of PRG ROM, filled from $C000 so that a program of up to 16 KB is NROM-128, and 8 KB of CHR ROM.</summary>
    public static readonly Board Nrom = new()
    {
        Name = "nrom",
        Mapper = 0,
        CodeAreas = [new(0xC000, 0xFFFF), new(0x8000, 0xBFFF)],
        ChrRom = true,
    };

    /// <summary>UxROM (mapper 2): 16 KB banks at $8000-$BFFF, the last bank fixed at $C000-$FFFF; CHR RAM.</summary>
    public static readonly Board Uxrom = new()
    {
        Name = "uxrom",
        Mapper = 2,
        CodeAreas = [new(0xC000, 0xFFFF)],
        BankArea = new(0x8000, 0xBFFF),
        MaxBanks = 16,
        BankModule = "nes/uxrom",
    };

    /// <summary>
    /// MMC1 (mapper 1), SNROM-like: UxROM's banks, 8 KB of PRG RAM at $6000-$7FFF and 8 KB of CHR RAM. The
    /// startup code sets it up once; only the bank changes after that.
    /// </summary>
    public static readonly Board Mmc1 = new()
    {
        Name = "mmc1",
        Mapper = 1,
        CodeAreas = [new(0xC000, 0xFFFF)],
        BankArea = new(0x8000, 0xBFFF),
        MaxBanks = 16,
        BankModule = "nes/mmc1",
        WorkRam = new(0x6000, 0x7FFF),
        SerialRegisters = true,
    };

    /// <summary>The boards by the name <c>platform.json</c>'s <c>boards</c> gives them.</summary>
    internal static IReadOnlyDictionary<string, Board> ByName { get; } = new[] { Nrom, Uxrom, Mmc1 }.ToDictionary(b => b.Name);
}

/// <summary>The board a build is for and its options, from the <c>cartridge</c> line.</summary>
internal sealed record Cartridge(Board Board, bool VerticalMirroring);
