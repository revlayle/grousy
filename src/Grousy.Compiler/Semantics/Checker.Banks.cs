using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Semantics;

/// <summary>Bank switching (spec 8.5, 12.2): the bank numbers of imports, and the board's own library module.</summary>
internal sealed partial class Checker
{
    /// <summary>The number in <c>import m @ area[n]</c>: a constant, one of the board's switchable banks.</summary>
    private int BankNumber(ImportDecl import)
    {
        var board = _layout.Cartridge!.Board;
        if (import.Bank is not { } n)
            throw new CompileError(import.AreaPos,
                $"'{import.Area}' is a bank area, so the import names the bank the module goes in.", $"Write '@ {import.Area}[{(board.RunsFromRam ? 1 : 0)}]', or another bank's number", "E0158");
        CheckExpr(n);
        if (n.ConstValue is not long bank)
            throw new CompileError(n, "The bank's number must be known at compile time.", "Use a number or a constant", "E0159");
        var window = board.WindowOf(_layout.Banks[import.Area!]);
        if (board.RunsFromRam)
        {
            if (bank == 0)
                throw new CompileError(n, $"Bank 0 holds the startup code of the board '{board.Name}' and the start of the program.", $"Use a bank from 1 to {window.Max - 1}", "E1030");
            if (bank < 0 || bank >= window.Max)
                throw new CompileError(n, $"The board '{board.Name}' has at most {window.Max} banks, and bank 0 holds the startup code, so a module goes in bank 1 to {window.Max - 1}, not {bank}.", "Use a number in that range", "E1031");
            return (int)bank;
        }
        int fixedBanks = board.FixedBanks(window.Area.Size), last = window.Max - fixedBanks;
        if (bank >= last && bank < window.Max)
            throw new CompileError(n,
                $"Bank {bank} is the fixed bank when the image has {window.Max} banks, and it holds the resident program at {board.CodeAreas[0]}.", $"Use a bank from 0 to {last - 1}", "E0160");
        if (bank < 0 || bank >= window.Max)
            throw new CompileError(n, $"The board '{board.Name}' has at most {window.Max} banks, the last {(fixedBanks == 1 ? "one" : fixedBanks)} fixed, so a module goes in bank 0 to {last - 1}, not {bank}.", "Use a number in that range", "E0161");
        return (int)bank;
    }

    /// <summary>
    /// A bank is at its number times its window's size in the board's ROM, so modules in two windows may not be in banks that share
    /// a part of it (decision 2026-12-20, question 245; provisional, question 247).
    /// </summary>
    private void CheckSharedRom(Module mainModule)
    {
        if (_memoryFailed || _layout.Banks.Count < 2) return;
        var board = _layout.Cartridge!.Board;
        var placed = mainModule.Syntax.Imports.Where(i => i.Area is not null && i.BankNumber is not null && _layout.Banks.ContainsKey(i.Area)).ToList();
        AddressRange Rom(ImportDecl i)
        {
            int size = board.WindowOf(_layout.Banks[i.Area!]).Area.Size, first = i.BankNumber!.Value * size;
            return new AddressRange(first, first + size - 1);
        }
        for (int n = 1; n < placed.Count; n++)
            if (placed.Take(n).FirstOrDefault(o => o.Area != placed[n].Area && Rom(o).Overlaps(Rom(placed[n]))) is { } other)
            {
                var import = placed[n];
                Recover(() => throw new CompileError(import.Bank!,
                    $"Bank {import.BankNumber} of '{import.Area}' ({import.Name}) and bank {other.BankNumber} of '{other.Area}' ({other.Name}) are the same part of the board's ROM: a bank starts at its number times its window's size.",
                    "Use another bank for one of them", "E0929"));
            }
    }

    /// <summary>
    /// A board's library module (uxrom) selects banks on that board only, so importing another board's is an error; and a
    /// library module the build's board forbids (its <c>rules.forbid</c>) is one, when the program imports it: a library module may (c64
    /// imports io), and what it calls is checked where the program reaches it.
    /// </summary>
    private void CheckBoardModules(List<Module> modules)
    {
        var board = _layout.Cartridge?.Board;
        foreach (var importer in modules)
            foreach (var import in importer.Syntax.Imports.Where(i => importer.Imports.GetValueOrDefault(i.Name)?.IsLibrary == true))
                if (!importer.IsLibrary && board?.Rules.ForbiddenImport(import.Name) is { } forbidden)
                    Recover(() => throw new CompileError(import, $"The board '{board.Name}' {forbidden.Reason}.", forbidden.Fix, "E0893"));
        foreach (var other in _platform.Boards.Where(b => b.BankModule is not null && b != board))
        {
            string name = other.BankModule!;
            foreach (var importer in modules)
                foreach (var import in importer.Syntax.Imports.Where(i => i.Name == name && importer.Imports.GetValueOrDefault(name)?.IsLibrary == true))
                    Recover(() => throw new CompileError(import,
                        $"'{name}' selects banks on the board '{other.Name}', but the build names " + (board is null ? "no board" : $"'{board.Name}'") + ".",
                        $"Remove the import, or give the build \"cartridge\": {{ \"board\": \"{other.Name}\", ... }}", "E0720"));
        }
    }

