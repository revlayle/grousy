using System.Text;
using Grousy.Cpu;
using Grousy.Plugins;

namespace Grousy.Compiler.Tools;

/// <summary>
/// A run's machine as a plug-in's ROM routine sees it (<see cref="IRun"/>), for one call: the CPU's registers, its memory,
/// the console the run section describes, the build's overlay files and the state the machine's routines share. The
/// interface's own types keep the CPU, the memory and <see cref="Machine"/> out of the published interface.
/// </summary>
internal sealed class RunView(Machine machine, Cpu6502 cpu, Ram ram, StringBuilder output) : IRun, IRegisters, IMemory, ITextConsole
{
    public IRegisters Registers => this;
    public IMemory Memory => this;
    public ITextConsole Console => this;
    public IReadOnlyList<RunFile> Files => machine.Shared(() => new RunFiles(
        [.. machine.Overlays.Select(o => new RunFile(o.Name, machine.Platform.BinaryExtension ?? "", o.LoadAddress, o.Image, o.File))])).Files;
    public T Shared<T>(Func<T> make) where T : class => machine.Shared(make);

    /// <summary>The overlay files as the interface gives them, made once per run.</summary>
    private sealed record RunFiles(IReadOnlyList<RunFile> Files);

    public byte A { get => cpu.A; set => cpu.A = value; }
    public byte X { get => cpu.X; set => cpu.X = value; }
    public byte Y { get => cpu.Y; set => cpu.Y = value; }
    public byte SP { get => cpu.SP; set => cpu.SP = value; }
    public bool N { get => cpu.N; set => cpu.N = value; }
    public bool V { get => cpu.V; set => cpu.V = value; }
    public bool D { get => cpu.D; set => cpu.D = value; }
    public bool I { get => cpu.I; set => cpu.I = value; }
    public bool Z { get => cpu.Z; set => cpu.Z = value; }
    public bool C { get => cpu.C; set => cpu.C = value; }

    public byte this[int address] { get => ram.Bytes[address & 0xFFFF]; set => ram.Bytes[address & 0xFFFF] = value; }

    public void Print(byte code) => machine.Print(code, ram, output);
    public void Clear() => machine.ClearConsole(ram);
    public (int Row, int Column) Cursor => machine.Cursor(ram);
    public void MoveCursor(int row, int column) => machine.MoveCursor(ram, row, column);
    public int Columns => machine.Screen(ram).Columns;
    public int Rows => machine.Screen(ram).Rows;
}
