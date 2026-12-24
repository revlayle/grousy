using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler;

/// <summary>
/// Where a label is, for an emulator that names a byte by its place in the image rather than its address (Mesen on
/// the NES): a kind of memory the output names (<c>prg</c>, <c>chr</c>, <c>ram</c>, <c>work</c>) and the offset in it
/// (architecture review finding 9), and the bank it is in, which a format with a file per bank names (FCEUX's).
/// </summary>
public readonly record struct LabelPlace(string Memory, int Offset)
{
    /// <summary>The bank of the memory the label is in (PRG ROM's 16 KB banks on the NES); 0 where it has none.</summary>
    public int Bank { get; init; }
}

/// <summary>
/// One label file (decision 2026-12-16, question 238 (h)): its name, with <c>{image}</c> for the program file's name
/// (<c>{image}.0.nl</c>), or null for the one file of a format without <c>files</c>, named as the program with the
/// format's extension; and its text.
/// </summary>
public sealed record LabelFile(string? Name, string Text)
{
    /// <summary>Where the file goes, for a program file at <paramref name="imagePath"/>.</summary>
    public string PathFor(string imagePath, LabelFormat format) => Name is null
        ? Path.ChangeExtension(imagePath, format.Extension)
        : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(imagePath))!, Name.Replace("{image}", Path.GetFileName(imagePath), StringComparison.Ordinal));
}

/// <summary>
/// A label file's format, read from a small JSON file (decision 2026-12-15, "label files as data; no emulator
/// profiles"): the extension, header lines, and a line template; or, for an emulator that reads a file per bank (FCEUX),
/// a file name per place (decision 2026-12-16, question 238 (h)). The platform's <c>platform.json</c> names its
/// default format (question 138); the built-in formats are the files in <c>labels/</c> next to the compiler.
/// </summary>
public sealed partial class LabelFormat
{
    /// <summary>The format's name: its file's name without <c>.json</c> (<c>vice</c>, <c>mesen</c>).</summary>
    public required string Name { get; init; }
    /// <summary>The label file's extension, such as ".vs"; "" for a format with <see cref="Files"/>.</summary>
    public required string Extension { get; init; }
    /// <summary>Lines before the labels.</summary>
    public IReadOnlyList<string> Header { get; init; } = [];
    /// <summary>
    /// One label's line: text with <c>{name}</c>, <c>{addr}</c> (the address), and for a format with
    /// <see cref="Places"/> <c>{place}</c>, <c>{offset}</c> and <c>{bank}</c>; a number may give its digits, <c>{addr:X4}</c>
    /// or <c>{addr:x4}</c>, or be hex with as many as it needs, <c>{bank:X}</c>.
    /// </summary>
    public required string Line { get; init; }
    /// <summary>
    /// The prefix <c>{place}</c> writes for each kind of memory the output places labels in (<see cref="LabelPlace"/>);
    /// a label in no kind listed is left out. Empty: every label, at its address.
    /// </summary>
    public IReadOnlyDictionary<string, string> Places { get; init; } = new Dictionary<string, string>();
    /// <summary>Characters the emulator's names cannot hold, each with what is written instead.</summary>
    public IReadOnlyDictionary<string, string> Replace { get; init; } = new Dictionary<string, string>();
    /// <summary>
    /// A file name for each kind of memory (<see cref="LabelPlace"/>), with <c>{image}</c>, the program file's name, and
    /// <c>{bank}</c>: <c>{ "ram": "{image}.ram.nl", "prg": "{image}.{bank:X}.nl" }</c>. A label whose place has no file is
    /// left out. Empty: one file, named as the program with <see cref="Extension"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string> Files { get; init; } = new Dictionary<string, string>();

    /// <summary>The label file for <paramref name="labels"/>, in address order; with <see cref="Files"/>, every file's text, one after another.</summary>
    /// <param name="place">A label's place given its name and address, or null where it has none (a register). Null: no places.</param>
    public string Write(IEnumerable<KeyValuePair<string, int>> labels, Func<string, int, LabelPlace?>? place = null) =>
        string.Concat(WriteFiles(labels, place).Select(f => f.Text));

    /// <summary>The label files for <paramref name="labels"/>: one, or one for each name <see cref="Files"/> gives, each in address order.</summary>
    /// <param name="place">A label's place given its name and address, or null where it has none (a register). Null: no places.</param>
    public IReadOnlyList<LabelFile> WriteFiles(IEnumerable<KeyValuePair<string, int>> labels, Func<string, int, LabelPlace?>? place = null)
    {
        var files = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        StringBuilder File(string name)
        {
            if (files.TryGetValue(name, out var text)) return text;
            files[name] = text = new StringBuilder();
            foreach (var line in Header) text.AppendLine(line);
            return text;
        }
        if (Files.Count == 0) File("");
        foreach (var (name, address) in labels.OrderBy(s => s.Value))
        {
            string? prefix = null;
            var at = new LabelPlace("", address);
            if (Places.Count > 0 || Files.Count > 0)
            {
                if (place?.Invoke(name, address) is not { } found) continue;
                at = found;
                if (Places.Count > 0 && !Places.TryGetValue(at.Memory, out prefix)) continue;
            }
            string file = "";
            if (Files.Count > 0)
            {
                if (!Files.TryGetValue(at.Memory, out var template)) continue;
                file = Render(template, name, address, prefix, at);
            }
            File(file).AppendLine(Render(Line, name, address, prefix, at));
        }
        return [.. files.Select(f => new LabelFile(f.Key == "" && Files.Count == 0 ? null : f.Key, f.Value.ToString()))];
    }

