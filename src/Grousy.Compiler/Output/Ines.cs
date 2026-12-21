using Grousy.Compiler.Backend;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Plugins;

namespace Grousy.Compiler;

/// <summary>
/// A NES cartridge (spec 12.2): code and data in the board's ROM, variables in RAM, initial values
/// copied from ROM. The interrupt vectors, the end of every bank, and the iNES file; the startup code is the package's startup file.
/// The ROM's places come from the cartridge's <see cref="Board"/>.
/// </summary>
internal sealed class InesBuild(OutputBuild.Inputs inputs) : OutputBuild(inputs)
{
    /// <summary>The RAM's mirrors end here: the PPU's registers follow.</summary>
    private const int RamMirrorsEnd = 0x2000;
    private const int NmiVector = 0xFFFA, ResetVector = 0xFFFC, IrqVector = 0xFFFE;
    /// <summary>The PPU's two pattern tables ($0000-$1FFF), which CHR ROM fills.</summary>
    private const int PatternTables = 0x2000;

    private readonly Cartridge cartridge = inputs.Program.Layout.Cartridge!;

    private (bool Nmi, bool Irq) vectors;
    private int prgSize, prgFirst, bankCount;

    private Board Board => cartridge.Board;
    /// <summary>The build's mirroring, from its options' writer settings (iNES: 1 vertical, 0 horizontal), for the report.</summary>
    private bool VerticalMirroring => cartridge.Settings.GetValueOrDefault("mirroring") == 1;
    /// <summary>The board has CHR ROM: it takes a <c>chr</c> area.</summary>
    private bool ChrRom => Board.Rules.ForbiddenKind("chr") is null;
    /// <summary>The fixed ROM, last in the image: the board's first code area ($C000-$FFFF).</summary>
    private AddressRange Fixed => Board.CodeAreas[0];
    /// <summary>The ROM's first address: the lowest of the board's code areas and bank window ($8000).</summary>
    private int RomFirst => Board.RomAreas.Min(a => a.First);

    /// <summary>Where the end of every bank starts in the fixed bank (<see cref="Board.BankTail"/>): MMC1's per-bank file, then the vectors.</summary>
    private int TailAddress => Fixed.Last + 1 - Board.BankTail;
    /// <summary>The per-bank file's first function, where reset points on a board whose every bank ends with it (MMC1's stub); else null.</summary>
    private Label? Stub => Program.EachBank.Count > 0 ? LabelOf(Program.EachBank[0]) : null;
    /// <summary>Where a vector the program does not set points: the board's default function (an rti).</summary>
    private Label? Default => Program.VectorDefault is { } f ? LabelOf(f) : null;

    public override int Entry => Stub?.Address ?? base.Entry;
    public override byte Padding => 0xFF;
    public override bool SetsIrqVector => vectors.Irq;

    public override void Planned(RamPlan plan) => vectors = CheckVectors(plan);

