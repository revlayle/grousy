using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Server;

/// <summary>
/// An item of the completion list: the name, its kind as the Language Server Protocol numbers them, its type or
/// signature, and the first line of its doc comment.
/// </summary>
internal sealed record CompletionEntry(string Label, int Kind, string? Detail, string? Doc);

/// <summary>
/// Completion, the cheap version (spec 13, M28c): from a checked version of the program and the tokens before the
/// cursor, with no parsing of the half-written statement. Names in scope; a module's public names after
/// <c>module.</c>; a struct's fields after <c>name.</c>. Nothing after any other expression, inside <c>asm</c>, in a
/// comment or a string, or where a new name is being declared.
/// </summary>
internal sealed partial class Navigator
{
    // The kinds of completion items (LSP CompletionItemKind).
    private const int FunctionKind = 3, FieldKind = 5, VariableKind = 6, ModuleKind = 9, ValueKind = 12, ConstantKind = 21, StructKind = 22;

    /// <summary>
    /// The names to offer at the place: an empty list where nothing fits, null when the name before a dot is not in
    /// this checked version (an older one may have it).
    /// </summary>
    public IReadOnlyList<CompletionEntry>? Complete(int line, int column)
    {
        int offset = Offset(line, column);
        if (InCommentOrString(offset) || InAsm(offset)) return [];
        // The token before the name being typed, if any.
        int before = _tokens.FindLastIndex(t => t.Start < offset);
        if (before >= 0 && _tokens[before].Kind == TokenKind.Identifier && _tokens[before].End >= offset) before--;
        if (before < 0) return InScope(offset);
        var t = _tokens[before];
        if (t.Kind == TokenKind.Dot) return AfterDot(before);
        // After '@': the build's region, overlay, bank and chr names (spec 13).
        if (t.Kind == TokenKind.At)
            return [.. (placements ?? []).Select(p => new CompletionEntry(p.Name, ValueKind, $"{p.Kind}, {p.Range}", null)).OrderBy(e => e.Label, StringComparer.Ordinal)];
        // A new name is declared here: nothing in scope is what is wanted.
        if (t.Kind is TokenKind.Fn or TokenKind.Var or TokenKind.Const or TokenKind.Data or TokenKind.Struct or TokenKind.For
            or TokenKind.Import or TokenKind.Module) return [];
        return InScope(offset);
    }

    /// <summary>After <c>name.</c> or <c>a.b.</c>: a module's public names, or the fields of a struct or of the struct a pointer points to.</summary>
    private List<CompletionEntry>? AfterDot(int dot)
    {
        // '.label' with a space before it, or a dot after anything but a name (enemies[i]., f().): nothing.
        if (!Attached(dot) || _tokens[dot - 1].Kind != TokenKind.Identifier) return [];
        var chain = Chain(dot - 1);
        if (chain is null || chain.Contains("[]")) return [];
        var found = Find(chain, _tokens[dot - 1].Start);
        if (found is null) return null;
        if (found is Module m)
            return m.Scope.Where(s => s.Value is not ErrorSymbol && !m.Syntax.PrivateNames.Contains(s.Key))
                .Select(s => Entry(s.Key, s.Value)).OrderBy(e => e.Label, StringComparer.Ordinal).ToList();
        var type = TypeOf(found);
        if (type is { IsPointer: true, Element.IsStruct: true }) type = type.Element;
        if (type is not { IsStruct: true }) return [];
        return [.. type.Struct!.Fields.Select(f => Entry(f.Name, FieldKind, Describe(new Field(type.Struct, f))))];
    }

    /// <summary>
    /// The names in scope at the offset: the parameters, <c>for</c> variables and locals of the function the cursor
    /// is in, declared above it; the file's top-level names; its imported modules. A local hides a global of its name.
    /// </summary>
    private List<CompletionEntry> InScope(int offset)
    {
        var entries = new Dictionary<string, CompletionEntry>(StringComparer.Ordinal);
        if (FunctionAt(offset) is { } fn)
            foreach (var local in LocalsBefore(fn, offset))
                entries[local.Name] = Entry(local.Name, local.Declaration is ConstDecl ? ConstantKind : VariableKind, OfLocal(local));
        foreach (var (name, symbol) in module.Scope)
            if (symbol is not ErrorSymbol) entries.TryAdd(name, Entry(name, symbol));
        foreach (var (name, imported) in module.Imports)
            entries.TryAdd(name, Entry(name, ModuleKind, OfModule(imported)));
        return [.. entries.Values.OrderBy(e => e.Label, StringComparer.Ordinal)];
    }

