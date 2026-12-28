using Grousy.Compiler.Backend;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Plugins;

namespace Grousy.Compiler;

/// <summary>
/// A cartridge (spec 12.2), for any board and writer: code and data in the board's ROM, variables in RAM, initial values
/// copied from ROM. The interrupt vectors, the end of every bank, and the ROM in the board's order, which the writer
/// (<see cref="IFileWriter"/>) gets with the board's settings; the startup code is the package's startup file. Every place
/// comes from the build's <see cref="Board"/>. What only the NES has is <see cref="InesBuild"/>'s.
/// </summary>
internal class CartridgeBuild(OutputBuild.Inputs inputs) : OutputBuild(inputs)
{
    private const int NmiVector = 0xFFFA, ResetVector = 0xFFFC, IrqVector = 0xFFFE;
    /// <summary>The size of the part <c>chr</c>: the PPU's two pattern tables ($0000-$1FFF), which a <c>chr</c> area lies in (spec 8.4).</summary>
    protected const int PatternTables = 0x2000;

    protected readonly Cartridge cartridge = inputs.Program.Layout.Cartridge!;

    private (bool Nmi, bool Irq, ModuleRole? Reset) vectors;
    /// <summary>The ROM's size, the address of its first byte, and its banks (0 for a board without them).</summary>
    protected int romSize, romFirst, bankCount;
    /// <summary>Without banks: the image's first byte, as an offset into the board's ROM areas (<see cref="RomOffset"/>).</summary>
    private int origin;

    protected Board Board => cartridge.Board;
    /// <summary>The board takes a <c>chr</c> area: its writer gets the part <c>chr</c>.</summary>
    protected bool ChrRom => Board.Rules.ForbiddenKind("chr") is null;
    /// <summary>The board's first ROM area, which the program fills first; with banks, the fixed one.</summary>
    protected AddressRange Fixed => Board.CodeAreas[0];
    /// <summary>The ROM areas the resident program fills, by address: the order they have in the image.</summary>
    private readonly List<AddressRange> areas = [.. inputs.Program.Layout.Cartridge!.Board.CodeAreas.OrderBy(a => a.First)];

    /// <summary>Where the end of every bank starts in the fixed ROM (<see cref="Board.BankTail"/>): MMC1's per-bank file, then the vectors.</summary>
    private int TailAddress => areas[^1].Last + 1 - Board.BankTail;
    /// <summary>The per-bank file's first function, where the machine starts when that file sets the reset vector (MMC1's stub); else null.</summary>
    private Label? Stub => vectors.Reset == ModuleRole.EachBank && Program.EachBank.Count > 0 ? LabelOf(Program.EachBank[0]) : null;
    /// <summary>Where a vector the program does not set points: the board's default function (an rti).</summary>
    private Label? Default => Program.VectorDefault is { } f ? LabelOf(f) : null;

    public override int Entry => Stub?.Address ?? base.Entry;
    public override byte Padding => 0xFF;
    public override bool SetsIrqVector => vectors.Irq;

    public override void Planned(RamPlan plan) => vectors = CheckVectors(plan);

    /// <summary>
    /// In a machine that runs programs from RAM: leaves out the startup file's data for the ROM areas that the image does not hold, so
    /// that it does not make the image larger (the Atari's byte at $9FFC, which only a 16 KB cartridge needs), and checks that the other data is wholly in ROM, since what is wholly in RAM is <see cref="RamPlan.CopiedData"/>.
    /// </summary>
    public override void Allocated(RamPlan plan)
    {
        if (!Board.InRamMachine) return;
        plan.FixedImageGlobals.RemoveAll(g => g.Module?.Role == ModuleRole.Startup
            && Board.CodeAreas.Skip(held).Any(a => a.Contains(new AddressRange(g.Address, g.Address + g.Type.Size - 1))));
        var rom = Joined(Board.RomAreas);
        foreach (var g in plan.FixedImageGlobals)
        {
            var range = new AddressRange(g.Address, g.Address + g.Type.Size - 1);
            if (rom.Any(a => a.Contains(range))) continue;
            throw new CompileError(g.Pos, g.Region is not { } region
                ? new Message($"'{g.Name}' at {range} is partly in the cartridge's ROM ({MemoryLayout.List(rom)}) and partly in RAM, and the startup code copies only data that is wholly in RAM.", "Move it wholly to RAM or wholly to ROM", "E1021")
                : new Message($"'{g.Name}' is in the region '{region}' ({Program.Layout.Regions[region]}), which is partly in the cartridge's ROM ({MemoryLayout.List(rom)}) and partly in RAM, and the startup code copies only data that is wholly in RAM.", "Move the region wholly to RAM or wholly to ROM", "E1022"));
        }
    }

