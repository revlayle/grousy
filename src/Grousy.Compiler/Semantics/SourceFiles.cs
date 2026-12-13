namespace Grousy.Compiler.Semantics;

/// <summary>
/// Every file read of a compile: the modules, the folders the loader looks in, and <c>include_bytes</c>. A module open in an
/// editor is read from its buffer (a language server's unsaved text, M28), anything else from disk. The driver creates one
/// for each compile or check and passes it to the loader and the checker.
/// </summary>
/// <param name="openFile">The text of a module open in an editor, by its full path; null for a file that is not open. Null: every file is read from disk.</param>
internal sealed class SourceFiles(Func<string, string?>? openFile = null)
{
    /// <summary>Whether the module at <paramref name="path"/> is open in an editor.</summary>
    public bool IsOpen(string path) => openFile?.Invoke(Path.GetFullPath(path)) is not null;

    /// <summary>Whether the module at <paramref name="path"/> is open or on disk.</summary>
    public bool Exists(string path) => IsOpen(path) || File.Exists(path);

    /// <summary>A module's text: the editor's, or the file's on disk.</summary>
    public string Read(string path) => openFile?.Invoke(Path.GetFullPath(path)) ?? File.ReadAllText(path);

    /// <summary>A file's bytes, from disk (<c>include_bytes</c>). Throws the file system's exception when it cannot be read.</summary>
    public byte[] ReadBytes(string path) => File.ReadAllBytes(path);

    /// <summary>
    /// The name of <paramref name="file"/> in <paramref name="folder"/> as it is written on disk, which may differ in case
    /// from the name asked for where names ignore case (Windows).
    /// </summary>
    public string NameOnDisk(string folder, string file) => Path.GetFileName(Directory.GetFiles(folder, file).Single());

    /// <summary>Whether <paramref name="folder"/> exists on disk.</summary>
    public bool FolderExists(string folder) => Directory.Exists(folder);

    /// <summary>The folders in <paramref name="folder"/>, each path starting with <paramref name="folder"/>.</summary>
    public string[] Subfolders(string folder) => Directory.GetDirectories(folder);
}
