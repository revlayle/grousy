using System.Text;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using Encoder = Grousy.Cpu.Encoder;

namespace Grousy.Compiler.Backend;

/// <summary>One assembly (<see cref="Assembly"/>): layout, the variables' place, and encoding with the listing.</summary>
internal static partial class Assembler
{
    /// <summary>
    /// One call of <see cref="Assemble"/>. The fields are what its steps share: the slots and sections, and
    /// where the last layout pass put the program areas and the variables (review code-quality-backend 12).
    /// </summary>
    private sealed class Assembly
    {
        private readonly List<Slot> slots;
        private readonly IReadOnlyList<AddressRange> areas;
        private readonly InstructionSet cpu;
        private readonly IReadOnlyDictionary<string, AddressRange>? overlayAreas;
        private readonly IReadOnlyDictionary<string, SourcePos>? overlayImports;
        /// <summary>Memory in the areas where no variables go.</summary>
        private readonly IReadOnlyList<AddressRange> keptFree;

        /// <summary>The slots from one <see cref="SectionStart"/> to the next; the first <see cref="Reserve"/> ends the last one.</summary>
        private readonly List<Section> sections = [];

        // Set by each layout pass.
        private List<PlacedArea> placedAreas = [];
        private List<PlacedVariables> variables = [];

        public Assembly(IReadOnlyList<AsmItem> items, IReadOnlyList<AddressRange> areas, InstructionSet cpu,
            IReadOnlyDictionary<string, AddressRange>? overlayAreas, IReadOnlyDictionary<string, SourcePos>? overlayImports, IReadOnlyList<AddressRange> keptFree)
        {
            (this.areas, this.cpu, this.overlayAreas, this.overlayImports, this.keptFree) = (areas, cpu, overlayAreas, overlayImports, keptFree);
            slots = items.Select(i => new Slot(i)).ToList();
            foreach (var s in slots)
                if (s.Item is Instr instr)
                    s.Mode = ChooseMode(instr, cpu);

            int start = 0;
            var info = new SectionStart("code");
            for (int i = 0; i <= slots.Count; i++)
            {
                bool boundary = i == slots.Count || slots[i].Item is SectionStart or Reserve;
                if (!boundary) continue;
                if (i > start) sections.Add(new Section(start, i, info));
                if (i == slots.Count || slots[i].Item is Reserve) break;
                info = (SectionStart)slots[i].Item;
                start = i;
            }
        }

        public AssembledCode Run(Action? beforeEncode)
        {
            // Layout: place the sections, then grow branches that do not reach until nothing changes, then leave out each
            // jmp to the function right after it. Branches only ever grow, and a jmp is left out at most once, so this
            // always finishes.
            do LayOut(); while (GrowBranches() || LeaveOutJumps());

            var placed = sections.Select(s => new PlacedSection(s.Info.Name, slots[s.Start].Address, SizeOf(s), s.Info.FixedAddress is not null, s.Info.Overlay, s.Info.Module)).ToList();
            CheckFixedOverlaps(placed);
            beforeEncode?.Invoke();
            return Encode(placed);
        }

        /// <summary>Gives the slots of <paramref name="section"/> their addresses from <paramref name="pc"/>; returns the address after it.</summary>
        private int Lay(Section section, int pc)
        {
            for (int i = section.Start; i < section.End; i++)
            {
                var s = slots[i];
                s.Address = pc;
                s.Size = s.Item switch
                {
                    Instr => s.LeftOut ? 0 : s.LongBranch ? ((Instr)s.Item).Always ? 3 : 5 : InstructionSet.OperandSize(s.Mode) + 1,
                    DataBytes d => d.Bytes.Length,
                    InlineBytes b => b.Operands.Count * b.Size,
                    LabelTable t => t.Labels.Count,
                    AddressByte => 1,
                    Padding p => p.SizeAt(pc),
                    _ => 0,
                };
                if (s.Item is LabelDef l) l.Label.Address = pc;
                pc += s.Size;
            }
            return pc;
        }

        private int SizeOf(Section section) => slots[section.End - 1].Address + slots[section.End - 1].Size - slots[section.Start].Address;

