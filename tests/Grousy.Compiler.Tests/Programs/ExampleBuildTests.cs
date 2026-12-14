using System.Text.RegularExpressions;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Roadmap "Release check": every example in <c>examples/</c> builds for each platform it is written for, with its
/// overlays, plug-ins and binaries, and every module is built through a main file that imports it.
/// </summary>
[Trait("EveryOs", "true")]
public sealed class ExampleBuildTests
{
    private static readonly string[] Platforms = Platform.All.Select(p => p.Name).ToArray();

    /// <summary>
    /// A file with <c>fn main()</c> or an <c>export</c> line is built; the rest are modules. A file under
    /// <c>examples/&lt;platform&gt;/</c> or in a platform folder is built for that platform; a main file next to platform
    /// folders (smashy smashy's <c>src/main.grousy</c>) for each of them that has no main file of its own.
    /// </summary>
    private static IEnumerable<(string File, Platform Platform)> Builds(string root)
    {
        foreach (var file in Directory.EnumerateFiles(root, "*.grousy", SearchOption.AllDirectories).Order())
        {
            if (!Regex.IsMatch(File.ReadAllText(file), @"^\s*(fn\s+main\s*\(|export\b)", RegexOptions.Multiline)) continue;
            var parts = Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var named = parts[..^1].Where(Platforms.Contains).ToList();
            if (named.Count > 0)
            {
                yield return (file, Platform.ByName(named[^1])!);
                continue;
            }
            string dir = Path.GetDirectoryName(file)!;
            foreach (var name in Platforms)
                if (Directory.Exists(Path.Combine(dir, name)) && !File.Exists(Path.Combine(dir, name, Path.GetFileName(file))))
                    yield return (file, Platform.ByName(name)!);
        }
    }

    /// <summary>Question 221: each main file in <c>examples/&lt;machine&gt;/</c> names its machine as the default target.</summary>
    [Theory]
    [InlineData("c64")]
    [InlineData("atari")]
    [InlineData("nes")]
    [InlineData("apple2")]
    public void The_examples_of_one_machine_name_it_as_the_default_target(string platform)
    {
        string folder = Path.Combine(ValidationTests.FindRepositoryFolder("examples"), platform);
        var mains = Directory.EnumerateFiles(folder, "*.grousy")
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"^\s*(fn\s+main\s*\(|export\b)", RegexOptions.Multiline)).ToList();
        Assert.NotEmpty(mains);
        Assert.Empty(mains.Where(f => GrousyCompiler.DefaultTargetName(File.ReadAllText(f)) != platform).Select(Path.GetFileName));
    }

    /// <summary>
    /// Each program under <c>validation/&lt;machine&gt;/</c> names its machine as the default target, so the language
    /// server opens it for that machine. <c>validation/all/</c>'s programs build for several machines and do not.
    /// </summary>
    [Theory]
    [InlineData("c64")]
    [InlineData("atari")]
    [InlineData("nes")]
    [InlineData("apple2")]
    public void The_validation_programs_of_one_machine_name_it_as_the_default_target(string platform)
    {
        string folder = Path.Combine(ValidationTests.FindRepositoryFolder("validation"), platform);
        var mains = Directory.EnumerateDirectories(folder).Select(d => Path.Combine(d, "src", "main.grousy")).ToList();
        Assert.NotEmpty(mains);
        Assert.Empty(mains.Where(f => !File.Exists(f) || GrousyCompiler.DefaultTargetName(File.ReadAllText(f)) != platform)
            .Select(f => Path.GetRelativePath(folder, f)));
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
                if (Path.GetExtension(file) != ".grousy" ? File.Exists(Path.ChangeExtension(file, ".grousy"))
                    : File.ReadLines(file).FirstOrDefault()?.Contains("written by the Grousy compiler") == true) continue;
                string to = Path.Combine(copy.FullName, Path.GetRelativePath(examples, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }
            var grousy = Directory.EnumerateFiles(copy.FullName, "*.grousy", SearchOption.AllDirectories).ToHashSet();
            var pending = Builds(copy.FullName).ToList();
            Assert.True(pending.Count >= 30, $"{pending.Count} builds found");

            // A build that needs another's output (a binary's file or its API module) fails until that one is built.
            var read = new HashSet<string>();
            var failed = new Dictionary<(string, Platform), string>();
            while (pending.Count > 0)
            {
                var next = new List<(string File, Platform Platform)>();
                foreach (var (file, platform) in pending)
                {
                    try
                    {
                        var result = GrousyCompiler.Compile(File.ReadAllText(file), new() { Platform = platform, SourcePath = file });
                        string dir = Path.GetDirectoryName(file)!;
                        string extension = result.HaltAddress < 0 ? platform.BinaryExtension : platform.FileExtension;
                        File.WriteAllBytes(Path.ChangeExtension(file, extension), result.File);
                        foreach (var overlay in result.Overlays)
                            File.WriteAllBytes(Path.Combine(dir, overlay.Name + platform.BinaryExtension), overlay.File);
                        if (result.ApiModule is not null)
                            File.WriteAllText(Path.Combine(dir, result.ApiModuleName + ".grousy"), result.ApiModule);
                        read.UnionWith(result.SourceFiles.Select(Path.GetFullPath));
                        failed.Remove((file, platform));
                    }
                    catch (CompileError e)
                    {
                        failed[(file, platform)] = e.Message;
                        next.Add((file, platform));
                    }
                }
                if (next.Count == pending.Count) break;
                pending = next;
            }
            Assert.True(failed.Count == 0, string.Join("\n", failed.Select(f =>
                $"{Path.GetRelativePath(copy.FullName, f.Key.Item1)} ({f.Key.Item2.Name}): {f.Value}")));

            // Every module is read by some build.
            Assert.Empty(grousy.Where(f => !read.Contains(Path.GetFullPath(f))).Select(f => Path.GetRelativePath(copy.FullName, f)));
        }
        finally { copy.Delete(recursive: true); }
    }
}
