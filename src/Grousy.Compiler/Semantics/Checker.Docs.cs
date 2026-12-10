using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Semantics;

/// <summary>Warnings for the tags of doc comments (spec 2): the tags a comment cannot have, and the names an <c>@param</c> gets wrong.</summary>
public sealed partial class Checker
{
    /// <summary>The tags a doc comment knows (spec 2).</summary>
    private static readonly string[] DocTags = ["param", "returns"];

    /// <summary>Warns about the tags of every doc comment in <paramref name="syntax"/>: the module's, each declaration's, each field's and each local's.</summary>
    private static void WarnDocTags(ProgramSyntax syntax, Action<SourcePos, string, string?, string> warn)
    {
        WarnTags(syntax.ModuleDoc, null, warn);
        foreach (var c in syntax.Consts) WarnTags(c.Doc, null, warn);
        foreach (var g in syntax.Globals) WarnTags(g.Doc, null, warn);
        foreach (var e in syntax.Encodings) WarnTags(e.Doc, null, warn);
        foreach (var s in syntax.Structs)
        {
            WarnTags(s.Doc, null, warn);
            foreach (var field in s.Fields) WarnTags(field.Doc, null, warn);
        }
        foreach (var f in syntax.Functions.Concat(syntax.ConstFns))
        {
            WarnTags(f.Doc, f, warn);
            foreach (var local in f.Body.Descendants())
                WarnTags(local switch { VarDecl v => v.Doc, ConstDecl c => c.Doc, _ => null }, null, warn);
        }
    }

    /// <summary>Warns about the tags of <paramref name="doc"/>, the comment of <paramref name="function"/> or, when that is null, of something else.</summary>
    private static void WarnTags(DocComment? doc, FnDecl? function, Action<SourcePos, string, string?, string> warn)
    {
        if (doc is null) return;
        var named = new HashSet<string>();
        foreach (var tag in doc.Tags)
        {
            if (!DocTags.Contains(tag.Name))
                warn(tag.Pos, $"'@{tag.Name}' is not a doc comment tag.", "Use @param or @returns, or write the text without '@'", "W0001");
            else if (function is null)
                warn(tag.Pos, $"'@{tag.Name}' documents a function, and this comment is not a function's.", "Remove the tag, or write its text without '@'", "W0002");
            else if (tag.Name == "returns" && function.ReturnType is null)
                warn(tag.Pos, $"'{function.Name}' returns nothing, so '@returns' documents nothing.", "Remove it", "W0003");
            else if (tag.Name == "param" && tag.Argument is null)
                warn(tag.Pos, "'@param' needs the name of a parameter.", "Write the name after '@param'", "W0004");
            else if (tag.Name == "param" && function.Parameters.All(p => p.Name != tag.Argument))
                warn(tag.Pos, $"'{function.Name}' has no parameter '{tag.Argument}'.", "Write the name of one of its parameters after '@param'", "W0005");
            else if (tag.Name == "param" && !named.Add(tag.Argument!))
                warn(tag.Pos, $"'@param {tag.Argument}' is written twice in the comment of '{function.Name}'.", "Remove one", "W0006");
        }
    }
}
