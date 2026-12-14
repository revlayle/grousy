namespace Grousy.Compiler.Syntax;

internal sealed partial class Parser
{
    /// <summary>
    /// A range of a build's memory map, <c>"first..=last"</c> (spec 8.4), whose ends are constant expressions. The
    /// text is read as if it stood at <paramref name="at"/>, the character after the string's opening quote in the
    /// project file, so that the expressions' positions, and the errors about them, are the project file's.
    /// </summary>
    /// <param name="modules">
    /// The modules the main file imports, so that <c>player_api.CODE_FIRST</c> is a module's constant, as in the main
    /// file (12.3); empty before the main file is read, which checks the syntax alone.
    /// </param>
    /// <exception cref="CompileError">The text is not a range.</exception>
    public static (Expr First, Expr Last) ParseRange(string text, SourcePos at, IEnumerable<string> modules)
    {
        string padded = new string('\n', at.Line - 1) + new string(' ', at.Column - 1) + text;
        var parser = new Parser(Lexer.Tokenize(padded, at.File), padded, null, []);
        parser._modules.UnionWith(modules);
        return parser.ParseRangeHere(at);
    }

    private (Expr First, Expr Last) ParseRangeHere(SourcePos at)
    {
        SkipTerminators();
        if (At(TokenKind.Eof))
            throw new CompileError(at, "The range is empty.", "Write first..=last, as in \"$C000..=$CFFF\"", "E0774");
        var first = ParseExpr();
        if (At(TokenKind.DotDot))
            throw new CompileError(Current, "A memory range includes its last address, so it is written with '..='.", "Write first..=last", "E0775");
        Expect(TokenKind.DotDotEq, "'..=' and the last address of the range");
        var last = ParseExpr();
        SkipTerminators();
        if (!At(TokenKind.Eof))
            throw new CompileError(Current, $"The range goes on after its last address, at {Describe(Current)}.", "Remove what follows the last address", "E0776");
        return (first, last);
    }
}
