using Grousy.Compiler.Backend;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Plugins;

namespace Grousy.Compiler;

/// <summary>
/// A cartridge with no fixed bank (spec 12.2: the C64's <c>magicdesk</c>, the Atari's <c>atarimax</c>): nothing in ROM stays visible while
/// banks change, so the resident program runs from RAM (<see cref="Board.Program"/>), laid out as a program file's. Bank 0 holds the
/// startup file and the start of the program's bytes, which go on in the banks above the highest module's. The startup file copies them to
/// their places, from the list <c>build.moves</c>, and goes on in <c>build.setup</c>, in RAM.
/// </summary>
internal sealed class RamCartridgeBuild(OutputBuild.Inputs inputs) : OutputBuild(inputs)
{
    /// <summary>A piece of the program: <paramref name="Count"/> bytes, seen at <paramref name="From"/> with <paramref name="Bank"/> selected, that belong at <paramref name="To"/>.</summary>
    private readonly record struct Move(int Bank, int From, int To, int Count);

    /// <summary>The size of an entry of <c>build.moves</c>: the bank, from, to and the count, words low byte first.</summary>
    private const int EntrySize = 7;
    /// <summary>What ends <c>build.moves</c>, in the place of a bank.</summary>
    private const byte EndOfMoves = 0xFF;
    /// <summary>Below this, the startup file keeps its pointers and runs the code that copies: zero page and the stack's page.</summary>
    private const int CopierEnd = 0x0200;

    private readonly Cartridge cartridge = inputs.Program.Layout.Cartridge!;
    private readonly Label movesLabel = new("build.moves");
    private List<Move> moves = [];
    /// <summary>The entries <c>build.moves</c> has room for. It only grows: a longer list leaves less of bank 0 to the program, which can change the count again.</summary>
    private int entries;
    private int bankCount;
    private byte[] rom = [];

    private Board Board => cartridge.Board;
    private BoardWindow Window => Board.BankWindows[0];
    private int BankSize => Window.Area.Size;
    /// <summary>The part of a bank between the bytes that every bank has.</summary>
    private AddressRange Room => Board.BankRoom(Window);
    private AddressRange Head => new(Window.Area.First, Window.Area.First + Board.BankHead - 1);
    private AddressRange Tail => new(Window.Area.Last + 1 - Board.BankTail, Window.Area.Last);

    public override (string Unit, AddressRange Area)? StartupBank => (Module.StartupBankUnit, Room);
    public override Label? Moves => movesLabel;

    /// <summary>Where data with an address may not be: the program's in the bank window, and a module's on the bytes that every bank has.</summary>
    public override void Allocated(RamPlan plan)
    {
        foreach (var g in plan.FixedImageGlobals.Where(g => g.Module?.Role is not (ModuleRole.Startup or ModuleRole.EachBank)))
        {
            var range = new AddressRange(g.Address, g.Address + g.Type.Size - 1);
            if (g.Module is not { InBank: true })
            {
                if (range.Overlaps(Window.Area))
                    throw new CompileError(g.Pos, $"'{g.Name}' at {range} is in the bank window {Window.Area}, and its module is in the resident program, which the board '{Board.Name}' runs from RAM.",
                        "Move it out of the window, or put its module in a bank with 'import m @ area[n]'", "E1033");
            }
            else if (Board.BankHead > 0 && range.Overlaps(Head))
                throw new CompileError(g.Pos, $"'{g.Name}' at {range} covers the header ({Head}), which the board '{Board.Name}' needs at the start of every bank.", "Move the data above it", "E1032");
            else if (Board.BankTail > 0 && range.Overlaps(Tail))
                throw CoversTail(g, range, Tail, Board);
        }
    }

    /// <summary>What bank 0 holds beside the startup file's own functions and data: the per-bank file, <c>reset</c>, and the list of moves.</summary>
    public override IEnumerable<AsmItem> AfterCode()
    {
        if (Program.EachBank.Count > 0)
        {
            yield return new SectionStart("each bank", Board.BankHead > 0 ? Head.First : Tail.First, Overlay: Module.StartupBankUnit);
            foreach (var f in Program.EachBank)
                foreach (var item in ItemsOf(f)) yield return item;
        }
        var reset = Program.Reset!;
        yield return new SectionStart(reset.Name, Overlay: Module.StartupBankUnit, Module: reset.Module?.Name);
        yield return new LabelDef(Start);
        foreach (var item in ItemsOf(reset)) yield return item;
        yield return new SectionStart(movesLabel.Name, Overlay: Module.StartupBankUnit, Module: reset.Module?.Name);
        yield return new LabelDef(movesLabel);
        yield return new Comment("the program's pieces: bank, from, to, count");
        foreach (var m in moves)
            yield return new DataBytes([(byte)m.Bank, (byte)m.From, (byte)(m.From >> 8), (byte)m.To, (byte)(m.To >> 8), (byte)m.Count, (byte)(m.Count >> 8)]);
        yield return new DataBytes([EndOfMoves, .. new byte[(entries - moves.Count) * EntrySize]]);
    }

    /// <summary>The moves for where the code went; assembled again until they are the ones in the image.</summary>
    public override bool Settled(AssembledCode code)
    {
        var needed = MovesOf(code);
        if (needed.SequenceEqual(moves)) return true;
        moves = needed;
        entries = Math.Max(entries, needed.Count);
        return false;
    }

