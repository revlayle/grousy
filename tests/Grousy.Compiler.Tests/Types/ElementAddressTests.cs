namespace Grousy.Compiler.Tests;

/// <summary><c>addr()</c> of an element with a constant index, and of its fields (spec 3.4, V2 fixes 4): a constant address.</summary>
public class ElementAddressTests
{
    private const string Types = """
        struct Pos { x: u8, y: u8 }
        struct Ship { x: u8, y: u8, speed: u16, name: [u8; 4], pos: Pos, path: [u16; 2] }

        """;

    /// <summary>Each address, against the array's own plus the element's offset worked out here.</summary>
    [Theory]
    [InlineData("var buf: [u8; 9]", "buf[0]", "ptr u8", 0)]
    [InlineData("var buf: [u8; 9]", "buf[4]", "ptr u8", 4)]
    [InlineData("var buf: [u8; 256]", "buf[255]", "ptr u8", 255)]
    [InlineData("var buf: [i8; 9]", "buf[N - 1]", "ptr i8", 2)]
    [InlineData("var buf: [bool; 9]", "buf[8]", "ptr bool", 8)]
    [InlineData("var buf: [u8; 700]", "buf[4]", "ptr u8", 4)]
    [InlineData("var buf: [u8; 700]", "buf[699]", "ptr u8", 699)]
    [InlineData("data buf: [u8; 4] = [1, 2, 3, 4]", "buf[3]", "ptr u8", 3)]
    [InlineData("linear var buf: [u16; 128]", "buf[127]", "ptr u16", 254)]
    [InlineData("linear var buf: [Ship; 30]", "buf[2]", "ptr Ship", 28)]
    [InlineData("linear var buf: [Ship; 30]", "buf[29]", "ptr Ship", 406)]
    [InlineData("linear var buf: [Ship; 30]", "buf[2].y", "ptr u8", 29)]
    [InlineData("linear var buf: [Ship; 30]", "buf[2].speed", "ptr u16", 30)]
    [InlineData("linear var buf: [Ship; 30]", "buf[2].name", "ptr u8", 32)]
    [InlineData("linear var buf: [Ship; 30]", "buf[2].name[3]", "ptr u8", 35)]
    [InlineData("linear var buf: [Ship; 30]", "buf[2].pos", "ptr Pos", 36)]
    [InlineData("linear var buf: [Ship; 30]", "buf[2].pos.y", "ptr u8", 37)]
    [InlineData("indexed var buf: [Ship; 10]", "buf[2]", "ptr Ship", 28)]
    [InlineData("indexed var buf: [Ship; 10]", "buf[2].y", "ptr u8", 29)]
    [InlineData("var buf: Ship", "buf.name[2]", "ptr u8", 6)]
    public void The_address_of_an_element(string declaration, string place, string type, int offset)
    {
        var r = Run.Program($$"""
            {{Types}}const N = 3
            {{declaration}}
            var p: {{type}}
            var w: u16
            var half: u8
            data table: [ptr u8; 2] = [addr({{place}}) as ptr u8, addr({{place}}) as ptr u8 + 1]
            fn main() {
                p = addr({{place}})
                w = addr({{place}}) as u16
                half = addr({{place}}).hi
            }
            """);
        int expected = r.Address("buf") + offset;
        Assert.Equal(expected, r.U16("p"));
        Assert.Equal(expected, r.U16("w"));
        Assert.Equal(expected >> 8, r.U8("half"));
        Assert.Equal((expected, expected + 1), (r.U8("table") | r.U8("table", 2) << 8, r.U8("table", 1) | r.U8("table", 3) << 8));
    }

    /// <summary>It costs the constant address, as <c>addr(buf) + 4</c> does.</summary>
    [Fact]
    public void It_is_the_code_of_the_array_plus_the_offset()
    {
        string Code(string address) => Listing.Code(Run.Compile($"var buf: [u8; 9]\nvar p: ptr u8\nfn main() {{ p = {address} }}"));
        Assert.Equal(Code("addr(buf) + 4"), Code("addr(buf[4])"));
        Assert.Equal("lda #(buf+4).lo|sta p|lda #(buf+4).hi|sta p+1|rts", Code("addr(buf[4])"));
    }

