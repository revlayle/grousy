namespace Grousy.Compiler.Tests;

/// <summary>The startup code clears an array in zero page with a loop where that is shorter than a store for each byte (V2 fixes 1).</summary>
public class ZeroPageClearTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(40)]
    public void The_array_and_only_the_array_is_zero(int n)
    {
        var r = Run.Program($$"""
            var before: u8 @ zp = 7
            var a: [u8; {{n}}] @ zp
            var after: u8 @ zp = 9
            var sum: u8
            fn main() {
                sum = before + after
                for i in 0..{{n}} { sum += a[i] }
            }
            """);
        Assert.Equal(16, r.U8("sum"));
        Assert.All(Enumerable.Range(0, n), i => Assert.Equal(0, r.U8("a", i)));
        Assert.Equal((7, 9), (r.U8("before"), r.U8("after")));
    }

    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Fact]
    public void Four_bytes_take_a_loop_and_three_a_store_each()
    {
        string Startup(int n) => string.Join("|", Listing.Instructions(Run.Compile($"var a: [u8; {n}] @ zp\nfn main() {{ a[0] = 1 }}\n"), Listing.Startup));
        Assert.StartsWith("cld|lda #$00|sta a|sta a+1|sta a+2|jsr main", Startup(3));
        Assert.StartsWith("cld|lda #$00|ldx #$04|sta a-1,x|dex|bne clear_a|jsr main", Startup(4));
    }
}
