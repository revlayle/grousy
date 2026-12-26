using Grousy.Cpu;

namespace Grousy.Compiler.Tests;

/// <summary>platforms/c64/joystick (spec 10.1): the C64's two joysticks, against a model of CIA 1's ports.</summary>
[Trait("Platform", "c64")]
public class JoystickTests
{
    /// <summary>
    /// CIA 1's ports as the keyboard and the joysticks drive them. A pin of port A is low when the program wrote a 0 to
    /// it or joystick 2 pulls it low, and a read gives the pins. A pin of port B is low when joystick 1 pulls it low, or
    /// when a key connects it to a column (a pin of port A) that is low. Each joystick moves on after each read of its port.
    /// </summary>
    private sealed class Cia1(IBus inner, byte[] one, byte[] two, (int Column, int Row)? key = null) : IBus
    {
        public List<byte> PortAWrites { get; } = [];
        public int ReadsA { get; private set; }
        public int ReadsB { get; private set; }

        private static byte At(byte[] states, int read) => states.Length == 0 ? (byte)0 : states[Math.Min(read, states.Length - 1)];

        public byte Read(ushort address)
        {
            int columns = (PortAWrites.Count > 0 ? PortAWrites[^1] : 0x7F) & ~At(two, ReadsA) & 0xFF;
            if (address == 0xDC00)
            {
                ReadsA++;
                return (byte)columns;
            }
            if (address != 0xDC01) return inner.Read(address);
            int rows = ~At(one, ReadsB++) & 0xFF;
            if (key is { } k && (columns >> k.Column & 1) == 0) rows &= ~(1 << k.Row);
            return (byte)rows;
        }

        public void Write(ushort address, byte value)
        {
            if (address == 0xDC00) PortAWrites.Add(value);
            else inner.Write(address, value);
        }

        public void Attach(Cpu6502 cpu) => inner.Attach(cpu);
    }

    private static (Run Run, Cia1 Cia) Play(string source, byte[] one, byte[] two, (int, int)? key = null)
    {
        Cia1? cia = null;
        var run = Run.Of(Run.Compile(source), bus: inner => cia = new Cia1(inner, one, two, key));
        return (run, cia!);
    }

    /// <summary>Reads a port <paramref name="count"/> times and keeps its three fields after each read.</summary>
    private static string Reads(int port, int count, string before = "") => $$"""
        import joystick
        var held: [u8; {{count}}]
        var pressed: [u8; {{count}}]
        var released: [u8; {{count}}]
        fn main() {
            {{before}}
            for i in 0..{{count}} {
                joystick.read{{port}}()
                held[i] = joystick.{{Name(port)}}.held
                pressed[i] = joystick.{{Name(port)}}.pressed
                released[i] = joystick.{{Name(port)}}.released
            }
        }
        """;

    private static string Name(int port) => port == 1 ? "one" : "two";

