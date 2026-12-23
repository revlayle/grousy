using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>Bytes lines in assembly (spec 9): <c>.byte</c> and <c>.word</c>, where they may stand, and what the compiler makes of the code around them.</summary>
public class AsmBytesTests
{
    private static byte[] Bytes(Run r, string name, int n) => r.Ram.Bytes.AsSpan(r.Address(name), n).ToArray();

    private static byte[] Word(int value) => [(byte)value, (byte)(value >> 8)];

    /// <summary>A routine that copies the 3 bytes after its <c>jsr</c> to <c>got</c> and returns past them.</summary>
    private const string Take3 = """
        var got: [u8; 3]
        var from: ptr u8
        asm fn take3() {
            pla
            sta from
            pla
            sta from+1
            ldy #3
        .next:
            lda (from),y
            sta got-1,y
            dey
            bne .next
            lda from
            clc
            adc #3
            tax
            lda from+1
            adc #0
            pha
            txa
            pha
            ldx #$77
            rts
        }

        """;

    // ---------- Operands ----------

    /// <summary>Runs a function that copies the <paramref name="count"/> bytes of the lines <paramref name="lines"/> to <c>out</c>.</summary>
    private static Run Table(string lines, int count, string declarations = "") => Run.Program($$"""
        {{declarations}}
        var out: [u8; {{count}}]
        asm fn copy() {
            ldx #{{count - 1}}
        .next:
            lda .table,x
            sta out,x
            dex
            bpl .next
            rts
        .table:
        {{lines}}
        }
        fn main() { copy() }
        """, comparePlain: false);

    [Theory]
    [InlineData(".byte 0, 1, 127, 128, 255", new byte[] { 0, 1, 127, 128, 255 })]
    [InlineData(".byte -1, -128", new byte[] { 255, 128 })]
    [InlineData(".byte $CC, 0b101, C, C + 1, C * 2 - 1, len(t), sizeof(u16)", new byte[] { 0xCC, 5, 20, 21, 39, 6, 2 })]
    [InlineData(".byte W.lo, W.hi, (W + 1).lo", new byte[] { 0xFF, 0x12, 0x00 })]
    [InlineData(".word 0, 1, 256, 65535", new byte[] { 0, 0, 1, 0, 0, 1, 255, 255 })]
    [InlineData(".word -1, -32768, -256", new byte[] { 255, 255, 0, 128, 0, 255 })]
    [InlineData(".word W, W + 1, C", new byte[] { 0xFF, 0x12, 0x00, 0x13, 20, 0 })]
    [InlineData(".BYTE 1\n.Word $0302\n.byte 4", new byte[] { 1, 2, 3, 4 })]
    [InlineData(".byte 1 // one\n\n.second:\n.byte 2 /* two */", new byte[] { 1, 2 })]
    public void Numbers_and_constants(string lines, byte[] expected)
    {
        var r = Table(lines, expected.Length, "const C = 20\nconst W: u16 = $12FF\ndata t: [u8; 6] = [1, 2, 3, 4, 5, 6]\nvar unused: u8 = 0\n");
        Assert.Equal(expected, Bytes(r, "out", expected.Length));
    }

    [Fact]
    public void Addresses_of_variables_data_fields_and_functions()
    {
        var r = Table("""
            .word v, v+3, s.b, d, other, other+1
            .byte v.lo, v.hi, (v+300).hi, s.b.lo, d.hi, other.lo, other.hi
            """, 19, """
            struct S {
                a: u8
                b: u16
            }
            var v: [u8; 4]
            var s: S
            data d: [u8; 2] = [1, 2]
            fn other() { v[0] = 1 }
            """);
        int v = r.Address("v"), s = r.Address("s") + 1, d = r.Address("d"), f = r.Address("other");
        Assert.Equal([.. Word(v), .. Word(v + 3), .. Word(s), .. Word(d), .. Word(f), .. Word(f + 1),
            (byte)v, (byte)(v >> 8), (byte)((v + 300) >> 8), (byte)s, (byte)(d >> 8), (byte)f, (byte)(f >> 8)], Bytes(r, "out", 19));
    }

