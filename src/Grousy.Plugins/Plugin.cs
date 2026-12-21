namespace Grousy.Plugins;

/// <summary>
/// The plug-in interface's version. A plug-in gives the version it was built against (<see cref="IPlugin.InterfaceVersion"/>);
/// the compiler loads a plug-in whose version it supports and reports any other as an error in the package. The version
/// grows when a member is removed or changes its meaning; members added later keep it.
/// </summary>
public static class PluginInterface
{
    /// <summary>This interface's version.</summary>
    public const int Version = 1;
}

/// <summary>
/// A plug-in: a DLL in a platform package's folder, or in <c>plugins/</c> next to the compiler (the core plug-in), with one
/// public class that implements this interface and has a public constructor without parameters. The compiler loads it in
/// the build's output step, <c>grousy run</c> and the test harness only, never while checking a program or in the language
/// server. Its names are what <c>platform.json</c> names: a package's plug-in names each of its writers, routines, device models and bank models with
/// its own name first (<c>vic20.tap</c>, <c>oric.cload</c>), so that two plug-ins cannot provide the same name.
/// </summary>
public interface IPlugin
{
    /// <summary>The plug-in's name: lowercase letters, digits and '-', the first part of each name it provides.</summary>
    string Name { get; }

    /// <summary>The <see cref="PluginInterface.Version"/> the plug-in was built against.</summary>
    int InterfaceVersion { get; }

    /// <summary>The file writers the plug-in provides, which <c>platform.json</c>'s <c>file</c> and <c>plain</c> name.</summary>
    IReadOnlyList<IFileWriter> Writers { get; }

    /// <summary>The ROM routines the plug-in provides, which <c>platform.json</c>'s <c>run.routines</c> name.</summary>
    IReadOnlyList<IRomRoutine> Routines { get; }

    /// <summary>The machines' chips the plug-in provides, which <c>platform.json</c>'s <c>run.devices</c> names; none unless it says.</summary>
    IReadOnlyList<IDeviceModel> Devices => [];

    /// <summary>The boards' bank registers the plug-in provides, which a board's <c>run</c> names; none unless it says.</summary>
    IReadOnlyList<IBankModel> BankModels => [];
}

/// <summary>A writer of one kind of program file (spec 12.2): it turns the bytes the compiler laid out into the file.</summary>
public interface IFileWriter
{
    /// <summary>The name <c>platform.json</c>'s <c>writer</c> gives it.</summary>
    string Name { get; }

    /// <summary>
    /// True when the file holds every byte from the lowest address to the highest, the gaps between the program's areas
    /// included (a .prg); false when it holds only the runs of bytes. The build's report lists one range or each run.
    /// </summary>
    bool HoldsGaps { get; }

    /// <summary>The file's bytes.</summary>
    /// <param name="image">What the compiler laid out for the file.</param>
    /// <returns>The whole file, as it is written to disk.</returns>
    byte[] Write(FileImage image);

    /// <summary>
    /// How many banks of ROM a cartridge's file holds when the program needs <paramref name="needed"/>, its sizes being the
    /// writer's rule (iNES: a power of two). The compiler lays out that many, the fixed bank last, and fills the end of every
    /// bank the board gives (<c>eachBank</c>) in the ones no code uses too. A program file without banks never asks.
    /// </summary>
    /// <param name="needed">The banks the program uses, the fixed one included: 1 or more.</param>
    /// <returns>The banks the file holds, at least <paramref name="needed"/>.</returns>
    int BankCount(int needed) => needed;
}

/// <summary>A run of bytes and the address its first byte loads at.</summary>
/// <param name="Address">The address of the first byte, 0-65535.</param>
/// <param name="Bytes">The bytes.</param>
public readonly record struct Segment(int Address, byte[] Bytes);

/// <summary>
/// What a file writer gets: the program's bytes, laid out by the compiler. For a program, an overlay or a binary, the
/// image is every byte from <see cref="First"/> to the highest address used, gaps as zeros, and <see cref="Segments"/>
/// the runs of bytes. For a cartridge, the image is its ROM in the order the board lays it out, unused bytes $FF, and there
/// are no segments: with banks, the banks by number, then the fixed ROM; else the board's ROM areas by address, as much of
/// them as the program needs. The board's facts are in <see cref="Settings"/> and further areas (the NES's CHR ROM) in <see cref="Parts"/>.
/// </summary>
/// <param name="First">The image's first address: the lowest address used, or the platform's load address; for a cartridge with banks, the fixed ROM's.</param>
/// <param name="Image">The bytes from <paramref name="First"/> on.</param>
/// <param name="Segments">The runs of bytes, by address.</param>
/// <param name="Run">Where the program starts, for a file that names it (a .xex); null for an overlay, a binary, or a file the system starts at its load address.</param>
public sealed record FileImage(int First, byte[] Image, IReadOnlyList<Segment> Segments, int? Run)
{
    /// <summary>Numbers the file's header records, by name, as a cartridge's board and its options give them (<c>settings</c>): for the NES, <c>mapper</c> and <c>mirroring</c> (1 vertical, 0 horizontal).</summary>
    public IReadOnlyDictionary<string, int> Settings { get; init; } = new Dictionary<string, int>();

    /// <summary>Further areas of a cartridge's file, by name: <c>chr</c>, the 8 KB of a <c>chr</c> range (the NES's CHR ROM), empty when the board forbids one (CHR RAM).</summary>
    public IReadOnlyDictionary<string, byte[]> Parts { get; init; } = new Dictionary<string, byte[]>();
}
