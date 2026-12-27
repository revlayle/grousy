using System.Text;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Backend;

/// <summary>
/// Variables placed together: offsets from <see cref="Start"/>, which the assembler places (<see cref="Reserve"/>).
/// </summary>
internal sealed class RamBlock
{
    /// <summary>Where the block starts, set by the assembler.</summary>
    public Label Start { get; } = new("bss");
    /// <summary>On a cartridge: the initial values in ROM of <see cref="CopiedGlobals"/>.</summary>
    public Label Initial { get; } = new("initial");
    /// <summary>The RAM the block goes in when code is in ROM: in the first range with room. Empty: after the program.</summary>
    public IReadOnlyList<AddressRange> Ram { get; init; } = [];
    /// <summary>Uninitialized globals, zeroed at startup: <see cref="ZeroedSize"/> bytes from <see cref="ZeroedStart"/>, first in the block but for aligned noinit globals.</summary>
    public List<(VariableSymbol Var, int Offset)> ZeroedGlobals { get; } = [];
    public int ZeroedStart { get; set; }
    public int ZeroedSize { get; set; }
    /// <summary>On a cartridge: the zeroed globals with an alignment, which are before the others, with the copied ones between.</summary>
    public int AlignedZeroedStart { get; set; }
    public int AlignedZeroedSize { get; set; }
    /// <summary>
    /// Arrays among the globals that the code reads through an index register, placed so that no such
    /// read crosses a page when the block starts at <see cref="StartResidue"/> in a page (M18 F12).
    /// </summary>
    public List<VariableSymbol> PageArrays { get; } = [];
    /// <summary>
    /// With <see cref="PageArrays"/> or aligned variables: the block must start at an address that is
    /// <see cref="StartResidue"/> more than a multiple of <see cref="StartModulus"/> (1 when it may start anywhere).
    /// </summary>
    public int StartModulus { get; set; } = 1;
    public int StartResidue { get; set; }
    /// <summary>Globals declared <c>noinit</c>, after the zeroed ones (aligned ones before them): not cleared at startup.</summary>
    public List<(VariableSymbol Var, int Offset)> NoinitGlobals { get; } = [];
    /// <summary>Function frames (parameters, locals, temporaries), after the globals.</summary>
    public List<(VariableSymbol Var, int Offset)> FrameVariables { get; } = [];
    public int TotalSize { get; set; }
    /// <summary>
    /// On a cartridge (code in ROM): variables with an initial value, in the block from <see cref="CopiedStart"/>,
    /// <see cref="CopiedSize"/> bytes. Their initial values are a table in ROM that the startup code copies (spec 12.2).
    /// </summary>
    public List<(VariableSymbol Var, int Offset)> CopiedGlobals { get; } = [];
    public int CopiedStart { get; set; }
    public int CopiedSize { get; set; }

    public IEnumerable<(VariableSymbol Var, int Offset)> Globals => ZeroedGlobals.Concat(NoinitGlobals).Concat(CopiedGlobals);
    public IEnumerable<(VariableSymbol Var, int Offset)> Variables => Globals.Concat(FrameVariables);

    /// <summary>The block as the assembler places it, with the reason when it may not start anywhere.</summary>
    public Reserve Reserve()
    {
        // The whole block moves, if needed, so that no jmp (...) vector in it starts at an address ending in $FF.
        var vectors = Variables.SelectMany(e => e.Var.JumpVectorOffsets.Select(o => e.Offset + o)).ToList();
        string reason = string.Join(" and ", new[]
        {
            PageArrays.Count > 0 ? "indexed reads of the variables do not cross a page" : null,
            Globals.Any(e => e.Var.Alignment > 1) ? "aligned variables start at a multiple of their alignment" : null,
        }.OfType<string>());
        return new Reserve(Start, TotalSize, vectors, StartModulus, StartResidue, reason) { Ram = Ram };
    }
}

/// <summary>Data that the startup code copies to RAM in one piece: its bytes are in ROM at <paramref name="Bytes"/>.</summary>
internal sealed record CopiedRun(List<VariableSymbol> Data, Label Bytes)
{
    public int Address => Data[0].Address;
    public int Size => Data.Sum(g => g.Type.Size);
    /// <summary>The data's names, for a message, the listing and the report.</summary>
    public string Names => string.Join(", ", Data.Select(g => g.Name));
}

