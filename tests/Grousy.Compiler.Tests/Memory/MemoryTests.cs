using Grousy.Compiler.Backend;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>The memory block (spec 8.4): program areas, reserved memory, regions, zero page, volatile ranges, data at a fixed address.</summary>
public class MemoryTests
{
    /// <summary>Six small functions called from main, so that a small first area overflows into the second.</summary>
    private const string Functions = """
        var a: u8
        fn f1() { a += 1; a += 2; a += 3 }
        fn f2() { a += 4; a += 5; a += 6 }
        fn f3() { a += 7; a += 8; a += 9 }
        fn f4() { a += 10; a += 11; a += 12 }
        fn f5() { a += 13; a += 14; a += 15 }
        fn f6() { a += 16; a += 17; a += 18 }
        fn main() { f1(); f2(); f3(); f4(); f5(); f6() }
        """;

    private static bool Inside(PlacedSection s, AddressRange area) => s.Address >= area.First && s.Address + s.Size - 1 <= area.Last;

    private static bool Overlaps(PlacedSection s, AddressRange area) => s.Size > 0 && s.Address <= area.Last && s.Address + s.Size - 1 >= area.First;

    // ---------- Program areas ----------

    [Trait("Platform", "c64")]
    [Fact]
    public void Functions_are_placed_whole_in_the_program_areas_and_never_in_reserved_memory()
    {
        var r = Run.Program($$"""
            {{Functions}}
            """, build: """
            {
                "memory": {
                    "program": [ "$0801..=$0850", "$4000..=$9FFF" ],
                    "reserved": [ "$2000..=$2FFF" ]
                }
            }
            """);
        Assert.Equal(171, r.U8("a"));       // 1 + 2 + ... + 18
        var areas = new[] { new AddressRange(0x0801, 0x0850), new AddressRange(0x4000, 0x9FFF) };
        foreach (var s in r.Result.Sections.Where(s => s.Size > 0))
            Assert.True(areas.Any(a => Inside(s, a)), $"{s.Name} at ${s.Address:X4} (+{s.Size}) is not inside one program area");
        Assert.Contains(r.Result.Sections, s => s.Address >= 0x4000 && s.Name.StartsWith('f'));
        Assert.Contains(r.Result.Sections, s => s.Address < 0x0851 && s.Name == "startup");
        Assert.Equal(0x0801, r.Result.LoadAddress);
        Assert.Contains("Program areas:", r.Result.Report);
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Reserved_memory_alone_keeps_the_platforms_areas_around_it()
    {
        var r = Run.Program($$"""
            {{Functions}}
            """, build: """{ "memory": { "reserved": [ "$0900..=$0FFF" ] } }""");
        Assert.Equal(171, r.U8("a"));
        Assert.Equal(new[] { new AddressRange(0x0801, 0x08FF), new AddressRange(0x1000, 0x9FFF) }, r.Result.Areas.Select(a => a.Free));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Constants_may_be_used_in_ranges_even_when_declared_below_the_block()
    {
        var r = Run.Program("""
            const SPRITES = $2000
            data s: [u8; 2] @ SPRITES = [1, 2]
            var a: u8
            fn main() { a = s[1] }
            """, build: """{ "memory": { "reserved": [ "SPRITES..=SPRITES + $3FF" ] } }""");
        Assert.Equal(2, r.U8("a"));
        Assert.Equal(0x2000, r.Address("s"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Constants_may_come_before_the_block_and_ranges_may_use_them()
    {
        var r = Run.Program("""
            const SPRITES = $2000
            const SIZE = $3FF
            const OTHER = 5
            data s: [u8; 2] @ SPRITES = [1, 2]
            var a: u8
            fn main() { a = s[1] + OTHER }
            """, build: """{ "memory": { "reserved": [ "SPRITES..=SPRITES + SIZE" ] } }""");
        Assert.Equal(7, r.U8("a"));
        Assert.Equal(0x2000, r.Address("s"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Ranges_may_use_constants_from_imports()
    {
        var dir = Directory.CreateTempSubdirectory("grousy");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "layout.grousy"), "const SPRITES = $2000\nconst SIZE = $3FF\n");
            var r = Run.Program("""
                import layout
                data s: [u8; 1] @ layout.SPRITES = [7]
                var a: u8
                fn main() { a = s[0] }
                """, sourcePath: Path.Combine(dir.FullName, "main.grousy"), build: """{ "memory": { "reserved": [ "layout.SPRITES..=layout.SPRITES + layout.SIZE" ] } }""");
            Assert.Equal(7, r.U8("a"));
            Assert.Equal(0x2000, r.Address("s"));
        }
        finally { dir.Delete(recursive: true); }
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Program_lines_replace_the_platforms_areas()
    {
        var r = Run.Program($$"""
            {{Functions}}
            """, build: """{ "memory": { "program": [ "$0801..=$0FFF" ] } }""");
        Assert.Equal(new[] { new AddressRange(0x0801, 0x0FFF) }, r.Result.Areas.Select(a => a.Free));
        Assert.Equal(171, r.U8("a"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Variables_go_in_the_first_area_with_room_after_its_code()
    {
        // The code fills the small first area, so the variables go after the code in the second.
        var r = Run.Program($$"""
            var big: [u8; 100]
            {{Functions}}
            """, build: """
            {
                "memory": {
                    "program": [ "$0801..=$0850", "$4000..=$9FFF" ]
                }
            }
            """);
        Assert.InRange(r.Address("big"), 0x4000, 0x9FFF);
    }

    // ---------- Data at a fixed address ----------

    [Trait("Platform", "c64")]
    [Fact]
    public void Data_is_placed_at_its_address_and_gaps_in_the_file_are_zeros()
    {
        var r = Run.Program("""
            data sprite: [u8; 4] @ $2000 = [1, 2, 3, 4]
            var a: u8
            fn main() { a = sprite[3] }
            """, build: """{ "memory": { "reserved": [ "$2000..=$2FFF" ] } }""");
        Assert.Equal(4, r.U8("a"));
        Assert.Equal(0x2000, r.Address("sprite"));
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, r.Ram.Bytes[0x2000..0x2004]);
        Assert.Equal(0x2004 - 0x0801, r.Result.Image.Length);
        int codeEnd = r.Result.Sections.Where(s => !s.IsFixed).Max(s => s.Address + s.Size);
        Assert.All(r.Result.Image[(codeEnd - 0x0801)..(0x2000 - 0x0801)], b => Assert.Equal(0, b));
        Assert.Contains($"({r.Result.Image.Length} bytes)", r.Result.Report);
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Data_below_the_BASIC_line_moves_the_load_address_down()
    {
        var r = Run.Program("""
            data screen: [u8; 2] @ $0400 = [5, 6]
            var a: u8
            fn main() { a = screen[1] }
            """, build: """{ "memory": { "reserved": [ "$0400..=$07FF" ] } }""");
        Assert.Equal(6, r.U8("a"));
        Assert.Equal(0x0400, r.Result.LoadAddress);
        Assert.Equal(0x080D, r.Result.Entry);
        Assert.Equal(new byte[] { 0x00, 0x04 }, r.Result.File[..2]);
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Data_inside_a_program_area_is_a_hole_the_code_goes_around()
    {
        var r = Run.Program($$"""
            data table: [u8; 4] @ $0830 = [1, 2, 3, 4]
            {{Functions}}
            """, build: """{ "memory": { "program": [ "$0801..=$0FFF" ] } }""");
        Assert.Equal(171, r.U8("a"));
        var hole = new AddressRange(0x0830, 0x0833);
        foreach (var s in r.Result.Sections.Where(s => !s.IsFixed))
            Assert.False(Overlaps(s, hole), $"{s.Name} at ${s.Address:X4} (+{s.Size}) is on top of the data");
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, r.Ram.Bytes[0x0830..0x0834]);
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Data_with_function_addresses_can_sit_at_a_fixed_address()
    {
        var r = Run.Program("""
            var a: u8
            fn f() { a = 9 }
            data vectors: [u16; 1] @ $2000 = [addr(f)]
            fn main() { asm { jmp (vectors) } }
            """, build: """{ "memory": { "reserved": [ "$2000..=$20FF" ] } }""");
        // main ends in jmp (vectors) -> f -> rts back to the startup code
        Assert.Equal(9, r.U8("a"));
        Assert.Equal(r.Address("f"), r.Ram.Bytes[0x2000] | (r.Ram.Bytes[0x2001] << 8));
    }

    // ---------- Regions ----------

    [Trait("Platform", "c64")]
    [Fact]
    public void Variables_and_data_in_a_region_are_placed_there_and_variables_are_zeroed()
    {
        var r = Run.Program("""
            var map: [u8; 200] @ buffers
            var count: u16 @ buffers
            noinit var keep: u8 @ buffers
            data table: [u8; 3] @ buffers = [9, 8, 7]
            var seen: u8
            var seen_map: u8
            var seen_keep: u8
            fn main() {
                seen = table[1]
                seen_map = map[199]
                seen_keep = keep
                count += 300
            }
            """, setup: ram =>
        {
            for (int i = 0xC000; i < 0xC0C8 + 2; i++) ram.Bytes[i] = 0xEE;   // map and count
            ram.Bytes[0xC0CA] = 0x55;                                         // keep
        }, build: """{ "memory": { "regions": { "buffers": "$C000..=$C0FF" } } }""");
        Assert.Equal(8, r.U8("seen"));
        Assert.Equal(0, r.U8("seen_map"));          // cleared at startup
        Assert.Equal(0x55, r.U8("seen_keep"));      // noinit: not cleared
        Assert.Equal(0xC000, r.Address("map"));
        Assert.Equal(0xC0C8, r.Address("count"));
        Assert.Equal(300, r.U16("count"));
        Assert.Equal(0xC0CA, r.Address("keep"));
        Assert.Equal(0xC0CB, r.Address("table"));
        Assert.Contains("region buffers $C000-$C0FF: 206 of 256 bytes used", r.Result.Report);
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_large_region_is_cleared_page_by_page()
    {
        var r = Run.Program("""
            var buf1: [u8; 200] @ big
            var buf2: [u8; 200] @ big
            var buf3: [u8; 200] @ big
            var a: u8
            var b: u8
            fn main() { a = buf1[0]; b = buf3[199] }
            """, setup: ram =>
        {
            for (int i = 0xC000; i <= 0xC000 + 600; i++) ram.Bytes[i] = 0xEE;
        }, build: """{ "memory": { "regions": { "big": "$C000..=$C3FF" } } }""");
        Assert.Equal(0, r.U8("a"));
        Assert.Equal(0, r.U8("b"));
        Assert.Equal(0xEE, r.Ram.Bytes[0xC000 + 600]);     // one byte past the variable: untouched
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_declaration_at_an_offset_from_a_regions_start_is_there_and_the_others_go_in_order()
    {
        // '@ region + offset' (spec 4, decision 2026-11-14): the offset follows the region when it moves.
        var r = Run.Program("""
            const ROW = $100
            var first: [u8; 16] @ buffers
            var col: [u8; 32] @ buffers + ROW
            data table: [u8; 3] @ buffers + $200 = [9, 8, 7]
            noinit var keep: u8 @ buffers + $3FF
            var second: u8 @ buffers
            var seen: u8
            fn main() {
                col[31] += 1
                seen = table[2] + keep
            }
            """, setup: ram =>
        {
            for (int i = 0xC000; i < 0xC200; i++) ram.Bytes[i] = 0xEE;    // not table, loaded with the program
            ram.Bytes[0xC3FF] = 1;
        }, build: """{ "memory": { "regions": { "buffers": "$C000..=$C3FF" } } }""");
        Assert.Equal(0xC000, r.Address("first"));
        Assert.Equal(0xC010, r.Address("second"));
        Assert.Equal(0xC100, r.Address("col"));
        Assert.Equal(0xC200, r.Address("table"));
        Assert.Equal(0xC3FF, r.Address("keep"));
        Assert.Equal(1, r.U8("col", 31));           // zeroed at startup, then incremented
        Assert.Equal(0, r.U8("col", 0));
        Assert.Equal(0, r.U8("second"));
        Assert.Equal(0xEE, r.Ram.Bytes[0xC011]);    // between the variables: untouched
        Assert.Equal(8, r.U8("seen"));              // 7 + 1, keep not cleared
    }

    [Theory]
    [InlineData("var a: [u8; 32] @ buffers + $F0", "'a' (32 bytes) at offset $F0 does not fit in 'buffers' ($C000-$C0FF, 256 bytes). Use an offset up to $E0", 1, 29)]
    [InlineData("var a: u8 @ buffers + n", "The offset must be known at compile time. Use a number or a constant", 1, 23)]
    [InlineData("var a: [u8; 16] @ buffers\nvar b: [u8; 4] @ buffers + 8", "'b' at $C008-$C00B overlaps 'a' at $C000-$C00F in 'buffers'. Move one of them, with '@ buffers + offset'", 2, 1)]
    [InlineData("var b: [u8; 4] @ buffers + 8\nvar a: [u8; 4] @ buffers + 10", "'a' at $C00A-$C00D overlaps 'b' at $C008-$C00B in 'buffers'. Move one of them, with '@ buffers + offset'", 2, 1)]
    public void Region_offset_errors(string declaration, string message, int line, int column)
    {
        string source = $"{declaration}\nvar n: u8\nfn main() {{ }}";
        var build = TestTarget.Build(source, Platform.C64, """{ "memory": { "regions": { "buffers": "$C000..=$C0FF" } } }""");
        var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile(source, new() { Build = build }));
        Assert.Equal(message, e.Description);
        Assert.Equal((line, column), (e.Pos.Line, e.Pos.Column));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_region_is_not_used_by_the_program_areas()
    {
        var r = Run.Program($$"""
            {{Functions}}
            """, build: """{ "memory": { "regions": { "buffers": "$0900..=$0FFF" } } }""");
        Assert.Equal(new[] { new AddressRange(0x0801, 0x08FF), new AddressRange(0x1000, 0x9FFF) }, r.Result.Areas.Select(a => a.Free));
    }

    // ---------- Zero page ----------

    [Trait("Platform", "c64")]
    [Fact]
    public void Zeropage_lines_replace_the_platforms_free_zero_page()
    {
        var r = Run.Program("""
            var a: u8 @ zp
            var b: u16 @ zp
            var c: u8
            fn main() { a = 1; b = 2; c = 3 }
            """, build: """{ "memory": { "zeropage": [ "$FB..=$FE" ] } }""");
        Assert.Equal(0xFB, r.Address("a"));
        Assert.Equal(0xFC, r.Address("b"));
        Assert.True(r.Address("c") == 0xFE || r.Address("c") > 0x100);   // best effort: the last byte, or normal RAM
        Assert.Equal(3, r.U8("c"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Zero_page_can_be_several_ranges()
    {
        var r = Run.Program("""
            var a: u16 @ zp
            var b: u16 @ zp
            var c: u16 @ zp
            fn main() { a = 1; b = 2; c = 3 }
            """, build: """
            {
                "memory": {
                    "zeropage": [ "$80..=$81", "$FB..=$FE" ]
                }
            }
            """);
        Assert.Equal(new[] { 0x80, 0xFB, 0xFD }, new[] { r.Address("a"), r.Address("b"), r.Address("c") });
        Assert.Equal(3, r.U16("c"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Reserved_memory_is_taken_out_of_the_platforms_zero_page()
    {
        var r = Run.Program("""
            var a: u8 @ zp
            fn main() { a = 1 }
            """, build: """{ "memory": { "reserved": [ "$02..=$8E" ] } }""");
        Assert.Equal(0x8F, r.Address("a"));
    }

    // ---------- Volatile ----------

    private static int IndexReads(string? build, string declaration)
    {
        string source = $$"""
            {{declaration}}
            var src: ptr u8 @ zp
            var dst: ptr u8 @ zp
            fn main() { dst[i] = src[i] }
            """;
        var r = GrousyCompiler.Compile(source, new() { Build = TestTarget.Build(source, Platform.C64, build) });
        return Listing.Instructions(r).Count(i => i is "ldy i" or "lda i");
    }

    [Theory]
    [InlineData(null, "var i: u8 @ $C010", 1)]
    [InlineData("""{ "memory": { "volatile": [ "$C000..=$C0FF" ] } }""", "var i: u8 @ $C010", 2)]
    [InlineData("""{ "memory": { "volatile": [ "$C000..=$C0FF" ] } }""", "var i: u8 @ $C100", 1)]
    [InlineData("""{ "memory": { "regions": { "shared": "$C000..=$C0FF" }, "volatile": [ "$C000..=$C0FF" ] } }""", "var i: u8 @ shared", 2)]   // a region inside a volatile range
    [InlineData("""{ "memory": { "regions": { "shared": "$C000..=$C0FF" } } }""", "var i: u8 @ shared", 1)]
    [InlineData("""{ "memory": { "regions": { "io": "$D000..=$D0FF" } } }""", "var i: u8 @ io", 2)]                                  // a region in the platform's volatile area
    [InlineData("""{ "memory": { "volatile": [ "$C000..=$C0FF" ], "regions": { "r": "$C000..=$C0FF" } } }""", "var i: u8 @ $C010", 2)]   // a volatile range may lie in another kind
    public void A_volatile_line_makes_fixed_address_variables_in_it_volatile(string? build, string declaration, int reads)
    {
        Assert.Equal(reads, IndexReads(build, declaration));
    }

    // ---------- Errors ----------

    [Theory]
    [InlineData("memory { $2000..$2FFF reserved }\nfn main() { }", 1, 15, "A memory range includes its last address. Write first..=last")]
    [InlineData("memory { $2000..=$2FFF weird }\nfn main() { }", 1, 24, "Unknown kind of memory 'weird'. Use program, zeropage, reserved, region, volatile, overlay, bank or chr")]
    [InlineData("memory { $2000..=$2FFF region }\nfn main() { }", 1, 31, "Expected a name after 'region', found '}'")]
    [InlineData("memory { $2000..=$2FFF reserved", 1, 1, "The memory block is not closed with '}'. Add '}' after its last range")]
    [InlineData("fn main() { }", 1, 30, "'NOPE' is not declared. Check the spelling, or declare it", """{ "memory": { "reserved": [ "NOPE..=$2FFF" ] } }""")]
    [InlineData("var v: u8 @ nowhere\nfn main() { }", 1, 13, "'nowhere' is not declared. Check the spelling, or declare it")]
    public void Reports_errors(string source, int line, int column, string expected, string? build = null)
    {
        Expect.Error(source, line, column, expected, build);
    }

    /// <summary>The rows of <see cref="Reports_errors"/> that name a C64 fact (an address, the C64's areas or encoding), so they fail on the other targets (review R8, finding 2).</summary>
    [Trait("Platform", "c64")]
    [Theory]
    [InlineData("fn main() { }", 1, 29, "The range starts at $2000 and ends at $1000, before its start. Write the lower address first", """{ "memory": { "reserved": [ "$2000..=$1000" ] } }""")]
    [InlineData("fn main() { }", 1, 46, "$2800-$37FF (reserved) overlaps $2000-$2FFF (reserved, line 1). Ranges may not overlap, except volatile ones. Move one of them", """{ "memory": { "reserved": [ "$2000..=$2FFF", "$2800..=$37FF" ] } }""")]
    [InlineData("fn main() { }", 1, 45, "$4000-$9FFF (program) overlaps $0801-$4FFF (program, line 1). Ranges may not overlap, except volatile ones. Move one of them", """{ "memory": { "program": [ "$0801..=$4FFF", "$4000..=$9FFF" ] } }""")]
    [InlineData("fn main() { }", 1, 66, "$2000-$2FFF (reserved) overlaps $2000-$2FFF (region a, line 1). Ranges may not overlap, except volatile ones. Move one of them", """{ "memory": { "regions": { "a": "$2000..=$2FFF" }, "reserved": [ "$2000..=$2FFF" ] } }""")]
    [InlineData("fn main() { }", 1, 29, "A zeropage range must lie in $00-$FF; $0100-$01FF does not. Use addresses below $100", """{ "memory": { "zeropage": [ "$100..=$1FF" ] } }""")]
    [InlineData("fn main() { }", 1, 50, "The field 'r' is given twice in this object. Remove one of them", """{ "memory": { "regions": { "r": "$2000..=$20FF", "r": "$3000..=$30FF" } } }""")]
    [InlineData("fn main() { }", 1, 29, "The range $2000..=$10000 is outside memory ($0000-$FFFF). Use addresses in that range", """{ "memory": { "reserved": [ "$2000..=$10000" ] } }""")]
    [InlineData("memory { $2000..=$2FFF reserved }\nmemory { $3000..=$3FFF reserved }\nfn main() { }", 2, 1, "A program has one memory block. Join the two blocks")]
    [InlineData("fn main() { }", 1, 1, "A program with 'main' starts at $0801, where the C64 BASIC line goes, but its first program area begins at $0900. Start the first 'program' line of the memory block at $0801", """{ "memory": { "program": [ "$0900..=$9FFF" ] } }""")]
    [InlineData("fn main() { }", 1, 1, "A program with 'main' starts at $0801, where the C64 BASIC line goes, but its first program area begins at $0900. Move the 'reserved' or 'region' range that covers it", """{ "memory": { "reserved": [ "$0800..=$08FF" ] } }""")]
    [InlineData("fn main() { }", 1, 29, "No program area is left: the reserved and region ranges cover all of $0801-$9FFF. Leave room for the program", """{ "memory": { "reserved": [ "$0800..=$9FFF" ] } }""")]
    [InlineData(Functions, 1, 1, "'f6' needs 14 bytes, and no program area has room for them in one piece (code is never split across areas). Areas: $0801-$0830: 42 of 48 bytes used (startup, main). Make an area larger, or split the code into smaller functions", """{ "memory": { "program": [ "$0801..=$0830" ] } }""")]
    [InlineData("fn main() { }", 1, 1, "The BASIC line and startup code (19 bytes) must be at the start of the first program area, but it does not fit in $0801-$0805. Make the first area larger", """{ "memory": { "program": [ "$0801..=$0805", "$1000..=$1FFF" ] } }""")]
    [InlineData("data first: [u8; 3] @ $0801 = [1, 2, 3]\nfn main() { }", 1, 1, "'first' at $0801-$0803 overlaps the BASIC line and startup code at $0801-$0813, which must be at the start of the first program area. Move the data, or start the program area lower")]
    [InlineData("var a: [u8; 16] @ buf\nvar b: u8 @ $C004\nfn main() { a[4] = 1; b = 2 }", 2, 1, "'b' at $C004 overlaps the variables the compiler placed in region 'buf' at $C000-$C00F. Move 'b', or place it with the region", """{ "memory": { "regions": { "buf": "$C000..=$C0FF" } } }""")]
    [InlineData("var p: ptr u8 = 0\nfn main() { p[0] = 1 }", 1, 1, "Zero page is full: '@ zp' variables, dereferenced pointers and zero-page assembly operands need 2 bytes, 0 are free. Users: p (2). Remove '@ zp' from some of them", """{ "memory": { "program": [ "$0002..=$7FFF" ] } }""")]
    [InlineData("var a: [u8; 200]\nvar b: [u8; 200]\nvar c: [u8; 200]\nvar d: [u8; 200]\nfn main() { a[0] = 1 }", 1, 1, "The variables need 800 bytes, and no program area has room for them in one piece (code is never split across areas). Areas: $0801-$09FF: 59 of 511 bytes used (startup, main). Make an area larger, or split the code into smaller functions", """{ "memory": { "program": [ "$0801..=$09FF" ] } }""")]
    [InlineData("data d: [u8; 16] @ $0801 = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16]\nfn main() { }", 1, 1, "The BASIC line and startup code (19 bytes) must be at the start of the first program area, but it does not fit in $0801-$0810. Make the first area larger", """{ "memory": { "program": [ "$0801..=$0810" ] } }""")]
    [InlineData("var big: [u8; 32] @ small\nfn main() { }", 1, 1, "Region 'small' ($C000-$C00F, 16 bytes) is full: 'big' needs 32 bytes at $C000, 16 are left. Place it elsewhere or make the region larger", """{ "memory": { "regions": { "small": "$C000..=$C00F" } } }""")]
    [InlineData("var v: u8 @ small = 5\nfn main() { }", 1, 21, "A variable in a region cannot have an initial value: the region is not part of the program file. Assign it at the start of main", """{ "memory": { "regions": { "small": "$C000..=$C00F" } } }""")]
    [InlineData("const BUF = $C100\nvar x: u8 @ BUF\nfn main() { x = 1 }", 1, 35, "The region 'BUF' has the name of a constant of the main file (line 1), so '@ BUF' would be ambiguous. Rename the region", """{ "memory": { "regions": { "BUF": "$C000..=$C0FF" } } }""")]
    [InlineData("var x: u8\nfn main() { x = 1 }", 1, 33, "The region 'x' has the name of a variable of the main file (line 1), so '@ x' would be ambiguous. Rename the region", """{ "memory": { "regions": { "x": "$C000..=$C0FF" } } }""")]
    [InlineData("fn main() { }", 1, 36, "The region 'main' has the name of a function of the main file (line 1), so '@ main' would be ambiguous. Rename the region", """{ "memory": { "regions": { "main": "$C000..=$C0FF" } } }""")]
    [InlineData("import c64\nfn main() { }", 1, 35, "The region 'c64' has the name of an imported module, so '@ c64' would be ambiguous. Rename the region", """{ "memory": { "regions": { "c64": "$C000..=$C0FF" } } }""")]
    [InlineData("fn main() { var local: u8 @ r = 0 }", 1, 17, "Only global variables can have a fixed address. Move the variable out of the function", """{ "memory": { "regions": { "r": "$C000..=$C00F" } } }""")]
    [InlineData("data a: [u8; 2] @ $C000 = [1, 2]\nfn main() { }", 1, 1, "'a' at $C000-$C001 is not in a program or reserved area. Program areas: $0801-$9FFF; reserved: none. Add a 'reserved' line for it to the memory block")]
    [InlineData("data a: [u8; 2] @ $2000 = [1, 2]\ndata b: [u8; 1] @ $2001 = [3]\nfn main() { }", 1, 1, "'a' ($2000-$2001) and 'b' ($2001) are placed at overlapping addresses. Move one of them", """{ "memory": { "reserved": [ "$2000..=$2FFF" ] } }""")]
    [InlineData("data a: [u8; 2] @ $2000 = [1, 2]\nvar v: u8 @ $2001\nfn main() { }", 2, 1, "'v' at $2001 overlaps the data 'a' at $2000-$2001. Move one of them", """{ "memory": { "reserved": [ "$2000..=$2FFF" ] } }""")]
    [InlineData("data a: [u8; 2] @ $2FFF = [1, 2]\nfn main() { }", 1, 1, "'a' at $2FFF-$3000 is not in a program or reserved area. Program areas: $0801-$1FFF, $3000-$9FFF; reserved: $2000-$2FFF. Add a 'reserved' line for it to the memory block", """{ "memory": { "reserved": [ "$2000..=$2FFF" ] } }""")]
    [InlineData("data a @ zp = [1, 2]\nfn main() { }", 1, 10, "Data is read-only and lives in the program; '@ zp' is for variables. Remove '@ zp', or make it a var", """{ "memory": { "reserved": [ "$2000..=$2FFF" ] } }""")]
    [InlineData("var a: [u8; 5] @ zp\nfn main() { a[0] = 1 }", 1, 1, "Zero page is full: '@ zp' variables need 5 bytes, 4 are free. Users: a (5). Remove '@ zp' from some of them", """{ "memory": { "zeropage": [ "$FB..=$FE" ] } }""")]
    [InlineData("var a: u16 @ zp\nfn main() { a = 1 }", 1, 1, "'a' (2 bytes) would cross the end of a zero-page range at $FB. Zero-page ranges: $80, $FB-$FE. Join the ranges or reorder the variables", """{ "memory": { "zeropage": [ "$80..=$80", "$FB..=$FE" ] } }""")]
    public void Reports_errors_with_c64_facts(string source, int line, int column, string expected, string? build = null) =>
        Reports_errors(source, line, column, expected, build);

    [Fact]
    public void A_module_cannot_have_a_memory_block()
    {
        var dir = Directory.CreateTempSubdirectory("grousy");
        try
        {
            string main = Path.Combine(dir.FullName, "main.grousy");
            File.WriteAllText(Path.Combine(dir.FullName, "m.grousy"), "memory { $2000..=$2FFF reserved }\n");
            Expect.Error(() => GrousyCompiler.Compile("import m\nfn main() { }", new() { SourcePath = main }), 1, 1, "Only the program's main file may have a memory block, since it describes the whole program; 'm' is a module. Move the block to the main file");
        }
        finally { dir.Delete(recursive: true); }
    }

    [Trait("Platform", "c64")]
    /// <summary>Review code-quality-semantics 3, decision 2026-11-15: a module places declarations in the main file's regions by name.</summary>
    [Fact]
    public void A_module_places_declarations_in_a_region_of_the_main_file()
    {
        var dir = Directory.CreateTempSubdirectory("grousy");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "m.grousy"), """
                noinit var buf: [u8; 16] @ buffers
                var count: u8 @ buffers + 16
                data table: [u8; 3] @ buffers + 32 = [9, 8, 7]
                fn fill() {
                    buf[0] = 7
                    count = table[1]
                }
                """);
            var r = Run.Program("""
                import m
                var out: u8
                var n: u8
                fn main() {
                    m.fill()
                    out = m.buf[0]
                    n = m.count
                }
                """, sourcePath: Path.Combine(dir.FullName, "main.grousy"), build: """{ "memory": { "regions": { "buffers": "$C000..=$CFFF" } } }""");
            Assert.Equal(7, r.U8("out"));
            Assert.Equal(8, r.U8("n"));
            Assert.Equal(0xC000, r.Address("m.buf"));
            Assert.Equal(0xC010, r.Address("m.count"));
            Assert.Equal(0xC020, r.Address("m.table"));
        }
        finally { dir.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("const buffers = $C000\nvar v: u8 @ buffers\nfn touch() { v = 1 }", "constant of this module (line 1)")]
    [InlineData("fn buffers() { }\nvar v: u8 @ buffers\nfn touch() { v = 1 }", "function of this module (line 1)")]
    [InlineData("var v: u8 @ buffers\nvar buffers: u8\nfn touch() { v = 1 }", "variable of this module (line 2)")]
    public void A_region_name_a_module_uses_cannot_be_a_symbol_of_the_module(string module, string expected)
    {
        var dir = Directory.CreateTempSubdirectory("grousy");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "m.grousy"), module + "\n");
            var e = Assert.Throws<CompileError>(() => GrousyCompiler.Compile(
                "import m\nfn main() { m.touch() }", new()
                {
                    SourcePath = Path.Combine(dir.FullName, "main.grousy"),
                    Build = TestTarget.Build("", Platform.C64, """{ "memory": { "regions": { "buffers": "$C000..=$C0FF" } } }"""),
                }));
            Assert.StartsWith("'buffers' is a region of the main file and a ", e.Description);
            Assert.Contains(expected + ", so '@ buffers' would be ambiguous. Rename the ", e.Description);
            Assert.EndsWith("m.grousy", e.Pos.File);
        }
        finally { dir.Delete(recursive: true); }
    }
}
