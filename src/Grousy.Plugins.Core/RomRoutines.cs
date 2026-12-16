using Grousy.Plugins;

namespace Grousy.Plugins.Core;

/// <summary>
/// The core library of <c>grousy run</c>'s ROM routines (decisions 2026-12-15, "ROM routines as data, the rest in C#" and
/// "a library of named ROM routines"), which <c>platform.json</c>'s <c>run.routines</c> names at the addresses where a
/// ROM has them: <c>print</c>, <c>return</c> and <c>stop</c>, the data kinds; <c>clear</c>; and the file protocols, each
/// written once for its family of machines (<c>cbm.*</c>, <c>atari.*</c>, <c>prodos.mli</c>). A routine runs instead of
/// the 6502 code at its address, takes no cycles, and returns why the run stops, or null.
/// </summary>
internal static partial class RomRoutines
{
    /// <summary>A routine of the library: its name, the settings it takes and requires, whether it prints, and what it does with its settings.</summary>
    private sealed class Routine(string name, string[] settings, string[] required, bool prints, Func<RoutineSettings, RoutineCall> bind) : IRomRoutine
    {
        public string Name => name;
        public IReadOnlyList<string> Settings => settings;
        public IReadOnlyList<string> Required => required;
        public bool Prints => prints;
        public RoutineCall Bind(RoutineSettings s) => bind(s);
    }

    /// <summary>The routines.</summary>
    public static readonly IReadOnlyList<IRomRoutine> Library =
    [
        new Routine("print", ["set"], [], true, s => run => { run.Console.Print(run.Registers.A); Set(s, run.Registers); return null; }),
        new Routine("return", ["set", "write"], [], false, s => run => { Write(s, run.Memory); Set(s, run.Registers); return null; }),
        new Routine("stop", ["message"], ["message"], false, s => _ => s.Message),
        new Routine("clear", [], [], true, _ => run => { run.Console.Clear(); return null; }),
        new Routine("cbm.plot", [], [], true, _ => Cbm.Plot),
        new Routine("cbm.setnam", [], [], false, _ => run => Cbm.Of(run).SetNam(run)),
        new Routine("cbm.setlfs", [], [], false, _ => run => Cbm.Of(run).SetLfs(run)),
        new Routine("cbm.load", [], [], false, _ => run => Cbm.Of(run).Load(run)),
        new Routine("atari.cio", [], [], true, _ => run => Cio.Of(run).Call(run)),
        new Routine("atari.setvbv", [], [], false, _ => SetVbv),
        new Routine("prodos.mli", [], [], false, _ => run => Mli.Of(run).Call(run)),
    ];

    private static void Set(RoutineSettings settings, IRegisters cpu)
    {
        foreach (var (register, value) in settings.Set)
        {
            switch (register)
            {
                case "A": cpu.A = (byte)value; break;
                case "X": cpu.X = (byte)value; break;
                case "Y": cpu.Y = (byte)value; break;
                case "N": cpu.N = value != 0; break;
                case "V": cpu.V = value != 0; break;
                case "D": cpu.D = value != 0; break;
                case "I": cpu.I = value != 0; break;
                case "Z": cpu.Z = value != 0; break;
                case "C": cpu.C = value != 0; break;
            }
        }
    }

    private static void Write(RoutineSettings settings, IMemory ram)
    {
        foreach (var bytes in settings.Write)
            for (int i = 0; i < bytes.Bytes.Length; i++) ram[bytes.Address + i] = bytes.Bytes[i];
    }
}