/// <summary>Where the variables go: those in RAM in <see cref="Blocks"/>, the others at their addresses.</summary>
internal sealed class RamPlan
{
    /// <summary>
    /// The variables in RAM: one block after the program, or on a cartridge one in each memory of
    /// <see cref="MemoryLayout.VariableRam"/> that the variables need (at least one block).
    /// </summary>
    public List<RamBlock> Blocks { get; } = [];
    /// <summary>The bytes of initial values that the startup code copies to RAM.</summary>
    public int CopiedSize => Blocks.Sum(b => b.CopiedSize);
    /// <summary>Globals with an initial value that live in the program image (on a cartridge, only <c>data</c>).</summary>
    public List<VariableSymbol> ImageGlobals { get; } = [];
    /// <summary>Globals in zero page, initialized by the startup code.</summary>
    public List<VariableSymbol> ZeroPageGlobals { get; } = [];
    public string ZeroPageMap { get; set; } = "";
    /// <summary>Data placed at a fixed address or in a region: part of the program file, at that address.</summary>
    public List<VariableSymbol> FixedImageGlobals { get; } = [];
    /// <summary>Data placed with '@' in RAM by a cartridge build, by address: its bytes are in ROM, and the startup code copies them there (spec 12.2).</summary>
    public List<VariableSymbol> CopiedData { get; } = [];
    /// <summary>Where <see cref="CopiedData"/> is once copied, as sections, for the checks of what may not overlap it.</summary>
    public IEnumerable<PlacedSection> CopiedSections =>
        CopiedData.Select(g => new PlacedSection(g.Name, g.Address, g.Type.Size, IsFixed: true, Module: g.Module?.Name));
    /// <summary><see cref="CopiedData"/> as the startup code copies it: data that follow each other in RAM are one run, one copy.</summary>
    public IReadOnlyList<CopiedRun> CopiedRuns => _copiedRuns ??= Runs();
    private List<CopiedRun>? _copiedRuns;

    private List<CopiedRun> Runs()
    {
        var runs = new List<CopiedRun>();
        foreach (var g in CopiedData)
            if (runs.Count > 0 && runs[^1].Address + runs[^1].Size == g.Address) runs[^1].Data.Add(g);
            else runs.Add(new CopiedRun([g], new Label($"data_{g.Address:X4}")));
        return runs;
    }
    /// <summary>Variables and data of overlay modules: part of the overlay's file, with initial values (spec 8.5).</summary>
    public List<VariableSymbol> OverlayGlobals { get; } = [];
    /// <summary>Blocks of zeroed variables in regions: cleared at startup.</summary>
    public List<AddressRange> RegionClears { get; } = [];
    /// <summary>Where the first and last variable in each region are, for the report.</summary>
    public Dictionary<string, AddressRange> RegionUse { get; } = [];
    /// <summary>Tile data in the chr areas (NES), at PPU addresses: bytes of the image's CHR ROM.</summary>
    public List<VariableSymbol> ChrGlobals { get; } = [];
    /// <summary>The bytes of each chr area that its data covers, for the report.</summary>
    public Dictionary<string, int> ChrUse { get; } = [];
}

/// <summary>
/// Assigns memory to variables. Functions that can never run at the same time share memory:
/// each function's frame is placed after the frames of everything that calls it, so frames
/// overlap only between functions on different call paths.
/// </summary>
internal static class Allocator
{
    /// <param name="byPage">Place indexed arrays so their reads do not cross a page (<see cref="RamPlan.PageArrays"/>); else one after another.</param>
    /// <param name="indexed">For each variable, the offsets of the code's indexed operands into it.</param>
    public static RamPlan Allocate(CheckedProgram program, bool byPage = true,
        IReadOnlyDictionary<VariableSymbol, List<int>>? indexed = null)
    {
        var layout = program.Layout;
        var functions = program.Functions;
        var callers = functions.ToDictionary(f => f, _ => new List<FunctionSymbol>());
        foreach (var f in functions)
            foreach (var callee in f.Callees)
                if (callers.ContainsKey(callee)) callers[callee].Add(f);

        foreach (var g in program.Globals)
            if (g.FixedAddress is int a) g.Address = a;
        CheckZeroPageRequests(program);
        var inZp = ChooseZeroPage(program, callers);
        var plan = new RamPlan();
        PlaceZeroPage(program, callers, inZp, plan);
        PlaceRegions(program, plan);
        PlaceRam(program, byPage, indexed, Frames(functions, callers, inZp), inZp, plan);
        plan.ZeroPageMap = DescribeZeroPage(program, functions, inZp);
        return plan;
    }

    /// <summary>Variables that must be in zero page but cannot be: an overlay's (set by loading its file), or one aligned with '@ align'.</summary>
    private static void CheckZeroPageRequests(CheckedProgram program)
    {
        // An overlay's variables are part of its file, in the area with its code; loading the file sets them.
        // A zero-page variable cannot be set that way.
        foreach (var g in program.Globals.Where(g => g.IsOverlayImage))
            if (g.RequireZeroPage || g.ForcedZeroPage)
                throw new CompileError(g.Pos,
                    $"'{g.Name}' must be in zero page, but it belongs to the overlay {g.OverlayUnit}, whose variables are set by loading its file, and zero page is not part of the file.", "Use a local variable in the function that needs it, name a zero-page address (var p: ptr u8 @ $FB), or move the variable to the main file", "E0001");

        foreach (var g in program.Globals.Where(g => g.Alignment > 1 && g.ForcedZeroPage && !g.RequireZeroPage))
            throw new CompileError(g.Pos,
                $"'{g.Name}' must be in zero page, since it is {(g.Dereferenced ? "dereferenced as a pointer" : "a zero-page operand of assembly code")}, so it cannot be placed with '@ align({g.Alignment})'.", $"Remove '@ align({g.Alignment})'", "E0002");
    }

