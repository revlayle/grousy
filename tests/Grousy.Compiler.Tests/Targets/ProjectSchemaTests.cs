using System.Text.Json;
using System.Text.Json.Nodes;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The published JSON schema of the project file, <c>schema/project-1.json</c> (spec 12.4; roadmap "Project files"),
/// names the fields the compiler reads, and the repository's project files use only those.
/// </summary>
public sealed class ProjectSchemaTests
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
        var files = new[] { "examples", "validation" }.SelectMany(d => Directory.GetFiles(Path.Combine(Root(), d), "grousy.json", SearchOption.AllDirectories)).ToList();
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
}
