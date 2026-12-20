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
    /// <summary>The ROM the resident program fills, in the order the compiler fills it (<c>rom</c>).</summary>
    public required AddressRange[] CodeAreas { get; init; }
    /// <summary>The window in which one bank at a time is visible, or null for a board without banks (<c>banks.area</c>).</summary>
    public AddressRange? BankArea { get; init; }
    /// <summary>
    /// A program that does not fit <see cref="CodeAreas"/> in order is laid out again with adjacent areas joined into one, so
    /// that a function or table may be larger than one area (<c>joinRom</c>; NROM's $8000-$FFFF, review M27, finding 4).
    /// </summary>
    public bool JoinRom { get; init; }
    /// <summary>Most banks of <see cref="BankArea"/>'s size the image may have, with the fixed one (<c>banks.max</c>).</summary>
    public int MaxBanks { get; init; } = 1;
    /// <summary>The library module that selects banks, a module of the platform's package, or null (<c>module</c>).</summary>
    public string? BankModule { get; init; }

    /// <summary>RAM on the board, for the variables that do not fit in the machine's, or null (<c>ram</c>). The startup code clears it.</summary>
    public AddressRange? WorkRam { get; init; }
    /// <summary>The options a build chooses from, by group (<c>options</c>): at most one of each group.</summary>
    public IReadOnlyList<BoardOptionGroup> Options { get; init; } = [];
    /// <summary>The last bytes of every bank that the compiler fills (<c>eachBank.last</c>): MMC1's reset stub and the vectors.</summary>
    public int BankTail { get; init; }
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
    /// <summary>The bank register <c>grousy run</c> models (<c>run</c>); null: none (NROM).</summary>
    public BankRun? Run { get; init; }

    /// <summary>The part of <see cref="BankArea"/> that modules fill.</summary>
    public AddressRange? BankRoom => BankArea is { } area ? area with { Last = area.Last - BankTail } : null;
    /// <summary>Every option of every group, in order.</summary>
    public IEnumerable<BoardOption> AllOptions => Options.SelectMany(g => g.Options);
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

/// <summary>A map kind (<see cref="Kind"/>) or an import (<see cref="Import"/>) the board forbids, why, and how to fix it.</summary>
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
