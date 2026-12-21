using System.IO.Compression;
using System.Text.Json.Nodes;
using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tools;

public static partial class Cli
{
    /// <summary>A package in the user's folder whose description has errors: every error, and the exit code of a failed build.</summary>
    private static int BrokenPackage(CompileError e, TextWriter output, TextWriter error, bool json)
    {
        if (json) output.WriteLine(Diagnostic.ToJson(false, [], null, Diagnostic.All(e, PlatformFile.FileName)));
        else
            foreach (var x in e.All)
                error.WriteLine($"{x.Pos.File}:{x.Pos.Line}:{x.Pos.Column}: error: {x.Description}");
        return 1;
    }

    /// <summary>
    /// <c>grousy platform install</c>, <c>uninstall</c>, <c>list</c> and <c>verify</c> (spec 13, "Platform packages"; decisions
    /// 2026-12-15, "installing platform packages", and 2026-12-20, "platform verify"): packages in <c>platforms/</c> of the user's folder.
    /// </summary>
    private sealed class PlatformCommands(TextWriter output, TextWriter error, bool json, string userFolder)
    {
        private string Installed => Path.Combine(userFolder, "platforms");

        public int Run(string[] args)
        {
            var words = args.Where(a => a != "--json").ToArray();
            try
            {
                return words switch
                {
                    ["list"] => List(),
                    ["install", var from] => Install(from),
                    ["uninstall", var name] => Uninstall(name),
                    ["verify"] => Verify(null),
                    ["verify", var name] => Verify(name),
                    _ => Fail(new Message("grousy platform takes 'list', 'install <folder or .zip>', 'uninstall <name>' or 'verify [name]'.", "Write grousy platform list to see the installed platforms", "E0855")),
                };
            }
            catch (CompileError e) { return BrokenPackage(e, output, error, json); }
        }

        private int List()
        {
            var catalog = PlatformCatalog.Installed(userFolder);
            var all = catalog.All;
            static string Source(Platform p) => p.Source switch { PackageSource.BuiltIn => "built-in", PackageSource.Installed => "installed", _ => "project" };
            if (json)
            {
                var list = new JsonArray([.. all.Select(p => (JsonNode)new JsonObject
                {
                    ["name"] = p.Name, ["title"] = p.Title, ["version"] = p.Version, ["source"] = Source(p), ["dll"] = p.HasPlugin, ["folder"] = p.Folder,
                }), .. catalog.Broken.Select(b => (JsonNode)new JsonObject { ["name"] = b.Name, ["source"] = "installed", ["folder"] = b.Folder, ["error"] = Problem(b.Error) })]);
                output.WriteLine(new JsonObject { ["ok"] = true, ["platforms"] = list }.ToJsonString());
                return 0;
            }
            int width = all.Select(p => p.Name).Concat(catalog.Broken.Select(b => b.Name)).Max(n => n.Length) + 2, titleWidth = all.Max(p => p.Title.Length) + 2;
            foreach (var p in all)
                output.WriteLine($"{p.Name.PadRight(width)}{p.Title.PadRight(titleWidth)}{(p.Version ?? "-").PadRight(8)}{Source(p)}{(p.HasPlugin ? ", carries a DLL" : "")}");
            foreach (var b in catalog.Broken) output.WriteLine($"{b.Name.PadRight(width)}installed, broken: {Problem(b.Error)}");
            return 0;
        }

        /// <summary>An error of an installed package in one line.</summary>
        private static string Problem(CompileError e) => $"{e.Pos.File}:{e.Pos.Line}:{e.Pos.Column}: {e.Description}";