    /// <summary>
    /// The parameters of <paramref name="fn"/>, then its locals and local constants declared before the offset, and
    /// the variables of the <c>for</c> loops the offset is in, in source order (so a later one of a name wins).
    /// </summary>
    private static IEnumerable<Local> LocalsBefore(FnDecl fn, int offset)
    {
        for (int p = 0; p < fn.Parameters.Count; p++)
            yield return new Local(fn, fn.Parameters[p], fn.Parameters[p].Name, fn.Symbol?.Parameters.ElementAtOrDefault(p)?.Type, null);
        foreach (var node in fn.Body.Descendants().Where(n => n.Span.Start < offset).OrderBy(n => n.Span.Start))
        {
            switch (node)
            {
                case VarDecl v: yield return new Local(fn, v, v.Name, v.Symbol?.Type, null); break;
                case ConstDecl c: yield return new Local(fn, c, c.Name, c.Value.Type, c.Value); break;
                case ForStmt { Variable: not null } f when offset < f.Span.End: yield return new Local(fn, f, f.Variable!, f.Symbol?.Type, null); break;
            }
        }
    }

    private CompletionEntry Entry(string name, Symbol symbol) => Entry(name, symbol switch
    {
        FunctionSymbol or ConstFnSymbol => FunctionKind,
        ConstSymbol => ConstantKind,
        StructSymbol => StructKind,
        EncodingSymbol => ValueKind,
        _ => VariableKind,
    }, Describe(symbol));

    /// <summary>An item with hover's code line as its detail and its doc comment's first line.</summary>
    private static CompletionEntry Entry(string name, int kind, Declared? declared)
    {
        string? doc = declared?.Doc?.Split('\n')[0].Trim();
        // A function's doc with no description starts with its tags: no first line to show.
        if (doc is not null && (doc.Length == 0 || doc.StartsWith("*@", StringComparison.Ordinal))) doc = null;
        return new CompletionEntry(name, kind, declared?.Code, doc);
    }

    /// <summary>The offset is inside a comment, or inside a string or character literal.</summary>
    private bool InCommentOrString(int offset)
    {
        int last = _tokens.FindLastIndex(t => t.Start < offset);
        if (last >= 0 && _tokens[last].Kind is TokenKind.String or TokenKind.Char && offset < _tokens[last].End) return true;
        // A literal not closed on its line is an error token from the quote to the end of the line.
        if (last >= 0 && _tokens[last] is { Kind: TokenKind.Error } error && text[error.Start] is '"' or '\'' && offset <= error.End) return true;
        // Between tokens there is only space and comments.
        int from = last >= 0 ? Math.Min(_tokens[last].End, offset) : 0;
        string gap = text[from..offset];
        int line = gap.LastIndexOf("//", StringComparison.Ordinal);
        if (line >= 0 && gap.IndexOf('\n', line) < 0) return true;
        int block = gap.LastIndexOf("/*", StringComparison.Ordinal);
        return block >= 0 && gap.IndexOf("*/", block, StringComparison.Ordinal) < 0;
    }

    /// <summary>The offset is inside the braces of an <c>asm { }</c> block or an <c>asm fn</c>'s body.</summary>
    private bool InAsm(int offset)
    {
        int depth = 0, asmDepth = -1;
        bool asmNext = false;
        for (int i = 0; i < _tokens.Count && _tokens[i].Start < offset; i++)
        {
            switch (_tokens[i].Kind)
            {
                case TokenKind.Asm: asmNext = true; break;
                case TokenKind.LBrace:
                    depth++;
                    if (asmNext && asmDepth < 0) asmDepth = depth;
                    asmNext = false;
                    break;
                case TokenKind.RBrace:
                    if (depth == asmDepth) asmDepth = -1;
                    depth--;
                    break;
            }
        }
        return asmDepth >= 0;
    }
}
