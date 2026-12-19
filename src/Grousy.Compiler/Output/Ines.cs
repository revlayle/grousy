using Grousy.Compiler.Backend;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Plugins;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler;

/// <summary>
/// A NES cartridge (spec 12.2): code and data in the board's ROM, variables in RAM, initial values
/// copied from ROM. The startup code behind the reset vector, the interrupt vectors, and the iNES file.
/// The ROM's places come from the cartridge's <see cref="Board"/>.
/// </summary>
internal sealed class InesBuild(OutputBuild.Inputs inputs) : OutputBuild(inputs)
{
    private const int PpuCtrl = 0x2000, PpuMask = 0x2001, PpuStatus = 0x2002, DmcFreq = 0x4010, ApuFrame = 0x4017;
    /// <summary>The RAM's mirrors end here: the PPU's registers follow.</summary>
    private const int RamMirrorsEnd = 0x2000;
    private const int NmiVector = 0xFFFA, ResetVector = 0xFFFC, IrqVector = 0xFFFE;
    /// <summary>iNES's units: PRG ROM in 16 KB, CHR ROM in 8 KB.</summary>
    internal const int PrgBank = 0x4000, ChrBank = 0x2000;

    private readonly Cartridge cartridge = inputs.Program.Layout.Cartridge!;
    /// <summary>MMC1's registers: any address from each one to the next.</summary>
    private const int Mmc1Control = 0x8000, Mmc1Chr = 0xA000, Mmc1Prg = 0xE000;
    /// <summary>MMC1's control register: the last bank fixed at $C000 (PRG mode 3) and 8 KB CHR, with the mirroring in bits 0-1.</summary>
    private const int Mmc1Setup = 0x0C, Mmc1Vertical = 2, Mmc1Horizontal = 3;

    private readonly Label rti = new("rti"), bankZero = new("bank_zero"), stub = new("reset_stub");
    private (bool Nmi, bool Irq) vectors;
    private int prgSize, prgFirst, bankCount;

    private Board Board => cartridge.Board;
    /// <summary>
    /// The board's registers are set one bit at a time (MMC1): its state at power-on is not known, so every bank ends with a
    /// reset stub (<see cref="Board.BankTail"/>), and the startup code sets the mirroring. Interim, until the board's startup and
    /// per-bank files (P1 item 12 (b)): a board whose every bank ends with bytes the compiler fills is MMC1.
    /// </summary>
    private bool SerialRegisters => Board.BankTail > 0;
    /// <summary>The build's mirroring, from its options' writer settings (iNES: 1 vertical, 0 horizontal). Interim, until the board's startup file (P1 item 12 (b)).</summary>
    private bool VerticalMirroring => cartridge.Settings.GetValueOrDefault("mirroring") == 1;
    /// <summary>The board has CHR ROM: it takes a <c>chr</c> area.</summary>
    private bool ChrRom => Board.Rules.ForbiddenKind("chr") is null;
    /// <summary>The fixed ROM, last in the image: the board's first code area ($C000-$FFFF).</summary>
    private AddressRange Fixed => Board.CodeAreas[0];
    /// <summary>The ROM's first address: the lowest of the board's code areas and bank window ($8000).</summary>
    private int RomFirst => Board.CodeAreas.Append(Board.BankArea ?? Fixed).Min(a => a.First);

    /// <summary>Where the reset stub is in the fixed bank, on a board that needs one (<see cref="SerialRegisters"/>).</summary>
    private int StubAddress => Fixed.Last + 1 - Board.BankTail;

    public override int Entry => SerialRegisters ? stub.Address : base.Entry;
    public override byte Padding => 0xFF;
    public override bool RamCleared => true;
    public override bool SetsIrqVector => vectors.Irq;

    public override void Planned(RamPlan plan) => vectors = CheckVectors(plan);

    public override IEnumerable<AsmItem> BeforeStartup() => [new Instr(Sei)];

