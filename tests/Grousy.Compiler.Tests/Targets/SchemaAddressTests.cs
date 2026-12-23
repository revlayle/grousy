using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The published address of the JSON schemas (decision 2026-12-23, "the schemas' address"): jsDelivr's copy of
/// <c>schema/</c>. A file that names a schema <c>schema/</c> does not have gets no completion and no checks in an editor,
/// and nothing else says so, since the compiler never fetches the address.
/// </summary>
public sealed partial class SchemaAddressTests
{
    private const string Address = "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/";

    /// <summary>Folders that hold no source: build outputs, packages and logs.</summary>
    private static readonly HashSet<string> Generated = ["bin", "obj", "build", "dist", "out", "node_modules", "TestResults", "cycle-logs"];

    private static readonly string Root = ProjectSchemaTests.Root();

    /// <summary>The repository's files with one of <paramref name="extensions"/>, relative to its root with '/', without generated ones.</summary>
    private static List<string> Files(params string[] extensions)
    {
        var files = new List<string>();
        void Add(string folder)
        {
            files.AddRange(Directory.GetFiles(folder).Where(f => extensions.Contains(Path.GetExtension(f))));
            foreach (string sub in Directory.GetDirectories(folder))
                if (Path.GetFileName(sub) is var name && !Generated.Contains(name) && name is not (".git" or ".vs")) Add(sub);
        }
        Add(Root);
        return [.. files.Select(f => Path.GetRelativePath(Root, f).Replace('\\', '/')).Order(StringComparer.Ordinal)];
    }

    [GeneratedRegex("""
        "\$schema": *"([^"]*)"
        """)]
    private static partial Regex SchemaField();

    /// <summary>
    /// What is wrong with a <c>$schema</c> address, or null: it is the published address of a file in <c>schema/</c>, or a
    /// format that is not Grousy's (JSON Schema's own, and the editor's grammar).
    /// </summary>
    private static string? Problem(string address)
    {
        if (address.StartsWith("https://json-schema.org/", StringComparison.Ordinal) || address.EndsWith("/tmlanguage.json", StringComparison.Ordinal)) return null;
        if (!address.StartsWith(Address, StringComparison.Ordinal)) return "is not at the published address";
        // Compared with the folder's names, since the address's case matters and Windows's files' does not.
        return Directory.GetFiles(Path.Combine(Root, "schema")).Select(Path.GetFileName).Contains(address[Address.Length..]) ? null : "names no file in schema/";
    }

    /// <summary>Every <c>$schema</c> in the JSON files, and in the examples of the Markdown ones; release notes and reviews stay as written.</summary>
    [Fact]
    public void Every_schema_address_names_a_file_in_schema()
    {
        int count = 0;
        var wrong = new List<string>();
        foreach (string file in Files(".json", ".md"))
        {
            if (file.StartsWith("docs/release-notes/", StringComparison.Ordinal) || file.StartsWith("docs/reviews/", StringComparison.Ordinal)) continue;
            foreach (Match m in SchemaField().Matches(File.ReadAllText(Path.Combine(Root, file))))
            {
                count++;
                if (Problem(m.Groups[1].Value) is { } problem) wrong.Add($"{file}: '{m.Groups[1].Value}' {problem}");
            }
        }
        Assert.True(count > 25, $"only {count} addresses found");
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {count}:\n{string.Join("\n", wrong)}");
    }

    [Theory]
    [InlineData(Address + "project-1.json", null)]
    [InlineData(Address + "project-2.json", "names no file in schema/")]
    [InlineData(Address + "Project-1.json", "names no file in schema/")]
    [InlineData("https://example.com/schema/project-1.json", "is not at the published address")]
    [InlineData("../../schema/project-1.json", "is not at the published address")]
    public void The_check_finds_a_wrong_address(string address, string? problem) => Assert.Equal(problem, Problem(address));

    /// <summary>The first address was a placeholder on a domain that does not exist; only docs/ may still name it, as history.</summary>
    [Fact]
    public void No_file_outside_docs_names_the_old_address()
    {
        string old = "grousy.dev" + "/schema";
        var files = Files(".json", ".md", ".cs", ".ts", ".ps1", ".yml", ".grousy", ".csproj")
            .Where(f => !f.StartsWith("docs/", StringComparison.Ordinal) && File.ReadAllText(Path.Combine(Root, f)).Contains(old, StringComparison.Ordinal)).ToList();
        Assert.True(files.Count == 0, $"{files.Count} files:\n{string.Join("\n", files)}");
    }

    /// <summary>E0835 tells the writer of a platform.json which address to write.</summary>
    [Fact]
    public void The_message_for_a_wrong_platform_version_gives_the_published_address()
    {
        var folder = Directory.CreateTempSubdirectory("grousy-schema");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, PlatformFile.FileName), """{ "$schema": "platform-2.json" }""");
            var e = Assert.Throws<CompileError>(() => PlatformFile.Read(folder.FullName));
            string message = e.All.Single(x => x.Parts.Code == "E0835").Message;
            string address = Regex.Match(message, "https://[^\"]*").Value;
            Assert.Null(Problem(address));
            Assert.EndsWith("/platform-1.json", address);
        }
        finally { folder.Delete(true); }
    }

    /// <summary>
    /// The VS Code extension brings the project schema for a grousy.json without <c>$schema</c>. The file is copied from
    /// <c>schema/</c> when the extension is built (<c>vscode:prepublish</c>, which vsce runs), so there is one source. A
    /// platform.json is not matched: other tools use that name.
    /// </summary>
    [Fact]
    public void The_VS_Code_extension_carries_the_project_schema()
    {
        string extension = Path.Combine(Root, "editors", "vscode");
        var package = JsonNode.Parse(File.ReadAllText(Path.Combine(extension, "package.json")))!;
        var validation = Assert.Single(package["contributes"]!["jsonValidation"]!.AsArray())!;
        Assert.Equal(Project.FileName, (string)validation["fileMatch"]!);
        string url = (string)validation["url"]!;
        string name = $"project-{Project.Version}.json";
        Assert.Equal($"./schema/{name}", url);
        Assert.True(File.Exists(Path.Combine(Root, "schema", name)));
        string copy = (string)package["scripts"]!["schema"]!;
        Assert.Contains($"'../../schema/{name}','schema/{name}'", copy);
        Assert.Equal("npm run schema", (string)package["scripts"]!["vscode:prepublish"]!);
        Assert.Contains("schema/", File.ReadAllLines(Path.Combine(extension, ".gitignore")));
        Assert.DoesNotContain(File.ReadAllLines(Path.Combine(extension, ".vscodeignore")), l => l.StartsWith("schema", StringComparison.Ordinal));
    }
}