    /// <summary>
    /// The variables that go in zero page: those the program requires there ('@ zp', dereferenced pointers,
    /// zero-page operands of assembly), then the most used small ones while there is room.
    /// </summary>
    private static HashSet<VariableSymbol> ChooseZeroPage(CheckedProgram program, Dictionary<FunctionSymbol, List<FunctionSymbol>> callers)
    {
        var layout = program.Layout;
        var functions = program.Functions;
        var placeable = program.Globals.Where(g => g.FixedAddress is null && g.Region is null && !g.IsOverlayImage)
            .Concat(functions.SelectMany(f => f.FrameVariables))
            .ToList();
        var inZp = new HashSet<VariableSymbol>();

        int zpCapacity = layout.ZeroPage.Sum(r => r.Size);
        int ZpNeeded() => FillZeroPage(program, callers, inZp, layout.ZeroPageSplit);

        // 1. Required: variables marked "@ zp", then pointers that are dereferenced with (zp),y.
        void Require(IEnumerable<VariableSymbol> vars, string what)
        {
            var added = vars.ToList();
            foreach (var v in added) inZp.Add(v);
            if (ZpNeeded() <= zpCapacity) return;
            var users = string.Join(", ", inZp.Select(v => $"{v.QualifiedName} ({v.Type.Size})"));
            // Without the bytes skipped at the ends of the ranges, which the message explains when only they are missing.
            int needed = FillZeroPage(program, callers, inZp, skip: false);
            // The larger ones first leave fewer bytes between them (review V2 fixes 4a follow-up, finding 4).
            bool reorder = needed <= zpCapacity && FillZeroPage(program, callers, inZp, layout.ZeroPageSplit, largerFirst: true) <= zpCapacity;
            throw new CompileError(added.First().Pos,
                $"Zero page is full: {what} need {needed} bytes, {zpCapacity} are free. Users: {users}."
                    + (needed <= zpCapacity ? $" Each must lie in one range, and the free ranges are {MemoryLayout.ListZeroPage(layout.ZeroPage)}." : "")
                    + string.Concat(layout.KeptFree.Where(k => k.Range.First < 0x100).Select(k => $" '{k.Routine.Name}' writes to {k.Range}, which is kept free.")), reorder ? "Declare the larger ones first, or remove '@ zp' from some of them" : "Remove '@ zp' from some of them", "E0003");
        }
        Require(placeable.Where(v => v.RequireZeroPage), "'@ zp' variables");
        Require(placeable.Where(v => v.ForcedZeroPage && !v.RequireZeroPage),
            "'@ zp' variables, dereferenced pointers and zero-page assembly operands");

        // 2. Best effort: the most used small variables.
        var candidates = placeable
            .Where(v => !v.ForcedZeroPage && !v.Type.IsArray && !v.Type.IsStruct && v.Weight > 0 && v.Alignment == 1)
            .OrderByDescending(v => v.Weight).ThenBy(v => v.QualifiedName, StringComparer.Ordinal);
        foreach (var v in candidates)
        {
            inZp.Add(v);
            if (ZpNeeded() > zpCapacity) inZp.Remove(v);
        }
        return inZp;
    }

    /// <summary>
    /// Places the variables in <paramref name="inZp"/> on the free zero-page bytes, counted in the order they are filled
    /// (<see cref="MemoryLayout.ZeroPage"/>): the globals, then the overlaid frames on the bytes the globals leave. Each variable
    /// takes the first bytes that hold it. Returns how many bytes that needs, more than there are when they do not fit.
    /// </summary>
    /// <param name="skip">A variable that would cross the end of a range goes to a later one, so the bytes it skips count too; else it may cross.</param>
    /// <param name="place">Gets each variable and the number of its first byte.</param>
    /// <param name="largerFirst">As if the globals, and each function's variables, were declared from the largest to the smallest.</param>
    private static int FillZeroPage(CheckedProgram program, Dictionary<FunctionSymbol, List<FunctionSymbol>> callers, HashSet<VariableSymbol> inZp,
        bool skip, Action<VariableSymbol, int>? place = null, bool largerFirst = false)
    {
        // The numbers where a range starts; the bytes past the last range count as one more.
        var starts = new HashSet<int>();
        int capacity = 0;
        foreach (var range in program.Layout.ZeroPage)
        {
            capacity += range.Size;
            if (skip) starts.Add(capacity);
        }
        var taken = new bool[capacity + inZp.Sum(v => v.Type.Size)];

        IEnumerable<VariableSymbol> InOrder(IEnumerable<VariableSymbol> variables) =>
            largerFirst ? variables.Where(inZp.Contains).OrderByDescending(v => v.Type.Size) : variables.Where(inZp.Contains);

        int Take(VariableSymbol v, int from)
        {
            int at = from;
            for (int k = at; k < at + v.Type.Size; k++)
                if (taken[k]) at = k + 1;
                else if (k > at && starts.Contains(k)) at = k;
            Array.Fill(taken, true, at, v.Type.Size);
            place?.Invoke(v, at);
            return at;
        }

        int needed = 0;
        foreach (var g in InOrder(program.Globals))
            needed = Math.Max(needed, Take(g, 0) + g.Type.Size);
        int firstFree = Array.IndexOf(taken, false);
        if (firstFree < 0) return needed;       // no byte is left, so no frame has a variable here

        FrameOffsets(program.Functions, callers, (f, offset) =>
        {
            int end = firstFree + offset;
            var own = InOrder(f.FrameVariables).Select(v => (At: Take(v, firstFree + offset), v.Type.Size)).ToList();
            foreach (var (at, size) in own)
            {
                end = Math.Max(end, at + size);
                Array.Fill(taken, false, at, size);     // the frames of functions on other call paths may use them
            }
            if (own.Count > 0) needed = Math.Max(needed, end);
            return end - firstFree;
        });
        return needed;
    }

