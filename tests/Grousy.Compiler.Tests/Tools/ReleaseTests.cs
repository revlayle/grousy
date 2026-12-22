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

    /// <summary>
    /// The guide in the release zips (roadmap: the guide in the release): release-links.ps1 turns the links that
    /// leave the zip into GitHub addresses, in the zip's copies of the guide and README.md, and leaves the others.
    /// </summary>
    [PwshFact]
    public void The_zips_links_name_a_file_in_the_zip_or_a_GitHub_address()
    {
        string zip = ZipFolder();
        try
        {
            Assert.Equal(1, Links(zip).Exit);       // as in the repository, links leave the zip

            var (exit, output) = Links(zip, "-Ref", "v9.9.9");
            Assert.True(exit == 0, output);
            (exit, output) = Links(zip);
            Assert.True(exit == 0, output);

            const string gitHub = "https://github.com/revlayle/grousy";
            string readme = File.ReadAllText(Path.Combine(zip, "README.md"));
            Assert.Contains($"]({gitHub}/blob/v9.9.9/docs/spec-v0.md)", readme);
            Assert.Contains($"]({gitHub}/tree/v9.9.9/examples)", readme);
            Assert.Contains("](docs/guide/README.md)", readme);
            Assert.Contains("](LICENSE)", readme);
            Assert.Contains("](lib/LICENSE)", readme);
            Assert.Contains("<img src=\"docs/logo.svg\"", readme);

            string guide = File.ReadAllText(Path.Combine(zip, "docs", "guide", "README.md"));
            Assert.Contains($"]({gitHub}/blob/v9.9.9/docs/spec-v0.md)", guide);
            Assert.Contains($"]({gitHub}/blob/v9.9.9/.claude/skills/grousy/SKILL.md)", guide);
            Assert.Contains("](01-getting-started.md)", guide);
            Assert.Contains("<img src=\"../logo.svg\"", guide);
            Assert.Contains("](../../README.md)", File.ReadAllText(Path.Combine(zip, "docs", "guide", "01-getting-started.md")));
        }
        finally { Directory.Delete(zip, recursive: true); }
    }

    /// <summary>Each kind of link, with and without a section; code is left alone, and a link that names nothing in
    /// the repository either is not hidden behind a GitHub address: the check names its file and the link.</summary>
    [PwshFact]
    public void The_link_check_fails_on_a_broken_link()
    {
        string zip = ZipFolder();
        try
        {
            string page = Path.Combine(zip, "docs", "guide", "links.md");
            File.WriteAllText(page, """
                [a](../spec-v0.md#types) ![b](../../editors/vscode/package.json) [`c`](../../examples/c64/ "title")
                <a href="../decisions.md">d</a> [e](02-language.md#names) [f](#here) [g](https://grousy.dev/x) [h][1]
                `[i](../none.md)`

                ```
                [j](../none.md)
                ```

                [1]: ../workflow.md
                """.ReplaceLineEndings("\n"));
            var (exit, output) = Links(zip, "-Ref", "abc123");
            Assert.True(exit == 0, output);
            const string at = "https://github.com/revlayle/grousy/blob/abc123/";
            Assert.Equal($$"""
                [a]({{at}}docs/spec-v0.md#types) ![b]({{at}}editors/vscode/package.json) [`c`](https://github.com/revlayle/grousy/tree/abc123/examples/c64 "title")
                <a href="{{at}}docs/decisions.md">d</a> [e](02-language.md#names) [f](#here) [g](https://grousy.dev/x) [h][1]
                `[i](../none.md)`

                ```
                [j](../none.md)
                ```

                [1]: {{at}}docs/workflow.md
                """.ReplaceLineEndings("\n"), File.ReadAllText(page));
            Assert.Equal(0, Links(zip).Exit);

            // Not in the repository, in the wrong case, and above the root.
            string[] broken = ["../spec-v9.md#types", "02-Language.md", "../../../outside.md"];
            File.WriteAllText(page, string.Join("\n", broken.Select(b => $"[x]({b})")));
            Assert.Equal(0, Links(zip, "-Ref", "abc123").Exit);
            (exit, output) = Links(zip);
            Assert.Equal(1, exit);
            foreach (string b in broken) Assert.Contains($"docs/guide/links.md: the link '{b}'", output);
            Assert.Contains("Broken links: 3", output);

            File.Delete(Path.Combine(zip, "docs", "guide", "README.md"));
            (exit, output) = Links(zip);
            Assert.Equal(1, exit);
            Assert.Contains("docs/guide/README.md is not in the zip", output);
        }
        finally { Directory.Delete(zip, recursive: true); }
    }

    /// <summary>The files of a release zip that links can name, without the published compiler: as release.yml copies them.</summary>
    private static string ZipFolder()
    {
        string zip = Directory.CreateTempSubdirectory("grousy-zip-").FullName;
        foreach (string folder in new[] { "lib", "platforms", "labels", "docs/guide" })
        {
            foreach (string file in Directory.GetFiles(Path.Combine(Root, folder), "*", SearchOption.AllDirectories))
                CopyTo(file, Path.Combine(zip, Path.GetRelativePath(Root, file)));
        }
        foreach (string file in new[] { "README.md", "LICENSE", "docs/logo.svg" }) CopyTo(Path.Combine(Root, file), Path.Combine(zip, file));
        return zip;

        static void CopyTo(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(from, to);
        }
    }

    private static (int Exit, string Output) Links(string zip, params string[] arguments)
    {
        var start = new System.Diagnostics.ProcessStartInfo("pwsh") { UseShellExecute = false, RedirectStandardOutput = true };
        string script = Path.Combine(Root, ".github", "workflows", "release-links.ps1");
        foreach (string a in new[] { "-NoProfile", "-File", script, "-Zip", zip }.Concat(arguments)) start.ArgumentList.Add(a);
        using var process = System.Diagnostics.Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }

    /// <summary>A test of a script that the release workflow runs: skipped on a machine without PowerShell 7.</summary>
    private sealed class PwshFactAttribute : FactAttribute
    {
        public PwshFactAttribute()
        {
            string[] names = ["pwsh", "pwsh.exe"];
            if (!(Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                .Any(folder => names.Any(name => File.Exists(Path.Combine(folder, name)))))
                Skip = "Runs with PowerShell 7 (pwsh) on the PATH";
        }
    }
}