    /// <summary>In a machine that runs programs from RAM: how many of the board's ROM areas the image holds, as far as the assemblies so far show.</summary>
    private int held = 1;

    /// <summary>
    /// The vectors the compiler sets (spec 12.2, question 243): those in the board's ROM that no <c>data</c> sets, to the board's default.
    /// Reset is the startup file's <c>data</c> (on MMC1, the per-bank file's) on a board that requires it. The per-bank file is placed at the end of the fixed
    /// bank, before the vectors, and <see cref="File"/> copies it, with the vectors, to every bank.
    /// </summary>
    public override IEnumerable<AsmItem> AfterCode()
    {
        if (Program.EachBank.Count > 0)
        {
            yield return new SectionStart("each bank", TailAddress);
            foreach (var f in Program.EachBank)
                foreach (var item in ItemsOf(f)) yield return item;
        }
        foreach (var (vector, name, target, own) in new[] { (NmiVector, "nmi vector", Default, vectors.Nmi), (IrqVector, "irq vector", Default, vectors.Irq), (ResetVector, "reset vector", Default, vectors.Reset is not null) })
        {
            if (own || target is null || RomOffset(vector) is null) continue;
            yield return new SectionStart(name, vector);
            yield return new AddressByte(target, null, 0, false, target.Name);
            yield return new AddressByte(target, null, 0, true, target.Name);
        }
    }

    /// <summary>
    /// The areas without the startup file's <c>data</c> at the start of the first one: a header that must be there (the C64's CBM80
    /// at $8000) comes before <c>reset</c>.
    /// </summary>
    public override IReadOnlyList<AddressRange> CodeAreas(IReadOnlyList<AddressRange> areas, RamPlan plan)
    {
        int first = areas[0].First;
        foreach (var g in plan.FixedImageGlobals.Where(g => g.Module?.Role == ModuleRole.Startup).OrderBy(g => g.Address))
            if (g.Address == first) first += g.Type.Size;
        return first == areas[0].First ? areas : [areas[0] with { First = first }, .. areas.Skip(1)];
    }

    /// <summary>
    /// Once the program is laid out, how much ROM the image holds is known: in a machine that runs programs from RAM, the
    /// variables get the RAM that this leaves (<see cref="Board.Variables"/>), and the startup file's data for those areas is in the image.
    /// </summary>
    public override bool Settled(AssembledCode code)
    {
        if (!Board.InRamMachine || Areas(code) <= held) return true;
        held = Areas(code);
        Program.Layout.UseImageOf(held);
        return false;
    }

    /// <summary>How many of the board's ROM areas the image holds, for <see cref="Board.ForSize"/>.</summary>
    private int Areas(AssembledCode code) => Board.BankWindows.Count > 0 ? 1 : Units(code).Count;

