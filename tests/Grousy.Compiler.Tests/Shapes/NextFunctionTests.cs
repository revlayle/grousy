using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>
/// No <c>jmp</c> to the instruction that follows (spec 11, V2 fixes 2): a function placed right after its caller's last call is
/// entered with no instruction; and what is in A goes to a routine that never returns without a detour through memory.
/// </summary>
public class NextFunctionTests
{
    private const string Program = """
        var x: u8 = 1
        var y: u8
        fn main() {
            first()
            again()
        }
        fn first() {
            x += 3
            second()
        }
        fn second() { y = x + 1 }
        fn again() {
            y ^= 1
            first()
        }
        """;

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_last_call_goes_on_into_the_function_placed_next()
    {
        var r = Run.Program(Program);
        Assert.Equal((7, 8), (r.U8("x"), r.U8("y")));
        var sections = r.Result.Sections.ToDictionary(s => s.Name);
        int left = 0;
        foreach (var (caller, callee, others) in new[] { ("main", "again", "jsr first"), ("first", "second", "sta x"), ("again", "first", "") })
        {
            bool next = sections[caller].Address + sections[caller].Size == sections[callee].Address;
            var last = Listing.Instructions(r, caller)[^1];
            Assert.Equal(next, last != $"jmp {callee}");
            if (!next) continue;
            left++;
            Assert.StartsWith(others, last);
            Assert.Contains(Listing.Lines(r, caller).Concat(r.Result.Listing.Split('\n')), l => l.Contains($"; goes on into {callee}, which follows"));
        }
        Assert.True(left > 0, r.Result.Listing);
    }

    [Fact]
    public void The_profile_counts_a_function_that_is_gone_on_into()
    {
        var r = Runner.Run(Run.Compile(Program));
        Assert.True(r.Returned, r.Stop);
        var calls = r.Functions.ToDictionary(f => f.Name, f => f.Calls);
        Assert.Equal((1, 2, 2, 1), (calls["main"], calls["first"], calls["second"], calls["again"]));
        // main's cycles include all it calls.
        Assert.Equal(r.MainCycles, r.Functions.Single(f => f.Name == "main").Cycles);
    }

    [Fact]
    public void A_function_that_only_calls_another_keeps_its_own_address()
    {
        var r = Run.Program("""
            var y: u8
            fn main() {
                if addr(outer) == addr(inner) { y = 100 }
                outer()
            }
            fn outer() { inner() }
            fn inner() { y += 1 }
            """);
        Assert.Equal(1, r.U8("y"));
        Assert.NotEqual(r.Address("outer"), r.Address("inner"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_jump_table_keeps_its_entries()
    {
        // A binary's table has a jmp for each entry, at the place the host knows, also the last one before its function.
        var r = Run.Compile("export one, two\nvar x: u8\nfn one() { x = 1 }\nfn two() { x = 2 }\n");
        Assert.All(r.Entries, e => Assert.Equal(0x4C, r.Image[e.Address - r.LoadAddress]));
    }

    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_result_in_a_goes_to_a_routine_that_never_returns()
    {
        var r = Run.Compile("""
            var x: u8
            fn f() -> u8 { return x + 1 }
            fn leave(code: u8 using A) -> never @ $C000
            fn go() { leave(f()) }
            fn main() { go() }
            """);
        Assert.Equal("jsr f|jmp $C000", Listing.Code(r, "go"));
    }
}
