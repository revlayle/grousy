namespace Grousy.Compiler.Tests;

/// <summary>A <c>for</c> loop with constant bounds that runs once: its body, with the counter set (spec 11).</summary>
public class OnePassLoopTests
{
    /// <summary>The counter's register is its own through the body: another index takes the other one, or saves it.</summary>
    [Theory]
    [InlineData("0..1", "", 0)]
    [InlineData("0..1", " using X", 0)]
    [InlineData("0..1", " using Y", 0)]
    [InlineData("5..=5", "", 5)]
    [InlineData("3..0 step -3", "", 3)]
    public void Another_index_leaves_the_counter_alone(string range, string register, int at)
    {
        var r = Run.Program($$"""
            var bytes: [u8; 16]
            var out: u8
            var k: u8 = 200
            fn main() {
                bytes[8] = 7
                for i in {{range}}{{register}} {
                    out = bytes[k & 15]
                    bytes[i] += 9
                    out += bytes[k & 15]
                    bytes[i] += i
                }
                k = 8
            }
            """);
        for (int i = 0; i < 16; i++) Assert.Equal((i, (i == at ? 9 + at : 0) + (i == 8 ? 7 : 0)), (i, r.U8("bytes", i)));
        Assert.Equal(14, r.U8("out"));
    }
}
