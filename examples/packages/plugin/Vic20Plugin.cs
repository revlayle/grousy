using Grousy.Plugins;

namespace Grousy.Samples.Vic20;

/// <summary>
/// The VIC-20 package's plug-in: the KERNAL's clock routines, which the core library does not have. <c>vic20.rdtim</c>
/// reads the jiffy clock at $A0-$A2 and <c>vic20.settim</c> sets it. In a run no interrupt counts the clock, so each
/// call of RDTIM is one tick after the last, and a program that waits for the clock goes on.
/// </summary>
public sealed class Vic20Plugin : IPlugin
{
    public string Name => "vic20";
    public int InterfaceVersion => PluginInterface.Version;
    public IReadOnlyList<IFileWriter> Writers => [];
    public IReadOnlyList<IRomRoutine> Routines { get; } = [new ReadClock(), new SetClock()];

    /// <summary>The clock's three bytes, the highest first.</summary>
    private const int Clock = 0xA0;
    /// <summary>Ticks in a day, at which the KERNAL starts the clock again.</summary>
    private const int Day = 60 * 60 * 60 * 24;

    /// <summary>RDTIM: the clock's lowest byte in A, then X, then Y.</summary>
    private sealed class ReadClock : IRomRoutine
    {
        public string Name => "vic20.rdtim";
        public IReadOnlyList<string> Settings => [];
        public IReadOnlyList<string> Required => [];
        public bool Prints => false;
        public RoutineCall Bind(RoutineSettings settings) => run =>
        {
            int ticks = (run.Memory[Clock] << 16 | run.Memory[Clock + 1] << 8 | run.Memory[Clock + 2]) + 1;
            if (ticks >= Day) ticks = 0;
            run.Memory[Clock] = run.Registers.Y = (byte)(ticks >> 16);
            run.Memory[Clock + 1] = run.Registers.X = (byte)(ticks >> 8);
            run.Memory[Clock + 2] = run.Registers.A = (byte)ticks;
            return null;
        };
    }

    /// <summary>SETTIM: the clock from A, X and Y, as RDTIM returns it.</summary>
    private sealed class SetClock : IRomRoutine
    {
        public string Name => "vic20.settim";
        public IReadOnlyList<string> Settings => [];
        public IReadOnlyList<string> Required => [];
        public bool Prints => false;
        public RoutineCall Bind(RoutineSettings settings) => run =>
        {
            run.Memory[Clock] = run.Registers.Y;
            run.Memory[Clock + 1] = run.Registers.X;
            run.Memory[Clock + 2] = run.Registers.A;
            return null;
        };
    }
}
