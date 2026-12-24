using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Two 16-bit variables at fixed addresses one byte apart are an error (spec 4, decision 2026-12-24): 16-bit code
/// stores one byte of the result before it reads the other operand's second byte.
/// </summary>
[Trait("Platform", "c64")]
public sealed class HalfOverlapTests : TempFolderTest
{
    private static readonly string[] Types = ["u16", "i16", "ptr u8"];

    public static TheoryData<string, string> Pairs()
    {
        var data = new TheoryData<string, string>();
        foreach (var x in Types) foreach (var y in Types) data.Add(x, y);
        return data;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Two_16_bit_variables_one_byte_apart_are_an_error(string x, string y)
    {
        Expect.Error($"var x: {x} @ $C200\nvar y: {y} @ $C201\nfn main() {{ }}", 2, 1,
            "'y' at $C201 and 'x' at $C200 are 16-bit variables one byte apart, so they share only the byte at $C201. Move one of them");
        Expect.Error($"var y: {y} @ $C201\nvar x: {x} @ $C200\nfn main() {{ }}", 2, 1,
            "'x' at $C200 and 'y' at $C201 are 16-bit variables one byte apart, so they share only the byte at $C201. Move one of them");
    }

    [Theory]
    [InlineData("volatile var x: u16 @ $C200\nvar y: u16 @ $C201")]
    [InlineData("volatile var x: u16 @ $C200\nvolatile var y: u16 @ $C201")]
    [InlineData("var x: u16 @ $FA\nvar y: u16 @ $FB")]
    [InlineData("const AT = $C200\nvar x: u16 @ AT\nvar y: u16 @ AT + 1")]
    public void Volatile_or_not_and_wherever_they_are(string declarations)
    {
        var e = Assert.Throws<CompileError>(() => Run.Compile(declarations + "\nfn main() { }"));
        Assert.Equal("E0963", e.Parts.Code);
        Assert.Equal(declarations.Split('\n').Length, e.Pos.Line);
    }

    [Theory]
    [InlineData("var x: u16 @ $C200\nvar y: u16 @ $C200")]
    [InlineData("var x: u16 @ $C200\nvar y: i16 @ $C202")]
    [InlineData("var x: u16 @ $C200\nvar y: u8 @ $C200")]
    [InlineData("var x: u16 @ $C200\nvar y: u8 @ $C201")]
    [InlineData("var x: u8 @ $C200\nvar y: u16 @ $C200\nvar z: u8 @ $C201")]
    [InlineData("var x: [u8; 2] @ $C200\nvar y: u16 @ $C201")]
    [InlineData("struct P { a: u8, b: u8 }\nvar x: P @ $C200\nvar y: u16 @ $C201")]
    public void The_same_address_a_byte_and_two_apart_are_fine(string declarations) =>
        Run.Compile(declarations + "\nfn main() { }");

    /// <summary>One error for each variable that has another beside it, all in one run.</summary>
    [Fact]
    public void Each_pair_is_reported()
    {
        var errors = GrousyCompiler.Check("var a: u16 @ $C200\nvar b: u16 @ $C201\nvar c: u16 @ $C202\nvar d: u16 @ $C210\nvar e: u16 @ $C20F\nfn main() { }").Errors;
        Assert.Equal([(2, "E0963"), (3, "E0963"), (5, "E0963")], errors.Select(e => (e.Pos.Line, e.Parts.Code)));
    }

    private const string Overlays = """{ "memory": { "program": [ "$0801..=$5FFF" ], "overlays": { "one": "$6000..=$67FF", "two": "$6800..=$6FFF" } } }""";

    /// <summary>Compiles a main file that imports the modules a and b, which hold a 16-bit variable each, at $C200 and $C201.</summary>
    private CompileResult Modules(string imports, string? build = null)
    {
        File.WriteAllText(Path.Combine(_dir.FullName, "a.grousy"), "var x: u16 @ $C200\nfn run() { x = 1 }");
        File.WriteAllText(Path.Combine(_dir.FullName, "b.grousy"), "var y: u16 @ $C201\nfn run() { y = 1 }");
        return Run.Compile(imports + "\nfn main() { a.run(); b.run() }", sourcePath: Path.Combine(_dir.FullName, "main.grousy"), build: build);
    }

    [Theory]
    [InlineData("import a\nimport b", null)]
    [InlineData("import a @ one\nimport b @ two", Overlays)]
    [InlineData("import a @ one\nimport b", Overlays)]
    public void Two_modules_that_can_be_there_together_are_an_error(string imports, string? build)
    {
        var e = Assert.Throws<CompileError>(() => Modules(imports, build));
        Assert.Equal("'b.y' at $C201 and 'a.x' at $C200 are 16-bit variables one byte apart, so they share only the byte at $C201. Move one of them", e.Description);
        Assert.EndsWith("b.grousy", e.Pos.File);
    }

    [Fact]
    public void Two_overlays_of_one_area_are_never_loaded_together() => Modules("import a @ one\nimport b @ one", Overlays);
}
