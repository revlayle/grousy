using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;

namespace Grousy.Compiler.Tests;

/// <summary>The release (roadmap: release follow-up): the versions that must agree, and the release workflow's tests.</summary>
public class ReleaseTests
{
    private static readonly string Root = Path.GetDirectoryName(ValidationTests.FindRepositoryFolder("src"))!;

    /// <summary>
    /// The Claude Code plugin follows the latest release (decision 2026-12-08): the version in
    /// src/Directory.Build.props (what grousy --version prints), plugin.json's version and the marketplace's tag
    /// for the grousy plugin are set together in the commit that prepares a release.
    /// </summary>
    [Fact]
    public void The_build_the_plugin_and_the_marketplace_name_the_same_version()
    {
        string version = XDocument.Load(Path.Combine(Root, "src", "Directory.Build.props")).Descendants("Version").Single().Value;

        using var plugin = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, ".claude-plugin", "plugin.json")));
        Assert.Equal(version, plugin.RootElement.GetProperty("version").GetString());

        using var marketplace = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, ".claude-plugin", "marketplace.json")));
        var grousy = marketplace.RootElement.GetProperty("plugins").EnumerateArray()
            .Single(p => p.GetProperty("name").GetString() == "grousy");
        var source = grousy.GetProperty("source");
        Assert.Equal("github", source.GetProperty("source").GetString());
        Assert.Equal("revlayle/grousy", source.GetProperty("repo").GetString());
        Assert.Equal("v" + version, source.GetProperty("ref").GetString());

        Assert.Equal(version, Grousy.Compiler.Tools.Cli.Version);
    }

    /// <summary>
    /// The workflow runs the whole suite on Linux, and on Windows and macOS only the test classes marked
    /// [Trait("EveryOs", "true")]: the ones that touch the machine (the CLI, the published build, files and paths).
    /// The filter must name that trait and select those classes, so the job never passes by running nothing.
    /// </summary>
    [Fact]
    public void The_workflows_tests_on_every_machine_select_the_classes_that_touch_it()
    {
        string workflow = File.ReadAllText(Path.Combine(Root, ".github", "workflows", "release.yml"));
        Assert.Contains("--filter \"EveryOs=true\"", workflow);

        var marked = typeof(ReleaseTests).Assembly.GetTypes()
            .Where(t => t.GetCustomAttributesData().Any(a => a.AttributeType == typeof(TraitAttribute)
                && a.ConstructorArguments.Select(c => c.Value as string).SequenceEqual(["EveryOs", "true"])))
            .ToList();
        Assert.Superset(new HashSet<string> { "CliTests", "PublishedBuildTests", "ExampleBuildTests", "PlatformFolderTests", "ModuleTests",
            "RunToolTests", "BenchToolTests", "LineTableTests" },
            marked.Select(t => t.Name).ToHashSet());
        foreach (var type in marked)
            Assert.True(type.GetMethods().Any(m => m.GetCustomAttributes<FactAttribute>().Any()), $"{type.Name} has no tests");
    }
}
