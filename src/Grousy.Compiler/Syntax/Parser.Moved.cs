using System.Text;
using Grousy.Compiler.Projects;

namespace Grousy.Compiler.Syntax;

/// <summary>
/// The <c>memory</c> block, its <c>cartridge</c> line and <c>default target</c>, which the language no longer has
/// (decision 2026-12-14, "Project files"): a build's map, board and target are in the project file. A source that
/// still has one gets an error that says to move it there, with the build's JSON for it where the lines read simply.
/// </summary>
internal sealed partial class Parser
{
    /// <summary>
    /// Reads a memory block to its closing '}' and gives the error that says to move it to the project file. The names
    /// its lines declare (regions, overlays, ...) become broken names of <paramref name="file"/>, so that each
    /// <c>@ name</c> adds no error of its own (spec 13).
    /// </summary>
    private CompileError MovedMemoryBlock(FileDeclarations file)
    {
        var start = Advance();
        SkipBreaksBeforeBrace();
        Advance();   // '{' (IsMemoryBlock saw it)
        var lines = new List<List<Token>>();
        var line = new List<Token>();
        int depth = 1;
        while (!At(TokenKind.Eof))
        {
            var t = Advance();
            if (t.Kind == TokenKind.LBrace) depth++;
            else if (t.Kind == TokenKind.RBrace && --depth == 0) break;
            if (t.Kind is TokenKind.Newline or TokenKind.Semicolon) EndLine();
            else
            {
                line.Add(t);
                // The lexer ends no statement after the keyword 'volatile'.
                if (t.Kind == TokenKind.Volatile) EndLine();
            }
        }
        EndLine();
        string fix = MemoryJson(lines) is { } json
            ? $"Move it to the build in {Project.FileName}: {json}"
            : $"Move its ranges to the build's \"memory\" in {Project.FileName}";
        return new CompileError(start, "The memory map is given in the project file now, not in a memory block.", fix, "E0821");

        void EndLine()
        {
            if (line.Count >= 2 && KindOf(line[^2]) is { } kind && kind.HasName() && line[^1].Kind == TokenKind.Identifier)
                file.BrokenNames.Add((line[^1].Text, line[^1].Pos));
            if (line.Count > 0) lines.Add(line);
            line = [];
        }
    }

    /// <summary>Reads <c>default target name</c> and gives the error that says to move it to the project file.</summary>
    private CompileError MovedDefaultTarget()
    {
        var word = Advance();
        Advance();
        string? name = At(TokenKind.Identifier) ? Current.Text : null;
        string main = Path.GetFileName(word.Pos.File ?? "main.grousy");
        string fix = name is null
            ? $"Move the target to a build in {Project.FileName}"
            : $"Move it to a build in {Project.FileName}: \"builds\": {{ \"{name}\": {{ \"target\": \"{name}\", \"main\": \"{main}\" }} }}";
        return new CompileError(word, "The target is given in the project file now, not with 'default target'.", fix, "E0822");
    }

    /// <summary>The fields of each kind in a build's <c>memory</c> (spec 8.4).</summary>
    private static string FieldOf(MemoryKind kind) => kind switch
    {
        MemoryKind.Region => "regions",
        MemoryKind.Overlay => "overlays",
        MemoryKind.Bank => "banks",
        _ => kind.Word(),
    };

    /// <summary>
    /// The build's <c>"memory"</c> (and <c>"cartridge"</c>) for a memory block's lines, each <c>first..=last kind [name]</c>
    /// or <c>cartridge board option...</c>; null when a line is not one of those.
    /// </summary>
    private string? MemoryJson(List<List<Token>> lines)
    {
        var fields = new List<(string Field, bool Named, List<string> Items)>();
        string? cartridge = null;
        foreach (var line in lines)
        {
            if (Word.Is(line[0], Word.Cartridge) && line.Count >= 2 && line.Skip(1).All(t => t.Kind == TokenKind.Identifier))
            {
                var options = line.Skip(2).Select(t => Quote(t.Text)).ToList();
                cartridge = $"\"cartridge\": {{ \"board\": {Quote(line[1].Text)}" + (options.Count > 0 ? $", \"options\": [ {string.Join(", ", options)} ]" : "") + " }";
                continue;
            }
            int dots = line.FindIndex(t => t.Kind == TokenKind.DotDotEq);
            if (dots <= 0) return null;
            int kindAt = KindOf(line[^1]) is { } k && !k.HasName() ? line.Count - 1
                : line.Count >= 2 && KindOf(line[^2]) is { } n && n.HasName() && line[^1].Kind == TokenKind.Identifier ? line.Count - 2 : -1;
            if (kindAt <= dots + 1) return null;
            var kind = KindOf(line[kindAt])!.Value;
            string range = Quote($"{Text(line, 0, dots - 1)}..={Text(line, dots + 1, kindAt - 1)}");
            string field = FieldOf(kind);
            var entry = fields.FirstOrDefault(f => f.Field == field);
            if (entry.Field is null) fields.Add(entry = (field, kind.HasName(), []));
            entry.Items.Add(kind.HasName() ? $"{Quote(line[^1].Text)}: {range}" : range);
        }
        var json = new StringBuilder();
        if (fields.Count > 0)
            json.Append("\"memory\": { ").AppendJoin(", ", fields.Select(f => f.Named
                ? $"\"{f.Field}\": {{ {string.Join(", ", f.Items)} }}"
                : $"\"{f.Field}\": [ {string.Join(", ", f.Items)} ]")).Append(" }");
        if (cartridge is not null) json.Append(fields.Count > 0 ? ", " : "").Append(cartridge);
        return json.Length == 0 ? null : json.ToString();
    }

    private static MemoryKind? KindOf(Token t) => t.Kind is TokenKind.Identifier or TokenKind.Volatile ? MemoryKinds.Named(t.Text) : null;

    /// <summary>The source text from token <paramref name="first"/> to token <paramref name="last"/> of a line.</summary>
    private string Text(List<Token> line, int first, int last) => _source[line[first].Start..line[last].End];

    private static string Quote(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
