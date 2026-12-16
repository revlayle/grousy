namespace Grousy.Compiler.Tests;

/// <summary>The built-in platforms (<see cref="PlatformCatalog.BuiltIn"/>), by name, for tests that name one.</summary>
public static class Targets
{
    public static PlatformCatalog Catalog => PlatformCatalog.BuiltIn;
    public static Platform C64 => Catalog.ByName("c64")!;
    public static Platform Atari => Catalog.ByName("atari")!;
    public static Platform Apple2 => Catalog.ByName("apple2")!;
    public static Platform Nes => Catalog.ByName("nes")!;
    public static IReadOnlyList<Platform> All => Catalog.All;
    public static Platform? ByName(string name) => Catalog.ByName(name);
    public static string Choices => Catalog.Choices;
    public static Platform Default => Catalog.Default;
}
