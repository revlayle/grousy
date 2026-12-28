using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Semantics;

/// <summary>An inclusive range of addresses.</summary>
public readonly record struct AddressRange(int First, int Last)
{
    public int Size => Last - First + 1;
    public bool Overlaps(AddressRange other) => First <= other.Last && Last >= other.First;
    public bool Contains(AddressRange other) => First <= other.First && Last >= other.Last;
    public override string ToString() => First == Last ? $"${First:X4}" : $"${First:X4}-${Last:X4}";
}

/// <summary>Memory that <paramref name="Routine"/>, at a fixed address, writes to, by its <c>changes</c> at <paramref name="Pos"/> (spec 6.6).</summary>
internal sealed record KeptFree(AddressRange Range, FunctionSymbol Routine, SourcePos Pos);

/// <summary>
/// What the program may use of the machine's memory: the platform's default map, changed by the main
/// file's <c>memory</c> block (spec 8.4).
/// </summary>
internal sealed class MemoryLayout
{
    /// <summary>Areas for code, data and variables, in the order the compiler fills them.</summary>
    public List<AddressRange> Program { get; private init; } = [];
    /// <summary>
    /// Zero-page bytes the compiler may allocate (spec 8.2), in the order it fills them: the platform's
    /// order (<see cref="Platform.ZeroPage"/>), or address order for the zeropage ranges of a build's map.
    /// </summary>
    public List<AddressRange> ZeroPage { get; private set; } = [];
    /// <summary>Memory the compiler places nothing in, except what the program puts there with <c>@</c>.</summary>
    public List<AddressRange> Reserved { get; } = [];
    /// <summary>Named areas where variables and data are placed on request (<c>@ name</c>).</summary>
    public Dictionary<string, AddressRange> Regions { get; } = [];
    /// <summary>Areas modules are loaded into on request (<c>import m @ name</c>, spec 8.5).</summary>
    public Dictionary<string, AddressRange> Overlays { get; } = [];
    /// <summary>Bank areas: windows where one bank of the cartridge's ROM is visible at a time (<c>import m @ name[n]</c>, spec 8.5, 14.1).</summary>
    public Dictionary<string, AddressRange> Banks { get; } = [];

    /// <summary>The overlay or bank area named <paramref name="name"/>, or null.</summary>
    public AddressRange? PlacedArea(string name) =>
        Overlays.TryGetValue(name, out var o) ? o : Banks.TryGetValue(name, out var b) ? b : null;
    /// <summary>Volatile ranges: the platform's (<see cref="Platform.VolatileAreas"/>), then those the build's map adds.</summary>
    public List<AddressRange> Volatile { get; private init; } = [];
    /// <summary>
    /// The memories for the variables when code is in ROM, in the order they are filled: the platform's
    /// (<see cref="Platform.VariableRam"/>, or for a board of the C64 or the Atari <see cref="Board.Variables"/>), then the board's own (<see cref="Board.WorkRam"/>), each less the other areas of the build's map and left out if nothing
    /// remains of it. Each takes one block of variables. Empty when the variables follow the program in <see cref="Program"/>.
    /// </summary>
    public List<List<AddressRange>> VariableRam { get; private set; } = [];
    /// <summary>What the build's map takes out of the memory for variables: its regions and reserved, overlay and bank ranges.</summary>
    private List<AddressRange> _taken = [];
    /// <summary>The build's ranges, with the line of each (<see cref="BlockAreas.Claimed"/>).</summary>
    private List<(AddressRange Range, MemoryLine Line)> _claimed = [];

    /// <summary>The build's range that overlaps <paramref name="range"/>, with its line, or null.</summary>
    public (AddressRange Range, MemoryLine Line)? MapRangeOver(AddressRange range)
    {
        foreach (var claimed in _claimed)
            if (claimed.Range.Overlaps(range)) return claimed;
        return null;
    }