    /// <summary>The zero-page addresses of the variables chosen for it, globals first, then the overlaid frames.</summary>
    private static void PlaceZeroPage(CheckedProgram program, Dictionary<FunctionSymbol, List<FunctionSymbol>> callers, HashSet<VariableSymbol> inZp, RamPlan plan)
    {
        var layout = program.Layout;
        // The free zero-page bytes in the order they are filled; a variable must lie in consecutive ones.
        var zeroPage = layout.ZeroPage.SelectMany(r => Enumerable.Range(r.First, r.Size)).ToList();
        // Zero-page addresses: globals first, then the overlaid frames. A variable the compiler chose
        // (step 2) that would cross the end of a range goes to RAM instead, and the rest are placed again.
        // A variable the program requires there that would cross makes room the same way: the least used
        // variable the compiler chose and placed before it goes to RAM. Only when there is none is it an
        // error (review M26, findings 1 and 8). When a routine's 'changes' split the ranges, nothing crosses:
        // the variables skip to the next range instead (spec 6.6; review V2 fixes 4a, finding 1).
        VariableSymbol? crossing = null;
        (VariableSymbol Var, int Index)? required = null;
        int ZeroPageAddress(int index, VariableSymbol v)
        {
            int address = zeroPage[index];
            if (zeroPage[index + v.Type.Size - 1] - address != v.Type.Size - 1)
            {
                if (!v.ForcedZeroPage) crossing ??= v;
                else required ??= (v, index);
            }
            return address;
        }
        while (true)
        {
            crossing = null;
            required = null;
            plan.ZeroPageGlobals.Clear();
            FillZeroPage(program, callers, inZp, layout.ZeroPageSplit, (v, index) => v.Address = ZeroPageAddress(index, v));
            plan.ZeroPageGlobals.AddRange(program.Globals.Where(inZp.Contains));
            var leave = crossing;
            if (leave is null && required is var (needed, index))
            {
                leave = inZp.Where(v => !v.ForcedZeroPage && zeroPage.IndexOf(v.Address) < index)
                    .OrderBy(v => v.Weight).ThenBy(v => v.QualifiedName, StringComparer.Ordinal).FirstOrDefault();
                if (leave is null)
                    throw new CompileError(needed.Pos,
                        $"'{needed.QualifiedName}' ({needed.Type.Size} bytes) would cross the end of a zero-page range at ${zeroPage[index + needed.Type.Size - 1]:X2}. " + $"Zero-page ranges: {MemoryLayout.ListZeroPage(layout.ZeroPage)}.", "Join the ranges or reorder the variables", "E0004");
            }
            if (leave is null) break;
            inZp.Remove(leave);
            leave.Address = -1;     // not placed yet: the assembler must not size its instructions for zero page
        }
    }

