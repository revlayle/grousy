using System.Text;
using Grousy.Plugins;

namespace Grousy.Plugins.Core;

internal static partial class RomRoutines
{
    /// <summary>The immediate and deferred VBI vectors (VVBLKI, VVBLKD), which SETVBV sets for A = 6 and A = 7.</summary>
    private const int Vvblki = 0x0222, Vvblkd = 0x0224;

    /// <summary>The Atari's SETVBV (<c>atari.setvbv</c>): sets the immediate (A = 6) or deferred (A = 7) VBI vector to Y (low), X (high).</summary>
    private static string? SetVbv(IRun run)
    {
        var (cpu, ram) = (run.Registers, run.Memory);
        if (cpu.A is not (6 or 7)) return $"SETVBV with A = {cpu.A}; the stand-in sets the VBI vectors only (A = 6 or 7)";
        int vector = cpu.A == 6 ? Vvblki : Vvblkd;
        ram[vector] = cpu.Y;
        ram[vector + 1] = cpu.X;
        return null;
    }

    /// <summary>
    /// The Atari's CIO (<c>atari.cio</c>). IOCB 0 is the screen editor, which the OS opens at startup: put bytes ($0B)
    /// prints ICBLL/ICBLH bytes from ICBAL/ICBAH on the console, or the byte in A when the length is 0. On IOCBs 1-7 it
    /// reads the build's own overlay files: open ($03) for reading finds the one whose name, in capitals, follows the
    /// device ("D1:LEVEL1.XEX" opens level1.xex, on any device). A name Atari DOS 2 cannot store (1-8 letters and digits
    /// starting with a letter, an extension of up to 3) fails with $A5, DOS's file name error, so an overlay named
    /// level_1 fails here as on a disk; any other name fails with $AA, as a file not on the disk. Get bytes ($07) and
    /// close ($0C) work as in CIO. CIO returns the status in Y and ICSTA, negative on an error. One per machine.
    /// </summary>
    private sealed class Cio(OverlayDisk disk)
    {
        private const int Iccom = 0x0342, Icsta = 0x0343, Icbal = 0x0344, Icbll = 0x0348, Icax1 = 0x034A;
        private const int Ok = 1, Eof = 0x88, NotFound = 0xAA, AlreadyOpen = 0x81, NotOpen = 0x85, BadName = 0xA5;
        /// <summary>CIO's commands (ICCOM) that have stand-ins.</summary>
        private const int Open = 0x03, GetBytes = 0x07, PutBytes = 0x0B, Close = 0x0C;
        /// <summary>The open mode (ICAX1) for reading.</summary>
        private const int ForReading = 4;
        /// <summary>ATASCII's end of line, which ends a file name.</summary>
        private const byte EndOfLine = 0x9B;

        public static Cio Of(IRun run) => run.Shared(() => new Cio(new OverlayDisk(run.Files, withExtension: true)));

        /// <summary>CIOV: put bytes on IOCB 0; open, get bytes and close the build's overlay files on IOCBs 1-7.</summary>
        public string? Call(IRun run)
        {
            var (cpu, ram) = (run.Registers, run.Memory);
            int x = cpu.X, command = ram[Iccom + x];
            int buffer = ram[Icbal + x] | ram[Icbal + x + 1] << 8;
            int length = ram[Icbll + x] | ram[Icbll + x + 1] << 8;
            int status = Ok;
            if (x == 0 && command == PutBytes)
            {
                if (length == 0) run.Console.Print(cpu.A);
                else
                    for (int i = 0; i < length; i++) run.Console.Print(ram[(buffer + i) & 0xFFFF]);
            }
            else if (x is > 0 and < 0x80 && (x & 0x0F) == 0 && command is Open or GetBytes or Close)
            {
                if (File() is { } why) return why;
            }
            else
                return $"CIO command ${command:X2} on IOCB {x >> 4}, which the emulator does not have (stand-ins: put bytes, ${PutBytes:X2}, on IOCB 0, the screen editor; open for reading, get bytes and close on IOCBs 1-7, for the build's overlay files)";
            ram[Icsta + x] = (byte)status;
            cpu.Y = (byte)status;
            cpu.N = status >= 0x80;
            cpu.Z = false;
            return null;

            // The build's overlay files are the disk, for reading.
            string? File()
            {
                switch (command)
                {
                    case Open:
                    {
                        int mode = ram[Icax1 + x];
                        if (mode != ForReading)
                            return $"CIO open with mode {mode} on IOCB {x >> 4}; the emulator only reads the build's overlay files (mode {ForReading})";
                        if (disk.IsOpen(x)) { status = AlreadyOpen; break; }
                        var name = new StringBuilder();
                        for (int i = 0; i < 128 && ram[(buffer + i) & 0xFFFF] != EndOfLine; i++) name.Append((char)ram[(buffer + i) & 0xFFFF]);
                        var text = name.ToString();
                        string fileName = text[(text.IndexOf(':') + 1)..];
                        bool dosName = text.Contains(':') && IsDosName(fileName);
                        var file = dosName ? disk.Find(fileName) : null;
                        disk.Open(x, file?.File ?? []);     // as in CIO, the IOCB stays taken after a failed open
                        if (file is null) status = text.Contains(':') && !dosName ? BadName : NotFound;
                        break;
                    }
                    case GetBytes:
                    {
                        // Length 0 reads one byte, into A.
                        if (disk.Read(x, Math.Max(length, 1)) is not { } bytes) { status = NotOpen; break; }
                        if (length == 0)
                        {
                            if (bytes.Length == 0) status = Eof;
                            else cpu.A = bytes[0];
                            break;
                        }
                        for (int i = 0; i < bytes.Length; i++) ram[(buffer + i) & 0xFFFF] = bytes[i];
                        ram[Icbll + x] = (byte)bytes.Length;
                        ram[Icbll + x + 1] = (byte)(bytes.Length >> 8);
                        if (bytes.Length < length) status = Eof;
                        break;
                    }
                    case Close:
                        disk.Close(x);
                        break;
                }
                return null;
            }
        }
    }

    /// <summary>
    /// A DOS 2 file name: a letter, up to seven more letters or digits, then optionally a dot and up to three. Written without
    /// regular expressions, a part of .NET the release keeps for plug-ins only where the compiler uses it (question 239 (d)).
    /// </summary>
    private static bool IsDosName(string name)
    {
        static bool Alnum(char c) => c is >= 'A' and <= 'Z' or >= '0' and <= '9';
        int dot = name.IndexOf('.');
        string stem = dot < 0 ? name : name[..dot], extension = dot < 0 ? "" : name[(dot + 1)..];
        return stem.Length is >= 1 and <= 8 && stem[0] is >= 'A' and <= 'Z' && stem.All(Alnum) && extension.Length <= 3 && extension.All(Alnum);
    }
}
