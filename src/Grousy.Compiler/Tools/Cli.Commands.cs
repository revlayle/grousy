using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tools;

public static partial class Cli
{
    /// <summary>
    /// The three commands, writing to one output and one error stream. <paramref name="jsonOut"/> is whether
    /// <c>--json</c> was given anywhere, so that a command-line problem is JSON too (review code-quality-tools 13).
    /// </summary>
    private sealed partial class Commands(TextWriter output, TextWriter error, bool jsonOut, PlatformCatalog platforms)
    {
        // ---------- grousy <file.grousy> ----------

        public int Compile(string[] arguments)
        {
            if (Read(Command.Compile, arguments, out var bad) is not { } args) return Usage1(bad!.Value);
            string? input = args.Files.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(input)) return Usage1(new("No source file given.", "Name a .grousy file", "E0768"));
            if (args.WarningProblem is { } both) return Usage1(both);
            if (args.Has("--check"))
                return OneBuild(args, ref input, out var checking) is { } notChecked ? notChecked : CheckFile(args, input, checking);
            if (IsProjectPath(input)) return CompileProject(args, input);
            if (FindBuild(args, input, out var found) is { } failed) return failed;
            Platform? target = found?.Build.Platform;
            if (found is null && !Target(args, input, out target, out var noTarget)) return Usage1(noTarget);
            return CompileBuild(args, input, new BuildHow(target, found?.Build, WarningsFor(args, found), args.Value("-o"), found?.Project) { Labels = args.Value("--labels") });
        }

        /// <summary>
        /// One compile: its target (null for the build's), the project's build or null, the
        /// warnings, the program file's path (<c>-o</c>) or null for the build's or the source's name, and the build's project.
        /// </summary>
        private sealed record BuildHow(Platform? Target, ProjectBuild? Build, WarningMode Warnings, string? Output, Project? Project = null)
        {
            /// <summary>The label format <c>--labels</c> names, or null for the platform's.</summary>
            public string? Labels { get; init; }
        }

        /// <summary>Compiles <paramref name="input"/> and writes its files; the result, in JSON, goes to <see cref="Json"/>.</summary>
        private int CompileBuild(Arguments args, string input, BuildHow how)
        {
            bool json = args.Has("--json");
            string? outputPath = how.Output;
            if (LabelsProblem(args, how) is { } badLabels) return Fail(json, input, badLabels);
            if (outputPath is not null && OutputProblem(outputPath) is { } badOutput) return Fail(json, input, badOutput);
            var result = CompileFile(input, how, json, MaxErrors(args));
            if (result is null) return 1;
            if (SharedInterface(how, result) is { } shared)
            {
                if (json) Json(false, [], null, [Diagnostic.From(shared, input)]);
                else Print([shared], false, input, 0);
                return 1;
            }
            var platform = result.Platform;
            string extension = result.HaltAddress < 0 ? platform.BinaryExtension ?? result.FileExtension : result.FileExtension;
            // A build's files are in its folder, build/<name>/, named after its "output" or the main file (spec 12.4).
            outputPath ??= how.Build is { } build ? BuildFolderAsGiven(input, build) + Path.DirectorySeparatorChar + Path.GetFileName(build.OutputBase) + extension
                : Path.ChangeExtension(input, extension);

            // Every path first, so that no output overwrites the source or another output (review code-quality-tools 3).
            var program = new List<(string Path, Action<string> Write)>
            {
                (outputPath, p => File.WriteAllBytes(p, result.File)),
                (Path.ChangeExtension(outputPath, ".lst"), p => File.WriteAllText(p, result.Listing)),
                (Path.ChangeExtension(outputPath, ".lines"), p => File.WriteAllText(p, LineTable.Format(LineTable.Rows(result, Path.GetFileName(input))))),
            };
            // The label files after the listing: one, or one per place for a format that names them (FCEUX's).
            program.InsertRange(2, result.LabelFiles.Select(labels => (labels.PathFor(outputPath, result.LabelFormat), (Action<string>)(p => File.WriteAllText(p, labels.Text)))));
            // The overlays and the API module, which the text output names one by one.
            var extra = new List<(string Path, Action<string> Write)>();
            string directory = Path.GetDirectoryName(Path.GetFullPath(outputPath))!;
            foreach (var overlay in result.Overlays)
                extra.Add((Path.Combine(directory, overlay.Name + platform.BinaryExtension), p => File.WriteAllBytes(p, overlay.File)));
            // A build's interface module is source that other builds import: next to its main file (spec 12.3, 12.4).
            string apiDirectory = how.Build is null ? directory : Path.GetDirectoryName(Path.GetFullPath(input))!;
            if (result.ApiModule is not null)
                extra.Add((Path.Combine(apiDirectory, result.ApiModuleName + ".grousy"), p => File.WriteAllText(p, result.ApiModule)));
            var writes = program.Concat(extra).ToList();
            if (Clash(result.SourceFiles.Append(input), writes.Select(w => w.Path).ToList()) is { } clash) return Fail(json, input, clash);
            foreach (var (path, write) in writes)
            {
                try
                {
                    if (how.Build is not null) Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                    write(path);
                }
                catch (Exception e) when (FileProblem(e) is { } why)
                {
                    return Fail(json, input, new Message($"Cannot write {path}: {why}", null, "E0767"));
                }
            }

            if (json)
            {
                Json(true, writes.Select(w => w.Path).ToList(), result.Report, Warnings(result, input));
                return 0;
            }
            foreach (var (path, _) in extra) output.WriteLine($"Wrote {path}");
            output.WriteLine($"Wrote {outputPath}");
            output.Write(result.Report);
            return 0;
        }

