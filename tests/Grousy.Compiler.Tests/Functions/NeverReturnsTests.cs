using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>Routines that never return, <c>-> never</c> (spec 6.6, V2 fixes 1): a call is a <c>jmp</c>, and nothing after it runs.</summary>
public class NeverReturnsTests
{
    /// <summary>
    /// <c>quit</c> ends main for it: its <c>rts</c> takes main's return address, so these runs halt, on every target,
    /// and a <c>jsr</c> in place of the <c>jmp</c> would come back and change <c>after</c>.
    /// </summary>
    private const string Quit = """
        var code: u8
        var after: u8
        asm fn quit(n: u8 using A) -> never {
            sta code
            rts
        }

        """;

    [Fact]
    public void A_call_from_main_is_a_jmp_with_no_rts()
    {
        var r = Run.Program(Quit + "fn main() {\n    code = 1\n    quit(7)\n}\n");
        Assert.Equal(7, r.U8("code"));
        Assert.EndsWith("lda #$07" + Listing.LastCall(r, "main", "quit"), Listing.Code(r));
        Assert.DoesNotContain("rts", Listing.Instructions(r));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(255)]
    public void A_call_in_an_if(int n)
    {
        var r = Run.Program(Quit + $$"""
            var last: u8 = {{n}}
            fn main() {
                if last == 3 { quit(9) }
                after = 1
            }
            """);
        Assert.Equal((n == 3 ? 9 : 0, n == 3 ? 0 : 1), (r.U8("code"), r.U8("after")));
        Assert.Contains("jmp quit", Listing.Instructions(r));
        Assert.DoesNotContain("jsr quit", Listing.Instructions(r));
    }

    [Theory]
    [InlineData("X")]
    [InlineData("Y")]
    public void A_call_in_a_loop_that_holds_its_counter_in_a_register(string register)
    {
        // The argument's register is the loop's own: nothing needs it any more.
        var r = Run.Program($$"""
            var code: u8
            var after: u8
            var a: [u8; 8] = [1, 2, 3, 4, 5, 6, 7, 8]
            asm fn quit(n: u8 using {{register}}, m: u8 using A) -> never {
                st{{register.ToLowerInvariant()}} code
                clc
                adc code
                sta code
                rts
            }
            fn main() {
                for i in 0..8 using {{register}} {
                    if a[i] == 6 { quit(100, i) }
                }
                after = 1
            }
            """);
        Assert.Equal((105, 0), (r.U8("code"), r.U8("after")));
        Assert.Contains("jmp quit", Listing.Instructions(r));
    }

    [Fact]
    public void A_function_that_keeps_a_register_may_call_it()
    {
        var r = Run.Program("""
            var code: u8
            asm fn quit(n: u8 using X) -> never {
                stx code
                pla
                pla
                rts
            }
            fn check(n: u8 using A) keeps X, Y {
                if n == 5 { quit(n) }
            }
            fn main() {
                for i in 0..10 using X { check(i) }
            }
            """);
        Assert.Equal(5, r.U8("code"));
    }

    [Fact]
    public void No_return_is_needed_after_it()
    {
        var r = Run.Program("""
            var code: u8
            var got: u8
            asm fn quit() -> never {
                pla
                pla
                rts
            }
            fn half(n: u8) -> u8 {
                if n & 1 == 0 { return n >> 1 }
                code = n
                quit()
            }
            fn main() {
                got = half(8)
                got = half(7)
            }
            """);
        Assert.Equal((4, 7), (r.U8("got"), r.U8("code")));
        Assert.EndsWith("sta code" + Listing.LastCall(r, "half", "quit"), Listing.Code(r, "half"));
    }