        /// <summary>One layout pass: fixed sections, the first section, the program areas, the overlays, then the variables.</summary>
        private void LayOut()
        {
            var fixedRanges = LayFixedSections();
            LayFirstSection();
            var free = MemoryLayout.Subtract(areas, fixedRanges);
            if (free.Count == 0)
                throw new CompileError(new SourcePos(1, 1), $"No program area is left: the data placed with '@' fills {MemoryLayout.List(areas)}.", "Move some of the data, or make an area larger", "E0008");
            var used = free.Select(a => a.First).ToArray();
            var names = free.Select(_ => new List<string>()).ToArray();
            LayInAreas(free, used, names);
            foreach (var module in sections.Where(s => s.Info.Overlay is not null).GroupBy(s => s.Info.Overlay!))
                LayOverlay(module);
            PlaceVariables(free, used, names);
        }

        /// <summary>Sections at a fixed address; returns the ranges the resident ones take from the program areas.</summary>
        private List<AddressRange> LayFixedSections()
        {
            var fixedRanges = new List<AddressRange>();
            foreach (var section in sections.Where(s => s.Info.FixedAddress is not null))
            {
                int at = section.Info.FixedAddress!.Value;
                int end = Lay(section, at);
                if (end > at && section.Info.Overlay is null) fixedRanges.Add(new AddressRange(at, end - 1));
            }
            return fixedRanges;
        }

        /// <summary>
        /// The first section (the BASIC line and startup code, or a binary's jump table) must be at the
        /// start of the first area: data placed there with '@' would push it away.
        /// </summary>
        private void LayFirstSection()
        {
            var firstSection = sections.FirstOrDefault(s => s.Info.FixedAddress is null && s.Info.Overlay is null);
            if (firstSection is null || areas.Count == 0) return;
            int firstEnd = Lay(firstSection, areas[0].First);
            if (firstEnd <= areas[0].First) return;
            var head = new AddressRange(areas[0].First, firstEnd - 1);
            string what = firstSection.Info.Title ?? firstSection.Info.Name;
            if (firstEnd > areas[0].Last + 1)
                throw new CompileError(new SourcePos(1, 1),
                    $"The {what} ({firstEnd - areas[0].First} bytes) must be at the start of the first program area, but it does not fit in {areas[0]}.", "Make the first area larger", "E0009");
            foreach (var section in sections.Where(s => s.Info.FixedAddress is not null && s.Info.Overlay is null))
            {
                int at = section.Info.FixedAddress!.Value;
                int end = Lay(section, at);
                if (end > at && head.Overlaps(new AddressRange(at, end - 1)))
                    throw new CompileError(new SourcePos(1, 1),
                        $"'{section.Info.Name}' at {new AddressRange(at, end - 1)} overlaps the {what} at {head}, which must be at the start of the first program area.",
                        section.Info.Kind == SectionKind.ExportTable ? $"Give the export table an address after ${head.Last:X4}" : "Move the data, or start the program area lower", "E0712");
            }
        }

        /// <summary>The resident sections without an address, first fit in the program areas; a section never crosses from one area into the next.</summary>
        private void LayInAreas(List<AddressRange> free, int[] used, List<string>[] names)
        {
            int cur = 0, pc = free[0].First;
            var placed = sections.Where(s => s.Info.FixedAddress is null && s.Info.Overlay is null).ToList();
            foreach (var section in placed)
            {
                int end = Lay(section, pc);
                while (end > free[cur].Last + 1)
                {
                    if (++cur >= free.Count)
                    {
                        int size = end - pc, rest = placed.SkipWhile(s => s != section).Sum(s => Lay(s, pc) - pc);
                        throw NoRoom(section.Info.Name, size, free, used, names, rest <= free.Select((a, i) => a.Last + 1 - used[i]).Sum() ? size : null);
                    }
                    pc = free[cur].First;
                    end = Lay(section, pc);
                }
                pc = used[cur] = end;
                names[cur].Add(section.Info.Name);
            }
        }

