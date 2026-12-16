using System.Text;
using Grousy.Plugins;

namespace Grousy.Plugins.Core;

internal static partial class RomRoutines
{
    /// <summary>
    /// ProDOS's MLI (<c>prodos.mli</c>), at the address <c>jsr</c> calls with the command byte and the parameters' address
    /// after it. QUIT ends the run; GET_PREFIX gives an empty prefix and SET_PREFIX does nothing; GET_FILE_INFO, OPEN,
    /// GET_EOF, READ and CLOSE read the build's own overlay files (spec 12.2), finding the one whose file name, in capitals,
    /// is the path's last part, upshifted as the MLI does ("LEVEL1.BIN", "level1.bin" or "/DISK/LEVEL1.BIN" is level1.bin),
    /// as a BIN file with its load address as the aux type. A name ProDOS cannot store (1-15 letters, digits and dots,
    /// starting with a letter) fails with $40, any other with $46, as a file not on the disk. CLOSE with reference 0
    /// closes every file. A call that writes stops the run. One per machine.
    /// </summary>
    private sealed class Mli(OverlayDisk disk)
    {
        /// <summary>The MLI's calls: the ones with stand-ins, then the ones that write to the disk.</summary>
        private const int Quit = 0x65, GetPrefix = 0xC7, SetPrefix = 0xC6, GetFileInfo = 0xC4, Open = 0xC8, GetEof = 0xD1, Read = 0xCA, Close = 0xCC;
        private const int Create = 0xC0, Destroy = 0xC1, Rename = 0xC2, SetFileInfo = 0xC3, Write = 0xCB, SetEof = 0xD0;
        private const int BadPath = 0x40, TooManyFiles = 0x42, BadRef = 0x43, NotFound = 0x46, Eof = 0x4C;
        /// <summary>ProDOS's file control blocks: at most this many files are open.</summary>
        private const int MaxOpen = 8;
        /// <summary>GET_FILE_INFO's access byte (destroy, rename, write and read enabled) and file type (BIN).</summary>
        private const int FullAccess = 0xC3, BinFile = 0x06;

        public static Mli Of(IRun run) => run.Shared(() => new Mli(new OverlayDisk(run.Files, withExtension: true)));

        /// <summary>The MLI: QUIT, the prefix calls, and reading the build's overlay files.</summary>
        public string? Call(IRun run)
        {
            var (cpu, ram) = (run.Registers, run.Memory);
            // jsr $BF00 is followed by the command byte and the parameters' address; the MLI returns after them.
            // The return address's bytes, on the stack page: SP + 2 wraps to $0100 as on the CPU.
            int low = 0x100 + (byte)(cpu.SP + 1), high = 0x100 + (byte)(cpu.SP + 2);
            int at = (ram[low] | ram[high] << 8) + 1;
            int command = ram[at & 0xFFFF];
            int list = ram[(at + 1) & 0xFFFF] | ram[(at + 2) & 0xFFFF] << 8;
            if (command == Quit) return "the program quit (MLI QUIT)";
            if (FileCall(command, list, ram) is not int error)
                return command is Create or Destroy or Rename or SetFileInfo or Write or SetEof
                    ? $"MLI call ${command:X2}, which writes to the disk; the emulator only reads the build's overlay files"
                    : $"MLI call ${command:X2}, which the emulator does not have (stand-ins: QUIT ${Quit:X2}, GET_PREFIX ${GetPrefix:X2}, SET_PREFIX ${SetPrefix:X2}, and GET_FILE_INFO ${GetFileInfo:X2}, OPEN ${Open:X2}, GET_EOF ${GetEof:X2}, READ ${Read:X2} and CLOSE ${Close:X2} for the build's overlay files)";
            int back = at + 2;
            (ram[low], ram[high]) = ((byte)back, (byte)(back >> 8));
            cpu.A = (byte)error;
            cpu.C = error != 0;
            cpu.Z = error == 0;
            cpu.N = error >= 0x80;
            return null;
        }

        /// <summary>The MLI call <paramref name="command"/> with its parameter list at <paramref name="list"/>: its error code, 0 for success, or null when it has no stand-in.</summary>
        private int? FileCall(int command, int list, IMemory b)
        {
            int Word(int offset) => b[(list + offset) & 0xFFFF] | b[(list + offset + 1) & 0xFFFF] << 8;
            void Put(int offset, int value, int size = 2)
            {
                for (int i = 0; i < size; i++) b[(list + offset + i) & 0xFFFF] = (byte)(value >> 8 * i);
            }
            switch (command)
            {
                case GetPrefix:                             // empty
                    b[Word(1)] = 0;
                    return 0;
                case SetPrefix:
                    return 0;
                case GetFileInfo:                           // a BIN file, its load address as aux type
                {
                    if (Find(Word(1)) is not { } file) return Missing(Word(1));
                    Put(3, FullAccess, 1);
                    Put(4, BinFile, 1);
                    Put(5, file.LoadAddress);
                    // A seedling holds up to 512 bytes in one block; a sapling has an index block too.
                    bool seedling = file.Image.Length <= 512;
                    Put(7, seedling ? 1 : 2, 1);
                    Put(8, seedling ? 1 : (file.Image.Length + 511) / 512 + 1);
                    for (int i = 10; i < 18; i++) b[(list + i) & 0xFFFF] = 0;
                    return 0;
                }
                case Open:
                {
                    if (Find(Word(1)) is not { } file) return Missing(Word(1));
                    if (disk.OpenCount == MaxOpen) return TooManyFiles;
                    int reference = Enumerable.Range(1, MaxOpen).First(r => !disk.IsOpen(r));
                    disk.Open(reference, file.Image);
                    Put(5, reference, 1);
                    return 0;
                }
                case GetEof:
                {
                    if (disk.Length(b[(list + 1) & 0xFFFF]) is not { } length) return BadRef;
                    Put(2, length, 3);
                    return 0;
                }
                case Read:
                {
                    if (disk.Read(b[(list + 1) & 0xFFFF], Word(4)) is not { } bytes) return BadRef;
                    for (int i = 0; i < bytes.Length; i++) b[(Word(2) + i) & 0xFFFF] = bytes[i];
                    Put(6, bytes.Length);
                    return bytes.Length == 0 && Word(4) > 0 ? Eof : 0;
                }
                case Close:                                 // reference 0 closes every file
                {
                    int reference = b[(list + 1) & 0xFFFF];
                    if (reference == 0) disk.CloseAll();
                    else if (!disk.Close(reference)) return BadRef;
                    return 0;
                }
                default:
                    return null;
            }

            // A path: a length byte, then the characters; the file is its last part.
            string Path(int at) => new([.. Enumerable.Range(1, b[at & 0xFFFF]).Select(i => (char)(b[(at + i) & 0xFFFF] & 0x7F))]);
            string Name(int at) => Path(at)[(Path(at).LastIndexOf('/') + 1)..];
            RunFile? Find(int at) => disk.Find(Name(at).ToUpperInvariant());
            int Missing(int at) => IsProDosName(Name(at)) ? NotFound : BadPath;
        }
    }

    /// <summary>A ProDOS file name: a letter, then up to 14 letters, digits and dots (without regular expressions, as <see cref="IsDosName"/>).</summary>
    private static bool IsProDosName(string name) =>
        name.Length is >= 1 and <= 15 && char.IsAsciiLetter(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '.');
}
