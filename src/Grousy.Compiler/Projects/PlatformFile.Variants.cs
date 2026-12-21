using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Projects;

/// <summary>
/// <c>platform.json</c>'s <c>variants</c> (decision 2026-12-15, "platform variants"): an object from each group to an object
/// from each variant's name to the variant. A group's first variant is the default variant and changes nothing; the others give
/// the fields they change, which replace the description's whole (<c>memory</c> and <c>run</c> member by member), and
/// <c>parameters</c>, the module parameters they set. Each has a <c>title</c> (decision 2026-12-21, question 249 (a)). A variant
/// with a <c>base</c>, another variant of its group, starts from that one's changes (decision 2026-12-20, question 247 (f)). A
/// build names at most one variant of each group.
/// </summary>
internal static partial class PlatformFile
{
    /// <summary>Fields a variant may not change: who the package is, and the variants themselves.</summary>
    private static readonly string[] FixedFields = ["$schema", "name", "version", "variants", "extends"];
    /// <summary>Fields a variant changes member by member.</summary>
    private static readonly string[] MergedFields = ["memory", "run"];
    /// <summary>More combinations than this are checked one variant at a time, not all together.</summary>
    private const int MaxCombinations = 64;

    /// <summary>A variant: the fields it changes, and the parameters it sets; as written, then with its base's (<see cref="On"/>).</summary>
    private sealed record VariantText(string Name, string Group, string Title, SourcePos Pos, JsonValue? Base,
        List<(string Field, SourcePos Pos, JsonValue Value)> Fields, List<(string Module, string Name, VariantParameter Value)> Parameters)
    {
        /// <summary>This variant with the changes of <paramref name="start"/>, its base, that it does not give itself.</summary>
        public VariantText On(VariantText start) => this with
        {
            Fields = [.. start.Fields.Where(f => Fields.All(own => own.Field != f.Field)),
                .. Fields.Select(own => (own.Field, own.Pos, start.Fields.FirstOrDefault(f => f.Field == own.Field).Value is { } old ? Changed(own.Field, old, own.Value) : own.Value))],
            Parameters = [.. start.Parameters.Where(p => Parameters.All(own => (own.Module, own.Name) != (p.Module, p.Name))), .. Parameters],
        };

        /// <summary>What it changes, for finding two variants that change the same thing: fields, members of memory and run, parameters.</summary>
        public IEnumerable<(string Key, SourcePos Pos)> Changes =>
            Fields.SelectMany(f => MergedFields.Contains(f.Field) && f.Value.Kind == JsonKind.Object
                    ? f.Value.Fields.Select(m => ($"{f.Field}.{m.Name}", m.NamePos)) : [(f.Field, f.Pos)])
                .Concat(Parameters.Select(p => ($"parameters.{p.Module}.{p.Name}", p.Value.Pos)));
    }

    /// <summary><paramref name="field"/>'s value after a change from <paramref name="old"/>: member by member for memory and run.</summary>
    private static JsonValue Changed(string field, JsonValue old, JsonValue value) =>
        MergedFields.Contains(field) && old.Kind == JsonKind.Object ? Members(old, value) : value;

    /// <summary><paramref name="old"/>'s members, each that <paramref name="changes"/> gives replaced, and its new ones after them.</summary>
    private static JsonValue Members(JsonValue old, JsonValue changes)
    {
        var merged = new JsonValue(JsonKind.Object, old.Pos);
        foreach (var member in old.Fields)
            merged.Fields.Add(changes.Fields.FirstOrDefault(c => c.Name == member.Name) is { Name: not null } changed ? changed : member);
        merged.Fields.AddRange(changes.Fields.Where(c => old.Fields.All(m => m.Name != c.Name)));
        return merged;
    }

    private static ModuleHeader? HeaderOf(string file) => Parser.Parse(System.IO.File.ReadAllText(file), file).Header;

    /// <summary>The error for a module that neither the package in <paramref name="folder"/> nor one of its <paramref name="parents"/> has.</summary>
    private static CompileError NoModule(string module, SourcePos pos, string folder, IReadOnlyList<string> parents) =>
        new(pos, $"The package has no module '{module}' ({Path.Combine(folder, module + ".grousy")}){(parents.Count == 0 ? "" : $", and neither has a package it extends ({string.Join(", ", parents)})")}.",
            $"Use a module of the package, a .grousy file beside platform.json{(parents.Count == 0 ? "" : $", or one of {PlatformCatalog.Or(parents)}")}", "E0898");

    /// <summary>The error for a parameter <paramref name="name"/> that the module's header does not declare, or null.</summary>
    private static CompileError? NoParameter(string module, ModuleHeader? header, string name, SourcePos pos) =>
        header?.Parameters.Any(p => p.Name == name) == true ? null : new CompileError(pos, $"The module '{module}' has no parameter '{name}'.",
            header is null || header.Parameters.Count == 0 ? $"Declare it in the module's header, 'module {module}({name}: u8 = ...)'" : $"Use {List(header.Parameters.Select(p => p.Name))}", "E0899");

