using System.Text;
using Grousy.Cpu;

namespace Grousy.Compiler.Tools;

internal static partial class RomRoutines
{
    /// <summary>
    /// The Commodore KERNAL's calls (any KERNAL: the C64's, and the VIC-20's, PET's and Plus/4's to come). PLOT
    /// (<c>cbm.plot</c>) sets or reads the console's cursor. SETNAM, SETLFS and LOAD (<c>cbm.setnam</c>, <c>cbm.setlfs</c>,
    /// <c>cbm.load</c>) load the build's own overlay files: the one whose module name, in capitals, is the file name
    /// (<c>c64.load</c> with "LEVEL1" loads level1.prg); any other name fails with carry set, as for a file not on the disk.
    /// The three share the name and secondary address, one set per machine.
    /// </summary>
    private sealed class Cbm(OverlayDisk disk)
    {
        /// <summary>The KERNAL's "file not found".</summary>
        private const byte FileNotFound = 4;

        private string _fileName = "";
        private int _secondary;

        public static Cbm Of(Machine machine) => machine.Shared(() => new Cbm(new OverlayDisk(machine.Overlays, "")));

        /// <summary>PLOT: reads the cursor with carry set, sets it with carry clear (kept on the screen).</summary>
        public static void Plot(Machine machine, Cpu6502 cpu, Ram ram)
        {
            var (row, column) = machine.Cursor(ram);
            if (cpu.C) (cpu.X, cpu.Y) = ((byte)row, (byte)column);
            else
            {
                var (_, columns, rows) = machine.Screen(ram);
                machine.MoveCursor(ram, Math.Min((int)cpu.X, rows - 1), Math.Min((int)cpu.Y, columns - 1));
            }
        }

        /// <summary>SETNAM: the name's length in A, its address in X (low) and Y (high).</summary>
        public string? SetNam(Cpu6502 cpu, Ram ram, StringBuilder output)
        {
            _fileName = string.Concat(Enumerable.Range(0, cpu.A).Select(i => (char)ram.Bytes[(cpu.X | cpu.Y << 8) + i & 0xFFFF]));
            return null;
        }

        /// <summary>SETLFS: the secondary address in Y.</summary>
        public string? SetLfs(Cpu6502 cpu, Ram ram, StringBuilder output)
        {
            _secondary = cpu.Y;
            return null;
        }

        /// <summary>LOAD: the build's overlays are the disk. Secondary address 0 loads to X/Y; X/Y return the end.</summary>
        public string? Load(Cpu6502 cpu, Ram ram, StringBuilder output)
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
}
