using Grousy.Plugins;
using Grousy.Compiler.Semantics;

namespace Grousy.Compiler;

/// <summary>
/// A board's <c>run</c> (decision 2026-12-20, question 241 (f)): one of the two data forms, a write to a range that selects the
/// bank written under a mask (<see cref="Write"/>, UxROM's latch) or an access to an address that selects the bank its offset
/// gives (<see cref="Access"/>, AtariMax's $D500-$D57F), or a model a plug-in provides (<see cref="Model"/>, <c>nes.mmc1</c>).
/// </summary>
public sealed record BankRun
{
    /// <summary>The write form's range.</summary>
    public AddressRange? Write { get; init; }
    /// <summary>The write form's mask: the bits of the byte written that select the bank.</summary>
    public int Mask { get; init; } = 0xFF;
    /// <summary>The access form's range: an access to its first address + n selects bank n.</summary>
    public AddressRange? Access { get; init; }
    /// <summary>The plug-in's model.</summary>
    public PluginName? Model { get; init; }

    /// <summary>The model of a data form, which shows the bank it selects in the board's windows; null for a plug-in's model.</summary>
    internal IBankModel? DataModel() =>
        Write is { } write ? new BankForm("write", write, Mask, false)
        : Access is { } access ? new BankForm("access", access, 0xFF, true)
        : null;
}

/// <summary>The two data forms of a bank register (<see cref="BankRun"/>): the bank selected shows in each of the board's bank windows, wrapped at the window's count; bank 0 at the start.</summary>
internal sealed class BankForm(string name, AddressRange range, int mask, bool access) : IBankModel
{
    public string Name => name;

    public IBankRegister Start(BankStart start) => new Register(range, mask, access, start);

    private sealed class Register(AddressRange range, int mask, bool access, BankStart start) : IBankRegister
    {
        private int _bank;

        public int First => range.First;
        public int Last => range.Last;

        public bool Read(int address, long cycle) => access && Select(address - range.First);

        public bool Write(int address, byte value, long cycle) => Select(access ? address - range.First : value & mask);

        private bool Select(int bank)
        {
            if (bank == _bank) return false;
            _bank = bank;
            return true;
        }

        public int BankAt(int address) => start.Windows.FirstOrDefault(w => w.Contains(address)) is { } window ? _bank % start.BanksOf(window) : -1;
    }
}
