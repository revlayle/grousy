using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;
using Grousy.Plugins;
using System.Text;
using Grousy.Cpu;

namespace Grousy.Compiler.Tools;

/// <summary>
/// What <c>grousy run</c> knows of one platform beyond the CPU (review code-quality-tools 1): memory as the
/// machine starts, how a program file loads and the bus it runs on, what happens between instructions,
/// stand-ins for a few ROM routines, and the text screen. A platform's package describes it in its run section
/// (<see cref="RunSection"/>), from which this class makes the machine; a package whose machine has chips names a plug-in's
/// model of them (<see cref="RunSection.Devices"/>, the NES's, run by <see cref="DeviceMachine"/>). The runners
/// (<see cref="Runner"/>, the tests' run) have no test on the platform.
/// </summary>
internal partial class Machine
{
    /// <summary>The platform's machine, for a run of <paramref name="program"/> (whose overlay files the machine's disk holds).</summary>
    /// <exception cref="RunError">The platform has no model in <c>grousy run</c>.</exception>
    public static Machine For(Platform platform, CompileResult? program = null)
    {
        if (!HasModel(platform))
            throw new RunError(new Message($"grousy run has no model of the {platform.Title}.", "Use an emulator to run the program", "E0733"));
        var machine = platform.Run.Devices is null ? new Machine() : new DeviceMachine();
        (machine._run, machine.Platform, machine.Overlays, machine.Cartridge) = (platform.Run, platform, program?.Overlays ?? [], program?.Run);
        if (program is not null) machine.BindPlugins();     // a run loads the plug-ins and checks the routines and devices before it starts
        return machine;
    }

    /// <summary>Whether <c>grousy run</c> models the platform: its package has a run section.</summary>
    public static bool HasModel(Platform platform) => !ReferenceEquals(platform.Run, RunSection.None);

    /// <summary>The platform's run section (<c>platform.json</c>).</summary>
    private RunSection _run = RunSection.None;

    /// <summary>The platform the machine runs.</summary>
    public Platform Platform { get; private set; } = null!;

    /// <summary>The build's overlay files, which the file routines read as the disk.</summary>
    public IReadOnlyList<OverlayFile> Overlays { get; private set; } = [];

    /// <summary>The build's board and ROM, when it is a cartridge.</summary>
    private RunFacts? Cartridge { get; set; }

    /// <summary>State that routines share for a run (the KERNAL's file name), made on first use.</summary>
    private readonly Dictionary<Type, object> _shared = [];

    public T Shared<T>(Func<T> make) where T : class
    {
        if (!_shared.TryGetValue(typeof(T), out var found)) _shared[typeof(T)] = found = make();
        return (T)found;
    }

    /// <summary>A ROM routine at its address, bound to its settings.</summary>
    private sealed record StandIn(int Address, RoutineCall Run);

    /// <summary>
    /// The routines at the run section's addresses, bound: loaded from the plug-ins (<see cref="PluginLoader.Routines"/>)
    /// and checked against them (<see cref="PlatformFile.CheckRoutines"/>) the first time a run needs them. An unknown
    /// name, a setting the routine does not take, or a plug-in that does not load is an error at its place in <c>platform.json</c>.
    /// </summary>
    private IReadOnlyList<StandIn> Routines => _routines ??= Bind();

    private IReadOnlyList<StandIn>? _routines;

    /// <summary>Binds the routines now (<see cref="Routines"/>), so that their errors come before the run starts.</summary>
    internal virtual void BindPlugins() => _ = Routines;

    private List<StandIn> Bind()
    {
        if (_run.Routines.Count == 0) return [];
        var library = PluginLoader.Routines(Platform, _run.Routines[0].At);
        PlatformFile.CheckRoutines(_run, library);
        return [.. _run.Routines.Select(r => new StandIn(r.Address, library[r.Routine].Bind(new RoutineSettings(
            [.. r.Set.Select(s => new KeyValuePair<string, int>(s.Register, s.Value))], [.. r.Write.Select(w => new Segment(w.Address, w.Bytes))], r.Message))))];
    }

    /// <summary>
    /// The help's sentence on this machine in <c>grousy run</c> (review R6, suggestion 3): what its devices model
    /// (<c>run.help.devices</c>) and its stand-ins, as "On the C64: ...". Read from the data: the help loads no plug-in.
    /// </summary>
    public string Help => $"On the {Platform.Title}: {(_run.DevicesHelp is { } devices ? _run.Routines.Count == 0 ? devices : $"{devices}; {StandIns}" : StandIns)}.";