    /// <summary>The variables and data placed in each region and chr area.</summary>
    private static void PlaceRegions(CheckedProgram program, RamPlan plan)
    {
        var layout = program.Layout;
        // Variables and data placed in a region, in the order they are declared: zeroed variables first
        // (one block to clear at startup), then noinit ones, then data. One placed at an offset
        // ('@ region + offset') is at that offset, and may not overlap the others (spec 4). A chr area
        // holds only data, in the PPU's memory (spec 12.2).
        foreach (var (name, range, chr) in layout.Regions.Select(r => (r.Key, r.Value, false)).Concat(layout.Chr.Select(c => (c.Key, c.Value, true))))
        {
            var inRegion = program.Globals.Where(g => g.Region == name).ToList();
            var placed = new List<VariableSymbol>();
            void Overlaps(VariableSymbol g)
            {
                foreach (var other in placed)
                    if (g.Address < other.Address + other.Type.Size && other.Address < g.Address + g.Type.Size)
                    {
                        var (first, second) = other.Pos.Line <= g.Pos.Line ? (other, g) : (g, other);
                        throw new CompileError(second.Pos,
                            $"'{second.Name}' at {new AddressRange(second.Address, second.Address + second.Type.Size - 1)} overlaps '{first.Name}' at {new AddressRange(first.Address, first.Address + first.Type.Size - 1)} in '{name}'.", $"Move one of them, with '@ {name} + offset'", "E0005");
                    }
                placed.Add(g);
            }
            foreach (var g in inRegion.Where(g => g.RegionOffset is not null))
            {
                g.Address = range.First + g.RegionOffset!.Value;
                Overlaps(g);
            }
            int at = range.First;
            void PlaceAll(IEnumerable<VariableSymbol> vars)
            {
                foreach (var g in vars.Where(g => g.RegionOffset is null))
                {
                    // Past what a routine at a fixed address writes to (changes, spec 6.6); a chr area is the PPU's memory.
                    while (!chr && layout.KeptFree.FirstOrDefault(k => k.Range.Overlaps(new AddressRange(at, at + g.Type.Size - 1))) is { } written)
                        at = written.Range.Last + 1;
                    if (at + g.Type.Size - 1 > range.Last)
                        throw new CompileError(g.Pos,
                            $"{(chr ? "The chr area" : "Region")} '{name}' ({range}, {range.Size} bytes) is full: '{g.Name}' needs {g.Type.Size} bytes at ${at:X4}, " + $"{Math.Max(0, range.Last + 1 - at)} are left.", $"Place it elsewhere or make the {(chr ? "area" : "region")} larger", "E0006");
                    g.Address = at;
                    at += g.Type.Size;
                    Overlaps(g);
                }
            }
            var zeroed = inRegion.Where(g => !g.IsData && !g.NoInit).ToList();
            PlaceAll(zeroed);
            if (at > range.First) plan.RegionClears.AddRange(layout.WithoutKeptFree([new AddressRange(range.First, at - 1)]));
            foreach (var g in zeroed.Where(g => g.RegionOffset is not null))
                plan.RegionClears.Add(new AddressRange(g.Address, g.Address + g.Type.Size - 1));
            PlaceAll(inRegion.Where(g => !g.IsData && g.NoInit));
            var data = inRegion.Where(g => g.IsData).ToList();
            PlaceAll(data);
            (chr ? plan.ChrGlobals : plan.FixedImageGlobals).AddRange(data);
            if (placed.Count == 0) continue;
            if (chr) plan.ChrUse[name] = placed.Sum(g => g.Type.Size);
            else plan.RegionUse[name] = new AddressRange(placed.Min(g => g.Address), placed.Max(g => g.Address + g.Type.Size) - 1);
        }
        plan.FixedImageGlobals.AddRange(program.Globals.Where(g => g.FixedAddress is not null && g.IsData));
        plan.CopiedData.AddRange(plan.FixedImageGlobals.Where(layout.IsCopiedData).OrderBy(g => g.Address));
        plan.FixedImageGlobals.RemoveAll(plan.CopiedData.Contains);
        plan.OverlayGlobals.AddRange(program.Globals.Where(g => g.IsOverlayImage));
    }

    /// <summary>
    /// The globals and the frames in one block after the program. On a cartridge they fill the board's
    /// memories in order (spec 12.2): when they do not all fit in one, it gets the frames (as one unit) if they
    /// fit, then each global, in order, that still fits; the rest go in the next memory. Whether they fit
    /// counts the space for alignment and, with <paramref name="byPage"/>, for placing by page.
    /// </summary>
    /// <param name="frames">The frames' variables, as offsets from the first frame (<see cref="Frames"/>).</param>
    private static void PlaceRam(CheckedProgram program, bool byPage, IReadOnlyDictionary<VariableSymbol, List<int>>? indexed,
        List<(VariableSymbol Var, int Offset)> frames, HashSet<VariableSymbol> inZp, RamPlan plan)
    {
        // The variables go around the data that the startup code copies to RAM.
        var memories = plan.CopiedData.Count == 0 ? program.Layout.VariableRam
            : program.Layout.VariableRam.Select(m => MemoryLayout.Subtract(m, plan.CopiedSections.Select(s => new AddressRange(s.Address, s.Address + s.Size - 1)))).ToList();
        if (memories.Any(m => m.Count == 0))
            throw new CompileError(plan.CopiedData[0].Pos, $"No RAM is left for variables: the data placed with '@' fills {MemoryLayout.List(program.Layout.VariableRam.SelectMany(m => m))}.", "Move some of the data, or make a reserved range smaller", "E1017");
        bool rom = memories.Count > 0;
        // On a cartridge the initial values are in ROM and the variables in RAM: the variables are in a
        // block, and the startup code copies their values (spec 12.2).
        var ram = program.Globals.Where(g => g.FixedAddress is null && g.Region is null && !g.IsOverlayImage && !inZp.Contains(g)).ToList();
        bool InBlock(VariableSymbol g) => g.InitialBytes is null || (rom && !g.IsData);
        plan.ImageGlobals.AddRange(ram.Where(g => !InBlock(g)));
        var globals = ram.Where(InBlock).ToList();
        var spans = new Dictionary<VariableSymbol, List<(int From, int To)>>();
        if (byPage && indexed is not null)
            foreach (var g in globals)
                if (Spans(g, indexed) is { } list) spans[g] = list;

        foreach (var memory in memories.SkipLast(1))
        {
            RamBlock? Fitting(List<VariableSymbol> some, List<(VariableSymbol Var, int Offset)> itsFrames)
            {
                var block = PlaceRamBlock(some, itsFrames, rom, spans, memory);
                var reserve = block.Reserve();
                return memory.Any(area => Assembler.StartIn(reserve, area.First, area.Last) is not null) ? block : null;
            }
            if (Fitting(globals, frames) is { } all)
            {
                plan.Blocks.Add(all);
                return;
            }
            var framesHere = Fitting([], frames) is null ? [] : frames;
            var here = new List<VariableSymbol>();
            foreach (var g in globals)
            {
                here.Add(g);
                if (Fitting(here, framesHere) is null) here.RemoveAt(here.Count - 1);
            }
            plan.Blocks.Add(PlaceRamBlock(here, framesHere, rom, spans, memory));
            globals = globals.Except(here).ToList();
            if (framesHere.Count > 0) frames = [];
        }
        plan.Blocks.Add(PlaceRamBlock(globals, frames, rom, spans, rom ? memories[^1] : []));
    }

