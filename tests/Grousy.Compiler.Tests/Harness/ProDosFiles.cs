namespace Grousy.Compiler.Tests;

/// <summary>
/// A ProDOS disk's files in memory, for a run that writes files, which <c>grousy run</c>'s MLI stand-in does not:
/// <see cref="Traps"/> takes the place of the MLI at <c>$BF00</c>. It has the calls the <c>io</c> module makes:
/// CREATE, OPEN, READ, WRITE, CLOSE, SET_EOF, GET_EOF, GET_FILE_INFO and SET_FILE_INFO, and the prefix calls the
/// startup code makes. Each file is its bytes, its type and its aux type; names are the path's last part, upper
/// case. A file has a mark, starting at 0 when it is opened; the open files' count is not limited. Any other
/// call stops the run. Not modelled: blocks, dates, access, a full disk.
/// </summary>
internal sealed class ProDosFiles
{
    public sealed class File
    {
        public List<byte> Bytes { get; } = [];
        public byte Type { get; set; }
        public ushort Aux { get; set; }
    }

    private const int Create = 0xC0, SetFileInfo = 0xC3, GetFileInfo = 0xC4, SetPrefix = 0xC6, GetPrefix = 0xC7,
        Open = 0xC8, Read = 0xCA, Write = 0xCB, Close = 0xCC, SetEof = 0xD0, GetEof = 0xD1;
    private const int BadRef = 0x43, NotFound = 0x46, Duplicate = 0x47, Eof = 0x4C;

    private readonly Dictionary<int, (File File, int Mark)> _open = [];

    public Dictionary<string, File> Files { get; } = [];

    /// <summary>A call to fail, for a test of a program's error path: the call at this place in <see cref="Calls"/>
    /// returns <see cref="FailError"/> and does nothing else. -1 for none.</summary>
    public int FailAt { get; set; } = -1;

    /// <summary>The error code the call at <see cref="FailAt"/> returns.</summary>
    public int FailError { get; set; }

    /// <summary>The MLI calls in the order they were made, with their error codes.</summary>
    public List<(int Command, int Error)> Calls { get; } = [];

    /// <summary>The trap for <c>Run.Of</c>: the MLI at <c>$BF00</c>.</summary>
    public IReadOnlyDictionary<int, Action<Run>> Traps => new Dictionary<int, Action<Run>> { [Apple2Rom.Mli] = Call };

    private void Call(Run run)
    {
        // jsr $BF00 is followed by the command byte and the parameters' address; the MLI returns after them.
        var b = run.Ram.Bytes;
        int low = 0x100 + (byte)(run.Cpu.SP + 1), high = 0x100 + (byte)(run.Cpu.SP + 2);
        int at = (b[low] | b[high] << 8) + 1;
        int command = b[at], list = b[at + 1] | b[at + 2] << 8;
        int error = Calls.Count == FailAt ? FailError : Do(command, list, b);
        Calls.Add((command, error));
        int back = at + 2;
        (b[low], b[high]) = ((byte)back, (byte)(back >> 8));
        run.Cpu.A = (byte)error;
        run.Cpu.C = error != 0;
        run.Cpu.Z = error == 0;
        run.Cpu.N = error >= 0x80;
    }

    private int Do(int command, int list, byte[] b)
    {
        int Word(int offset) => b[list + offset] | b[list + offset + 1] << 8;
        void Put(int offset, int value, int size = 2)
        {
            for (int i = 0; i < size; i++) b[list + offset + i] = (byte)(value >> 8 * i);
        }
        string Name(int at)
        {
            string path = new([.. Enumerable.Range(1, b[at]).Select(i => (char)(b[at + i] & 0x7F))]);
            return path[(path.LastIndexOf('/') + 1)..].ToUpperInvariant();
        }
        int reference = b[list + 1];
        switch (command)
        {
            case GetPrefix:
                b[Word(1)] = 0;
                return 0;
            case SetPrefix:
                return 0;
            case Create:
                if (Files.ContainsKey(Name(Word(1)))) return Duplicate;
                Files[Name(Word(1))] = new File { Type = b[list + 4], Aux = (ushort)Word(5) };
                return 0;
            case GetFileInfo:
            {
                if (!Files.TryGetValue(Name(Word(1)), out var file)) return NotFound;
                Put(4, file.Type, 1);
                Put(5, file.Aux);
                return 0;
            }
            case SetFileInfo:
            {
                if (!Files.TryGetValue(Name(Word(1)), out var file)) return NotFound;
                file.Type = b[list + 4];
                file.Aux = (ushort)Word(5);
                return 0;
            }
            case Open:
            {
                if (!Files.TryGetValue(Name(Word(1)), out var file)) return NotFound;
                int r = Enumerable.Range(1, 255).First(r => !_open.ContainsKey(r));
                _open[r] = (file, 0);
                Put(5, r, 1);
                return 0;
            }
            case Read or Write:
            {
                if (!_open.TryGetValue(reference, out var f)) return BadRef;
                int count = Word(4), at = Word(2);
                if (command == Read)
                {
                    count = Math.Min(count, f.File.Bytes.Count - f.Mark);
                    for (int i = 0; i < count; i++) b[(at + i) & 0xFFFF] = f.File.Bytes[f.Mark + i];
                }
                else
                {
                    for (int i = 0; i < count; i++)
                        if (f.Mark + i < f.File.Bytes.Count) f.File.Bytes[f.Mark + i] = b[(at + i) & 0xFFFF];
                        else f.File.Bytes.Add(b[(at + i) & 0xFFFF]);
                }
                _open[reference] = (f.File, f.Mark + count);
                Put(6, count);
                return command == Read && count == 0 && Word(4) > 0 ? Eof : 0;
            }
            case SetEof:
            {
                if (!_open.TryGetValue(reference, out var f)) return BadRef;
                int eof = b[list + 2] | b[list + 3] << 8 | b[list + 4] << 16;
                if (eof < f.File.Bytes.Count) f.File.Bytes.RemoveRange(eof, f.File.Bytes.Count - eof);
                while (f.File.Bytes.Count < eof) f.File.Bytes.Add(0);
                _open[reference] = (f.File, Math.Min(f.Mark, eof));
                return 0;
            }
            case GetEof:
                if (!_open.TryGetValue(reference, out var e)) return BadRef;
                Put(2, e.File.Bytes.Count, 3);
                return 0;
            case Close:
                if (reference == 0) _open.Clear();
                else if (!_open.Remove(reference)) return BadRef;
                return 0;
            default:
                throw new Xunit.Sdk.XunitException($"MLI call ${command:X2}, which ProDosFiles does not have");
        }
    }
}
