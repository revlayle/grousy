namespace Grousy.Compiler.Syntax;

/// <summary>
/// A doc comment (spec 2): the <c>///</c> lines before a declaration, or the <c>//!</c> lines at the top of a
/// file. Its text is Markdown: the description, then any tags (<c>@param name text</c>, <c>@returns text</c>), each
/// starting a line and running to the next tag or the end of the comment. Kept for the language server (M28).
/// </summary>
internal sealed class DocComment
{
    /// <param name="lines">Each line's text, without the slashes and one space after them, and where that text starts.</param>
    public DocComment(IReadOnlyList<(string Text, SourcePos Pos)> lines)
    {
        Text = string.Join("\n", lines.Select(l => l.Text));
        Pos = lines[0].Pos;
        var description = new List<string>();
        DocTag? tag = null;
        var tags = new List<DocTag>();
        foreach (var (text, pos) in lines)
        {
            string trimmed = text.TrimStart();
            if (trimmed.Length > 1 && trimmed[0] == '@' && char.IsLetter(trimmed[1]))
            {
                int at = text.Length - trimmed.Length;
                int end = 1;
                while (end < trimmed.Length && char.IsLetter(trimmed[end])) end++;
                string name = trimmed[1..end], rest = trimmed[end..].TrimStart();
                string? argument = null;
                int tagEnd = at + end;
                if (name == "param")
                {
                    int word = 0;
                    while (word < rest.Length && (char.IsLetterOrDigit(rest[word]) || rest[word] == '_')) word++;
                    argument = word > 0 ? rest[..word] : null;
                    if (word > 0) tagEnd = at + trimmed.Length - rest.Length + word;
                    rest = rest[word..].TrimStart();
                }
                tag = new DocTag(name, argument, rest, pos with { Column = pos.Column + at }, pos with { Column = pos.Column + tagEnd });
                tags.Add(tag);
            }
            else if (tag is not null) tag.Text = tag.Text.Length == 0 ? trimmed : tag.Text + "\n" + text;
            else description.Add(text);
        }
        Description = string.Join("\n", description).Trim();
        Tags = tags;
    }

    /// <summary>The whole comment, its lines joined with line breaks.</summary>
    public string Text { get; }
    /// <summary>Where the first line's text starts.</summary>
    public SourcePos Pos { get; }
    /// <summary>The text before the first tag.</summary>
    public string Description { get; }
    /// <summary>The tags, in order, known or not.</summary>
    public IReadOnlyList<DocTag> Tags { get; }

    /// <summary>The text of <c>@param <paramref name="name"/></c>, or null.</summary>
    public string? Param(string name) => Tags.FirstOrDefault(t => t.Name == "param" && t.Argument == name)?.Text;

    /// <summary>The text of <c>@returns</c>, or null.</summary>
    public string? Returns => Tags.FirstOrDefault(t => t.Name == "returns")?.Text;

    public override string ToString() => Text;
}

/// <summary>One tag of a <see cref="DocComment"/>: <c>@name</c> (without the '@') at <see cref="Pos"/>, the parameter an <c>@param</c> names, and its text.</summary>
internal sealed class DocTag(string name, string? argument, string text, SourcePos pos, SourcePos end)
{
    public string Name { get; } = name;
    /// <summary>For <c>@param</c>, the parameter's name; null when none is written.</summary>
    public string? Argument { get; } = argument;
    public string Text { get; internal set; } = text;
    /// <summary>Where the '@' is.</summary>
    public SourcePos Pos { get; } = pos;
    /// <summary>Where the tag ends (exclusive): after its name, or after the parameter an <c>@param</c> names.</summary>
    public SourcePos End { get; } = end;
}
