using System.Text;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Server;

/// <summary>What a name in the source is: the hover's Markdown, and where it is declared (file, start, end).</summary>
internal sealed record Declared(string Hover, string? File, SourcePos? Start, SourcePos? End)
{
    /// <summary>The doc comment's text, as hover shows it after the code; null when there is none.</summary>
    public string? Doc { get; init; }

    /// <summary>The code line hover starts with (a signature, a declaration), without its fence.</summary>
    public string Code => Hover.Split('\n')[1];
}

/// <summary>A function's signature for signature help: its text, each parameter's place in it and <c>@param</c> text, and its doc.</summary>
internal sealed record SignatureInfo(string Label, IReadOnlyList<(int Start, int End, string? Doc)> Parameters, string? Doc);

/// <summary>
/// Hover, go to definition and signature help (spec 13, M28b). The name under the cursor is read from the file's
/// current text, and found in a checked version of its program, by name: the latest when it found no error, else the
/// last that did, "where the name is still in it". So a file with an error still answers for what it had.
/// <paramref name="placements"/> are the build's names a program writes after <c>@</c> (spec 13).
/// </summary>
internal sealed partial class Navigator(Module module, IReadOnlyList<Module> modules, string text, string path, IReadOnlyList<Placement>? placements = null)
{
    private readonly List<Token> _tokens = Lexer.Tokenize(text, path, report: _ => { });

    /// <summary>What the name at the place is, or null when there is no name there or it is not found.</summary>
    public Declared? At(int line, int column)
    {
        int i = TokenAt(line, column);
        if (i < 0) return null;
        var name = _tokens[i];
        // '@ name': a region, overlay, bank or chr of the build's map.
        if (i > 0 && _tokens[i - 1].Kind == TokenKind.At && placements?.FirstOrDefault(pl => pl.Name == name.Text) is { } placement)
            return OfPlacement(placement);
        // import name, and import song1 @ level1: the module.
        if (i > 0 && (_tokens[i - 1].Kind == TokenKind.Import || _tokens[i - 1].Kind == TokenKind.At && Importing(i) is not null))
            return module.Imports.TryGetValue(name.Text, out var imported) ? OfModule(imported) : null;
        // An assembly label, '.name' with a space or nothing before the dot.
        if (i > 0 && _tokens[i - 1].Kind == TokenKind.Dot && !Attached(i - 1))
            return Label(name.Text, _tokens[i - 1].Start);
        var chain = Chain(i);
        // After 'excludes', a handler of the file or of a module: no local of the function hides it.
        return chain is null ? null : Resolve(chain, InExcludes(i) ? 0 : name.Start);
    }

    /// <summary>The name at the place, or null when there is none.</summary>
    public string? NameAt(int line, int column) => TokenAt(line, column) is var i and >= 0 ? _tokens[i].Text : null;

    /// <summary>Hover and go to definition of a placement name: its kind and range, at its place in the project file.</summary>
    private static Declared OfPlacement(Placement p) =>
        new($"```grousy\n@ {p.Name}\n```\n{p.Kind}, {p.Range}", p.Pos.File, p.Pos, p.Pos with { Column = p.Pos.Column + p.Range.Length + 2 });

    /// <summary>The function whose call the cursor is in, and the parameter it is at; null outside a call.</summary>
    public (SignatureInfo Signature, int Active)? Signature(int line, int column)
    {
        int offset = Offset(line, column);
        int depth = 0, commas = 0;
        for (int i = _tokens.Count - 1; i >= 0; i--)
        {
            var t = _tokens[i];
            if (t.Start >= offset) continue;
            switch (t.Kind)
            {
                case TokenKind.RParen or TokenKind.RBracket: depth++; break;
                case TokenKind.LBracket when depth > 0: depth--; break;
                case TokenKind.LParen when depth > 0: depth--; break;
                case TokenKind.Comma when depth == 0: commas++; break;
                case TokenKind.LBrace or TokenKind.RBrace or TokenKind.LBracket: return null;
                case TokenKind.LParen:
                    if (i == 0 || _tokens[i - 1].Kind != TokenKind.Identifier) return null;
                    var chain = Chain(i - 1);
                    var found = chain is null ? null : Find(chain, _tokens[i - 1].Start);
                    return found switch
                    {
                        FunctionSymbol f when f.Declaration is { } d => (SignatureOf(d, f), commas),
                        ConstFnSymbol c => (SignatureOf(c.Declaration, null), commas),
                        _ => null,
                    };
            }
        }
        return null;
    }