    /// <summary>
    /// In a machine that runs programs from RAM, no variable with an address or a region of its own is in the image's ROM, and no function
    /// at a fixed address that is called, or its address used, a routine of the machine's ROM, whose place the image's takes (the KERNAL's, on the C64's
    /// <c>ultimax</c>). One in <c>data</c> that the program places there is its own.
    /// </summary>
    public override void CheckVariables(AssembledCode code)
    {
        if (!Board.InRamMachine) return;
        var rom = Board.BankWindows.Count > 0 ? Joined(Board.CodeAreas) : RomInImage(Units(code));
        foreach (var g in Program.Globals.Where(g => !g.IsData && (g.FixedAddress is not null || g.Region is not null)))
            if (new AddressRange(g.Address, g.Address + g.Type.Size - 1) is var range && rom.Any(range.Overlaps))
            {
                // A library's variable: the error is at the program's function that leads to it.
                var path = g.Module is { IsLibrary: true } ? Program.PathFromOwnCode(f => f.UsedGlobals.Any(u => u.Storage == g)) : null;
                // Only a variable that is the vector, or a byte of it, is meant as one: a buffer that reaches it is not.
                (string? vector, int vectorAt) = Vectors.FirstOrDefault(v => v.Name != "reset" && new AddressRange(v.Address, v.Address + 1).Contains(range));
                throw new CompileError(path?[0].Pos ?? g.Pos,
                    $"'{g.Name}' at {range} is in the cartridge's ROM ({MemoryLayout.List(rom)}), which a program cannot change{(path is null ? "" : $", and '{path[0].Name}' uses it{Way(path)}")}.",
                    vector is null ? $"Move it to RAM, {Board.ForSize(Board.Variables, Areas(code))}"
                        : $"Write data {vector}_vector: u16 @ ${vectorAt:X4} = addr({vector}), with your interrupt fn, and do not change it at run time", "E1013");
            }
        var placed = Program.Globals.Where(g => g.IsData && (g.FixedAddress is not null || g.Region is not null)).Select(g => new AddressRange(g.Address, g.Address + g.Type.Size - 1)).ToList();
        bool InMachineRom(FunctionSymbol f) => f.FixedAddress is int at && rom.Any(r => r.Contains(new AddressRange(at, at))) && !placed.Any(d => d.Contains(new AddressRange(at, at)));
        if (Program.PathFromOwnCode(InMachineRom) is { } calls)
            throw new CompileError(calls[0].Pos,
                $"'{calls[0].Name}' uses '{calls[^1].Name}' at ${calls[^1].FixedAddress:X4}{(calls.Count > 2 ? Way(calls) : "")}, a routine of the machine's ROM, and the cartridge's ROM ({MemoryLayout.List(rom)}) is in its place.",
                "Remove the call, or the addr() of it, or use a board that leaves the machine's ROM there", "E1024");
    }

    private static string Way(List<FunctionSymbol> path) => path.Count > 1 ? $" ({string.Join(" -> ", path.Select(f => f.Name))})" : "";

    /// <summary>
    /// What the board holds, from its ROM areas; the fix names banks: the board's, or the package's boards that have them. When the
    /// board would hold the program, and only fixed data that divides the ROM leaves no room for one piece of it, the error says that.
    /// </summary>
    public override CompileError? Full(CompileError noRoom)
    {
        if (noRoom.Reason is AreasFull { DividedPiece: { } piece })
            return new CompileError(noRoom.Pos,
                $"{noRoom.Parts.Problem} The free ROM of the board '{Board.Name}' would hold the rest of the program, but not in one piece.",
                "Make this piece smaller (split a table or a function in two)" + (MovingDataHelps(piece) ? ", or move the data placed with '@' that divides the ROM" : ""), "E1023");
        var banked = Platform.Boards.Where(b => b.BankWindows.Count > 0).Select(b => b.Name).ToList();
        bool banks = Board.BankWindows.Count > 0;
        return new CompileError(noRoom.Pos,
            $"{noRoom.Parts.Problem} The board '{Board.Name}' holds at most {Size(Board.FixedSize)} of the program{(banks ? " outside its banks" : "")} ({MemoryLayout.List(Joined(areas))}).",
            "Make the program smaller" + (banks ? ", or put modules in banks with 'import m @ area[n]'" : banked.Count > 0 ? $", or use a board with banks: {string.Join(", ", banked)}" : ""), "E1012");
    }

    /// <summary>The program's own data divides the ROM, and without it the ROM has a part of <paramref name="size"/> bytes: the startup file's data stays.</summary>
    private bool MovingDataHelps(int size)
    {
        var data = Program.Globals.Where(g => g.IsData && (g.FixedAddress is not null || g.Region is not null) && g.Address < NmiVector && RomOffset(g.Address) is not null)
            .ToLookup(g => g.Module?.Role is ModuleRole.Startup or ModuleRole.EachBank, g => new AddressRange(g.Address, g.Address + g.Type.Size - 1));
        return data[false].Any() && MemoryLayout.Subtract(Joined(areas), data[true]).Any(a => a.Size >= size);
    }

    public override IReadOnlyList<(int Address, byte[] Bytes)> Rom => rom;
    private List<(int Address, byte[] Bytes)> rom = [];
    public override byte[] Banks => banks;
    private byte[] banks = [];

