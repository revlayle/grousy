using Grousy.Plugins;

namespace Grousy.TestPlugin;

/// <summary>
/// A package's plug-in with one writer, <c>sample.tagged</c>: "GRSY", the first address (low, high), then the image; and one
/// ROM routine, <c>sample.answer</c>: A becomes 42 and the byte at $03FF becomes the number of calls so far in the run; and
/// one device model, <c>sample.devices</c>: plain RAM, except that $9000 reads as the instructions run so far (its low byte),
/// a write to $9001 raises an NMI after the instruction, and the screen is one line, "SAMPLE".
/// </summary>
public sealed class SamplePlugin : IPlugin
{
    public string Name => "sample";
    public int InterfaceVersion => PluginInterface.Version;
    public IReadOnlyList<IFileWriter> Writers { get; } = [new TaggedWriter()];
    public IReadOnlyList<IRomRoutine> Routines { get; } = [new Answer()];
    public IReadOnlyList<IDeviceModel> Devices { get; } = [new Model()];

    private sealed class Model : IDeviceModel
    {
        public string Name => "sample.devices";
        public bool BrkRunsIrqHandler => false;
        /// <summary>A .prg file: its load address, then the image, which goes there.</summary>
        public IDevices Start(DeviceStart start)
        {
            Array.Copy(start.File, 2, start.Memory, start.File[0] | start.File[1] << 8, start.File.Length - 2);
            return new Chips(start.Memory);
        }
    }

    private sealed class Chips(byte[] memory) : IDevices
    {
        private ICpu? _cpu;
        private int _steps;
        private bool _nmi;

        public byte Read(ushort address) => address == 0x9000 ? (byte)_steps : memory[address];

        public void Write(ushort address, byte value)
        {
            if (address == 0x9001) _nmi = true;
            else memory[address] = value;
        }

        public void Attach(ICpu cpu) => _cpu = cpu;

        public bool AfterStep()
        {
            _steps++;
            if (!_nmi) return false;
            _nmi = false;
            _cpu!.Nmi();
            return true;
        }

        public int SelectedBank => 0;
        public byte Peek(int address) => memory[address];
        public DeviceScreen Screen { get; } = new(0x9000, 6, 1);
        public IReadOnlyList<string> ScreenText() => ["SAMPLE"];
    }

    private sealed class TaggedWriter : IFileWriter
    {
        public string Name => "sample.tagged";
        public bool HoldsGaps => true;
        public byte[] Write(FileImage image) => [(byte)'G', (byte)'R', (byte)'S', (byte)'Y', (byte)image.First, (byte)(image.First >> 8), .. image.Image];
    }

    /// <summary>The calls so far in a run, shared through <see cref="IRun.Shared"/>.</summary>
    private sealed class Calls { public int Count; }

    private sealed class Answer : IRomRoutine
    {
        public string Name => "sample.answer";
        public IReadOnlyList<string> Settings => [];
        public IReadOnlyList<string> Required => [];
        public bool Prints => false;
        public RoutineCall Bind(RoutineSettings settings) => run =>
        {
            run.Registers.A = 42;
            run.Memory[0x03FF] = (byte)++run.Shared(() => new Calls()).Count;
            return null;
        };
    }
}
