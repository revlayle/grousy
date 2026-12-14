using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tools;

public static partial class Cli
{
    /// <summary>
    /// The three commands, writing to one output and one error stream. <paramref name="jsonOut"/> is whether
    /// <c>--json</c> was given anywhere, so that a command-line problem is JSON too (review code-quality-tools 13).
    /// </summary>
    private sealed class Commands(TextWriter output, TextWriter error, bool jsonOut)
    {
        // ---------- grousy <file.grousy> ----------

        public int Compile(string[] arguments)
        {
            if (Read(Command.Compile, arguments, out var bad) is not { } args) return Usage1(bad!.Value);
            bool json = args.Has("--json");
            string? input = args.Files.FirstOrDefault(), outputPath = args.Value("-o");
            if (string.IsNullOrWhiteSpace(input)) return Usage1(new("No source file given.", "Name a .grousy file", "E0768"));
            if (args.WarningProblem is { } both) return Usage1(both);
            if (!Target(args, input, out var target, out var noTarget)) return Usage1(noTarget);
            if (args.Has("--check")) return CheckFile(input, target, json, MaxErrors(args), args.Warnings);
            if (outputPath is not null && OutputProblem(outputPath) is { } badOutput) return Fail(json, input, badOutput);
            var result = CompileFile(input, target, json, MaxErrors(args), args.Warnings);
            if (result is null) return 1;
            var platform = result.Platform;
            outputPath ??= Path.ChangeExtension(input, result.HaltAddress < 0 ? platform.BinaryExtension : platform.FileExtension);

            // Every path first, so that no output overwrites the source or another output (review code-quality-tools 3).
            var program = new List<(string Path, Action<string> Write)>
            {
                (outputPath, p => File.WriteAllBytes(p, result.File)),
                (Path.ChangeExtension(outputPath, ".lst"), p => File.WriteAllText(p, result.Listing)),
                (Path.ChangeExtension(outputPath, platform.Labels.Extension), p => File.WriteAllText(p, result.Labels)),
                (Path.ChangeExtension(outputPath, ".lines"), p => File.WriteAllText(p, LineTable.Format(LineTable.Rows(result, Path.GetFileName(input))))),
            };
            // The overlays and the API module, which the text output names one by one.
            var extra = new List<(string Path, Action<string> Write)>();
            string directory = Path.GetDirectoryName(Path.GetFullPath(outputPath))!;
            foreach (var overlay in result.Overlays)
                extra.Add((Path.Combine(directory, overlay.Name + platform.BinaryExtension), p => File.WriteAllBytes(p, overlay.File)));
            if (result.ApiModule is not null)
                extra.Add((Path.Combine(directory, result.ApiModuleName + ".grousy"), p => File.WriteAllText(p, result.ApiModule)));
            var writes = program.Concat(extra).ToList();
            if (Clash(result.SourceFiles.Append(input), writes.Select(w => w.Path).ToList()) is { } clash) return Fail(json, input, clash);
            foreach (var (path, write) in writes)
            {
                try { write(path); }
                catch (Exception e) when (FileProblem(e) is { } why)
                {
                    return Fail(json, input, new Message($"Cannot write {path}: {why}", null, "E0767"));
                }
            }

            if (json)
            {
                output.WriteLine(Diagnostic.ToJson(true, writes.Select(w => w.Path).ToList(), result.Report, Warnings(result, input)));
                return 0;
            }
            foreach (var (path, _) in extra) output.WriteLine($"Wrote {path}");
            output.WriteLine($"Wrote {outputPath}");
            output.Write(result.Report);
            return 0;
        }

        // ---------- grousy run ----------

        public int Run(string[] arguments)
        {
            if (Read(Command.Run, arguments, out var bad) is not { } args) return Usage1(bad!.Value);
            bool json = args.Has("--json");
            string? input = args.Files.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(input)) return Usage1(new("No source file given.", "Name a .grousy file", "E0768"));
            if (args.WarningProblem is { } both) return Usage1(both);
            if (!Target(args, input, out var target, out var noTarget)) return Usage1(noTarget);

