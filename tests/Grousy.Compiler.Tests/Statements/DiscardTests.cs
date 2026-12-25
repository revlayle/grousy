namespace Grousy.Compiler.Tests;

/// <summary><c>_ = e</c> (spec 5, V2 fixes 4): reads a value that is not wanted, for hardware that acts on a read, with no memory for it.</summary>
public class DiscardTests
{
    private const string Nothing = "This does nothing: the value reads no volatile memory, reads nothing through a pointer and calls no function. Remove it";

    /// <summary>
    /// Each form, its code, and the reads of $C100-$C11F the emulator sees, in order. An operator's parts are read, and what it
    /// makes of them is not worked out, so none takes memory; the right side of && runs only when the left one is true.
    /// </summary>
    [Trait("Platform", "c64")]
    [Theory]
    [InlineData("_ = port", "lda port", "C100")]
    [InlineData("_ = regs[2]", "lda regs+2", "C112")]
    [InlineData("_ = regs[i]", "ldx i|lda regs,x", "C113")]
    [InlineData("_ = chip.status", "lda chip+1", "C105")]
    [InlineData("_ = wide", "lda wide|lda wide+1", "C102 C103")]
    [InlineData("_ = wide as u8", "lda wide", "C102")]
    [InlineData("_ = wide.hi", "lda wide+1", "C103")]
    [InlineData("_ = p[0]", "ldy #$00|lda (p),y", "C108")]
    [InlineData("_ = p[i]", "ldy i|lda (p),y", "C10B")]
    [InlineData("_ = words[0]", "ldy #$00|lda (words),y|iny|lda (words),y", "C108 C109")]
    [InlineData("_ = FIXED[4]", "lda $C108", "C108")]
    [InlineData("_ = touch()", "jsr touch", "C100")]
    [InlineData("_ = next(3)", null, "C100")]
    [InlineData("for _ in 0..3 { _ = port }", null, "C100 C100 C100")]
    [InlineData("match i { 3 => _ = port\n _ => _ = regs[0] }", null, "C100")]
    [InlineData("_ = regs[0] + port", "lda regs|lda port", "C110 C100")]
    [InlineData("_ = next(3) + 1", null, "C100")]
    [InlineData("_ = i as u16 + next(3)", null, "C100")]
    [InlineData("_ = next(3) << 2", null, "C100")]
    [InlineData("_ = ~next(3)", null, "C100")]
    [InlineData("_ = (next(3) + 1) as u8", null, "C100")]
    [InlineData("_ = (next(3) + 1).hi", null, "C100")]
    [InlineData("_ = next(3) == 5", null, "C100")]
    [InlineData("_ = touch() + touch()", null, "C100 C100")]
    [InlineData("_ = next(3) + next(4)", null, "C100 C100")]
    [InlineData("_ = wide + next(3)", null, "C102 C103 C100")]
    [InlineData("_ = port as u16 + next(3)", null, "C100 C100")]
    [InlineData("_ = words[0] + 1", "ldy #$00|lda (words),y|iny|lda (words),y", "C108 C109")]
    [InlineData("_ = p[0] as u16 + 1", "ldy #$00|lda (p),y", "C108")]
    [InlineData("_ = wide << 8", "lda wide|lda wide+1", "C102 C103")]
    [InlineData("_ = wide == $1234", "lda wide|lda wide+1", "C102 C103")]
    [InlineData("_ = (wide + 1) as u8", "lda wide|lda wide+1", "C102 C103")]
    [InlineData("_ = (wide as i16) as u8", "lda wide", "C102")]
    [InlineData("_ = addr(port) + next(3)", null, "C100")]
    [InlineData("_ = port == 1 && touch() == 1", "lda port|cmp #$01|bne read.f0|jsr touch|rts", "C100")]
    [InlineData("_ = port != 1 && touch() != 1", null, "C100 C100")]
    public void The_value_is_read_and_dropped(string statement, string? code, string reads)
    {
        var r = Run.Program($$"""
            struct Chip { control: u8, status: u8 }
            const FIXED: ptr u8 = $C104
            volatile var port: u8 @ $C100
            volatile var wide: u16 @ $C102
            volatile var chip: Chip @ $C104
            volatile var regs: [u8; 16] @ $C110
            var i: u8 @ $C200
            var p: ptr u8 @ $FB
            var words: ptr u16 @ $FD
            fn touch() -> u8 { return port }
            fn next(n: u8) -> u16 using AX { return n as u16 + port }
            fn read() { {{statement}} }
            fn main() {
                i = 3
                p = $C108
                words = $C108
                read()
            }
            """, watch: _ => Enumerable.Range(0xC100, 0x20));
        Assert.Equal(reads, string.Join(' ', r.Log!.Accesses.Where(a => !a.IsWrite).Select(a => a.Address.ToString("X4"))));
        if (code is not null) Assert.Equal(code + "|rts", Listing.Code(r, "read").Replace("jmp touch", "jsr touch|rts"));
        Assert.DoesNotContain(r.Result.Variables.Values, v => v.Function == "read");
        Assert.DoesNotContain("read._t", r.Result.Listing);        // the temporaries, which are no variables of the program
    }

