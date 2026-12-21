using System.Text.Json.Nodes;
using Grousy.Compiler.Server;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Completion, the cheap version (spec 13, M28c): names in scope, a module's public names after <c>module.</c> and a
/// struct's fields after <c>name.</c>, from the last version that checked and the tokens before the cursor; nothing
/// after any other expression or inside <c>asm</c>.
/// </summary>
public sealed partial class LspServerTests
{
    private const string Shapes = """
        //! Shapes and how to move them.

        /// A point.
        /// Its two coordinates.
        struct Point { x: u8, y: u8 }
        /// How many moved.
        var moved: u8
        const STEP = 2
        var origin: Point
        private var hidden: u8

        /// Moves the point right.
        /// @param p where it is
        fn right(p: u8) -> u8 {
            hidden += 1
            return p + 1
        }
        """;

    private const string Game = """
        import shapes

        /// The player's place.
        var pos: shapes.Point
        var enemies: [shapes.Point; 4]
        var cursor: ptr shapes.Point
        var total: u8

        /// Steps once.
        /// @param n how far
        fn step(n: u8) -> u8 {
            var before: u8 = n
            for k in 0..4 {
                total += k
            }
            var after: u8 = before
            return after
        }

        fn main() {
            cursor = addr(pos)
            pos.x = step(1)
            enemies[0].y = shapes.right(pos.y)
            total = cursor.x
            total = shapes.origin.y
        }
        """;

    [Fact]
    public void The_server_offers_completion_after_a_dot()
    {
        JsonNode? result = null;
        var server = new LanguageServer(m => { if (m["id"] is not null) result = m["result"]; }, GrousyCompiler.DefaultLibraryDirectory, Targets.Catalog);
        server.Handle(Message("initialize", [], 1));
        Assert.Equal(".", (string)result!["capabilities"]!["completionProvider"]!["triggerCharacters"]![0]!);
    }

    [Fact]
    public void Completion_offers_the_names_in_scope_with_their_types_and_doc_comments()
    {
        Write("shapes.grousy", Shapes);
        string uri = Open("main.grousy", Game);
        var items = Complete(uri, Game, "var after", 0);
        var labels = Labels(items);
        // Parameters, locals declared above, globals, imported modules; not a local declared below or a loop's variable after the loop.
        Assert.Subset(labels.ToHashSet(), new HashSet<string> { "n", "before", "pos", "enemies", "cursor", "total", "step", "main", "shapes" });
        Assert.DoesNotContain("after", labels);
        Assert.DoesNotContain("k", labels);
        Assert.Equal(labels.OrderBy(l => l, StringComparer.Ordinal), labels);

        var step = Item(items, "step");
        Assert.Equal(3, (int)step["kind"]!);
        Assert.Equal("fn step(n: u8) -> u8", (string)step["detail"]!);
        Assert.Equal("Steps once.", (string)step["documentation"]!["value"]!);
        var pos = Item(items, "pos");
        Assert.Equal(6, (int)pos["kind"]!);
        Assert.Equal("var pos: shapes.Point", (string)pos["detail"]!);
        Assert.Equal("The player's place.", (string)pos["documentation"]!["value"]!);
        Assert.Equal("n: u8", (string)Item(items, "n")["detail"]!);
        Assert.Equal("var before: u8", (string)Item(items, "before")["detail"]!);
        var module = Item(items, "shapes");
        Assert.Equal(9, (int)module["kind"]!);
        Assert.Equal("import shapes", (string)module["detail"]!);
        Assert.Equal("Shapes and how to move them.", (string)module["documentation"]!["value"]!);

        // Inside the loop, its variable; at the top level of a function body, the globals.
        Assert.Equal("k: u8", (string)Item(Complete(uri, Game, "total += k", 0), "k")["detail"]!);
        Assert.Contains("total", Labels(Complete(uri, Game, "cursor = addr", 0)));
    }

    [Fact]
    public void Completion_offers_a_modules_public_names_after_its_name()
    {
        Write("shapes.grousy", Shapes);
        string uri = Open("main.grousy", Game);
        var items = Complete(uri, Game, "shapes.right", "shapes.".Length);
        Assert.Equal(["Point", "STEP", "moved", "origin", "right"], Labels(items));
        Assert.Equal("fn right(p: u8) -> u8", (string)Item(items, "right")["detail"]!);
        Assert.Equal("Moves the point right.", (string)Item(items, "right")["documentation"]!["value"]!);
        Assert.Equal(22, (int)Item(items, "Point")["kind"]!);
        Assert.Equal("A point.", (string)Item(items, "Point")["documentation"]!["value"]!);
        Assert.Equal("const STEP = 2", (string)Item(items, "STEP")["detail"]!);
        Assert.Equal(21, (int)Item(items, "STEP")["kind"]!);
        // With part of the name typed, the same list: the editor filters it.
        Assert.Equal(Labels(items), Labels(Complete(uri, Game, "shapes.right", "shapes.ri".Length)));
    }

