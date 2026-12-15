namespace Grousy.Compiler.Tests;

/// <summary>
/// The <c>memory</c> block, its <c>cartridge</c> line and <c>default target</c> left the language for the project file
/// (decision 2026-12-14, "Project files"; spec 12.4): a source that still has one gets an error that says to move it,
/// with the build's JSON for it in the fix where its lines read simply. <c>memory</c>, <c>cartridge</c> and
/// <c>target</c> stay usable as names.
/// </summary>
[Trait("EveryOs", "true")]
public sealed class MovedToProjectTests : TempFolderTest
{
    private const string Body = "var out: u8\nfn main() { out = 1 }\n";

    private const string Moved = "The memory map is given in the project file now, not in a memory block. ";

    [Fact]
    public void A_memory_block_is_an_error_whose_fix_gives_the_builds_json()
    {
        const string source = """
            memory {
                $0801..=$9FFF program
                $FB..=$FE zeropage
                $2000..=$2FFF reserved
                $C000..=$C0FF region buf
                $C100..=$C1FF region big
                $D000..=$D3FF volatile
                $A000..=$BFFF overlay extra
            }

            """;
        Expect.Error(source + Body, 1, 1, Moved + "Move it to the build in grousy.json: \"memory\": { "
            + "\"program\": [ \"$0801..=$9FFF\" ], \"zeropage\": [ \"$FB..=$FE\" ], \"reserved\": [ \"$2000..=$2FFF\" ], "
            + "\"regions\": { \"buf\": \"$C000..=$C0FF\", \"big\": \"$C100..=$C1FF\" }, \"volatile\": [ \"$D000..=$D3FF\" ], "
            + "\"overlays\": { \"extra\": \"$A000..=$BFFF\" } }");
    }

    [Fact]
    public void The_cartridge_line_and_constant_expressions_move_as_written()
    {
        const string source = "const TOP = $BFFF\nmemory {\n    cartridge uxrom vertical\n    $8000..=TOP bank levels\n    $0000..=$1FFF chr art\n}\n";
        Expect.Error(source + Body, 2, 1, Moved + "Move it to the build in grousy.json: "
            + "\"memory\": { \"banks\": { \"levels\": \"$8000..=TOP\" }, \"chr\": { \"art\": \"$0000..=$1FFF\" } }, "
            + "\"cartridge\": { \"board\": \"uxrom\", \"options\": [ \"vertical\" ] }");
    }

    [Fact]
    public void A_block_with_only_a_cartridge_line_gives_the_cartridge() =>
        Expect.Error("memory { cartridge nrom vertical }\n" + Body, 1, 1, Moved
            + "Move it to the build in grousy.json: \"cartridge\": { \"board\": \"nrom\", \"options\": [ \"vertical\" ] }");

    [Theory]
    [InlineData("memory { $2000..$2FFF reserved }\n")]
    [InlineData("memory { $2000..=$2FFF weird }\n")]
    [InlineData("memory { $2000..=$2FFF region }\n")]
    [InlineData("memory {\n}\n")]
    public void A_block_whose_lines_do_not_read_simply_gets_a_fix_without_json(string block) =>
        Expect.Error(block + Body, 1, 1, Moved + "Move its ranges to the build's \"memory\" in grousy.json");

    [Fact]
    public void A_block_that_is_not_closed_is_reported_once()
    {
        var e = Expect.Error("fn main() { }\nmemory { $2000..=$2FFF reserved\n", 2, 1, Moved + "Move it to the build in grousy.json: \"memory\": { \"reserved\": [ \"$2000..=$2FFF\" ] }");
        Assert.Single(e.All);
    }

    [Fact]
    public void Two_blocks_are_two_errors()
    {
        var e = Assert.Throws<Syntax.CompileError>(() => GrousyCompiler.Compile("memory { $2000..=$2FFF reserved }\nmemory { $3000..=$3FFF reserved }\n" + Body, new() { Platform = TestTarget.Default }));
        Assert.Equal([1, 2], e.All.Select(x => x.Pos.Line));
        Assert.All(e.All, x => Assert.Equal("E0821", x.Parts.Code));
    }

