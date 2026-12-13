using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tools;

/// <summary>
/// A program <c>grousy run</c> cannot run: a binary without main, or a cartridge whose mapper the run model
/// does not have. The command line reports its message as the user's problem; any other exception from a
/// run is an internal error.
/// </summary>
internal sealed class RunError(Message message) : Exception(message.Text)
{
    /// <summary>The message in its parts.</summary>
    public Message Parts { get; } = message;
}

/// <summary>A bad value of an option (<c>--set</c>, <c>--dump</c>): the command line reports it as the user's problem.</summary>
internal sealed class OptionError(Message message) : FormatException(message.Text)
{
    /// <summary>The message in its parts.</summary>
    public Message Parts { get; } = message;
}
