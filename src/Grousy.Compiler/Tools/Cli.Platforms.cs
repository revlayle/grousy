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
    /// <c>grousy platform install</c>, <c>uninstall</c> and <c>list</c> (spec 13, "Platform packages"; decision 2026-12-15,
    /// "installing platform packages"): packages in <c>platforms/</c> of the user's folder.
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
                    _ => Fail(new Message("grousy platform takes 'list', 'install <folder or .zip>' or 'uninstall <name>'.", "Write grousy platform list to see the installed platforms", "E0855")),
                };
            }
            catch (CompileError e) { return BrokenPackage(e, output, error, json); }
        }

        private int List()
        {
            var all = PlatformCatalog.Installed(userFolder).All;
            static string Source(Platform p) => p.Source switch { PackageSource.BuiltIn => "built-in", PackageSource.Installed => "installed", _ => "project" };
            if (json)
            {
                var list = new JsonArray([.. all.Select(p => (JsonNode)new JsonObject
                {
                    ["name"] = p.Name, ["title"] = p.Title, ["version"] = p.Version, ["source"] = Source(p), ["dll"] = p.HasPlugin, ["folder"] = p.Folder,
                })]);
                output.WriteLine(new JsonObject { ["ok"] = true, ["platforms"] = list }.ToJsonString());
                return 0;
            }
            int width = all.Max(p => p.Name.Length) + 2, titleWidth = all.Max(p => p.Title.Length) + 2;
            foreach (var p in all)
                output.WriteLine($"{p.Name.PadRight(width)}{p.Title.PadRight(titleWidth)}{(p.Version ?? "-").PadRight(8)}{Source(p)}{(p.HasPlugin ? ", carries a DLL" : "")}");
            return 0;
        }

        private int Install(string from)
        {
            string? unpacked = null;
            try
            {
                string folder = from;
                if (File.Exists(from) && from.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    unpacked = Path.Combine(Path.GetTempPath(), "grousy-install-" + Guid.NewGuid().ToString("N")[..8]);
                    ZipFile.ExtractToDirectory(from, unpacked);
                    folder = PackageIn(unpacked) ?? unpacked;
                }
                if (!File.Exists(Path.Combine(folder, PlatformFile.FileName)))
                    return Fail(new Message($"'{from}' holds no platform.json.", "Name a platform package: a folder or a .zip with platform.json", "E0856"));
                var package = PlatformFile.Read(folder, PackageSource.Installed, anyFolder: true);
                var catalog = PlatformCatalog.Installed(userFolder);
                if (catalog.ByName(package.Name) is { Source: PackageSource.BuiltIn })
                    return Fail(new Message($"'{package.Name}' is a platform that ships with Grousy.", "Rename the package: a changed copy of a built-in platform is a package of its own name", "E0857"));
                if (catalog.WithProject([package]).BrokenParent() is ({ } child, var cycle) && child.Name == package.Name)
                    return Fail(cycle
                        ? PlatformCatalog.ExtendsItself(package)
                        : new Message($"The package {package.Name} extends '{package.Extends}', which is not installed.", $"Install {package.Extends} first, then {package.Name}", "E0907"));
                if (LibraryErrors(package, catalog) is { } broken) return broken;
                PluginLoader.CheckForInstall(package);
                var old = catalog.ByName(package.Name);
                string to = Path.Combine(Installed, package.Name);
                if (Directory.Exists(to)) Directory.Delete(to, recursive: true);
                Copy(folder, to);
                output.WriteLine(old is null
                    ? $"Installed {package.Name} {package.Version ?? ""} ({package.Title}) in {to}".Replace("  ", " ")
                    : $"Replaced {package.Name} {old.Version ?? "(no version)"} with {package.Version ?? "(no version)"} in {to}");
                if (package.HasPlugin)
                    output.WriteLine($"{package.Name} carries a DLL, which runs inside the compiler when you build for it: install packages only from people you trust.");
                return 0;
            }
            finally
            {
                if (unpacked is not null) Directory.Delete(unpacked, recursive: true);
            }
        }

        /// <summary>The folder of an unpacked zip that holds platform.json: its top, or its one folder.</summary>
        private static string? PackageIn(string unpacked) =>
            File.Exists(Path.Combine(unpacked, PlatformFile.FileName)) ? unpacked
            : Directory.GetDirectories(unpacked) is [var only] && File.Exists(Path.Combine(only, PlatformFile.FileName)) ? only : null;

        /// <summary>Checks each of the package's modules as a program that imports it; the errors, or null when they check.</summary>
        private int? LibraryErrors(Platform package, PlatformCatalog catalog)
        {
            var errors = new List<CompileError>();
            var platforms = catalog.WithProject([package]);
            // Startup and per-bank files are no modules: a build adds them, and their errors are found when a program is built (provisional).
            foreach (var file in Directory.GetFiles(package.Folder, "*.grousy").Where(f => !package.BuildFileNames.Contains(Path.GetFileName(f))).Order(StringComparer.Ordinal))
            {
                var result = GrousyCompiler.Check($"import {Path.GetFileNameWithoutExtension(file)}\nfn main() {{ }}\n", new() { Platform = package, Platforms = platforms });
                errors.AddRange(result.Errors);
            }
            if (errors.Count == 0) return null;
            var message = new Message($"The package {package.Name} has errors in its modules, so it was not installed.", "Change the modules so that they check, then install the package again", "E0858");
            if (json) output.WriteLine(Diagnostic.ToJson(false, [], null, [.. errors.Select(e => Diagnostic.From(e, "")), Diagnostic.Error("", message)]));
            else
            {
                foreach (var e in errors) error.WriteLine($"{e.Pos.File}:{e.Pos.Line}:{e.Pos.Column}: error: {e.Description}");
                error.WriteLine(message.Text);
            }
            return 1;
        }

        private static void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
            foreach (var dir in Directory.GetDirectories(from)) Copy(dir, Path.Combine(to, Path.GetFileName(dir)));
        }

        private int Uninstall(string name)
        {
            var catalog = PlatformCatalog.Installed(userFolder);
            var package = catalog.ByName(name);
            if (package is { Source: PackageSource.BuiltIn })
                return Fail(new Message($"'{name}' ships with Grousy, and cannot be uninstalled.", "Remove only packages that grousy platform list shows as installed", "E0859"));
            if (package is null)
                return Fail(new Message($"No platform '{name}' is installed.", "Write grousy platform list to see the installed platforms", "E0860"));
            if (catalog.All.FirstOrDefault(p => p.Extends == name && p.Source == PackageSource.Installed) is { } child)
                return Fail(new Message($"The installed package {child.Name} extends '{name}', so {name} stays installed while {child.Name} is.", $"Remove {child.Name} first, with grousy platform uninstall {child.Name}", "E0909"));
            Directory.Delete(package.Folder, recursive: true);
            output.WriteLine($"Uninstalled {name} {package.Version ?? ""}".TrimEnd());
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
