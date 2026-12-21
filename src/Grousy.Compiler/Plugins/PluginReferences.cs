using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Grousy.Compiler;

/// <summary>
/// What a package's plug-in may use of .NET (decision 2026-12-16, question 239 (d)): the parts the trimmed release keeps
/// (Grousy.Cli's <c>PluginRoots.xml</c>). <c>grousy platform install</c> reads a DLL's references with .NET's metadata
/// reader, without running it, and refuses one that uses another part, so a plug-in that works under <c>dotnet run</c> cannot
/// fail in the release. A part is an assembly, and in <c>System.Runtime</c>, through which a plug-in reaches .NET's core, a
/// namespace.
/// </summary>
internal static class PluginReferences
{
    /// <summary>The assemblies a plug-in may reference whole: the interface, collections and LINQ.</summary>
    private static readonly string[] Assemblies = ["Grousy.Plugins", "System.Collections", "System.Linq"];

    /// <summary>The namespaces of <c>System.Runtime</c> a plug-in may use whole.</summary>
    private static readonly string[] Namespaces = ["System", "System.Collections", "System.Collections.Generic", "System.Text", "System.Runtime.CompilerServices"];

    /// <summary>Namespaces whose attributes alone (and the enum one of them takes) the C# compiler writes into assemblies: the version, debugging, nullable.</summary>
    private static readonly string[] AttributeNamespaces = ["System.Reflection", "System.Diagnostics", "System.Diagnostics.CodeAnalysis", "System.Runtime.Versioning"];

    /// <summary>The parts .NET keeps for plug-ins, as the refusal's fix names them.</summary>
    public const string Kept = "the plug-in interface, System, System.Collections, System.Collections.Generic, System.Text and System.Linq";

    /// <summary>
    /// The first part of .NET that <paramref name="dll"/>, or a DLL of its folder it references, uses and the release does not
    /// keep (<c>System.IO (System.Runtime)</c>, <c>System.Console</c>); null when it uses only what is kept.
    /// </summary>
    public static string? NotKept(string dll)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(dll))!;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>([Path.GetFullPath(dll)]);
        while (queue.TryDequeue(out var next))
        {
            if (!seen.Add(next)) continue;
            var types = TypeReferences(next, out var assemblies);
            foreach (var (assembly, ns, type) in types)
                if (Problem(assembly, ns, type) is { } part) return part;
            foreach (var assembly in assemblies)
            {
                string local = Path.Combine(folder, assembly + ".dll");
                if (File.Exists(local)) queue.Enqueue(local);
                else if (assembly != "System.Runtime" && !Assemblies.Contains(assembly)) return assembly;
            }
        }
        return null;
    }

    /// <summary>The part a reference to <paramref name="type"/> in <paramref name="ns"/> of <paramref name="assembly"/> uses when the release does not keep it, else null.</summary>
    internal static string? Problem(string assembly, string ns, string type)
    {
        if (assembly != "System.Runtime") return null;
        if (Namespaces.Contains(ns) || AttributeNamespaces.Contains(ns) && (type.EndsWith("Attribute", StringComparison.Ordinal) || type == "DebuggerBrowsableState")) return null;
        return $"{ns} (System.Runtime)";
    }

    /// <summary>The types <paramref name="dll"/> references in other assemblies, and the names of the assemblies it references.</summary>
    private static List<(string Assembly, string Namespace, string Type)> TypeReferences(string dll, out List<string> assemblies)
    {
        using var file = File.OpenRead(dll);
        using var pe = new PEReader(file);
        var reader = pe.GetMetadataReader();
        assemblies = [.. reader.AssemblyReferences.Select(h => reader.GetString(reader.GetAssemblyReference(h).Name))];
        var types = new List<(string, string, string)>();
        foreach (var handle in reader.TypeReferences)
        {
            var type = reader.GetTypeReference(handle);
            if (type.ResolutionScope.Kind != HandleKind.AssemblyReference) continue;
            var assembly = reader.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope);
            types.Add((reader.GetString(assembly.Name), reader.GetString(type.Namespace), reader.GetString(type.Name)));
        }
        return types;
    }
}