    [Fact]
    public void Completion_offers_a_structs_fields_after_a_variable_a_pointer_or_a_chain_of_names()
    {
        Write("shapes.grousy", Shapes);
        string uri = Open("main.grousy", Game);
        var items = Complete(uri, Game, "pos.x", "pos.".Length);
        Assert.Equal(["x", "y"], Labels(items));
        Assert.Equal(5, (int)Item(items, "x")["kind"]!);
        Assert.Equal("x: u8", (string)Item(items, "x")["detail"]!);
        Assert.Equal(["x", "y"], Labels(Complete(uri, Game, "cursor.x", "cursor.".Length)));
        // A chain of names: a module's variable.
        Assert.Equal(["x", "y"], Labels(Complete(uri, Game, "shapes.origin.y", "shapes.origin.".Length)));
    }

    [Fact]
    public void Completion_answers_from_the_last_version_that_checked_while_the_text_does_not()
    {
        Write("shapes.grousy", Shapes);
        string uri = Open("main.grousy", Game);
        Assert.Empty(Diagnostics(uri));
        // Half-written lines, before the check and after it found the error.
        // No line end in the pattern: a raw string has the source file's line ends, \r\n on a CRLF checkout.
        string typed = Game.Replace("    total = cursor.x", "    total = cursor.x\n    pos.\n    shapes.");
        Assert.NotEqual(Game, typed);
        Change(uri, typed);
        Assert.Equal(["x", "y"], Labels(Complete(uri, typed, "pos.\n", "pos.".Length)));
        Assert.NotEmpty(Diagnostics(uri));
        Assert.Equal(["x", "y"], Labels(Complete(uri, typed, "pos.\n", "pos.".Length)));
        Assert.Contains("right", Labels(Complete(uri, typed, "shapes.\n", "shapes.".Length)));
    }

    [Fact]
    public void A_local_hides_a_global_of_its_name()
    {
        const string source = """
            var level: u16

            fn main() {
                var level: u8 = 1
                level += 1
            }
            """;
        string uri = Open("main.grousy", source);
        Assert.Equal("var level: u8", (string)Item(Complete(uri, source, "level += 1", 0), "level")["detail"]!);
        Assert.Equal("var level: u16", (string)Item(Complete(uri, source, "fn main", 0), "level")["detail"]!);
    }

    [Theory]
    [InlineData("    enemies[0].")]   // after an index
    [InlineData("    step(1).")]      // after a call
    [InlineData("    pos.x.")]        // after a field that is not a struct
    [InlineData("    lda #")]         // inside asm
    [InlineData("// a com")]          // in a comment
    [InlineData("\"some ")]           // in a string
    [InlineData("\"ab")]              // at the end of a string not closed on its line
    [InlineData("\"a")]               // inside a string not closed on its line
    [InlineData("var ")]              // where a new name is declared
    public void Completion_offers_nothing_where_no_name_fits(string upTo)
    {
        Write("shapes.grousy", Shapes);
        string uri = Open("main.grousy", Game);
        Assert.Empty(Diagnostics(uri));
        string typed = Game.Replace("fn main() {", """
            fn main() {
                asm {
                    lda #1
                }
                // a comment
                var s: [u8; 9] = "some text"
                var u: [u8; 2] = "ab
                enemies[0].
                step(1).
                pos.x.
            """);
        Assert.NotEqual(Game, typed);
        Change(uri, typed);
        Assert.Empty(Complete(uri, typed, upTo, upTo.Length));
        Assert.NotEmpty(Complete(uri, typed, "    enemies[0]", 4));
    }

    [Fact]
    public void Completion_offers_fields_after_a_pointer_parameter_and_struct_data_and_nothing_in_an_asm_fn()
    {
        const string source = """
            struct Point { x: u8, y: u8 }
            data ORIGIN = Point { x = 1, y = 2 }
            var total: u8

            fn move(p: ptr Point) {
                total = p.x
                total = ORIGIN.y
            }

            asm fn fill(value: u8 using A) {
                lda #1
                rts
            }

            fn main() {
                move(addr(ORIGIN))
                fill(total)
            }
            """;
        string uri = Open("main.grousy", source);
        Assert.Empty(Diagnostics(uri));
        Assert.Equal(["x", "y"], Labels(Complete(uri, source, "p.x", "p.".Length)));
        Assert.Equal(["x", "y"], Labels(Complete(uri, source, "ORIGIN.y", "ORIGIN.".Length)));
        Assert.Empty(Complete(uri, source, "lda #1", "lda #".Length));
        Assert.Empty(Complete(uri, source, "    rts", 4));
    }

    private JsonArray Complete(string uri, string source, string at, int offset)
    {
        var (line, column) = Place(source, at, offset);
        var result = Request("textDocument/completion", At(uri, line, column));
        return result!.AsArray();
    }

    private static List<string> Labels(JsonArray items) => [.. items.Select(i => (string)i!["label"]!)];

    private static JsonObject Item(JsonArray items, string label) =>
        items.Select(i => i!.AsObject()).FirstOrDefault(i => (string)i["label"]! == label) ?? throw new Xunit.Sdk.XunitException($"no item '{label}' in {items.ToJsonString()}");
}