        /// <summary>
        /// Install's checks again, with this compiler, on the installed package <paramref name="name"/> or on every one (null): a
        /// package that passed install can fail after the compiler is upgraded. Each is ok, or failed with its first error.
        /// </summary>
        private int Verify(string? name)
        {
            var catalog = PlatformCatalog.Installed(userFolder);
            if (name is not null && catalog.ByName(name) is { Source: PackageSource.BuiltIn })
                return Fail(new Message($"'{name}' ships with Grousy, and verify checks installed packages.", "Name a package that grousy platform list shows as installed", "E0944"));
            var checks = catalog.All.Where(p => p.Source == PackageSource.Installed).Select(p => (p.Name, p.Version, p.Folder, Check: (Func<string?>)(() => FirstProblem(p, catalog))))
                .Concat(catalog.Broken.Select(b => (b.Name, Version: (string?)null, b.Folder, Check: (Func<string?>)(() => Problem(b.Error)))))
                .Where(p => name is null || p.Name == name).OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
            if (name is not null && checks.Count == 0) return NotInstalled(name);
            var results = checks.Select(p => (p.Name, p.Version, p.Folder, Error: p.Check())).ToList();
            bool ok = results.All(r => r.Error is null);
            if (json)
            {
                output.WriteLine(new JsonObject
                {
                    ["ok"] = ok,
                    ["platforms"] = new JsonArray([.. results.Select(r =>
                    {
                        var item = new JsonObject { ["name"] = r.Name, ["version"] = r.Version, ["folder"] = r.Folder, ["ok"] = r.Error is null };
                        if (r.Error is not null) item["error"] = r.Error;
                        return (JsonNode)item;
                    })]),
                }.ToJsonString());
                return ok ? 0 : 1;
            }
            if (results.Count == 0) output.WriteLine("No packages are installed.");
            foreach (var r in results)
                output.WriteLine($"{r.Name.PadRight(results.Max(x => x.Name.Length) + 2)}{(r.Version ?? "-").PadRight(results.Max(x => (x.Version ?? "-").Length) + 2)}{(r.Error is null ? "ok" : $"failed: {r.Error}")}");
            return ok ? 0 : 1;
        }

        /// <summary>The first error that install's checks find in an installed package, in one line, or null.</summary>
        private static string? FirstProblem(Platform package, PlatformCatalog platforms)
        {
            try
            {
                if (platforms.ErrorOf(package.Name) is { } error) return Problem(error);
                if (ParentProblem(package, platforms) is { } parent) return Problem(new CompileError(package.ExtendsAt, parent));
                if (LibraryErrors(package, platforms) is [var first, ..]) return Problem(first);
                PluginLoader.CheckForInstall(package);
                return null;
            }
            catch (CompileError e) { return Problem(e); }
            catch (Exception e) when (FileProblem(e) is { } why) { return why; }
        }

        /// <summary>What is wrong with the package's <c>extends</c>, or null.</summary>
        private static Message? ParentProblem(Platform package, PlatformCatalog platforms) => platforms.BrokenParent(package) switch
        {
            null => null,
            true => PlatformCatalog.ExtendsItself(package),
            false => new Message($"The package {package.Name} extends '{package.Extends}', which is not installed.", $"Install {package.Extends} first, then {package.Name}", "E0907"),
        };

        private int NotInstalled(string name) => Fail(new Message($"No platform '{name}' is installed.", "Write grousy platform list to see the installed platforms", "E0860"));

