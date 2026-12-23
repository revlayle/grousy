using System.Text.Json;
using Grousy.Compiler.Syntax;
using System.Text.Json.Nodes;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The published JSON schema of the project file, <c>schema/project-1.json</c> (spec 12.4; roadmap "Project files"),
/// names the fields the compiler reads, and the repository's project files use only those. It states the format's
/// rules and agrees with the compiler on each; platform facts (targets, boards, options, a board's areas, variants) it
/// gives only as hints, and the compiler checks them (decision 2026-12-15, "the schema states the format, platforms
/// give hints").
/// </summary>
[Trait("EveryOs", "true")]
public sealed class ProjectSchemaTests : TempFolderTest
{
    internal static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "schema", "project-1.json"))) return dir.FullName;
        throw new DirectoryNotFoundException("schema/project-1.json not found");
    }

    private static JsonObject Schema() => JsonNode.Parse(File.ReadAllText(Path.Combine(Root(), "schema", "project-1.json")))!.AsObject();

    private static List<string> Names(JsonNode? properties) => [.. properties!.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal)];

    [Fact]
    public void The_schema_names_the_fields_the_compiler_reads()
    {
        var schema = Schema();
        Assert.Equal(["$schema", "builds", "default", "description", "main", "output", "platforms", "target", "variants", "warnings"], Names(schema["properties"]));
        var build = schema["$defs"]!["build"]!;
        Assert.Equal(["cartridge", "description", "main", "memory", "output", "startup", "target", "variants", "warnings"], Names(build["properties"]));
        Assert.Equal(["banks", "chr", "overlays", "program", "regions", "reserved", "volatile", "zeropage"], Names(build["properties"]!["memory"]!["properties"]));
        Assert.EndsWith($"project-{Projects.Project.Version}.json", (string)schema["$id"]!);
    }

    [Fact]
    public void The_repositorys_project_files_use_only_the_schemas_fields()
    {
        var schema = Schema();
        var top = Names(schema["properties"]);
        var build = schema["$defs"]!["build"]!["properties"]!;
        var memory = Names(build["memory"]!["properties"]);
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip };
        var files = ProjectFiles();
        Assert.NotEmpty(files);
        foreach (string file in files)
        {
            var project = JsonNode.Parse(File.ReadAllText(file), documentOptions: options)!.AsObject();
            Assert.All(project.Select(p => p.Key), k => Assert.True(top.Contains(k), $"{file}: '{k}'"));
            foreach (var (name, value) in project["builds"]!.AsObject())
            {
                Assert.All(value!.AsObject().Select(p => p.Key), k => Assert.True(build.AsObject().ContainsKey(k), $"{file}, {name}: '{k}'"));
                if (value["memory"] is JsonObject map)
                    Assert.All(map.Select(p => p.Key), k => Assert.True(memory.Contains(k), $"{file}, {name}: memory '{k}'"));
            }
        }
    }

    // ---------- The format's rules: the schema states them, and the compiler agrees ----------

    private const string Main = "\"main\": \"main.grousy\"";
    private const string Cart = "\"cartridge\": { \"board\": \"nrom\", \"options\": [ \"vertical\" ] }";

    /// <summary>
    /// Projects for each rule of the format the schema states beyond a field's type: the compiler's error code for each
    /// one it rejects, or null for one it accepts. Each project's builds are compiled, since some rules are checked when
    /// a build compiles.
    /// </summary>
    public static TheoryData<string, string?> FormatRules => new()
    {
        // A build's target and main: its own, or the top's.
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}} } } }""", null },
        { $$"""{ "target": "c64", {{Main}}, "builds": { "a": { } } }""", null },
        { $$"""{ "target": "c64", "builds": { "a": { {{Main}} }, "b": { "target": "atari", {{Main}} } } }""", null },
        { $$"""{ "builds": { "a": { {{Main}} } } }""", "E0796" },
        { $$"""{ {{Main}}, "builds": { "a": { } } }""", "E0796" },
        { $$"""{ "target": "c64", "builds": { "a": { "target": "atari", {{Main}} }, "b": { } } }""", "E0797" },
        { """{ "builds": { "a": { "target": "c64" } } }""", "E0797" },
        // A target is a name.
        { $$"""{ "builds": { "a": { "target": "C64", {{Main}} } } }""", "E0794" },
        { $$"""{ "target": "nes ", {{Main}}, "builds": { "a": { } } }""", "E0794" },
        // A cartridge names a board; its options are strings.
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, {{Cart}} } } }""", null },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "options": [ "vertical" ] } } } }""", "E0805" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "nrom", "options": "vertical" } } } }""", "E0803" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "nrom", "options": [ 1 ] } } } }""", "E0808" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "nrom", "mapper": 0 } } } }""", "E0804" },
        // The other rules of the reader.
        { """{ "builds": { } }""", "E0791" },
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}}, "variants": 1 } } }""", "E0904" },
        { $$"""{ "description": "a\rb", "builds": { "a": { "target": "c64", {{Main}} } } }""", "E0807" },
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}}, "description": "a\nb" } } }""", "E0807" },
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}}, "output": "game.prg" } } }""", "E0801" },
        { $$"""{ "builds": { "a b": { "target": "c64", {{Main}} } } }""", "E0792" },
        // .NET's '$' matches before a final line break; the schema's ECMAScript '$' does not.
        { $$"""{ "builds": { "a\n": { "target": "c64", {{Main}} } } }""", "E0792" },
        { $$"""{ "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/project-1.json\n", "builds": { "a": { "target": "c64", {{Main}} } } }""", "E0788" },
    };

    [Theory]
    [MemberData(nameof(FormatRules))]
    public void The_schema_and_the_compiler_agree_on_each_rule_of_the_format(string json, string? code)
    {
        var schemaErrors = new JsonSchema(Schema()).Errors(JsonNode.Parse(json));
        Assert.Equal(code, CompilerError(json));
        if (code is null) Assert.Empty(schemaErrors);
        else Assert.NotEmpty(schemaErrors);
    }

    // ---------- Platform facts: the compiler checks them, the schema does not ----------

    /// <summary>
    /// Projects that break a platform's rule, which the schema accepts and the compiler rejects with the code given
    /// (decision 2026-12-15, "the schema states the format, platforms give hints").
    /// </summary>
    public static TheoryData<string, string> PlatformRules => new()
    {
        // A target no platform has.
        { $$"""{ "builds": { "a": { "target": "vic20", {{Main}} } } }""", "E0794" },
        // A cartridge on a NES build, its own target or the top's, and on no other (E0562: no board in the platform's
        // platform.json; the C64's and the Atari's come with Cartridges 1).
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}} } } }""", "E0798" },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { } } }""", "E0798" },
        { $$"""{ "target": "c64", {{Main}}, "builds": { "a": { "target": "nes" } } }""", "E0798" },
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}}, {{Cart}} } } }""", "E0562" },
        { $$"""{ "target": "atari", {{Main}}, "builds": { "a": { {{Cart}} } } }""", "E0562" },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { "target": "apple2", {{Cart}} } } }""", "E0562" },
        // Bank and CHR areas belong to a cartridge, so to the NES.
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}}, "memory": { "banks": { "levels": "$8000..=$BFFF" } } } } }""", "E0569" },
        { $$"""{ "target": "c64", {{Main}}, "builds": { "a": { "memory": { "chr": { "tiles": "$0000..=$1FFF" } } } } }""", "E0569" },
        // The board's areas: banks on a board with banks, CHR ROM on a board with it, one of each.
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { {{Cart}}, "memory": { "banks": { "levels": "$8000..=$BFFF" } } } } }""", "E0573" },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "chr": { "tiles": "$0000..=$1FFF" } } } } }""", "E0577" },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { "cartridge": { "board": "uxrom", "options": [ "vertical" ] }, "memory": { "banks": { "a": "$8000..=$BFFF", "b": "$8000..=$BFFF" } } } } }""", "E0575" },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { {{Cart}}, "memory": { "chr": { "a": "$0000..=$0FFF", "b": "$1000..=$1FFF" } } } } }""", "E0579" },
        // The board and its options.
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "axrom", "options": [ "vertical" ] } } } }""", "E0564" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "nrom" } } } }""", "E0727" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "nrom", "options": [ ] } } } }""", "E0727" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "nrom", "options": [ "diagonal" ] } } } }""", "E0565" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "nrom", "options": [ "vertical", "horizontal" ] } } } }""", "E0566" },
        // A variant: no built-in platform has one.
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}}, "variants": [ "pal" ] } } }""", "E0905" },
    };

    [Theory]
    [MemberData(nameof(PlatformRules))]
    public void The_schema_accepts_what_breaks_a_platforms_rule_and_the_compiler_rejects_it(string json, string code)
    {
        Assert.Empty(new JsonSchema(Schema()).Errors(JsonNode.Parse(json)));
        Assert.Equal(code, CompilerError(json));
    }

    /// <summary>The first error code the compiler gives for the project <paramref name="json"/>, reading it and compiling each build; null when there is none.</summary>
    private string? CompilerError(string json)
    {
        File.WriteAllText(Path.Combine(_dir.FullName, "main.grousy"), "var out: u8\nfn main() { out = 1 }\n");
        string path = Path.Combine(_dir.FullName, Projects.Project.FileName);
        File.WriteAllText(path, json);
        try
        {
            foreach (var build in Projects.Project.Read(path).Builds)
                GrousyCompiler.Compile(File.ReadAllText(build.Main), new() { SourcePath = build.Main, Build = build });
            return null;
        }
        catch (CompileError e) { return e.Parts.Code; }
    }

    private static List<string> Examples(JsonNode? field) => [.. field!["examples"]!.AsArray().Select(e => (string)e!)];

    [Fact]
    public void The_schemas_hints_list_every_target_board_and_option()
    {
        var defs = Schema()["$defs"]!;
        Assert.Equal(Targets.All.Select(p => p.Name), Examples(defs["target"]));
        var cartridge = defs["cartridge"]!["properties"]!;
        Assert.Equal(Targets.All.SelectMany(p => p.Boards).Select(b => b.Name).Distinct(), Examples(cartridge["board"]));
        Assert.Equal(Options, Examples(cartridge["options"]!["items"]));
    }

    /// <summary>Every option of every built-in board, once.</summary>
    private static IEnumerable<string> Options => Targets.All.SelectMany(p => p.Boards).SelectMany(b => b.AllOptions).Select(o => o.Name).Distinct();

    [Fact]
    public void The_schemas_validation_names_no_target_board_or_option()
    {
        var facts = Targets.All.Select(p => p.Name).Concat(Targets.All.SelectMany(p => p.Boards).Select(b => b.Name)).Concat(Options).ToHashSet();
        var found = new List<string>();
        Walk(Schema(), "", facts, found);
        Assert.Empty(found);
        Assert.Null(Schema()["$defs"]!["nesBuild"]);
        Assert.Null(Schema()["$defs"]!["otherBuild"]);
    }

    [Fact]
    public void The_search_for_names_looks_inside_fields_named_like_annotations()
    {
        var schema = Schema();
        schema["properties"]!["description"]!["enum"] = new JsonArray("nes");
        schema["properties"]!["title"] = new JsonObject { ["const"] = "c64" };
        var found = new List<string>();
        Walk(schema, "", new HashSet<string> { "nes", "c64" }, found);
        Assert.Equal(["/properties/description/enum/0: nes", "/properties/title/const: c64"], found);
    }

    /// <summary>Adds to <paramref name="found"/> each string in <paramref name="node"/> that is in <paramref name="facts"/>, skipping annotations.
    /// <paramref name="names"/> is true for the children of <c>properties</c>, <c>$defs</c> and <c>patternProperties</c>, whose keys are names, not keywords.</summary>
    private static void Walk(JsonNode? node, string at, HashSet<string> facts, List<string> found, bool names = false)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (key, value) in o)
                    if (names || key is not ("description" or "title" or "examples"))
                        Walk(value, $"{at}/{key}", facts, found, !names && key is "properties" or "$defs" or "patternProperties");
                break;
            case JsonArray a:
                for (int i = 0; i < a.Count; i++) Walk(a[i], $"{at}/{i}", facts, found);
                break;
            case JsonValue v when v.GetValueKind() == JsonValueKind.String && facts.Contains((string)v!):
                found.Add($"{at}: {(string)v!}");
                break;
        }
    }

    [Fact]
    public void The_schema_accepts_the_repositorys_project_files()
    {
        var schema = new JsonSchema(Schema());
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip };
        foreach (string file in ProjectFiles())
        {
            var errors = schema.Errors(JsonNode.Parse(File.ReadAllText(file), documentOptions: options));
            Assert.True(errors.Count == 0, $"{file}: {string.Join("; ", errors)}");
        }
    }

    private static List<string> ProjectFiles() =>
        new[] { "examples", "validation" }.SelectMany(d => Directory.GetFiles(Path.Combine(Root(), d), "grousy.json", SearchOption.AllDirectories)).ToList();
}
