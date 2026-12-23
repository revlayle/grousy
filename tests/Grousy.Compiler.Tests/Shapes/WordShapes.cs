namespace Grousy.Compiler.Tests;

/// <summary>
/// Checks a statement on two <c>u16</c>s <c>a</c> and <c>b</c>, a <c>u8</c> <c>c</c> and a <c>u8</c> <c>e</c> against C#, for 64
/// combinations of edge values, for the tests of the 16-bit code shapes.
/// </summary>
internal static class WordShapes
{
    private static readonly int[] Words = [0, 1, 0x00FF, 0x0100, 0x7FFF, 0x8000, 0xA5C3, 0xFFFF];

    internal static int A(int n) => Words[n & 7];
    internal static int B(int n) => Words[n >> 3];
    internal static int C(int n) => (n * 37 + (n >> 3)) & 0xFF;
    internal static int E(int n) => (255 - n * 5) & 0xFF;

    /// <param name="dest">The variable the statement stores into: <c>t</c>, or one of the operands, <c>a</c> or <c>b</c>.</param>
    /// <param name="expression">What is stored, from a, b, c and e; functions <c>f()</c> (counts in <c>calls</c>, returns c) may be used.</param>
    /// <param name="expected">The value for a, b, c and e, its low 16 bits.</param>
    /// <param name="signed">a, b and t are <c>i16</c>.</param>
    public static Run Check(string dest, string expression, Func<int, int, int, int, int> expected, bool signed = false, string? compound = null)
    {
        string word = signed ? "i16" : "u16";
        string Value(int v) => signed ? ((short)v).ToString() : v.ToString();
        var r = Run.Program($$"""
            data AS: [{{word}}; 8] = [{{string.Join(", ", Words.Select(Value))}}]
            var r: [{{word}}; 64]
            var t: {{word}} = 3
            var a: {{word}}
            var b: {{word}}
            var c: u8
            var e: u8
            var calls: u8
            fn f() -> u8 {
                calls += 1
                return c
            }
            fn go() {
                {{(compound is null ? $"{dest} = {expression}" : $"{dest} {compound} {expression}")}}
            }
            fn main() {
                c = 0
                e = 255
                for n in 0..64 {
                    a = AS[n & 7]
                    b = AS[n >> 3]
                    c = n + (n << 2) + (n << 5) + (n >> 3)
                    go()
                    r[n] = {{dest}}
                    e -= 5
                }
                calls += f() - c
            }
            """, sourcePath: null);
        for (int n = 0; n < 64; n++)
        {
            int want = expected(A(n), B(n), C(n), E(n)) & 0xFFFF, got = r.U16At("r", n, 64);
            Assert.True(want == got, $"{dest} {compound ?? "="} {expression}: a={A(n):X4} b={B(n):X4} c={C(n):X2} e={E(n):X2} gives {got:X4}, not {want:X4}\n{Listing.Code(r, "go")}");
        }
        return r;
    }
}
