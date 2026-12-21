using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using Grousy.Plugins;

namespace Grousy.Compiler.Tools;

/// <summary>
/// A machine whose chips a package's plug-in models (<c>run.devices</c>, the NES's <c>nes.devices</c>): the program runs on
/// the chips' bus, their time passes after each instruction, and the profile's places, the screen and <c>brk</c> follow
/// them. The model is loaded when a run binds it (<see cref="BindPlugins"/>), never for the help.
/// </summary>
internal sealed class DeviceMachine : Machine
{
    private IDeviceModel? _model;

    /// <summary>The run's chips; null until a program is loaded.</summary>
    public IDevices? Devices { get; private set; }

    /// <summary>The device model <c>run.devices</c> names, loaded from the plug-ins (an error at the field when none provides it).</summary>
    private IDeviceModel Model => _model ??= PluginLoader.Devices(Platform, Platform.Run.Devices!);

    /// <summary>Loads the model now, so that its errors come before the run starts.</summary>
    internal override void BindPlugins()
    {
        base.BindPlugins();
        _ = Model;
    }

    /// <summary>The program's file goes to the chips, which put what the CPU sees in its memory.</summary>
    protected override IBus LoadFile(CompileResult program, Ram ram, MachineInput? input)
    {
        var board = program.Run.Board;
        var banks = board is not null ? PluginLoader.BankModel(Platform, board) : null;
        Devices = Start(Model, ram, program.File, (input as NesPads)?.Buttons, Characters(program), banks, board is null ? [] : Windows(board));
        return new DeviceBus(Devices);
    }

    /// <summary>The board's bank windows, as the plug-ins see them.</summary>
    internal static IReadOnlyList<BankWindow> Windows(Board board) => [.. board.BankWindows.Select(w => new BankWindow(w.Area.First, w.Area.Last))];

    /// <summary>
    /// The chips of <paramref name="model"/> for a run of <paramref name="file"/> in <paramref name="ram"/>; a program they cannot
    /// run is E0734.
    /// </summary>
    internal static IDevices Start(IDeviceModel model, Ram ram, byte[] file, Func<long, int, byte>? input = null, IReadOnlyDictionary<int, char>? characters = null, IBankModel? banks = null, IReadOnlyList<BankWindow>? windows = null)
    {
        try
        {
            return model.Start(new DeviceStart(file, ram.Bytes) { Input = input, Characters = characters ?? new Dictionary<int, char>(), Banks = banks, BankWindows = windows ?? [] });
        }
        catch (ProgramNotModelledException e)
        {
            throw new RunError(new Message(e.Problem, e.Fix, "E0734"));
        }
    }

    /// <summary>The characters the program's default encoding gives to bytes, the lowest character for a byte two share.</summary>
    private static Dictionary<int, char> Characters(CompileResult program)
    {
        var chars = new Dictionary<int, char>();
        if (program.Run.TextEncoding is { } encoding)
            for (char c = '~'; c >= ' '; c--)
                if (encoding.Encode(c) is int b) chars[b] = c;
        return chars;
    }

    public override T? Chips<T>() where T : class => Devices as T;

    public override bool AfterStep(Cpu6502 cpu) => Devices!.AfterStep();

    /// <summary>By the bank selected now: code in two banks may share an address (spec 8.5).</summary>
    public override int PlaceOf(int pc) => Program!.Run.PlaceOf(pc, Devices!.BankAt);

    public override byte Peek(Ram ram, int address) => Devices!.Peek(address);

    public override bool RunsBrk => Model.BrkRunsIrqHandler && Program!.Run.SetsIrqVector;

    public override (int Address, int Columns, int Rows) Screen(Ram ram) => Devices is { Screen: var s } ? (s.Address, s.Columns, s.Rows) : base.Screen(ram);

    public override IReadOnlyList<string> ScreenText(Ram ram) => Devices!.ScreenText();
}

/// <summary>The CPU's bus to a plug-in's chips (<see cref="IDevices"/>), which gives them the CPU when it is made.</summary>
internal sealed class DeviceBus(IDevices devices) : IBus
{
    public IDevices Devices => devices;
    public byte Read(ushort address) => devices.Read(address);
    public void Write(ushort address, byte value) => devices.Write(address, value);
    public void Attach(Cpu6502 cpu) => devices.Attach(new CpuView(cpu));

    /// <summary>The CPU as the chips see it.</summary>
    private sealed class CpuView(Cpu6502 cpu) : ICpu
    {
        public long Cycles => cpu.Cycles;
        public void Nmi() => cpu.Nmi();
        public void Stall(int cycles) => cpu.Stall(cycles);
    }
}