    /// <summary>
    /// The image holds <paramref name="areas"/> of the board's ROM areas, which may leave less RAM for the variables
    /// (<see cref="Board.Variables"/>): with 16 KB, the Atari's screen is lower. Known only once the program is laid out.
    /// </summary>
    public void UseImageOf(int areas)
    {
        var board = Cartridge!.Board;
        List<AddressRange> memories = [Board.ForSize(board.Variables, areas)];
        if (board.WorkRam is { } more) memories.Add(more);
        VariableRam = memories.Select(m => WithoutKeptFree(Subtract([m], _taken))).Where(m => m.Count > 0).ToList();
        if (VariableRam.Count == 0) throw new CompileError(new SourcePos(1, 1), NoVariableRam(memories));
    }

    private static Message NoVariableRam(IEnumerable<AddressRange> memories) =>
        new($"No RAM is left for variables: the build's ranges cover all of {List(memories)}.", "Leave room for the variables", "E0572");

    /// <summary>
    /// Whether the startup code copies <paramref name="g"/>, <c>data</c> placed with '@', from ROM to its place in RAM (spec 12.2): on a
    /// board in a machine that runs programs from RAM, <c>data</c> outside the board's ROM.
    /// </summary>
    public bool IsCopiedData(VariableSymbol g)
    {
        if (!g.IsData || Cartridge?.Board is not { InRamMachine: true } board) return false;
        var range = g.FixedAddress is int at ? new AddressRange(at, at + g.Type.Size - 1)
            : g.Region is { } name && Regions.TryGetValue(name, out var region) ? region : (AddressRange?)null;
        return range is { } r && !board.RomAreas.Any(r.Overlaps);
    }

    /// <summary>
    /// The memory that the routines at fixed addresses the program uses write to (<c>changes</c>, spec 6.6): the compiler places
    /// nothing there. It is no longer in <see cref="ZeroPage"/> and <see cref="VariableRam"/>.
    /// </summary>
    public IReadOnlyList<KeptFree> KeptFree { get; private set; } = [];
    /// <summary>Whether <see cref="KeptFree"/> took bytes out of <see cref="ZeroPage"/>, so that its ranges are not the ones the platform or the build lists.</summary>
    public bool ZeroPageSplit { get; private set; }
    /// <summary>
    /// The <c>chr</c> areas (NES): CHR ROM, in the PPU's addresses, so they take no CPU memory. Only
    /// <c>data</c> is placed there, and its bytes go in the image's CHR ROM (spec 12.2).
    /// </summary>
    public Dictionary<string, AddressRange> Chr { get; } = [];
    /// <summary>The board the build is an image for (the <c>cartridge</c> line), or null.</summary>
    public Cartridge? Cartridge { get; private init; }

    /// <summary>The block has <c>program</c> lines, which replace the platform's program areas.</summary>
    public bool ProgramReplaced { get; private init; }

    /// <summary>Whether any of <paramref name="first"/>..=<paramref name="last"/> is volatile, in the platform's areas or those of the build's map.</summary>
    public bool IsVolatile(int first, int last) => Volatile.Any(a => first <= a.Last && last >= a.First);

    /// <summary>Takes the memory that the program's routines write to out of what the compiler places variables in.</summary>
    public void KeepFree(IEnumerable<(AddressRange Range, FunctionSymbol Routine, SourcePos Pos)> written)
    {
        KeptFree = written.Select(w => new KeptFree(w.Range, w.Routine, w.Pos)).ToList();
        if (KeptFree.Count == 0) return;
        var zeroPage = WithoutKeptFree(ZeroPage);
        ZeroPageSplit = !zeroPage.SequenceEqual(ZeroPage);
        ZeroPage = zeroPage;
        var memories = VariableRam.Select(WithoutKeptFree).Where(m => m.Count > 0).ToList();
        if (memories.Count == 0 && VariableRam.Count > 0)
            throw new CompileError(KeptFree[0].Pos, $"No RAM is left for variables: the memory after 'changes' covers all of {List(VariableRam.SelectMany(m => m))}.", "Use a smaller range", "E0984");
        VariableRam = memories;
    }

