using Grousy.Compiler.Syntax;
using Grousy.Cpu;

namespace Grousy.Compiler;

/// <summary>
/// Everything the compiler needs to know about a target machine: a platform package's description, read from its
/// <c>platform.json</c> (<see cref="Projects.PlatformFile"/>; roadmap "Platform packages: design").
/// </summary>
public sealed class Platform
{
    /// <summary>The name <c>--target</c> takes, and the package's folder (<c>c64</c>, <c>apple2</c>).</summary>
    public required string Name { get; init; }
    /// <summary>The package's own version (<c>platform.json</c>'s <c>version</c>), apart from the interface version; null if it gives none.</summary>
    public string? Version { get; init; }
    /// <summary>The machine's name in messages: "C64", "Apple II".</summary>
    public required string Title { get; init; }
    /// <summary>What the target is, for the help of <c>--target</c>: "Commodore 64", "Apple II with 64 KB under ProDOS 8".</summary>
    public required string Description { get; init; }
    public required CpuVariant Cpu { get; init; }

    /// <summary>The instructions of <see cref="Cpu"/>, which the checker, the backend and <c>grousy run</c> use.</summary>
    public InstructionSet InstructionSet => InstructionSet.For(Cpu);
    /// <summary>Where the program file is loaded.</summary>
    public required int LoadAddress { get; init; }
    /// <summary>Bytes placed at <see cref="LoadAddress"/> before the code, e.g. a BASIC SYS line.</summary>
    public required byte[] Header { get; init; }
    /// <summary>What <see cref="Header"/> is, in messages: "BASIC line"; null for a platform with no header.</summary>
    public string? HeaderName { get; init; }
    /// <summary>
    /// Zero-page bytes the program may use: first and last address of each range, inclusive, in the
    /// order the compiler fills them. A variable cannot cross from one range to the next, so the
    /// largest range comes first.
    /// </summary>
    public required (int First, int Last)[] ZeroPage { get; init; }
    /// <summary>Last RAM address usable for variables after the program.</summary>
    public required int RamEnd { get; init; }
    /// <summary>
    /// Memory that changes behind the program's back (I/O registers, bytes the system's interrupt
    /// changes): first and last address, inclusive. Variables placed there are volatile (spec 4).
    /// </summary>
    public required (int First, int Last)[] VolatileAreas { get; init; }
    /// <summary>Encoding of char and string literals without a prefix; null on the NES, where the program declares one (spec 2.1).</summary>
    public required CharEncoding? DefaultEncoding { get; init; }
    /// <summary>
    /// The writer of the program file (spec 12.2), a plug-in's (<see cref="PluginLoader"/>), resolved by the output step; null
    /// for a platform with no program file of its own, whose every build names a board that has one (the NES).
    /// </summary>
    public required PluginName? Writer { get; init; }
    /// <summary>The program file's extension: ".prg", ".xex", ".system"; null with <see cref="Writer"/>.</summary>
    public required string? FileExtension { get; init; }
    /// <summary>The kind of an overlay's file and of a binary without main: the program's, except on the Apple II, where they are plain binary files, not system files; null with no program file.</summary>
    public required PluginName? PlainWriter { get; init; }
    /// <summary>
    /// The cartridge boards a build's <c>cartridge</c> may name (spec 8.4, 12.2), the default first. On the
    /// NES every program is a cartridge (<see cref="CartridgeRequired"/>).
    /// </summary>
    public IReadOnlyList<Board> Boards { get; init; } = [];
    /// <summary>Every program is a cartridge, so the build names a board: the platform has no program file of its own (the NES; question 242 (c)).</summary>
    public bool CartridgeRequired => Writer is null;
    /// <summary>
    /// The platform's startup file (<c>startup</c>, spec 12.2 "Startup files"): a file name, found in the package's folder and
    /// then its parents' (<see cref="PlatformCatalog.LibraryFolders"/>); null when programs start in the compiler's part.
    /// </summary>
    public string? Startup { get; init; }
    /// <summary>
    /// Bool parameters of the startup file that say what the program uses (<c>startupUses</c>; provisional, question 257): each is true when a module
    /// other than the one that has it names one of its <c>module.name</c>s, or imports one of its <c>module</c>s.
    /// </summary>
    public IReadOnlyDictionary<string, (IReadOnlyList<(string Name, SourcePos Pos)> Names, SourcePos Pos)> StartupUses { get; init; } = new Dictionary<string, (IReadOnlyList<(string, SourcePos)>, SourcePos)>();
    /// <summary>The package's startup and per-bank files (its own and its boards'), which a build adds and no import loads.</summary>
    public IEnumerable<string> BuildFileNames => Boards.SelectMany(b => new[] { b.Startup, b.EachBankFile }).Append(Startup).OfType<string>().Distinct();
    /// <summary>
    /// The platform variants (decision 2026-12-15, "platform variants"), by group; each group's first is the default
    /// variant, the description as written. Empty for a platform without variants.
    /// </summary>
    public IReadOnlyList<VariantGroup> Variants { get; init; } = [];
    /// <summary>The variants this description was made with (<see cref="WithVariants"/>), one per group; empty for the description as written.</summary>
    public IReadOnlyList<string> ChosenVariants { get; init; } = [];
    /// <summary>The module parameters the chosen variants set: from a module of the package, or of one it extends, to its parameters.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, VariantParameter>> Parameters { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, VariantParameter>>();
    /// <summary>Makes the description with the variants a build names; set by the reader of a platform with variants.</summary>
    internal Func<IReadOnlyList<string>, Platform>? ApplyVariants { get; init; }

