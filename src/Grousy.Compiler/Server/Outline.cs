using System.Text.Json.Nodes;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Server;

/// <summary>The document outline (spec 13, M28b): each declaration of a file, from its current text as far as it parses.</summary>
internal static class Outline
{
    // The Language Server Protocol's SymbolKind numbers.
    private const int Module = 2, Field = 8, Enum = 10, Function = 12, Variable = 13, Constant = 14, Struct = 23;

    public static JsonArray Of(string text, string path)
    {
        var syntax = Parser.Parse(text, path, new ErrorList());
        var symbols = new JsonArray();
        foreach (var node in syntax.Declarations)
        {
            var symbol = node switch
            {
                ModuleHeader h => Symbol(h.Name, Module, h, h.Pos, h.Name.Length),
                FnDecl f => Symbol(f.Name, Function, f),
                ConstDecl c => Symbol(c.Name, Constant, c),
                VarDecl v => Symbol(v.Name, v.IsData ? Constant : Variable, v),
                EncodingDecl e => Symbol(e.Name, Enum, e),
                StructDecl s => Symbol(s.Name, Struct, s, children: s.Fields.Select(f => Symbol(f.Name, Field, f, f.Pos, f.Name.Length))),
                _ => null,
            };
            if (symbol is not null) symbols.Add((JsonNode)symbol);
        }
        return symbols;
    }

    private static JsonObject Symbol(string name, int kind, Node node, SourcePos? namePos = null, int nameLength = 0, IEnumerable<JsonObject>? children = null)
    {
        var start = node.NameToken?.Pos ?? namePos ?? node.Pos;
        var end = node.NameToken?.EndPos ?? start with { Column = start.Column + nameLength };
        var symbol = new JsonObject
        {
            ["name"] = name,
            ["kind"] = kind,
            ["range"] = Lsp.Range(node.Pos, node.EndPos is { } e && (e.Line > end.Line || e.Line == end.Line && e.Column >= end.Column) ? e : end),
            ["selectionRange"] = Lsp.Range(start, end),
        };
        if (children is not null) symbol["children"] = new JsonArray([.. children]);
        return symbol;
    }
}
