using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Semantics;

/// <summary>Startup and per-bank files (spec 12.2, "Startup files"): the entry, the build names they use, and the board's default vector.</summary>
internal sealed partial class Checker
{
    /// <summary>The build names the startup and per-bank files use (<see cref="BuildName"/>).</summary>
    private readonly HashSet<string> _buildNamesUsed = [];

    /// <summary>What a startup and a per-bank file give the build: the entry, the per-bank functions in order, and the default vector's function.</summary>
    private sealed record StartupEntry(FunctionSymbol? Reset, List<FunctionSymbol> EachBank, FunctionSymbol? VectorDefault)
    {
        /// <summary>The functions the build places itself, roots of the call graph of their own.</summary>
        public IEnumerable<FunctionSymbol> Roots => new[] { Reset, VectorDefault }.OfType<FunctionSymbol>().Concat(EachBank).Distinct();
    }

    /// <summary>
    /// The startup file's <c>asm fn reset()</c>, which the compiler places first; the per-bank file's functions; and the function
    /// the board's <c>vectors.default</c> names, in the startup or the per-bank file.
    /// </summary>
    private StartupEntry FindStartup(List<Module> modules)
    {
        var startup = modules.FirstOrDefault(m => m.Role == ModuleRole.Startup);
        var eachBank = modules.FirstOrDefault(m => m.Role == ModuleRole.EachBank);
        FunctionSymbol? reset = null;
        if (startup is not null)
        {
            reset = startup.Scope.GetValueOrDefault("reset") as FunctionSymbol;
            if (reset?.Declaration is not { IsAsm: true } || reset.IsInline || reset.IsInterrupt || reset.Parameters.Count > 0 || reset.ReturnType != GrousyType.Void)
                throw new CompileError(reset?.Pos ?? new SourcePos(1, 1, startup.Path),
                    $"The startup file {startup.Path} has no 'asm fn reset()' with no parameters: the compiler places it first, where the machine starts.",
                    "Write asm fn reset() { ... jmp build.setup }", "E0911");
        }
        var each = eachBank is null ? [] : eachBank.Syntax.Functions.Select(f => eachBank.Scope.GetValueOrDefault(f.Name)).OfType<FunctionSymbol>().ToList();
        FunctionSymbol? vectorDefault = null;
        // Without a startup file (a binary without main) the program sets no vectors of its own.
        if (_layout.Cartridge?.Board.VectorDefault is { } name && (startup ?? eachBank) is not null)
        {
            vectorDefault = new[] { startup, eachBank }.OfType<Module>().Select(m => m.Scope.GetValueOrDefault(name)).OfType<FunctionSymbol>().FirstOrDefault()
                ?? throw new CompileError(new SourcePos(1, 1, startup?.Path ?? _mainModule.Path),
                    $"The board '{_layout.Cartridge.Board.Name}' points the interrupt vectors the program does not set to '{name}', and the startup file has no function '{name}'.",
                    $"Write asm fn {name}() {{ rti }} in the startup file", "E0917");
        }
        return new StartupEntry(reset, each, vectorDefault);
    }

    /// <summary>The module parameters the build's board options set (from a module of the package to its parameters).</summary>
    private VariantParameter? OptionSetting(Module module, string name)
    {
        var line = _mainModule.Syntax.Memory?.Cartridge;
        var board = line is null ? null : _platform.Boards.FirstOrDefault(b => b.Name == line.Board);
        if (board is null) return null;
        foreach (var option in board.AllOptions.Where(o => line!.Options.Any(n => n.Name == o.Name)))
            if (option.Parameters.TryGetValue(module.Name, out var set) && set.TryGetValue(name, out var setting)) return setting;
        return null;
    }
}