            var program = CompileFile(input, target, json, MaxErrors(args), args.Warnings);
            if (program is null) return 1;
            List<MemoryDump> dumps;
            try { dumps = args.All("--dump").Select(d => MemoryDump.Parse(d, program)).ToList(); }
            catch (OptionError e) { return Usage1(e.Parts with { Problem = "--dump " + e.Parts.Problem }); }   // an option's value, as --set's: no file, and the help's pointer
            RunResult run;
            try { run = Runner.Run(program, RunOptionsOf(args) with { MainFile = Path.GetFileName(input) }); }
            catch (RunError e) { return Fail(json, input, e.Parts); }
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
            if (args.Platform(out var noTarget) is not { } platform) return Usage1(noTarget);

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
                    try { variant = new BenchVariant(name, File.ReadAllText(path!), path); }
                    catch (Exception e) when (FileProblem(e) is { } why)
                    {
                        return Fail(json, path!, ReadProblem(path!, why));
                    }
                }
                results.Add(Tools.Bench.Measure(variant, args.Value("--fn"), dumps, RunOptionsOf(args), maxErrors, platform));
            }
            output.Write(json ? Tools.Bench.Json(results) + Environment.NewLine : Tools.Bench.Text(results));
            return results.Any(r => r.Failed) ? 1 : 0;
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
        /// The target of a compile or run: <c>--target</c>, or with none, null for the main file's <c>default target</c>
        /// line (spec 12), which the compile reads; false with <paramref name="problem"/> when there is neither. A file
        /// that cannot be read gives null too, so that the compile reports it.
        /// </summary>
        private static bool Target(Arguments args, string input, out Platform? platform, out Message problem)
        {
            platform = args.Platform(out problem);
            if (platform is not null || args.Has("--target")) return platform is not null;
            try { return GrousyCompiler.DefaultTargetName(File.ReadAllText(input)) is not null; }
            catch (Exception e) when (FileProblem(e) is not null) { return true; }
        }

        /// <summary>
        /// <c>grousy --check</c> (spec 13): the checks of a build, with its messages and exit code, and no files written.
        /// </summary>
        private int CheckFile(string input, Platform? platform, bool json, int maxErrors, WarningMode warnings)
        {
            if (ReadSource(input, json) is not { } source) return 1;
            var result = GrousyCompiler.Check(source, new() { Platform = platform, SourcePath = input, MaxErrors = maxErrors > 0 ? maxErrors : null, Warnings = warnings });
            if (json) output.WriteLine(Diagnostic.ToJson(result.Ok, [], null, result.Diagnostics(input)));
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

        private CompileResult? CompileFile(string input, Platform? platform, bool json, int maxErrors, WarningMode warnings)
        {
            if (ReadSource(input, json) is not { } source) return null;
            try
            {
                var result = GrousyCompiler.Compile(source, new() { Platform = platform, SourcePath = input, MaxErrors = maxErrors > 0 ? maxErrors : null, Warnings = warnings });
                // In JSON the warnings are in the result's diagnostics.
                if (!json && result.Warnings.Count > 0) Print(result.Warnings, false, input, maxErrors);
                return result;
            }
            catch (CompileError e)
            {
                // Every error found, with any warnings, sorted by place (spec 13); the text ends with their numbers.
                if (json) output.WriteLine(Diagnostic.ToJson(false, [], null, Diagnostic.All(e, input)));
                else Print(e.WithWarnings, e.MoreNotReported, input, maxErrors);
                return null;
            }
        }

        private static List<Diagnostic> Warnings(CompileResult result, string input) => result.Warnings.Select(w => Diagnostic.From(w, input)).ToList();

        /// <summary>Reports a problem of the tool with <paramref name="file"/> (a path, a run), which is at no place in the source.</summary>
        private int Fail(bool json, string file, Message message)
        {
            if (json) output.WriteLine(Diagnostic.ToJson(false, [], null, [Diagnostic.Error(file, message)]));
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