    /// <summary>
    /// The description with <paramref name="names"/> applied, at most one variant per group, already checked; a group none
    /// of them names keeps its default variant. This description when there are none.
    /// </summary>
    public Platform WithVariants(IReadOnlyList<string> names) => names.Count == 0 || ApplyVariants is null ? this : ApplyVariants(names);

    /// <summary>The variant named <paramref name="name"/>, or null.</summary>
    public PlatformVariant? Variant(string name) => Variants.SelectMany(g => g.Variants).FirstOrDefault(v => v.Name == name);
    /// <summary>
    /// RAM for variables, when code is in ROM (the NES): the variables' block goes there instead of after
    /// the program, and initial values are copied from ROM. Null: variables follow the program.
    /// </summary>
    public (int First, int Last)? VariableRam { get; init; }
    /// <summary>The extension of an overlay's file and of a binary without main (<see cref="PlainWriter"/>'s): ".bin" on the Apple II.</summary>
    public required string? BinaryExtension { get; init; }
    /// <summary>The label file's format: the one the platform's main emulator loads (question 138).</summary>
    public required LabelFormat Labels { get; init; }
    /// <summary>The label formats a build may choose with <c>--labels</c>: the package's own (its <c>labels/</c> folder) and the built-in ones.</summary>
    public IReadOnlyDictionary<string, LabelFormat> LabelFormats { get; init; } = LabelFormat.BuiltIn;
    /// <summary>The rest of <c>platform.json</c>'s run section: memory at start, idle input and the help's texts.</summary>
    public RunSection Run { get; init; } = RunSection.None;
    /// <summary>ROM and I/O, where <c>grousy run</c> finds no program code: first and last address, inclusive.</summary>
    public required (int First, int Last)[] Rom { get; init; }

    public int CodeStart => LoadAddress + Header.Length;

    public bool IsVolatile(int first, int last) => VolatileAreas.Any(a => first <= a.Last && last >= a.First);

    /// <summary>The package's folder: its <c>platform.json</c> and the platform's library modules (spec 2.2, 13 "Platform packages").</summary>
    public required string Folder { get; init; }

    /// <summary>Where the package was found (spec 13, "Platform packages").</summary>
    public PackageSource Source { get; init; }

    /// <summary>
    /// The package's plug-in, the DLL its <c>platform.json</c>'s <c>plugin</c> field names in its folder (decision 2026-12-16,
    /// question 239), its path as the field's name; null when the package has none.
    /// </summary>
    public PluginName? Plugin { get; init; }

    /// <summary>The package carries a DLL, a plug-in, which runs when you build (spec 13).</summary>
    public bool HasPlugin => Plugin is not null;

    /// <summary>
    /// The package whose library this one's extends (<c>extends</c>, decision 2026-12-15): <c>import</c> looks in this package's
    /// folder, then the parent's (<see cref="PlatformCatalog.LibraryFolders"/>). Null for a package that extends none.
    /// </summary>
    public string? Extends { get; init; }
    /// <summary>Where <c>platform.json</c> gives <see cref="Extends"/>, for errors about the parent.</summary>
    public SourcePos ExtendsAt { get; init; }
    /// <summary>
    /// The parameters that variants and board options set of modules the package's own folder lacks: a parent's, which only a
    /// catalog finds (<see cref="PlatformCatalog.ParentParameterError"/>). Empty for a package that extends none.
    /// </summary>
    internal IReadOnlyCollection<ParentParameters> ParentParameters { get; init; } = [];
}