        /// <summary>An overlay module or a bank: from the start of its area, so overlays in one area overlap.</summary>
        private void LayOverlay(IGrouping<string, Section> module)
        {
            var area = overlayAreas![module.Key];
            // Fixed data (spec 8.5) goes at its address; the rest goes around it, first fit, as in a program area.
            var fixedHere = new List<AddressRange>();
            foreach (var section in module.Where(s => s.Info.FixedAddress is not null))
            {
                int at0 = section.Info.FixedAddress!.Value;
                int end0 = Lay(section, at0);
                if (end0 > at0) fixedHere.Add(new AddressRange(at0, end0 - 1));
            }
            var room = MemoryLayout.Subtract([area], fixedHere);
            int size = 0, slot = 0;
            int pos = room.Count > 0 ? room[0].First : area.First;
            bool fits = true;
            foreach (var section in module.Where(s => s.Info.FixedAddress is null))
            {
                int end = Lay(section, pos);
                while (room.Count > 0 && end > room[slot].Last + 1 && slot + 1 < room.Count)
                {
                    pos = room[++slot].First;
                    end = Lay(section, pos);
                }
                if (room.Count == 0 || end > room[slot].Last + 1) fits = false;
                size += end - slots[section.Start].Address;
                pos = end;
            }
            if (fits) return;
            // A bank ("levels[1]") holds the modules placed in it, and so may an overlay.
            var sizes = module.GroupBy(s => s.Info.Module ?? s.Info.Name).Select(g => $"{g.Key} ({g.Sum(s => SizeOf(s))} bytes)").ToList();
            if (CodePlace.Bank(module.Key) is (string bankArea, int bankNumber))
                throw new CompileError(overlayImports?.GetValueOrDefault(module.Key) ?? new SourcePos(1, 1),
                    $"Bank {bankNumber} of '{bankArea}' needs {size} bytes, but a bank has {area.Size}: {string.Join(", ", sizes)}.", "Move a module to another bank, or make one smaller", "E0010");
            throw new CompileError(overlayImports?.GetValueOrDefault(module.Key) ?? new SourcePos(1, 1),
                $"The overlay '{module.Key}' needs {size} bytes" + (fixedHere.Count > 0 ? $" of code, data and variables, plus {fixedHere.Sum(r => r.Size)} bytes of fixed data," : "") +
                $" but its area {area} has {area.Size}" + (sizes.Count > 1 ? $": {string.Join(", ", sizes)}." : "."),
                sizes.Count > 1 ? "Make the area larger, or leave one of the modules out of it" : "Make the area larger, or split the module", "E0713");
        }

        /// <summary>
        /// The variables' blocks (<see cref="Reserve"/>): after the code, or in the RAM a block names, at the place in a
        /// page asked for, else first fit. Sets <see cref="placedAreas"/> and the variables' places.
        /// </summary>
        private void PlaceVariables(List<AddressRange> free, int[] used, List<string>[] names)
        {
            variables = [];
            placedAreas = free.Select((a, i) => new PlacedArea(a, used[i], names[i])).ToList();
            foreach (var slot in slots.Where(s => s.Item is Reserve))
            {
                var block = (Reserve)slot.Item;
                int first = block.Ram.Count > 0 ? placedAreas.Count : 0;
                placedAreas.AddRange(block.Ram.Select(a => new PlacedArea(a, a.First, [])));
                int area = placedAreas.FindIndex(first, a => Start(a) is not null);
                if (area < 0 && first > 0 && block.Size > block.Ram.Max(a => a.Size)) throw NoRam(block);
                if (area < 0 && block.Modulus > 1) throw new NoPageStart();
                if (area < 0) throw first > 0 ? NoRam(block) : NoRoom(null, block.Size, free, used, names);
                var (range, after, inArea) = placedAreas[area];
                int at = Start(placedAreas[area])!.Value;
                placedAreas[area] = new PlacedArea(range, at + block.Size, block.Size > 0 ? [.. inArea, "variables"] : inArea);
                block.Label.Address = at;
                slot.Address = at;
                if (block.Size > 0 || at > after) variables.Add(new PlacedVariables(block, new AddressRange(at, at + block.Size - 1), after));

                // The whole block goes before or after memory that is kept free.
                int? Start(PlacedArea a) => MemoryLayout.Subtract([new AddressRange(a.UsedEnd, a.Free.Last)], keptFree)
                    .Select(room => StartIn(block, room.First, room.Last)).FirstOrDefault(start => start is not null);
            }
        }

