using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Semantics;

/// <summary>One source file: the program's main file, or a module loaded with <c>import</c>.</summary>
internal sealed class Module
{
    /// <summary>The name used to import it; empty for the main file.</summary>
    public required string Name { get; init; }
    public bool IsMain => Name.Length == 0;
    /// <summary>The file's path, or null for source text given without one.</summary>
    public required string? Path { get; init; }
    /// <summary>Where <c>include_bytes</c> and imports of user modules look: the file's directory.</summary>
    public required string Directory { get; init; }
    public required string Source { get; init; }
    public required ProgramSyntax Syntax { get; init; }
    /// <summary>Modules this file imports, by name.</summary>
    public Dictionary<string, Module> Imports { get; } = new();
    /// <summary>Names declared at the top level of this file, without the module name.</summary>
    public Dictionary<string, Symbol> Scope { get; } = new();
    /// <summary>The <c>import</c> in the main file that loads this module (its arguments set the module's parameters), or null.</summary>
    public ImportDecl? ImportedBy { get; set; }
    /// <summary>The overlay's module whose file this one goes in (<c>import song1 @ level1</c>, spec 8.5), or null.</summary>
    public Module? Host { get; set; }
    /// <summary>The overlay or bank area the main file places this module in (<c>import name @ area</c>, <c>@ area[n]</c>, or that of its <see cref="Host"/>), or null for a resident module.</summary>
    public string? OverlayArea => (Host ?? this).ImportedBy?.Area;
    /// <summary>Placed in a bank of a bank area (<c>@ area[n]</c>, spec 8.5): in ROM, so its variables are resident.</summary>
    public bool InBank => ImportedBy?.Bank is not null;
    /// <summary>The bank's number, once the checker has worked it out.</summary>
    public int? Bank => ImportedBy?.BankNumber;
    /// <summary>
    /// What is present as a whole in its area: an overlay, by the name of its own module, or the modules of one bank
    /// ("levels[1]"). Two units of one area are never present together (spec 8.5); null for a resident module.
    /// </summary>
    public string? Unit => StartsInBank ? StartupBankUnit : OverlayArea is null ? null : InBank ? Backend.CodePlace.BankUnit(OverlayArea, Bank) : (Host ?? this).Name;
    /// <summary>A startup or per-bank file on a board whose program runs from RAM (<see cref="Board.RunsFromRam"/>): its code and data are in bank 0. Set by the build.</summary>
    public bool StartsInBank { get; set; }
    /// <summary>The <see cref="Unit"/> of those files. No module of the program is in bank 0, so an area of this name does not clash.</summary>
    public static readonly string StartupBankUnit = Backend.CodePlace.BankUnit("startup", 0);
    /// <summary>A module found in the compiler's library folders (spec 2.2): never warned about (spec 13).</summary>
    public bool IsLibrary { get; init; }
    /// <summary>A module in the target platform's package folder or in a parent's: its parameters are the variants' and board options' to set.</summary>
    public bool IsPackages { get; init; }
    /// <summary>Set by the checker once the file's top-level declarations are in <see cref="Scope"/>.</summary>
    public bool Declared { get; set; }
    /// <summary>What the build uses the file for: an imported module, or a startup or per-bank file (spec 12.2, "Startup files").</summary>
    public ModuleRole Role { get; init; }

    /// <summary>The name a top-level declaration has outside this file: <c>text.put</c>. Names in the main file stay as written.</summary>
    public string Qualify(string name) => IsMain ? name : $"{Name}.{name}";
}

/// <summary>What the build uses a file for (spec 12.2, "Startup files").</summary>
internal enum ModuleRole
{
    /// <summary>The main file or a module it imports.</summary>
    Ordinary,
    /// <summary>The startup file: its <c>asm fn reset()</c> comes first, where the machine starts.</summary>
    Startup,
    /// <summary>A board's per-bank file (<c>eachBank</c>): assembled once and copied to the end of every bank.</summary>
    EachBank,
}

/// <summary>A startup or per-bank file the build adds to the program: its full path and its role.</summary>
internal sealed record BuildFile(string Path, ModuleRole Role);

