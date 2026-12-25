namespace Grousy.Compiler.Tests;

/// <summary>
/// Several routines declared at one fixed address (spec 6.6), as <c>io.kernal_load</c> and <c>io.kernal_load_own</c> are: a
/// <c>jsr</c> to it keeps only the registers that all of them promise to keep.
/// </summary>
public class SharedAddressTests
{
    private const string Routines = """
        fn both(a: u8 using A) @ $C000 keeps X, Y
        fn one(a: u8 using A, b: u8 using X) @ $C000 keeps Y

        """;

    /// <summary>An exported function's <c>keeps</c>, whichever of the two is called and declared first.</summary>
    [Theory]
    [InlineData("both(1)", false)]
    [InlineData("both(1)", true)]
    [InlineData("one(1, 2)", false)]
    [InlineData("one(1, 2)", true)]
    public void An_export_keeps_what_all_the_routines_keep(string call, bool turned)
    {
        string routines = turned ? string.Join("\n", Routines.Trim().Split('\n').Reverse()) + "\n" : Routines;
        var r = Run.Compile(routines + $$"""
            fn f() { {{call}} }
            fn g() { both(3); one(4, 5) }
            fn main() { f(); g() }
            export f @ $0900
            """, platform: Targets.C64);
        Assert.Matches(@"fn f\(\) @ \$0900 keeps Y\r?\n", r.ApiModule!);
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_program_with_exports_loads_with_both_libraries()
    {
        var r = Run.Compile("""
            import c64
            import io
            data NAME = "OV"
            var a: bool
            fn f() { a = false }
            fn main() {
                a = c64.load(addr(NAME), 2, 8)
                a = io.load(addr(NAME), 2, 8, $C000)
            }
            export f @ $0900
            """, platform: Targets.C64);
        Assert.Contains("fn f() @ $0900 keeps X, Y", r.ApiModule);
    }

    /// <summary>A function keeps a register only when every routine at the address it calls does; the order they are declared in does not matter.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_function_cannot_keep_what_one_of_the_routines_changes(bool turned)
    {
        string routines = turned ? string.Join("\n", Routines.Trim().Split('\n').Reverse()) + "\n" : Routines;
        string Source(string register) => routines + $$"""
            fn f() keeps {{register}} { both(1) }
            fn main() { f(); one(1, 2) }
            """;
        Expect.Error(Source("X"), 3, 18, "'one' can change X, which 'f' keeps. Write 'keeps X' on 'one' if it leaves X alone, or remove 'keeps X' from 'f'");
        Run.Compile(Source("Y"));
    }

    /// <summary>A loop that holds its counter in X calls the routine that keeps X by its name, whichever is declared first.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_loop_calls_the_routine_that_keeps_its_register(bool turned)
    {
        string routines = turned ? string.Join("\n", Routines.Trim().Split('\n').Reverse()) + "\n" : Routines;
        int calls = 0;
        Run.Program(routines + """
            fn main() {
                one(1, 2)
                for i in 0..5 using X { both(i) }
            }
            """, traps: new Dictionary<int, Action<Run>> { [0xC000] = _ => calls++ }, platform: Targets.C64);
        Assert.Equal(6, calls);
    }
}