    // ---------- The name under the cursor ----------

    private int TokenAt(int line, int column)
    {
        for (int i = 0; i < _tokens.Count; i++)
        {
            var t = _tokens[i];
            if (t.Kind == TokenKind.Identifier && t.Pos.Line == line && t.Pos.Column <= column && column <= t.EndPos.Column) return i;
        }
        return -1;
    }

    private int Offset(int line, int column)
    {
        int offset = 0;
        for (int l = 1; l < line && offset >= 0; l++) offset = text.IndexOf('\n', offset) is var n and >= 0 ? n + 1 : -1;
        return offset < 0 ? text.Length : Math.Min(text.Length, offset + column - 1);
    }

    /// <summary>The token at <paramref name="i"/> touches the one before it.</summary>
    private bool Attached(int i) => i > 0 && _tokens[i - 1].End == _tokens[i].Start;

    /// <summary>
    /// The names of <c>a.b[i].c</c> up to the one at <paramref name="last"/>, with "[]" for each index: read back
    /// while the tokens touch. Null when the chain starts at something other than a name (<c>f().x</c>).
    /// </summary>
    private List<string>? Chain(int last)
    {
        var parts = new List<string> { _tokens[last].Text };
        int i = last;
        while (i > 0 && _tokens[i - 1].Kind == TokenKind.Dot && Attached(i - 1) && Attached(i))
        {
            int j = i - 2;
            while (j >= 0 && _tokens[j].Kind == TokenKind.RBracket)
            {
                int depth = 0;
                for (; j >= 0; j--)
                {
                    if (_tokens[j].Kind == TokenKind.RBracket) depth++;
                    else if (_tokens[j].Kind == TokenKind.LBracket && --depth == 0) break;
                }
                parts.Insert(0, "[]");
                j--;
            }
            if (j < 0 || _tokens[j].Kind != TokenKind.Identifier) return null;
            parts.Insert(0, _tokens[j].Text);
            i = j;
        }
        return parts;
    }

    // ---------- Finding the name in the checked program ----------

    /// <summary>A struct field, with the struct it is in.</summary>
    private sealed record Field(StructSymbol Struct, StructField Value);
    /// <summary>A local, a parameter or a for variable, with the function it is in and its declaration.</summary>
    private sealed record Local(FnDecl Function, Node Declaration, string Name, GrousyType? Type, Expr? Constant);

    private Declared? Resolve(List<string> chain, int offset) => Find(chain, offset) switch
    {
        null => null,
        Module m => OfModule(m),
        var found => Describe(found),
    };

    /// <summary>What the chain names: a <see cref="Symbol"/>, a <see cref="Module"/>, a <see cref="Field"/> or a <see cref="Local"/>.</summary>
    private object? Find(List<string> chain, int offset)
    {
        object? current = FindName(chain[0], offset);
        foreach (string part in chain.Skip(1))
        {
            if (current is Module m)
            {
                current = m.Syntax.PrivateNames.Contains(part) ? null : m.Scope.GetValueOrDefault(part);
                continue;
            }
            var type = TypeOf(current);
            if (part == "[]") current = type is { IsArray: true } || type is { IsPointer: true } ? new Element(type.Element!) : null;
            else current = type is { IsStruct: true } && type.Struct!.Field(part) is { } f ? new Field(type.Struct, f) : null;
            if (current is null) return null;
        }
        return current is Element ? null : current;
    }

    /// <summary>An element of an array or pointer in the middle of a chain: only its type matters.</summary>
    private sealed record Element(GrousyType Type);

    private static GrousyType? TypeOf(object? found) => found switch
    {
        VariableSymbol v => v.Type,
        ConstSymbol c => c.Type,
        Field f => f.Value.Type,
        Local l => l.Type,
        Element e => e.Type,
        _ => null,
    };

