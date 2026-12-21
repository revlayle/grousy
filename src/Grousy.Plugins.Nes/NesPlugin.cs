namespace Grousy.Plugins.Nes;

/// <summary>
/// The NES package's plug-in: <c>nes.devices</c>, <c>grousy run</c>'s model of the NES's chips (<see cref="NesBus"/>), which
/// the package's <c>platform.json</c> names in <c>run.devices</c>; and <c>nes.mmc1</c>, MMC1's bank register (<see cref="Mmc1"/>),
/// which the <c>mmc1</c> board's <c>run</c> names.
/// </summary>
public sealed class NesPlugin : IPlugin
{
    public string Name => "nes";
    public int InterfaceVersion => PluginInterface.Version;
    public IReadOnlyList<IFileWriter> Writers => [];
    public IReadOnlyList<IRomRoutine> Routines => [];
    public IReadOnlyList<IDeviceModel> Devices { get; } = [new Model()];
    public IReadOnlyList<IBankModel> BankModels { get; } = [new Mmc1()];

    /// <summary>The PPU and the controllers; the board's bank register comes with the run.</summary>
    private sealed class Model : IDeviceModel
    {
        public string Name => "nes.devices";

        /// <summary>The cartridge is the program: there is no ROM to stop a <c>brk</c> (decision 2026-11-15).</summary>
        public bool BrkRunsIrqHandler => true;

        public IDevices Start(DeviceStart start) =>
            new NesBus(start.Memory, start.File, start.Banks, start.BankWindows) { Buttons = start.Input, Characters = start.Characters };
    }
}