    /// <summary>
    /// The vectors the compiler sets (spec 12.2, question 243): NMI and IRQ, when no <c>data</c> sets them, to the board's default.
    /// Reset is the startup file's <c>data</c> (on MMC1, the per-bank file's). The per-bank file is placed at the end of the fixed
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
        foreach (var (vector, name, target, own) in new[] { (NmiVector, "nmi vector", Default, vectors.Nmi), (IrqVector, "irq vector", Default, vectors.Irq) })
        {
            if (own || target is null) continue;
            yield return new SectionStart(name, vector);
            yield return new AddressByte(target, null, 0, false, target.Name);
            yield return new AddressByte(target, null, 0, true, target.Name);
        }
    }

    /// <summary>
    /// A board with <see cref="Board.JoinRom"/> (NROM fills $C000-$FFFF first, so a small program is NROM-128): a program that
    /// does not fit is laid out again with adjacent areas joined, $8000-$FFFF, so that a function or table may be larger than 16 KB.
    /// </summary>
    public override IReadOnlyList<AddressRange>? Rejoined(IReadOnlyList<AddressRange> areas)
    {
        if (!Board.JoinRom) return null;
        var joined = new List<AddressRange>();
        foreach (var a in areas.OrderBy(a => a.First))
            if (joined.Count > 0 && joined[^1].Last + 1 == a.First) joined[^1] = joined[^1] with { Last = a.Last };
            else joined.Add(a);
        return joined.Count < areas.Count ? joined : null;
    }

    /// <summary>
    /// The interrupt vectors <c>data</c> sets (spec 12.2, question 243): reset is the startup file's (or the per-bank file's), and NMI
    /// and IRQ must be the address of an <c>interrupt fn</c> or an <c>asm fn</c>, which return with rti.
    /// Returns which of NMI and IRQ are set. Data outside ROM is an error: the cartridge cannot
    /// put bytes in RAM.
    /// </summary>
    private (bool Nmi, bool Irq) CheckVectors(RamPlan plan)
    {
        bool nmi = false, irq = false, reset = false;
        var rom = new AddressRange(RomFirst, 0xFFFF);
        foreach (var g in plan.FixedImageGlobals)
        {
            var range = new AddressRange(g.Address, g.Address + g.Type.Size - 1);
            if (range.First < rom.First)
                throw new CompileError(g.Pos,
                    $"'{g.Name}' at {range} is outside the cartridge's ROM ({rom}), and the image cannot put bytes in RAM.", "Make it a 'var' with an initial value and no fixed address, which the startup code copies to RAM, or place it in ROM", "E0112");
            if (range.Overlaps(new AddressRange(ResetVector, ResetVector + 1)) && g.Module?.Role is ModuleRole.Startup or ModuleRole.EachBank)
                reset = true;
            else if (range.Overlaps(new AddressRange(ResetVector, ResetVector + 1)))
                throw new CompileError(g.Pos,
                    $"'{g.Name}' at {range} covers the reset vector (${ResetVector:X4}), which belongs to the startup code: reset sets up the machine and then calls main.", "Remove the data, and start the program in main", "E0113");
            if (Board.BankTail > 0 && new AddressRange(TailAddress, NmiVector - 1) is var stubRange && range.Overlaps(stubRange))
                throw new CompileError(g.Pos,
                    $"'{g.Name}' at {range} covers the reset stub ({stubRange}), which the board '{Board.Name}' needs at the end of every bank.", "Move the data below it", "E0114");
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
            if (!(name switch { "nmi" => nmi, "irq" => irq, _ => reset }))
                throw new CompileError(new SourcePos(1, 1, (name == "reset" ? Program.Reset ?? Program.EachBank.FirstOrDefault() : null)?.Pos.File ?? Program.Main.Pos.File),
                    $"The board '{Board.Name}' requires the {(name == "reset" ? name : name.ToUpperInvariant())} vector (${vector:X4}), and no data sets it.", $"Write data {name}_vector: u16 @ ${vector:X4} = addr({name}), with your function", "E0925");
        return (nmi, irq);
    }

    /// <summary>
    /// The iNES 1.0 file (spec 12.2), from the platform's writer: the header (mapper, PRG ROM and CHR ROM in the format's units,
    /// mirroring), PRG ROM, then CHR ROM. This lays out PRG ROM and CHR ROM, in banks of the board's size. NROM is 16 KB (the fixed area, mirrored below it) when nothing lies
    /// below it, else 32 KB. Bytes no code or data covers are $FF. CHR ROM holds the data of the chr
    /// area at its PPU addresses, zeros elsewhere.
    /// </summary>
    public override byte[] File(AssembledCode code, RamPlan plan, int first, byte[] image, IReadOnlyList<Module> banks)
    {
        var rom = code.Segments.Where(s => s.Address >= RomFirst).ToList();
        byte[] prg;
        int bankSize = Board.BankSize;
        if (Board.BankWindows.Count > 0)
        {
            // Each window's banks by number, at the number times the window's size, then the fixed bank; as many as the highest number needs,
            // as many as the writer holds (iNES: a power of two).
            var units = banks.GroupBy(m => m.Unit!).ToDictionary(g => g.Key, g => (Window: WindowOf(g.First()), Bank: g.First().Bank!.Value));
            bankCount = Format.BankCount(Board.BanksNeeded(units.Values));
            prg = new byte[bankCount * bankSize];
            Array.Fill(prg, (byte)0xFF);
            prgFirst = Fixed.First;
            foreach (var (address, bytes) in rom) bytes.CopyTo(prg, prg.Length - Fixed.Size + address - Fixed.First);
            foreach (var (unit, (window, n)) in units)
                if (code.Overlays.TryGetValue(unit, out var bankSegments))
                    foreach (var (address, bytes) in bankSegments) bytes.CopyTo(prg, n * window.Area.Size + address - window.Area.First);
            if (Board.BankTail > 0)
                for (int n = 0; n < bankCount - 1; n++) WriteStub(prg, n * bankSize);
        }
        else
        {
            // Units of the fixed area's size from the lowest byte used to the end, as many as the writer holds (NROM: 16 or 32 KB).
            int lowest = rom.Count > 0 ? Math.Min(rom.Min(s => s.Address), Fixed.First) : Fixed.First;
            prg = new byte[Format.BankCount((Fixed.Last + bankSize - lowest) / bankSize) * bankSize];
            prgFirst = Fixed.Last + 1 - prg.Length;
            Array.Fill(prg, (byte)0xFF);
            foreach (var (address, bytes) in rom) bytes.CopyTo(prg, address - prgFirst);
        }
        prgSize = prg.Length;
        var chr = ChrRom ? new byte[PatternTables] : [];
        foreach (var g in plan.ChrGlobals) GrousyCompiler.ByteLayout(g, g.InitialBytes ?? new byte[g.Type.Size]).CopyTo(chr, g.Address);
        return Format.Write(new FileImage(prgFirst, prg, [], null)
        {
            Settings = cartridge.Settings,
            Parts = new Dictionary<string, byte[]> { ["chr"] = chr },
        });
    }

    /// <summary>The bank window of the area <paramref name="module"/> is placed in.</summary>
    private BoardWindow WindowOf(Module module) => Board.WindowOf(Program.Layout.Banks[module.OverlayArea!]);

    /// <summary>
    /// The end of the bank at <paramref name="bank"/> in PRG ROM: the fixed bank's end, the per-bank file (the reset stub) and the
    /// vectors, reset as the per-bank file's <c>data</c> sets it, and NMI and IRQ to the default handler, since the program's
    /// handlers are not at $C000 with this bank.
    /// </summary>
    private void WriteStub(byte[] prg, int bank)
    {
        int to = bank + Board.BankSize - Board.BankTail;
        prg.AsSpan(prg.Length - Board.BankTail).CopyTo(prg.AsSpan(to));
        foreach (var (vector, target) in new[] { (NmiVector, Default ?? Start), (IrqVector, Default ?? Start) })
        {
            prg[to + vector - TailAddress] = (byte)target.Address;
            prg[to + vector - TailAddress + 1] = (byte)(target.Address >> 8);
        }
    }

    /// <summary>
    /// A label's place (<see cref="LabelPlace"/>, which Mesen's labels name): <c>ram</c>, the console's RAM, at its address;
    /// <c>work</c>, the board's RAM, at its offset into that; <c>prg</c>, ROM, at its offset into PRG ROM and in its bank; registers have none. With banks, the fixed bank is the last, and a label of a module in a
    /// bank is in that module's bank. Tile data (in a chr area) has a PPU address, which is its offset into CHR ROM.
    /// </summary>
    public override Func<string, int, LabelPlace?>? LabelPlaces(IReadOnlyList<Module> banks)
    {
        var moduleBanks = banks.ToDictionary(m => m.Name, m => (Window: WindowOf(m), Bank: m.Bank!.Value));
        var chr = Program.Globals.Where(g => g.InChr).Select(g => g.Name).ToHashSet();
        return (name, address) =>
        {
            if (chr.Contains(name)) return new LabelPlace("chr", address);
            if (address < RamMirrorsEnd) return new LabelPlace("ram", address & Platform.RamEnd);
            if (Board.WorkRam is { } work && address >= work.First && address <= work.Last) return new LabelPlace("work", address - work.First);
            if (address < RomFirst) return null;
            if (bankCount == 0) return address >= prgFirst ? Prg(address - prgFirst) : null;
            if (address >= Fixed.First) return Prg(prgSize - Fixed.Size + address - Fixed.First);
            int dot = name.IndexOf('.');
            return dot > 0 && moduleBanks.TryGetValue(name[..dot], out var at) ? Prg(at.Bank * at.Window.Area.Size + address - at.Window.Area.First) : null;
        };

        // The bank is the one of the fixed area's size the offset is in, as FCEUX numbers its label files (NROM-256's second half is bank 1).
        LabelPlace Prg(int offset) => new("prg", offset) { Bank = offset / Fixed.Size };
    }

    public override IEnumerable<string> ReportLines(RamPlan plan)
    {
        yield return $"Cartridge: {Board.Name} (mapper {cartridge.Settings.GetValueOrDefault("mapper")}), {(VerticalMirroring ? "vertical" : "horizontal")} mirroring, " +
            (Board.BankWindows.Count == 0 ? $"{prgSize / 1024} KB of PRG ROM at ${prgFirst:X4}-${Fixed.Last:X4}, "
                : $"{prgSize / 1024} KB of PRG ROM in {BankCounts()}, the last {(Board.FixedBanks(Board.BankSize) == 1 ? "" : $"{Fixed.Size / 1024} KB ")}fixed at {Fixed}, ") +
            (ChrRom ? $"{PatternTables / 1024} KB of CHR ROM" : "CHR RAM") +
            (Board.WorkRam is { } work ? $", {work.Size / 1024} KB of PRG RAM at {work}" : "") +
            (plan.CopiedSize > 0 ? $"; the startup code copies {GrousyCompiler.Plural(plan.CopiedSize, "byte", "bytes")} of initial values to RAM" : "");
    }

    /// <summary>The image's banks as the report counts them: "4 banks of 16 KB", for each size of window.</summary>
    private string BankCounts() => string.Join(" or ", Board.BankWindows.Select(w => w.Area.Size).Distinct()
        .Select(size => $"{GrousyCompiler.Plural(prgSize / size, "bank", "banks")} of {size / 1024} KB"));
}