    /// <summary>A block of these globals, then the frames (offsets from the first frame).</summary>
    private static RamBlock PlaceRamBlock(List<VariableSymbol> ram, List<(VariableSymbol Var, int Offset)> frames, bool rom,
        Dictionary<VariableSymbol, List<(int From, int To)>> allSpans, IReadOnlyList<AddressRange> memory)
    {
        var plan = new RamBlock { Ram = memory };
        var spans = ram.Where(allSpans.ContainsKey).ToDictionary(g => g, g => allSpans[g]);
        // RAM after the program: aligned noinit globals, zeroed globals, the other noinit globals, then
        // the overlaid frames, so that the block starts with the aligned ones and has no gap. Arrays read
        // through an index register are placed so that no such read crosses a page, and aligned
        // variables at a multiple of their alignment (spec 4), counting the offsets from a block that
        // starts at a multiple of the largest alignment (256 with such arrays, F12).
        // On a cartridge the variables with an initial value follow the aligned noinit ones.
        var noinit = ram.Where(g => g.NoInit).ToList();
        int offset = PlaceByPage(noinit.Where(g => g.Alignment > 1).ToList(), 0, plan.NoinitGlobals, spans);
        // On a cartridge the zeroed variables are in two parts: the aligned ones go first too, with no gap before them. A startup
        // that has cleared all of RAM clears neither again.
        offset = PlaceByPage(ram.Where(g => rom && g.InitialBytes is null && !g.NoInit && g.Alignment > 1).ToList(), offset, plan.ZeroedGlobals, spans);
        int alignedZeroed = plan.ZeroedGlobals.Count;
        offset = PlaceByPage(ram.Where(g => rom && !g.IsData && g.InitialBytes is not null).ToList(), offset, plan.CopiedGlobals, spans);
        plan.ZeroedStart = offset;
        offset = PlaceByPage(ram.Where(g => g.InitialBytes is null && !g.NoInit && !(rom && g.Alignment > 1)).ToList(), offset, plan.ZeroedGlobals, spans);
        int zeroedEnd = offset;
        offset = PlaceByPage(noinit.Where(g => g.Alignment == 1).ToList(), offset, plan.NoinitGlobals, spans);
        var globals = plan.Globals.ToList();
        plan.PageArrays.AddRange(spans.Keys.OrderBy(v => globals.First(e => e.Var == v).Offset));
        // Only the block's own variables count: data and initialized variables are aligned in the file (review M26 follow-up, finding 1).
        int modulus = Math.Max(spans.Count > 0 ? 256 : 1, globals.Select(e => e.Var.Alignment).DefaultIfEmpty(1).Max());
        // Space before the first variable is not needed: the block starts that far past a multiple of the modulus instead.
        if (modulus > 1 && globals.Count > 0 && globals.Min(e => e.Offset) is int lead and > 0)
        {
            foreach (var list in new[] { plan.ZeroedGlobals, plan.NoinitGlobals, plan.CopiedGlobals })
                for (int k = 0; k < list.Count; k++) list[k] = (list[k].Var, list[k].Offset - lead);
            plan.ZeroedStart = Math.Max(0, plan.ZeroedStart - lead);
            zeroedEnd -= lead;
            offset -= lead;
        }
        plan.ZeroedSize = zeroedEnd - plan.ZeroedStart;
        if (alignedZeroed > 0)
        {
            var first = plan.ZeroedGlobals.Take(alignedZeroed).ToList();
            plan.AlignedZeroedStart = first.Min(e => e.Offset);
            plan.AlignedZeroedSize = first.Max(e => e.Offset + e.Var.Type.Size) - plan.AlignedZeroedStart;
        }
        if (plan.CopiedGlobals.Count > 0)
        {
            plan.CopiedStart = plan.CopiedGlobals.Min(e => e.Offset);
            plan.CopiedSize = plan.CopiedGlobals.Max(e => e.Offset + e.Var.Type.Size) - plan.CopiedStart;
        }
        if (modulus > 1)
        {
            plan.StartModulus = modulus;
            plan.StartResidue = globals.Count == 0 ? 0 : globals.Min(e => e.Offset) % modulus;
        }
        plan.FrameVariables.AddRange(frames.Select(f => (f.Var, offset + f.Offset)));
        plan.TotalSize = plan.FrameVariables.Select(f => f.Offset + f.Var.Type.Size).Append(offset).Max();
        return plan;
    }

