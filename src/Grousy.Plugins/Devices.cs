namespace Grousy.Plugins;

/// <summary>
/// A machine's chips that act between instructions (the NES's PPU, controllers and mappers), for <c>grousy run</c>
/// (decisions 2026-12-14, "three tiers", and 2026-12-15): a package's plug-in provides them, and its <c>platform.json</c>
/// names them in <c>run.devices</c>. The chips sit on the CPU's bus: every read and write the program makes goes to them,
/// and after each instruction their time passes.
/// </summary>
public interface IDeviceModel
{
    /// <summary>The name <c>run.devices</c> gives: the plug-in's name, a dot, then the model's (<c>nes.devices</c>).</summary>
    string Name { get; }

    /// <summary>
    /// The machine has no ROM to stop a <c>brk</c>: when the program sets the IRQ vector, a <c>brk</c> runs the program's IRQ
    /// handler instead of stopping the run (the NES, decision 2026-11-15).
    /// </summary>
    bool BrkRunsIrqHandler { get; }

    /// <summary>The chips for one run of a program.</summary>
    /// <exception cref="ProgramNotModelledException">The program needs chips the model does not have (a mapper).</exception>
    IDevices Start(DeviceStart start);
}

/// <summary>What the chips get when a run starts.</summary>
/// <param name="File">The program's file, as the writer made it (the .nes image).</param>
/// <param name="Memory">
/// The 64 KB the CPU addresses, which the chips own for the run: the program's variables are read from here, so RAM the
/// program sees belongs at its own address (a mirror maps to the first copy), and ROM the CPU sees now is copied here.
/// </param>
public sealed record DeviceStart(byte[] File, byte[] Memory)
{
    /// <summary>
    /// The input a run gives: the state of input port 1, 2, ... (the second argument) in a frame (the first), for the chips that
    /// read it (the NES's pads: bit 7 A, then B, Select, Start, Up, Down, Left, bit 0 Right). Null: nothing pressed.
    /// </summary>
    public Func<long, int, byte>? Input { get; init; }

    /// <summary>The cartridge board's bank register (its <c>run</c>), which the chips pass the CPU's accesses to; null: the board has none.</summary>
    public IBankModel? Banks { get; init; }

    /// <summary>The cartridge board's bank windows, which the chips pass to <see cref="Banks"/> with the count of banks; none without banks.</summary>
    public IReadOnlyList<BankWindow> BankWindows { get; init; } = [];

    /// <summary>The characters the program's default encoding gives to bytes, for a screen of tile numbers (the NES's nametable).</summary>
    public IReadOnlyDictionary<int, char> Characters { get; init; } = new Dictionary<int, char>();
}

/// <summary>A program the chips cannot run, such as a cartridge with a mapper the model lacks; <c>grousy run</c> reports it.</summary>
/// <param name="problem">What the program needs that the model does not have.</param>
/// <param name="fix">What to do instead, a sentence that starts with a verb ("Use an emulator such as Mesen to run it").</param>
public sealed class ProgramNotModelledException(string problem, string fix) : Exception(problem + " " + fix)
{
    public string Problem => problem;
    public string Fix => fix;
}

/// <summary>A run's chips: the bus the CPU reads and writes through, their time, and what <c>grousy run</c> shows of them.</summary>
public interface IDevices
{
    /// <summary>The byte the CPU reads at <paramref name="address"/>, with the read's side effects (a status flag cleared).</summary>
    byte Read(ushort address);

    /// <summary>The CPU writes <paramref name="value"/> at <paramref name="address"/>.</summary>
    void Write(ushort address, byte value);

    /// <summary>The CPU on the bus, given once it is made: its clock, interrupts and stalls.</summary>
    void Attach(ICpu cpu);

    /// <summary>After each instruction: the chips' time passes to the CPU's cycle count. Returns whether they raised an interrupt.</summary>
    bool AfterStep();

    /// <summary>The bank of code visible now, for the profile's places (spec 8.5): code in two banks may share an address; 0 without banks.</summary>
    int SelectedBank { get; }

    /// <summary>The bank of code visible now at <paramref name="address"/>, in a bank window: <see cref="SelectedBank"/> on a board with one.</summary>
    int BankAt(int address) => SelectedBank;

    /// <summary>The byte at <paramref name="address"/> as the CPU sees it, without a read's side effects (RAM mirrors).</summary>
    byte Peek(int address);

    /// <summary>The text screen's address, columns and rows, for <c>--screen</c>'s heading.</summary>
    DeviceScreen Screen { get; }

    /// <summary>The text screen's lines, without trailing spaces.</summary>
    IReadOnlyList<string> ScreenText();
}

/// <summary>Where the chips' text screen is (in their own memory on the NES), and its size.</summary>
public sealed record DeviceScreen(int Address, int Columns, int Rows);

/// <summary>The CPU, as the chips see it.</summary>
public interface ICpu
{
    /// <summary>The cycles since the run started, counted to the start of the instruction that runs now.</summary>
    long Cycles { get; }

    /// <summary>Raises an NMI, which the CPU takes at once.</summary>
    void Nmi();

    /// <summary>Takes <paramref name="cycles"/> from the CPU, which waits for them (a DMA).</summary>
    void Stall(int cycles);
}
