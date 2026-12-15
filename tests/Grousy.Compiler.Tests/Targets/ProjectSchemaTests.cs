using System.Text.Json;
using Grousy.Compiler.Syntax;
using System.Text.Json.Nodes;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The published JSON schema of the project file, <c>schema/project-1.json</c> (spec 12.4; roadmap "Project files"),
/// names the fields the compiler reads, and the repository's project files use only those. It states every rule of
/// the file's shape that JSON Schema can express, conditional ones included, and agrees with the compiler on each
/// (decision 2026-12-15, "the schema states the format's rules").
/// </summary>
[Trait("EveryOs", "true")]
public sealed class ProjectSchemaTests : TempFolderTest
{
    private static string Root()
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
        Assert.Equal(["$schema", "builds", "default", "description", "main", "output", "target", "warnings"], Names(schema["properties"]));
        var build = schema["$defs"]!["build"]!;
        Assert.Equal(["cartridge", "description", "main", "memory", "output", "target", "variant", "warnings"], Names(build["properties"]));
        Assert.Equal(["banks", "chr", "overlays", "program", "regions", "reserved", "volatile", "zeropage"], Names(build["properties"]!["memory"]!["properties"]));
        Assert.Equal(Platform.All.Select(p => p.Name), schema["$defs"]!["target"]!["enum"]!.AsArray().Select(t => (string)t!));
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

    // ---------- The rules the schema states, and the compiler agrees ----------

    private const string Main = "\"main\": \"main.grousy\"";
    private const string Cart = "\"cartridge\": { \"board\": \"nrom\", \"options\": [ \"vertical\" ] }";