    /// <summary><paramref name="areas"/> less <see cref="KeptFree"/>.</summary>
    public List<AddressRange> WithoutKeptFree(IEnumerable<AddressRange> areas) => Subtract(areas, KeptFree.Select(k => k.Range));

    /// <summary>
    /// The platform's map: one program area from the load address to the end of usable RAM; on a
    /// platform where every program is a cartridge, the first board's ROM, with the variables in <see cref="Platform.VariableRam"/>.
    /// </summary>
    public static MemoryLayout Default(Platform platform) => new()
    {
        Program = platform.CartridgeRequired ? [.. platform.Boards[0].CodeAreas] : [new AddressRange(platform.LoadAddress, platform.RamEnd)],
        VariableRam = platform.VariableRam is var (first, last) ? [[new AddressRange(first, last)]] : [],
        ZeroPage = ZeroPageOf(platform, platform.CartridgeRequired ? platform.Boards[0] : null),
        Volatile = PlatformVolatile(platform),
    };

    /// <summary>The board and options of a <c>cartridge</c> line (spec 8.4, 12.2).</summary>
    private static Cartridge BuildCartridge(Platform platform, CartridgeLine line)
    {
        if (platform.Boards.Count == 0)
            throw new CompileError(line.Pos, $"The {platform.Title} has no cartridges.", "Remove the build's \"cartridge\"", "E0562");
        var board = platform.Boards.FirstOrDefault(b => b.Name == line.Board)
            ?? throw new CompileError(line.BoardPos,
                $"The {platform.Title} has no board '{line.Board}'.", $"Use one of: {string.Join(", ", platform.Boards.Select(b => b.Name))}", "E0564");
        var chosen = new List<(BoardOption Option, SourcePos Pos)>();
        foreach (var (name, pos) in line.Options)
            chosen.Add((board.AllOptions.FirstOrDefault(o => o.Name == name)
                ?? throw new CompileError(pos, $"The board '{board.Name}' has no option '{name}'.",
                    board.Options.Count == 0 ? "Remove the build's \"options\"" : $"Use one of: {string.Join(", ", board.AllOptions.Select(o => o.Name))}", "E0565"), pos));
        foreach (var group in board.Options)
        {
            var named = chosen.Where(c => c.Option.Group == group.Name).ToList();
            if (named.Count == 0 && group.Required)
                throw new CompileError(line.BoardPos,
                    $"The board '{board.Name}' has no default {group.Name}, so the build's options name one: {string.Join(" or ", group.Options.Select(o => o.Name))}.",
                    "Write " + string.Join(" or ", group.Options.Select(o => $"\"options\": [ \"{o.Name}\" ]")), "E0727");
            if (named.Count > 1)
                throw new CompileError(named[1].Pos, $"The build chooses one {group.Name}, and its options name {named.Count}.", $"Remove '{named[1].Option.Name}'", "E0566");
        }
        return new Cartridge(board, [.. chosen.Select(c => c.Option)]);
    }

    /// <summary>The zero page the program may use: the board's own (<see cref="Board.ZeroPage"/>), else the platform's.</summary>
    private static List<AddressRange> ZeroPageOf(Platform platform, Board? board) =>
        board?.ZeroPage?.ToList() ?? platform.ZeroPage.Select(z => new AddressRange(z.First, z.Last)).ToList();

    private static List<AddressRange> PlatformVolatile(Platform platform) => platform.VolatileAreas.Select(v => new AddressRange(v.First, v.Last)).ToList();