    [Fact]
    public void Local_labels_give_a_jump_table()
    {
        // Each arm is reached only through the table, so the optimizer must count the labels as entered.
        var r = Run.Program("""
            var out: [u8; 3]
            var at: u16
            var n: u8
            fn main() {
                for i in 0..3 {
                    n = 5
                    asm {
                        lda i
                        asl a
                        tax
                        lda .arms,x
                        sta at
                        lda .arms+1,x
                        sta at+1
                        jmp (at)
                    .arms:
                        .word .one, .two
                        .byte .three.lo, .three.hi
                    .one:
                        lda #10
                        jmp .done
                    .two:
                        lda #20
                        jmp .done
                    .three:
                        lda #30
                    .done:
                        sta n
                    }
                    out[i] = n
                }
            }
            """);
        Assert.Equal([10, 20, 30], Bytes(r, "out", 3));
    }

    // ---------- After a jsr ----------

    [Fact]
    public void A_routine_reads_the_bytes_after_its_jsr_and_returns_past_them()
    {
        var r = Run.Program(Take3 + """
            var list: [u8; 2]
            var after: u8
            asm fn call() -> u8 using X {
                jsr take3
                .byte $CC
                .word list
            }
            fn main() {
                after = call()
            }
            """);
        Assert.Equal([0xCC, .. Word(r.Address("list"))], Bytes(r, "got", 3));
        Assert.Equal(0x77, r.U8("after"));
        // The code goes on after the bytes: the compiler adds the final rts.
        Assert.Equal(["jsr take3", "rts"], Listing.Instructions(r, "call"));
    }

    [Fact]
    public void What_registers_and_variables_hold_after_the_bytes_is_what_the_jsr_leaves()
    {
        // take3 changes A, X and Y: a value the compiler had in a register is read again after the block.
        var r = Run.Program(Take3 + """
            var a: u8 = 9
            var b: [u8; 8]
            var c: u8
            fn main() {
                var i: u8 = 3
                b[i] = a
                asm {
                    jsr take3
                    .byte 1, 2
                .label:
                    .byte 3
                }
                b[i + 1] = a
                c = i
            }
            """);
        Assert.Equal([0, 0, 0, 9, 9, 0, 0, 0], Bytes(r, "b", 8));
        Assert.Equal(3, r.U8("c"));
        Assert.Equal([1, 2, 3], Bytes(r, "got", 3));
    }

    [Fact]
    public void A_variable_named_only_on_a_bytes_line_is_stored_before_the_block_and_read_after_it()
    {
        // The called routine reads and writes the caller's local through the address after its jsr.
        var r = Run.Program(Take3 + """
            var out: [u8; 2]
            asm fn double_it() {
                var p: ptr u8
                lda got+1
                sta p
                lda got+2
                sta p+1
                ldy #0
                lda (p),y
                asl a
                sta (p),y
            }
            fn work(n: u8 using A) -> u8 {
                var x: u8 = n + 1
                asm {
                    jsr take3
                    .byte 0
                    .word x
                    jsr double_it
                }
                return x
            }
            fn main() {
                out[0] = work(4)
                out[1] = work(20)
            }
            """, comparePlain: false);
        Assert.Equal([10, 42], Bytes(r, "out", 2));
    }

    [Fact]
    public void An_interrupt_handler_can_be_named_and_an_inline_fn_cannot()
    {
        const string rest = " h() { v = 1 }\nasm fn f() {\n    rts\n    .word h\n}\nfn main() { f() }\n";
        var result = Run.Compile("var v: u8\ninterrupt fn" + rest);
        Assert.Contains("h", Listing.Sections(result));
        Expect.Error("var v: u8\ninline fn" + rest, 5, 11, "'h' is inline: it is copied into each Grousy caller and has no address of its own. Call it from Grousy, or remove 'inline'");
    }

    [Fact]
    public void The_bytes_are_not_instructions_to_the_analysis_of_a_block()
    {
        // $A2 is ldx #, $8D sta: neither is run, so the block changes nothing of X and no variable but what it names.
        var r = Run.Program("""
            var v: u8
            var w: u16
            fn main() {
                asm {
                    lda #1
                    sta v
                    jmp .done
                    .byte $A2, 5, $8D
                    .word w
                .done:
                }
            }
            """);
        Assert.Equal(1, r.U8("v"));
        Assert.Contains("asm: reads A, changes A Z N, writes v\n", Listing.Text(r));
    }