    /// <summary>
    /// A board with <see cref="Board.JoinRom"/> (NROM fills $C000-$FFFF first, so a small program is NROM-128): a program that
    /// does not fit is laid out again with adjacent areas joined, $8000-$FFFF, so that a function or table may be larger than 16 KB.
    /// </summary>
    public override IReadOnlyList<AddressRange>? Rejoined(IReadOnlyList<AddressRange> areas)
    {
        if (!Board.JoinRom) return null;
        var joined = Joined(areas);
        return joined.Count < areas.Count ? joined : null;
    }

    /// <summary><paramref name="areas"/> by address, adjacent ones as one.</summary>
    private static List<AddressRange> Joined(IEnumerable<AddressRange> areas)
    {
        var joined = new List<AddressRange>();
        foreach (var a in areas.OrderBy(a => a.First))
            if (joined.Count > 0 && joined[^1].Last + 1 == a.First) joined[^1] = joined[^1] with { Last = a.Last };
            else joined.Add(a);
        return joined;
    }

    /// <summary>The offset of <paramref name="address"/> in the ROM areas laid one after another by address, or null outside them.</summary>
    private int? RomOffset(int address)
    {
        int offset = 0;
        foreach (var a in areas)
        {
            if (address >= a.First && address <= a.Last) return offset + address - a.First;
            offset += a.Size;
        }
        return null;
    }

    /// <summary>
    /// The interrupt vectors <c>data</c> sets (spec 12.2, question 243): reset is the startup file's (or the per-bank file's), and NMI
    /// and IRQ must be the address of an <c>interrupt fn</c> or an <c>asm fn</c>, which return with rti.
    /// Returns which of NMI and IRQ are set, and the file that sets reset. Data outside ROM is an error: the cartridge cannot
    /// put bytes in RAM.
    /// </summary>
    private (bool Nmi, bool Irq, ModuleRole? Reset) CheckVectors(RamPlan plan)
    {
        bool nmi = false, irq = false;
        ModuleRole? reset = null;
        var rom = Joined(Board.RomAreas);
        foreach (var g in plan.FixedImageGlobals)
        {
            var range = new AddressRange(g.Address, g.Address + g.Type.Size - 1);
            if (!rom.Any(a => a.Contains(range)))
                throw new CompileError(g.Pos,
                    $"'{g.Name}' at {range} is outside the cartridge's ROM ({MemoryLayout.List(rom)}), and the image cannot put bytes in RAM.", "Make it a 'var' with an initial value and no fixed address, which the startup code copies to RAM, or place it in ROM", "E0112");
            if (g.Module is not { InBank: true } && Board.BankWindows.FirstOrDefault(w => w.Area.Overlaps(range)) is { } window)
                throw new CompileError(g.Pos,
                    $"'{g.Name}' at {range} is in the bank window {window.Area}, and its module is in the board's fixed ROM.", $"Place it in {MemoryLayout.List(Joined(areas))}, or put its module in a bank with 'import m @ area[n]'", "E0935");
            if (range.Overlaps(new AddressRange(ResetVector, ResetVector + 1)) && g.Module?.Role is ModuleRole.Startup or ModuleRole.EachBank)
                reset = g.Module.Role;
            else if (range.Overlaps(new AddressRange(ResetVector, ResetVector + 1)))
                throw new CompileError(g.Pos,
                    $"'{g.Name}' at {range} covers the reset vector (${ResetVector:X4}), which belongs to the startup code: reset sets up the machine and then calls main.", "Remove the data, and start the program in main", "E0113");
            // The per-bank file's own data is part of the end of every bank.
            if (Board.BankTail > 0 && g.Module?.Role != ModuleRole.EachBank && new AddressRange(TailAddress, Math.Min(areas[^1].Last, NmiVector - 1)) is var stubRange && range.Overlaps(stubRange))
                throw CoversTail(g, range, stubRange, Board);
            foreach (var (vector, what) in new[] { (NmiVector, "NMI"), (IrqVector, "IRQ") })
            {
                if (!range.Overlaps(new AddressRange(vector, vector + 1))) continue;
                int at = vector - g.Address;
                var fill = g.AddressFills.FirstOrDefault(f => f.Part == AddressPart.Word && GrousyCompiler.LayoutIndex(g, f.Index) == at && GrousyCompiler.LayoutIndex(g, f.Index + 1) == at + 1);
                var f = fill?.Function;
                if (f is null || fill!.Offset != 0 || !(f.IsInterrupt && !f.IsPart || f.Declaration?.IsAsm == true))
                    throw new CompileError(g.Pos,
                        $"The {what} vector (${vector:X4}) must be the address of an interrupt fn or an asm fn, which return with rti" +
                        (f is null || fill!.Offset != 0 ? "" : f.IsPart ? $"; '{f.Name}' is called by another interrupt fn, so it is compiled as a part, which returns with rts"
                            : $"; '{f.Name}' is a plain fn, which returns with rts") + ".",
                        f is not null && !f.IsPart && fill!.Offset == 0 ? $"Declare it 'interrupt fn {f.Name}'" : "Write addr() of an interrupt fn", "E0719");
                // Decision 2026-11-14 (question 169): an interrupt can come with any bank selected.
                if (f.Module is { InBank: true } m)
                    throw new CompileError(g.Pos,
                        $"The {what} vector (${vector:X4}) points to '{f.Name}' in bank {m.Bank} of the bank area '{m.OverlayArea}', but an interrupt can come with any bank selected.", $"Call it from a resident interrupt fn through an interface its module implements, or import {m.Name} without '@ {m.OverlayArea}[{m.Bank}]'", "E0115");
                if (vector == NmiVector) nmi = true; else irq = true;
            }
        }
        // The board's requirement (decision 2026-12-20, question 245): the default fills only a vector that is not required.
        foreach (var (name, vector) in Vectors.Where(v => Board.RequiredVectors.Contains(v.Name)))
            if (!(name switch { "nmi" => nmi, "irq" => irq, _ => reset is not null }))
                throw new CompileError(new SourcePos(1, 1, (name == "reset" ? Program.Reset ?? Program.EachBank.FirstOrDefault() : null)?.Pos.File ?? Program.Main.Pos.File),
                    $"The board '{Board.Name}' requires the {(name == "reset" ? name : name.ToUpperInvariant())} vector (${vector:X4}), and no data sets it.", $"Write data {name}_vector: u16 @ ${vector:X4} = addr({name}), with your function", "E0925");
        return (nmi, irq, reset);
    }

