using System.Text.RegularExpressions;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Roadmap "Release check": every example in <c>examples/</c> builds as its project file's builds (spec 12.4), with its
/// overlays, plug-ins and binaries, and every module is built through a main file that imports it.
/// </summary>
[Trait("EveryOs", "true")]
public sealed class ExampleBuildTests
{
    private static readonly string[] Platforms = Targets.All.Select(p => p.Name).ToArray();

    /// <summary>A file with <c>fn main()</c> or an <c>export</c> line is a program; the rest are modules.</summary>
    private static bool IsProgram(string file) =>
        Regex.IsMatch(File.ReadAllText(file), @"^\s*(fn\s+main\s*\(|export\b)", RegexOptions.Multiline);

    /// <summary>Every build of every project file under <paramref name="root"/>, each project's in the file's order.</summary>
    private static IEnumerable<Projects.ProjectBuild> Builds(string root) =>
        Directory.EnumerateFiles(root, Projects.Project.FileName, SearchOption.AllDirectories).Order()
            .SelectMany(p => Projects.Project.Read(p).Builds);

    /// <summary>
    /// Question 221, with project files (spec 12.4): every program in <c>examples/</c> and <c>validation/</c> is the main
    /// file of a build in its nearest project file, so a plain <c>grousy file.grousy</c> and the language server know its
    /// target. A program under <c>examples/&lt;machine&gt;/</c> or <c>validation/&lt;machine&gt;/</c>, or in a platform
    /// folder, is built for that machine only.
    /// </summary>
    [Theory]
    [InlineData("examples")]
    [InlineData("validation")]
    public void Every_program_is_a_build_of_its_project(string folder)
    {
        string root = ValidationTests.FindRepositoryFolder(folder);
        var wrong = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.grousy", SearchOption.AllDirectories).Order().Where(IsProgram))
        {
            string name = Path.GetRelativePath(root, file);
            var builds = Projects.Project.Find(file) is { } project ? Projects.Project.Read(project).BuildsOf(file) : [];
            var machines = name.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[..^1].Where(Platforms.Contains).ToList();
            if (builds.Count == 0) wrong.Add($"{name}: no build");
            else if (machines.Count > 0 && builds.Any(b => b.Platform.Name != machines[^1]))
                wrong.Add($"{name}: built for {string.Join(", ", builds.Select(b => b.Platform.Name))}, not only the {machines[^1]}");
        }
        Assert.Empty(wrong);
    }

    [Fact]
    public void Every_example_builds_for_its_platforms()
    {
        string examples = ValidationTests.FindRepositoryFolder("examples");
        var copy = Directory.CreateTempSubdirectory("grousy-examples-");
        try
        {
            // The sources and data, not the outputs of earlier builds: a file named as a .grousy file beside it, and the
            // API modules the compiler writes (not committed), which the builds below write again.
            foreach (var file in Directory.EnumerateFiles(examples, "*", SearchOption.AllDirectories))
            {
                // The sample package's plug-in, vic20.dll beside vic20.grousy, is not an output; the package's own sources are read
                // in the folder that building it puts together (packages/build/vic20).
                if (Path.GetRelativePath(examples, file).StartsWith(Path.Combine("packages", "vic20") + Path.DirectorySeparatorChar)) continue;
                if (Path.GetExtension(file) != ".dll" && (Path.GetExtension(file) != ".grousy" ? File.Exists(Path.ChangeExtension(file, ".grousy"))
                    : File.ReadLines(file).FirstOrDefault()?.Contains("written by the Grousy compiler") == true)) continue;
                string to = Path.Combine(copy.FullName, Path.GetRelativePath(examples, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }
            var grousy = Directory.EnumerateFiles(copy.FullName, "*.grousy", SearchOption.AllDirectories).ToHashSet();
            var pending = Builds(copy.FullName).ToList();
            Assert.Equal(Directory.EnumerateFiles(copy.FullName, "*.grousy", SearchOption.AllDirectories).Where(IsProgram).Order(),
                pending.Select(b => b.Main).Distinct().Order());
            Assert.True(pending.Count >= 30, $"{pending.Count} builds found");

            // A build that needs another's output (a binary's file or its API module) fails until that one is built.
            var read = new HashSet<string>();
            var failed = new Dictionary<string, string>();
            while (pending.Count > 0)
            {
                var next = new List<Projects.ProjectBuild>();
                foreach (var build in pending)
                {
                    string file = build.Main;
                    var platform = build.Platform;
                    string key = $"{Path.GetRelativePath(copy.FullName, file)} ({platform.Name})";
                    try
                    {
                        var result = GrousyCompiler.Compile(File.ReadAllText(file), new() { Platform = platform, SourcePath = file, Build = build });
                        string dir = Path.GetDirectoryName(file)!;
                        string extension = result.HaltAddress < 0 ? platform.BinaryExtension : platform.FileExtension;
                        // The build's files in its folder, the API module next to the main file, as the CLI writes them (spec 12.4).
                        Directory.CreateDirectory(build.Folder);
                        File.WriteAllBytes(build.OutputBase + extension, result.File);
                        foreach (var overlay in result.Overlays)
                            File.WriteAllBytes(Path.Combine(build.Folder, overlay.Name + platform.BinaryExtension), overlay.File);
                        if (result.ApiModule is not null)
                            File.WriteAllText(Path.Combine(dir, result.ApiModuleName + ".grousy"), result.ApiModule);
                        read.UnionWith(result.SourceFiles.Select(Path.GetFullPath));
                        failed.Remove(key);
                    }
                    catch (CompileError e)
                    {
                        failed[key] = e.Message;
                        next.Add(build);
                    }
                }
                if (next.Count == pending.Count) break;
                pending = next;
            }
            Assert.True(failed.Count == 0, string.Join("\n", failed.Select(f => $"{f.Key}: {f.Value}")));

            // Every module is read by some build.
            Assert.Empty(grousy.Where(f => !read.Contains(Path.GetFullPath(f))).Select(f => Path.GetRelativePath(copy.FullName, f)));
        }
        finally { copy.Delete(recursive: true); }
    }
}