    [Fact]
    public void Bytes_inside_a_loop_whose_register_the_block_leaves_alone()
    {
        var r = Run.Program("""
            var out: [u8; 4]
            fn main() {
                for i in 0..4 using X {
                    asm {
                        lda .squares,x
                        jmp .store
                    .squares:
                        .byte 0, 1, 4, 9
                    .store:
                        sta out,x
                    }
                }
            }
            """);
        Assert.Equal([0, 1, 4, 9], Bytes(r, "out", 4));
    }

    // ---------- The end of an asm fn ----------

    [Theory]
    [InlineData("rts\n.table:\n.byte 1, 2", "ldx #$00|lda t.table0,x|rts")]
    [InlineData("rts\n.table:\n.byte 1\n.more:\n.byte 2", "ldx #$00|lda t.table0,x|rts")]
    [InlineData("jmp other\n.table:\n.byte 1", "ldx #$00|lda t.table0,x|jmp other")]
    [InlineData("jsr other\nrts\n.table:\n.byte 1\n.end:", "ldx #$00|lda t.table0,x|jsr other|rts|rts")]
    public void Bytes_after_an_rts_or_a_jmp_get_no_rts(string end, string code)
    {
        foreach (bool optimize in new[] { true, false })
        {
            var result = Run.Compile($$"""
                var n: u8
                fn other() { n = 1 }
                asm fn t() -> u8 {
                    ldx #0
                    lda .table,x
                    {{end}}
                }
                fn main() { n = t() }
                """, optimize: optimize);
            Assert.Equal(code, Listing.Code(result, "t"));
        }
    }

    // ---------- Inline asm fns and generators ----------

    [Fact]
    public void An_inline_asm_fn_with_bytes_is_copied_twice_with_its_own_table_and_frame()
    {
        var r = Run.Program(Take3 + """
            var first: [u8; 3]
            var out: [u8; 2]
            inline asm fn pick(i: u8 using X) -> u8 {
                var tmp: u8
                stx tmp
                jsr take3
                .byte 7
                .word tmp
                ldx tmp
                lda .table,x
                jmp .done
            .table:
                .byte 40, 50, 60
            .done:
            }
            fn main() {
                out[0] = pick(2)
                first[0] = got[0]
                first[1] = got[1]
                first[2] = got[2]
                out[1] = pick(1)
            }
            """);
        Assert.Equal([60, 50], Bytes(r, "out", 2));
        int tmp = r.Address("main.pick.tmp");
        Assert.Equal([7, .. Word(tmp)], Bytes(r, "first", 3));
        Assert.Equal([7, .. Word(tmp)], Bytes(r, "got", 3));
        Assert.Equal(2, Listing.Lines(r).Count(l => l.Contains("28 32 3C")));
    }

    [Fact]
    public void A_generator_emits_bytes_lines()
    {
        var r = Run.Program("""
            var out: [u8; 8]
            data d: [u8; 1] = [1]
            const fn squares(n: int) {
                for i in 0..n {
                    emit { .byte i * i }
                }
                emit { .word d, .last
                .last:
                }
            }
            asm fn copy() {
                ldx #7
            .next:
                lda .table,x
                sta out,x
                dex
                bpl .next
                rts
            .table:
                squares(4)
            }
            fn main() { copy() }
            """, comparePlain: false);
        // .last ends the block, so the final rts is there.
        var end = r.Result.Instructions.Last(i => i.Section == "copy");
        Assert.Equal([0, 1, 4, 9, .. Word(r.Address("d")), .. Word(end.Address)], Bytes(r, "out", 8));
    }

    // ---------- Cost and listing ----------