        /// <summary>In RAM of its own (the NES): names only that RAM (review M27, suggestion 5), and the RAM of the blocks before it, which is full.</summary>
        private CompileError NoRam(Reserve block)
        {
            var full = slots.Select(s => s.Item).OfType<Reserve>().TakeWhile(r => r != block).SelectMany(r => r.Ram).ToList();
            return new CompileError(new SourcePos(1, 1),
                (full.Count == 0 ? $"The variables need {block.Size} bytes, but the RAM for variables, "
                    : $"The variables that do not fit in {MemoryLayout.List(full)} need {block.Size} bytes, but the board's RAM, ") +
                $"{MemoryLayout.List(block.Ram)} ({block.Ram.Sum(a => a.Size)} bytes), has room for {block.Ram.Max(a => a.Size)}.",
                "Make arrays smaller, use 'data' for tables that never change (they stay in ROM), or put small variables in zero page with '@ zp'", "E0714") { Reason = new AreasFull() };
        }

        /// <summary>Turns each branch that does not reach into a long one (an inverted branch over a <c>jmp</c>); true if any changed.</summary>
        private bool GrowBranches()
        {
            bool changed = false;
            foreach (var s in slots)
            {
                if (s.Item is Instr { Mode: AddressingMode.Relative, Operand: LabelOperand target } i && !s.LongBranch
                    && !Encoder.BranchInRange(Resolve(target.Label) + target.Offset, s.Address))
                {
                    if (i.AsmPos is { } pos)
                        throw Generated(i.CalledFrom, pos,
                            $"Branch to {target} is out of range ({Resolve(target.Label) + target.Offset - s.Address - 2} bytes; a branch reaches -128 to 127).", "Use jmp", "E0710");
                    s.LongBranch = true;
                    changed = true;
                }
            }
            return changed;
        }

        /// <summary>
        /// Leaves out each <c>jmp</c> to the function placed right after it (spec 11), and puts one back whose function moved
        /// away: shorter code may fit in an earlier program area. True if any changed.
        /// </summary>
        private bool LeaveOutJumps()
        {
            bool changed = false;
            foreach (var s in slots)
            {
                if (s.Item is not Instr { GoesOnInto: true, Operand: LabelOperand { Label: var to } } || s.Stays) continue;
                bool next = Resolve(to) == s.Address + s.Size;
                if (next == s.LeftOut) continue;
                s.Stays = s.LeftOut;
                s.LeftOut = next;
                changed = true;
            }
            return changed;
        }

        /// <summary>Two sections at fixed addresses may not overlap, unless they are in two overlays, which are never loaded together.</summary>
        internal static void CheckFixedOverlaps(IEnumerable<PlacedSection> placed)
        {
            var fixedSections = placed.Where(p => p.IsFixed && p.Size > 0).ToList();
            for (int a = 0; a < fixedSections.Count; a++)
                for (int b = a + 1; b < fixedSections.Count; b++)
                {
                    var (x, y) = (fixedSections[a], fixedSections[b]);
                    // Fixed data of two overlays may share an address: they are never loaded together.
                    if (x.Overlay is not null && y.Overlay is not null && x.Overlay != y.Overlay) continue;
                    if (x.Address < y.Address + y.Size && y.Address < x.Address + x.Size)
                        throw new CompileError(new SourcePos(1, 1),
                            $"'{x.Name}' ({new AddressRange(x.Address, x.Address + x.Size - 1)}) and '{y.Name}' ({new AddressRange(y.Address, y.Address + y.Size - 1)}) are placed at overlapping addresses.", "Move one of them", "E0011");
                }
        }

        /// <summary>The bytes of the program and of each overlay, the listing and the placed instructions.</summary>
        private AssembledCode Encode(List<PlacedSection> placed)
        {
            var output = new Output();
            var listing = new StringBuilder();
            var instructions = new List<PlacedInstruction>();
            SourceLine? source = null;
            string sectionName = "";
            foreach (var s in slots)
            {
                switch (s.Item)
                {
                    case SectionStart begin:
                        output.Flush();
                        output.Start(s.Address, begin.Overlay);
                        source = null;
                        sectionName = begin.Name;
                        break;
                    case Instr { Operand: LabelOperand into } when s.LeftOut:
                        listing.AppendLine($"                                ; goes on into {into.Label.Name}, which follows");
                        break;
                    case Instr i:
                        instructions.Add(EncodeInstruction(s, i, output, listing, source, sectionName));
                        break;
                    default:
                        EncodeData(s, output.Bytes, listing, ref source);
                        break;
                }
            }
            output.Flush();
            foreach (var (block, range, after) in variables.Where(v => v.Range.First > v.After))
                listing.AppendLine(block.Modulus > 1
                    ? $"; ${after:X4}: {range.First - after} byte(s) left free so that {block.Reason} (not in the file)"
                    : $"${after:X4}  {range.First - after} byte(s) of padding: no jmp (...) vector may start at $xxFF (before the variables; not in the file)");
            return new AssembledCode(Merge(output.Segments), listing.ToString(), placed, placedAreas, variables,
                output.OverlaySegments.ToDictionary(p => p.Key, p => Merge(p.Value)), instructions);
        }