    /// <summary>
    /// Projects for each rule the schema states beyond a field's type: the compiler's error code for each one it rejects,
    /// or null for one it accepts. Each project's builds are compiled, since some rules (the board, its options) are
    /// checked when a build compiles.
    /// </summary>
    public static TheoryData<string, string?> Rules => new()
    {
        // A build's target and main: its own, or the top's.
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}} } } }""", null },
        { $$"""{ "target": "c64", {{Main}}, "builds": { "a": { } } }""", null },
        { $$"""{ "target": "c64", "builds": { "a": { {{Main}} }, "b": { "target": "atari", {{Main}} } } }""", null },
        { $$"""{ "builds": { "a": { {{Main}} } } }""", "E0796" },
        { $$"""{ {{Main}}, "builds": { "a": { } } }""", "E0796" },
        { $$"""{ "target": "c64", "builds": { "a": { "target": "atari", {{Main}} }, "b": { } } }""", "E0797" },
        { """{ "builds": { "a": { "target": "c64" } } }""", "E0797" },
        // A cartridge on a NES build, its own target or the top's, and on no other (E0563 on the C64 and Atari, whose
        // cartridges are not supported yet; E0562 on the Apple II, which has none).
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, {{Cart}} } } }""", null },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { {{Cart}} }, "b": { "target": "c64" } } }""", null },
        { $$"""{ "target": "c64", {{Main}}, "builds": { "a": { "target": "nes", {{Cart}} } } }""", null },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}} } } }""", "E0798" },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { } } }""", "E0798" },
        { $$"""{ "target": "c64", {{Main}}, "builds": { "a": { "target": "nes" } } }""", "E0798" },
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}}, {{Cart}} } } }""", "E0563" },
        { $$"""{ "target": "atari", {{Main}}, "builds": { "a": { {{Cart}} } } }""", "E0563" },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { "target": "apple2", {{Cart}} } } }""", "E0562" },
        // Bank and CHR areas belong to a cartridge, so to the NES.
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { "cartridge": { "board": "uxrom", "options": [ "vertical" ] }, "memory": { "banks": { "levels": "$8000..=$BFFF" } } } } }""", null },
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}}, "memory": { "banks": { "levels": "$8000..=$BFFF" } } } } }""", "E0569" },
        { $$"""{ "target": "c64", {{Main}}, "builds": { "a": { "memory": { "chr": { "tiles": "$0000..=$1FFF" } } } } }""", "E0569" },
        // The board's areas: banks on a board with banks, CHR ROM on a board with it, one of each.
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { {{Cart}}, "memory": { "chr": { "tiles": "$0000..=$1FFF" } } } } }""", null },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { {{Cart}}, "memory": { "banks": { "levels": "$8000..=$BFFF" } } } } }""", "E0573" },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { "cartridge": { "board": "mmc1", "options": [ "vertical" ] }, "memory": { "chr": { "tiles": "$0000..=$1FFF" } } } } }""", "E0577" },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { "cartridge": { "board": "uxrom", "options": [ "vertical" ] }, "memory": { "banks": { "a": "$8000..=$BFFF", "b": "$8000..=$BFFF" } } } } }""", "E0575" },
        { $$"""{ "target": "nes", {{Main}}, "builds": { "a": { {{Cart}}, "memory": { "chr": { "a": "$0000..=$0FFF", "b": "$1000..=$1FFF" } } } } }""", "E0579" },
        // The cartridge: a board, and one mirroring.
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "axrom", "options": [ "vertical" ] } } } }""", "E0564" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "options": [ "vertical" ] } } } }""", "E0805" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "nrom" } } } }""", "E0727" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "nrom", "options": [ ] } } } }""", "E0727" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "nrom", "options": [ "diagonal" ] } } } }""", "E0565" },
        { $$"""{ "builds": { "a": { "target": "nes", {{Main}}, "cartridge": { "board": "nrom", "options": [ "vertical", "horizontal" ] } } } }""", "E0566" },
        // The other rules of the reader.
        { """{ "builds": { } }""", "E0791" },
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}}, "variant": "pal" } } }""", "E0800" },
        { $$"""{ "description": "a\rb", "builds": { "a": { "target": "c64", {{Main}} } } }""", "E0807" },
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}}, "description": "a\nb" } } }""", "E0807" },
        { $$"""{ "builds": { "a": { "target": "c64", {{Main}}, "output": "game.prg" } } }""", "E0801" },
        { $$"""{ "builds": { "a b": { "target": "c64", {{Main}} } } }""", "E0792" },
        // .NET's '$' matches before a final line break; the schema's ECMAScript '$' does not.
        { $$"""{ "builds": { "a\n": { "target": "c64", {{Main}} } } }""", "E0792" },
        { $$"""{ "$schema": "https://grousy.dev/schema/project-1.json\n", "builds": { "a": { "target": "c64", {{Main}} } } }""", "E0788" },
    };

    [Theory]
    [MemberData(nameof(Rules))]
    public void The_schema_and_the_compiler_agree_on_each_rule(string json, string? code)
    {
        var schemaErrors = new JsonSchema(Schema()).Errors(JsonNode.Parse(json));
        Assert.Equal(code, CompilerError(json));
        if (code is null) Assert.Empty(schemaErrors);
        else Assert.NotEmpty(schemaErrors);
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

    [Fact]
    public void The_schemas_boards_and_options_are_the_platforms()
    {
        var cartridge = Schema()["$defs"]!["cartridge"]!["properties"]!;
        var boards = Platform.All.SelectMany(p => p.Boards).Select(b => b.Name);
        Assert.Equal(boards, cartridge["board"]!["enum"]!.AsArray().Select(b => (string)b!));
        Assert.Equal(Board.Mirroring, cartridge["options"]!["items"]!["enum"]!.AsArray().Select(o => (string)o!));
        // The boards with banks and with CHR ROM, which the schema's rules on the board's areas name.
        Assert.Equal(["uxrom", "mmc1"], Platform.Nes.Boards.Where(b => b.BankArea is not null).Select(b => b.Name));
        Assert.Equal(["nrom"], Platform.Nes.Boards.Where(b => b.ChrRom).Select(b => b.Name));
        // The NES is the one platform with cartridges, which the schema's conditional rules name.
        Assert.Equal(["nes"], Platform.All.Where(p => p.Boards.Count > 0).Select(p => p.Name));
        Assert.Equal(["nes"], Platform.All.Where(p => p.CartridgeRequired).Select(p => p.Name));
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