    [Fact]
    public void The_listing_shows_the_bytes_with_their_operands()
    {
        var r = Run.Program(Take3 + """
            var list: [u8; 2]
            fn main() {
                asm {
                    jsr take3
                    .byte $CC
                    .word list
                    jmp .done
                    .byte 1, 2, 3, 4, 5, 6, 7, 8, 9, list.lo
                .done:
                }
            }
            """);
        int list = r.Address("list");
        string text = Listing.Text(r);
        Assert.Contains("  CC  ; .byte $CC", text);
        Assert.Contains($"  {list & 0xFF:X2} {list >> 8:X2}  ; .word list", text);
        Assert.Contains("  01 02 03 04 05 06 07 08  ; .byte $01, $02, $03, $04, $05, $06, $07, $08", text);
        Assert.Contains($"  09 {list & 0xFF:X2}  ; .byte $09, list.lo", text);
        // A bytes line is no instruction: it has no cycles and no line of its own in the line table.
        Assert.Equal(["jsr take3", "jmp main.done0", "rts"], Listing.Instructions(r));
    }

    // ---------- Errors ----------

    [Theory]
    [InlineData(".byte 256", 11, "256 does not fit in a byte. Use a value from -128 to 255, .lo and .hi of it, or .word")]
    [InlineData(".byte 1, -129", 14, "-129 does not fit in a byte. Use a value from -128 to 255, .lo and .hi of it, or .word")]
    [InlineData(".byte W", 11, "300 does not fit in a byte. Use a value from -128 to 255, .lo and .hi of it, or .word")]
    [InlineData(".byte v", 11, "An address has two bytes, and .byte places one. Write name.lo or name.hi, or use .word")]
    [InlineData(".byte g", 11, "An address has two bytes, and .byte places one. Write name.lo or name.hi, or use .word")]
    [InlineData(".byte v+1", 12, "An address has two bytes, and .byte places one. Write name.lo or name.hi, or use .word")]
    [InlineData(".word 65536", 11, "65536 does not fit in a word. Use a value from -32768 to 65535")]
    [InlineData(".word -32769", 11, "-32769 does not fit in a word. Use a value from -32768 to 65535")]
    [InlineData(".word v.lo", 12, ".lo and .hi give one byte of an address, and .word places two. Remove it, or use .byte")]
    [InlineData(".byte #1", 11, "A bytes line takes its values without '#'. Remove '#'")]
    [InlineData(".word 1, #v", 14, "A bytes line takes its values without '#'. Remove '#'")]
    [InlineData(".byte \"abc\"", 11, "A bytes line takes no strings. Declare the text as 'data', or write a character for each byte ('a', 'b')")]
    [InlineData(".byte", 5, "'.byte' needs a value. Write one or more after it, separated by commas: .byte 1, 2")]
    [InlineData(".WORD", 5, "'.word' needs a value. Write one or more after it, separated by commas: .word 1, 2")]
    public void Operand_errors(string line, int column, string message) =>
        Expect.Error($"const W = 300\nvar v: u8\nfn g() {{ v = 1 }}\nasm fn f() {{\n    rts\n    {line}\n}}\nfn main() {{ f() }}\n", 6, column, message);

    [Theory]
    [InlineData(".word v+65000", 5, "The address v+65000 is $1BDE8, outside memory. Use a smaller offset")]
    [InlineData(".word 1, v-50000", 5, "The address v-50000 is -$350, outside memory. Use a smaller offset")]
    [InlineData(".word v+70000", 12, "Offset 70000 from an address is outside memory. Use a smaller offset")]
    [InlineData(".byte (v+70000).lo", 20, "Offset 70000 from an address is outside memory. Use a smaller offset")]
    public void An_address_outside_memory_is_an_error(string line, int column, string message) =>
        Expect.Error($"var v: u8 @ $C000\nasm fn f() {{\n    rts\n    {line}\n}}\nfn main() {{ f() }}\n", 4, column, message);

    [Fact]
    public void Lo_and_hi_take_a_byte_of_a_sum_past_memory_as_an_immediate_does()
    {
        // The sum keeps 16 bits: out + 65535 is out - 1.
        var r = Run.Program("""
            var out: [u8; 4]
            asm fn f() {
                lda #(out+65535).lo
                sta out
                lda #(out+65535).hi
                sta out+1
                lda .t
                sta out+2
                lda .t+1
                sta out+3
                rts
            .t:
                .byte (out+65535).lo, (out+65535).hi
            }
            fn main() { f() }
            """, comparePlain: false);   // it holds an address, which the length of the code moves
        int sum = r.Address("out") - 1;
        Assert.Equal([.. Word(sum), .. Word(sum)], Bytes(r, "out", 4));
    }

