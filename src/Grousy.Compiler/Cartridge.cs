using Grousy.Compiler.Semantics;

namespace Grousy.Compiler;

/// <summary>
/// A cartridge board, an object in <c>platform.json</c>'s <c>boards</c> (decision 2026-12-15, "boards in platform.json"),
/// named by a build's <c>cartridge</c> (spec 8.4, 12.2): where its ROM is, which bank area it switches, its RAM, its
/// options, the library module that selects banks, its file and its rules.
/// </summary>
public sealed class Board
{
    public required string Name { get; init; }
    /// <summary>What the board is, in the help and messages.</summary>
    public string? Title { get; init; }
    /// <summary>The ROM the resident program fills, in the order the compiler fills it (<c>rom</c>); empty for a board whose program runs from RAM (<see cref="Program"/>).</summary>
    public required AddressRange[] CodeAreas { get; init; }
    /// <summary>
    /// On a board with no fixed bank (<c>program</c>; Magic Desk, AtariMax): the machine's RAM that the resident program runs in, with its
    /// variables, as a program file does. The startup code copies it there from bank 0 and the banks above the modules'. Else empty.
    /// </summary>
    public IReadOnlyList<AddressRange> Program { get; init; } = [];
    /// <summary>The resident program runs from RAM (<see cref="Program"/>).</summary>
    public bool RunsFromRam => Program.Count > 0;
    /// <summary>
    /// The windows in which one bank at a time is visible (<c>banks</c>), none for a board without banks. Bank n of a window is
    /// at n times the window's size in the ROM, whose end is the fixed area.
    /// </summary>
    public IReadOnlyList<BoardWindow> BankWindows { get; init; } = [];
    /// <summary>
    /// A program that does not fit <see cref="CodeAreas"/> in order is laid out again with adjacent areas joined into one, so
    /// that a function or table may be larger than one area (<c>joinRom</c>; NROM's $8000-$FFFF, review M27, finding 4).
    /// </summary>
    public bool JoinRom { get; init; }
    /// <summary>The library module that selects banks, a module of the platform's package, or null (<c>module</c>).</summary>
    public string? BankModule { get; init; }

    /// <summary>
    /// On a platform with program files (the C64, the Atari): the machine's RAM that holds the variables (<c>variables</c>),
    /// where a program file has them after its code. One range for each size of the image, counted in ROM areas, as
    /// <see cref="CodeAreas"/> are filled: the last holds for the larger ones too. Empty where the platform gives the RAM (the NES).
    /// </summary>
    public IReadOnlyList<AddressRange> Variables { get; init; } = [];
    /// <summary>
    /// The board is in a machine that runs programs from RAM (<see cref="Variables"/>): outside the ROM the CPU sees that RAM, so
    /// <c>data</c> placed there is copied by the startup code, and a variable in the ROM's range is an error.
    /// </summary>
    public bool InRamMachine => Variables.Count > 0;
    /// <summary>What <paramref name="list"/>, with one item for each size of the image, gives an image of <paramref name="areas"/> ROM areas.</summary>
    internal static T ForSize<T>(IReadOnlyList<T> list, int areas) => list[Math.Min(areas, list.Count) - 1];

    /// <summary>Zero page for the program with the board in the machine, in place of the platform's (<c>zeropage</c>), or null for the platform's.</summary>
    public IReadOnlyList<AddressRange>? ZeroPage { get; init; }
    /// <summary>More RAM, for the variables that do not fit in the first: on the board, or a second piece of the machine's; or null (<c>ram</c>). The startup code clears it.</summary>
    public AddressRange? WorkRam { get; init; }
    /// <summary>The options a build chooses from, by group (<c>options</c>): at most one of each group.</summary>
    public IReadOnlyList<BoardOptionGroup> Options { get; init; } = [];
    /// <summary>The last bytes of every bank that the compiler fills (<c>eachBank.last</c>): MMC1's reset stub and the vectors.</summary>
    public int BankTail { get; init; }
    /// <summary>The first bytes of every bank that the compiler fills (<c>eachBank.first</c>): Magic Desk's header.</summary>
    public int BankHead { get; init; }
    /// <summary>The program file's writer for the board, or null for the platform's (<c>file.writer</c>).</summary>
    public PluginName? Writer { get; init; }
    /// <summary>The program file's extension for the board, or null for the platform's (<c>file.extension</c>).</summary>
    public string? FileExtension { get; init; }
    /// <summary>The writer's settings for the board (<c>file.settings</c>): the iNES mapper number.</summary>
    public IReadOnlyDictionary<string, int> FileSettings { get; init; } = new Dictionary<string, int>();
    /// <summary>What the board forbids and requires (<c>rules</c>).</summary>
    public BoardRules Rules { get; init; } = new();
    /// <summary>The board's startup file, which replaces the platform's (<c>startup</c>): a file name in the package; null for the platform's.</summary>
    public string? Startup { get; init; }
    /// <summary>The file whose bytes end every bank (<c>eachBank.file</c>, spec 12.2): a file name in the package; null for none.</summary>
    public string? EachBankFile { get; init; }
    /// <summary>
    /// The function of the startup or per-bank file that an interrupt vector the program does not set points to
    /// (<c>vectors.default</c>), or null for a board without vectors.
    /// </summary>
    public string? VectorDefault { get; init; }
    /// <summary>The vectors some <c>data</c> must set, which the default never fills (<c>vectors.required</c>): <c>reset</c>, <c>nmi</c>, <c>irq</c>.</summary>
    public IReadOnlyList<string> RequiredVectors { get; init; } = [];
    /// <summary>The bank register <c>grousy run</c> models (<c>run</c>); null: none (NROM).</summary>
    public BankRun? Run { get; init; }
    /// <summary>
    /// Memory as the machine starts with the board in it (<c>run.start</c>), written after the platform's: the Atari's screen is lower. One
    /// list for each size of the image, as <see cref="Variables"/>; empty for none.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<MemoryBytes>> RunStart { get; init; } = [];

