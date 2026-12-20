namespace Grousy.Plugins;

/// <summary>
/// A board's bank register, for <c>grousy run</c> (decision 2026-12-20, question 241 (f)): what selects the bank of ROM the CPU
/// sees. A board's <c>run</c> in <c>platform.json</c> is one of two data forms, which the compiler models itself, or the name of
/// a model a plug-in provides (<c>nes.mmc1</c>: the plug-in's name, a dot, the model's). The machine's chips (<see cref="IDevices"/>)
/// get it in <see cref="DeviceStart.Banks"/>, pass it the CPU's accesses to its addresses, and show the banks it selects.
/// </summary>
public interface IBankModel
{
    /// <summary>The name a board's <c>run</c> gives.</summary>
    string Name { get; }

    /// <summary>The register for one run of a program.</summary>
    IBankRegister Start(BankStart start);
}

/// <summary>What a bank register gets when a run starts.</summary>
/// <param name="Banks">The banks of ROM in the program's file, the fixed one included: 1 or more.</param>
public sealed record BankStart(int Banks);

/// <summary>A run's bank register: the addresses it answers at, the banks it selects, and the lines it drives.</summary>
public interface IBankRegister
{
    /// <summary>The first address the register answers at: the chips pass it the CPU's reads and writes from here to <see cref="Last"/>.</summary>
    int First { get; }

    /// <summary>The last address the register answers at.</summary>
    int Last { get; }

    /// <summary>The CPU reads at <paramref name="address"/>, between <see cref="First"/> and <see cref="Last"/>.</summary>
    /// <param name="address">The address read.</param>
    /// <param name="cycle">The CPU's cycle count at the start of the instruction, or -1 when there is no CPU.</param>
    /// <returns>True when the read changed the banks or a line.</returns>
    bool Read(int address, long cycle);

    /// <summary>The CPU writes <paramref name="value"/> at <paramref name="address"/>, between <see cref="First"/> and <see cref="Last"/>.</summary>
    /// <param name="address">The address written.</param>
    /// <param name="value">The byte written.</param>
    /// <param name="cycle">The CPU's cycle count at the start of the instruction, or -1 when there is no CPU.</param>
    /// <returns>True when the write changed the banks or a line.</returns>
    bool Write(int address, byte value, long cycle);

    /// <summary>The bank the CPU sees at <paramref name="address"/>, 0 to <see cref="BankStart.Banks"/> - 1; -1 where the register selects none.</summary>
    /// <param name="address">An address in the board's ROM.</param>
    int BankAt(int address);

    /// <summary>
    /// A line the board drives that the chips read, by a name the chips' model gives (the NES's: <c>mirroring</c>, 0 or 1 one
    /// nametable, 2 vertical, 3 horizontal; <c>ram</c>, 1 when the board's RAM answers); null when the board does not drive it.
    /// </summary>
    /// <param name="name">The line's name.</param>
    int? Line(string name) => null;
}
