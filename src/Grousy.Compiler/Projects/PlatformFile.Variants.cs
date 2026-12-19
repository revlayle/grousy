using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Projects;

/// <summary>
/// <c>platform.json</c>'s <c>variants</c> (decision 2026-12-15, "platform variants"): an object from each group to an object
/// from each variant's name to the variant. A group's first variant is the base and changes nothing; the others give the
/// fields they change, which replace the base's whole (<c>memory</c> and <c>run</c> member by member), and
/// <c>parameters</c>, the package's module parameters they set. A build names at most one variant of each group.
/// </summary>
internal static partial class PlatformFile
{
    /// <summary>Fields a variant may not change: who the package is, and the variants themselves.</summary>
    private static readonly string[] FixedFields = ["$schema", "name", "version", "variants", "extends"];
    /// <summary>Fields a variant changes member by member.</summary>
    private static readonly string[] MergedFields = ["memory", "run"];
    /// <summary>More combinations than this are checked one variant at a time, not all together.</summary>
    private const int MaxCombinations = 64;

    /// <summary>A variant as written: the fields it changes, and the parameters it sets.</summary>
    private sealed record VariantText(string Name, string Group, string? Title, SourcePos Pos,
        List<(string Field, SourcePos Pos, JsonValue Value)> Fields, List<(string Module, string Name, VariantParameter Value)> Parameters)
    {
        /// <summary>What it changes, for finding two variants that change the same thing: fields, members of memory and run, parameters.</summary>
        public IEnumerable<(string Key, SourcePos Pos)> Changes =>
            Fields.SelectMany(f => MergedFields.Contains(f.Field) && f.Value.Kind == JsonKind.Object
                    ? f.Value.Fields.Select(m => ($"{f.Field}.{m.Name}", m.NamePos)) : [(f.Field, f.Pos)])
                .Concat(Parameters.Select(p => ($"parameters.{p.Module}.{p.Name}", p.Value.Pos)));
    }

    private sealed partial class Reader
    {
        /// <summary>When this reader applies variants: the groups as written, the variants chosen and the parameters they set.</summary>
        private List<List<VariantText>>? _variantTexts;
        private IReadOnlyList<string> _chosen = [];
        private Dictionary<string, IReadOnlyDictionary<string, VariantParameter>> _parameters = [];

        /// <summary>The groups of <c>variants</c>, checked; errors are reported, and a group with one is left out.</summary>
        private List<List<VariantText>> ReadVariants(JsonValue value)
        {
            Expect("variants", value, JsonKind.Object, "an object from each group to its variants");
            var groups = new List<List<VariantText>>();
            var names = new HashSet<string>();
            foreach (var (group, _, variants) in value.Fields)
            {
                var list = Try(() => VariantGroup(group, variants, names));
                if (list is { Count: > 0 }) groups.Add(list);
            }
            for (int i = 0; i < groups.Count; i++)
                for (int j = i + 1; j < groups.Count; j++)
                    foreach (var a in groups[i].Skip(1))
                        foreach (var b in groups[j].Skip(1))
                            if (b.Changes.FirstOrDefault(c => a.Changes.Any(d => d.Key == c.Key)) is { Key: not null } both)
                                errors.Add(new CompileError(both.Pos,
                                    $"The variants '{a.Name}' and '{b.Name}' both change '{both.Key}', and a build may choose both, from the groups '{a.Group}' and '{b.Group}'.",
                                    "Move the field into one group, or make the two variants change different fields", "E0897"));
            return groups;
        }

        private List<VariantText> VariantGroup(string group, JsonValue value, HashSet<string> names)
        {
            Expect($"variants.{group}", value, JsonKind.Object, "an object from each variant's name to the variant");
            var list = new List<VariantText>();
            foreach (var (name, pos, variant) in value.Fields)
            {
                if (!names.Add(name))
                    throw new CompileError(pos, $"Two variants are named '{name}', and a build names a variant alone.", "Rename one of them", "E0903");
                var text = Variant($"variants.{group}.{name}", name, group, pos, variant);
                if (list.Count == 0 && (text.Fields.Count > 0 || text.Parameters.Count > 0))
                    throw new CompileError(pos, $"'{name}' is the group '{group}''s first variant, its base, which is the description as written and changes nothing.",
                        "Remove its fields but 'title', or put a variant with no changes first", "E0896");
                list.Add(text);
            }
            return list;
        }

        private VariantText Variant(string at, string name, string group, SourcePos pos, JsonValue value)
        {
            Expect(at, value, JsonKind.Object, "an object with the fields the variant changes");
            string? title = null;
            var fields = new List<(string, SourcePos, JsonValue)>();
            var parameters = new List<(string, string, VariantParameter)>();
            foreach (var (field, fieldPos, item) in value.Fields)
            {
                if (field == "title") title = String($"{at}.title", item);
                else if (field == "parameters") parameters.AddRange(Parameters($"{at}.parameters", name, item));
                else if (FixedFields.Contains(field) || !Fields.Contains(field))
                    throw new CompileError(fieldPos, $"A variant cannot change '{field}'.",
                        $"Use 'title', 'parameters' or a field of the description but {List(FixedFields)}", "E0895");
                else
                {
                    if (MergedFields.Contains(field)) Expect($"{at}.{field}", item, JsonKind.Object, "an object with the members the variant changes");
                    fields.Add((field, fieldPos, item));
                }
            }
            return new VariantText(name, group, title, pos, fields, parameters);
        }