        private PlacedInstruction EncodeInstruction(Slot s, Instr i, Output output, StringBuilder listing, SourceLine? source, string sectionName)
        {
            var bytes = output.Bytes;
            int begin = bytes.Count;
            if (i.AsmPos is { } at)
            {
                if (s.Mode != AddressingMode.Relative) CheckInMemory(i.Operand, at, i.CalledFrom);
                // jmp ($xxFF) reads the high byte from $xx00 on the NMOS 6502. A variable's vector is placed to avoid it.
                if (s.Mode == AddressingMode.Indirect && cpu.IndirectJumpWrapsInPage && i.Operand is LabelOperand && (OperandValue(i.Operand) & 0xFF) == 0xFF)
                    throw Generated(i.CalledFrom, at, $"jmp ({i.Operand}) at ${OperandValue(i.Operand):X4} reads its high byte from ${OperandValue(i.Operand) & 0xFF00:X4} on the 6502, since the address ends in $FF.",
                        "Move the label, or use a 'var' for the vector", "E0957");
            }
            if (s.LongBranch && i.Always)
                Encoder.Encode(cpu, Mnemonic.Jmp, AddressingMode.Absolute, OperandValue(i.Operand), s.Address, bytes);
            else if (s.LongBranch)
            {
                // bne far  ->  beq +3 / jmp far
                Encoder.Encode(cpu, Instructions.Inverse(i.Mnemonic), AddressingMode.Relative, s.Address + 5, s.Address, bytes);
                var far = (LabelOperand)i.Operand!;
                Encoder.Encode(cpu, Mnemonic.Jmp, AddressingMode.Absolute, Resolve(far.Label) + far.Offset, s.Address + 2, bytes);
            }
            else
                Encoder.Encode(cpu, i.Mnemonic, s.Mode, OperandValue(i.Operand), s.Address, bytes);
            var (text, cycles, more) = ListInstruction(listing, s, i, bytes.Skip(begin).ToArray(), cpu);
            return new PlacedInstruction(s.Address, bytes.Count - begin, text, cycles, more, source?.File, source?.Line, source?.Text.Trim(), sectionName,
                Checked(i, s.Mode), output.Overlay)
            {
                BranchTarget = s.Mode == AddressingMode.Relative && !s.LongBranch ? OperandValue(i.Operand) : null,
                JumpsTo = i.Operand is { } to && (s.Mode == AddressingMode.Relative || i.Mnemonic == Mnemonic.Jmp && s.Mode == AddressingMode.Absolute)
                    ? (to, OperandValue(to)) : null,
            };
        }