    /// <summary>
    /// The first part of the startup code (after <c>sei</c> and <c>cld</c>): APU frame IRQ off, the stack,
    /// PPU NMI and rendering off, DMC IRQ off; then two waits for vblank, since the PPU ignores writes for
    /// about two frames after power-on, with all of RAM cleared between them. On a board with banks, bank 0
    /// is selected first (the bank at power-on is undefined), by writing X (0) over a 0 in the fixed bank;
    /// MMC1 is set up there (<see cref="SetUpMmc1"/>). The board's RAM is cleared with the machine's.
    /// </summary>
    public override IEnumerable<AsmItem> Prelude()
    {
        Label wait1 = new("vblank1"), clear = new("clear_ram"), wait2 = new("vblank2");
        var items = new List<AsmItem>
        {
            new Comment("APU frame IRQ off, the stack, NMI and rendering off, DMC IRQ off"),
            new Instr(Ldx, Immediate, new Imm(0x40)),
            new Instr(Stx, Absolute, new AddrOperand(ApuFrame)),
            new Instr(Ldx, Immediate, new Imm(0xFF)),
            new Instr(Txs),
            new Instr(Inx),
            new Instr(Stx, Absolute, new AddrOperand(PpuCtrl)),
            new Instr(Stx, Absolute, new AddrOperand(PpuMask)),
            new Instr(Stx, Absolute, new AddrOperand(DmcFreq)),
        };
        if (SerialRegisters) items.AddRange(SetUpMmc1());
        else if (Board.BankArea is not null)
        {
            items.Add(new Comment("bank 0"));
            items.Add(new Instr(Stx, Absolute, new LabelOperand(bankZero)));
        }
        items.AddRange(
        [
            new Comment("wait for two vblanks, clearing RAM between them"),
            new Instr(Bit, Absolute, new AddrOperand(PpuStatus)),
            new LabelDef(wait1),
            new Instr(Bit, Absolute, new AddrOperand(PpuStatus)),
            new Instr(Bpl, Relative, new LabelOperand(wait1)),
            new Instr(Txa),
            new LabelDef(clear),
            new Instr(Sta, ZeroPageX, new AddrOperand(0)),
        ]);
        for (int page = 1; page <= Platform.RamEnd >> 8; page++) items.Add(new Instr(Sta, AbsoluteX, new AddrOperand(page * 0x100)));
        items.AddRange(
        [
            new Instr(Inx),
            new Instr(Bne, Relative, new LabelOperand(clear)),
        ]);
        if (Board.WorkRam is { } work) items.AddRange(ClearWorkRam(work));
        items.AddRange(
        [
            new LabelDef(wait2),
            new Instr(Bit, Absolute, new AddrOperand(PpuStatus)),
            new Instr(Bpl, Relative, new LabelOperand(wait2)),
        ]);
        return items;
    }

    /// <summary>
    /// MMC1's one setup (spec 12.2), after the reset stub has reset its shift register: each register takes five
    /// writes, a bit at a time from bit 0. Bit 4 of the CHR register (on SNROM) and of the PRG register turns
    /// the RAM off, so both are 0: the RAM on, with bank 0.
    /// </summary>
    private IEnumerable<AsmItem> SetUpMmc1()
    {
        int control = Mmc1Setup | (VerticalMirroring ? Mmc1Vertical : Mmc1Horizontal);
        foreach (var (register, value, name, what) in new[]
        {
            (Mmc1Control, control, "control", $"MMC1: the last bank fixed, 8 KB CHR, {(VerticalMirroring ? "vertical" : "horizontal")} mirroring"),
            (Mmc1Chr, 0, "chr", "MMC1: CHR bank 0, the RAM on"),
            (Mmc1Prg, 0, "prg", "MMC1: bank 0, the RAM on"),
        })
        {
            var bit = new Label($"mmc1_{name}");
            yield return new Comment(what);
            yield return new Instr(Lda, Immediate, new Imm(value));
            yield return new Instr(Ldy, Immediate, new Imm(5));
            yield return new LabelDef(bit);
            yield return new Instr(Sta, Absolute, new AddrOperand(register));
            yield return new Instr(Lsr, Accumulator);
            yield return new Instr(Dey);
            yield return new Instr(Bne, Relative, new LabelOperand(bit));
        }
    }

