using System.Text;
using Grousy.Compiler.Backend;
using Grousy.Compiler.Semantics;

namespace Grousy.Compiler;

/// <summary>The build's report: where everything went and how much room each area has left.</summary>
public static partial class GrousyCompiler
{
    private sealed partial class Builder
    {
        private string Report(Assembled assembled, ProgramFile file, List<(string Name, int Address)> entries, List<OverlayFile> overlayFiles)
        {
            var (plan, code) = (assembled.Plan, assembled.Code);
            var report = new StringBuilder();
            // A .prg holds the gaps between areas; a .xex and a system file hold only the runs of bytes.
            report.AppendLine(Format.HoldsGaps
                ? $"Code and data: ${file.LoadAddress:X4}-${file.End - 1:X4} ({file.Image.Length} bytes)"
                : $"Code and data: {string.Join(", ", code.Segments.Select(s => $"${s.Address:X4}-${s.Address + s.Bytes.Length - 1:X4}"))} ({code.Segments.Sum(s => s.Bytes.Length)} bytes)");
            foreach (var line in Output.ReportLines(plan)) report.AppendLine(line);
            string variablesAt = layout.VariableRam.Count == 0 ? "after the program" : "in RAM";
            var placed = code.Variables.Where(v => v.Block.Size > 0).ToList();
            foreach (var (reserve, range, _) in placed)
            {
                var arrays = plan.Blocks.First(b => b.Start == reserve.Label).PageArrays;
                report.AppendLine($"Variables {variablesAt}: {reserve.Size} bytes, up to ${range.Last:X4}"
                  + (arrays.Count > 0
                      ? $", from ${range.First:X4}, placed so that indexed reads do not cross a page: {string.Join(", ", arrays.Select(a => $"{a.QualifiedName} ${a.Address:X4}"))}"
                      : ""));
            }
            if (placed.Count == 0) report.AppendLine($"Variables {variablesAt}: 0 bytes");
            foreach (var kept in layout.KeptFree)
                report.AppendLine($"Kept free of variables: {kept.Range}, which {kept.Routine.Name} writes to");
            foreach (var g in program.Globals.Where(g => g.Alignment > 1).OrderBy(g => g.Address))
                report.AppendLine($"Aligned {g.Name}: ${g.Address:X4} (@ align({g.Alignment})), {Plural(AlignmentPadding(g, plan, code), "byte", "bytes")} of padding before it");
            foreach (var table in program.Globals.Where(g => g.IsOffsetTable))
                report.AppendLine($"Offset table {table.Name}: {table.Type.Size} bytes, in the program");
            // The low table follows the high one.
            foreach (var (function, pos, high, _, span) in gen.MatchTables)
                report.AppendLine($"Jump table of the indexed match at {pos} in {function.Name}: {new AddressRange(high.Address, high.Address + 2 * span - 1)}, {2 * span} bytes for {span} values");
            Areas(report, plan, code, file.Banks, overlayFiles);
            if (binary)
            {
                report.AppendLine($"Jump table at ${start.Address:X4}:");
                foreach (var (name, address) in entries) report.AppendLine($"  ${address:X4}  {name}");
            }
            else if (program.ExportTableAddress is int exportTable)
            {
                report.AppendLine($"Export table at ${exportTable:X4}:");
                foreach (var (name, address) in entries) report.AppendLine($"  ${address:X4}  {name}");
            }
            UsedByOneUnit(report, code);
            // Information, not a warning (spec 8.1): a call from one root can overwrite another root's call in progress.
            var shared = program.Functions.Where(f => f.HasTwoRoots && !f.IsInline && f.FrameVariables.Sum(v => v.Type.Size) > 0).ToList();
            if (shared.Count > 0)
            {
                report.AppendLine("Functions with memory reachable from two roots:");
                foreach (var f in shared)
                    report.AppendLine($"  {f.Name} ({Bytes(f.FrameVariables.Sum(v => v.Type.Size))}): {string.Join(", ", f.Roots.OrderBy(program.Functions.IndexOf).Select(r => r.Name))}");
            }
            var crossing = LoopsAcrossPages(code.Instructions).ToList();
            if (crossing.Count > 0)
            {
                report.AppendLine("Loops whose branch back crosses a page (a cycle more on each pass):");
                foreach (var b in crossing)
                    report.AppendLine($"  {b.Section}" + (b.Line is int line ? $", {(b.File is null ? "line " : b.File + ":")}{line}" : "") + $": ${b.Address:X4} to ${b.BranchTarget:X4}");
            }
            report.AppendLine("Zero page:");
            report.Append(plan.ZeroPageMap);
            return report.ToString();
        }

