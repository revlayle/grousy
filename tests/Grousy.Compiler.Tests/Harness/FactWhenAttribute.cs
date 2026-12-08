namespace Grousy.Compiler.Tests;

/// <summary>
/// A fact that runs only when an environment variable is "1", such as <c>GROUSY_COMPARE</c>; otherwise it is
/// reported as skipped, with the reason, instead of passing without doing anything (review code-quality-tests 14).
/// </summary>
public sealed class FactWhenAttribute : FactAttribute
{
    public FactWhenAttribute(string variable, string what)
    {
        if (Environment.GetEnvironmentVariable(variable) != "1") Skip = $"Runs with {variable}=1: {what}";
    }
}

/// <summary>A theory that runs only when an environment variable is "1", as <see cref="FactWhenAttribute"/>.</summary>
public sealed class TheoryWhenAttribute : TheoryAttribute
{
    public TheoryWhenAttribute(string variable, string what)
    {
        if (Environment.GetEnvironmentVariable(variable) != "1") Skip = $"Runs with {variable}=1: {what}";
    }
}