    /// <summary>
    /// Clears the board's RAM, which ends at $7FFF, through a pointer at $00, a page at a time. It follows the
    /// clearing of the machine's RAM, so A is 0 and the pointer's low byte too, and it leaves both 0.
    /// </summary>
    private static IEnumerable<AsmItem> ClearWorkRam(AddressRange ram)
    {
        var clear = new Label("clear_work_ram");
        return
        [
            new Instr(Tay),
            new Instr(Ldx, Immediate, new Imm(ram.First >> 8)),
            new Instr(Stx, ZeroPage, new AddrOperand(1)),
            new LabelDef(clear),
            new Instr(Sta, IndirectIndexed, new AddrOperand(0)),
            new Instr(Iny),
            new Instr(Bne, Relative, new LabelOperand(clear)),
            new Instr(Inx),
            new Instr(Stx, ZeroPage, new AddrOperand(1)),
            new Instr(Bpl, Relative, new LabelOperand(clear)),      // until X is $80
            new Instr(Sta, ZeroPage, new AddrOperand(1)),
        ];
    }

    /// <summary>
    /// The rti that a vector the program does not set points to, and on a board with banks the 0 that selects
    /// bank 0. With a reset stub, the rti is the stub's, and the startup code needs no 0.
    /// </summary>
    public override IEnumerable<AsmItem> AfterHalt()
    {
        if (SerialRegisters) yield break;
        yield return new Comment("an interrupt vector the program does not set");
        yield return new LabelDef(rti);
        yield return new Instr(Rti);
        if (Board.BankArea is null) yield break;
        // The latch also sees this byte (bus conflicts): writing 0 over a 0 selects bank 0.
        yield return new LabelDef(bankZero);
        yield return new DataBytes([0]);
    }

    /// <summary>
    /// The vectors the compiler sets: reset to the startup code, and NMI and IRQ, unless the program sets them, to an rti.
    /// With a reset stub, reset goes there first. MMC1 may start with any bank at $C000, so the stub is at the same
    /// place in every bank (<see cref="File"/>): it resets the shift register by writing a value with bit 7 set,
    /// which also fixes the last bank at $C000, and jumps to the startup code there.
    /// </summary>
    public override IEnumerable<AsmItem> AfterCode()
    {
        if (SerialRegisters)
        {
            yield return new SectionStart("reset stub", StubAddress);
            yield return new LabelDef(stub);
            yield return new Instr(Sei);
            yield return new Instr(Ldx, Immediate, new Imm(0xFF));
            yield return new Instr(Stx, Absolute, new AddrOperand(Mmc1Control));
            yield return new Instr(Jmp, Absolute, new LabelOperand(Start));
            yield return new LabelDef(rti);
            yield return new Instr(Rti);
        }
        var reset = SerialRegisters ? stub : Start;
        foreach (var (vector, name, target, own) in new[] { (NmiVector, "nmi vector", rti, vectors.Nmi), (ResetVector, "reset vector", reset, false), (IrqVector, "irq vector", rti, vectors.Irq) })
        {
            if (own) continue;
            yield return new SectionStart(name, vector);
            yield return new AddressByte(target, null, 0, false, target.Name);
            yield return new AddressByte(target, null, 0, true, target.Name);
        }
    }

    /// <summary>
    /// NROM fills $C000-$FFFF first, so a small program is NROM-128; one that does not fit there is laid out
    /// again in one area, $8000-$FFFF, so that a function or table may be larger than 16 KB (review M27, finding 4).
    /// </summary>
    public override IReadOnlyList<AddressRange>? Rejoined(IReadOnlyList<AddressRange> areas)
    {
        if (Board.BankArea is not null) return null;
        var joined = new List<AddressRange>();
        foreach (var a in areas.OrderBy(a => a.First))
            if (joined.Count > 0 && joined[^1].Last + 1 == a.First) joined[^1] = joined[^1] with { Last = a.Last };
            else joined.Add(a);
        return joined.Count < areas.Count ? joined : null;
    }