/// <summary>Where a platform package was found (spec 13, "Platform packages").</summary>
public enum PackageSource
{
    /// <summary>In <c>platforms/</c> next to the compiler: shipped with it, never uninstalled.</summary>
    BuiltIn,
    /// <summary>In <c>platforms/</c> of the user's folder, by <c>grousy platform install</c>.</summary>
    Installed,
    /// <summary>A folder the project file's <c>platforms</c> names.</summary>
    Project,
}

/// <summary>Bytes <c>grousy run</c> writes at an address: one byte filling a range, or a list of bytes from an address.</summary>
public sealed record MemoryBytes(int Address, byte[] Bytes);

/// <summary>
/// What <c>platform.json</c>'s <c>run</c> section says of the machine <c>grousy run</c> models (spec 13 "Platform packages";
/// field names provisional, question 238): memory as the machine starts (<c>start</c>), the input registers and OS
/// variables as nothing pressed (<c>idle</c>, written after <c>start</c>), and the help's texts on where <c>--screen</c>
/// reads, what idle input reads and which chips are not modelled.
/// </summary>
public sealed record RunSection
{
    public static readonly RunSection None = new();
    public IReadOnlyList<MemoryBytes> Start { get; init; } = [];
    public IReadOnlyList<MemoryBytes> Idle { get; init; } = [];
    /// <summary>The text screen <c>--screen</c> reads, or null.</summary>
    public RunScreen? Screen { get; init; }
    /// <summary>Where <c>--screen</c> reads the text screen, for the help: "$0400 on the C64".</summary>
    public string? ScreenHelp { get; init; }
    /// <summary>What the machine's input reads at the start of a run, for the help, or null.</summary>
    public string? IdleHelp { get; init; }
    /// <summary>The machine's chips that <c>grousy run</c> does not model, for the help ("VIC-II, SID or CIA"), or null.</summary>
    public string? Unmodelled { get; init; }
    /// <summary>The text console that the ROM's printing writes to, on <see cref="Screen"/>, or null.</summary>
    public RunConsole? Console { get; init; }
    /// <summary>The ROM routines, in the order the help lists them.</summary>
    public IReadOnlyList<RunRoutine> Routines { get; init; } = [];
    /// <summary>The whole file loads at the platform's load address (<c>load</c> "file"), not the image at its own.</summary>
    public bool LoadsFile { get; init; }
    /// <summary>The program's startup code calls ROM routines (the Apple II's), so tests' runs need them too.</summary>
    public bool StartupCallsRom { get; init; }
    /// <summary>The machine's chips, a plug-in's device model (<c>run.devices</c>, the NES's <c>nes.devices</c>), or null for plain RAM.</summary>
    public PluginName? Devices { get; init; }
    /// <summary>What the devices model, for the help ("PPU memory and sprite memory (not pixels); ..."), or null (<c>run.help.devices</c>).</summary>
    public string? DevicesHelp { get; init; }
}

/// <summary>
/// A ROM routine of <c>platform.json</c>'s <c>run.routines</c> (decision 2026-12-15, "a library of named ROM routines";
/// field names provisional, question 238 (j)): at <paramref name="Address"/>, the library's routine
/// <paramref name="Routine"/> (a plug-in's, <see cref="Grousy.Plugins.IRomRoutine"/>), with its settings.
/// </summary>
public sealed record RunRoutine(int Address, string Routine)
{
    /// <summary>The ROM's name for it, which the help and messages give ("CHROUT"); the routine's name by default.</summary>
    public string Name { get; init; } = Routine;
    /// <summary>What the help says after the name and address, or "".</summary>
    public string Note { get; init; } = "";
    /// <summary>Registers (a byte) and flags (0 or 1) set as the routine returns (<c>print</c>, <c>return</c>).</summary>
    public IReadOnlyList<(string Register, byte Value)> Set { get; init; } = [];
    /// <summary>Memory written (<c>return</c>), as <see cref="RunSection.Start"/>'s.</summary>
    public IReadOnlyList<MemoryBytes> Write { get; init; } = [];
    /// <summary>Why the run stops (<c>stop</c>).</summary>
    public string? Message { get; init; }
    /// <summary>Where <c>platform.json</c> gives the routine's name, and its object.</summary>
    public SourcePos At { get; init; }
    public SourcePos Pos { get; init; }
    /// <summary>The settings given (<c>set</c>, <c>write</c>, <c>message</c>) and where, checked against the routine when a run binds it.</summary>
    public IReadOnlyList<(string Name, SourcePos At)> Given { get; init; } = [];
}

