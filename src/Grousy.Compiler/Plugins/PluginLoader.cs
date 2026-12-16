using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;
using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;
using Grousy.Plugins;

namespace Grousy.Compiler;

/// <summary>
/// Loads plug-ins (decision 2026-12-14, "file writers are C# plug-ins"): the built-in ones in <c>plugins/</c> next to the
/// compiler (the core plug-in), and a platform package's own, the DLLs in its folder. Each folder's DLLs load into a
/// context of their own, which takes the interface (<c>Grousy.Plugins</c>) from the compiler and the rest from the folder,
/// so two packages may carry DLLs of the same name. A folder is loaded once per process, when the output step or a run
/// first asks for a name from it; checking a program and the language server never ask.
/// </summary>
internal static class PluginLoader
{
    /// <summary>The folder of the built-in plug-ins, next to the compiler.</summary>
    public static string BuiltInFolder => Path.Combine(AppContext.BaseDirectory, "plugins");

    private static readonly ConcurrentDictionary<string, Lazy<Loaded>> _folders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A folder's plug-ins, or the problem that stopped them loading (reported when a name from the folder is asked for).</summary>
    private sealed record Loaded(IReadOnlyList<IPlugin> Plugins, string? Problem);

    /// <summary>
    /// The writer <paramref name="name"/> names for <paramref name="platform"/>: the built-in plug-ins' or the package's own.
    /// A name that no plug-in provides, or a plug-in that does not load, is an error at the name in <c>platform.json</c>.
    /// </summary>
    public static OutputFormat Writer(Platform platform, PluginName name)
    {
        var plugins = PluginsFor(platform, name.At);
        var writers = plugins.SelectMany(p => p.Writers).ToList();
        var writer = writers.FirstOrDefault(w => w.Name == name.Name)
            ?? throw new CompileError(name.At, $"Unknown {name.Field} '{name.Name}'.", $"Use {PlatformFile.List(writers.Select(w => w.Name))}", "E0877");
        return new OutputFormat(writer);
    }

    /// <summary>
    /// The ROM routines the plug-ins provide for <paramref name="platform"/>, by name: the built-in plug-ins' and the
    /// package's own. A plug-in that does not load is an error at <paramref name="at"/>.
    /// </summary>
    public static IReadOnlyDictionary<string, IRomRoutine> Routines(Platform platform, SourcePos at) =>
        PluginsFor(platform, at).SelectMany(p => p.Routines).GroupBy(r => r.Name).ToDictionary(g => g.Key, g => g.First());

    /// <summary>The built-in plug-ins, then the package's own when its folder holds DLLs.</summary>
    private static List<IPlugin> PluginsFor(Platform platform, SourcePos at)
    {
        var plugins = new List<IPlugin>();
        foreach (var (folder, builtIn) in new[] { (BuiltInFolder, true), (platform.Folder, false) })
        {
            if (!Directory.Exists(folder) || !Directory.EnumerateFiles(folder, "*.dll").Any()) continue;
            var loaded = _folders.GetOrAdd(Path.GetFullPath(folder), f => new Lazy<Loaded>(() => Load(f, builtIn))).Value;
            if (loaded.Problem is not null) throw new CompileError(at, loaded.Problem, "Remove the DLL from the package, or replace it with one built for this compiler", "E0876");
            plugins.AddRange(loaded.Plugins);
        }
        return plugins;
    }

    /// <summary>The plug-ins of the DLLs in <paramref name="folder"/>: each public class that implements <see cref="IPlugin"/>, checked.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "A plug-in is not trimmed, and the published compiler keeps the interface and the parts of .NET plug-ins use (Grousy.Cli's PluginRoots.xml).")]
    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "A plug-in's own types are not trimmed.")]
    private static Loaded Load(string folder, bool builtIn)
    {
        var context = new FolderContext(folder);
        var plugins = new List<IPlugin>();
        foreach (string dll in Directory.EnumerateFiles(folder, "*.dll").Order(StringComparer.Ordinal))
        {
            IPlugin[] found;
            try
            {
                var assembly = context.Load(dll);
                found = [.. assembly.GetExportedTypes()
                    .Where(t => t.IsClass && !t.IsAbstract && typeof(IPlugin).IsAssignableFrom(t))
                    .Select(t => (IPlugin)Activator.CreateInstance(t)!)];
            }
            catch (Exception e) when (e is BadImageFormatException or FileLoadException or ReflectionTypeLoadException or TargetInvocationException or MissingMethodException)
            {
                return new([], $"The plug-in {Path.GetFileName(dll)} in {folder} does not load: {e.Message}");
            }
            foreach (var plugin in found)
            {
                if (Problem(plugin, builtIn, Path.GetFileName(dll)) is { } problem) return new([], problem);
                plugins.Add(plugin);
            }
        }
        return new(plugins, null);
    }

    /// <summary>
    /// Why <paramref name="plugin"/> cannot be used, or null: it was built for another version of the interface, or, in a
    /// package (not <paramref name="builtIn"/>), it names a writer or a routine without its own name first.
    /// </summary>
    internal static string? Problem(IPlugin plugin, bool builtIn, string dll)
    {
        if (plugin.InterfaceVersion != PluginInterface.Version)
            return $"The plug-in '{plugin.Name}' ({dll}) is built for version {plugin.InterfaceVersion} of the plug-in interface, and this compiler supports version {PluginInterface.Version}.";
        var names = plugin.Writers.Select(w => ("writer", w.Name)).Concat(plugin.Routines.Select(r => ("routine", r.Name)));
        if (!builtIn && names.FirstOrDefault(n => !n.Item2.StartsWith(plugin.Name + ".", StringComparison.Ordinal)) is (string kind, string unprefixed))
            return $"The plug-in '{plugin.Name}' ({dll}) names a {kind} '{unprefixed}', and a package's plug-in starts each name with its own and a dot ('{plugin.Name}.{unprefixed}').";
        return null;
    }

    /// <summary>
    /// The load context of one folder's DLLs: the interface from the compiler's context, other assemblies from the folder
    /// when they are there. A DLL is read into memory and loaded from there, so the file stays free: a package can be
    /// uninstalled or replaced while a compiler that loaded it runs (the language server, a test run).
    /// </summary>
    private sealed class FolderContext(string folder) : AssemblyLoadContext($"plugins: {folder}")
    {
        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "A plug-in is not trimmed, and the published compiler keeps the interface and the parts of .NET plug-ins use (Grousy.Cli's PluginRoots.xml).")]
        public Assembly Load(string dll)
        {
            using var bytes = new MemoryStream(File.ReadAllBytes(dll));
            return LoadFromStream(bytes);
        }

        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name == typeof(IPlugin).Assembly.GetName().Name) return null;
            string path = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(path) ? Load(path) : null;
        }
    }
}