    /// <summary>A part of a program's own layout of sprite memory, given to an <c>inline fn</c>, is reached with no pointer.</summary>
    [Fact]
    public void A_part_of_a_records_array_given_to_an_inline_function()
    {
        var r = Run.Program("""
            struct Sprite { y: u8, tile: u8, flags: u8, x: u8 }
            linear var oam: [Sprite; 64]
            inline fn row(at: ptr u8, y: u8) {
                at[0] = y
                at[4] = y
            }
            fn main() { row(addr(oam[9].y), 77) }
            """);
        Assert.Equal((77, 77, 0), (r.U8("oam", 36), r.U8("oam", 40), r.U8("oam", 37)));
        Assert.Equal("lda #$4D|sta oam+36|sta oam+40|rts", Listing.Code(r));
    }

    [Theory]
    [InlineData("var b: [u8; 4]\nvar i: u8\nvar p: ptr u8\nfn main() { p = addr(b[i]) }", 4, 24, "This index is known only at run time, so the element's address is not known when the program is built. Write addr(b) + i")]
    [InlineData("var b: [u8; 700]\nvar i: u16\nvar p: ptr u8\nfn main() { p = addr(b[i]) }", 4, 24, "This index is known only at run time, so the element's address is not known when the program is built. Write addr(b) + i")]
    [InlineData("linear var b: [u16; 4]\nvar i: u8\nvar p: ptr u16\nfn main() { p = addr(b[i]) }", 4, 24, "This index is known only at run time, so the element's address is not known when the program is built. Use a constant index, or add the element's offset in bytes to the array's address")]
    [InlineData(Types + "linear var b: [Ship; 4]\nvar i: u8\nvar p: ptr Ship\nfn main() { p = addr(b[i]) }", 6, 24, "This index is known only at run time, so the element's address is not known when the program is built. Use a constant index, or add the element's offset in bytes to the array's address")]
    [InlineData(Types + "linear var b: [Pos; 4]\nvar i: u8\nvar p: ptr u8\nfn main() { p = addr(b[i].y) }", 6, 26, "'b.y' has a variable index, so its address is not known at compile time. Use a constant index, or add the record's offset to the array's address")]
    [InlineData("var b: [u16; 4]\nvar p: ptr u16\nfn main() { p = addr(b[2]) }", 3, 23, "'b' is stored as a table of low bytes and a table of high bytes, so the two bytes of an element have no one address. Declare the array 'linear' to keep them together")]
    [InlineData(Types + "var s: Ship\nvar p: ptr u16\nfn main() { p = addr(s.path[1]) }", 5, 28, "'s.path' is stored as a table of low bytes and a table of high bytes, so the two bytes of an element have no one address. Use addr(s.path) for the table of low bytes")]
    [InlineData(Types + "var b: [Ship; 4]\nvar p: ptr Ship\nfn main() { p = addr(b[2]) }", 5, 23, "'b' is stored as one table per field, so its records have no address. Declare it 'linear var' to store whole records")]
    [InlineData(Types + "var b: [Ship; 4]\nvar p: ptr u8\nfn main() { p = addr(b[2].name[1]) }", 5, 26, "'b.name' is in an array of structs, which is stored as one table per field, so the record has no address. addr() works on fields of struct variables. Declare the array 'linear' to keep each record in one piece")]
    [InlineData("var q: ptr u8\nvar p: ptr u8\nfn main() { p = addr(q[3]) }", 3, 23, "This element is reached through a pointer, so it has no fixed address. Write q + 3")]
    [InlineData("var q: ptr u16\nvar p: ptr u16\nfn main() { p = addr(q[3]) }", 3, 23, "This element is reached through a pointer, so it has no fixed address. Add the element's offset in bytes to the pointer")]
    [InlineData(Types + "var q: ptr Ship\nvar p: ptr u8\nfn main() { p = addr(q.name[1]) }", 5, 23, "'q.name' is reached through a pointer, so it has no fixed address. addr() works on fields of struct variables. Add the field's offset to the pointer: p + offset(T.field)")]
    [InlineData("var b: [u8; 4]\nvar p: ptr u8\nfn main() { p = addr(b[4]) }", 3, 24, "Index 4 is past the end of 'b' (length 4). Use an index below 4")]
    [InlineData("var b: [u8; 700]\nvar p: ptr u8\nfn main() { p = addr(b[700]) }", 3, 24, "Index 700 is past the end of 'b' (length 700). Use an index below 700")]
    [InlineData("var b: u8\nvar p: ptr u8\nfn main() { p = addr(b[0]) }", 3, 23, "Only arrays and pointers can be indexed. Use .lo or .hi for a byte of a 16-bit value")]
    [InlineData("var b: [u8; 4]\nvar p: ptr u16\nfn main() { p = addr(b[1]) }", 3, 17, "Expected ptr u16, found ptr u8. Convert with 'as ptr u16'")]
    public void Reports_errors(string source, int line, int column, string expected) => Expect.Error(source, line, column, expected);
}