        private int Install(string from)
        {
            string? unpacked = null;
            try
            {
                string folder = from;
                if (File.Exists(from) && from.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    unpacked = Path.Combine(Path.GetTempPath(), "grousy-install-" + Guid.NewGuid().ToString("N")[..8]);
                    try { ZipFile.ExtractToDirectory(from, unpacked); }
                    catch (InvalidDataException) { return Fail(new Message($"'{from}' is not a .zip file, or it is damaged.", "Name a platform package: a folder or a .zip with platform.json", "E0936")); }
                    folder = PackageIn(unpacked) ?? unpacked;
                }
                if (!File.Exists(Path.Combine(folder, PlatformFile.FileName)))
                    return Fail(new Message($"'{from}' holds no platform.json.", "Name a platform package: a folder or a .zip with platform.json", "E0856"));
                var package = PlatformFile.Read(folder, PackageSource.Installed, anyFolder: true);
                var catalog = PlatformCatalog.Installed(userFolder);
                if (catalog.ByName(package.Name) is { Source: PackageSource.BuiltIn })
                    return Fail(new Message($"'{package.Name}' is a platform that ships with Grousy.", "Rename the package: a changed copy of a built-in platform is a package of its own name", "E0857"));
                var withPackage = catalog.WithProject([package]);
                if (withPackage.ErrorOf(package.Name) is { } brokenParent) throw brokenParent;
                if (ParentProblem(package, withPackage) is { } parent) return Fail(parent);
                if (LibraryErrors(package, withPackage) is { Count: > 0 } errors) return LibraryFails(package, errors);
                PluginLoader.CheckForInstall(package);
                var old = catalog.ByName(package.Name);
                string to = Path.Combine(Installed, package.Name);
                bool replacesBroken = catalog.Broken.Any(b => b.Name == package.Name);
                Replace(folder, to);
                output.WriteLine(replacesBroken ? $"Replaced {package.Name}, whose platform.json had errors, with {package.Version ?? "(no version)"} in {to}" : old is null
                    ? $"Installed {package.Name} {package.Version ?? ""} ({package.Title}) in {to}".Replace("  ", " ")
                    : $"Replaced {package.Name} {old.Version ?? "(no version)"} with {package.Version ?? "(no version)"} in {to}");
                if (package.HasPlugin)
                    output.WriteLine($"{package.Name} carries a DLL, which runs inside the compiler when you build for it: install packages only from people you trust.");
                return 0;
            }
            catch (Exception e) when (FileProblem(e) is { } why)
            {
                return Fail(new Message($"Cannot install '{from}': {why.TrimEnd('.')}.", "Check the path, and that no other program has the package's files open", "E0937"));
            }
            finally
            {
                if (unpacked is not null && Directory.Exists(unpacked)) DeleteOld(unpacked);
            }
        }

        /// <summary>The folder of an unpacked zip that holds platform.json: its top, or its one folder.</summary>
        private static string? PackageIn(string unpacked) =>
            File.Exists(Path.Combine(unpacked, PlatformFile.FileName)) ? unpacked
            : Directory.GetDirectories(unpacked) is [var only] && File.Exists(Path.Combine(only, PlatformFile.FileName)) ? only : null;

        /// <summary>
        /// Checks each of the package's modules as a program that imports it, in a build for the board whose module it is, and
        /// otherwise in the builds the platform allows until it checks in one (<see cref="Project.ForModule"/>); the errors, of
        /// the first build. The program is in the package's folder, so that the current folder's files play no part.
        /// </summary>
        private static List<CompileError> LibraryErrors(Platform package, PlatformCatalog platforms)
        {
            var errors = new List<CompileError>();
            // Startup and per-bank files are no modules: a build adds them, and their errors are found when a program is built (provisional).
            foreach (var file in Directory.GetFiles(package.Folder, "*.grousy").Where(f => !package.BuildFileNames.Contains(Path.GetFileName(f))).Order(StringComparer.Ordinal))
            {
                string module = Path.GetFileNameWithoutExtension(file);
                IReadOnlyList<CompileError>? first = null;
                foreach (var build in Project.ForModule(package, module, ""))
                {
                    var found = GrousyCompiler.Check($"import {module}\nfn main() {{ }}\n", new() { Platform = package, Platforms = platforms, Build = build, SourceFolder = package.Folder }).Errors;
                    first ??= found;
                    if (found.Count > 0) continue;
                    first = null;
                    break;
                }
                errors.AddRange(first ?? []);
            }
            return errors;
        }

        private int LibraryFails(Platform package, List<CompileError> errors)
        {
            var message = new Message($"The package {package.Name} has errors in its modules, so it was not installed.", "Change the modules so that they check, then install the package again", "E0858");
            if (json) output.WriteLine(Diagnostic.ToJson(false, [], null, [.. errors.Select(e => Diagnostic.From(e, "")), Diagnostic.Error("", message)]));
            else
            {
                foreach (var e in errors) error.WriteLine($"{e.Pos.File}:{e.Pos.Line}:{e.Pos.Column}: error: {e.Description}");
                error.WriteLine(message.Text);
            }
            return 1;
        }