    /// <summary>The program's bytes one after another, in the room that bank 0's own contents leave, then in the banks above the highest module's.</summary>
    private List<Move> MovesOf(AssembledCode code)
    {
        if (code.Sections.FirstOrDefault(s => s.Overlay is null && s.Size > 0 && s.Address < CopierEnd) is { } low)
            throw new CompileError(Program.Main.Pos,
                $"'{low.Name}' at {new AddressRange(low.Address, low.Address + low.Size - 1)} would be copied over the startup code's copier, which runs from RAM with its pointers in $0000-${CopierEnd - 1:X4}.", $"Place it at ${CopierEnd:X4} or above", "E1035");
        int bank = 0, at = code.Sections.Where(s => s.Overlay == Module.StartupBankUnit && Room.Contains(new AddressRange(s.Address, s.Address)))
            .Select(s => s.Address + s.Size).Append(Room.First).Max();
        int next = Math.Max(1, Program.Modules.Where(m => m.InBank).Select(m => m.Bank!.Value + 1).DefaultIfEmpty(1).Max());
        var list = new List<Move>();
        foreach (var (address, bytes) in code.Segments)
            for (int done = 0; done < bytes.Length;)
            {
                if (at > Room.Last) (bank, at, next) = (next, Room.First, next + 1);
                int count = Math.Min(bytes.Length - done, Room.Last + 1 - at);
                list.Add(new Move(bank, at, address + done, count));
                at += count;
                done += count;
            }
        return list;
    }

    public override byte[] File(AssembledCode code, RamPlan plan, int first, byte[] image, IReadOnlyList<Module> banks)
    {
        int needed = 1 + banks.Select(m => m.Bank!.Value).Concat(moves.Select(m => m.Bank)).DefaultIfEmpty(0).Max();
        int highest = banks.Select(m => m.Bank!.Value).DefaultIfEmpty(0).Max();
        // With the modules in the lowest banks, no bank below the highest module's is empty.
        int fewest = needed - highest + banks.Select(m => m.Bank).Distinct().Count();
        if (fewest > Window.Max)
        {
            // Modules can share a bank: the fix only where the board's banks are enough for all of their bytes.
            int moduleBytes = banks.Select(m => m.Unit!).Distinct().Sum(u => code.Overlays.GetValueOrDefault(u)?.Sum(s => s.Bytes.Length) ?? 0);
            int together = needed - highest + Math.Max(1, (moduleBytes + Room.Size - 1) / Room.Size);
            throw new CompileError(Program.Main.Pos, $"The program needs {fewest} banks, and the board '{Board.Name}' has at most {Window.Max}.",
                together <= Window.Max ? "Make the program smaller, or put modules together in one bank" : "Make the program smaller", "E1042");
        }
        if (needed > Window.Max)
            throw new CompileError(Program.Main.Pos,
                $"The program goes on in the banks above the highest module's, which is bank {highest}, and needs {needed} banks; the board '{Board.Name}' has at most {Window.Max}.", "Use lower bank numbers for the modules", "E1038");
        bankCount = Math.Max(Window.Min, Format.BankCount(needed));
        rom = new byte[bankCount * BankSize];
        Array.Fill(rom, (byte)0xFF);
        foreach (var (unit, bank) in banks.Select(m => (m.Unit!, m.Bank!.Value)).Distinct().Append((Module.StartupBankUnit, 0)))
            foreach (var (address, bytes) in code.Overlays.GetValueOrDefault(unit) ?? []) bytes.CopyTo(rom, bank * BankSize + address - Window.Area.First);
        foreach (var m in moves) image.AsSpan(m.To - first, m.Count).CopyTo(rom.AsSpan(m.Bank * BankSize + m.From - Window.Area.First));
        for (int bank = 1; bank < bankCount; bank++)
        {
            rom.AsSpan(0, Board.BankHead).CopyTo(rom.AsSpan(bank * BankSize));
            rom.AsSpan(BankSize - Board.BankTail, Board.BankTail).CopyTo(rom.AsSpan((bank + 1) * BankSize - Board.BankTail));
        }
        return Format.Write(new FileImage(Window.Area.First, rom, [], null) { Settings = cartridge.Settings });
    }

    public override byte[] Banks => rom;

    /// <summary>A program that does not fit in the RAM can move modules to banks.</summary>
    public override CompileError? Full(CompileError noRoom) =>
        new(noRoom.Pos, $"{noRoom.Parts.Problem} The board '{Board.Name}' runs the program from RAM.", "Make the program smaller, or put modules in banks with 'import m @ area[n]'", "E1037");

    public override IEnumerable<string> ReportLines(RamPlan plan)
    {
        var above = moves.Select(m => m.Bank).Where(b => b > 0).ToList();
        string from = above.Count == 0 ? "bank 0" : above[0] == above[^1] ? $"bank 0 and bank {above[0]}" : $"bank 0 and banks {above[0]}-{above[^1]}";
        yield return $"Cartridge: {Board.Name}, {rom.Length / 1024} KB of ROM in {GrousyCompiler.Plural(bankCount, "bank", "banks")} of {BankSize / 1024} KB at {Window.Area}; the startup code copies the program, "
            + $"{GrousyCompiler.Plural(moves.Sum(m => m.Count), "byte", "bytes")}, from {from} to RAM";
    }
}