    /// <summary>
    /// The cartridge's file, from its writer: this lays out the ROM in the board's order, and the writer adds its header and
    /// settings. With banks, each window's banks by number, then the fixed ROM; else the ROM areas by address, as much of them
    /// as the program needs (<see cref="Unbanked"/>). Bytes no code or data covers are $FF, as erased ROM. The part <c>chr</c>
    /// holds the data of the <c>chr</c> area at its PPU addresses, zeros elsewhere.
    /// </summary>
    public override byte[] File(AssembledCode code, RamPlan plan, int first, byte[] image, IReadOnlyList<Module> banks)
    {
        var rom = Board.BankWindows.Count > 0 ? Banked(code, banks) : Unbanked(code);
        romSize = rom.Length;
        var chr = ChrRom ? new byte[PatternTables] : [];
        foreach (var g in plan.ChrGlobals) GrousyCompiler.ByteLayout(g, g.InitialBytes ?? new byte[g.Type.Size]).CopyTo(chr, g.Address);
        return Format.Write(new FileImage(romFirst, rom, [], null)
        {
            Settings = cartridge.Settings,
            Parts = new Dictionary<string, byte[]> { ["chr"] = chr },
        });
    }

    /// <summary>
    /// Each window's banks by number, at the number times the window's size, then the fixed ROM: as many banks as the highest
    /// number needs, and as the writer holds (iNES: a power of two). Every bank but the fixed ones ends with the board's tail.
    /// </summary>
    private byte[] Banked(AssembledCode code, IReadOnlyList<Module> banks)
    {
        int bankSize = Board.BankSize;
        var units = banks.GroupBy(m => m.Unit!).ToDictionary(g => g.Key, g => (Window: WindowOf(g.First()), Bank: g.First().Bank!.Value));
        bankCount = Math.Max(Format.BankCount(Board.BanksNeeded(units.Values)), Board.BankWindows.Max(w => w.Min * w.Area.Size / bankSize));
        var rom = new byte[bankCount * bankSize];
        Array.Fill(rom, (byte)0xFF);
        romFirst = areas[0].First;
        foreach (var (address, bytes) in code.Segments) bytes.CopyTo(rom, rom.Length - Board.FixedSize + RomOffset(address)!.Value);
        this.rom = [.. areas.Select(a => (a.First, rom.AsSpan(rom.Length - Board.FixedSize + RomOffset(a.First)!.Value, a.Size).ToArray()))];
        this.banks = rom;
        foreach (var (unit, (window, n)) in units)
            if (code.Overlays.TryGetValue(unit, out var bankSegments))
                foreach (var (address, bytes) in bankSegments) bytes.CopyTo(rom, n * window.Area.Size + address - window.Area.First);
        if (Board.BankTail > 0)
            for (int n = 0; n < bankCount - Board.FixedBanks(bankSize); n++) WriteTail(rom, n * bankSize);
        return rom;
    }