    /// <summary>
    /// The interrupt vectors a program sets with <c>data</c> (spec 12.2): reset is the compiler's, and NMI
    /// and IRQ must be the address of an <c>interrupt fn</c> or an <c>asm fn</c>, which return with rti.
    /// Returns which of NMI and IRQ the program sets. Data outside ROM is an error: the cartridge cannot
    /// put bytes in RAM.
    /// </summary>
    private (bool Nmi, bool Irq) CheckVectors(RamPlan plan)
    {
        bool nmi = false, irq = false;
        var rom = new AddressRange(RomFirst, 0xFFFF);
        foreach (var g in plan.FixedImageGlobals)
        {
            var range = new AddressRange(g.Address, g.Address + g.Type.Size - 1);
            if (range.First < rom.First)
                throw new CompileError(g.Pos,
                    $"'{g.Name}' at {range} is outside the cartridge's ROM ({rom}), and the image cannot put bytes in RAM.", "Make it a 'var' with an initial value and no fixed address, which the startup code copies to RAM, or place it in ROM", "E0112");
            if (range.Overlaps(new AddressRange(ResetVector, ResetVector + 1)))
                throw new CompileError(g.Pos,
                    $"'{g.Name}' at {range} covers the reset vector (${ResetVector:X4}), which belongs to the startup code: reset sets up the machine and then calls main.", "Remove the data, and start the program in main", "E0113");
            if (SerialRegisters && new AddressRange(StubAddress, NmiVector - 1) is var stubRange && range.Overlaps(stubRange))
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
        return (nmi, irq);
    }

    /// <summary>
    /// The iNES 1.0 file (spec 12.2), from the platform's writer: the header (mapper, PRG ROM in 16 KB units, CHR ROM in 8 KB units,
    /// mirroring), PRG ROM, then CHR ROM. This lays out PRG ROM and CHR ROM. NROM is 16 KB (the fixed area, mirrored below it) when nothing lies
    /// below it, else 32 KB. Bytes no code or data covers are $FF. CHR ROM holds the data of the chr
    /// area at its PPU addresses, zeros elsewhere.
    /// </summary>
    public override byte[] File(AssembledCode code, RamPlan plan, int first, byte[] image, IReadOnlyList<Module> banks)
    {
        var rom = code.Segments.Where(s => s.Address >= RomFirst).ToList();
        byte[] prg;
        if (Board.BankArea is { } window)
        {
            // The banks by number, then the fixed bank; as many as the highest number needs, a power of two (spec 12.2).
            var units = banks.GroupBy(m => m.Unit!).ToDictionary(g => g.Key, g => g.First().Bank!.Value);
            bankCount = 1;
            while (bankCount < (units.Count == 0 ? 1 : units.Values.Max() + 2)) bankCount *= 2;
            prg = new byte[bankCount * PrgBank];
            Array.Fill(prg, (byte)0xFF);
            prgFirst = Fixed.First;
            foreach (var (address, bytes) in rom) bytes.CopyTo(prg, (bankCount - 1) * PrgBank + address - Fixed.First);
            foreach (var (unit, n) in units)
                if (code.Overlays.TryGetValue(unit, out var bankSegments))
                    foreach (var (address, bytes) in bankSegments) bytes.CopyTo(prg, n * PrgBank + address - window.First);
            if (SerialRegisters)
                for (int n = 0; n < bankCount - 1; n++) WriteStub(prg, n * PrgBank);
        }
        else
        {
            prgFirst = rom.Count > 0 && rom.Min(s => s.Address) < Fixed.First ? RomFirst : Fixed.First;
            prg = new byte[Fixed.Last + 1 - prgFirst];
            Array.Fill(prg, (byte)0xFF);
            foreach (var (address, bytes) in rom) bytes.CopyTo(prg, address - prgFirst);
        }
        prgSize = prg.Length;
        var chr = ChrRom ? new byte[ChrBank] : [];
        foreach (var g in plan.ChrGlobals) GrousyCompiler.ByteLayout(g, g.InitialBytes ?? new byte[g.Type.Size]).CopyTo(chr, g.Address);
        return Format.Write(new FileImage(prgFirst, prg, [], null)
        {
            Settings = cartridge.Settings,
            Parts = new Dictionary<string, byte[]> { ["chr"] = chr },
        });
    }

    /// <summary>
    /// The end of the bank at <paramref name="bank"/> in PRG ROM: the fixed bank's reset stub, and the vectors
    /// that go with it, NMI and IRQ to the stub's rti, since the program's handlers are not at $C000 with this bank.
    /// </summary>
    private void WriteStub(byte[] prg, int bank)
    {
        int size = NmiVector - StubAddress, to = bank + PrgBank - Board.BankTail;
        prg.AsSpan(prg.Length - Board.BankTail, size).CopyTo(prg.AsSpan(to));
        foreach (var (vector, target) in new[] { (NmiVector, rti), (ResetVector, stub), (IrqVector, rti) })
        {
            prg[to + vector - StubAddress] = (byte)target.Address;
            prg[to + vector - StubAddress + 1] = (byte)(target.Address >> 8);
        }
    }

    /// <summary>
    /// A label's place (<see cref="LabelPlace"/>, which Mesen's labels name): <c>ram</c>, the console's RAM, at its address;
    /// <c>work</c>, the board's RAM, at its offset into that; <c>prg</c>, ROM, at its offset into PRG ROM and in its 16 KB bank; registers have none. With banks, the fixed bank is the last, and a label of a module in a
    /// bank is in that module's bank. Tile data (in a chr area) has a PPU address, which is its offset into CHR ROM.
    /// </summary>
    public override Func<string, int, LabelPlace?>? LabelPlaces(IReadOnlyList<Module> banks)
    {
        var moduleBanks = banks.ToDictionary(m => m.Name, m => m.Bank!.Value);
        var chr = Program.Globals.Where(g => g.InChr).Select(g => g.Name).ToHashSet();
        var window = Board.BankArea;
        return (name, address) =>
        {
            if (chr.Contains(name)) return new LabelPlace("chr", address);
            if (address < RamMirrorsEnd) return new LabelPlace("ram", address & Platform.RamEnd);
            if (Board.WorkRam is { } work && address >= work.First && address <= work.Last) return new LabelPlace("work", address - work.First);
            if (address < RomFirst) return null;
            if (bankCount == 0) return address >= prgFirst ? Prg(address - prgFirst) : null;
            if (address >= Fixed.First) return Prg((bankCount - 1) * PrgBank + address - Fixed.First);
            int dot = name.IndexOf('.');
            return dot > 0 && moduleBanks.TryGetValue(name[..dot], out int bank) ? Prg(bank * PrgBank + address - window!.Value.First) : null;
        };

        // The bank is the 16 KB bank of PRG ROM the offset is in, as FCEUX numbers its label files (NROM-256's second half is bank 1).
        static LabelPlace Prg(int offset) => new("prg", offset) { Bank = offset / PrgBank };
    }

    public override IEnumerable<string> ReportLines(RamPlan plan)
    {
        yield return $"Cartridge: {Board.Name} (mapper {cartridge.Settings.GetValueOrDefault("mapper")}), {(VerticalMirroring ? "vertical" : "horizontal")} mirroring, " +
            (Board.BankArea is null ? $"{prgSize / 1024} KB of PRG ROM at ${prgFirst:X4}-${Fixed.Last:X4}, "
                : $"{prgSize / 1024} KB of PRG ROM in {GrousyCompiler.Plural(bankCount, "bank", "banks")} of {PrgBank / 1024} KB, the last fixed at {Fixed}, ") +
            (ChrRom ? $"{ChrBank / 1024} KB of CHR ROM" : "CHR RAM") +
            (Board.WorkRam is { } work ? $", {work.Size / 1024} KB of PRG RAM at {work}" : "") +
            (plan.CopiedSize > 0 ? $"; the startup code copies {GrousyCompiler.Plural(plan.CopiedSize, "byte", "bytes")} of initial values to RAM" : "");
    }
}
