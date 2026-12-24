using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>A call in last place is a <c>jmp</c> (spec 11, V2 fixes 1).</summary>
public class LastCallTests
{
    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_last_statement_and_a_returned_value()
    {
        var r = Run.Program("""
            var log: u8
            var a: u8
            var w: u16
            var hit: bool
            fn add(n: u8 using A) { log += n }
            fn twice(n: u8 using A) -> u8 { return n << 1 }
            fn wide(n: u8 using A) -> u16 { return (n as u16) << 8 | 7 }
            fn big(n: u8 using A) -> bool { return n > 100 }
            fn last() {
                add(1)
                add(2)
            }
            fn byte(n: u8 using A) -> u8 { return twice(n) }
            fn word(n: u8 using A) -> u16 { return wide(n) }
            fn flag(n: u8 using A) -> bool { return big(n) }
            fn widened(n: u8 using A) -> u16 { return twice(n) as u16 }
            fn main() {
                last()
                a = byte(9)
                w = word(3)
                hit = flag(101)
                w += widened(4)
            }
            """);
        Assert.Equal((3, 18, 0x0307 + 8, 1), (r.U8("log"), r.U8("a"), r.U16("w"), r.U8("hit")));
        Assert.Equal("lda #$01|jsr add|lda #$02" + Listing.LastCall(r, "last", "add"), Listing.Code(r, "last"));
        Assert.Equal("jmp twice", Listing.Code(r, "byte"));
        Assert.Equal("jmp wide", Listing.Code(r, "word"));
        Assert.Equal("jmp big", Listing.Code(r, "flag"));
        Assert.StartsWith("jsr twice", Listing.Code(r, "widened"));
    }

    [Fact]
    public void In_every_branch_and_after_a_return()
    {
        var r = Run.Program("""
            var log: [u8; 8]
            var n: u8
            fn note(v: u8) {
                log[n] = v
                n += 1
            }
            fn choose(v: u8) {
                if v == 0 { note(10) }
                else if v == 1 {
                    note(20)
                    return
                } else {
                    note(30)
                }
            }
            fn pick(v: u8) {
                match v {
                    0 => { note(40) }
                    1 => { note(50) }
                    _ => { }
                }
            }
            fn main() {
                for i in 0..3 { choose(i) }
                for i in 0..3 { pick(i) }
            }
            """);
        Assert.Equal([10, 20, 30, 40, 50, 0], r.Ram.Bytes.AsSpan(r.Address("log"), 6).ToArray());
        Assert.DoesNotContain("jsr note", Listing.Instructions(r, "choose"));
        Assert.DoesNotContain("jsr note", Listing.Instructions(r, "pick"));
    }

    [Fact]
    public void Not_when_something_follows_it()
    {
        var r = Run.Program("""
            var n: u8
            fn step() { n += 1 }
            fn a() { step()
                n <<= 1 }
            fn b() { for _ in 0..3 { step() } }
            fn main() {
                a()
                b()
            }
            """);
        Assert.Equal(5, r.U8("n"));
        Assert.Contains("jsr step", Listing.Instructions(r, "a"));
        Assert.Contains("jsr step", Listing.Instructions(r, "b"));
    }

    [Fact]
    public void Not_to_code_that_uses_its_return_address()
    {
        // skip() drops its own return address, so it returns past its caller.
        var r = Run.Program("""
            var n: u8
            asm fn skip() {
                pla
                pla
                rts
            }
            inline asm fn drop() {
                pla
                pla
            }
            fn skip2() { drop() }
            fn a() { skip() }
            fn b() { skip2() }
            fn c() {
                a()
                n += 1
            }
            fn d() {
                b()
                n += 1
            }
            fn main() {
                c()
                d()
            }
            """);
        Assert.Equal(2, r.U8("n"));
        Assert.Contains("jsr skip", Listing.Instructions(r, "a"));
        Assert.Contains("jsr skip2", Listing.Instructions(r, "b"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_handler_calls_with_jsr_and_a_part_may_jump()
    {
        var result = Run.Compile("""
            import c64
            var n: u8
            interrupt fn count() { n += 1 }
            interrupt fn part() { count() }
            interrupt fn stop() { c64.stable() }
            interrupt fn tick() {
                stop()
                part()
            }
            fn main() { c64.set_irq(addr(tick)) }
            """);
        Assert.Equal("jmp count", Listing.Code(result, "part"));
        Assert.Contains("jsr part", Listing.Instructions(result, "tick"));
        Assert.Equal("rti", Listing.Instructions(result, "tick")[^1]);
        Assert.Equal("jsr c64.stable|rts", Listing.Code(result, "stop"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void To_a_routine_at_a_fixed_address()
    {
        var r = Run.Program("import c64\nfn say() { c64.chrout('A') }\nfn main() {\n    say()\n    say()\n}\n", standIns: true);
        Assert.Equal("AA", r.Output.ToString());
        Assert.Equal("lda #$41|jmp $FFD2", Listing.Code(r, "say"));
    }

    [Fact]
    public void A_function_that_keeps_x_and_the_registers_of_an_export()
    {
        var r = Run.Program("""
            var sum: u8
            fn add(n: u8 using A) keeps X, Y { sum += n }
            fn both(n: u8 using A) keeps X {
                add(1)
                add(n)
            }
            fn main() {
                for i in 0..10 using X { both(i) }
            }
            """);
        Assert.Equal(45 + 10, r.U8("sum"));
    }

    [Fact]
    public void The_profile_counts_the_calls_and_their_cycles()
    {
        var result = Run.Compile("""
            var n: u8
            fn inner() { for _ in 0..50 { n += 3 } }
            fn outer() { inner() }
            fn main() {
                outer()
                outer()
            }
            """);
        Assert.Contains("jmp inner", Listing.Instructions(result, "outer"));
        var functions = Runner.Run(result).Functions.ToDictionary(f => f.Name);
        Assert.Equal((2, 2, 1), (functions["inner"].Calls, functions["outer"].Calls, functions["main"].Calls));
        Assert.True(functions["outer"].Cycles > functions["inner"].Cycles);
        Assert.True(functions["inner"].Cycles > 500);
    }
}
