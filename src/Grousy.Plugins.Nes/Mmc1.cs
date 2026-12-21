namespace Grousy.Plugins.Nes;

/// <summary>
/// <c>nes.mmc1</c>, MMC1's bank register (mapper 1), which the <c>mmc1</c> board's <c>run</c> names: its shift register, PRG
/// modes, mirroring and the enable bits of the PRG RAM at $6000-$7FFF, but not CHR banks (CHR RAM is always the same 8 KB).
/// </summary>
internal sealed class Mmc1 : IBankModel
{
    public string Name => "nes.mmc1";

    public IBankRegister Start(BankStart start) => new Register(start.Banks);

    private sealed class Register(int banks) : IBankRegister
    {
        // MMC1 at power-on: its state is not known, so it is one in which a program needs the reset stub and the
        // whole setup: bits left in the shift register, the first bank fixed at $8000 and bank 0 at $C000,
        // one nametable, and the RAM off.
        private int _shift = 0x05, _shiftCount = 3;
        private int _control = 0x08, _chrBank = 0x10, _prgBank = 0x10;
        /// <summary>The cycle count at the last write: of two writes by one instruction, MMC1 takes the first.</summary>
        private long _lastWrite = -1;

        public int First => 0x8000;
        public int Last => 0xFFFF;

        public bool Read(int address, long cycle) => false;

        /// <summary>
        /// A write to the shift register. With bit 7 set it is reset, and the last bank is fixed at $C000; otherwise it
        /// takes bit 0, and the fifth such write sets the register that its address names: control ($8000),
        /// CHR bank 0 ($A000), CHR bank 1 ($C000, not modelled) or the PRG bank ($E000).
        /// </summary>
        public bool Write(int address, byte value, long cycle)
        {
            if (cycle >= 0 && cycle == _lastWrite) return false;
            _lastWrite = cycle;
            if ((value & 0x80) != 0)
            {
                (_shift, _shiftCount) = (0, 0);
                _control |= 0x0C;
                return true;
            }
            _shift |= (value & 1) << _shiftCount++;
            if (_shiftCount < 5) return false;
            switch (address >> 13 & 3)
            {
                case 0: _control = _shift; break;
                case 1: _chrBank = _shift; break;
                case 3: _prgBank = _shift; break;
            }
            (_shift, _shiftCount) = (0, 0);
            return true;
        }

        /// <summary>The PRG banks the registers give: 32 KB at once (PRG modes 0 and 1), the first bank fixed (2) or the last (3).</summary>
        public int BankAt(int address)
        {
            int bank = _prgBank & 0x0F, last = banks - 1;
            var (low, high) = (_control >> 2 & 3) switch { 2 => (0, bank), 3 => (bank, last), _ => (bank & ~1, bank | 1) };
            return (address < 0xC000 ? low : high) % banks;
        }

        /// <summary>The mirroring (control bits 0-1), and the PRG RAM, on when bit 4 of the PRG register and (on SNROM) of the CHR register is 0.</summary>
        public int? Line(string name) => name switch
        {
            "mirroring" => _control & 3,
            "ram" => ((_prgBank | _chrBank) & 0x10) == 0 ? 1 : 0,
            _ => null,
        };
    }
}
