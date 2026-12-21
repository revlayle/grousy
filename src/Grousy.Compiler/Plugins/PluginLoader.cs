using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;
using Grousy.Compiler.Projects;
using Grousy.Compiler.Syntax;
using Grousy.Plugins;

namespace Grousy.Compiler;

/// <summary>
/// Loads plug-ins (decisions 2026-12-14, "file writers are C# plug-ins", and 2026-12-16, question 239): the built-in ones in
/// <c>plugins/</c> next to the compiler (the core plug-in), and a platform package's own, the DLL its <c>platform.json</c>
/// names in its <c>plugin</c> field. Each loads into a context of its own, which takes the interface (<c>Grousy.Plugins</c>)
/// from the compiler and the rest from the DLL's folder, so two packages may carry DLLs of the same name. A plug-in is loaded once per process, when the output step, a run or
/// <c>grousy platform install</c> first asks for a name from it; checking a program and the language server never ask.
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
    /// The device model <paramref name="name"/> names (<c>run.devices</c>): the built-in plug-ins' or the package's own. A name
    /// that no plug-in provides, or a plug-in that does not load, is an error at its place in <c>platform.json</c>.
    /// </summary>
    public static IDeviceModel Devices(Platform platform, PluginName name)
    {
        var models = PluginsFor(platform, name.At).SelectMany(p => p.Devices).ToList();
        return models.FirstOrDefault(m => m.Name == name.Name)
            ?? throw new CompileError(name.At, $"Unknown {name.Field} '{name.Name}'.",
                models.Count == 0 ? "Remove 'run.devices', or name the plug-in that provides it in 'plugin'" : $"Use {PlatformFile.List(models.Select(m => m.Name))}", "E0881");
    }

    /// <summary>
    /// The bank register a board's <c>run</c> gives (decision 2026-12-20, question 241 (f)): a data form's, or the model a plug-in
    /// provides; null when the board has none. A name that no plug-in provides is an error at its place in <c>platform.json</c>.
    /// </summary>
    public static IBankModel? BankModel(Platform platform, Board board)
    {
        if (board.Run is not { } run) return null;
        if (run.Model is not { } name) return run.DataModel();
        var models = PluginsFor(platform, name.At).SelectMany(p => p.BankModels).ToList();
        return models.FirstOrDefault(m => m.Name == name.Name)
            ?? throw new CompileError(name.At, $"Unknown bank model '{name.Name}' in '{name.Field}'.",
                models.Count == 0 ? "Use a data form, { \"write\": ..., \"mask\": ... } or { \"access\": ... }, or name the plug-in that provides the model in 'plugin'" : $"Use {PlatformFile.List(models.Select(m => m.Name))}, or a data form", "E0928");
    }

    /// <summary>
    /// The ROM routines the plug-ins provide for <paramref name="platform"/>, by name: the built-in plug-ins' and the
    /// package's own. A plug-in that does not load is an error at <paramref name="at"/>.
    /// </summary>
    public static IReadOnlyDictionary<string, IRomRoutine> Routines(Platform platform, SourcePos at) =>
        PluginsFor(platform, at).SelectMany(p => p.Routines).GroupBy(r => r.Name).ToDictionary(g => g.Key, g => g.First());

    /// <summary>
    /// <c>grousy platform install</c>'s checks of <paramref name="package"/>'s plug-ins (decision 2026-12-16, question 239 (b),
    /// (d)): its own plug-in uses only the parts of .NET the release keeps, read before it is loaded; it loads; and every
    /// writer and routine the description names, with its settings, is one the plug-ins provide.
    /// </summary>
    /// <exception cref="CompileError">The first problem, at its place in <c>platform.json</c>.</exception>
    public static void CheckForInstall(Platform package)
    {
        if (package.Plugin is { } own)
        {
            string file = Path.GetFileName(own.Name);
            string? part;
            try { part = PluginReferences.NotKept(own.Name); }
            catch (Exception e) when (e is BadImageFormatException or IOException) { throw Refused(own.At, $"The plug-in {file} in {package.Folder} does not load: {e.Message}"); }
            if (part is not null) throw Refused(own.At, $"The plug-in {file} uses {part}, which the released compiler does not keep.");
        }
        if (package.Writer is { } writer) Writer(package, writer);
        if (package.PlainWriter is { } plain) Writer(package, plain);
        foreach (var board in package.Boards.Where(b => b.Writer is not null)) Writer(package, board.Writer!);
        PlatformFile.CheckRoutines(package.Run, Routines(package, package.Plugin?.At ?? default));
        if (package.Run.Devices is { } devices) Devices(package, devices);
        foreach (var board in package.Boards) BankModel(package, board);
    }

    /// <summary>
    /// The built-in plug-ins, then the package's own when its <c>platform.json</c> names one. A built-in plug-in that does not
    /// load is an error at <paramref name="at"/>; the package's, at its <c>plugin</c> field (decision 2026-12-16, question 239 (e)).
    /// </summary>
    internal static List<IPlugin> PluginsFor(Platform platform, SourcePos at)
    {
        var plugins = new List<IPlugin>();
        if (Directory.Exists(BuiltInFolder))
            plugins.AddRange(Get(BuiltInFolder, Directory.EnumerateFiles(BuiltInFolder, "*.dll").Order(StringComparer.Ordinal), true, at, false));
        if (platform.Plugin is { } own)
            plugins.AddRange(Get(own.Name, [own.Name], false, own.At, platform.Source == PackageSource.BuiltIn));
        return plugins;
    }

    /// <summary>The plug-ins of <paramref name="dlls"/>, loaded once per process under <paramref name="key"/>.</summary>
    /// <param name="shared">
    /// A built-in package's plug-in: when the compiler's own context can load an assembly of its name, that one is used, so
    /// that a program that references the plug-in (the tests, which read the NES's chips through <c>Chips&lt;NesBus&gt;()</c>)
    /// sees the same types. The released compiler references no package's plug-in, so there it loads in a context of its own.
    /// </param>
    private static IReadOnlyList<IPlugin> Get(string key, IEnumerable<string> dlls, bool builtIn, SourcePos at, bool shared)
    {
        var loaded = _folders.GetOrAdd(Path.GetFullPath(key), _ => new Lazy<Loaded>(() => Load(dlls, builtIn, shared))).Value;
        if (loaded.Problem is not null) throw Refused(at, loaded.Problem);
        return loaded.Plugins;
    }

    /// <summary>A plug-in that does not load or is refused (decision 2026-12-16, question 239 (e)): E0876, at the <c>plugin</c> field.</summary>
    private static CompileError Refused(SourcePos at, string problem) =>
        new(at, problem, $"Replace the plug-in with one built for this compiler that uses only {PluginReferences.Kept}", "E0876");

    /// <summary>
    /// The plug-ins of <paramref name="dlls"/>, each loaded in a context of its folder: each public class that implements
    /// <see cref="IPlugin"/>, checked. Another DLL in the folder is loaded only as a dependency of these.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "A plug-in is not trimmed, and the published compiler keeps the interface and the parts of .NET plug-ins use (Grousy.Cli's PluginRoots.xml).")]
    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "A plug-in's own types are not trimmed.")]
    private static Loaded Load(IEnumerable<string> dlls, bool builtIn, bool shared)
    {
        var plugins = new List<IPlugin>();
        FolderContext? context = null;
        foreach (string dll in dlls)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(dll))!;
            context ??= new FolderContext(folder);
            IPlugin[] found;
            try
            {
                var assembly = (shared ? FromCompiler(dll) : null) ?? context.Load(dll);
                found = [.. assembly.GetExportedTypes()
                    .Where(t => t.IsClass && !t.IsAbstract && typeof(IPlugin).IsAssignableFrom(t))
                    .Select(t => (IPlugin)Activator.CreateInstance(t)!)];
            }
            catch (Exception e) when (e is BadImageFormatException or FileLoadException or FileNotFoundException or ReflectionTypeLoadException or TargetInvocationException or MissingMethodException or TypeLoadException)
            {
                return new([], $"The plug-in {Path.GetFileName(dll)} in {folder} does not load: {e.Message}");
            }
            if (!builtIn && found.Length == 0)
                return new([], $"The plug-in {Path.GetFileName(dll)} in {folder} has no public class that implements IPlugin.");
            foreach (var plugin in found)
            {
                if (Problem(plugin, builtIn, Path.GetFileName(dll)) is { } problem) return new([], problem);
                plugins.Add(plugin);
            }
        }
        return new(plugins, null);
    }

    /// <summary>The assembly of <paramref name="dll"/>'s name in the compiler's own context, when that context can load one; else null.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "A plug-in is not trimmed.")]
    private static Assembly? FromCompiler(string dll)
    {
        try { return AssemblyLoadContext.Default.LoadFromAssemblyName(AssemblyName.GetAssemblyName(dll)); }
        catch (FileNotFoundException) { return null; }
    }

    /// <summary>
    /// Why <paramref name="plugin"/> cannot be used, or null: it was built for another version of the interface, or, in a
    /// package (not <paramref name="builtIn"/>), it names a writer, a routine, a device model or a bank model without its own name first.
    /// </summary>
    internal static string? Problem(IPlugin plugin, bool builtIn, string dll)
    {
        if (plugin.InterfaceVersion != PluginInterface.Version)
            return $"The plug-in '{plugin.Name}' ({dll}) is built for version {plugin.InterfaceVersion} of the plug-in interface, and this compiler supports version {PluginInterface.Version}.";
        var names = plugin.Writers.Select(w => ("writer", w.Name)).Concat(plugin.Routines.Select(r => ("routine", r.Name)))
            .Concat(plugin.Devices.Select(d => ("device model", d.Name))).Concat(plugin.BankModels.Select(m => ("bank model", m.Name)));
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
