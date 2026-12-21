namespace Grousy.Compiler;

/// <summary>
/// What only the NES's cartridges have, for the core plug-in's <c>ines</c> writer, beyond any board's
/// (<see cref="CartridgeBuild"/>): the RAM's mirrors in the labels' places, and the mapper, the mirroring and CHR in the report.
/// </summary>
internal sealed class InesBuild(OutputBuild.Inputs inputs) : CartridgeBuild(inputs)
{
    /// <summary>The RAM's mirrors end here: the PPU's registers follow.</summary>
    private const int RamMirrorsEnd = 0x2000;

    protected override int? RamPlace(int address) => address < RamMirrorsEnd ? address & Platform.RamEnd : null;

    /// <summary>The mapper, and the build's mirroring from its options' writer settings (iNES: 1 vertical, 0 horizontal).</summary>
    protected override string HeaderFacts =>
        $" (mapper {cartridge.Settings.GetValueOrDefault("mapper")}), {(cartridge.Settings.GetValueOrDefault("mirroring") == 1 ? "vertical" : "horizontal")} mirroring";
    protected override string RomName => "PRG ROM";
    protected override string WorkRamName => "PRG RAM";
    protected override string FurtherRom => ChrRom ? $", {Size(PatternTables)} of CHR ROM" : ", CHR RAM";
}