    /// <summary>The part of a window that modules fill: all but the bytes the per-bank file fills (<see cref="BankHead"/>, <see cref="BankTail"/>).</summary>
    public AddressRange BankRoom(BoardWindow window) => new(window.Area.First + BankHead, window.Area.Last - BankTail);
    /// <summary>The window that a bank area of the build's map (<see cref="BankRoom"/>) is in.</summary>
    public BoardWindow WindowOf(AddressRange area) => BankWindows.Single(w => w.Area.Contains(area));
    /// <summary>All of the board's ROM the CPU can see: the areas the resident program fills, and the bank windows.</summary>
    public IEnumerable<AddressRange> RomAreas => CodeAreas.Concat(BankWindows.Select(w => w.Area));
    /// <summary>The size the image's banks are counted in: the largest window's, or without banks the first ROM area's.</summary>
    public int BankSize => BankWindows.Select(w => w.Area.Size).DefaultIfEmpty(CodeAreas[0].Size).Max();
    /// <summary>The size of the ROM areas the resident program fills, which an image with banks ends with.</summary>
    public int FixedSize => CodeAreas.Sum(a => a.Size);
    /// <summary>How many banks of <paramref name="size"/> bytes the fixed area takes, at the ROM's end.</summary>
    public int FixedBanks(int size) => (FixedSize + size - 1) / size;
    /// <summary>The banks of <see cref="BankSize"/> an image needs for modules in <paramref name="used"/> (a window, a bank in it) and the fixed area.</summary>
    public int BanksNeeded(IEnumerable<(BoardWindow Window, int Bank)> used) =>
        (used.Select(u => (u.Bank + 1) * u.Window.Area.Size).DefaultIfEmpty(0).Max() + BankSize - 1) / BankSize + FixedBanks(BankSize);
    /// <summary>Every option of every group, in order.</summary>
    public IEnumerable<BoardOption> AllOptions => Options.SelectMany(g => g.Options);
}

/// <summary>A bank window (<c>banks</c>): its addresses, whose size is a bank's, and the most banks of that size an image may have, the fixed area's included.</summary>
public sealed record BoardWindow(AddressRange Area, int Max)
{
    /// <summary>The fewest banks an image has (<c>min</c>), for a board of one size (AtariMax's 128).</summary>
    public int Min { get; init; } = 1;
}

/// <summary>A group of a board's options (<c>options</c>' member): a build names at most one; with <see cref="Required"/>, exactly one.</summary>
public sealed record BoardOptionGroup(string Name, IReadOnlyList<BoardOption> Options, bool Required);

/// <summary>
/// One of a board's options: the writer's settings it gives (the iNES mirroring bit), and the module parameters it sets
/// (from a module of the package, a startup file's among them, to its parameters).
/// </summary>
public sealed record BoardOption(string Name, string Group, IReadOnlyDictionary<string, int> Settings)
{
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, VariantParameter>> Parameters { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, VariantParameter>>();
}

/// <summary>
/// A board's rules (decision 2026-12-15): data with the reason the message gives. <see cref="Forbid"/> lists map kinds
/// (<c>chr</c>) and library modules a build for the board may not use.
/// </summary>
public sealed record BoardRules
{
    public IReadOnlyList<BoardForbid> Forbid { get; init; } = [];
    /// <summary>A program for the board has <c>main</c>: it cannot be a binary for another program to call (<c>needsMain</c>).</summary>
    public bool NeedsMain { get; init; }
    /// <summary>
    /// Why no interrupt handler may reach the board module's <c>select</c> (<c>selectOnlyInMain</c>, MMC1's: an interrupt
    /// between its writes breaks them), or null when one may.
    /// </summary>
    public string? SelectOnlyInMain { get; init; }

    /// <summary>The rule that forbids importing the library module <paramref name="module"/>, or null.</summary>
    public BoardForbid? ForbiddenImport(string module) => Forbid.FirstOrDefault(f => f.Import == module);

    /// <summary>The rule that forbids the map kind <paramref name="kind"/>, or null.</summary>
    public BoardForbid? ForbiddenKind(string kind) => Forbid.FirstOrDefault(f => f.Kind == kind);
}

/// <summary>
/// A map kind (<see cref="Kind"/>) or an import (<see cref="Import"/>) the board forbids, why, and how to fix it.
/// </summary>
public sealed record BoardForbid(string? Kind, string? Import, string Reason, string Fix);

/// <summary>The board a build is for and the options it names, from its <c>cartridge</c>.</summary>
internal sealed record Cartridge(Board Board, IReadOnlyList<BoardOption> Options)
{
    /// <summary>The writer's settings: the board's, then its options'.</summary>
    public IReadOnlyDictionary<string, int> Settings
    {
        get
        {
            var all = new Dictionary<string, int>(Board.FileSettings);
            foreach (var option in Options)
                foreach (var (key, value) in option.Settings) all[key] = value;
            return all;
        }
    }
}