        /// <summary>
        /// <c>parameters</c>: an object from a module of the package to an object from each parameter its header declares to
        /// a number or true or false. The type is checked where the module is compiled.
        /// </summary>
        private IEnumerable<(string, string, VariantParameter)> Parameters(string at, string variant, JsonValue value)
        {
            Expect(at, value, JsonKind.Object, "an object from each module of the package to its parameters");
            foreach (var (module, pos, settings) in value.Fields)
            {
                string file = Path.Combine(folder, module + ".grousy");
                if (!System.IO.File.Exists(file))
                    throw new CompileError(pos, $"The package has no module '{module}' ({file}).", "Use a module of the package, a .grousy file beside platform.json", "E0898");
                var header = Parser.Parse(System.IO.File.ReadAllText(file), file).Header;
                Expect($"{at}.{module}", settings, JsonKind.Object, "an object from each parameter to its value");
                foreach (var (name, namePos, item) in settings.Fields)
                {
                    if (header?.Parameters.Any(p => p.Name == name) != true)
                        throw new CompileError(namePos, $"The module '{module}' has no parameter '{name}'.",
                            header is null || header.Parameters.Count == 0 ? $"Declare it in the module's header, 'module {module}({name}: u8 = ...)'" : $"Use {List(header.Parameters.Select(p => p.Name))}", "E0899");
                    yield return (module, name, ParameterValue($"{at}.{module}.{name}", variant, item));
                }
            }
        }

        private static VariantParameter ParameterValue(string at, string variant, JsonValue value) => value.Kind switch
        {
            JsonKind.True or JsonKind.False => new VariantParameter(value.Kind == JsonKind.True ? 1 : 0, true, variant, value.Pos),
            JsonKind.Number when long.TryParse(value.Text, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out long n)
                => new VariantParameter(n, false, variant, value.Pos),
            _ => throw new CompileError(value.Pos, $"'{at}' is {Shown(value)}, and a module parameter's value is a whole number or true or false.", "Write a number such as 65, or true or false", "E0900"),
        };

        /// <summary>
        /// Every build's description: each combination of one variant per group, read as a build would get it, so that an error a
        /// combination makes (a map that no longer starts at the load address) is the package's, found when it is read.
        /// </summary>
        private void CheckCombinations(Dictionary<string, JsonValue> values, List<List<VariantText>> groups)
        {
            long count = groups.Aggregate(1L, (n, g) => n * g.Count);
            IEnumerable<IReadOnlyList<VariantText>> combinations = count <= MaxCombinations
                ? groups.Aggregate((IEnumerable<IReadOnlyList<VariantText>>)[[]], (sets, g) => sets.SelectMany(set => g.Select(v => (IReadOnlyList<VariantText>)[.. set, v])))
                : groups.SelectMany(g => g.Skip(1)).Select(v => (IReadOnlyList<VariantText>)[v]);
            foreach (var combination in combinations)
                Apply(values, groups, combination, errors);
        }

        /// <summary>The description with <paramref name="chosen"/> applied, read by a reader of its own; its errors go to <paramref name="into"/>.</summary>
        private Platform? Apply(Dictionary<string, JsonValue> values, List<List<VariantText>> groups, IReadOnlyList<VariantText> chosen, ErrorList into)
        {
            var merged = new Dictionary<string, JsonValue>(values);
            merged.Remove("variants");
            var parameters = new Dictionary<string, Dictionary<string, VariantParameter>>();
            foreach (var variant in chosen)
            {
                foreach (var (field, _, value) in variant.Fields)
                    merged[field] = MergedFields.Contains(field) && merged.TryGetValue(field, out var old) && old.Kind == JsonKind.Object ? Members(old, value) : value;
                foreach (var (module, name, value) in variant.Parameters)
                    (parameters.TryGetValue(module, out var set) ? set : parameters[module] = [])[name] = value;
            }
            var reader = new Reader(folder, into, source, anyFolder)
            {
                _variantTexts = groups,
                _chosen = [.. chosen.Where(v => groups.All(g => g[0] != v)).Select(v => v.Name)],
                _parameters = parameters.ToDictionary(p => p.Key, p => (IReadOnlyDictionary<string, VariantParameter>)p.Value),
            };
            return reader.Build(merged);
        }

        /// <summary><paramref name="old"/>'s members, each that <paramref name="changes"/> gives replaced, and its new ones after them.</summary>
        private static JsonValue Members(JsonValue old, JsonValue changes)
        {
            var merged = new JsonValue(JsonKind.Object, old.Pos);
            foreach (var member in old.Fields)
                merged.Fields.Add(changes.Fields.FirstOrDefault(c => c.Name == member.Name) is { Name: not null } changed ? changed : member);
            merged.Fields.AddRange(changes.Fields.Where(c => old.Fields.All(m => m.Name != c.Name)));
            return merged;
        }

        /// <summary>The <see cref="Platform"/> members for the variants: the groups, how to apply a build's choice, and what was applied.</summary>
        private (IReadOnlyList<VariantGroup> Groups, Func<IReadOnlyList<string>, Platform>? Apply) VariantMembers(Dictionary<string, JsonValue> values, List<List<VariantText>> texts)
        {
            if (texts.Count == 0) return ([], null);
            var groups = texts.Select(g => new VariantGroup(g[0].Group, [.. g.Select(v => new PlatformVariant(v.Name, v.Group, v.Title))])).ToList();
            return (groups, names =>
            {
                var chosen = names.Select(n => texts.SelectMany(g => g).First(v => v.Name == n)).ToList();
                var into = new ErrorList();
                var platform = Apply(values, texts, chosen, into);
                into.ThrowIfAny();
                return platform!;
            });
        }
    }
}