    /// <summary>
    /// The size of an image without banks, in units of the first ROM area's size: that area, and the units above and below it the
    /// program reaches, as many as the writer holds (NROM: 16 or 32 KB). Units the writer adds go where the board has more ROM.
    /// <c>Origin</c> is the first unit's offset into the ROM areas.
    /// </summary>
    private (int Count, int Origin) Units(AssembledCode code)
    {
        int unit = Fixed.Size, at = RomOffset(Fixed.First)!.Value;
        var used = code.Segments.Select(s => (First: RomOffset(s.Address)!.Value, End: RomOffset(s.Address)!.Value + s.Bytes.Length)).ToList();
        int below = used.Select(u => (at - u.First + unit - 1) / unit).Append(0).Max(), above = used.Select(u => (u.End - 1 - at) / unit).Append(0).Max();
        int needed = below + 1 + above, count = Format.BankCount(needed);
        if (at > 0 || areas.Count == 1) below += count - needed;
        return (count, at - below * unit);
    }

    /// <summary>The ROM areas by address, as many units of the first area's size as the image holds (<see cref="Units"/>).</summary>
    private byte[] Unbanked(AssembledCode code)
    {
        (int count, origin) = Units(code);
        var rom = new byte[count * Fixed.Size];
        Array.Fill(rom, (byte)0xFF);
        romFirst = areas.Where(a => RomOffset(a.First) <= origin).Select(a => a.First + origin - RomOffset(a.First)!.Value).Append(areas[0].First + Math.Min(origin, 0)).Max();
        foreach (var (address, bytes) in code.Segments) bytes.CopyTo(rom, RomOffset(address)!.Value - origin);
        this.rom = [.. RomInImage(Units(code)).Select(a => (a.First, rom[(RomOffset(a.First)!.Value - origin)..(RomOffset(a.Last)!.Value - origin + 1)]))];
        return rom;
    }

    /// <summary>The bank window of the area <paramref name="module"/> is placed in.</summary>
    private BoardWindow WindowOf(Module module) => Board.WindowOf(Program.Layout.Banks[module.OverlayArea!]);

    /// <summary>
    /// The end of the bank at <paramref name="bank"/> in the ROM: the fixed ROM's end, the per-bank file (the reset stub) and the
    /// vectors, reset as it is there, and NMI and IRQ to the default handler, since the program's handlers are not in the
    /// fixed ROM's place with this bank.
    /// </summary>
    private void WriteTail(byte[] rom, int bank)
    {
        int to = bank + Board.BankSize - Board.BankTail;
        rom.AsSpan(rom.Length - Board.BankTail).CopyTo(rom.AsSpan(to));
        foreach (int vector in new[] { NmiVector, IrqVector })
        {
            if (RomOffset(vector) is null || vector < TailAddress) continue;
            int target = (Default ?? Start).Address;
            rom[to + vector - TailAddress] = (byte)target;
            rom[to + vector - TailAddress + 1] = (byte)(target >> 8);
        }
    }

