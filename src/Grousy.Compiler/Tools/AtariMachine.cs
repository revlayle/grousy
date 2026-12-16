namespace Grousy.Compiler.Tools;

/// <summary>
/// The Atari with 48 KB, as the OS leaves it for a program: everything <c>grousy run</c> knows of it is in its package's
/// run section (memory at start, the screen at SAVMSC, the screen editor's console and the ROM routines).
/// </summary>
internal sealed class AtariMachine : Machine;
