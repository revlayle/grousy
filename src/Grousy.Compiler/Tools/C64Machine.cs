using System.Text;
using Grousy.Cpu;

namespace Grousy.Compiler.Tools;

/// <summary>
/// The C64: the screen at $0400 starts cleared (spaces) in light blue. CHROUT ($FFD2) prints to the
/// screen, GETIN ($FFE4) returns 0 (no key), PLOT ($FFF0) sets or reads the cursor. SETNAM ($FFBD),
/// SETLFS ($FFBA) and LOAD ($FFD5) load the build's own overlay files: the one whose module name, in
/// capitals, is the file name (<c>c64.load</c> with "LEVEL1" loads level1.prg); any other name fails
/// with carry set, as for a file not on the disk.
/// </summary>
internal sealed class C64Machine(OverlayDisk disk) : Machine
{
    /// <summary>The KERNAL's cursor row and column (TBLX, PNTR).</summary>
    private const int CursorRow = 0xD6, CursorColumn = 0xD3;
    private const int Columns = 40, Rows = 25;
    /// <summary>The KERNAL's "file not found".</summary>
    private const byte FileNotFound = 4;

    private string _fileName = "";
    private int _secondary;

    public override string Help => $"On the C64: {StandIns}; LOAD loads the program's own overlay files (\"LEVEL1\" is level1.prg).";

    protected override IReadOnlyList<StandIn> Routines =>
    [
        new(0xFFD2, "CHROUT", (cpu, ram, output) => { Print(cpu.A, ram, output); cpu.C = false; return null; }),
        new(0xFFE4, "GETIN", (cpu, _, _) => { cpu.A = 0; cpu.Z = true; cpu.N = false; cpu.C = false; return null; }),
        new(0xFFF0, "PLOT", Plot),
        new(0xFFBD, "SETNAM", (cpu, ram, _) =>
        {
            _fileName = string.Concat(Enumerable.Range(0, cpu.A).Select(i => (char)ram.Bytes[(cpu.X | cpu.Y << 8) + i & 0xFFFF]));
            return null;
        }),
        new(0xFFBA, "SETLFS", (cpu, _, _) => { _secondary = cpu.Y; return null; }),
        new(0xFFD5, "LOAD", (cpu, ram, _) => Load(cpu, ram)),
    ];

    /// <summary>PLOT: reads the cursor with carry set, sets it with carry clear.</summary>
    private string? Plot(Cpu6502 cpu, Ram ram, StringBuilder output)
    {
        if (cpu.C) (cpu.X, cpu.Y) = (ram.Bytes[CursorRow], ram.Bytes[CursorColumn]);
        else MoveCursor(ram, Math.Min((int)cpu.X, Rows - 1), Math.Min((int)cpu.Y, Columns - 1));
        return null;
    }

    /// <summary>The build's overlays are the disk. Secondary address 0 loads to X/Y; X/Y return the end.</summary>
    private string? Load(Cpu6502 cpu, Ram ram)
    {
        var file = disk.Find(_fileName);
        cpu.C = file is null;
        if (file is null)
        {
            cpu.A = FileNotFound;
            return null;
        }
        int at = _secondary == 0 ? cpu.X | cpu.Y << 8 : file.LoadAddress;
        if (at + file.Image.Length > 0x10000)
            return $"LOAD of '{_fileName}' at ${at:X4} goes past $FFFF ({file.Image.Length} bytes)";
        ram.Load((ushort)at, file.Image);
        int end = at + file.Image.Length;
        (cpu.X, cpu.Y) = ((byte)end, (byte)(end >> 8));
        return null;
    }
}
