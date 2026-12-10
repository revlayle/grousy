namespace Grousy.Compiler.Syntax;

/// <summary>
/// The text of each file parsed on this thread, by path ("" for source given without one), so that an error made
/// at a place has a range (spec 13): the word or token that starts there. A compile runs on a thread of its own.
/// </summary>
internal static class SourceTexts
{
    [ThreadStatic] private static Dictionary<string, (string Text, List<int> LineStarts)>? _files;

    public static void Add(string? file, string text) => (_files ??= [])[file ?? ""] = (text, []);

    /// <summary>Where the word, number, literal or operator that starts at <paramref name="pos"/> ends (exclusive); null when the text is not known.</summary>
    public static SourcePos? WordEnd(SourcePos pos)
    {
        if (Find(pos) is not var (text, i)) return null;
        int j = i;
        char c = text[i];
        if (char.IsLetter(c) || c == '_')
            while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] == '_')) j++;
        else if (char.IsDigit(c) || c is '$' or '%')
            while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] is '_' or '$' or '%' or '.')) j++;
        else if (c is '"' or '\'')
        {
            j++;
            while (j < text.Length && text[j] != c && text[j] != '\n') j += text[j] == '\\' ? 2 : 1;
            if (j < text.Length && text[j] == c) j++;
        }
        else if ("+-*/<>=!&|^~".Contains(c))
            while (j < text.Length && "+-*/<>=!&|^~".Contains(text[j])) j++;
        else j++;
        return pos with { Column = pos.Column + Math.Min(j, text.Length) - i };
    }

    /// <summary>
    /// Where the text of <paramref name="pos"/>'s line ends (exclusive), before a comment that starts outside a string
    /// and without the spaces at its end; null when the text is not known.
    /// </summary>
    public static SourcePos? LineEnd(SourcePos pos)
    {
        if (Find(pos) is not var (text, i)) return null;
        int j = i;
        char quote = '\0';
        for (; j < text.Length && text[j] != '\n'; j++)
        {
            char c = text[j];
            if (quote != '\0') { if (c == '\\' && j + 1 < text.Length && text[j + 1] != '\n') j++; else if (c == quote) quote = '\0'; }
            else if (c is '"' or '\'') quote = c;
            else if (c == '/' && j + 1 < text.Length && text[j + 1] is '/' or '*') break;
        }
        while (j > i && char.IsWhiteSpace(text[j - 1])) j--;
        return pos with { Column = pos.Column + j - i };
    }

    /// <summary>The text of <paramref name="pos"/>'s file and the index of <paramref name="pos"/> in it; null when not known or not on a character of a line.</summary>
    private static (string Text, int Index)? Find(SourcePos pos)
    {
        if (_files is null || !_files.TryGetValue(pos.File ?? "", out var file) || pos.Line < 1) return null;
        var (text, starts) = file;
        if (starts.Count == 0)
        {
            starts.Add(0);
            for (int k = 0; k < text.Length; k++) if (text[k] == '\n') starts.Add(k + 1);
        }
        if (pos.Line > starts.Count) return null;
        int i = starts[pos.Line - 1] + pos.Column - 1;
        if (pos.Column < 1 || i >= text.Length || text[i] is '\n' or '\r') return null;
        return (text, i);
    }
}