/// <summary>Loads the main file and every module it imports, directly or through other modules.</summary>
internal static class ModuleLoader
{
    /// <returns>All files, each module before the files that import it; the main file is last.</returns>
    /// <param name="errors">Takes every error, and the loader goes on without a module it cannot load (spec 13). Null: the first error is thrown.</param>
    /// <param name="files">Where the modules are read from: the disk, or an editor's buffer for a module open in it.</param>
    /// <param name="platforms">The platforms installed: their package folders, and the names of the program's platform folders.</param>
    /// <param name="buildFiles">The startup and per-bank files the build adds (spec 12.2), given the main file's syntax; loaded before the main file with their imports.</param>
    /// <param name="sourceFolder">The program's folder without a <paramref name="sourcePath"/>; the current folder if null.</param>
    public static List<Module> Load(string source, string? sourcePath, Platform platform, PlatformCatalog platforms, string libraryDirectory, SourceFiles files, ErrorList? errors = null,
        Func<ProgramSyntax, IReadOnlyList<BuildFile>>? buildFiles = null, string? sourceFolder = null)
    {
        errors?.AddFile(sourcePath);
        var main = new Module
        {
            Name = "",
            Path = sourcePath,
            Directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(sourcePath ?? System.IO.Path.Combine(sourceFolder ?? "", "x"))) ?? ".",
            Source = source,
            Syntax = Parser.Parse(source, sourcePath, errors),
        };
        // A main file in another platform's folder (spec 2.2): its imports would come from that platform's modules.
        if (sourcePath is not null && platforms.OfProgramFolder(main.Directory)?.Name is { } other && other != platform.Name)
            throw new CompileError(new SourcePos(1, 1, sourcePath),
                $"This file is in the folder for the {other} platform ({main.Directory}); this program is compiled for {platform.Name}.", $"Use --target {other} for it, or a main file outside {other}/", "E0589");
        var loaded = new Dictionary<string, Module>();
        var order = new List<Module>();

        void Visit(Module m)
        {
            foreach (var import in m.Syntax.Imports)
            {
                try { Import(m, import); }
                catch (CompileError e) when (errors is not null)
                {
                    // Uses of the module add no errors of their own.
                    errors.Add(e);
                    m.Syntax.BrokenNames.Add((import.Name, import.Pos));
                }
            }
            order.Add(m);
        }

        void Import(Module m, ImportDecl import)
        {
            {
                if (import.Area is not null && !m.IsMain)
                    throw new CompileError(import.AreaPos,
                        "Only the program's main file places modules in overlay areas, since the areas belong to the whole program.", $"Import '{import.Name}' plainly here and write 'import {import.Name} @ {import.Area}' in the main file", "E0590");
                if (import.Args.Count > 0 && !m.IsMain)
                    throw new CompileError(import.Args[0],
                        $"Only the program's main file can set the parameters of '{import.Name}', since a module is loaded once.", $"Import it plainly here and set {import.Args[0].Name} in the main file", "E0591");
                if (!loaded.TryGetValue(import.Name, out var module))
                {
                    // The main file has rules no module has (spec 2.2), so it is not a module too. Checked on
                    // the file the import would load: a library module of the same name comes first.
                    string? mainPath = sourcePath is null ? null : System.IO.Path.GetFullPath(sourcePath);
                    bool IsMainFile(string p) => mainPath is not null && string.Equals(p, mainPath, StringComparison.OrdinalIgnoreCase);
                    CompileError MainImported() => new CompileError(import, m.IsMain ? new Message($"'{import.Name}' is this file, the program's main file, which cannot be imported.", "Remove this import", "E0592") : new Message($"'{import.Name}' is the program's main file, which cannot be imported.", $"Move what {m.Name} needs from it into a module that both import", "E0593"));
                    string path;
                    try { path = Find(import, m, platform, platforms, libraryDirectory, IsMainFile, files); }
                    catch (CompileError) when (IsMainFile(System.IO.Path.GetFullPath(System.IO.Path.Combine(m.Directory, import.Name + ".grousy"))))
                    {
                        throw MainImported();   // the main file has not been saved yet
                    }
                    if (IsMainFile(path)) throw MainImported();
                    var text = files.Read(path);
                    errors?.AddFile(path);
                    module = new Module
                    {
                        Name = import.Name,
                        Path = path,
                        Directory = System.IO.Path.GetDirectoryName(path)!,
                        Source = text,
                        Syntax = Parser.Parse(text, path, errors),
                        IsLibrary = InLibrary(System.IO.Path.GetDirectoryName(path)!, libraryDirectory, platforms),
                        IsPackages = platforms.LibraryFolders(platform).Any(f => string.Equals(System.IO.Path.GetFullPath(f), System.IO.Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase)),
                    };
                    // Registered before its imports are visited, so modules may import each other.
                    loaded[import.Name] = module;
                    Visit(module);
                }
                if (m.IsMain) module.ImportedBy = import;
                m.Imports[import.Name] = module;
            }
        }

