using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Projects;

/// <summary>
/// Reads a <c>memory</c> object (spec 8.4) into the lines the checker applies to the platform's map: one
/// <see cref="MemoryLine"/> per range, in the file's order, at the place of its string.
/// </summary>
internal static class MemoryMap
{
    /// <summary>The fields of a build's map: those that hold a list of ranges, and those that name each range.</summary>
    private static readonly (string Field, MemoryKind Kind, bool Named)[] Kinds =
    [
        ("program", MemoryKind.Program, false),
        ("zeropage", MemoryKind.Zeropage, false),
        ("reserved", MemoryKind.Reserved, false),
        ("regions", MemoryKind.Region, true),
        ("volatile", MemoryKind.Volatile, false),
        ("overlays", MemoryKind.Overlay, true),
        ("banks", MemoryKind.Bank, true),
        ("chr", MemoryKind.Chr, true),
    ];

    /// <summary>The field of a build's map that holds <paramref name="kind"/>'s ranges: "regions" for a region.</summary>
    public static string FieldOf(MemoryKind kind) => Kinds.First(k => k.Kind == kind).Field;

    /// <summary>Every field of a build's map, in order.</summary>
    public static IEnumerable<string> Fields => Kinds.Select(k => k.Field);

    /// <summary>The fields only a platform's own map has (roadmap "Platform packages").</summary>
    private static readonly string[] PlatformOnly = ["rom", "ram"];

    private static string FieldList => string.Join(", ", Kinds.Take(Kinds.Length - 1).Select(k => $"'{k.Field}'")) + $" or '{Kinds[^1].Field}'";

    /// <summary>The lines of <paramref name="memory"/>; each error goes to <paramref name="errors"/>, and its field is left out.</summary>
    public static List<MemoryLine> Read(JsonValue memory, ErrorList errors)
    {
        var lines = new List<MemoryLine>();
        if (memory.Kind != JsonKind.Object)
        {
            errors.Add(new CompileError(memory.Pos, $"'memory' is {memory.Describe}, and it must be an object from each kind of memory to its ranges.", "Write it as { \"program\": [ \"$0801..=$9FFF\" ] }", "E0777"));
            return lines;
        }
        foreach (var (field, namePos, value) in memory.Fields)
        {
            try { lines.AddRange(ReadKind(field, namePos, value)); }
            catch (CompileError e) { errors.Add(e); }
        }
        return lines;
    }

    private static IEnumerable<MemoryLine> ReadKind(string field, SourcePos namePos, JsonValue value)
    {
        if (PlatformOnly.Contains(field))
            throw new CompileError(namePos, $"'{field}' is a kind only a platform's own map has.", $"Use {FieldList}", "E0778");
        if (Kinds.FirstOrDefault(k => k.Field == field) is not { Field: not null } kind)
            throw new CompileError(namePos, $"The memory map has no kind '{field}'.", $"Use {FieldList}", "E0779");
        var lines = new List<MemoryLine>();
        if (kind.Named)
        {
            if (value.Kind != JsonKind.Object)
                throw new CompileError(value.Pos, $"'{field}' is {value.Describe}, and it must be an object from each name to its range.", $"Write it as {{ \"name\": \"$C000..=$CFFF\" }}", "E0780");
            foreach (var (name, pos, range) in value.Fields)
            {
                if (!IsName(name))
                    throw new CompileError(pos, $"'{name}' is not a name a program can write after '@'.", "Use letters, digits and '_', starting with a letter or '_'", "E0781");
                lines.Add(Line(range, kind.Kind, name));
            }
            return lines;
        }
        if (value.Kind != JsonKind.Array)
            throw new CompileError(value.Pos, $"'{field}' is {value.Describe}, and it must be a list of ranges.", $"Write it as [ \"$C000..=$CFFF\" ]", "E0782");
        foreach (var range in value.Items) lines.Add(Line(range, kind.Kind, null));
        return lines;
    }

    private static MemoryLine Line(JsonValue range, MemoryKind kind, string? name)
    {
        if (range.Kind != JsonKind.String)
            throw new CompileError(range.Pos, $"A range is a string, \"first..=last\", and this is {range.Describe}.", "Write it in quotes, as in \"$C000..=$CFFF\"", "E0783");
        var at = range.Pos with { Column = range.Pos.Column + 1 };
        var (first, last) = Parser.ParseRange(range.Text, at, []);
        return new MemoryLine(range.Pos, first, last, kind, name) { Range = (range.Text, at) };
    }

    /// <summary>
    /// The map with its ranges read again knowing the modules the main file imports (<see cref="Parser.ParseRange"/>),
    /// for one compile: the checker fills in the expressions it checks.
    /// </summary>
    public static MemoryDecl ForProgram(MemoryDecl map, IEnumerable<string> modules)
    {
        var names = modules.ToList();
        var lines = map.Lines.Select(line =>
        {
            var (text, at) = line.Range!.Value;
            var (first, last) = Parser.ParseRange(text, at, names);
            return new MemoryLine(line.Pos, first, last, line.Kind, line.Name) { Range = line.Range };
        }).ToList();
        return new MemoryDecl(map.Pos, lines) { Cartridge = map.Cartridge };
    }

    private static bool IsName(string name) =>
        name.Length > 0 && (char.IsAsciiLetter(name[0]) || name[0] == '_') && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
}