    /// <summary>The frames not in zero page, overlaid (a frame after its callers' frames): offsets from the first frame.</summary>
    private static List<(VariableSymbol Var, int Offset)> Frames(List<FunctionSymbol> functions, Dictionary<FunctionSymbol, List<FunctionSymbol>> callers, HashSet<VariableSymbol> inZp)
    {
        var frames = new List<(VariableSymbol Var, int Offset)>();
        var ramOffsets = FrameOffsets(functions, callers, (f, offset) => offset + f.FrameVariables.Where(v => !inZp.Contains(v)).Sum(v => v.Type.Size));
        foreach (var f in functions)
        {
            int at = ramOffsets[f];
            foreach (var v in f.FrameVariables.Where(v => !inZp.Contains(v)))
            {
                frames.Add((v, at));
                at += v.Type.Size;
            }
        }
        return frames;
    }

    /// <summary>
    /// The byte ranges of <paramref name="v"/> (offsets from its start) that one indexed read may
    /// cover, from the code's indexed operands (<paramref name="indexed"/>: their offsets into the
    /// variable). A split or struct array has one table per byte of the element, n bytes each; an
    /// operand belongs to the table whose start is nearest, and one below that start (<c>a-1,x</c>)
    /// widens the range down to it. A linear or indexed array is one table. Null if nothing reads the
    /// variable through an index, or a table is longer than a page.
    /// </summary>
    private static List<(int From, int To)>? Spans(VariableSymbol v, IReadOnlyDictionary<VariableSymbol, List<int>> indexed)
    {
        if (!v.Type.IsArray || v.Type.Size <= 1 || !indexed.TryGetValue(v, out var offsets)) return null;
        var (count, length) = v.Type.Linear || v.IsIndexed ? (1, v.Type.Size) : (v.Type.Size / v.Type.Length, v.Type.Length);
        if (length > 256) return null;
        var spans = new List<(int From, int To)>();
        for (int t = 0; t < count; t++) spans.Add((t * length, t * length + length - 1));
        foreach (int o in offsets)
        {
            int t = Math.Clamp((int)Math.Round((double)o / length), 0, count - 1);
            if (o < spans[t].From) spans[t] = (o, spans[t].To);
        }
        return spans;
    }

    /// <summary>How many spans cross a page with the variable at <paramref name="at"/> from a page start.</summary>
    private static int Crossings(List<(int From, int To)> spans, int at) =>
        spans.Count(s => (at + s.From) >> 8 != (at + s.To) >> 8);

    /// <summary>
    /// Gives each variable an offset from <paramref name="start"/>, counted as if the block began on
    /// a page (or a multiple of the largest alignment). Arrays with spans (<see cref="Spans"/>) and
    /// aligned variables first, in order, each at the first offset that is a multiple of its alignment
    /// where fewest of its spans cross a page; then the other variables in order, each at the top of the
    /// first gap left that holds it, or at the end. Without either, one after another. Returns the end.
    /// </summary>
    private static int PlaceByPage(List<VariableSymbol> vars, int start, List<(VariableSymbol Var, int Offset)> placed,
        Dictionary<VariableSymbol, List<(int From, int To)>> spans)
    {
        int end = start;
        var gaps = new List<(int From, int To)>();
        bool First(VariableSymbol v) => spans.ContainsKey(v) || v.Alignment > 1;
        foreach (var v in vars.Where(First))
        {
            var span = spans.GetValueOrDefault(v) ?? [];
            int step = v.Alignment;
            // Room for the reads below the array's start (a-2,x) in the same page.
            int first = end - Math.Min(0, span.Select(s => s.From).DefaultIfEmpty(0).Min());
            first = (first + step - 1) & -step;
            int best = first;
            for (int at = first; at < first + 256 && Crossings(span, best) > 0; at += step)
                if (Crossings(span, at) < Crossings(span, best)) best = at;
            if (best > end) gaps.Add((end, best));
            placed.Add((v, best));
            end = best + v.Type.Size;
        }
        foreach (var v in vars.Where(v => !First(v)))
        {
            int gap = gaps.FindIndex(g => g.To - g.From >= v.Type.Size);
            if (gap < 0)
            {
                placed.Add((v, end));
                end += v.Type.Size;
                continue;
            }
            placed.Add((v, gaps[gap].To - v.Type.Size));
            gaps[gap] = (gaps[gap].From, gaps[gap].To - v.Type.Size);
        }
        placed.Sort((a, b) => a.Offset.CompareTo(b.Offset));
        return end;
    }