        foreach (var file in buildFiles?.Invoke(main.Syntax) ?? [])
        {
            if (!files.Exists(file.Path))
                throw new CompileError(new SourcePos(1, 1, sourcePath),
                    $"The build's {(file.Role == ModuleRole.Startup ? "startup" : "per-bank")} file {file.Path} does not exist.", "Write the file, or correct the name that gives it", "E0922");
            var text = files.Read(file.Path);
            errors?.AddFile(file.Path);
            // Not registered by name: no import reaches it, and a module of the same name stays the program's.
            Visit(new Module
            {
                Name = BuildFileModuleName(file.Path),
                Path = file.Path,
                Directory = System.IO.Path.GetDirectoryName(file.Path)!,
                Source = text,
                Syntax = Parser.Parse(text, file.Path, errors),
                IsLibrary = InLibrary(System.IO.Path.GetDirectoryName(file.Path)!, libraryDirectory, platforms),
                Role = file.Role,
            });
        }
        Visit(main);
        SetHosts(main);
        return order;
    }

    /// <summary>
    /// <c>import song1 @ level1</c>: song1 goes in level1's overlay (spec 8.5). An area's name may not be a module's (8.4), so the
    /// name after '@' tells the two apart; the checker reports a name that is no overlay's module.
    /// </summary>
    private static void SetHosts(Module main)
    {
        foreach (var import in main.Syntax.Imports)
            if (import.Area is not null && main.Imports.GetValueOrDefault(import.Name) is { } placed && main.Imports.GetValueOrDefault(import.Area) is { } host && host != placed)
                placed.Host = host;
    }

    /// <summary>A startup or per-bank file's module name, for its labels: the file's name, with '_' for any character a name cannot have (provisional).</summary>
    internal static string BuildFileModuleName(string path) =>
        new([.. System.IO.Path.GetFileNameWithoutExtension(path).Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c : '_')]);

    /// <summary>
    /// The file for <c>import name</c>: the target platform's package folders, the library, then the
    /// program's folder for the target and the program's folder (spec 2.2). The program's folder is the
    /// importing file's, or the one above when that is a platform folder. A module only in another
    /// platform's folder, a package's or the program's, is an error.
    /// </summary>
    private static string Find(ImportDecl import, Module importer, Platform platform, PlatformCatalog platforms, string library, Func<string, bool> isMainFile, SourceFiles files)
    {
        string file = import.Name + ".grousy";
        bool inLibrary = InLibrary(importer.Directory, library, platforms);
        string program = !inLibrary && platforms.OfProgramFolder(importer.Directory) is not null
            ? System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(importer.Directory))! : importer.Directory;
        var packageFolders = platforms.LibraryFolders(platform);
        var candidates = packageFolders.Select(f => System.IO.Path.Combine(f, file)).Append(System.IO.Path.Combine(library, file)).ToList();
        int libraryCandidates = candidates.Count;
        if (!inLibrary) candidates.Add(System.IO.Path.Combine(program, platform.Name, file));
        candidates.Add(System.IO.Path.Combine(program, file));
        for (int i = 0; i < candidates.Count; i++)
        {
            var path = candidates[i];
            if (!files.Exists(path)) continue;
            // File names ignore case on Windows. The module name must match the file exactly, so that
            // a module is loaded once and the program also compiles where case matters.
            var dir = System.IO.Path.GetDirectoryName(path)!;
            var actual = files.IsOpen(path) ? file : files.NameOnDisk(dir, file);
            if (actual != file)
                throw new CompileError(import,
                    $"The module file is named {actual};", $"Write 'import {System.IO.Path.GetFileNameWithoutExtension(actual)}'", "E0594");
            var full = System.IO.Path.GetFullPath(path);
            // A program's own module may not have a library module's name (spec 2.2), so the library
            // never silently hides it. A main file of that name is never imported, and is allowed.
            if (i < libraryCandidates && !inLibrary)
                foreach (var own in candidates.Skip(libraryCandidates).Select(System.IO.Path.GetFullPath))
                    if (files.Exists(own) && !isMainFile(own) && !string.Equals(own, full, StringComparison.OrdinalIgnoreCase))
                        throw new CompileError(import,
                            $"'{import.Name}' is both a library module ({full}) and your file {own}.", $"Rename your file, e.g. to my_{file}, and import it by its new name", "E0595");
            return full;
        }

        foreach (var other in platforms.All.Where(p => p.Name != platform.Name && !packageFolders.Contains(p.Folder)))
            if (files.Exists(System.IO.Path.Combine(other.Folder, file)))
                throw new CompileError(import,
                    $"'{import.Name}' is a module for the {other.Name} platform; this program is compiled for {platform.Name}.", $"Remove the import, or use a module for {platform.Name}", "E0596");
        if (!inLibrary)
            foreach (var other in platforms.All.Where(p => p.Name != platform.Name))
                if (System.IO.Path.Combine(program, other.Name, file) is var there && files.Exists(there))
                    throw new CompileError(import,
                        $"'{import.Name}' is a module for the {other.Name} platform ({System.IO.Path.GetFullPath(there)}); this program is compiled for {platform.Name}.", $"Add {platform.Name}/{file}, or remove the import", "E0597");

        throw new CompileError(import,
            $"Cannot find module '{import.Name}': there is no {file} in the library ({library}) or in {program}.", $"Check the spelling, or put {file} next to the importing file", "E0598");
    }

    /// <summary>Whether a folder is the library or a platform package's.</summary>
    private static bool InLibrary(string folder, string library, PlatformCatalog platforms)
    {
        var lib = System.IO.Path.GetFullPath(library).TrimEnd(System.IO.Path.DirectorySeparatorChar);
        var dir = System.IO.Path.GetFullPath(folder).TrimEnd(System.IO.Path.DirectorySeparatorChar);
        return string.Equals(dir, lib, StringComparison.OrdinalIgnoreCase) || platforms.OfPackageFolder(dir) is not null;
    }
}
