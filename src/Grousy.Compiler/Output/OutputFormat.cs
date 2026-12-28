using Grousy.Compiler.Backend;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Plugins;

namespace Grousy.Compiler;

/// <summary>
/// The kind of a program file (spec 12.2): a writer from a plug-in (<see cref="IFileWriter"/>, loaded by
/// <see cref="PluginLoader"/>), and the build that adds what the file needs to the startup code and around the program
/// (<see cref="Begin"/>). The builder asks the output instead of testing which machine it builds for.
/// </summary>
internal sealed class OutputFormat(IFileWriter writer)
{
    /// <summary>The plug-in's writer.</summary>
    public IFileWriter Writer => writer;

    /// <summary>
    /// The report's first line lists one range from the lowest to the highest address, since the file
    /// holds the gaps between the areas (a .prg); otherwise each run of bytes.
    /// </summary>
    public bool HoldsGaps => writer.HoldsGaps;

    /// <summary>
    /// The file holding <paramref name="segments"/> (merged runs of bytes), for an overlay, a binary, or a
    /// program of a kind with no file of its own (<see cref="OutputBuild.File"/>).
    /// </summary>
    /// <param name="first">The lowest address of the segments.</param>
    /// <param name="image">The segments' bytes from <paramref name="first"/> on, gaps as zeros.</param>
    /// <param name="run">Where a program starts, for a file that names it (a .xex); null for an overlay or a binary.</param>
    public byte[] FileOf(int first, byte[] image, IReadOnlyList<(int Address, byte[] Bytes)> segments, int? run) =>
        writer.Write(new FileImage(first, image, [.. segments.Select(s => new Segment(s.Address, s.Bytes))], run));

    /// <summary>The banks of ROM the file holds when the program needs <paramref name="needed"/> (<see cref="IFileWriter.BankCount"/>), at least that many.</summary>
    public int BankCount(int needed) => Math.Max(needed, writer.BankCount(needed));

    /// <summary>The file of an image the build laid out itself (a cartridge's ROM, a system file).</summary>
    public byte[] Write(FileImage image) => writer.Write(image);

    /// <summary>
    /// The build of one program in this kind of file: a cartridge's when the program has a board, whatever its writer (with
    /// the NES's own facts for <c>ines</c>, and a class of its own for a board whose program runs from RAM); the Apple II's system file, whose areas the compiler moves (<c>build.move_areas</c>);
    /// else the plain build, also a binary's, which no board starts.
    /// </summary>
    public OutputBuild Begin(OutputBuild.Inputs inputs) => (writer.Name, OnBoard: inputs.Program is { IsBinary: false, Layout.Cartridge: not null }) switch
    {
        (_, true) when inputs.Program.Layout.Cartridge!.Board.RunsFromRam => new RamCartridgeBuild(inputs),
        ("ines", true) => new InesBuild(inputs),
        (_, true) => new CartridgeBuild(inputs),
        ("prodos", _) => new ProDosSystemBuild(inputs),
        _ => new OutputBuild(inputs),
    };
}

/// <summary>
/// One program's build in its kind of file (<see cref="OutputFormat.Begin"/>): what the startup code and
/// the program get beyond what every platform's get, and the file, the labels' places and the report's
/// lines. This base adds nothing, and the file is <see cref="OutputFormat.FileOf"/> of the image: a .prg
/// or a .xex. Its steps are called in the build's order: <see cref="Planned"/> once the variables are
/// placed, the startup items, <see cref="Settled"/> after each assembly, then <see cref="File"/>.
/// </summary>
internal class OutputBuild(OutputBuild.Inputs inputs)
{
    /// <summary>The 6502's vectors, which a cartridge's ROM holds, by the names a board's <c>vectors.required</c> uses.</summary>
    public static readonly IReadOnlyList<(string Name, int Address)> Vectors = [("reset", 0xFFFC), ("nmi", 0xFFFA), ("irq", 0xFFFE)];

    /// <summary>What every build step reads: the program, its platform, the functions' labels and the startup code's first label.</summary>
    internal sealed record Inputs(CheckedProgram Program, Platform Platform, OutputFormat Format, Func<FunctionSymbol, Label> LabelOf, Label Start,
        Func<FunctionSymbol, IReadOnlyList<AsmItem>> ItemsOf);

    protected CheckedProgram Program => inputs.Program;
    protected Platform Platform => inputs.Platform;
    protected OutputFormat Format => inputs.Format;
    protected Label Start => inputs.Start;
    protected Func<FunctionSymbol, Label> LabelOf => inputs.LabelOf;
    /// <summary>A function's items, for one the build places itself (a per-bank file's).</summary>
    protected Func<FunctionSymbol, IReadOnlyList<AsmItem>> ItemsOf => inputs.ItemsOf;

    /// <summary>Where the program starts: at the startup code, or at the file's load address where the system starts the file there.</summary>
    public virtual int Entry => Start.Address;