    /// <summary>
    /// A label's place (<see cref="LabelPlace"/>, which Mesen's labels name): <c>ram</c>, the machine's RAM (<see cref="RamPlace"/>);
    /// <c>work</c>, the board's RAM, at its offset into that; <c>prg</c>, ROM, at its offset into the image's ROM and in its bank; registers have none. With banks, the fixed bank is the last, and a label of a module in a
    /// bank is in that module's bank. Tile data (in a chr area) has a PPU address, which is its offset into CHR ROM.
    /// </summary>
    public override Func<string, int, LabelPlace?>? LabelPlaces(IReadOnlyList<Module> banks)
    {
        var moduleBanks = banks.ToDictionary(m => m.Name, m => (Window: WindowOf(m), Bank: m.Bank!.Value));
        var chr = Program.Globals.Where(g => g.InChr).Select(g => g.Name).ToHashSet();
        return (name, address) =>
        {
            if (chr.Contains(name)) return new LabelPlace("chr", address);
            if (RamPlace(address) is { } ram) return new LabelPlace("ram", ram);
            if (Board.WorkRam is { } work && address >= work.First && address <= work.Last) return new LabelPlace("work", address - work.First);
            if (RomOffset(address) is { } offset)
            {
                int at = bankCount == 0 ? offset - origin : romSize - Board.FixedSize + offset;
                return at >= 0 && at < romSize ? Rom(at) : null;
            }
            int dot = name.IndexOf('.');
            return dot > 0 && moduleBanks.TryGetValue(name[..dot], out var bank) && bank.Window.Area.Contains(new AddressRange(address, address))
                ? Rom(bank.Bank * bank.Window.Area.Size + address - bank.Window.Area.First) : null;
        };

        // The bank is the one of the fixed area's size the offset is in, as FCEUX numbers its label files (NROM-256's second half is bank 1).
        LabelPlace Rom(int offset) => new("prg", offset) { Bank = offset / Fixed.Size };
    }

    /// <summary>The place of <paramref name="address"/> in the machine's RAM, or null outside it.</summary>
    protected virtual int? RamPlace(int address) => address <= Platform.RamEnd ? address : null;

    /// <summary>The cartridge: its board, its ROM, the RAM on it (not a second piece of the machine's own), and what the startup code copies.</summary>
    public override IEnumerable<string> ReportLines(RamPlan plan)
    {
        var copies = new[] { (Size: plan.CopiedSize, What: "initial values"), (Size: plan.CopiedData.Sum(g => g.Type.Size), What: "data") }
            .Where(c => c.Size > 0).Select(c => $"{GrousyCompiler.Plural(c.Size, "byte", "bytes")} of {c.What}").ToList();
        yield return $"Cartridge: {Board.Name}{HeaderFacts}, " +
            (Board.BankWindows.Count == 0 ? $"{Size(romSize)} of {RomName} at {MemoryLayout.List(RomInImage((romSize / Fixed.Size, origin)))}"
                : $"{Size(romSize)} of {RomName} in {BankCounts()}, the last {(Board.FixedBanks(Board.BankSize) == 1 ? "" : $"{Size(Board.FixedSize)} ")}fixed at {MemoryLayout.List(Joined(areas))}") +
            FurtherRom +
            (Board.WorkRam is { } work && RamPlace(work.First) is null ? $", {Size(work.Size)} of {WorkRamName} at {work}" : "") +
            (copies.Count > 0 ? $"; the startup code copies {string.Join(" and ", copies)} to RAM" : "");
    }

    /// <summary>What the report says of the file's header after the board's name, of its memories, and of ROM beside the program's: the NES's.</summary>
    protected virtual string HeaderFacts => "";
    protected virtual string RomName => "ROM";
    protected virtual string WorkRamName => "RAM";
    protected virtual string FurtherRom => "";

    /// <summary>The addresses of the ROM areas an image without banks holds, adjacent ones as one.</summary>
    private List<AddressRange> RomInImage((int Count, int Origin) units) => Joined(areas.Select(a => (Area: a, Offset: RomOffset(a.First)!.Value - units.Origin))
        .Where(a => a.Offset + a.Area.Size > 0 && a.Offset < units.Count * Fixed.Size)
        .Select(a => new AddressRange(a.Area.First + Math.Max(0, -a.Offset), a.Area.Last - Math.Max(0, a.Offset + a.Area.Size - units.Count * Fixed.Size))));

    protected static string Size(int bytes) => bytes % 1024 == 0 ? $"{bytes / 1024} KB" : GrousyCompiler.Plural(bytes, "byte", "bytes");

    /// <summary>The image's banks as the report counts them: "4 banks of 16 KB", for each size of window.</summary>
    private string BankCounts() => string.Join(" or ", Board.BankWindows.Select(w => w.Area.Size).Distinct()
        .Select(size => $"{GrousyCompiler.Plural(romSize / size, "bank", "banks")} of {Size(size)}"));
}
