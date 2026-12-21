using System.Text;
using Grousy.Plugins;

namespace Grousy.Plugins.Core;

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

        public static Cbm Of(IRun run) => run.Shared(() => new Cbm(new OverlayDisk(run.Files, withExtension: false)));

        /// <summary>PLOT: reads the cursor with carry set, sets it with carry clear (kept on the screen).</summary>
        public static string? Plot(IRun run)
        {
            var (cpu, console) = (run.Registers, run.Console);
            var (row, column) = console.Cursor;
            if (cpu.C) (cpu.X, cpu.Y) = ((byte)row, (byte)column);
            else console.MoveCursor(Math.Min((int)cpu.X, console.Rows - 1), Math.Min((int)cpu.Y, console.Columns - 1));
            return null;
        }

        /// <summary>SETNAM: the name's length in A, its address in X (low) and Y (high).</summary>
        public string? SetNam(IRun run)
        {
            var (cpu, ram) = (run.Registers, run.Memory);
            _fileName = string.Concat(Enumerable.Range(0, cpu.A).Select(i => (char)ram[(cpu.X | cpu.Y << 8) + i & 0xFFFF]));
            return null;
        }

        /// <summary>SETLFS: the secondary address in Y.</summary>
        public string? SetLfs(IRun run)
        {
            var cpu = run.Registers;
            _secondary = cpu.Y;
            return null;
        }

        /// <summary>LOAD: the build's overlays are the disk. Secondary address 0 loads to X/Y; X/Y return the end.</summary>
        public string? Load(IRun run)
        {
            var (cpu, ram) = (run.Registers, run.Memory);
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
            for (int i = 0; i < file.Image.Length; i++) ram[at + i] = file.Image[i];
            int end = at + file.Image.Length;
            (cpu.X, cpu.Y) = ((byte)end, (byte)(end >> 8));
            return null;
        }
    }
}