    private string Render(string template, string name, int address, string? place, LabelPlace at) => Placeholder().Replace(template, m =>
    {
        string? digits = m.Groups[2].Success ? m.Groups[2].Value : null;
        string Number(int value) => digits is null ? value.ToString(CultureInfo.InvariantCulture) : value.ToString(digits, CultureInfo.InvariantCulture);
        return m.Groups[1].Value switch
        {
            "name" => Replace.Aggregate(name, (n, r) => n.Replace(r.Key, r.Value, StringComparison.Ordinal)),
            "addr" => Number(address),
            "offset" => Number(at.Offset),
            "bank" => Number(at.Bank),
            "image" => "{image}",
            _ => place!,
        };
    });

    [GeneratedRegex(@"\{(name|addr|offset|place|bank|image)(?::([xX][1-8]?))?\}")]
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
        var root = JsonTree.Read(File.ReadAllText(path), path, "an object with 'extension' and 'line'");
        var errors = new ErrorList();
        string? extension = null, line = null;
        List<string> header = [];
        Dictionary<string, string> places = [], replace = [], files = [];
        if (root.Kind != JsonKind.Object)
            errors.Add(new CompileError(root.Pos, $"A label format holds {root.Describe}, and it must hold an object.", "Write an object with 'extension' and 'line'", "E0847"));
        else
            foreach (var (field, pos, value) in root.Fields)
            {
                try
                {
                    switch (field)
                    {
                        case "$schema": CheckSchema(value); break;
                        case "extension": extension = Text(field, value); break;
                        case "header": header = [.. Items(field, value).Select(v => Text("header", v))]; break;
                        case "line": line = Template("line", value, ["name", "addr", "offset", "place", "bank"]); break;
                        case "files":
                            files = Pairs(field, value);
                            foreach (var f in value.Fields) Template($"files.{f.Name}", f.Value, ["image", "bank"]);
                            break;
                        case "places": places = Pairs(field, value); break;
                        case "replace":
                            replace = Pairs(field, value);
                            if (value.Fields.FirstOrDefault(f => f.Name == "") is { NamePos: { } empty, Value: not null })
                                throw new CompileError(empty, "'replace' has an entry with an empty name, and it replaces the characters its name gives.", "Remove it, or write the characters to replace as its name", "E0964");
                            break;
                        default: throw new CompileError(pos, $"A label format has no field '{field}'.", "Use 'extension', 'files', 'header', 'line', 'places' or 'replace'", "E0848");
                    }
                }
                catch (CompileError e) { errors.Add(e); }
            }
        if (root.Kind == JsonKind.Object && ((extension is null && files.Count == 0) || line is null) && errors.Count == 0)
            errors.Add(new CompileError(root.Pos, "A label format gives its 'line', and its 'extension' or its 'files'.", "Add \"extension\": \".lbl\" and \"line\": \"{addr:X4} {name}\"", "E0850"));
        errors.ThrowIfAny();
        return new LabelFormat { Name = Path.GetFileNameWithoutExtension(path), Extension = extension ?? "", Header = header, Line = line!, Places = places, Replace = replace, Files = files };
    }

    /// <summary>The format's version, which <c>$schema</c>'s address ends in (<c>labels-1.json</c>, guide 15.12).</summary>
    private const int Version = 1;

    [GeneratedRegex(@"labels-(\d+)\.json\z")]
    private static partial Regex SchemaVersion();

    /// <summary>A version this compiler does not know is an error, as in a <c>platform.json</c> (question 253).</summary>
    private static void CheckSchema(JsonValue value)
    {
        var match = SchemaVersion().Match(Text("$schema", value));
        if (!match.Success || match.Groups[1].Value != Version.ToString(CultureInfo.InvariantCulture))
            throw new CompileError(value.Pos, $"'$schema' names {(match.Success ? $"version {match.Groups[1].Value} of the label format" : "no version of the label format")}, and this compiler reads version {Version}.",
                $"Write \"https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/labels-{Version}.json\"", "E0962");
    }

    /// <summary>A template: text whose fields in braces are among <paramref name="fields"/>.</summary>
    private static string Template(string field, JsonValue value, string[] fields)
    {
        string text = Text(field, value);
        foreach (Match m in AnyPlaceholder().Matches(text))
            if (Placeholder().Match(m.Value) is not { Success: true } p || p.Length != m.Length || !fields.Contains(p.Groups[1].Value))
                throw new CompileError(value.Pos, $"'{field}' has {m.Value}, which is not one of its fields.", $"Use {PlatformFile.List(fields.Select(f => "{" + f + "}"))}, with :X4 or :x4 for hex digits", "E0851");
        return text;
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
