using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// <c>saves</c> on an <c>interrupt fn</c> (spec 6.3, V2 fixes 4): it saves exactly the registers listed. It is the programmer's
/// promise, obeyed and not checked; only a listed register that nothing changes is warned (spec 13).
/// </summary>
public class SavesTests
{
    /// <summary>
    /// main holds $11, $22 and $33 in A, X and Y when one interrupt comes, then stores what it got back.
    /// </summary>
    private static string Program(string saves, string body, string rest = "") => $$"""
        var a: u8
        var x: u8
        var y: u8
        var seen: u8
        var decimal: u8
        {{rest}}
        interrupt fn handler() {{saves}} {
            {{body}}
        }
        fn main() {
            asm {
                sei
                lda #handler.lo
                sta $FFFE
                lda #handler.hi
                sta $FFFF
                lda #$11
                ldx #$22
                ldy #$33
                sed
                cli
            .wait:
                bit seen
                bpl .wait
                sei
                cld
                sta a
                stx x
                sty y
            }
        }
        """;

    /// <summary>Changes the three registers, then <c>seen</c>, which ends main's wait.</summary>
    private const string ChangesAll = """
        asm {
            lda #$AA
            ldx #$BB
            ldy #$CC
            dec seen
        }
        """;

    private static (int A, int X, int Y) Back(string source)
    {
        var r = Run.Program(source, irqEvery: 300);
        Assert.Equal(1, r.Interrupts);
        return (r.U8("a"), r.U8("x"), r.U8("y"));
    }

    private static List<string> Handler(string source) => Listing.Instructions(Compile(source), "handler");

    private static CompileResult Compile(string source, WarningMode mode = WarningMode.Report) =>
        GrousyCompiler.Compile(source, new() { Platform = TestTarget.Default, Warnings = mode, Build = TestTarget.Build(source, TestTarget.Default) });

    /// <summary>The warnings but "never used": these programs do not install every handler.</summary>
    private static List<string> Warnings(string source) => Compile(source).Warnings.Where(w => w.Parts.Code != "W0009").Select(w => $"{w.Pos.Line}:{w.Pos.Column} {w.Description}").ToList();

    /// <summary>The 8 sets, each in the order of saving and in another. X and Y are saved through A, which without A in the list comes back as the last of them pulled.</summary>
    [Trait("Platform", "c64")]
    [Theory]
    [InlineData("saves none", 0xAA, 0xBB, 0xCC)]
    [InlineData("saves A", 0x11, 0xBB, 0xCC)]
    [InlineData("saves X", 0x22, 0x22, 0xCC)]
    [InlineData("saves Y", 0x33, 0xBB, 0x33)]
    [InlineData("saves A, X", 0x11, 0x22, 0xCC)]
    [InlineData("saves X, A", 0x11, 0x22, 0xCC)]
    [InlineData("saves A, Y", 0x11, 0xBB, 0x33)]
    [InlineData("saves Y, A", 0x11, 0xBB, 0x33)]
    [InlineData("saves X, Y", 0x22, 0x22, 0x33)]
    [InlineData("saves Y, X", 0x22, 0x22, 0x33)]
    [InlineData("saves A, X, Y", 0x11, 0x22, 0x33)]
    [InlineData("saves Y, X, A", 0x11, 0x22, 0x33)]
    [InlineData("", 0x11, 0x22, 0x33)]
    public void The_interrupted_code_gets_back_what_is_listed(string saves, int a, int x, int y) =>
        Assert.Equal((a, x, y), Back(Program(saves, ChangesAll)));

    [Fact]
    public void The_order_of_the_list_makes_no_difference()
    {
        var code = Handler(Program("saves A, X, Y", ChangesAll));
        Assert.Equal(["pha", "txa", "pha", "tya", "pha", "lda #$AA", "ldx #$BB", "ldy #$CC"], code[..8]);
        Assert.Equal(["pla", "tay", "pla", "tax", "pla", "rti"], code[^6..]);
        Assert.Equal(code, Handler(Program("saves Y, A, X", ChangesAll)));
        // What the handler saves by itself when it changes all three.
        Assert.Equal(code, Handler(Program("", ChangesAll)));
    }