    [Fact]
    public void The_optimizer_keeps_what_a_call_reads_and_the_globals()
    {
        // code is read by whatever runs after the jmp, so its last store stays.
        var r = Run.Program("""
            var code: u8 = 3
            asm fn quit(a: u8 using A, x: u8 using X, y: u8 using Y) -> never {
                clc
                adc code
                sta code
                txa
                adc code
                sta code
                tya
                adc code
                sta code
                rts
            }
            fn main() {
                code = 40
                quit(code + 1, code + 2, 3)
            }
            """);
        Assert.Equal(40 + 41 + 42 + 3, r.U8("code"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_routine_at_a_fixed_address_with_fixed_inputs()
    {
        var r = Run.Program("""
            var after: u8
            fn leave(v: u8 using A, true using carry) -> never @ $C100
            fn main() {
                leave(5)
            }
            """, traps: new Dictionary<int, Action<Run>> { [0xC100] = run => { run.Ram.Bytes[0xC200] = (byte)(run.Cpu.A + (run.Cpu.C ? 1 : 0)); } });
        Assert.Equal(6, r.Ram.Bytes[0xC200]);
        Assert.Equal("lda #$05|sec|jmp $C100", Listing.Code(r));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void In_an_interrupt_handler_it_ends_the_handler()
    {
        // The handler of a KERNAL-style interrupt: no exit code of its own, no cld for the jmp.
        var result = Run.Compile("""
            import c64
            fn irq_end() -> never @ $EA81
            var ticks: u8
            interrupt fn tick() {
                ticks += 1
                irq_end()
            }
            fn main() { c64.set_irq(addr(tick)) }
            """);
        Assert.Equal("inc ticks|jmp $EA81", Listing.Code(result, "tick"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void In_one_branch_of_an_interrupt_handler_the_other_still_ends_it()
    {
        var result = Run.Compile("""
            import c64
            fn irq_end() -> never @ $EA81
            var ticks: u8
            interrupt fn tick() {
                ticks += 1
                if ticks == 10 { irq_end() }
                ticks += 1
            }
            fn main() { c64.set_irq(addr(tick)) }
            """);
        var code = Listing.Instructions(result, "tick");
        Assert.Equal("rti", code[^1]);
        Assert.Equal("pha", code[0]);
        Assert.Contains("jmp $EA81", code);
    }

    [Fact]
    public void An_asm_fn_still_gets_its_rts_under_the_rule_of_section_9()
    {
        var r = Run.Program("var n: u8\nasm fn quit() -> never {\n    inc n\n}\nfn main() {\n    n = 1\n    quit()\n}\n");
        Assert.Equal(2, r.U8("n"));
        Assert.Equal("inc n|rts", Listing.Code(r, "quit"));
    }

    [Fact]
    public void Never_is_an_ordinary_name_elsewhere()
    {
        var r = Run.Program("""
            var never: u8 = 4
            struct point { never: u8 }
            var p: point
            fn twice(v: u8) -> u8 {
                var w = v << 1
                return w
            }
            fn main() {
                p.never = twice(never)
                never = p.never + 1
            }
            """);
        Assert.Equal(9, r.U8("never"));
    }

    [Fact]
    public void The_profile_counts_the_call()
    {
        var result = Run.Compile(Quit + "fn main() {\n    quit(7)\n}\n");
        var run = Runner.Run(result);
        Assert.Equal(1, run.Functions.Single(f => f.Name == "quit").Calls);
        Assert.Equal(1, run.Functions.Single(f => f.Name == "main").Calls);
        Assert.True(run.Functions.Single(f => f.Name == "main").Cycles > run.Functions.Single(f => f.Name == "quit").Cycles);
    }

    // ---------- Warnings and errors ----------

    [Theory]
    [InlineData("quit(1)\n    after = 1", 9, "'quit', called on line 8, never returns")]
    [InlineData("if after == 1 { quit(1) } else { quit(2) }\n    after = 1", 9, "no branch of the 'if' on line 8 finishes")]
    public void A_statement_after_it_is_unreachable(string body, int line, string why)
    {
        var result = Run.Compile(Quit + $"fn main() {{\n    {body}\n}}\n");
        var w = Assert.Single(result.Warnings);
        Assert.Equal(($"This statement is never reached, since {why}. Remove it", line), (w.Description, w.Pos.Line));
    }

    [Theory]
    [InlineData("fn f() -> never @ $C000\nfn main() {\n    var x: u8 = f()\n    f2(x)\n}\nfn f2(a: u8) { }", 3, 17, "This function call does not return a value. Call it as a statement on its own")]
    [InlineData("fn f() -> never { }\nfn main() { f() }", 1, 11, "'-> never' is for a routine at a fixed address or an asm fn, and 'f' is neither. Remove '-> never'")]
    [InlineData("inline fn f() -> never { }\nfn main() { f() }", 1, 18, "'-> never' is for a routine at a fixed address or an asm fn, and 'f' is neither. Remove '-> never'")]
    [InlineData("interrupt fn f() -> never { }\nfn main() { }", 1, 21, "'-> never' is for a routine at a fixed address or an asm fn, and 'f' is neither. Remove '-> never'")]
    [InlineData("const fn f() -> never { }\nfn main() { }", 1, 17, "'-> never' is for a routine at a fixed address or an asm fn, and 'f' is neither. Remove '-> never'")]
    [InlineData("inline asm fn f() -> never { nop }\nfn main() { f() }", 1, 22, "'f' is copied into its callers, so there is nothing to jump to: an inline asm fn cannot be '-> never'. Remove 'inline' or '-> never'")]
    [InlineData("fn f() -> never @ $C000 keeps X\nfn main() { f() }", 1, 31, "'f' never returns, so no caller uses a register it keeps. Remove 'keeps'")]
    [InlineData("asm fn f() -> never keeps X { nop }\nfn main() { f() }", 1, 27, "'f' never returns, so no caller uses a register it keeps. Remove 'keeps'")]
    [InlineData("fn f() -> never using A @ $C000\nfn main() { f() }", 1, 17, "A function that never returns has no value to pass in a register. Remove 'using' and the register")]
    public void Errors(string source, int line, int column, string message) => Expect.Error(source, line, column, message);
}