        /// <summary>
        /// Puts a copy of the package in <paramref name="from"/> at <paramref name="to"/>. The copy is made beside the installed
        /// packages and then takes the old one's place, so that a copy that fails keeps the old package, and a package may be
        /// installed from its own installed folder.
        /// </summary>
        private void Replace(string from, string to)
        {
            // Listed before the copy exists, which may be inside the folder copied.
            var files = Directory.GetFiles(from, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(from, f)).ToList();
            string work = Path.Combine(userFolder, "install-" + Guid.NewGuid().ToString("N")[..8]), copy = Path.Combine(work, "new"), old = Path.Combine(work, "old");
            try
            {
                foreach (var file in files)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(copy, file))!);
                    File.Copy(Path.Combine(from, file), Path.Combine(copy, file));
                }
                Directory.CreateDirectory(Installed);
                bool replaces = Directory.Exists(to);
                if (replaces) Directory.Move(to, old);
                try { Directory.Move(copy, to); }
                catch when (replaces)
                {
                    Directory.Move(old, to);
                    throw;
                }
            }
            finally
            {
                // The old package stays there if it could not be moved back.
                if (Directory.Exists(work) && (Directory.Exists(to) || !Directory.Exists(old))) DeleteOld(work);
            }
        }

        /// <summary>
        /// Deletes a folder that is no longer used, read-only files included (git makes its object files read-only, and a copy
        /// keeps the attribute). The command has done its work by then, so a folder that cannot be deleted is no failure: a line
        /// names it.
        /// </summary>
        private void DeleteOld(string folder)
        {
            try
            {
                // A link is deleted and not followed, here as in Directory.Delete.
                var root = new DirectoryInfo(folder);
                if (!root.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    foreach (var entry in root.EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).Prepend(root))
                        if (entry.Attributes.HasFlag(FileAttributes.ReadOnly)) entry.Attributes &= ~FileAttributes.ReadOnly;
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (FileProblem(e) is { } why)
            {
                error.WriteLine($"The folder {folder} could not be deleted: {why.TrimEnd('.')}. It is no longer used, and you can delete it.");
            }
        }

        private int Uninstall(string name)
        {
            var catalog = PlatformCatalog.Installed(userFolder);
            var package = catalog.ByName(name);
            if (package is { Source: PackageSource.BuiltIn })
                return Fail(new Message($"'{name}' ships with Grousy, and cannot be uninstalled.", "Remove only packages that grousy platform list shows as installed", "E0859"));
            string? folder = package?.Folder ?? catalog.Broken.FirstOrDefault(b => b.Name == name)?.Folder;     // a broken one goes by its folder's name
            if (folder is null) return NotInstalled(name);
            if (catalog.All.FirstOrDefault(p => p.Extends == name && p.Source == PackageSource.Installed) is { } child)
                return Fail(new Message($"The installed package {child.Name} extends '{name}', so {name} stays installed while {child.Name} is.", $"Remove {child.Name} first, with grousy platform uninstall {child.Name}", "E0909"));
            // Out of the installed packages first, so that a package is uninstalled whole or not at all.
            string old = Path.Combine(userFolder, "uninstall-" + Guid.NewGuid().ToString("N")[..8]);
            try { Directory.Move(folder, old); }
            catch (Exception e) when (FileProblem(e) is { } why)
            {
                return Fail(new Message($"Cannot uninstall '{name}': {why.TrimEnd('.')}.", "Check that no other program has the package's files open", "E0939"));
            }
            DeleteOld(old);
            output.WriteLine($"Uninstalled {name} {package?.Version ?? ""}".TrimEnd());
            return 0;
        }

        private int Fail(Message message)
        {
            if (json) output.WriteLine(Diagnostic.ToJson(false, [], null, [Diagnostic.Error("", message)]));
            else error.WriteLine(message.Text);
            return 1;
        }
    }
}