    /// <summary>A handler that calls a function saves all three by itself; the list says which the function changes. The cld stays (spec 6.3).</summary>
    [Trait("Platform", "c64")]
    [Fact]
    public void A_handler_that_calls_a_function()
    {
        const string tick = """
            asm fn tick() {
                php
                pla
                sta decimal
                lda #$80
                sta seen
            }
            """;
        var source = Program("saves A", "tick()", tick);
        Assert.Equal(["cld", "pha", "jsr tick", "pla", "rti"], Handler(source));
        Assert.Equal(13, Handler(Program("", "tick()", tick)).Count);
        var r = Run.Program(source, irqEvery: 300);
        Assert.Equal((0x11, 0x22, 0x33), (r.U8("a"), r.U8("x"), r.U8("y")));
        Assert.Equal(0, r.U8("decimal") & 0x08);
        Assert.Empty(Warnings(source));
    }

    /// <summary>A promise that is wrong is obeyed, with no message (decision 2026-12-24): X comes back changed.</summary>
    [Trait("Platform", "c64")]
    [Fact]
    public void A_wrong_promise_is_obeyed_without_a_message()
    {
        const string tick = "asm fn tick() {\n ldx #$BB\n dec seen\n }";
        Assert.Equal((0x11, 0xBB, 0x33), Back(Program("saves A", "tick()", tick)));
        Assert.Empty(Warnings(Program("saves A", "tick()", tick)));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_return_in_the_middle_restores_the_registers_too()
    {
        const string body = """
            asm {
                ldx #$BB
                dec seen
            }
            if seen >= $80 { return }
            asm {
                ldy #$CC
            }
            seen = $80
            """;
        Assert.Equal((0x11, 0x22, 0x33), Back(Program("saves A, X", body)));
        Assert.Equal((0xFF, 0xBB, 0x33), Back(Program("saves none", body)));
    }

    /// <summary>A handler that saves for itself: <c>saves none</c>, with the pushes first and the pulls last.</summary>
    [Trait("Platform", "c64")]
    [Fact]
    public void A_handler_with_its_own_pushes_and_pulls()
    {
        var source = Program("saves none", """
            asm {
                pha
                lda #$55
                sta x
                txa
                pha
            }
            for i in 0..3 using X { total[i] += 1 }
            seen = $80
            asm {
                pla
                tax
                pla
            }
            """, "var total: [u8; 3]");
        var code = Handler(source);
        Assert.Equal(["pha", "lda #$55", "sta x", "txa", "pha"], code[..5]);
        Assert.Equal(["pla", "tax", "pla", "rti"], code[^4..]);
        Assert.Equal((0x11, 0x22, 0x33), Back(source));
        Assert.Empty(Warnings(source));
    }

    /// <summary><c>saves none</c> on a handler with nothing to save is an <c>rti</c>, and <c>saves</c> and <c>none</c> are names everywhere else.</summary>
    [Fact]
    public void Saves_and_none_are_ordinary_names()
    {
        var r = Run.Program("""
            var saves: u8 = 3
            const none = 4
            struct S { saves: u8, none: u8 }
            var s: S
            fn both(x: u8) -> u8 { return x + none }
            interrupt fn nothing() saves none { }
            fn main() {
                s.saves = both(saves)
                s.none = saves
            }
            """);
        Assert.Equal((7, 3), (r.U8("s"), r.U8("s", 1)));
        Assert.Equal(["rti"], Listing.Instructions(r, "nothing"));
    }

    // ---------- Errors ----------

    [Theory]
    [InlineData("fn f() saves A { }\nfn main() { f() }", 1, 8, "'saves' belongs to 'interrupt fn': only a handler that the CPU runs saves registers. Remove 'saves'")]
    [InlineData("inline fn f() saves none { }\nfn main() { f() }", 1, 15, "'saves' belongs to 'interrupt fn': only a handler that the CPU runs saves registers. Remove 'saves'")]
    [InlineData("asm fn f() saves A {\n rti\n }\nfn main() { }", 1, 12, "'saves' belongs to 'interrupt fn': only a handler that the CPU runs saves registers. Remove 'saves'")]
    [InlineData("inline asm fn f() saves A {\n nop\n }\nfn main() { }", 1, 19, "'saves' belongs to 'interrupt fn': only a handler that the CPU runs saves registers. Remove 'saves'")]
    [InlineData("const fn f() -> int saves A { return 1 }\nfn main() { }", 1, 21, "'saves' belongs to 'interrupt fn': only a handler that the CPU runs saves registers. Remove 'saves'")]
    [InlineData("fn f() @ $C000 saves A\nfn main() { }", 1, 16, "'saves' belongs to 'interrupt fn': only a handler that the CPU runs saves registers. Remove 'saves'")]
    [InlineData("fn f() saves A @ $C000\nfn main() { }", 1, 8, "'saves' belongs to 'interrupt fn': only a handler that the CPU runs saves registers. Remove 'saves'")]
    [InlineData("interrupt fn h() saves A keeps X { }\nfn main() { }", 1, 26, "A handler with 'saves' restores what the list says, so 'keeps' has no use beside it. Remove 'keeps'")]
    [InlineData("interrupt fn h() keeps X saves A { }\nfn main() { }", 1, 24, "A handler with 'saves' restores what the list says, so 'keeps' has no use beside it. Remove 'keeps'")]
    [InlineData("interrupt fn h() saves A, X, A { }\nfn main() { }", 1, 30, "A is listed twice after 'saves'. Remove one")]
    [InlineData("interrupt fn h() saves AX { }\nfn main() { }", 1, 24, "'saves' lists the registers one by one, not in pairs. Write A, X in place of AX")]
    [InlineData("interrupt fn h() saves A, XY { }\nfn main() { }", 1, 27, "'saves' lists the registers one by one, not in pairs. Write X, Y in place of XY")]
    [InlineData("interrupt fn h() saves carry { }\nfn main() { }", 1, 24, "The CPU saves the flags itself, and rti restores them, so 'saves' lists only A, X and Y. Remove 'carry'")]
    [InlineData("interrupt fn h() saves { }\nfn main() { }", 1, 24, "Expected a register to save (A, X or Y) or 'none', found '{'. Write e.g. 'saves A, X', or 'saves none'")]
    [InlineData("interrupt fn h() saves A, { }\nfn main() { }", 1, 27, "Expected a register to save (A, X or Y) or 'none', found '{'. Write e.g. 'saves A, X', or 'saves none'")]
    [InlineData("interrupt fn h() saves a { }\nfn main() { }", 1, 24, "Expected a register to save (A, X or Y) or 'none', found 'a'. Write e.g. 'saves A, X', or 'saves none'")]
    [InlineData("interrupt fn h() saves none, A { }\nfn main() { }", 1, 24, "'none' stands alone after 'saves': the handler saves no register. Remove 'none', or the registers")]
    [InlineData("interrupt fn h() saves A, none { }\nfn main() { }", 1, 27, "'none' stands alone after 'saves': the handler saves no register. Remove 'none', or the registers")]
    [InlineData("interrupt fn frame() { top() }\ninterrupt fn top() saves A { }\nfn main() { }", 2, 20, "'top' is called by 'frame', and the handler that is installed saves the registers. Remove 'saves'")]
    [InlineData("interrupt fn frame() saves A { top() }\ninterrupt fn top() saves none { }\nfn main() { }", 2, 20, "'top' is called by 'frame', and the handler that is installed saves the registers. Remove 'saves'")]
    public void Reports_errors(string source, int line, int column, string expected) => Expect.Error(source, line, column, expected);

    // ---------- The warning ----------

    private static string Handler(string saves, string body) => $"var n: u8\nvar t: [u8; 4]\ninterrupt fn frame() {saves} {{\n{body}\n}}\nfn main() {{ }}";

    [Theory]
    [InlineData("saves A, Y", "n = 5", "3:31 'frame' saves Y, which nothing in it changes. Remove Y from 'saves'")]
    [InlineData("saves A, X, Y", "n = 5", "3:31 'frame' saves X, which nothing in it changes. Remove X from 'saves'", "3:34 'frame' saves Y, which nothing in it changes. Remove Y from 'saves'")]
    [InlineData("saves A", "n += 1", "3:28 'frame' saves A, which nothing in it changes. Write 'saves none'")]
    [InlineData("saves X", "n = 5", "3:28 'frame' saves X, which nothing in it changes. Write 'saves none'")]
    [InlineData("saves X, Y", "n += 1", "3:28 'frame' saves X, which nothing in it changes. Write 'saves none'", "3:31 'frame' saves Y, which nothing in it changes. Write 'saves none'")]
    // A beside X or Y, whose saving changes it.
    [InlineData("saves A, X", "for i in 0..4 using X { t[i] += 1 }")]
    [InlineData("saves A", "n = 5")]
    [InlineData("saves none", "n = 5")]
    [InlineData("", "n = 5")]
    // The opposite is not reported: a changed register that is not listed.
    [InlineData("saves A", "for i in 0..4 using X { t[i] = n }")]
    // Code elsewhere may change or pull the register.
    [InlineData("saves A, X, Y", "asm {\n jsr $C000\n }")]
    [InlineData("saves A, X, Y", "n = 5\n asm {\n jmp $C000\n }")]
    [InlineData("saves A, X, Y", "n = 5\n asm {\n jmp ($0314)\n }")]
    [InlineData("saves A, X, Y", "if n == 3 { asm {\n jmp $C000\n } }\n n = 5")]
    // A jump inside the handler stays in it.
    [InlineData("saves A, Y", "asm {\n lda n\n bne .skip\n jmp .end\n.skip:\n sta t\n.end:\n }", "3:31 'frame' saves Y, which nothing in it changes. Remove Y from 'saves'")]
    [InlineData("saves A, Y", "if n == 3 { return }\n n = 5", "3:31 'frame' saves Y, which nothing in it changes. Remove Y from 'saves'")]
    public void A_listed_register_that_nothing_changes_is_warned(string saves, string body, params string[] expected) =>
        Assert.Equal(expected, Warnings(Handler(saves, body)));

    [Fact]
    public void A_handler_that_leaves_through_a_call_that_never_returns_is_not_warned()
    {
        var source = Handler("saves A, X, Y", "n = 5\n back()") + "\nfn back() -> never @ $C000";
        Assert.Empty(Warnings(source));
        Assert.Equal(["pha", "txa", "pha", "tya", "pha"], Listing.Instructions(Compile(source), "frame")[..5]);
    }

    /// <summary>The build finds it, not the checks (spec 13), and the warning modes hold for it.</summary>
    [Fact]
    public void The_warning_comes_from_the_build()
    {
        var source = Handler("saves A, Y", "n = 5");
        Assert.DoesNotContain(GrousyCompiler.Check(source, new() { Platform = TestTarget.Default, Build = TestTarget.Build(source, TestTarget.Default) }).All, w => w.Parts.Code == "W0013");
        Assert.Empty(Compile(source, WarningMode.Off).Warnings);
        var named = "asm fn install() {\n lda #frame.lo\n lda #frame.hi\n }\n" + source.Replace("t: [", "_t: [").Replace("main() { }", "main() { install() }");
        var e = Assert.Throws<CompileError>(() => Compile(named, WarningMode.AsErrors));
        Assert.False(e.IsWarning);
        Assert.Equal("'frame' saves Y, which nothing in it changes. Remove Y from 'saves'", e.Description);
        Assert.Equal("W0013", Compile(named).Warnings.Single().Parts.Code);
    }
}
