using System.Text;
using System.Text.Json;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Projects;

internal enum JsonKind { Object, Array, String, Number, True, False, Null }

/// <summary>
/// A JSON value with its place in the file, for messages at the line and column of a field (spec 12.4). Read with
/// <see cref="Utf8JsonReader"/>, which gives offsets but no tree with positions.
/// </summary>
internal sealed class JsonValue(JsonKind kind, SourcePos pos)
{
    public JsonKind Kind { get; } = kind;
    /// <summary>Where the value starts: a string's opening quote.</summary>
    public SourcePos Pos { get; } = pos;
    /// <summary>A string's text; a number's as written.</summary>
    public string Text { get; init; } = "";
    /// <summary>An object's fields in the file's order, each with the place of its name.</summary>
    public List<(string Name, SourcePos NamePos, JsonValue Value)> Fields { get; } = [];
    public List<JsonValue> Items { get; } = [];

    /// <summary>What the value is, for messages: "a string", "an object".</summary>
    public string Describe => Kind switch
    {
        JsonKind.Object => "an object",
        JsonKind.Array => "a list",
        JsonKind.String => "a string",
        JsonKind.Number => "a number",
        JsonKind.Null => "null",
        _ => Kind.ToString().ToLowerInvariant(),
    };
}

/// <summary>Reads a JSON file with <c>//</c> and <c>/* */</c> comments into <see cref="JsonValue"/>s.</summary>
internal static class JsonTree
{
    /// <param name="holds">What the file holds, for the message about an empty one: "an object with 'builds'".</param>
    /// <exception cref="CompileError">The text is not JSON, or an object names a field twice.</exception>
    public static JsonValue Read(string text, string path, string holds)
    {
        string file = Path.GetFileName(path);
        var bytes = Encoding.UTF8.GetBytes(text);
        var lineStarts = new List<int> { 0 };
        for (int i = 0; i < bytes.Length; i++)
            if (bytes[i] == '\n') lineStarts.Add(i + 1);

        SourcePos At(long offset)
        {
            int line = lineStarts.BinarySearch((int)offset);
            if (line < 0) line = ~line - 1;
            // The column counts characters, not bytes: UTF-8's continuation bytes are 10xxxxxx.
            int column = 1;
            for (int i = lineStarts[line]; i < offset; i++)
                if ((bytes[i] & 0xC0) != 0x80) column++;
            return new SourcePos(line + 1, column, path);
        }

        if (string.IsNullOrWhiteSpace(text))
            throw new CompileError(new SourcePos(1, 1, path), $"{file} is empty.", $"Write {holds}", "E0770");
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip });
        try
        {
            reader.Read();
            var value = ReadValue(ref reader, At);
            if (reader.Read())
                throw new CompileError(At(reader.TokenStartIndex), $"{file} goes on after its object.", "Remove what follows the closing '}'", "E0771");
            return value;
        }
        catch (JsonException e)
        {
            // System.Text.Json counts lines and bytes from 0.
            var pos = new SourcePos((int)(e.LineNumber ?? 0) + 1, (int)(e.BytePositionInLine ?? 0) + 1, path);
            // The reader's text for a trailing comma ends with advice to change its options, which the user cannot do.
            // It gives the closing bracket's place; the error is at the comma before it.
            if (e.Message.Contains("trailing comma", StringComparison.Ordinal))
            {
                int comma = lineStarts[pos.Line - 1] + pos.Column - 2;
                while (comma > 0 && char.IsWhiteSpace((char)bytes[comma])) comma--;
                throw new CompileError(comma >= 0 && bytes[comma] == ',' ? At(comma) : pos, $"{file} has a comma after its last field or item, and JSON allows none there.", "Remove the comma", "E0823");
            }
            throw new CompileError(pos, $"{file} is not valid JSON: {Reason(e.Message)}.", "Check the JSON at this place: a missing comma, colon, quote or bracket", "E0772");
        }
    }

    /// <summary>The reader's reason without its own position, which the message gives as the line and column.</summary>
    private static string Reason(string message)
    {
        int cut = message.IndexOf(" LineNumber:", StringComparison.Ordinal);
        return (cut > 0 ? message[..cut] : message).TrimEnd('.', ' ');
    }

    private static JsonValue ReadValue(ref Utf8JsonReader reader, Func<long, SourcePos> at)
    {
        var pos = at(reader.TokenStartIndex);
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject:
            {
                var value = new JsonValue(JsonKind.Object, pos);
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    var namePos = at(reader.TokenStartIndex);
                    string name = reader.GetString()!;
                    if (value.Fields.Any(f => f.Name == name))
                        throw new CompileError(namePos, $"The field '{name}' is given twice in this object.", "Remove one of them", "E0773");
                    reader.Read();
                    value.Fields.Add((name, namePos, ReadValue(ref reader, at)));
                }
                return value;
            }
            case JsonTokenType.StartArray:
            {
                var value = new JsonValue(JsonKind.Array, pos);
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    value.Items.Add(ReadValue(ref reader, at));
                return value;
            }
            case JsonTokenType.String: return new JsonValue(JsonKind.String, pos) { Text = reader.GetString()! };
            case JsonTokenType.Number: return new JsonValue(JsonKind.Number, pos) { Text = Encoding.UTF8.GetString(reader.ValueSpan) };
            case JsonTokenType.True: return new JsonValue(JsonKind.True, pos);
            case JsonTokenType.False: return new JsonValue(JsonKind.False, pos);
            default: return new JsonValue(JsonKind.Null, pos);
        }
    }
}