    private object? FindName(string name, int offset)
    {
        if (FunctionAt(offset) is { } fn && LocalIn(fn, name, offset) is { } local) return local;
        if (module.Scope.TryGetValue(name, out var symbol)) return symbol is ErrorSymbol ? null : symbol;
        return module.Imports.GetValueOrDefault(name);
    }

    /// <summary>The checked function the offset of the current text is in, found by its name.</summary>
    private FnDecl? FunctionAt(int offset)
    {
        string? name = null;
        int depth = 0;
        // The last 'fn name' at the top level before the offset, if the offset is inside its braces.
        for (int i = 0; i < _tokens.Count && _tokens[i].Start < offset; i++)
        {
            var t = _tokens[i];
            if (t.Kind == TokenKind.LBrace) depth++;
            else if (t.Kind == TokenKind.RBrace) { if (--depth == 0) name = null; }
            else if (t.Kind == TokenKind.Fn && depth == 0 && i + 1 < _tokens.Count && _tokens[i + 1].Kind == TokenKind.Identifier) name = _tokens[i + 1].Text;
        }
        return name is null ? null : module.Syntax.Functions.Concat(module.Syntax.ConstFns).FirstOrDefault(f => f.Name == name);
    }

    /// <summary>
    /// A parameter, local, local constant or <c>for</c> variable of <paramref name="fn"/>: the last declared on a line
    /// before the cursor's, else the first (a name may be declared again in another block).
    /// </summary>
    private static Local? LocalIn(FnDecl fn, string name, int offset)
    {
        var found = new List<Local>();
        for (int p = 0; p < fn.Parameters.Count; p++)
            if (fn.Parameters[p].Name == name)
                found.Add(new Local(fn, fn.Parameters[p], name, fn.Symbol?.Parameters.ElementAtOrDefault(p)?.Type ?? null, null));
        foreach (var node in fn.Body.Descendants())
        {
            switch (node)
            {
                case VarDecl v when v.Name == name: found.Add(new Local(fn, v, name, v.Symbol?.Type, null)); break;
                case ConstDecl c when c.Name == name: found.Add(new Local(fn, c, name, c.Value.Type, c.Value)); break;
                case ForStmt f when f.Variable == name: found.Add(new Local(fn, f, name, f.Symbol?.Type, null)); break;
            }
        }
        return found.LastOrDefault(l => l.Declaration.Span.Start <= offset) ?? found.FirstOrDefault();
    }

    private Declared? Label(string name, int offset)
    {
        string bare = name.TrimStart('.');
        var label = Parser.Parse(text, path, new ErrorList()).Functions.SelectMany(f => f.Body.Descendants())
            .OfType<AsmLabel>().FirstOrDefault(l => l.Name.TrimStart('.') == bare);
        return label is null ? null : new Declared($"```grousy\n.{bare}\n```\nAn assembly label.", path, label.Pos, label.Pos with { Column = label.Pos.Column + bare.Length + 1 });
    }

    /// <summary>The file a top-level symbol is declared in.</summary>
    private Module OwnerOf(Symbol s) => s.Module ?? (module.Scope.Values.Contains(s) ? module : modules.FirstOrDefault(m => m.Scope.Values.Contains(s))) ?? module;

    // ---------- What hover shows ----------

    private static string Code(string code) => $"```grousy\n{code}\n```";

    private static Declared OfModule(Module m)
    {
        var hover = new StringBuilder(Code($"import {m.Name}"));
        if (m.Syntax.ModuleDoc is { } doc) hover.Append("\n\n").Append(doc.Text.Trim());
        return new Declared(hover.ToString(), m.Path, new SourcePos(1, 1), new SourcePos(1, 1)) { Doc = m.Syntax.ModuleDoc?.Text.Trim() };
    }

