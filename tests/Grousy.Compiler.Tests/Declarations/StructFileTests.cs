namespace Grousy.Compiler.Tests;

/// <summary><c>include_bytes</c> into a struct and a <c>linear</c> array of structs, byte for byte (spec 4.1, Game fixes 1).</summary>
public class StructFileTests : TempFolderTest
{
    /// <summary>14 bytes: a gap at 3 and 4, a nested struct, and an array of 16-bit values split inside the record.</summary>
    private const string Structs = """
        struct Point { x: u8, y: i8 }
        struct Head { id: u8, map: u16, count: i16 @ 5, at: Point, on: bool, pts: [u16; 2], last: u8 @ 15 }

        """;

    private static readonly byte[] Record = [7, 0x34, 0x12, 0xAA, 0xBB, 0xFE, 0xFF, 40, 0x80, 1, 0x11, 0x22, 0x33, 0x44, 0xCC, 99];

    private string Write(string name, params byte[] bytes)
    {
        File.WriteAllBytes(Path.Combine(_dir.FullName, name), bytes);
        return Path.Combine(_dir.FullName, "main.grousy");
    }

    /// <summary>Record k: the 16 bytes with the first one changed.</summary>
    private static byte[] Records(int n) => [.. Enumerable.Range(0, n).SelectMany(k => Record.Select((b, i) => i == 0 ? (byte)(k * 3 + 1) : i == 1 ? (byte)(b + k) : b))];

    [Theory]
    [InlineData("data")]
    [InlineData("var")]
    public void A_struct_is_the_file_byte_for_byte(string kind)
    {
        var r = Run.Program(Structs + $$"""
            {{kind}} head: Head = include_bytes("head.bin")
            var id: u8
            var map: u16
            var count: i16
            var y: i8
            var on: bool
            var p0: u16
            var p1: u16
            var last: u8
            var through: u8
            var hp: ptr Head @ zp
            fn main() {
                id = head.id
                map = head.map
                count = head.count
                y = head.at.y
                on = head.on
                p0 = head.pts[0]
                p1 = head.pts[1]
                last = head.last
                hp = addr(head)
                through = hp.last
            }
            """, sourcePath: Write("head.bin", Record));
        Assert.Equal((7, 0x1234, -2, -128, 1), (r.U8("id"), r.U16("map"), r.I16("count"), r.I8("y"), r.U8("on")));
        Assert.Equal((0x3311, 0x4422, 99, 99), (r.U16("p0"), r.U16("p1"), r.U8("last"), r.U8("through")));
        Assert.Equal(Record, r.Ram.Bytes.AsSpan(r.Address("head"), Record.Length).ToArray());
    }

    [Theory]
    [InlineData("linear data", "5")]
    [InlineData("linear data", "_")]
    [InlineData("linear var", "_")]
    [InlineData("indexed var", "5")]
    public void An_array_of_whole_records_is_the_file(string kind, string length)
    {
        var r = Run.Program(Structs + $$"""
            {{kind}} heads: [Head; {{length}}] = include_bytes("heads.bin")
            var n: u8
            var ids: [u8; 5]
            var maps: [u16; 5]
            var third: u16
            var h: ptr Head @ zp
            fn main() {
                n = len(heads)
                third = heads[2].pts[1]
                h = addr(heads)
                for i in 0..5 {
                    ids[i] = h.id
                    maps[i] = h.map
                    h = h + sizeof(Head)
                }
            }
            """, sourcePath: Write("heads.bin", Records(5)));
        Assert.Equal((5, 0x4422), (r.U8("n"), r.U16("third")));
        for (int i = 0; i < 5; i++) Assert.Equal((i * 3 + 1, 0x1234 + i), (r.U8("ids", i), r.U16At("maps", i, 5)));
        Assert.Equal(Records(5), r.Ram.Bytes.AsSpan(r.Address("heads"), 80).ToArray());
    }