    /// <summary>Applies the lines of the build's map to the platform's map (spec 8.4).</summary>
    /// <param name="block">The block's position, for an error about the block as a whole.</param>
    public static MemoryLayout Build(Platform platform, IReadOnlyList<(MemoryLine Line, long First, long Last)> lines, CartridgeLine? cartridgeLine, SourcePos block)
    {
        var cartridge = cartridgeLine is null ? null : BuildCartridge(platform, cartridgeLine);
        if (cartridge is null && platform.CartridgeRequired)
            throw new CompileError(block, NeedsCartridge(platform));
        var areas = new BlockAreas();
        foreach (var (line, first, last) in lines)
        {
            if (first < 0 || last > 0xFFFF)
                throw new CompileError(line, $"The range ${first:X}..=${last:X} is outside memory ($0000-$FFFF).", "Use addresses in that range", "E0567");
            if (first > last)
                throw new CompileError(line, $"The range starts at ${first:X4} and ends at ${last:X4}, before its start.", "Write the lower address first", "E0568");
            var range = new AddressRange((int)first, (int)last);
            if (line.Kind is MemoryKind.Bank or MemoryKind.Chr && cartridge is null)
                throw new CompileError(line, $"A '{line.Kind.Word()}' area is part of a cartridge board, which the {(platform.Boards.Count == 0 ? $"{platform.Title} does not have" : "build does not name")}.", "Remove the range", "E0569");
            if (cartridge?.Board.Rules.ForbiddenKind(Projects.MemoryMap.FieldOf(line.Kind)) is { } forbidden)
                throw new CompileError(line, $"The board '{cartridge.Board.Name}' {forbidden.Reason}.", forbidden.Fix, "E0577");
            if (line.Kind == MemoryKind.Bank) AddBank(areas, cartridge!, line, range);
            if (line.Kind == MemoryKind.Chr)
            {
                // The PPU's addresses: not checked against the CPU's ranges.
                AddChr(areas, cartridge!, line, range);
                continue;
            }
            if (cartridge is { Board.RunsFromRam: true }) CheckInRam(cartridge.Board, line, range);
            else if (cartridge is not null) CheckOnCartridge(platform, cartridge, line, range);
            Add(areas, line, range);
        }
        // Memory the compiler may not use is taken out of the platform's areas, when the block does not replace them.
        var taken = areas.Reserved.Concat(areas.Regions.Values).Concat(areas.Overlays.Values).Concat(areas.Banks.Values).ToList();
        var programAreas = areas.Program.Count > 0 ? areas.Program
            : Subtract(cartridge is { Board: var on } ? on.RunsFromRam ? on.Program : on.CodeAreas : [new AddressRange(platform.LoadAddress, platform.RamEnd)], taken);
        if (programAreas.Count == 0)
            throw new CompileError(lines[0].Line, cartridge is { Board.RunsFromRam: true } ? new Message($"No program area is left: the reserved and region ranges cover all of the RAM that the board '{cartridge.Board.Name}' runs the program in, {List(cartridge.Board.Program)}.", "Leave room for the program", "E1039") : cartridge is not null ? new Message($"No program area is left: the reserved ranges cover all of the board '{cartridge.Board.Name}'s ROM for the program, {List(cartridge.Board.CodeAreas)}.", "Leave room for the program", "E0570") : new Message($"No program area is left: the reserved and region ranges cover all of ${platform.LoadAddress:X4}-${platform.RamEnd:X4}.", "Leave room for the program", "E0571"));
        List<AddressRange> memories = cartridge?.Board is { InRamMachine: true } inRam ? [inRam.Variables[0]]
            : platform.VariableRam is var (ramFirst, ramLast) ? [new AddressRange(ramFirst, ramLast)] : [];
        if (cartridge?.Board.WorkRam is { } workRam) memories.Add(workRam);
        var layout = new MemoryLayout
        {
            Program = programAreas,
            ProgramReplaced = areas.Program.Count > 0,
            ZeroPage = areas.ZeroPage.Count > 0 ? areas.ZeroPage.OrderBy(z => z.First).ToList() : Subtract(ZeroPageOf(platform, cartridge?.Board), taken.Concat(areas.Program)),
            VariableRam = memories.Select(m => Subtract([m], taken)).Where(m => m.Count > 0).ToList(),
            Cartridge = cartridge,
            Volatile = PlatformVolatile(platform),
        };
        layout._taken = taken;
        layout._claimed = areas.Claimed;
        if (memories.Count > 0 && layout.VariableRam.Count == 0) throw new CompileError(block, NoVariableRam(memories));
        layout.Reserved.AddRange(areas.Reserved);
        foreach (var (name, range) in areas.Regions) layout.Regions[name] = range;
        foreach (var (name, range) in areas.Overlays) layout.Overlays[name] = range;
        foreach (var (name, range) in areas.Chr) layout.Chr[name] = range;
        foreach (var (name, range) in areas.Banks) layout.Banks[name] = range;
        layout.Volatile.AddRange(areas.VolatileRanges);
        return layout;
    }

