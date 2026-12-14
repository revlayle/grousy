using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tools;

public static partial class Cli
{
    /// <summary>A path that names a project file (spec 12.4) rather than a source file: one ending in <c>.json</c>.</summary>
    private static bool IsProjectPath(string path) => Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase);

    private sealed partial class Commands
    {
        /// <summary>While a project's builds are compiled with <c>--json</c>, each build's result instead of the output.</summary>
        private List<CompileOutput>? _collected;
        /// <summary>The command builds a project's list of builds, so its JSON is a <see cref="ProjectOutput"/>.</summary>
        private bool _projectList;

        /// <summary>A compile's result in JSON: written, or kept for the project's list of results.</summary>
        private void Json(bool ok, IReadOnlyList<string> files, string? report, IReadOnlyList<Diagnostic> diagnostics)
        {
            if (_collected is not null) _collected.Add(Diagnostic.Output(ok, files, report, diagnostics));
            else output.WriteLine(Diagnostic.ToJson(ok, files, report, diagnostics));
        }

        /// <summary>The project's build and the project, for a source file that is the main file of one of its builds.</summary>
        private sealed record Found(Project Project, ProjectBuild Build);

        /// <summary>
        /// <c>grousy grousy.json [build...]</c> (spec 12.4): the named builds, or those for <c>--target</c>, or all, in the
        /// file's order, each under a heading with its name and description; with <c>--json</c>, a list of results.
        /// </summary>
        private int CompileProject(Arguments args, string path)
        {
            bool json = args.Has("--json");
            if (args.Has("-o"))
                return Usage1(new("-o names one program's file, and a project names its builds' files.", "Give the build an \"output\" in the project file", "E0811"));
            _projectList = true;
            if (ReadProject(path, json, MaxErrors(args)) is not { } project) return 1;
            if (Select(args, project, path, json) is not { } builds) return 1;
            var results = new List<BuildOutput>();
            int code = 0;
            foreach (var build in builds)
            {
                string input = MainAsGiven(path, build);
                var how = new BuildHow(build.Platform, build, WarningsFor(args, new Found(project, build)), null);
                if (!json) output.WriteLine(build.Description is { } d ? $"{build.Name}: {d}" : $"{build.Name}:");
                else _collected = [];
                int one = CompileBuild(args, input, how);
                code = Math.Max(code, one);
                if (_collected is [var result]) results.Add(new BuildOutput(build.Name, build.Description, result.Ok, result.Files, result.Report, result.Diagnostics));
                _collected = null;
            }
            if (json) output.WriteLine(JsonOutput.Write(new ProjectOutput(code == 0, results, [])));
            return code;
        }

        /// <summary>The builds a project command names, or null after reporting why there are none.</summary>
        private List<ProjectBuild>? Select(Arguments args, Project project, string path, bool json)
        {
            var names = args.Files.Skip(1).ToList();
            var builds = new List<ProjectBuild>();
            foreach (var name in names)
            {
                if (project.Builds.FirstOrDefault(b => b.Name == name) is { } named) builds.Add(named);
                else
                {
                    FailProject(json, path, new($"The project has no build '{name}'.", $"Use one of: {string.Join(", ", project.Builds.Select(b => b.Name))}", "E0813"));
                    return null;
                }
            }
            if (names.Count == 0) builds.AddRange(project.Builds);
            if (!args.Has("--target")) return builds;
            if (args.Platform(out var badTarget) is not { } target)
            {
                Usage1(badTarget);
                return null;
            }
            var forTarget = builds.Where(b => b.Platform == target).ToList();
            if (forTarget.Count > 0) return forTarget;
            FailProject(json, path, new($"The project has no build{(names.Count > 0 ? " of those named" : "")} for the {target.Name}.",
                $"Use one of: {string.Join(", ", builds.Select(b => $"{b.Name} ({b.Platform.Name})"))}", "E0814"));
            return null;
        }

        /// <summary>
        /// <c>grousy run</c> and <c>grousy --check</c> build one program: a project file's named build, or its default, or a
        /// source file (<see cref="FindBuild"/>). <paramref name="input"/> becomes the build's main file.
        /// </summary>
        private int? OneBuild(Arguments args, ref string input, out BuildHow how)
        {
            bool json = args.Has("--json");
            how = new BuildHow(null, null, args.Warnings, null);
            if (IsProjectPath(input))
            {
                string path = input;
                if (ReadProject(path, json, MaxErrors(args)) is not { } project) return 1;
                if (args.Files.Count() > 2)
                    return Usage1(new("grousy run builds one program, and more than one build is named.", "Name one build after the project file", "E0815"));
                List<ProjectBuild> builds;
                if (args.Files.Count() == 2 || args.Has("--target"))
                {
                    if (Select(args, project, path, json) is not { } chosen) return 1;
                    builds = chosen;
                }
                else builds = project.Default is { } d ? [d] : [.. project.Builds];
                if (builds.Count > 1)
                    return FailProject(json, path, new($"The project has {builds.Count} builds and no 'default'.", $"Name one after the project file: {string.Join(", ", builds.Select(b => b.Name))}", "E0816"));
                input = MainAsGiven(path, builds[0]);
                how = new BuildHow(builds[0].Platform, builds[0], WarningsFor(args, new Found(project, builds[0])), null);
                return null;
            }
            if (FindBuild(args, input, out var found) is { } failed) return failed;
            Platform? target = found?.Build.Platform;
            if (found is null && !Target(args, input, out target, out var noTarget)) return Usage1(noTarget);
            how = new BuildHow(target, found?.Build, WarningsFor(args, found), null);
            return null;
        }

        /// <summary>
        /// The build a source file is the main file of, in the nearest project file above it (spec 12.4): null in
        /// <paramref name="found"/> when there is no project file or no such build. Returns an exit code after reporting
        /// a project file with errors, or a file that several builds have as their main file and <c>--target</c> does not choose among.
        /// </summary>
        private int? FindBuild(Arguments args, string input, out Found? found)
        {
            found = null;
            bool json = args.Has("--json");
            if (!File.Exists(input) || Project.Find(input) is not { } full) return null;
            // The project's path as the source file's is given: relative when that is.
            string folder = Path.GetDirectoryName(input) ?? "";
            string up = Path.GetRelativePath(Path.GetFullPath(folder.Length > 0 ? folder : "."), Path.GetDirectoryName(full)!);
            string path = Path.IsPathRooted(input) ? full : Path.Join(folder, up == "." ? "" : up, Project.FileName);
            if (ReadProject(path, json, MaxErrors(args)) is not { } project) return 1;
            var builds = project.BuildsOf(input);
            if (builds.Count == 0) return null;
            if (args.Has("--target"))
            {
                if (args.Platform(out var badTarget) is not { } target) return Usage1(badTarget);
                var forTarget = builds.Where(b => b.Platform == target).ToList();
                if (forTarget.Count == 0)
                    return FailProject(json, path, new($"{input} is the main file of {(builds.Count == 1 ? "a build" : "builds")} in {path}, and none is for the {target.Name}.",
                        $"Use one of: {string.Join(", ", builds.Select(b => $"{b.Name} ({b.Platform.Name})"))}, or add a build for the {target.Name}", "E0817"));
                builds = forTarget;
            }
            if (builds.Count > 1)
                return FailProject(json, path, new($"{input} is the main file of {builds.Count} builds in {path}: {string.Join(", ", builds.Select(b => b.Name))}.",
                    $"Name one: grousy {path} <build>", "E0818"));
            found = new Found(project, builds[0]);
            return null;
        }

        /// <summary>A build's main file, with the folder the project file was named with (<c>examples/c64/main.grousy</c>).</summary>
        private static string MainAsGiven(string projectPath, ProjectBuild build) =>
            Path.Join(Path.GetDirectoryName(projectPath), Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(projectPath))!, build.Main));

        /// <summary><c>--no-warnings</c> or <c>--warnings-as-errors</c> when given; otherwise the build's <c>warnings</c> (spec 12.4).</summary>
        private static WarningMode WarningsFor(Arguments args, Found? found) =>
            args.Has("--no-warnings") || args.Has("--warnings-as-errors") || found is null ? args.Warnings : found.Project.WarningsOf(found.Build);

        /// <summary>The project file, or null after reporting why it cannot be read or what is wrong in it.</summary>
        private Project? ReadProject(string path, bool json, int maxErrors)
        {
            try { return Project.Read(path); }
            catch (Exception e) when (FileProblem(e) is { } why)
            {
                FailProject(json, path, ReadProblem(path, why));
                return null;
            }
            catch (CompileError e)
            {
                var all = maxErrors > 0 ? e.All.Take(maxErrors).ToList() : e.All;
                if (json && _projectList) output.WriteLine(JsonOutput.Write(new ProjectOutput(false, [], all.Select(x => Diagnostic.From(x, path)).ToList())));
                else if (json) Json(false, [], null, all.Select(x => Diagnostic.From(x, path)).ToList());
                else Print(all, maxErrors > 0 && e.All.Count > maxErrors, path, maxErrors);
                return null;
            }
        }

        /// <summary>A problem with the project or the builds chosen, at no place in a file; in a project's JSON, as its diagnostic.</summary>
        private int FailProject(bool json, string path, Message message)
        {
            if (json && _projectList) output.WriteLine(JsonOutput.Write(new ProjectOutput(false, [], [Diagnostic.Error(path, message)])));
            else Fail(json, path, message);
            return 1;
        }
    }
}