        /// <summary>A slot that is not an instruction: data, a table, an address byte, padding, or a line of the listing only.</summary>
        private static void EncodeData(Slot s, List<byte> bytes, StringBuilder listing, ref SourceLine? source)
        {
            switch (s.Item)
            {
                case DataBytes d:
                    bytes.AddRange(d.Bytes);
                    for (int k = 0; k < d.Bytes.Length; k += 8)
                    {
                        var chunk = d.Bytes.Skip(k).Take(8).ToArray();
                        listing.AppendLine($"${s.Address + k:X4}  {string.Join(" ", chunk.Select(b => b.ToString("X2")))}");
                    }
                    break;
                case InlineBytes b:
                    EncodeInlineBytes(b, s.Address, bytes, listing);
                    break;
                case LabelTable t:
                {
                    var table = t.Labels.Select(l => (byte)Byte(Resolve(l) + t.Offset, t.High)).ToArray();
                    bytes.AddRange(table);
                    for (int k = 0; k < table.Length; k += 8)
                    {
                        var names = t.Labels.Skip(k).Take(8).Select(l => ImmLabelByte.OffsetText(l.Name, t.Offset));
                        listing.AppendLine($"${s.Address + k:X4}  {string.Join(" ", table.Skip(k).Take(8).Select(b => b.ToString("X2")))}"
                            + $"  ; {(t.High ? "hi" : "lo")}: {string.Join(", ", names)}");
                    }
                    break;
                }
                case AddressByte a:
                {
                    int address = a.Label is { } label ? Resolve(label) : Address(new VarOperand(a.Variable!, 0));
                    byte value = (byte)Byte(address + a.Offset, a.High);
                    bytes.Add(value);
                    listing.AppendLine($"${s.Address:X4}  {value:X2}  ; {(a.High ? "hi" : "lo")}: {ImmLabelByte.OffsetText(a.Name, a.Offset)}");
                    break;
                }
                case Padding p when s.Size > 0:
                    bytes.AddRange(Enumerable.Repeat(p.Fill, s.Size));
                    listing.AppendLine($"${s.Address:X4}  {s.Size} byte(s) of padding: {p.Reason}");
                    break;
                case LabelDef l:
                    listing.AppendLine($"{l.Label.Name}:");
                    break;
                case SourceLine src:
                    source = src;
                    listing.AppendLine((src.File is null
                        ? $"                                ; {src.Line,4}: {src.Text.Trim()}"
                        : $"                                ; {src.File}:{src.Line}: {src.Text.Trim()}")
                        + (src.Via is null ? "" : $"   ({src.Via})"));
                    break;
                case Comment c:
                    listing.AppendLine($"                                ; {c.Text}");
                    break;
            }
        }

        /// <summary>A bytes line of an asm block, 8 bytes to a line of the listing, with the operands that gave them.</summary>
        private static void EncodeInlineBytes(InlineBytes b, int address, List<byte> bytes, StringBuilder listing)
        {
            int perLine = 8 / b.Size;
            for (int k = 0; k < b.Operands.Count; k += perLine)
            {
                var operands = b.Operands.Skip(k).Take(perLine).ToList();
                foreach (var o in operands) CheckInMemory(o, b.Pos, b.CalledFrom);
                var line = operands.Select(OperandValue).SelectMany(v => b.Size == 1 ? new[] { (byte)v } : [(byte)v, (byte)(v >> 8)]).ToList();
                bytes.AddRange(line);
                listing.AppendLine($"${address + k * b.Size:X4}  {string.Join(" ", line.Select(x => x.ToString("X2")))}"
                    + $"  ; {(b.Size == 1 ? ".byte" : ".word")} {string.Join(", ", operands.Select(o => o.ToString()!.TrimStart('#')))}");
            }
        }

        /// <summary>The runs of bytes being encoded: the program's, and each overlay's.</summary>
        private sealed class Output
        {
            public readonly List<(int Address, byte[] Bytes)> Segments = [];
            public readonly Dictionary<string, List<(int Address, byte[] Bytes)>> OverlaySegments = [];
            /// <summary>The bytes of the current section.</summary>
            public readonly List<byte> Bytes = [];
            private int _start;
            /// <summary>The overlay the current section is in, or null.</summary>
            public string? Overlay { get; private set; }

            public void Start(int address, string? overlay) => (_start, Overlay) = (address, overlay);

            /// <summary>Ends the current section's run of bytes.</summary>
            public void Flush()
            {
                if (Bytes.Count > 0)
                {
                    if (Overlay is null) Segments.Add((_start, Bytes.ToArray()));
                    else
                    {
                        if (!OverlaySegments.TryGetValue(Overlay, out var list)) OverlaySegments[Overlay] = list = [];
                        list.Add((_start, Bytes.ToArray()));
                    }
                }
                Bytes.Clear();
            }
        }

        /// <summary>Adjacent segments are one run of bytes.</summary>
        private static List<(int Address, byte[] Bytes)> Merge(List<(int Address, byte[] Bytes)> segments)
        {
            var merged = new List<(int Address, byte[] Bytes)>();
            foreach (var seg in segments.OrderBy(s => s.Address))
            {
                if (merged.Count > 0 && merged[^1].Address + merged[^1].Bytes.Length == seg.Address)
                    merged[^1] = (merged[^1].Address, merged[^1].Bytes.Concat(seg.Bytes).ToArray());
                else
                    merged.Add(seg);
            }
            return merged;
        }
    }
}
