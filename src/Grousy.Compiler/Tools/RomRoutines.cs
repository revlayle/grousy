using System.Text;
using Grousy.Cpu;

namespace Grousy.Compiler.Tools;

/// <summary>
/// The core library of <c>grousy run</c>'s ROM routines (decisions 2026-12-15, "ROM routines as data, the rest in C#" and
/// "a library of named ROM routines"), which <c>platform.json</c>'s <c>run.routines</c> names at the addresses where a
/// ROM has them: <c>print</c>, <c>return</c> and <c>stop</c>, the data kinds; <c>clear</c>; and the file protocols, each
/// written once for its family of machines (<c>cbm.*</c>, <c>atari.*</c>, <c>prodos.mli</c>). A routine runs instead of
/// the 6502 code at its address, takes no cycles, and returns why the run stops, or null. The plug-in interface (P1 step
/// 11) is still to come: the library is internal for now.
/// </summary>
internal static partial class RomRoutines
{
    /// <summary>
    /// A routine of the library: the settings it takes beyond <c>routine</c>, <c>name</c> and <c>note</c>, those it
    /// requires, whether it prints to the console (so its package must have <c>run.console</c>), and how it is bound to a
    /// machine for a run.
    /// </summary>
    internal sealed record Kind(string[] Settings, string[] Required, bool Console, Func<RunRoutine, Machine, Func<Cpu6502, Ram, StringBuilder, string?>> Bind);

    /// <summary>The routines by name.</summary>
    public static readonly IReadOnlyDictionary<string, Kind> Library = new Dictionary<string, Kind>
    {
        ["print"] = new(["set"], [], true, (r, m) => (cpu, ram, output) => { m.Print(cpu.A, ram, output); Set(r, cpu); return null; }),
        ["return"] = new(["set", "write"], [], false, (r, _) => (cpu, ram, _) => { Write(r, ram); Set(r, cpu); return null; }),
        ["stop"] = new(["message"], ["message"], false, (r, _) => (_, _, _) => r.Message),
        ["clear"] = new([], [], true, (_, m) => (_, ram, _) => { m.ClearConsole(ram); return null; }),
        ["cbm.plot"] = new([], [], true, (_, m) => (cpu, ram, _) => { Cbm.Plot(m, cpu, ram); return null; }),
        ["cbm.setnam"] = new([], [], false, (_, m) => Cbm.Of(m).SetNam),
        ["cbm.setlfs"] = new([], [], false, (_, m) => Cbm.Of(m).SetLfs),
        ["cbm.load"] = new([], [], false, (_, m) => Cbm.Of(m).Load),
        ["atari.cio"] = new([], [], true, (_, m) => Cio.Of(m).Call),
        ["atari.setvbv"] = new([], [], false, (_, _) => SetVbv),
        ["prodos.mli"] = new([], [], false, (_, m) => Mli.Of(m).Call),
    };

    /// <summary>The registers and flags that <c>set</c> may give: a register a byte, a flag 0 or 1.</summary>
    public static readonly string[] Registers = ["A", "X", "Y", "N", "V", "D", "I", "Z", "C"];

    private static void Set(RunRoutine routine, Cpu6502 cpu)
    {
        foreach (var (register, value) in routine.Set)
        {
            switch (register)
            {
                case "A": cpu.A = value; break;
                case "X": cpu.X = value; break;
                case "Y": cpu.Y = value; break;
                case "N": cpu.N = value != 0; break;
                case "V": cpu.V = value != 0; break;
                case "D": cpu.D = value != 0; break;
                case "I": cpu.I = value != 0; break;
                case "Z": cpu.Z = value != 0; break;
                case "C": cpu.C = value != 0; break;
            }
        }
    }

    private static void Write(RunRoutine routine, Ram ram)
    {
        foreach (var bytes in routine.Write)
            for (int i = 0; i < bytes.Bytes.Length; i++) ram.Bytes[(bytes.Address + i) & 0xFFFF] = bytes.Bytes[i];
    }
}
