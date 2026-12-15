using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Checks a compile error whole (review code-quality-tests, finding 4): its line, its column and its
/// full message, fix sentence included, as <c>grousy --json</c> reports them.
/// </summary>
public static class Expect
{
    /// <summary>
    /// Compiles <paramref name="source"/> for the default target, as the harness does (<see cref="TestTarget.Build"/>),
    /// and checks the error it gives, at its place in <paramref name="source"/>, or in the build's description when it is there.
    /// </summary>
    public static CompileError Error(string source, int line, int column, string message, string? build = null)
    {
        var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile(source, new() { Platform = TestTarget.Default, Build = TestTarget.Build(source, TestTarget.Default, build) }));
        Message(e, line, column, message);
        return e;
    }

    /// <summary>Runs <paramref name="compile"/>, which must throw a <see cref="CompileError"/>, and checks it.</summary>
    public static CompileError Error(Func<object?> compile, int line, int column, string message)
    {
        var e = Assert.Throws<CompileError>(compile);
        Message(e, line, column, message);
        return e;
    }

    /// <summary>Checks that <paramref name="e"/> is at <paramref name="line"/> and <paramref name="column"/> with <paramref name="message"/>.</summary>
    public static void Message(CompileError e, int line, int column, string message)
    {
        Assert.Equal(message, e.Description);
        Assert.Equal((line, column), (e.Pos.Line, e.Pos.Column));
    }
}