        /// <summary>
        /// Each resident module that only one overlay or one bank uses, directly or through other such modules, with its bytes in the
        /// program (spec 13): the main file could place it there. Information, since it is often meant.
        /// </summary>
        private void UsedByOneUnit(StringBuilder report, AssembledCode code)
        {
            if (program.Modules.All(m => m.Unit is null)) return;
            // Who uses each resident module: units, or "" for code or data that is always there.
            var users = new Dictionary<Module, HashSet<Module>>();
            var always = new HashSet<Module>();
            void Uses(Module? user, Symbol used, bool present = false)
            {
                if (used.Module is not { Unit: null } module || module == user) return;
                if (user is null or { IsMain: true } or { Unit: null, Role: not ModuleRole.Ordinary } || present && user.Unit is null) always.Add(module);
                else (users.TryGetValue(module, out var set) ? set : users[module] = []).Add(user);
            }
            foreach (var f in program.Functions)
                foreach (var used in f.Callees.Concat(f.UsedAddresses).Concat(f.UsedInterrupts).Concat<Symbol>(f.UsedGlobals.Select(g => g.Storage))) Uses(f.Module, used);
            // Data with an address or a region is in the program with nothing naming it.
            foreach (var g in program.Globals)
                foreach (var fill in g.AddressFills) Uses(g.Module, (Symbol?)fill.Function ?? fill.Variable!, present: g.FixedAddress is not null || g.Region is not null);

            // The units that use a module, through resident ones too: a module that one of them reaches goes on to its users.
            HashSet<string> UnitsOf(Module module)
            {
                var units = new HashSet<string>();
                var seen = new HashSet<Module>();
                void Visit(Module m)
                {
                    if (!seen.Add(m)) return;
                    if (always.Contains(m)) units.Add("");
                    foreach (var user in users.GetValueOrDefault(m) ?? [])
                        if (user.Unit is { } unit) units.Add(unit);
                        else Visit(user);
                }
                Visit(module);
                return units;
            }
            foreach (var module in program.Modules.Where(m => m is { IsMain: false, Unit: null, Role: ModuleRole.Ordinary }))
            {
                int bytes = code.Sections.Where(s => s.Overlay is null && s.Module == module.Name).Sum(s => s.Size);
                if (bytes == 0 || UnitsOf(module) is not { Count: 1 } units || units.Single() is not { Length: > 0 } only) continue;
                string where = CodePlace.Bank(only) is var (area, bank) ? $"bank {bank} of '{area}'" : $"the overlay '{only}'";
                report.AppendLine($"Used only by {where}, but resident: {module.Name}, {Plural(bytes, "byte", "bytes")}");
            }
        }

        /// <summary>
        /// The branch back of each innermost loop where it crosses a page (spec 13): a loop is the code from a branch's or
        /// <c>jmp</c>'s target to the last one that goes there, innermost when no other one is inside it. Two loops may start
        /// at one address, so their labels tell them apart. One branch for each loop; a <c>jmp</c> costs the same across a page.
        /// </summary>
        private static IEnumerable<PlacedInstruction> LoopsAcrossPages(IReadOnlyList<PlacedInstruction> instructions)
        {
            foreach (var function in instructions.GroupBy(i => (i.Section, i.Overlay)))
            {
                var loops = function.Where(i => i.JumpsTo is var (_, to) && to <= i.Address).GroupBy(i => i.JumpsTo!.Value)
                    .Select(l => (Label: l.Key, Start: l.Key.Address, End: l.Last().Address, Back: l.ToList())).ToList();
                foreach (var loop in loops)
                    if (loop.Back.LastOrDefault(b => b.BranchTarget is not null && (b.Address + b.Size) >> 8 != loop.Start >> 8) is { } crosses
                        && !loops.Any(inner => inner.Label != loop.Label && inner.Start >= loop.Start && inner.End < loop.End))
                        yield return crosses;
            }
        }

        /// <summary>The report's lines for the program areas and regions, the banks, the chr areas and the overlay areas.</summary>
        private void Areas(StringBuilder report, RamPlan plan, AssembledCode code, List<Module> banks, List<OverlayFile> overlayFiles)
        {
            // The variables' own RAM (the NES) has its line above (review M27, suggestion 7).
            var programAreas = code.Areas.Where(a => !layout.VariableRam.Any(m => m.Any(v => v.Contains(a.Free)))).ToList();
            if (programAreas.Count > 1 || layout.Regions.Count > 0)
            {
                report.AppendLine("Program areas:");
                foreach (var a in programAreas)
                    report.AppendLine($"  {a.Free}: {a.UsedEnd - a.Free.First} of {a.Free.Size} bytes used");
                foreach (var (name, range) in layout.Regions)
                    report.AppendLine(plan.RegionUse.TryGetValue(name, out var use)
                        ? $"  region {name} {range}: {use.Size} of {range.Size} bytes used"
                        : $"  region {name} {range}: unused");
            }
            foreach (var (name, range) in layout.Banks)
            {
                report.AppendLine($"Bank area {name} {range}:");
                foreach (var bank in banks.Where(m => m.OverlayArea == name).GroupBy(m => m.Bank!.Value).OrderBy(g => g.Key))
                {
                    int used = code.Overlays.TryGetValue(bank.First().Unit!, out var placed) ? placed.Sum(s => s.Bytes.Length) : 0;
                    report.AppendLine($"  bank {bank.Key}: {string.Join(", ", bank.Select(m => m.Name))}, {used} of {range.Size} bytes");
                }
            }
            foreach (var (name, range) in layout.Chr)
                report.AppendLine($"Chr area {name} {range}: {plan.ChrUse.GetValueOrDefault(name)} of {range.Size} bytes used");
            foreach (var area in layout.Overlays)
            {
                var inArea = overlayFiles.Where(o => o.Area == area.Key).ToList();
                report.AppendLine($"Overlay area {area.Key} {area.Value}" + (inArea.Count == 0 ? ": no overlay" : ":"));
                foreach (var o in inArea)
                    report.AppendLine($"  {o.Name}{platform.BinaryExtension}{(o.Modules.Count > 1 ? $" ({string.Join(", ", o.Modules)})" : "")}: {o.Image.Length} of {area.Value.Size} bytes (${o.LoadAddress:X4}-${o.LoadAddress + o.Image.Length - 1:X4})");
            }
        }
    }
}