        /// <summary>A build's folder, relative to the current folder when the main file's path is (spec 12.4).</summary>
        private static string BuildFolderAsGiven(string input, ProjectBuild build) =>
            Path.IsPathRooted(input) ? build.Folder : Path.GetRelativePath(Environment.CurrentDirectory, build.Folder);

        /// <summary>
        /// The error for a build that writes an interface module that another build of its project writes too: they have
        /// the same main file, and the module is written next to it (spec 12.4). Null when there is none.
        /// </summary>
        private static CompileError? SharedInterface(BuildHow how, CompileResult result)
        {
            if (result.ApiModule is null || how.Build is not { } build || how.Project is not { } project) return null;
            if (project.Builds.FirstOrDefault(b => b != build && string.Equals(b.Main, build.Main, StringComparison.OrdinalIgnoreCase)) is not { } other)
                return null;
            var (first, second) = project.Builds.First(b => b == other || b == build) == other ? (other, build) : (build, other);
            return new CompileError(build.Pos,
                $"The builds '{first.Name}' and '{second.Name}' would write the same interface module, {result.ApiModuleName}.grousy, next to their main file {Path.GetFileName(build.Main)}.",
                "Give the binary a main file for each target", "E0824");
        }

        // ---------- grousy run ----------

        public int Run(string[] arguments)
        {
            if (Read(Command.Run, arguments, out var bad) is not { } args) return Usage1(bad!.Value);
            bool json = args.Has("--json");
            string? input = args.Files.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(input)) return Usage1(new("No source file given.", "Name a .grousy file", "E0768"));
            if (args.WarningProblem is { } both) return Usage1(both);
            if (OneBuild(args, ref input, out var how) is { } failed) return failed;

