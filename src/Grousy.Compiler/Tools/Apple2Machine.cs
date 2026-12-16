using Grousy.Cpu;

namespace Grousy.Compiler.Tools;

/// <summary>
/// The Apple II under ProDOS (spec 12.2): its package's run section gives memory at start, the text screen, COUT1's
/// console and the ROM routines (COUT, HOME, the startup code's SETNORM, INIT, SETVID and SETKBD, and the MLI). Here: how
/// a system file loads.
/// </summary>
internal sealed class Apple2Machine : Machine
{
    /// <summary>The startup code calls SETNORM, INIT, SETVID, SETKBD and HOME.</summary>
    public override bool StartupCallsRom => true;

    /// <summary>A system file is one block at its load address ($2000), which its startup code moves into place (spec 12.2).</summary>
    protected override IBus LoadFile(CompileResult program, Ram ram, Func<long, int, byte>? buttons)
    {
        ram.Load((ushort)program.Platform.LoadAddress, program.File);
        return ram;
    }
}
