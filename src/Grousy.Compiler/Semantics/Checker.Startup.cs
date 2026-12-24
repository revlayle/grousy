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

    /// <summary>
    /// Whether the program uses <paramref name="name"/>, a library module (<c>io</c>) or a name in one (<c>apple2.exit</c>): a file other than the startup
    /// and per-bank files imports the module, or names the name, in code that is compiled or not.
    /// </summary>
    private bool ProgramUses(string name)
    {
        int dot = name.IndexOf('.');
        string library = dot < 0 ? name : name[..dot];
        return _modules.Where(m => m.Role is not (ModuleRole.Startup or ModuleRole.EachBank) && m.Imports.ContainsKey(library))
            .Any(m => dot < 0 || m.Syntax.Functions.Concat(m.Syntax.ConstFns).Select(f => (Node)f.Body).Concat(m.Syntax.Globals)
                .SelectMany(n => n.Descendants()).Any(n => n is NameExpr { Name: var used } && used == name || n is CallExpr { Name: var called } && called == name));
    }

    /// <summary>The board the build names, before the layout is made, or null.</summary>
    private Board? NamedBoard => _mainModule.Syntax.Memory?.Cartridge is { } line ? _platform.Boards.FirstOrDefault(b => b.Name == line.Board) : null;

    /// <summary>The module name of the package's startup file for the build, the board's or the platform's, which a build's own replaces; null for none.</summary>
    private string? PackageStartup() => (NamedBoard?.Startup ?? _platform.Startup) is { } file ? ModuleLoader.BuildFileModuleName(file) : null;

    /// <summary>The module parameters the build's board options set (from a module of the package, by name, to its parameters).</summary>
    private VariantParameter? OptionSetting(string module, string name)
    {
        if (NamedBoard is not { } board) return null;
        var line = _mainModule.Syntax.Memory!.Cartridge!;
        foreach (var option in board.AllOptions.Where(o => line.Options.Any(n => n.Name == o.Name)))
            if (option.Parameters.TryGetValue(module, out var set) && set.TryGetValue(name, out var setting)) return setting;
        return null;
    }
}