    private Declared? Describe(object found)
    {
        switch (found)
        {
            case FunctionSymbol { Declaration: { } d } f:
                return Decl(d, Code(SignatureText(d, OwnerOf(f))), FunctionDoc(d.Doc), OwnerOf(f));
            case ConstFnSymbol c:
                return Decl(c.Declaration, Code(SignatureText(c.Declaration, OwnerOf(c))), FunctionDoc(c.Declaration.Doc), OwnerOf(c));
            case VariableSymbol v when OwnerOf(v).Syntax.Globals.FirstOrDefault(g => g.Symbol == v) is { } g:
                return Decl(g, Code(VariableText(g, v.Type, v)), g.Doc?.Text, OwnerOf(v));
            case ConstSymbol c:
                return ConstantOf(c);
            case StructSymbol s:
                return Decl(s.Declaration, Code($"struct {s.Name}") + $"\n\n{s.Size} bytes: " +
                    string.Join(", ", s.Fields.Select(f => $"`{f.Name}: {f.Type}`")), s.Declaration.Doc?.Text, OwnerOf(s));
            case EncodingSymbol e:
                return Decl(e.Declaration, Code($"encoding {e.Name}"), e.Declaration.Doc?.Text, OwnerOf(e));
            case Field f:
                var field = f.Struct.Declaration.Fields.FirstOrDefault(x => x.Name == f.Value.Name);
                return At(OwnerOf(f.Struct), Code($"{f.Value.Name}: {f.Value.Type}") + $"\n\nAt offset {f.Value.Offset} in struct `{f.Struct.Name}`.",
                    field?.Doc?.Text, f.Value.Pos, f.Value.Name.Length);
            case Local l:
                return OfLocal(l);
            default:
                return null;
        }
    }

    private Declared ConstantOf(ConstSymbol c)
    {
        var owner = OwnerOf(c);
        string type = c.Type.Kind == TypeKind.IntLiteral ? "" : $": {c.Type}";
        string hover = Code($"const {c.Name}{type} = {ValueText(c)}");
        if (owner.Syntax.Consts.FirstOrDefault(x => x.Name == c.Name) is { } decl) return Decl(decl, hover, decl.Doc?.Text, owner);
        if (owner.Syntax.Header?.Parameters.FirstOrDefault(p => p.Name == c.Name) is { } param)
            return At(owner, hover + "\n\nA module parameter: `import " + owner.Name + $"({c.Name} = ...)` sets it.", null, param.Pos, c.Name.Length);
        return new Declared(hover, null, null, null);
    }

    private static string ValueText(ConstSymbol c)
    {
        if (c.Real is { } real) return real.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (c.Type.Kind == TypeKind.Bool) return c.Value != 0 ? "true" : "false";
        return c.Value is > 9 or < -9 ? $"{c.Value} (${(c.Value < 0 ? c.Value & 0xFFFF : c.Value):X})" : c.Value.ToString();
    }

    private Declared OfLocal(Local l)
    {
        switch (l.Declaration)
        {
            case ParamSyntax p:
                string? doc = l.Function.Doc?.Param(p.Name);
                string usingText = p.UsingRegister is { } r ? $" using {r}" : "";
                return At(module, Code($"{p.Name}: {(object?)l.Type ?? p.Type}{usingText}") + $"\n\nA parameter of `{l.Function.Name}`.", doc, p.Pos, p.Name.Length);
            case VarDecl v:
                return Decl(v, Code(VariableText(v, l.Type, v.Symbol)), v.Doc?.Text);
            case ConstDecl c:
                string value = c.Value.ConstValue is { } n ? $" = {n}" : "";
                string type = c.Value.Type.Kind is TypeKind.IntLiteral or TypeKind.Error ? "" : $": {c.Value.Type}";
                return Decl(c, Code($"const {c.Name}{type}{value}"), c.Doc?.Text);
            case ForStmt f:
                return At(module, Code($"{f.Variable}: {(object?)l.Type ?? "u8"}") + $"\n\nThe loop variable of `for {f.Variable} in {f.RangeText}`.", null, f.VariablePos, l.Name.Length);
            default:
                return new Declared(Code(l.Name), null, null, null);
        }
    }