    [Fact]
    public void The_blocks_area_names_are_not_reported_again_where_they_are_used()
    {
        const string source = "memory {\n    $C000..=$C0FF region bufs\n    $A000..=$BFFF overlay extra\n}\nvar a: u8 @ bufs\nvar b: u8 @ bufs + 1\n";
        var e = Assert.Throws<Syntax.CompileError>(() => GrousyCompiler.Compile(source + Body, new() { Platform = TestTarget.Default }));
        Assert.Equal(["E0821"], e.All.Select(x => x.Parts.Code));
    }

    [Fact]
    public void A_name_the_block_does_not_declare_is_still_reported()
    {
        var e = Assert.Throws<Syntax.CompileError>(() => GrousyCompiler.Compile("memory { $C000..=$C0FF region bufs }\nvar a: u8 @ buf\n" + Body, new() { Platform = TestTarget.Default }));
        Assert.Equal(["E0821", "E0305"], e.All.Select(x => x.Parts.Code));
    }

    [Fact]
    public void A_memory_block_in_a_module_is_the_same_error()
    {
        File.WriteAllText(Path.Combine(_dir.FullName, "m.grousy"), "memory { $2000..=$2FFF reserved }\n");
        string main = Path.Combine(_dir.FullName, "main.grousy");
        var e = Expect.Error(() => GrousyCompiler.Compile("import m\n" + Body, new() { Platform = TestTarget.Default, SourcePath = main, Build = TestTarget.Build(Body, TestTarget.Default, null, main) }),
            1, 1, Moved + "Move it to the build in grousy.json: \"memory\": { \"reserved\": [ \"$2000..=$2FFF\" ] }");
        Assert.EndsWith("m.grousy", e.Pos.File);
    }

    [Fact]
    public void Default_target_is_an_error_whose_fix_gives_a_build() =>
        Expect.Error("default target atari\n" + Body, 1, 1, "The target is given in the project file now, not with 'default target'. "
            + "Move it to a build in grousy.json: \"builds\": { \"atari\": { \"target\": \"atari\", \"main\": \"main.grousy\" } }");

    [Fact]
    public void Default_target_names_the_main_files_name_and_goes_anywhere()
    {
        string main = Path.Combine(_dir.FullName, "game.grousy");
        Expect.Error(() => GrousyCompiler.Compile(Body + "default target nes\n", new() { Platform = TestTarget.Default, SourcePath = main, Build = TestTarget.Build(Body, TestTarget.Default, null, main) }),
            3, 1, "The target is given in the project file now, not with 'default target'. "
            + "Move it to a build in grousy.json: \"builds\": { \"nes\": { \"target\": \"nes\", \"main\": \"game.grousy\" } }");
    }

    [Fact]
    public void Default_target_without_a_name_gets_a_fix_without_json() =>
        Expect.Error("default target\n" + Body, 1, 1, "The target is given in the project file now, not with 'default target'. Move the target to a build in grousy.json");

    [Fact]
    public void The_words_are_still_names()
    {
        var r = Run.Program("var target: u8\nvar memory: u8\nvar cartridge: u8\nfn main() {\n var default: u8 = 2\n target = default + 1\n memory = target\n cartridge = memory\n}");
        Assert.Equal(3, r.U8("cartridge"));
    }

    // ---------- The command line ----------

    [Fact]
    public void Grousy_reports_a_default_target_line_without_a_target_given()
    {
        string path = Path.Combine(_dir.FullName, "game.grousy");
        File.WriteAllText(path, "default target atari\n" + Body);
        var (code, _, error) = Command.Grousy(path);
        Assert.Equal(1, code);
        Assert.Contains($"{path}:1:1: error: The target is given in the project file now, not with 'default target'.", error);
    }

    [Fact]
    public void Grousy_with_no_target_and_no_line_is_an_error_as_before()
    {
        string path = Path.Combine(_dir.FullName, "game.grousy");
        File.WriteAllText(path, Body);
        var (code, _, error) = Command.Grousy(path);
        Assert.Equal(1, code);
        Assert.Equal($"No target given. Write {Platform.Choices}. Run 'grousy --help' for the options.", error.Trim());
    }
}