/// <summary>
/// The text console of <c>platform.json</c>'s <c>run.console</c> (field names provisional, question 238 (j)): the bytes
/// that hold the cursor, the window that lines wrap and scroll in, the control codes, and the screen code each printed
/// code stores. A printed code is masked first (<see cref="Mask"/>), then is a control or stores a screen code; other
/// codes do nothing. Addresses are of the bytes; a window's edge without a byte is the screen's.
/// </summary>
public sealed record RunConsole
{
    /// <summary>The cursor's row and column.</summary>
    public required int Row { get; init; }
    public required int Column { get; init; }
    /// <summary>A byte set to 0 with the column (the Atari's COLCRS is two bytes).</summary>
    public int? ColumnHigh { get; init; }
    /// <summary>Two bytes that point to the cursor's row, which characters are stored through (the Apple II's BASL).</summary>
    public int? Line { get; init; }
    /// <summary>The window's left column and right column (inclusive), or its width from column 0.</summary>
    public int? Left { get; init; }
    public int? Right { get; init; }
    public int? Width { get; init; }
    /// <summary>The window's top row and the row below its bottom.</summary>
    public int? Top { get; init; }
    public int? Bottom { get; init; }
    /// <summary>Up from the window's top row goes to its bottom row, and down from the bottom to the top (the Atari's).</summary>
    public bool RowsWrap { get; init; }
    /// <summary>The screen code that clearing and scrolling write.</summary>
    public byte Blank { get; init; }
    /// <summary>Codes from <c>From</c> on are ANDed with the byte at <c>Address</c> (the Apple II's INVFLG).</summary>
    public (int Address, int From)? Mask { get; init; }
    /// <summary>Each character also writes the byte at <c>From</c> to color memory at <c>To</c>, a byte per cell (the C64's).</summary>
    public (int From, int To)? Color { get; init; }
    public required IReadOnlyDictionary<int, ConsoleControl> Controls { get; init; }
    /// <summary>The screen code each of the 256 codes stores, or -1.</summary>
    public required int[] Codes { get; init; }
}

/// <summary>What a control code does to the console's cursor and window.</summary>
public enum ConsoleControl
{
    /// <summary>The left edge of the next line (scrolling at the bottom), and a new line in the run's output.</summary>
    NewLine,
    /// <summary>The next line, the column unchanged (scrolling at the bottom).</summary>
    LineFeed,
    /// <summary>Blanks the window and puts the cursor at its top left.</summary>
    Clear,
    /// <summary>The cursor to the window's top left.</summary>
    Home,
    /// <summary>A row up or down, stopping at the window's edge or wrapping (<see cref="RunConsole.RowsWrap"/>).</summary>
    Up,
    Down,
    /// <summary>A column left or right, stopping at the window's edge.</summary>
    Left,
    Right,
    /// <summary>A column left (stopping at the edge), then blanks the cell there (the Atari's backspace).</summary>
    Erase,
    /// <summary>A column left; from the left edge, the right edge of the row above (the Apple II's backspace).</summary>
    Back,
}

/// <summary>
/// The text screen of <c>platform.json</c>'s <c>run.screen</c>: its address, or with <paramref name="Pointer"/> the address
/// of the two bytes that hold it; its size; each row's address when rows do not follow each other; and the character
/// each screen code shows as.
/// </summary>
public sealed record RunScreen(int Address, bool Pointer, int Columns, int Rows, int[]? RowAddresses, char[] Chars);

/// <summary>
/// A name <c>platform.json</c> gives a plug-in's part (a file writer), kept as text where the package is read and resolved
/// when the output step or a run loads the plug-ins (decision 2026-12-14: never while checking or in the language server).
/// </summary>
/// <param name="Field">The field that names it (<c>file.writer</c>), for the error when no plug-in provides it.</param>
/// <param name="Name">The name.</param>
/// <param name="At">Where <c>platform.json</c> gives it.</param>
public sealed record PluginName(string Field, string Name, SourcePos At);

/// <summary>A group of platform variants, of which a build names at most one; the first is the default variant.</summary>
public sealed record VariantGroup(string Name, IReadOnlyList<PlatformVariant> Variants);

/// <summary>One platform variant: its name, its group and its title.</summary>
public sealed record PlatformVariant(string Name, string Group, string Title);

/// <summary>A parent's module whose parameters a variant or a board's option sets: each one's name and value, and the places in <c>platform.json</c>.</summary>
internal sealed record ParentParameters(string Module, SourcePos Pos, IReadOnlyList<(string Name, SourcePos Pos, VariantParameter Value)> Settings);

/// <summary>A module parameter a variant sets: its value (a bool as 1 or 0), the variant, and where platform.json gives it.</summary>
public sealed record VariantParameter(long Value, bool IsBool, string Variant, SourcePos Pos);