    /// <summary>The read stays where it is among other reads and stores.</summary>
    [Trait("Platform", "c64")]
    [Fact]
    public void It_keeps_its_place()
    {
        var r = Run.Program("""
            volatile var port: u8 @ $C100
            volatile var ack: u8 @ $C101
            var n: u8
            fn main() {
                n = port
                _ = ack
                port = n
                _ = ack
                _ = ack
            }
            """, watch: _ => Enumerable.Range(0xC100, 0x20));
        Assert.Equal("rC100 rC101 wC100 rC101 rC101", string.Join(' ', r.Log!.Accesses.Select(a => (a.IsWrite ? "w" : "r") + a.Address.ToString("X4"))));
    }

    [Trait("Platform", "nes")]
    [Fact]
    public void A_controller_port_of_the_nes() =>
        Assert.Equal("lda nes.pad_port|rts", Listing.Code(Run.Compile("import nes\nfn main() { _ = nes.pad_port[0] }", platform: Targets.Nes)));

    /// <summary>In a const fn it runs a call and drops the value.</summary>
    [Fact]
    public void In_a_const_fn()
    {
        var r = Run.Program("""
            const fn twice(k: int) -> int { return k * 2 }
            const fn f() -> int {
                _ = twice(4)
                return 5
            }
            const N = f()
            var n: u8 = N
            fn main() { }
            """);
        Assert.Equal(5, r.U8("n"));
    }

    [Theory]
    [InlineData("var n: u8\nfn main() { _ = n }", 2, 13, Nothing)]
    [InlineData("var n: u8\nfn main() { _ = n + 1 }", 2, 13, Nothing)]
    [InlineData("var a: [u8; 4]\nfn main() { _ = a[1] }", 2, 13, Nothing)]
    [InlineData("fn main() { _ = 5 }", 1, 13, Nothing)]
    [InlineData("var n: u8\nfn main() { _ = addr(n) }", 2, 13, Nothing)]
    [InlineData("const fn f() -> int {\n _ = 3\n return 5\n }\nconst N = f()\nfn main() { }", 2, 2, Nothing)]
    [InlineData("fn f() { }\nfn main() { _ = f() }", 2, 17, "This function call does not return a value. Call it as a statement on its own")]
    [InlineData("var n: u8\nfn main() { _ += n }", 2, 15, "'_' has no value to change: it takes a value that is not wanted. Write '_ = ...'")]
    [InlineData("var n: u8\nfn main() { n = _ }", 2, 17, "'_' cannot be read: a value given to it is dropped. Declare a variable for the value")]
    [InlineData("var n: u8\nfn main() { n = _ + 1 }", 2, 17, "'_' cannot be read: a value given to it is dropped. Declare a variable for the value")]
    [InlineData("fn main() { var _ = 5 }", 1, 13, "'_' is not a name: it stands for a value that is not wanted. Choose another name")]
    [InlineData("var _: u8\nfn main() { }", 1, 1, "'_' is not a name: it stands for a value that is not wanted. Choose another name")]
    [InlineData("fn f(_: u8) { }\nfn main() { f(1) }", 1, 6, "'_' is not a name: it stands for a value that is not wanted. Choose another name")]
    [InlineData("var a: [u8; 4]\nfn main() { _ = a }", 2, 17, "Expected u8, found [u8; 4]: 'a' is a whole array, which is never a value. Use one element, as in a[0], or addr(a) for its address")]
    public void Reports_errors(string source, int line, int column, string expected) => Expect.Error(source, line, column, expected);
}
