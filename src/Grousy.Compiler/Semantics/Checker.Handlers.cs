using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Semantics;

/// <summary><c>excludes</c> on an <c>interrupt fn</c> (spec 6.3): the handlers it names never run at the same time as it.</summary>
internal sealed partial class Checker
{
    /// <summary>What <c>excludes</c> says, name by name, in the order written.</summary>
    private readonly List<(FunctionSymbol Handler, FunctionSymbol Other, string Name, SourcePos Pos)> _excluded = [];

    /// <summary>
    /// Resolves the names after each <c>excludes</c>, once every file is declared. It holds for the pair in both directions, and is
    /// the programmer's promise: nothing here checks that the two cannot overlap.
    /// </summary>
    private void CheckExcludes(List<Module> modules)
    {
        foreach (var module in modules)
            foreach (var f in module.Syntax.Functions.Where(f => f.Excludes.Count > 0 && f.Symbol is not null && !_brokenFunctions.Contains(f)))
                foreach (var (name, pos) in f.Excludes)
                    Recover(() =>
                    {
                        _module = module;
                        var handler = f.Symbol!;
                        var found = Lookup(name) ?? throw NotDeclared(name, pos);
                        if (found is not FunctionSymbol { IsInterrupt: true } other)
                            throw new CompileError(pos, $"'{name}' is not an interrupt fn, so '{f.Name}' cannot exclude it: 'excludes' names handlers.", "Write the name of an interrupt fn, or remove it", "E1001");
                        if (other == handler)
                            throw new CompileError(pos, $"'{name}' is this handler.", "Write the name of the other one", "E1002");
                        if (_excluded.Any(e => e.Handler == handler && e.Other == other))
                            throw new CompileError(pos, $"'{name}' is named twice after 'excludes'.", "Remove one", "E1003");
                        _excluded.Add((handler, other, name, pos));
                        handler.Excludes.Add(other);
                        other.Excludes.Add(handler);
                    });
    }

    /// <summary>
    /// A part runs inside the handler that calls it, and that handler is what overlaps or not: <c>excludes</c> on a part, or naming
    /// one, is an error. After the roots are known.
    /// </summary>
    private void CheckExcludedParts()
    {
        static FunctionSymbol? Installed(FunctionSymbol f) => f.IsPart ? f.Roots.Where(r => r.IsInterrupt).OrderBy(r => r.Pos.Line).FirstOrDefault() : null;
        foreach (var (handler, other, name, pos) in _excluded)
        {
            if (Installed(handler) is { } root)
                throw new CompileError(pos, $"'{handler.Name}' is called by '{root.Name}'.", $"Write 'excludes' on '{root.Name}'", "E1004");
            if (Installed(other) is { } caller)
                throw new CompileError(pos, $"'{name}' is called by '{caller.Name}', so it is not a handler by itself.",
                    caller == handler ? "Remove it" : $"Write '{caller.Name}' in its place", "E1005");
        }
    }
}