    /// <summary>The block's areas by kind, as its lines are read.</summary>
    private sealed class BlockAreas
    {
        public readonly List<AddressRange> Program = [], ZeroPage = [], Reserved = [], VolatileRanges = [];
        public readonly Dictionary<string, AddressRange> Regions = [], Overlays = [], Chr = [], Banks = [];
        /// <summary>Every range that may not overlap another, with the line that declared it.</summary>
        public readonly List<(AddressRange Range, MemoryLine Line)> Claimed = [];
    }

    /// <summary>A <c>bank</c> line: one of the board's bank windows, each once (spec 8.4).</summary>
    private static void AddBank(BlockAreas areas, Cartridge cartridge, MemoryLine line, AddressRange range)
    {
        var board = cartridge!.Board;
        if (board.BankWindows.Count == 0)
            throw new CompileError(line, $"The board '{board.Name}' has no banks.", "Remove the range, or name a board with banks, such as \"uxrom\"", "E0573");
        string? Declared(BoardWindow w) => areas.Banks.FirstOrDefault(b => w.Area.Contains(b.Value)).Key;
        if (board.BankWindows.FirstOrDefault(w => w.Area == range) is not { } window)
        {
            var suggested = (board.BankWindows.FirstOrDefault(w => Declared(w) is null) ?? board.BankWindows[0]).Area;
            throw new CompileError(line, $"The board '{board.Name}' switches banks at {string.Join(" and ", board.BankWindows.Select(w => w.Area))}, not at {range}.", $"Write '${suggested.First:X4}..=${suggested.Last:X4} bank {line.Name}'", "E0574");
        }
        if (Declared(window) is { } declared)
            throw new CompileError(line, $"The board '{board.Name}' has one bank area at {window.Area}, and the map already declares it as '{declared}'.", "Remove the range", "E0575");
        if (areas.Regions.ContainsKey(line.Name!) || areas.Overlays.ContainsKey(line.Name!) || areas.Chr.ContainsKey(line.Name!))
            throw new CompileError(line, $"The area '{line.Name}' is declared twice.", "Give each area its own name", "E0576");
        areas.Banks[line.Name!] = board.BankRoom(window);
    }

    /// <summary>A <c>chr</c> line: the board's CHR ROM, in the PPU's pattern tables, once (spec 8.4).</summary>
    private static void AddChr(BlockAreas areas, Cartridge cartridge, MemoryLine line, AddressRange range)
    {
        // The PPU's addresses: not checked against the CPU's ranges.
        if (range.Last > 0x1FFF)
            throw new CompileError(line, $"A chr area lies in the PPU's pattern tables, $0000-$1FFF; {range} does not.", "Use addresses in that range", "E0578");
        if (areas.Chr.Count > 0)
            throw new CompileError(line, $"The board '{cartridge.Board.Name}' has one CHR ROM, and the map already declares it as '{areas.Chr.Keys.First()}'.", "Remove the range, or join the two", "E0579");
        if (areas.Regions.ContainsKey(line.Name!) || areas.Overlays.ContainsKey(line.Name!))
            throw new CompileError(line, $"The area '{line.Name}' is declared twice.", "Give each area its own name", "E0580");
        areas.Chr[line.Name!] = range;
    }

