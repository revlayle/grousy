using Grousy.Compiler.Syntax;
using System.Text;
using Grousy.Compiler.Backend;
using Grousy.Cpu;

namespace Grousy.Compiler.Tools;

/// <summary>How <see cref="Runner.Run"/> runs a program.</summary>
internal sealed record RunOptions
{
    /// <summary>The run stops after this many cycles if main has not returned.</summary>
    public long MaxCycles { get; init; } = 20_000_000;
    /// <summary>If above 0, an IRQ is raised this many cycles after the last one was taken (through the vector at $FFFE, once the program enables interrupts).</summary>
    public long IrqEvery { get; init; }
    /// <summary>The main file's name, for the source lines of index check errors.</summary>
    public string MainFile { get; init; } = "program.grousy";
    /// <summary>Bytes written into memory after the program is loaded, before it starts (<c>--set</c>).</summary>
    public IReadOnlyList<MemorySet> Sets { get; init; } = [];
    /// <summary>The input the machine reads (the NES's pads, <see cref="NesPads"/>); null for none pressed.</summary>
    public MachineInput? Input { get; init; }
}

/// <summary>
/// A byte to write before a run, as <c>--set $DC00=$FF</c> gives it: an address and a value, each
/// decimal or starting with <c>$</c>. Used for inputs such as the joystick, which the emulator does not have.
/// </summary>
internal sealed record MemorySet(int Address, byte Value)
{
    public static MemorySet Parse(string text)
    {
        int equals = text.IndexOf('=');
        if (equals < 0)
            throw new OptionError(new Message($"'{text}' is not an address and a byte.", "Write them as $DC00=$FF", "E0735"));
        int address = Number(text[..equals].Trim(), 0xFFFF, "an address");
        int value = Number(text[(equals + 1)..].Trim(), 0xFF, "a byte (0 to 255)");
        return new MemorySet(address, (byte)value);

        int Number(string s, int max, string what)
        {
            if (!TryNumber(s, out int n) || n > max) throw new OptionError(new Message($"'{text}': '{s}' is not {what}.", "Write $DC00=$FF or 56320=255", "E0736"));
            return n;
        }
    }

    /// <summary>A number as the tools take it: decimal, or hex after <c>$</c>. The one parser of <c>--set</c> and <c>--dump</c>.</summary>
    internal static bool TryNumber(string s, out int n) => s.StartsWith('$')
        ? int.TryParse(s[1..], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out n)
        : int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out n);
}

/// <summary>Cycles spent inside one function, callees included, over a run.</summary>
internal sealed record FunctionTime(string Name, long Calls, long Cycles);

/// <summary>
/// The result of a run. <see cref="Cycles"/> counts from the program's first instruction; <see cref="MainCycles"/>
/// from main's first instruction to its return (null if main never started). <see cref="IndexErrors"/>
/// are the array indexes and <c>indexed match</c> values the emulator found outside their tables (M20).
/// </summary>
internal sealed record RunResult(
    bool Returned, string Stop, long Cycles, long? MainCycles, int Interrupts, Ram Ram, Cpu6502 Cpu,
    string Output, Profile Profile, IReadOnlyList<FunctionTime> Functions, IReadOnlyList<IndexError> IndexErrors)
{
    /// <summary>The machine the program ran on.</summary>
    public required Platform Platform { get; init; }
    /// <summary>The machine the program ran on, which holds its screen and chips.</summary>
    internal Machine Machine { get; init; } = null!;
    /// <summary>The machine's chips of type <typeparamref name="T"/> (the NES plug-in's <c>NesBus</c>), or null.</summary>
    public T? Chips<T>() where T : class => Machine.Chips<T>();
}


/// <summary><c>grousy run</c>'s counts in a <see cref="StepLoop"/>: cycles by place, the functions' calls and times, and when main started.</summary>
/// <param name="main">The address of main, or -1.</param>
internal sealed class RunTimes(Profile profile, Runner.CallTimes calls, int main)
{
    public Profile Profile => profile;
    public Runner.CallTimes Calls => calls;
    /// <summary>The cycles when main's first instruction ran, or null if it never did.</summary>
    public long? MainStart { get; private set; }

    /// <summary>Before the instruction at <paramref name="pc"/>.</summary>
    public void Before(int pc, long cycles)
    {
        if (pc == main && MainStart is null) MainStart = cycles;
    }

    /// <summary>An interrupt taken, in <paramref name="cycles"/>, into its handler at <paramref name="pc"/>.</summary>
    public void Interrupted(long cycles, int pc)
    {
        profile.InterruptCycles += cycles;
        calls.Entered(pc);
    }
}