    /// <summary>Where <c>--screen</c> reads the text screen on this machine, for the help: "$0400 on the C64" (<c>run.help.screen</c>).</summary>
    public string? ScreenHelp => _run.ScreenHelp;

    /// <summary>The machine's chips that <c>grousy run</c> does not model, for the help ("VIC-II, SID or CIA"), or null (<c>run.help.unmodelled</c>).</summary>
    public string? UnmodelledChips => _run.Unmodelled;

    /// <summary>What the machine's input reads at the start of a run, for the help ("the C64's $DC00 and $DC01 are $FF"), or null (<c>run.help.idle</c>).</summary>
    public string? IdleInput => _run.IdleHelp;

    /// <summary>The routines with stand-ins, for the message when the run reaches another ROM address and for the help.</summary>
    public string StandIns => _run.Routines.Count == 0 ? "none" : string.Join(", ", _run.Routines.Select(s => $"{s.Name} ${s.Address:X4}{(s.Note == "" ? "" : " " + s.Note)}"));

    /// <summary>
    /// Sets up memory as after the machine starts, before the program is loaded: the run section's <c>start</c>, then its
    /// <c>idle</c> input (decision 2026-11-21, question 175); between them the board's, for the size of the image.
    /// </summary>
    public void Start(Ram ram)
    {
        var board = Cartridge is { Board: { RunStart.Count: > 0 } b, Rom: var rom } ? Board.ForSize(b.RunStart, b.RunsFromRam ? 1 : Math.Max(1, rom.Sum(r => r.Bytes.Length) / b.CodeAreas[0].Size)) : [];
        foreach (var bytes in _run.Start.Concat(board).Concat(_run.Idle))
            for (int i = 0; i < bytes.Bytes.Length; i++) ram.Bytes[(bytes.Address + i) & 0xFFFF] = bytes.Bytes[i];
    }

    /// <summary>The program that was loaded (<see cref="Load"/>).</summary>
    protected CompileResult? Program { get; private set; }

    /// <summary>
    /// Loads <paramref name="program"/>'s file into <paramref name="ram"/> and returns the bus the CPU runs
    /// on: the RAM itself, unless the machine has chips on its bus (the NES). By default the image goes
    /// to its load address.
    /// </summary>
    /// <param name="input">The input, for a machine that reads it (the NES's pads, <see cref="NesPads"/>); others ignore it.</param>
    public IBus Load(CompileResult program, Ram ram, MachineInput? input = null)
    {
        Program = program;
        return LoadFile(program, ram, input);
    }

    /// <summary>
    /// The machine's chips of type <typeparamref name="T"/> (the NES plug-in's <c>NesBus</c>), or null when it has none
    /// (architecture review finding 10): one accessor, where callers cast the machine.
    /// </summary>
    public virtual T? Chips<T>() where T : class => null;

    /// <summary>
    /// See <see cref="Load"/>. With the run section's <c>load</c> "file", the whole file goes to the platform's load
    /// address: the Apple II's system file is one block at $2000, which its startup code moves into place (spec 12.2). A
    /// cartridge's ROM is on the bus, not in RAM, its banks as the board's bank register selects them.
    /// </summary>
    protected virtual IBus LoadFile(CompileResult program, Ram ram, MachineInput? input)
    {
        if (program.Run is { Rom.Count: > 0 } or { Banks.Length: > 0 })
        {
            _romIrqVector = IrqVector(ram);
            return _cartridge = new RomBus(ram, program.Run.Rom, program.Run.Banks, program.Run.Board!, BankRegister(program.Run));
        }
        if (_run.LoadsFile) ram.Load((ushort)program.Platform.LoadAddress, program.File);
        else ram.Load((ushort)program.LoadAddress, program.Image);
        return ram;
    }

    /// <summary>The bus of a run of a cartridge.</summary>
    private RomBus? _cartridge;

    /// <summary>The board's bank register (its <c>run</c>), for a cartridge with banks.</summary>
    private IBankRegister? BankRegister(RunFacts run)
    {
        if (run.Banks.Length == 0) return null;
        var windows = DeviceMachine.Windows(run.Board!);
        return (PluginLoader.BankModel(Platform, run.Board!) ?? throw new RunError(new Message($"grousy run has no model of the bank register of the board '{run.Board!.Name}', which names none in its \"run\".", "Use an emulator of the machine to run it", "E1041")))
            .Start(new BankStart(run.Banks.Length / windows[0].Size, windows));
    }

    /// <summary>
    /// After each instruction: the chips' time passes (the NES's frames). Returns whether that raised
    /// an interrupt the CPU took (the NES's NMI).
    /// </summary>
    public virtual bool AfterStep(Cpu6502 cpu) => false;

