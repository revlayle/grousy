namespace Grousy.Plugins;

/// <summary>
/// A ROM routine of <c>grousy run</c> (decisions 2026-12-15, "ROM routines as data, the rest in C#" and "a library of named
/// ROM routines"): <c>platform.json</c> names it at the address where the machine's ROM has it, and when the CPU reaches that
/// address the routine runs instead of the 6502 code there, takes no cycles, and returns as an <c>rts</c> would.
/// </summary>
public interface IRomRoutine
{
    /// <summary>The name <c>run.routines</c>' <c>routine</c> gives it.</summary>
    string Name { get; }

    /// <summary>The settings it takes beyond <c>routine</c>, <c>name</c> and <c>note</c>: any of <c>set</c>, <c>write</c> and <c>message</c>.</summary>
    IReadOnlyList<string> Settings { get; }

    /// <summary>The settings it cannot do without, among <see cref="Settings"/>.</summary>
    IReadOnlyList<string> Required { get; }

    /// <summary>True when it prints to the text console, so its package's <c>run</c> must describe one (<c>console</c>).</summary>
    bool Prints { get; }

    /// <summary>The routine with the settings one address gives it, for one run.</summary>
    /// <param name="settings">What <c>platform.json</c> gives at its address.</param>
    /// <returns>What runs each time the CPU reaches the address.</returns>
    RoutineCall Bind(RoutineSettings settings);
}

/// <summary>A call of a ROM routine.</summary>
/// <param name="run">The machine as the routine sees it.</param>
/// <returns>Why the run stops, or null to return to the program.</returns>
public delegate string? RoutineCall(IRun run);

/// <summary>What <c>platform.json</c> gives a routine at one address.</summary>
/// <param name="Set">Registers (A, X, Y: 0-255) and flags (N, V, D, I, Z, C: 0 or 1) set as it returns, by name.</param>
/// <param name="Write">Memory written when it is called.</param>
/// <param name="Message">Why the run stops (<c>stop</c>), or null.</param>
public sealed record RoutineSettings(IReadOnlyList<KeyValuePair<string, int>> Set, IReadOnlyList<Segment> Write, string? Message);

/// <summary>A run's machine as a routine sees it, while the routine runs.</summary>
public interface IRun
{
    /// <summary>The CPU's registers and flags.</summary>
    IRegisters Registers { get; }

    /// <summary>The CPU's memory, 64 KB.</summary>
    IMemory Memory { get; }

    /// <summary>The text console the package's <c>run.console</c> describes, which also writes to the run's output.</summary>
    ITextConsole Console { get; }

    /// <summary>The build's overlay files, which the machine's file routines read as its disk.</summary>
    IReadOnlyList<RunFile> Files { get; }

    /// <summary>The object of type <typeparamref name="T"/> that the run's routines share (open files, a file name set by one call and read by the next), made by <paramref name="make"/> the first time.</summary>
    /// <param name="make">Makes the object.</param>
    /// <returns>The run's one object of that type.</returns>
    T Shared<T>(Func<T> make) where T : class;
}

/// <summary>The 6502's registers and flags.</summary>
public interface IRegisters
{
    /// <summary>The accumulator.</summary>
    byte A { get; set; }
    /// <summary>The X register.</summary>
    byte X { get; set; }
    /// <summary>The Y register.</summary>
    byte Y { get; set; }
    /// <summary>The stack pointer: the stack's next free byte is at $0100 plus it.</summary>
    byte SP { get; set; }
    /// <summary>The negative flag.</summary>
    bool N { get; set; }
    /// <summary>The overflow flag.</summary>
    bool V { get; set; }
    /// <summary>The decimal flag.</summary>
    bool D { get; set; }
    /// <summary>The interrupt disable flag.</summary>
    bool I { get; set; }
    /// <summary>The zero flag.</summary>
    bool Z { get; set; }
    /// <summary>The carry flag.</summary>
    bool C { get; set; }
}

/// <summary>The CPU's memory.</summary>
public interface IMemory
{
    /// <summary>The byte at an address; an address past $FFFF wraps to the start.</summary>
    /// <param name="address">The address.</param>
    byte this[int address] { get; set; }
}

/// <summary>The text console: the screen and cursor that the package's <c>run.console</c> describes.</summary>
public interface ITextConsole
{
    /// <summary>Prints a character code as the machine's ROM prints it: on the screen, with its control codes, and to the run's output.</summary>
    /// <param name="code">The character code, in the machine's encoding.</param>
    void Print(byte code);

    /// <summary>Clears the console's window and puts the cursor at its top left.</summary>
    void Clear();

    /// <summary>The cursor's row and column on the screen.</summary>
    (int Row, int Column) Cursor { get; }

    /// <summary>Puts the cursor at a row and column on the screen.</summary>
    /// <param name="row">The row, from 0.</param>
    /// <param name="column">The column, from 0.</param>
    void MoveCursor(int row, int column);

    /// <summary>The screen's columns.</summary>
    int Columns { get; }

    /// <summary>The screen's rows.</summary>
    int Rows { get; }
}

/// <summary>One of the build's overlay files.</summary>
/// <param name="Module">The module's name, which is the file's name without its extension (<c>level1</c>).</param>
/// <param name="Extension">The extension of the platform's plain files (<c>.xex</c>, <c>.bin</c>), as a file name on its disk ends.</param>
/// <param name="LoadAddress">Where its bytes belong.</param>
/// <param name="Image">Its bytes, from the load address on.</param>
/// <param name="File">The file as written, its header included.</param>
public sealed record RunFile(string Module, string Extension, int LoadAddress, byte[] Image, byte[] File);