    /// <summary>
    /// The error for a value that the type of the parameter <paramref name="name"/> cannot hold (decision 2026-12-21, question
    /// 249 (d)), or null. A type no parameter can have is the module's own error, found where it is checked.
    /// </summary>
    private static CompileError? WrongValue(string module, ModuleHeader? header, string name, VariantParameter value)
    {
        string? declared = (header?.Parameters.FirstOrDefault(p => p.Name == name)?.Type as NamedTypeSyntax)?.Name;
        if (new[] { GrousyType.U8, GrousyType.I8, GrousyType.U16, GrousyType.I16, GrousyType.Bool }.FirstOrDefault(t => t.ToString() == declared) is not { } type) return null;
        bool isBool = type.Kind == TypeKind.Bool;
        if (isBool ? value.IsBool : !value.IsBool && value.Value >= type.MinValue && value.Value <= type.MaxValue) return null;
        return new CompileError(value.Pos,
            $"The parameter '{name}' of the module '{module}' is {type} ({(isBool ? "true or false" : $"{type.MinValue} to {type.MaxValue}")}), and {(value.IsBool ? value.Value != 0 ? "true" : "false" : value.Value)} does not fit.",
            "Write a value that fits, or give the parameter another type in the module's header", "E0946");
    }

    /// <summary>
    /// Checks the parameters <paramref name="package"/> sets of its parents' modules: each module is in a parent's folder, and
    /// declares them with a type that holds the value.
    /// </summary>
    /// <param name="packages">The package, then its parents, in the order <c>import</c> looks in them.</param>
    /// <exception cref="CompileError">Every error, sorted by place.</exception>
    public static void CheckParentParameters(Platform package, IReadOnlyList<Platform> packages)
    {
        var errors = new ErrorList();
        foreach (var (module, pos, settings) in package.ParentParameters)
        {
            try
            {
                string file = packages.Select(p => Path.Combine(p.Folder, module + ".grousy")).FirstOrDefault(System.IO.File.Exists)
                    ?? throw NoModule(module, pos, package.Folder, [.. packages.Skip(1).Select(p => p.Name)]);
                var header = HeaderOf(file);
                foreach (var (name, namePos, value) in settings)
                    if ((NoParameter(module, header, name, namePos) ?? WrongValue(module, header, name, value)) is { } error) errors.Add(error);
            }
            catch (CompileError e) { errors.Add(e); }
        }
        errors.ThrowIfAny();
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
                var list = Try(() => VariantGroup(group, variants, names, value));
                if (list is { Count: > 0 }) groups.Add(list);
            }
            // A change that two variants take from one base is one error.
            var seen = new HashSet<(SourcePos, SourcePos)>();
            for (int i = 0; i < groups.Count; i++)
                for (int j = i + 1; j < groups.Count; j++)
                    foreach (var a in groups[i].Skip(1))
                        foreach (var b in groups[j].Skip(1))
                            if (b.Changes.Join(a.Changes, c => c.Key, d => d.Key, (c, d) => (c.Key, c.Pos, Other: d.Pos)).FirstOrDefault(c => seen.Add((c.Pos, c.Other))) is { Key: not null } both)
                                errors.Add(new CompileError(both.Pos,
                                    $"The variants '{a.Name}' and '{b.Name}' both change '{both.Key}', and a build may choose both, from the groups '{a.Group}' and '{b.Group}'.",
                                    "Move the field into one group, or make the two variants change different fields", "E0897"));
            return groups;
        }

        private List<VariantText> VariantGroup(string group, JsonValue value, HashSet<string> names, JsonValue allGroups)
        {
            Expect($"variants.{group}", value, JsonKind.Object, "an object from each variant's name to the variant");
            var list = new List<VariantText>();
            foreach (var (name, pos, variant) in value.Fields)
            {
                if (!names.Add(name))
                    throw new CompileError(pos, $"Two variants are named '{name}', and a build names a variant alone.", "Rename one of them", "E0903");
                var text = Variant($"variants.{group}.{name}", name, group, pos, variant);
                if (list.Count == 0 && (text.Base is not null || text.Fields.Count > 0 || text.Parameters.Count > 0))
                    throw new CompileError(pos, $"'{name}' is the group '{group}''s first variant, the default variant, which is the description as written and changes nothing.",
                        "Remove its fields but 'title', or put a variant with no changes first", "E0896");
                list.Add(text);
            }
            return [.. list.Select(v => Resolved(v, list, allGroups))];
        }

        /// <summary>
        /// <paramref name="variant"/> with its base's changes, and its base's base's: its chain of bases applied from the far end.
        /// </summary>
        /// <param name="group">The variants of its group, as written.</param>
        /// <param name="allGroups"><c>variants</c>, to say that a base is a variant of another group.</param>
        private static VariantText Resolved(VariantText variant, List<VariantText> group, JsonValue allGroups)
        {
            var chain = new List<VariantText> { variant };
            while (chain[^1] is { Base: { } at } last)
            {
                string name = String("base", at);
                if (group.FirstOrDefault(v => v.Name == name) is not { } next)
                    throw allGroups.Fields.FirstOrDefault(g => g.Value.Fields.Any(v => v.Name == name)).Name is { } other
                        ? new CompileError(at.Pos, $"The variant '{last.Name}' of the group '{last.Group}' has the base '{name}', a variant of the group '{other}'.",
                            $"Name a variant of the group '{last.Group}', or remove \"base\"", "E0942")
                        : new CompileError(at.Pos, $"The variant '{last.Name}' has the base '{name}', and the group '{last.Group}' has no variant '{name}'.",
                            $"Use one of: {List(group.Where(v => v != last).Select(v => v.Name))}", "E0941");
                if (chain.IndexOf(next) is var start and >= 0)
                {
                    var cycle = chain.Skip(start).ToList();
                    throw new CompileError(next.Base!.Pos, cycle.Count == 1 ? $"The variant '{name}' has itself as its base."
                            : $"The bases of the variant '{name}' lead back to it: {string.Join(", ", cycle.Append(next).Select(v => $"'{v.Name}'"))}.",
                        cycle.Count == 1 ? "Name another variant of the group, or remove \"base\"" : "Remove \"base\" from one of them", "E0943");
                }
                chain.Add(next);
            }
            return chain.AsEnumerable().Reverse().Aggregate((start, next) => next.On(start));
        }

        private VariantText Variant(string at, string name, string group, SourcePos pos, JsonValue value)
        {
            Expect(at, value, JsonKind.Object, "an object with the fields the variant changes");
            if (value.Fields.All(f => f.Name != "title"))
                errors.Add(new CompileError(pos, $"The variant '{name}' has no title.", "Give it a \"title\" that says what it is, such as \"8 KB expansion\"; a base's is not taken", "E0945"));
            string title = "";
            JsonValue? start = null;
            var fields = new List<(string, SourcePos, JsonValue)>();
            var parameters = new List<(string, string, VariantParameter)>();
            foreach (var (field, fieldPos, item) in value.Fields)
            {
                if (field == "title") title = String($"{at}.title", item);
                else if (field == "base") start = item;
                else if (field == "parameters") parameters.AddRange(Parameters($"{at}.parameters", name, item));
                else if (FixedFields.Contains(field) || !Fields.Contains(field))
                    throw new CompileError(fieldPos, $"A variant cannot change '{field}'.",
                        $"Use 'title', 'base', 'parameters' or a field of the description but {List(FixedFields)}", "E0895");
                else
                {
                    if (MergedFields.Contains(field)) Expect($"{at}.{field}", item, JsonKind.Object, "an object with the members the variant changes");
                    fields.Add((field, fieldPos, item));
                }
            }
            return new VariantText(name, group, title, pos, start, fields, parameters);
        }

        /// <summary>
        /// <c>parameters</c>: an object from a module of the package to an object from each parameter its header declares to
        /// a number or true or false that its type holds. A package that extends another may give a
        /// parent's module (decision 2026-12-20, question 248 (g)), which is looked for when the parent is known (<see cref="CheckParentParameters"/>).
        /// </summary>
        private IEnumerable<(string, string, VariantParameter)> Parameters(string at, string variant, JsonValue value)
        {
            Expect(at, value, JsonKind.Object, "an object from each module of the package to its parameters");
            foreach (var (module, pos, settings) in value.Fields)
            {
                string file = Path.Combine(folder, module + ".grousy");
                bool own = System.IO.File.Exists(file);
                if (!own && !_extends)
                    throw NoModule(module, pos, folder, []);
                var header = own ? HeaderOf(file) : null;
                Expect($"{at}.{module}", settings, JsonKind.Object, "an object from each parameter to its value");
                var parents = new List<(string, SourcePos, VariantParameter)>();
                foreach (var (name, namePos, item) in settings.Fields)
                {
                    if (own && NoParameter(module, header, name, namePos) is { } error) throw error;
                    var parameter = ParameterValue($"{at}.{module}.{name}", variant, item);
                    if (!own) parents.Add((name, namePos, parameter));
                    else if (WrongValue(module, header, name, parameter) is { } wrong) errors.Add(wrong);
                    yield return (module, name, parameter);
                }
                if (!own) _parentParameters[pos] = new ParentParameters(module, pos, parents);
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
                    merged[field] = merged.TryGetValue(field, out var old) ? Changed(field, old, value) : value;
                foreach (var (module, name, value) in variant.Parameters)
                    (parameters.TryGetValue(module, out var set) ? set : parameters[module] = [])[name] = value;
            }
            var reader = new Reader(folder, into, source, anyFolder)
            {
                _variantTexts = groups, _parentParameters = _parentParameters,
                _chosen = [.. chosen.Where(v => groups.All(g => g[0] != v)).Select(v => v.Name)],
                _parameters = parameters.ToDictionary(p => p.Key, p => (IReadOnlyDictionary<string, VariantParameter>)p.Value),
            };
            return reader.Build(merged);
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