    [Fact]
    public void An_array_longer_than_a_page_and_a_placed_struct()
    {
        Write("heads.bin", Records(40));
        var r = Run.Program(Structs + """
            linear data heads: [Head; _] @ align(256) = include_bytes("heads.bin")
            data head: Head = include_bytes("head.bin")
            var n: u8
            var a: u8
            fn main() { n = len(heads); a = heads[39].id + head.id }
            """, sourcePath: Write("head.bin", Record));
        Assert.Equal((40, 39 * 3 + 1 + 7), (r.U8("n"), r.U8("a")));
        Assert.Equal(0, r.Address("heads") & 0xFF);
    }

    /// <summary>A const fn reads the fields as it does those of a struct literal.</summary>
    [Fact]
    public void A_const_fn_reads_the_fields()
    {
        Write("heads.bin", Records(5));
        var r = Run.Program(Structs + """
            linear data heads: [Head; _] = include_bytes("heads.bin")
            data head: Head = include_bytes("head.bin")
            const fn sums() -> [int; _] {
                var out = repeat(0, 6)
                for i in 0..5 { out[i] = heads[i].map + heads[i].pts[1] + heads[i].count + heads[i].at.y }
                if head.on { out[5] = head.last }
                return out
            }
            data SUMS: [u16; 6] = sums()
            const fn last_of_head() -> int { return head.last }
            const LAST = last_of_head()
            assert LAST == 99, "head.bin"
            var x: u16
            var y: u16
            fn main() { x = SUMS[4]; y = SUMS[5] }
            """, sourcePath: Write("head.bin", Record));
        Assert.Equal((0x1234 + 4 + 0x4422 - 2 - 128, 99), (r.U16("x"), r.U16("y")));
    }

    [Theory]
    [InlineData("data d: Two = include_bytes(\"three.bin\")", 29, "'three.bin' has 3 bytes, but 'd' is Two, 2 bytes. Use a file of 2 bytes")]
    [InlineData("var d: Two = include_bytes(\"one.bin\")", 28, "'one.bin' has 1 byte, but 'd' is Two, 2 bytes. Use a file of 2 bytes")]
    [InlineData("linear data d: [Two; 4] = include_bytes(\"six.bin\")", 41, "'six.bin' has 6 bytes, but 'd' is [Two; 4], 8 bytes (4 records of 2). Change the length to 3, or write '_' to take it from the file")]
    [InlineData("linear data d: [Two; 4] = include_bytes(\"three.bin\")", 41, "'three.bin' has 3 bytes, but 'd' is [Two; 4], 8 bytes (4 records of 2). Use a file of 8 bytes")]
    [InlineData("linear data d: [Two; _] = include_bytes(\"three.bin\")", 41, "'three.bin' has 3 bytes, which is not a whole number of Two records of 2 bytes. Use a file whose size is a multiple of 2")]
    [InlineData("data d: [Two; 3] = include_bytes(\"six.bin\")", 20, "'d' is stored as one table for each byte of a Two, so a file of whole records does not match it. Declare it with 'linear data d'")]
    [InlineData("var d: [Two; _] = include_bytes(\"six.bin\")", 19, "'d' is stored as one table for each byte of a Two, so a file of whole records does not match it. Declare it with 'linear var d'")]
    [InlineData("data d: Two = petscii\"AB\"", 15, "This value is a [u8; 2] array, but 'd' is Two. Change the type to [u8; 2]")]
    [InlineData("linear data d: [u16; 3] = include_bytes(\"six.bin\")", 27, "This value is a [u8; 6] array, but 'd' is [u16; 3]. Change the type to [u8; 6]")]
    public void Reports_errors(string declaration, int column, string message)
    {
        Write("one.bin", 1); Write("three.bin", 1, 2, 3); Write("six.bin", 1, 2, 3, 4, 5, 6);
        Expect.Error(() => Run.Compile("struct Two { a: u8, b: u8 }\n" + declaration + "\nfn main() { }", sourcePath: Path.Combine(_dir.FullName, "main.grousy")), 2, column, message);
    }
}