    private static void CheckReads(Run run, byte[] states, int first = 0, int before = 0)
    {
        for (int i = first; i < states.Length; i++)
        {
            int now = states[i], last = i == first ? before : states[i - 1];
            Assert.Equal((now, now & ~last, last & ~now),
                (run.U8("held", i - first), run.U8("pressed", i - first), run.U8("released", i - first)));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Each_bit_is_held_pressed_and_released(int port)
    {
        // Each bit alone: down for two reads, up for two; then a move to the next bit at once; then every pair of states a
        // seeded walk gives.
        var states = new List<byte> { 0 };
        for (int bit = 1; bit <= 16; bit <<= 1) states.AddRange([(byte)bit, (byte)bit, 0, 0]);
        for (int bit = 1; bit <= 16; bit <<= 1) states.Add((byte)bit);
        states.Add(31);
        var random = new Random(1);
        while (states.Count < 250) states.Add((byte)random.Next(32));
        byte[] played = [.. states];
        var (run, cia) = Play(Reads(port, played.Length), port == 1 ? played : [], port == 2 ? played : []);
        CheckReads(run, played);
        Assert.Equal(played.Length, port == 1 ? cia.ReadsB : cia.ReadsA);
        Assert.Equal(0, port == 1 ? cia.ReadsA : cia.ReadsB);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Clear_takes_what_is_down_as_held(int port)
    {
        // Fire and up are down at the clear, whose read is the first; fire stays down for a read more.
        byte[] states = [17, 17, 16, 0, 16];
        var (run, _) = Play($$"""
            {{Reads(port, 4, $"joystick.clear{port}()\n    at_clear[0] = joystick.{Name(port)}.held\n    at_clear[1] = joystick.{Name(port)}.pressed | joystick.{Name(port)}.released")}}
            var at_clear: [u8; 2]
            """, port == 1 ? states : [], port == 2 ? states : []);
        Assert.Equal((17, 0), (run.U8("at_clear", 0), run.U8("at_clear", 1)));
        CheckReads(run, states, first: 1, before: 17);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Clear_forgets_a_press_and_a_release(int port)
    {
        byte[] states = [1, 2, 2];          // the second read has a press (2) and a release (1)
        var (run, _) = Play($$"""
            import joystick
            var before: u8
            var after: u8
            fn main() {
                joystick.read{{port}}()
                joystick.read{{port}}()
                before = joystick.{{Name(port)}}.pressed | joystick.{{Name(port)}}.released
                joystick.clear{{port}}()
                after = joystick.{{Name(port)}}.pressed | joystick.{{Name(port)}}.released
            }
            """, port == 1 ? states : [], port == 2 ? states : []);
        Assert.Equal((3, 0), (run.U8("before"), run.U8("after")));
    }

    [Theory]
    [InlineData("read1")]
    [InlineData("clear1")]
    public void No_key_shows_as_a_move_of_joystick_1(string function)
    {
        string source = $"import c64\nimport joystick\nvar held: u8\nfn main() {{\n    c64.cia1.port_a = COLUMNS\n    joystick.{function}()\n    held = joystick.one.held\n}}\n";
        foreach (byte columns in new byte[] { 0x7F, 0x00 })
        {
            string program = source.Replace("COLUMNS", columns.ToString());
            for (int key = 0; key < 64; key++)
            {
                Assert.Equal(0, Play(program, [], [], (key / 8, key % 8)).Run.U8("held"));
                Assert.Equal(9, Play(program, [9], [], (key / 8, key % 8)).Run.U8("held"));
            }
        }
    }

    [Theory]
    [InlineData("read1")]
    [InlineData("clear1")]
    public void Joystick_1s_read_leaves_the_kernals_value_in_port_a(string function)
    {
        // Also while joystick 2 pulls lines of port A low: what is written back is $7F, not the pins.
        foreach (byte two in new byte[] { 0, 1, 2, 4, 8, 16, 31 })
        {
            var (run, cia) = Play($"import joystick\nvar held: u8\nfn main() {{\n    joystick.{function}()\n    held = joystick.one.held\n}}\n", [5], [two]);
            Assert.Equal([0xFF, 0x7F], cia.PortAWrites);
            Assert.Equal(5, run.U8("held"));
        }
    }

    [Theory]
    [InlineData("read2")]
    [InlineData("clear2")]
    public void Joystick_2s_read_writes_to_no_port(string function)
    {
        var (_, cia) = Play($"import joystick\nfn main() {{ joystick.{function}() }}\n", [], [1]);
        Assert.Empty(cia.PortAWrites);
        Assert.Equal((1, 0), (cia.ReadsA, cia.ReadsB));
    }

    [Theory]
    [InlineData(1, "two")]
    [InlineData(2, "one")]
    public void A_program_that_uses_one_port_has_nothing_of_the_other(int port, string other)
    {
        var used = Run.Compile($"import joystick\nvar x: u8\nfn main() {{\n    joystick.read{port}()\n    joystick.clear{port}()\n    x = joystick.{Name(port)}.pressed\n}}\n");
        Assert.DoesNotContain(used.Symbols.Keys, name => name == $"joystick.{other}" || name.StartsWith($"joystick.{other}."));
        Assert.DoesNotContain(used.Symbols.Keys, name => name is not null && name.StartsWith("joystick.") && name.EndsWith((3 - port).ToString()));
        Assert.Contains($"joystick.{Name(port)}", used.Symbols.Keys);
        // An import that nothing uses adds no bytes.
        Assert.Equal(Run.Compile("fn main() { }").File, Run.Compile("import joystick\nfn main() { }").File);
    }

    [Fact]
    public void A_handler_reads_and_main_waits_for_the_press()
    {
        // The variables are used from two roots, so main's loop reads them on each pass (spec 8.1).
        Cia1? cia = null;
        var result = Run.Compile("""
            import c64
            import joystick
            var done: u8
            interrupt fn frame() { joystick.read2() }
            fn main() {
                c64.kernal_off()
                c64.set_irq(addr(frame))
                c64.interrupts_on()
                while joystick.two.pressed & joystick.FIRE == 0 { }
                c64.interrupts_off()
                done = 1
            }
            """);
        var run = Run.Of(result, irqEvery: 500, bus: inner => cia = new Cia1(inner, [], [0, 0, 1, 0, 16]));
        Assert.Equal(1, run.U8("done"));
        Assert.Equal(5, cia!.ReadsA);
    }

    [Fact]
    public void The_costs_of_a_read()
    {
        // The numbers in docs/status.md and the skill: bytes, and cycles with the jsr and rts.
        var costs = new[] { "read1", "read2", "clear1", "clear2" }.Select(f => (f, Bytes(f), Cycles(f)));
        Assert.Equal([("read1", 43, 66), ("read2", 35, 56), ("clear1", 27, 44), ("clear2", 19, 34)], costs);

        static string Main(string body) => $"import joystick\nfn main() {{ {body} }}\n";
        static int Bytes(string f) => Run.Compile(Main($"joystick.{f}()")).Sections.Single(s => s.Name == "joystick." + f).Size;
        static long Cycles(string f) => Play(Main($"joystick.{f}(); joystick.{f}(); joystick.{f}()"), [], []).Run.Cpu.Cycles
            - Play(Main($"joystick.{f}(); joystick.{f}()"), [], []).Run.Cpu.Cycles;
    }
}