    /// <summary>
    /// On a board with <see cref="BoardRules.SelectOnlyInMain"/> (MMC1), no interrupt handler may reach the function that
    /// selects banks: an interrupt between its writes in main would break them (spec 12.2). The handlers are
    /// the interrupt roots (spec 8.1) and the asm fns the vectors name.
    /// </summary>
    private void CheckBankSelection(List<Module> modules, List<FunctionSymbol> reachable)
    {
        if (_layout.Cartridge?.Board is not { Rules.SelectOnlyInMain: { } reason, BankModule: { } name }) return;
        if (modules.Find(m => m.Name == name)?.Scope.GetValueOrDefault("select") is not FunctionSymbol select) return;
        var vectors = _globals.Where(g => g.IsData && g.FixedAddress is int at && at + g.Type.Size > InterruptVectors).ToList();
        var handlers = reachable.Where(f => f.IsInterrupt && !f.IsPart).Concat(vectors.SelectMany(g => g.FunctionAddresses)).Distinct();
        foreach (var handler in handlers)
        {
            if (PathTo(handler, select, []) is not { } calls) continue;
            if (handler == select)
            {
                // A vector that names select itself: the library's file is not where to fix it.
                var vector = vectors.First(g => g.FunctionAddresses.Contains(select));
                string declared = vector.Name[(vector.Name.LastIndexOf('.') + 1)..];
                throw new CompileError(vector.Pos,
                    $"The vector '{declared}' names '{select.Name}', and {reason}.", "Select banks in main only", "E0162");
            }
            throw new CompileError(handler.Pos,
                $"The interrupt handler '{handler.Name}' reaches '{select.Name}' ({string.Join(" -> ", calls.Select(f => f.Name))}), and {reason}.", "Select banks in main only", "E0163");
        }
    }

    /// <summary>
    /// On a board whose program runs from RAM the vectors are set at run time, so an interrupt handler in a bank is found where its address
    /// is taken: an interrupt can come with any bank selected (decision 2026-11-14, question 169; on the NES, where a vector is
    /// <c>data</c>, the build checks it).
    /// </summary>
    private void CheckHandlersInBanks(List<FunctionSymbol> reachable)
    {
        if (_layout.Cartridge?.Board is not { RunsFromRam: true }) return;
        foreach (var f in reachable)
            if (f.UsedAddresses.Concat(f.UsedInterrupts).FirstOrDefault(h => h is { IsInterrupt: true, IsPart: false, Module.InBank: true }) is { Module: var m } handler)
                throw new CompileError(f.Pos,
                    $"'{f.Name}' uses the address of '{handler.Name}', and '{handler.Name}' is an interrupt handler in bank {m!.Bank} of the bank area '{m.OverlayArea}', but an interrupt can come with any bank selected.",
                    $"Call it from a resident interrupt fn through an interface its module implements, or import {m.Name} without '@ {m.OverlayArea}[{m.Bank}]'", "E1036");
    }

    /// <summary>The NMI, reset and IRQ vectors start here.</summary>
    private const int InterruptVectors = 0xFFFA;

    /// <summary>The functions from <paramref name="from"/> to <paramref name="to"/>, each called by the one before it, or null.</summary>
    private static List<FunctionSymbol>? PathTo(FunctionSymbol from, FunctionSymbol to, HashSet<FunctionSymbol> seen)
    {
        if (from == to) return [to];
        if (!seen.Add(from)) return null;
        foreach (var callee in from.Callees)
            if (PathTo(callee, to, seen) is { } rest) return [from, .. rest];
        return null;
    }

    /// <summary>Why two placed modules of one area are never there together: overlays share the area, banks are switched.</summary>
    private static string NeverTogether(Module a, Module b) =>
        a.InBank ? $"in banks {a.Bank} and {b.Bank} of the bank area '{a.OverlayArea}'" : $"in the same overlay area '{a.OverlayArea}'";

    /// <summary>
    /// True if <paramref name="v"/> is not in memory while code of <paramref name="unit"/> (an overlay or a
    /// bank of <paramref name="area"/>) runs: it belongs to another unit of the same area, which shares that
    /// memory (spec 8.5). A fixed address or a region is outside the area, and a bank's variables are resident
    /// in RAM; only its data is in the bank. One rule for every check (review code-quality-semantics 20).
    /// </summary>
    private static bool NotPresentWith(VariableSymbol v, string? area, string? unit) =>
        area is not null && v.OverlayArea == area && v.OverlayUnit != unit && (v.FixedAddress is null || v.IsData) && v.Region is null
        && (v.IsData || !v.Module!.InBank);

    /// <summary>True if <paramref name="f"/> is not in memory while code of <paramref name="unit"/> of <paramref name="area"/> runs.</summary>
    private static bool NotPresentWith(FunctionSymbol f, string? area, string? unit) =>
        area is not null && f.OverlayArea == area && f.OverlayUnit != unit;
}