    /// <summary>Bytes before an aligned global in the image: zeros, or $FF in ROM, as erased ROM reads.</summary>
    public virtual byte Padding => 0;

    /// <summary>The program sets the IRQ vector, so <c>grousy run</c> runs its handler on <c>brk</c> (spec 12.2).</summary>
    public virtual bool SetsIrqVector => false;

    /// <summary>The variables are placed (<paramref name="plan"/>): checks of the image that come before assembly.</summary>
    public virtual void Planned(RamPlan plan) { }

    /// <summary>Before any check of the allocation: a cartridge leaves out startup data that its image does not hold.</summary>
    public virtual void Allocated(RamPlan plan) { }

    /// <summary>The error for <paramref name="g"/>, <c>data</c> with an address on the bytes at the end of every bank (<see cref="Board.BankTail"/>).</summary>
    protected static CompileError CoversTail(VariableSymbol g, AddressRange range, AddressRange tail, Board board) =>
        new(g.Pos, $"'{g.Name}' at {range} covers the reset stub ({tail}), which the board '{board.Name}' needs at the end of every bank.", "Move the data below it", "E0114");

    /// <summary>What follows the startup file's <c>reset</c>: the Apple II's routine that moves the areas into place.</summary>
    public virtual IEnumerable<AsmItem> AfterReset() => [];

    /// <summary>The label <c>build.move_areas</c> stands for (spec 12.2), or null where the build moves no areas.</summary>
    public virtual Label? MoveAreas => null;

    /// <summary>
    /// Where the startup file is when it is not in the program's own areas: the unit of a bank (<see cref="CodePlace.BankUnit"/>) and the part
    /// of the bank it may fill. The build then places <c>reset</c> itself (<see cref="AfterCode"/>), and the program starts with the compiler's part. Null: with the program.
    /// </summary>
    public virtual (string Unit, AddressRange Area)? StartupBank => null;

    /// <summary>The label <c>build.moves</c> stands for (spec 12.2), or null where the startup code copies no program.</summary>
    public virtual Label? Moves => null;

    /// <summary>What follows the functions: the interrupt vectors of a cartridge.</summary>
    public virtual IEnumerable<AsmItem> AfterCode() => [];

    /// <summary>What of <paramref name="areas"/> the startup code and the program may fill from the start: on a cartridge, not the startup file's header there.</summary>
    public virtual IReadOnlyList<AddressRange> CodeAreas(IReadOnlyList<AddressRange> areas, RamPlan plan) => areas;

    /// <summary>
    /// The program areas to lay the program out in again when it did not fit in <paramref name="areas"/>, or
    /// null for none: NROM's two areas joined into one, so that a function may cross from one to the other.
    /// </summary>
    public virtual IReadOnlyList<AddressRange>? Rejoined(IReadOnlyList<AddressRange> areas) => null;

    /// <summary>After an assembly: the check of where the program's own variables are, against what the layout found (a cartridge's ROM).</summary>
    public virtual void CheckVariables(AssembledCode code) { }

    /// <summary>
    /// After an assembly: false when the program must be assembled again because what the startup code
    /// does depends on where the code went (the Apple II's copies).
    /// </summary>
    public virtual bool Settled(AssembledCode code) => true;

    /// <summary>The error for a program that does not fit, <paramref name="noRoom"/>, with what the board holds; null to report it as it is.</summary>
    public virtual CompileError? Full(CompileError noRoom) => null;

    /// <summary>A cartridge's ROM as the CPU sees it, which <c>grousy run</c> puts in memory: each area's address and bytes; empty for a file loaded into RAM.</summary>
    public virtual IReadOnlyList<(int Address, byte[] Bytes)> Rom => [];

    /// <summary>A cartridge's banks in order, which <c>grousy run</c> shows in the board's bank windows as its bank register selects them; empty without banks, and where the machine's chips lay out the file.</summary>
    public virtual byte[] Banks => [];

    /// <summary>The program file. <paramref name="image"/> holds every byte from <paramref name="first"/> to the highest address used, gaps as zeros.</summary>
    /// <param name="banks">The modules in banks, in the order the main file imports them (the order a bank is filled in, spec 8.5).</param>
    public virtual byte[] File(AssembledCode code, RamPlan plan, int first, byte[] image, IReadOnlyList<Module> banks) =>
        inputs.Format.FileOf(first, image, code.Segments, Program.IsBinary ? null : Start.Address);

    /// <summary>A label's place given its name and address, for a label format that names places (<see cref="LabelFormat.Write"/>); null where the file has none.</summary>
    public virtual Func<string, int, LabelPlace?>? LabelPlaces(IReadOnlyList<Module> banks) => null;

    /// <summary>The report's lines about the file, after the line of the code and data.</summary>
    public virtual IEnumerable<string> ReportLines(RamPlan plan) => [];
}