    /// <summary>A board whose program runs from RAM has a program file's memory, but for the bank window, where the CPU sees the cartridge's ROM.</summary>
    private static void CheckInRam(Board board, MemoryLine line, AddressRange range)
    {
        if (line.Kind == MemoryKind.Program && board.BankWindows[0].Area is var window && window.Overlaps(range))
            throw new CompileError(line, $"The program cannot run at {range}: the CPU sees the banks of the board '{board.Name}' at {window}.", "Use addresses outside the bank window, or put modules in banks with 'import m @ area[n]'", "E1034");
    }

    /// <summary>A cartridge has only the machine's RAM and the board's ROM (review M27, findings 1 and 2).</summary>
    private static void CheckOnCartridge(Platform platform, Cartridge cartridge, MemoryLine line, AddressRange range)
    {
        var board = cartridge.Board;
        var ram = board.InRamMachine ? board.Variables[0] : new AddressRange(0, platform.RamEnd);
        bool inRam = ram.Contains(range) || board.WorkRam?.Contains(range) == true;
        string allRam = board.WorkRam is { } work ? $"{ram}, or in the board's RAM, {work}" : $"{ram}";
        var rom = new AddressRange(board.RomAreas.Min(a => a.First), board.RomAreas.Max(a => a.Last));
        // Decision 2026-11-14 (question 160): the board gives the code areas, so the line has no meaning.
        if (line.Kind == MemoryKind.Program)
            throw new CompileError(line,
                $"A \"program\" range has no meaning on the {platform.Title}: the board '{board.Name}' gives the code areas ({List(board.CodeAreas)}), and the variables are in RAM, {ram}{(board.WorkRam is { } more ? $" and {more}" : "")}.", "Remove the range, or use \"reserved\" or \"regions\" to take a range out of ROM or RAM", "E0581");
        if (line.Kind == MemoryKind.Overlay)
            throw new CompileError(line,
                "A cartridge has no disk to load an overlay from" + (board.WorkRam?.Contains(range) == true ? "." : $", and the board '{board.Name}' no RAM at {range} to load it into."),
                board.BankWindows.FirstOrDefault()?.Area is { } window
                    ? $"Remove the range, and place modules in banks: \"banks\": {{ \"{line.Name}\": \"${window.First:X4}..=${window.Last:X4}\" }} and 'import m @ {line.Name}[0]'"
                    : "Remove the range, or use a board with banks (\"uxrom\") and place modules in a bank area", "E0728");
        // All of the machine's memory outside the ROM is RAM, as for a program file; what lies in the ROM is checked once its size is known.
        if (board.InRamMachine) return;
        if (line.Kind == MemoryKind.Region && !inRam)
            throw new CompileError(line, board.WorkRam is not null ? new Message($"A region must lie in RAM, {allRam}; {range} does not.", "Use addresses in one of them", "E0582") : new Message($"A region must lie in RAM, {ram}; {range} does not ({new AddressRange(platform.RamEnd + 1, 0x1FFF)} repeats the RAM, and the board '{board.Name}' has no RAM elsewhere).", "Use addresses in that range", "E0583"));
        if (line.Kind == MemoryKind.Reserved && !inRam && !rom.Contains(range))
            throw new CompileError(line,
                $"A reserved range must lie in RAM, {allRam}, or in the board's ROM, {rom}; {range} does not.", "Use addresses in one of them", "E0584");
    }

