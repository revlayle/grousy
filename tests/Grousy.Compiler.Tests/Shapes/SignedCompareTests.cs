namespace Grousy.Compiler.Tests;

/// <summary>
/// An <c>i8</c> compared with a constant (spec 11, V2 fixes 1): <c>lda a / eor #$80 / cmp #(K ^ $80)</c>, one unsigned
/// compare, in place of the subtraction and its overflow test.
/// </summary>
public class SignedCompareTests
{
    [Theory]
    [InlineData("<")]
    [InlineData(">=")]
    [InlineData("<=")]
    [InlineData(">")]
    public void Every_value_against_every_constant(string op)
    {
        // 32 constants to a program; each function returns how many values pass, and a sum that says which.
        var programs = Enumerable.Range(0, 8).Select(part => Enumerable.Range(-128 + 32 * part, 32).ToList());
        Assert.All(programs, constants =>
        {
            var source = new System.Text.StringBuilder("var passed: [u8; 32]\nvar sums: [u8; 32]\nvar v: i8\n");
            source.Append("fn main() {\n    for i in 0..=255 {\n        v = i as i8\n");
            for (int k = 0; k < 32; k++) source.Append($"        if v {op} {constants[k]} {{ passed[{k}] += 1\n            sums[{k}] ^= i }}\n");
            source.Append("    }\n}\n");
            var r = Run.Program(source.ToString());
            for (int k = 0; k < 32; k++)
            {
                var values = Enumerable.Range(0, 256).Where(i => (sbyte)i is var s && op switch { "<" => s < constants[k], ">=" => s >= constants[k], "<=" => s <= constants[k], _ => s > constants[k] }).ToList();
                Assert.Equal((constants[k], values.Count & 0xFF, values.Aggregate(0, (a, b) => a ^ b)), (constants[k], r.U8("passed", k), r.U8("sums", k)));
            }
        });
    }

    [Theory]
    [InlineData("v < 5", "lda v|eor #$80|cmp #$85|bcs main.endif0")]
    [InlineData("v >= -3", "lda v|eor #$80|cmp #$7D|bcc main.endif0")]
    [InlineData("v <= 5", "lda v|eor #$80|cmp #$86|bcs main.endif0")]
    [InlineData("v > -128", "lda v|eor #$80|cmp #$01|bcc main.endif0")]
    [InlineData("5 > v", "lda v|eor #$80|cmp #$85|bcs main.endif0")]
    [InlineData("-3 <= v", "lda v|eor #$80|cmp #$7D|bcc main.endif0")]
    public void The_shape(string condition, string code)
    {
        var r = Run.Program($"var v: i8 = 1\nvar r: u8\nfn main() {{\n    if {condition} {{ r = 1 }}\n}}\n");
        Assert.StartsWith(code, Listing.Code(r));
    }

    [Theory]
    [InlineData("v < 0", "lda v|bpl main.endif0")]
    [InlineData("v > -1", "lda v|bmi main.endif0")]
    [InlineData("v < w", "lda v|sec|sbc w|bvc main.v1|eor #$80|bpl main.endif0")]
    public void A_sign_test_and_a_compare_of_two_variables_keep_their_code(string condition, string code)
    {
        var r = Run.Program($"var v: i8 = 1\nvar w: i8 = 2\nvar r: u8\nfn main() {{\n    if {condition} {{ r = 1 }}\n}}\n");
        Assert.StartsWith(code, Listing.Code(r));
    }
}