    /// <summary>The place (<see cref="Backend.CodePlace"/>) of the code at <paramref name="pc"/>: the address, or with banks the bank selected now.</summary>
    public virtual int PlaceOf(int pc) => _cartridge is { HasBanks: true } ? Program!.Run.PlaceOf(pc, _cartridge.BankAt) : pc;

    /// <summary>The byte at <paramref name="address"/> as the CPU sees it, read without the bus's side effects (RAM mirrors).</summary>
    public virtual byte Peek(Ram ram, int address) => ram.Bytes[address];

    /// <summary>
    /// A <c>brk</c> goes through the program's IRQ handler instead of stopping the run: on the NES,
    /// when the program sets the IRQ vector (decision 2026-11-15). The other machines run without their
    /// ROMs, so a brk there stops the run.
    /// </summary>
    public virtual bool RunsBrk => false;

    /// <summary>The bytes at the CPU's IRQ vector as a cartridge's run starts, which stand for the ROM's; null without one.</summary>
    private int? _romIrqVector;

    private static int IrqVector(Ram ram) => ram.Bytes[0xFFFE] | ram.Bytes[0xFFFF] << 8;

    /// <summary>
    /// Whether an IRQ of <c>--irq</c> reaches the program. A C64 cartridge's startup turns interrupts on for the KERNAL, and until the
    /// program sets the vector at $FFFE they are the KERNAL's, which the run does not have: none is raised.
    /// </summary>
    /// <remarks>With the vector in the cartridge's own ROM (the C64's <c>ultimax</c>), it is the program's when its <c>data</c> sets it.</remarks>
    public bool TakesIrq(Ram ram) => _romIrqVector is not { } rom || (InCartridge(0xFFFE) ? Cartridge!.SetsIrqVector : IrqVector(ram) != rom);

    /// <summary>Whether <paramref name="pc"/> is a routine with a stand-in, and not the cartridge's ROM in its place.</summary>
    public bool Has(int pc) => _run.Routines.Any(s => s.Address == pc) && !InCartridge(pc);

    private bool InCartridge(int address) => Cartridge is { Rom: var rom } && rom.Any(r => address >= r.Address && address < r.Address + r.Bytes.Length);

    /// <summary>
    /// Does the work of the routine at <paramref name="pc"/> (the caller then returns as rts would). Text
    /// printed goes to <paramref name="output"/>. Returns why the run stops, or null.
    /// </summary>
    public string? Call(int pc, Cpu6502 cpu, Ram ram, StringBuilder output) => Routines.Single(s => s.Address == pc).Run(new RunView(this, cpu, ram, output));

    /// <summary>
    /// The text screen's address in <paramref name="ram"/> (in PPU memory on the NES), columns and rows: <c>run.screen</c>'s,
    /// its address read from its pointer when it has one; none (0, 0, 0) without one.
    /// </summary>
    public virtual (int Address, int Columns, int Rows) Screen(Ram ram) => _run.Screen is not { } s ? (0, 0, 0)
        : (s.Pointer ? ram.Bytes[s.Address] | ram.Bytes[(s.Address + 1) & 0xFFFF] << 8 : s.Address, s.Columns, s.Rows);

    /// <summary>A byte of screen memory as text: the character <c>run.screen.chars</c> gives it, else '#'.</summary>
    private char ScreenChar(byte code) => _run.Screen?.Chars[code] ?? '#';

    /// <summary>The address of the screen's row <paramref name="row"/>: <c>run.screen.rowAddresses</c>, else rows follow each other.</summary>
    protected int RowAddress(Ram ram, int row)
    {
        if (_run.Screen?.RowAddresses is { } rows) return rows[row];
        var (address, columns, _) = Screen(ram);
        return address + row * columns;
    }

    /// <summary>The screen's lines as text, without trailing spaces.</summary>
    public virtual IReadOnlyList<string> ScreenText(Ram ram)
    {
        var (_, columns, rows) = Screen(ram);
        return Enumerable.Range(0, rows).Select(r => new string(Enumerable.Range(0, columns)
            .Select(c => ScreenChar(ram.Bytes[(RowAddress(ram, r) + c) & 0xFFFF])).ToArray()).TrimEnd()).ToList();
    }
}

/// <summary>Input a run gives its machine, which the machine that reads that kind takes (architecture review finding 10).</summary>
public abstract record MachineInput;

/// <summary>The NES's controllers: the buttons of pad 1 or 2 in a frame (<see cref="Grousy.Plugins.DeviceStart.Input"/>).</summary>
public sealed record NesPads(Func<long, int, byte> Buttons) : MachineInput;