    /// <summary>A program, zeropage, reserved, region, volatile or overlay line; no range but a volatile one may overlap another.</summary>
    private static void Add(BlockAreas areas, MemoryLine line, AddressRange range)
    {
        switch (line.Kind)
        {
            case MemoryKind.Program: areas.Program.Add(range); break;
            case MemoryKind.Zeropage:
                if (range.Last > 0xFF)
                    throw new CompileError(line, $"A zeropage range must lie in $00-$FF; {range} does not.", "Use addresses below $100", "E0585");
                areas.ZeroPage.Add(range);
                break;
            case MemoryKind.Reserved: areas.Reserved.Add(range); break;
            case MemoryKind.Region:
                if (areas.Overlays.ContainsKey(line.Name!) || !areas.Regions.TryAdd(line.Name!, range))
                    throw new CompileError(line, $"The region '{line.Name}' is declared twice.", "Give each region its own name", "E0586");
                break;
            case MemoryKind.Volatile: areas.VolatileRanges.Add(range); break;
            case MemoryKind.Overlay:
                if (!areas.Overlays.TryAdd(line.Name!, range) || areas.Regions.ContainsKey(line.Name!) || areas.Banks.ContainsKey(line.Name!))
                    throw new CompileError(line, $"The overlay area '{line.Name}' is declared twice.", "Give each area its own name", "E0587");
                break;
        }
        if (line.Kind != MemoryKind.Volatile)
        {
            foreach (var (other, otherLine) in areas.Claimed)
                if (range.Overlaps(other))
                    throw new CompileError(line,
                        $"{range} ({Describe(line)}) overlaps {other} ({Describe(otherLine)}, line {otherLine.Pos.Line}). Ranges may not overlap, except volatile ones.", "Move one of them", "E0588");
            areas.Claimed.Add((range, line));
        }
    }

    /// <summary>The error for a NES program without a <c>cartridge</c> line.</summary>
    public static Message NeedsCartridge(Platform platform) => new(
        $"A {platform.Title} program is a cartridge image, so its build in grousy.json names the board.",
        $"Add {CartridgeExample(platform)} to the build ({CartridgeChoices(platform)})", "E0729");

    /// <summary>A build's <c>cartridge</c> for the platform's first board, naming the first option of each group it requires.</summary>
    public static string CartridgeExample(Platform platform)
    {
        var board = platform.Boards[0];
        var options = board.Options.Where(g => g.Required).Select(g => $"\"{g.Options[0].Name}\"").ToList();
        return $"\"cartridge\": {{ \"board\": \"{board.Name}\"" + (options.Count > 0 ? $", \"options\": [ {string.Join(", ", options)} ]" : "") + " }";
    }

    /// <summary>The platform's boards and the first board's required groups, for a message: "boards: nrom, uxrom; mirroring: vertical or horizontal".</summary>
    public static string CartridgeChoices(Platform platform) =>
        string.Join("; ", platform.Boards[0].Options.Where(g => g.Required).Select(g => $"{g.Name}: {string.Join(" or ", g.Options.Select(o => o.Name))}")
            .Prepend($"boards: {string.Join(", ", platform.Boards.Select(b => b.Name))}"));

    public static string Describe(MemoryLine line) => line.Name is null ? line.Kind.Word() : $"{line.Kind.Word()} {line.Name}";

    /// <summary>The parts of <paramref name="areas"/> that lie outside <paramref name="taken"/>, in order.</summary>
    public static List<AddressRange> Subtract(IEnumerable<AddressRange> areas, IEnumerable<AddressRange> taken)
    {
        var result = areas.ToList();
        foreach (var t in taken.OrderBy(t => t.First))
        {
            var next = new List<AddressRange>();
            foreach (var a in result)
            {
                if (!a.Overlaps(t)) { next.Add(a); continue; }
                if (a.First < t.First) next.Add(new AddressRange(a.First, t.First - 1));
                if (a.Last > t.Last) next.Add(new AddressRange(t.Last + 1, a.Last));
            }
            result = next;
        }
        return result;
    }

    /// <summary>Zero-page ranges as listed in error messages: "$02-$8F, $FB-$FE".</summary>
    public static string ListZeroPage(IEnumerable<AddressRange> areas) =>
        string.Join(", ", areas.Select(a => a.First == a.Last ? $"${a.First:X2}" : $"${a.First:X2}-${a.Last:X2}"));

    /// <summary>The areas as listed in error messages: "$0801-$1FFF, $4000-$9FFF".</summary>
    public static string List(IEnumerable<AddressRange> areas) => string.Join(", ", areas);
}