/// <summary>
/// Runs a compiled program in the built-in emulator, from its start until main returns or a cycle
/// limit: <c>grousy run</c> and <c>grousy bench</c>. Memory is plain RAM: the chips (the C64's VIC-II, SID
/// and CIAs, the Atari's ANTIC, GTIA, POKEY and PIA) are not emulated, so their registers read back
/// what was written. Memory and registers start as <see cref="StartState"/> sets them, not zero; the
/// text screen starts blank. A few ROM routines have stand-ins that take no cycles (<c>run.routines</c>, the plug-ins' <see cref="Grousy.Plugins.IRomRoutine"/>,
/// named in each package's run section); text they print goes to the screen and to <see cref="RunResult.Output"/>.
/// Reaching any other ROM address stops the run. Array indexes and <c>indexed match</c> values are
/// checked (<see cref="IndexChecker"/>); a match value outside its span stops the run, since its jump
/// goes to an address no one chose.
/// </summary>
internal static class Runner
{
    public static RunResult Run(CompileResult program, RunOptions? options = null)
    {
        options ??= new RunOptions();
        if (program.HaltAddress < 0)
            throw new RunError(new Message("A binary without main cannot be run on its own.", "Call it from a program that loads it, and run that program", "E0737"));
        var (machine, ram, cpu) = Start(program, options);

        var times = new RunTimes(new Profile(), new CallTimes(program, cpu, machine.PlaceOf), program.Symbols.GetValueOrDefault("main", -1));
        var output = new StringBuilder();
        var checker = new IndexChecker(program, options.MainFile, machine.PlaceOf);
        var loop = new StepLoop(machine, cpu, ram, program.HaltAddress)
        {
            MaxCycles = options.MaxCycles,
            IrqEvery = options.IrqEvery,
            Rom = (program.Platform.Rom, program.Sections.Select(s => (s.Address, End: s.Address + s.Size)).ToArray()),
            StopOnBadCode = true,
            Checker = checker,
            Times = times,
            Output = output,
        };
        var stopped = loop.Run();
        bool returned = stopped == StepStop.Halted;
        string stop = stopped switch
        {
            StepStop.Halted => "main returned",
            StepStop.Cycles => $"stopped after {options.MaxCycles} cycles; main had not returned",
            StepStop.StandIn => loop.Why!,
            StepStop.Rom => $"reached ${cpu.PC:X4} in ROM, which the emulator does not have (stand-ins: {machine.StandIns})",
            StepStop.Brk => $"brk at ${cpu.PC:X4} (often a jump into empty memory)",
            StepStop.Index => "stopped at an 'indexed match' value outside its span (see the index check)",
            StepStop.Illegal => $"illegal opcode ${loop.Illegal!.Opcode:X2} at ${loop.Illegal.Address:X4}",
            _ => throw new InvalidOperationException($"grousy run does not stop with {stopped}."),
        };

        // Up to halt: main's rts included, the jmp halt after it not run.
        long? mainCycles = cpu.Cycles - times.MainStart;
        return new RunResult(returned, stop, cpu.Cycles, mainCycles, loop.Interrupts, ram, cpu, output.ToString(), times.Profile, times.Calls.Times(), checker.Errors)
        {
            Platform = program.Platform,
            Machine = machine,
        };
    }

    /// <summary>The machine at the program's start: its stand-ins and memory, the program loaded, the CPU at the entry.</summary>
    private static (Machine Machine, Ram Ram, Cpu6502 Cpu) Start(CompileResult program, RunOptions options)
    {
        var machine = Machine.For(program.Platform, program);
        var ram = new Ram();
        StartState.Fill(ram);
        machine.Start(ram);
        var bus = machine.Load(program, ram, options.Input);
        foreach (var set in options.Sets) ram.Bytes[set.Address] = set.Value;
        var cpu = new Cpu6502(bus, program.Platform.Cpu) { PC = (ushort)program.Entry, SP = 0xFF, I = true };
        StartState.Set(cpu);
        return (machine, ram, cpu);
    }

    /// <summary>The calls of each function and the cycles spent in them, from where it is entered until its frame ends.</summary>
    internal sealed class CallTimes
    {
        private readonly Cpu6502 _cpu;
        private readonly Func<int, int> _placeOf;
        /// <summary>The functions by the place of their first instruction (code in two banks may share an address).</summary>
        private readonly Dictionary<int, string> _functions;
        private readonly Dictionary<string, (long Calls, long Cycles)> _calls = [];
        private readonly Stack<(string Name, int Sp, long Start)> _active = new();

        public CallTimes(CompileResult program, Cpu6502 cpu, Func<int, int> placeOf)
        {
            (_cpu, _placeOf) = (cpu, placeOf);
            _functions = program.Sections
                .Where(p => program.Symbols.TryGetValue(p.Name, out int at) && at == p.Address)
                .GroupBy(p => CodePlace.Of(p.Address, CodePlace.BankOf(p.Overlay))).ToDictionary(g => g.Key, g => g.First().Name);
        }

        public void Entered(int at)
        {
            if (_functions.TryGetValue(_placeOf(at), out var name)) _active.Push((name, _cpu.SP, _cpu.Cycles));
        }

        /// <summary>
        /// A <c>jmp</c> to another function's start, or going on into the one placed next, is a call too: the last one of the
        /// function it is in, whose frame ends with it. A jump to the start of the running function is a loop.
        /// </summary>
        public void Jumped(int to)
        {
            if (_functions.TryGetValue(_placeOf(to), out var name) && !(_active.Count > 0 && _active.Peek().Name == name)) Entered(to);
        }

        /// <summary>A function's frame ends when the stack pointer rises above where it was on entry (rts, rti).</summary>
        public void Left()
        {
            while (_active.Count > 0 && _cpu.SP > _active.Peek().Sp) Close(_active.Pop());
        }

        /// <summary>The functions' times, most cycles first; the functions still running end now.</summary>
        public List<FunctionTime> Times()
        {
            while (_active.Count > 0) Close(_active.Pop());
            return _calls.Select(c => new FunctionTime(c.Key, c.Value.Calls, c.Value.Cycles)).OrderByDescending(t => t.Cycles).ToList();
        }

        private void Close((string Name, int Sp, long Start) f)
        {
            var (n, c) = _calls.GetValueOrDefault(f.Name);
            _calls[f.Name] = (n + 1, c + _cpu.Cycles - f.Start);
        }
    }

    /// <summary>The text screen's address, columns and rows after a run (the C64's at $0400, the Atari's at SAVMSC, the NES's nametable at $2000 in PPU memory).</summary>
    public static (int Address, int Columns, int Rows) Screen(RunResult run) => run.Machine.Screen(run.Ram);

    /// <summary>The lines of the text screen after a run, without trailing spaces.</summary>
    public static IReadOnlyList<string> ScreenText(RunResult run) => run.Machine.ScreenText(run.Ram);
}