            var program = CompileFile(input, how, json, MaxErrors(args));
            if (program is null) return 1;
            List<MemoryDump> dumps;
            try { dumps = args.All("--dump").Select(d => MemoryDump.Parse(d, program)).ToList(); }
            catch (OptionError e) { return Usage1(e.Parts with { Problem = "--dump " + e.Parts.Problem }); }   // an option's value, as --set's: no file, and the help's pointer
            RunResult run;
            try { run = Runner.Run(program, RunOptionsOf(args) with { MainFile = Path.GetFileName(input) }); }
            catch (RunError e) { return Fail(json, input, e.Parts); }
            catch (CompileError e)          // the package's routines, checked against its plug-ins as the run starts
            {
                if (json) Json(false, [], null, Diagnostic.All(e, input));
                else Print(e.WithWarnings, e.MoreNotReported, input, 0);
                return 1;
            }
            bool screen = args.Has("--screen");
            var lines = args.Has("--profile") ? LineTable.Rows(program, Path.GetFileName(input), run.Profile) : null;
            output.Write(json ? RunReport.Json(run, dumps, screen, lines, Warnings(program, input)) + Environment.NewLine : RunReport.Text(run, dumps, screen, lines));
            return !run.Returned ? 2 : run.IndexErrors.Count > 0 ? 3 : 0;
        }

        // ---------- grousy bench ----------

        public int Bench(string[] arguments)
        {
            if (Read(Command.Bench, arguments, out var bad) is not { } args) return Usage1(bad!.Value);
            bool json = args.Has("--json");
            // The variants in the order given: files and --code snippets.
            var variants = args.Items.Where(x => x.Option is null || x.Option.Name == "--code")
                .Select(x => x.Option is null ? (Path: x.Text, Code: (string?)null) : (Path: (string?)null, Code: x.Text)).ToList();
            if (variants.Count == 0) return Usage1(new("No variant given.", "Name .grousy files, or give --code", "E0769"));
            // The target may be a package of the project of one of the files (spec 12.4), which is not installed.
            var projects = variants.Where(v => v.Path is not null).Select(v => v.Path!).Distinct().ToDictionary(p => p, BenchProject);
            var catalog = projects.Values.OfType<Project>().Select(p => p.Platforms).Prepend(platforms).FirstOrDefault(c => args.All("--target").Any(t => c.ByName(t) is not null)) ?? platforms;
            if (args.Platform(catalog, out var noTarget) is not { } platform) return Usage1(noTarget);

            var declarations = args.All("--decl").ToList();
            var dumps = args.All("--dump").ToList();
            int? maxErrors = MaxErrors(args) is > 0 and var n ? n : null;
            var results = new List<BenchResult>();
            int snippets = 0;
            // A variant is named by its file name, or by its path as given when two have the same name.
            var duplicateNames = variants.Where(v => v.Path is not null).GroupBy(v => Path.GetFileName(v.Path!))
                .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
            foreach (var (path, code) in variants)
            {
                BenchVariant variant;
                if (code is not null) variant = BenchVariant.Snippet($"code {++snippets}", declarations, code);
                else
                {
                    string name = duplicateNames.Contains(Path.GetFileName(path!)) ? path! : Path.GetFileName(path!);
                    // The builds the file is the main file of, for the target (spec 12.4, question 233).
                    var builds = projects[path!]?.BuildsOf(path!).Where(b => b.Platform.Name == platform.Name).ToList() ?? [];
                    if (builds.Count > 1)
                        return Fail(json, path!, new($"{path} is the main file of {builds.Count} builds for the {platform.Name} in {projects[path!]!.Path}: {string.Join(", ", builds.Select(b => b.Name))}.",
                            "Write the variant in a file that is the main file of one build, or of none", "E0938"));
                    try { variant = new BenchVariant(name, File.ReadAllText(path!), path) { Build = builds.FirstOrDefault() }; }
                    catch (Exception e) when (FileProblem(e) is { } why)
                    {
                        return Fail(json, path!, ReadProblem(path!, why));
                    }
                }
                results.Add(Tools.Bench.Measure(variant, args.Value("--fn"), dumps, RunOptionsOf(args), maxErrors, platform, catalog));
            }
            output.Write(json ? Tools.Bench.Json(results) + Environment.NewLine : Tools.Bench.Text(results));
            return results.Any(r => r.Failed) ? 1 : 0;
        }

        /// <summary>
        /// The nearest project file above a bench variant's file: null when there is none, or when the project has errors, which
        /// a build of the file reports.
        /// </summary>
        private Project? BenchProject(string path)
        {
            if (Project.Find(path) is not { } file) return null;
            try { return Project.Read(file, platforms); }
            catch (Exception e) when (e is CompileError || FileProblem(e) is not null) { return null; }
        }

        // ---------- shared ----------

        private static int MaxErrors(Arguments args) => (int)args.Count("--max-errors", 0);

        /// <summary><c>--cycles</c>, <c>--irq</c> and <c>--set</c>, which <c>grousy run</c> and <c>grousy bench</c> share.</summary>
        private static RunOptions RunOptionsOf(Arguments args) => new()
        {
            MaxCycles = args.Count("--cycles", new RunOptions().MaxCycles),
            IrqEvery = args.Count("--irq", 0),
            Sets = args.All("--set").Select(MemorySet.Parse).ToList(),
        };

        /// <summary>
        /// The target of a compile or run: <c>--target</c>; false with <paramref name="problem"/> when there is none. A
        /// file that cannot be read, or that still has a <c>default target</c> line (decision 2026-12-14, "Project
        /// files"), gives null and true, so that the compile reports it.
        /// </summary>
        private bool Target(Arguments args, string input, out Platform? platform, out Message problem)
        {
            platform = args.Platform(platforms, out problem);
            if (platform is not null || args.Has("--target")) return platform is not null;
            try { return OldDefaultTarget().IsMatch(File.ReadAllText(input)); }
            catch (Exception e) when (FileProblem(e) is not null) { return true; }
        }

        [System.Text.RegularExpressions.GeneratedRegex(@"^[ \t]*default[ \t]+target\b", System.Text.RegularExpressions.RegexOptions.Multiline)]
        private static partial System.Text.RegularExpressions.Regex OldDefaultTarget();

        /// <summary>
        /// <c>grousy --check</c> (spec 13): the checks of a build, with its messages and exit code, and no files written.
        /// </summary>
        private int CheckFile(Arguments args, string input, BuildHow how)
        {
            bool json = args.Has("--json");
            int maxErrors = MaxErrors(args);
            if (ReadSource(input, json) is not { } source) return 1;
            var result = GrousyCompiler.Check(source, Options(input, how, maxErrors));
            if (json) Json(result.Ok, [], null, result.Diagnostics(input));
            else if (result.All.Count > 0) Print(result.All, result.MoreNotReported, input, maxErrors);
            return result.Ok ? 0 : 1;
        }

        /// <summary>The source file's text, or null after reporting why it cannot be read.</summary>
        private string? ReadSource(string input, bool json)
        {
            try { return File.ReadAllText(input); }
            catch (Exception e) when (FileProblem(e) is { } why)
            {
                Fail(json, input, ReadProblem(input, why));
                return null;
            }
        }

        /// <summary>Errors and warnings as text, by place, then their numbers (spec 13).</summary>
        private void Print(IReadOnlyList<CompileError> list, bool more, string input, int maxErrors)
        {
            foreach (var x in list)
            {
                var d = Diagnostic.From(x, input);
                error.WriteLine($"{d.File}:{d.Line}:{d.Column}: {d.SeverityWord}: {x.Description}");
            }
            error.WriteLine(Diagnostic.Count(list.Count(x => !x.IsWarning), more, maxErrors, list.Count(x => x.IsWarning)));
        }

        /// <summary>
        /// What is wrong with <c>--labels</c> for the build's platform: a format it does not have. The option chooses
        /// another emulator's label file for the same machine (decision 2026-12-15, "label files as data").
        /// </summary>
        private static Message? LabelsProblem(Arguments args, BuildHow how)
        {
            if (args.Value("--labels") is not { } name || (how.Target ?? how.Build?.Platform) is not { } platform) return null;
            return platform.LabelFormats.ContainsKey(name) ? null
                : new($"The {platform.Title} has no label format '{name}'.", $"Use {string.Join(", ", platform.LabelFormats.Keys.Order(StringComparer.Ordinal))}", "E0861");
        }

        private CompileOptions Options(string input, BuildHow how, int maxErrors) =>
            new() { Labels = how.Labels is { } l && (how.Target ?? how.Build?.Platform)?.LabelFormats.GetValueOrDefault(l) is { } f ? f : null, Platform = how.Target, Platforms = how.Build?.Platforms ?? platforms, Build = how.Build, SourcePath = input, MaxErrors = maxErrors > 0 ? maxErrors : null, Warnings = how.Warnings };

        private CompileResult? CompileFile(string input, BuildHow how, bool json, int maxErrors)
        {
            if (ReadSource(input, json) is not { } source) return null;
            try
            {
                var result = GrousyCompiler.Compile(source, Options(input, how, maxErrors));
                // In JSON the warnings are in the result's diagnostics.
                if (!json && result.Warnings.Count > 0) Print(result.Warnings, false, input, maxErrors);
                return result;
            }
            catch (CompileError e)
            {
                // Every error found, with any warnings, sorted by place (spec 13); the text ends with their numbers.
                if (json) Json(false, [], null, Diagnostic.All(e, input));
                else Print(e.WithWarnings, e.MoreNotReported, input, maxErrors);
                return null;
            }
        }

        private static List<Diagnostic> Warnings(CompileResult result, string input) => result.Warnings.Select(w => Diagnostic.From(w, input)).ToList();

        /// <summary>Reports a problem of the tool with <paramref name="file"/> (a path, a run), which is at no place in the source.</summary>
        private int Fail(bool json, string file, Message message)
        {
            if (json) Json(false, [], null, [Diagnostic.Error(file, message)]);
            else error.WriteLine(message.Text);
            return 1;
        }

        /// <summary>A command-line problem, with the help's pointer after its fix.</summary>
        public int Usage1(Message problem)
        {
            const string help = "Run 'grousy --help' for the options";
            var message = problem.Fix is null ? problem with { Problem = $"{problem.Problem}. {help}" } : problem with { Fix = $"{problem.Fix}. {help}" };
            // With --json, a command-line problem is JSON too, with no file (review code-quality-tools 13).
            if (jsonOut) output.WriteLine(Diagnostic.ToJson(false, [], null, [Diagnostic.Error("", message)]));
            else error.WriteLine(message.Text + ".");
            return 1;
        }
    }
}
