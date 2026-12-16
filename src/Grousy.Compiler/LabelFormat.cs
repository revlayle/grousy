using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler;

/// <summary>
/// Where a label is, for an emulator that names a byte by its place in the image rather than its address (Mesen on
/// the NES): a kind of memory the output names (<c>prg</c>, <c>chr</c>, <c>ram</c>, <c>work</c>) and the offset in it
/// (architecture review finding 9).
/// </summary>
public readonly record struct LabelPlace(string Memory, int Offset);

/// <summary>
/// A label file's format, read from a small JSON file (decision 2026-12-15, "label files as data; no emulator
/// profiles"): the extension, header lines, and a line template. The platform's <c>platform.json</c> names its
/// default format (question 138); the built-in formats are the files in <c>labels/</c> next to the compiler.
/// </summary>
public sealed partial class LabelFormat
{
    /// <summary>The format's name: its file's name without <c>.json</c> (<c>vice</c>, <c>mesen</c>).</summary>
    public required string Name { get; init; }
    /// <summary>The label file's extension, such as ".vs".</summary>
    public required string Extension { get; init; }
    /// <summary>Lines before the labels.</summary>
    public IReadOnlyList<string> Header { get; init; } = [];
    /// <summary>
    /// One label's line: text with <c>{name}</c>, <c>{addr}</c> (the address), and for a format with
    /// <see cref="Places"/> <c>{place}</c> and <c>{offset}</c>; a number may give its digits, <c>{addr:X4}</c> or <c>{addr:x4}</c>.
    /// </summary>
    public required string Line { get; init; }
    /// <summary>
    /// The prefix <c>{place}</c> writes for each kind of memory the output places labels in (<see cref="LabelPlace"/>);
    /// a label in no kind listed is left out. Empty: every label, at its address.
    /// </summary>
    public IReadOnlyDictionary<string, string> Places { get; init; } = new Dictionary<string, string>();
    /// <summary>Characters the emulator's names cannot hold, each with what is written instead.</summary>
    public IReadOnlyDictionary<string, string> Replace { get; init; } = new Dictionary<string, string>();

    /// <summary>The label file for <paramref name="labels"/>, in address order.</summary>
    /// <param name="place">A label's place given its name and address, or null where it has none (a register). Null: no places.</param>
    public string Write(IEnumerable<KeyValuePair<string, int>> labels, Func<string, int, LabelPlace?>? place = null)
    {
        var text = new StringBuilder();
        foreach (var line in Header) text.AppendLine(line);
        foreach (var (name, address) in labels.OrderBy(s => s.Value))
        {
            string? prefix = null;
            int offset = address;
            if (Places.Count > 0)
            {
                if (place?.Invoke(name, address) is not { } at || !Places.TryGetValue(at.Memory, out prefix)) continue;
                offset = at.Offset;
            }
            text.AppendLine(Render(name, address, prefix, offset));
        }
        return text.ToString();
    }

    private string Render(string name, int address, string? place, int offset) => Placeholder().Replace(Line, m =>
    {
        string? digits = m.Groups[2].Success ? m.Groups[2].Value : null;
        string Number(int value) => digits is null ? value.ToString(CultureInfo.InvariantCulture) : value.ToString(digits, CultureInfo.InvariantCulture);
        return m.Groups[1].Value switch
        {
            "name" => Replace.Aggregate(name, (n, r) => n.Replace(r.Key, r.Value, StringComparison.Ordinal)),
            "addr" => Number(address),
            "offset" => Number(offset),
            _ => place!,
        };
    });

    [GeneratedRegex(@"\{(name|addr|offset|place)(?::([xX][1-8]))?\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex AnyPlaceholder();

    /// <summary>The formats in the <c>.json</c> files of <paramref name="folder"/>, by name; none if it does not exist.</summary>
    /// <exception cref="CompileError">A file has errors: every error in it.</exception>
    public static IReadOnlyDictionary<string, LabelFormat> In(string folder) =>
        Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal).Select(Read).ToDictionary(f => f.Name)
            : new Dictionary<string, LabelFormat>();

    /// <summary>The built-in formats: the files in <c>labels/</c> next to the compiler.</summary>
    public static IReadOnlyDictionary<string, LabelFormat> BuiltIn => _builtIn.Value;

    private static readonly Lazy<IReadOnlyDictionary<string, LabelFormat>> _builtIn = new(() => In(Path.Combine(AppContext.BaseDirectory, "labels")));

    /// <summary>Reads the format in the file at <paramref name="path"/>, named after the file.</summary>
    /// <exception cref="CompileError">Every error in the file, sorted by place.</exception>
    public static LabelFormat Read(string path)
    {
        var root = JsonTree.Read(File.ReadAllText(path), path);
        var errors = new ErrorList();
        string? extension = null, line = null;
        List<string> header = [];
        Dictionary<string, string> places = [], replace = [];
        if (root.Kind != JsonKind.Object)
            errors.Add(new CompileError(root.Pos, $"A label format holds {root.Describe}, and it must hold an object.", "Write an object with 'extension' and 'line'", "E0847"));
        else
            foreach (var (field, pos, value) in root.Fields)
            {
                try
                {
                    switch (field)
                    {
                        case "$schema": Text(field, value); break;
                        case "extension": extension = Text(field, value); break;
                        case "header": header = [.. Items(field, value).Select(v => Text("header", v))]; break;
                        case "line": line = Template(value); break;
                        case "places": places = Pairs(field, value); break;
                        case "replace": replace = Pairs(field, value); break;
                        default: throw new CompileError(pos, $"A label format has no field '{field}'.", "Use 'extension', 'header', 'line', 'places' or 'replace'", "E0848");
                    }
                }
                catch (CompileError e) { errors.Add(e); }
            }
        if (root.Kind == JsonKind.Object && (extension is null || line is null) && errors.Count == 0)
            errors.Add(new CompileError(root.Pos, "A label format gives its 'extension' and its 'line'.", "Add \"extension\": \".lbl\" and \"line\": \"{addr:X4} {name}\"", "E0850"));
        errors.ThrowIfAny();
        return new LabelFormat { Name = Path.GetFileNameWithoutExtension(path), Extension = extension!, Header = header, Line = line!, Places = places, Replace = replace };
    }

    private static string Template(JsonValue value)
    {
        string line = Text("line", value);
        foreach (Match m in AnyPlaceholder().Matches(line))
            if (!Placeholder().IsMatch(m.Value) || Placeholder().Match(m.Value).Length != m.Length)
                throw new CompileError(value.Pos, $"The line has {m.Value}, which is not a label's field.", "Use {name}, {addr}, {offset} or {place}, with :X4 or :x4 for hex digits", "E0851");
        return line;
    }

    private static Dictionary<string, string> Pairs(string field, JsonValue value)
    {
        if (value.Kind != JsonKind.Object) throw Wrong(field, value, "an object of strings");
        return value.Fields.ToDictionary(f => f.Name, f => Text($"'{field}.{f.Name}'", f.Value));
    }

    private static List<JsonValue> Items(string field, JsonValue value) =>
        value.Kind == JsonKind.Array ? value.Items : throw Wrong(field, value, "a list of strings");

    private static string Text(string field, JsonValue value) =>
        value.Kind == JsonKind.String ? value.Text : throw Wrong(field, value, "a string");

    private static CompileError Wrong(string field, JsonValue value, string what) =>
        new(value.Pos, $"'{field}' is {value.Describe}, and it must be {what}.", $"Write {what} there", "E0849");
}