    /// <summary>A variable's declaration: its kind, type and placement as the source fixes it (spec 13: its address or its place).</summary>
    private static string VariableText(VarDecl decl, GrousyType? type, VariableSymbol? symbol)
    {
        var words = new List<string>();
        if (decl.IsVolatile) words.Add("volatile");
        if (decl.IsNoinit) words.Add("noinit");
        if (decl.IsIndexed) words.Add("indexed");
        else if (decl.IsLinear) words.Add("linear");
        words.Add(decl.IsData ? "data" : "var");
        string text = $"{string.Join(" ", words)} {decl.Name}: {(object?)type ?? "?"}";
        if (symbol?.FixedAddress is { } address) text += $" @ ${address:X4}";
        else if (symbol?.Region is { } region) text += $" @ {region}";
        else if (decl.Placement.Kind == PlacementKind.ZeroPage) text += " @ zp";
        return text;
    }

    /// <summary>A function's signature as its source writes it: from its first word to its body, on one line.</summary>
    private string SignatureText(FnDecl d, Module? owner)
    {
        string source = (owner ?? module).Source;
        int start = d.Span.Length > 0 ? d.Span.Start : 0;
        int end = start;
        int depth = 0;
        for (; end < source.Length; end++)
        {
            char ch = source[end];
            if (ch == '(') depth++;
            else if (ch == ')') depth--;
            else if (ch == '{' && depth == 0) break;
            else if (ch == '\n' && depth == 0) break;
            else if (ch == '/' && end + 1 < source.Length && source[end + 1] == '/' && depth == 0) break;
        }
        var lines = source[start..end].Split('\n').Select(l => l.IndexOf("//") is var c and >= 0 ? l[..c] : l);
        return string.Join(" ", string.Join(" ", lines).Split((char[])[' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries));
    }

    private static string? FunctionDoc(DocComment? doc)
    {
        if (doc is null) return null;
        var text = new StringBuilder(doc.Description);
        foreach (var tag in doc.Tags)
        {
            if (tag.Name == "param" && tag.Argument is not null) text.Append($"\n\n*@param* `{tag.Argument}` — {tag.Text}");
            else if (tag.Name == "returns") text.Append($"\n\n*@returns* — {tag.Text}");
        }
        return text.ToString().Trim();
    }

    private SignatureInfo SignatureOf(FnDecl d, FunctionSymbol? f)
    {
        var label = new StringBuilder(d.Name).Append('(');
        var parameters = new List<(int, int, string?)>();
        for (int i = 0; i < d.Parameters.Count; i++)
        {
            var p = d.Parameters[i];
            if (i > 0) label.Append(", ");
            int start = label.Length;
            object type = (object?)f?.Parameters.ElementAtOrDefault(i)?.Type ?? p.Type;
            label.Append(p.FixedValue is not null ? $"{p.UsingRegister}" : $"{p.Name}: {type}");
            if (p.FixedValue is null && p.UsingRegister is { } r) label.Append($" using {r}");
            parameters.Add((start, label.Length, d.Doc?.Param(p.Name)));
        }
        label.Append(')');
        if (d.Never is not null) label.Append(" -> never");
        else if (f is { ReturnType.Kind: not TypeKind.Void }) label.Append($" -> {f.ReturnType}");
        else if (f is null && d.ReturnType is not null) label.Append($" -> {d.ReturnType}");
        return new SignatureInfo(label.ToString(), parameters, d.Doc?.Description);
    }

    /// <param name="owner">The module the declaration is in; null for this file.</param>
    private Declared Decl(Node decl, string code, string? doc, Module? owner = null)
    {
        var name = decl.NameToken;
        return Make(owner ?? module, code, doc, name?.Pos ?? decl.Pos, name?.EndPos ?? decl.Pos);
    }

    private Declared At(Module? owner, string code, string? doc, SourcePos pos, int length) =>
        Make(owner ?? module, code, doc, pos, pos with { Column = pos.Column + length });

    private static Declared Make(Module owner, string code, string? doc, SourcePos start, SourcePos end) =>
        new(string.IsNullOrWhiteSpace(doc) ? code : code + "\n\n" + doc.Trim(), owner.Path ?? start.File, start, end) { Doc = string.IsNullOrWhiteSpace(doc) ? null : doc.Trim() };
}
