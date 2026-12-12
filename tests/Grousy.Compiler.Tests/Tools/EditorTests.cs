using System.Text.Json;
using System.Xml.Linq;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The VS Code extension (spec 13, M28b, <c>editors/vscode/</c>): what in it must agree with the compiler. Its
/// TypeScript is checked by hand in VS Code; these check its data.
/// </summary>
public class EditorTests
{
    private static readonly string Root = Path.GetDirectoryName(ValidationTests.FindRepositoryFolder("src"))!;
    private static readonly string Extension = Path.Combine(Root, "editors", "vscode");

    private static JsonElement Package() => JsonDocument.Parse(File.ReadAllText(Path.Combine(Extension, "package.json"))).RootElement;

    [Fact]
    public void The_extensions_version_is_the_compilers()
    {
        string version = XDocument.Load(Path.Combine(Root, "src", "Directory.Build.props")).Descendants("Version").Single().Value;
        Assert.Equal(version, Package().GetProperty("version").GetString());
    }

    [Fact]
    public void The_target_setting_lists_every_platform()
    {
        var target = Package().GetProperty("contributes").GetProperty("configuration").GetProperty("properties").GetProperty("grousy.target");
        var names = target.GetProperty("enum").EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString());
        Assert.Equal(Platform.All.Select(p => p.Name), names);
    }

    /// <summary>Each keyword, and each word that is a keyword only in its place (<c>memory</c>, <c>step</c>, <c>default target</c>), is coloured.</summary>
    [Fact]
    public void The_grammar_colours_every_keyword()
    {
        string grammar = File.ReadAllText(Path.Combine(Extension, "syntaxes", "grousy.tmLanguage.json"));
        JsonDocument.Parse(grammar);
        var keywords = Enum.GetValues<TokenKind>().Where(Lexer.IsKeyword).Select(k => k.ToString().ToLowerInvariant())
            .Concat(typeof(Word).GetFields().Where(f => f.IsLiteral && (string)f.GetRawConstantValue()! != Word.Discard).Select(f => (string)f.GetRawConstantValue()!));
        Assert.DoesNotContain(keywords, k => !System.Text.RegularExpressions.Regex.IsMatch(grammar, $@"[(|]{k}[|)]"));
    }

    /// <summary>A string or character starts at its opening quote, with or without an encoding before it.</summary>
    [Theory]
    [InlineData("t[7] = '0' + x", 7, "")]
    [InlineData("data T = \"hi\"", 9, "")]
    [InlineData("c = screen'A'", 4, "screen")]
    [InlineData("data T = hudfont.hud\"SCORE\"", 9, "hudfont.hud")]
    public void The_grammar_starts_a_string_at_its_opening_quote(string line, int start, string encoding)
    {
        var grammar = JsonDocument.Parse(File.ReadAllText(Path.Combine(Extension, "syntaxes", "grousy.tmLanguage.json"))).RootElement;
        var matches = grammar.GetProperty("repository").GetProperty("strings").GetProperty("patterns").EnumerateArray()
            .Select(p => System.Text.RegularExpressions.Regex.Match(line, p.GetProperty("begin").GetString()!)).Where(m => m.Success);
        var first = matches.MinBy(m => m.Index)!;
        Assert.Equal(start, first.Index);
        Assert.Equal(encoding, first.Groups[1].Value);
    }

    [Fact]
    public void The_release_workflow_builds_the_vsix_and_attaches_it()
    {
        string workflow = File.ReadAllText(Path.Combine(Root, ".github", "workflows", "release.yml"));
        Assert.Contains("cd editors/vscode", workflow);
        Assert.Contains("npx vsce package", workflow);
        Assert.Contains("dist/*.zip dist/*.vsix --draft", workflow);
        Assert.Contains("\"$g\" lsp", workflow);
    }
}