    /// <summary>
    /// Each function's frame starts after the frames of all its callers. An interrupt handler can
    /// run at any moment, so its frame starts after every frame placed before it (main's, and
    /// earlier handlers'); the functions it calls follow it. Functions reached from two roots (main and
    /// a handler, or two handlers that may overlap; spec 8.1) can be active while any function of those roots is, and
    /// functions reached from an address-taken function may be called from anywhere, so their frames
    /// come last and overlap nothing.
    /// Two handlers of which one <c>excludes</c> the other (spec 6.3) are never active at the same time: a handler starts after the
    /// frames of the roots that it may overlap only, and a function that only such handlers reach follows its callers.
    /// </summary>
    /// <param name="frameEnd">Where a function's frame ends when it starts at this offset; called once for each function, after its callers.</param>
    private static Dictionary<FunctionSymbol, int> FrameOffsets(
        List<FunctionSymbol> callersFirst, Dictionary<FunctionSymbol, List<FunctionSymbol>> callers, Func<FunctionSymbol, int, int> frameEnd)
    {
        var offsets = new Dictionary<FunctionSymbol, int>();
        var ends = new Dictionary<FunctionSymbol, int>();
        int end = 0;
        // A shared function's callees are reached from its roots too, so they are shared and follow it.
        bool PlacedLast(FunctionSymbol f) => f.Isolated || f.HasTwoRoots;
        // Reached from several handlers that all exclude each other: placed once all their own functions are.
        bool Shared(FunctionSymbol f) => !PlacedLast(f) && f.Roots.Count > 1;

        // A routine at a fixed address has no frame; it may be called from main and from handlers.
        // One with implementations (spec 8.5) follows its callers, so that the implementations do too;
        // a caller of another root comes later, but then the implementations have two roots and are placed last.
        int RoutineOffset(FunctionSymbol routine)
        {
            if (routine.Callees.Count == 0) return 0;
            var placed = callers[routine].Where(offsets.ContainsKey).ToList();
            return placed.Count == 0 ? 0 : placed.Max(c => ends[c]);
        }

        // After the frames placed so far of the functions that can be active while a function of these roots is.
        int AfterOthers(HashSet<FunctionSymbol> roots) =>
            offsets.Keys.Where(f => f.Isolated || f.Roots.Any(r => roots.Any(r.MayOverlap))).Select(f => ends[f]).DefaultIfEmpty(0).Max();

        void Place(FunctionSymbol f, int offset)
        {
            offsets[f] = offset;
            ends[f] = frameEnd(f, offset);
            end = Math.Max(end, ends[f]);
        }

        foreach (var f in callersFirst.Where(f => !PlacedLast(f) && !Shared(f)))
            Place(f, f.IsInterrupt && !f.IsPart ? (f.Excludes.Count == 0 ? end : AfterOthers([f]))
                : f.FixedAddress is not null ? RoutineOffset(f)
                : callers[f].Count == 0 ? 0
                : callers[f].Max(c => ends[c]));

        // A caller first, wherever the list has it: another handler's function may call one that the first handler reaches.
        int EndOf(FunctionSymbol caller)
        {
            if (caller.FixedAddress is not null) return callers[caller].Select(EndOf).DefaultIfEmpty(0).Max();
            if (!offsets.ContainsKey(caller)) PlaceShared(caller);
            return ends[caller];
        }
        void PlaceShared(FunctionSymbol f) => Place(f, Math.Max(AfterOthers(f.Roots), callers[f].Select(EndOf).DefaultIfEmpty(0).Max()));
        foreach (var f in callersFirst.Where(Shared))
            if (!offsets.ContainsKey(f)) PlaceShared(f);

        foreach (var f in callersFirst.Where(PlacedLast)) Place(f, end);
        return offsets;
    }

    private static string DescribeZeroPage(CheckedProgram program, List<FunctionSymbol> functions, HashSet<VariableSymbol> inZp)
    {
        var sb = new StringBuilder();
        foreach (var v in program.Globals.Concat(functions.SelectMany(f => f.FrameVariables))
                     .Where(inZp.Contains).OrderBy(v => v.Address).ThenBy(v => v.QualifiedName, StringComparer.Ordinal))
            sb.AppendLine($"${v.Address:X2}  {v.Type.Size}  {v.QualifiedName}");
        return sb.ToString();
    }
}
