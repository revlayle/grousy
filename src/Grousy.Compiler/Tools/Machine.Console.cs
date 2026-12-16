using System.Text;
using Grousy.Cpu;

namespace Grousy.Compiler.Tools;

internal abstract partial class Machine
{
    /// <summary>The run section's console, which the ROM's printing writes to.</summary>
    /// <exception cref="RunError">The platform's package describes no console.</exception>
    private RunConsole Console => _run.Console
        ?? throw new RunError(new Syntax.Message("The platform's package gives no 'run.console' to print to.", "Add \"console\" to the run section of its platform.json", "E0875"));

    /// <summary>
    /// Prints <paramref name="code"/> on the text console (<c>run.console</c>) and, for a character or a new line, to
    /// <paramref name="output"/>: masked, then a control or a character stored at the cursor, which moves on; other codes
    /// do nothing. The cursor's bytes are read before and written after.
    /// </summary>
    public void Print(byte code, Ram ram, StringBuilder output)
    {
        var console = Console;
        var screen = ConsoleScreen(ram, console);
        if (console.Mask is { } mask && code >= mask.From) code &= ram.Bytes[mask.Address];
        if (console.Controls.TryGetValue(code, out var control)) Control(control, screen, ram, console, output);
        else if (console.Codes[code] is >= 0 and var stored)
        {
            output.Append(ScreenChar((byte)stored));
            if (console.Color is { } color)
                ram.Bytes[(color.To + screen.Row * screen.Columns + screen.Column) & 0xFFFF] = ram.Bytes[color.From];
            ram.Bytes[(RowStart(ram, console, screen) + screen.Column) & 0xFFFF] = (byte)stored;
            screen.Advance();
        }
        MoveCursor(ram, screen.Row, screen.Column);
    }

    /// <summary>Blanks the console's window and puts the cursor at its top left (the Apple II's HOME).</summary>
    public void ClearConsole(Ram ram)
    {
        var screen = ConsoleScreen(ram, Console);
        screen.Clear();
        MoveCursor(ram, screen.Top, screen.Left);
    }

    /// <summary>Writes the cursor's bytes: its row and column, the column's high byte 0, the row's address in <c>line</c>.</summary>
    protected void MoveCursor(Ram ram, int row, int column)
    {
        var console = Console;
        ram.Bytes[console.Row] = (byte)row;
        ram.Bytes[console.Column] = (byte)column;
        if (console.ColumnHigh is { } high) ram.Bytes[high] = 0;
        if (console.Line is { } line)
        {
            int address = RowAddress(ram, row);
            (ram.Bytes[line], ram.Bytes[(line + 1) & 0xFFFF]) = ((byte)address, (byte)(address >> 8));
        }
    }

    /// <summary>The screen with the console's window as its bytes give it now, and the cursor in it.</summary>
    private TextScreen ConsoleScreen(Ram ram, RunConsole console)
    {
        var (_, columns, rows) = Screen(ram);
        int left = console.Left is { } l ? ram.Bytes[l] : 0;
        int right = console.Right is { } r ? Math.Min((int)ram.Bytes[r], columns - 1)
            : console.Width is { } w ? Math.Min((int)ram.Bytes[w], columns) - 1 : columns - 1;
        int bottom = console.Bottom is { } b ? Math.Min((int)ram.Bytes[b], rows) : rows;
        return new TextScreen(ram, row => RowAddress(ram, row), columns, rows, console.Blank)
        {
            Left = left,
            Right = right,
            Top = console.Top is { } t ? ram.Bytes[t] : 0,
            Bottom = bottom,
            Row = Math.Min((int)ram.Bytes[console.Row], bottom - 1),
            Column = Math.Min((int)ram.Bytes[console.Column], Math.Max(right, left)),
        };
    }

    /// <summary>Where the cursor's row starts: through <c>line</c> when the console has it, as the Apple II's COUT1 stores.</summary>
    private int RowStart(Ram ram, RunConsole console, TextScreen screen) =>
        console.Line is { } line ? ram.Bytes[line] | ram.Bytes[(line + 1) & 0xFFFF] << 8 : screen.RowAddress(screen.Row);

    private void Control(ConsoleControl control, TextScreen screen, Ram ram, RunConsole console, StringBuilder output)
    {
        switch (control)
        {
            case ConsoleControl.NewLine: output.Append('\n'); screen.NewLine(); break;
            case ConsoleControl.LineFeed: screen.LineFeed(); break;
            case ConsoleControl.Clear: screen.Clear(); (screen.Row, screen.Column) = (screen.Top, screen.Left); break;
            case ConsoleControl.Home: (screen.Row, screen.Column) = (screen.Top, screen.Left); break;
            case ConsoleControl.Up:
                if (screen.Row > screen.Top) screen.Row--;
                else if (console.RowsWrap) screen.Row = screen.Bottom - 1;
                break;
            case ConsoleControl.Down:
                if (screen.Row < screen.Bottom - 1) screen.Row++;
                else if (console.RowsWrap) screen.Row = screen.Top;
                break;
            case ConsoleControl.Left: if (screen.Column > screen.Left) screen.Column--; break;
            case ConsoleControl.Right: if (screen.Column < screen.Right) screen.Column++; break;
            case ConsoleControl.Erase:
                if (screen.Column > screen.Left) screen.Column--;
                ram.Bytes[(RowStart(ram, console, screen) + screen.Column) & 0xFFFF] = console.Blank;
                break;
            case ConsoleControl.Back:
                if (screen.Column > screen.Left) screen.Column--;
                else
                {
                    screen.Column = screen.Right;
                    if (screen.Row > screen.Top) screen.Row--;
                }
                break;
        }
    }
}