    [Theory]
    [InlineData("lda #1")]
    [InlineData("nop\n.here:")]
    [InlineData("bne .end")]
    [InlineData("brk")]
    [InlineData("cmp (v),y")]
    public void Bytes_after_an_instruction_that_runs_on_are_an_error(string before)
    {
        string source = $"var v: ptr u8\nasm fn f() {{\n    {before}\n    .byte 1\n    jmp .end\n.end:\n}}\nfn main() {{ f() }}\n";
        Expect.Error(source, 4 + before.Count(c => c == '\n'), 5,
            "The processor would run into these bytes: the line before them goes on to the next one. Move them after a jmp, rts or rti, or after the jsr whose routine reads them");
    }

    [Theory]
    [InlineData("fn main() {\n    asm {\n        .byte 1\n    }\n}\n", 3, 9)]
    [InlineData("asm fn f() {\n    .x:\n    .word 1\n    rts\n}\nfn main() { f() }\n", 3, 5)]
    [InlineData("asm fn f() {\n    var t: u8\n    .byte 1\n    lda t\n}\nfn main() { f() }\n", 3, 5)]
    public void Bytes_first_in_a_block_are_an_error(string source, int line, int column) =>
        Expect.Error(source, line, column, "The processor would run into these bytes: they are first in the block. Move them after a jmp, rts or rti, or after the jsr whose routine reads them");

    [Theory]
    [InlineData("jmp .t")]
    [InlineData("jsr .t")]
    [InlineData("bne .t")]
    [InlineData("jmp .u")]
    [InlineData("jmp .t+1", 11)]
    public void A_jump_to_a_label_before_bytes_is_an_error(string jump, int column = 9)
    {
        string label = jump[4..6];
        Expect.Error($"asm fn f() {{\n    {jump}\n    rts\n.u:\n.t:\n    .byte 1\n}}\nfn main() {{ f() }}\n", 2, column,
            $"'{label}' is a label of bytes, which are not instructions. Use a label with an instruction after it");
    }

    [Theory]
    [InlineData("rts\n.byte:", 3, 5)]
    [InlineData("rts\n.Word:", 3, 5)]
    [InlineData("rts\n    jmp .byte", 3, 9)]
    public void Byte_and_word_are_not_label_names(string lines, int line, int column)
    {
        string name = lines.Contains("ord") ? ".Word" : ".byte";
        Expect.Error($"asm fn f() {{\n    {lines.Replace("\n.", "\n    .")}\n}}\nfn main() {{ f() }}\n", line, column,
            $"'{name}' places bytes, so it is not a label name. Use another name");
    }

    [Fact]
    public void An_error_in_a_generators_bytes_names_the_call()
    {
        var e = Assert.Throws<CompileError>(() => Run.Compile("""
            const fn g(n: int) {
                emit { .byte n }
            }
            asm fn f() {
                rts
                g(300)
            }
            fn main() { f() }
            """));
        Assert.Contains("300 does not fit in a byte", e.Description);
        Assert.Contains("generated by the call at", e.Description);
        Assert.Equal(2, e.Pos.Line);
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_vector_in_the_block_that_ends_a_page_is_an_error()
    {
        // The NMOS 6502 reads the high byte of jmp ($xxFF) from $xx00. One of 256 places of the vector is at the end of a page.
        string Source(int nops) => "asm fn f() {\n" + string.Concat(Enumerable.Repeat("    nop\n", nops)) + "    jmp (.vector)\n.vector:\n    .word .done\n.done:\n}\nfn main() { f() }\n";
        int errors = 0;
        for (int n = 0; n < 256; n++)
        {
            try { Run.Of(Run.Compile(Source(n), platform: Targets.C64)); }
            catch (CompileError e)
            {
                errors++;
                Assert.Matches(@"^jmp \(f\.vector0\) at \$..FF reads its high byte from \$..00 on the 6502, since the address ends in \$FF\. Move the label, or use a 'var' for the vector$", e.Description);
            }
        }
        Assert.Equal(1, errors);
    }
}
