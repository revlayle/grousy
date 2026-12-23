using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;
using Grousy.Compiler.Server;

namespace Grousy.Compiler.Tests;

/// <summary>
/// <c>grousy lsp</c> (spec 13, M28b), driven by JSON-RPC messages as an editor sends them: open, change, hover,
/// definition, signature help and the outline, on programs of one and several modules, a module no main file
/// imports, a platform folder, and text that does not compile.
/// </summary>
[Trait("EveryOs", "true")]
public sealed partial class LspServerTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("grousy-lsp-");
    private readonly List<JsonObject> _sent = [];
    private LanguageServer _server;
    private int _id;

    public LspServerTests()
    {
        _server = new LanguageServer(m => { lock (_sent) _sent.Add(m); }, GrousyCompiler.DefaultLibraryDirectory, Targets.Catalog);
        Request("initialize", new JsonObject { ["initializationOptions"] = new JsonObject { ["checkDelay"] = -1 } });
        Notify("initialized", []);
    }

    public void Dispose() => _dir.Delete(recursive: true);

    // ---------- Errors and warnings as you type ----------

    private const string Counter = """
        var total: u8

        /// Adds to the total.
        /// @param n how much to add
        /// @returns the new total
        fn add(n: u8) -> u8 {
            total += n
            return total
        }

        fn main() {
            total = add(3)
        }
        """;

    [Fact]
    public void An_error_is_shown_as_you_type_and_cleared_when_fixed()
    {
        string uri = Open("main.grousy", Counter);
        Assert.Empty(Diagnostics(uri));

        Change(uri, Counter.Replace("total = add(3)", "total = add(300)"));
        var d = Assert.Single(Diagnostics(uri));
        Assert.Equal(1, (int)d["severity"]!);
        Assert.StartsWith("E", (string)d["code"]!);
        Assert.Contains("300", (string)d["message"]!);
        Assert.Equal(Range(Counter.Replace("total = add(3)", "total = add(300)"), "300").ToJsonString(), RangeOf(d));

        Change(uri, Counter);
        Assert.Empty(Diagnostics(uri));
    }

    [Fact]
    public void A_warning_has_its_severity_and_fix()
    {
        string source = Counter.Replace("fn main() {", "fn main() {\n    var spare: u8 = 1");
        var d = Assert.Single(Diagnostics(Open("main.grousy", source)));
        Assert.Equal(2, (int)d["severity"]!);
        Assert.StartsWith("W", (string)d["code"]!);
        Assert.StartsWith("Remove it", (string)d["data"]!["suggestion"]!);
        Assert.Equal(Range(source, "spare").ToJsonString(), RangeOf(d));
    }

    [Fact]
    public void A_check_waits_for_the_pause_after_the_last_change()
    {
        var server = new LanguageServer(m => { lock (_sent) _sent.Add(m); }, GrousyCompiler.DefaultLibraryDirectory, Targets.Catalog);
        server.Handle(Message("initialize", new JsonObject { ["initializationOptions"] = new JsonObject { ["checkDelay"] = 50 } }, 1));
        string path = Write("timed.grousy", Counter.Replace("add(3)", "add(300)"));
        server.Handle(Message("textDocument/didOpen", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = Lsp.UriOf(path), ["text"] = File.ReadAllText(path) } }));
        Assert.Empty(Published(Lsp.UriOf(path)));
        var until = DateTime.UtcNow.AddSeconds(20);
        while (Published(Lsp.UriOf(path)).Count == 0 && DateTime.UtcNow < until) Thread.Sleep(10);
        Assert.Single(Published(Lsp.UriOf(path)).Last());
    }

    // ---------- Hover ----------

    [Fact]
    public void Hover_shows_a_functions_signature_and_doc_comment()
    {
        string uri = Open("main.grousy", Counter);
        string hover = Hover(uri, Counter, "add(3)");
        Assert.Contains("fn add(n: u8) -> u8", hover);
        Assert.Contains("Adds to the total.", hover);
        Assert.Contains("how much to add", hover);
        Assert.Contains("the new total", hover);
    }

    [Fact]
    public void Hover_shows_types_values_places_fields_and_parameters()
    {
        const string source = """
            const SPEED = 40
            var border: u8 @ $D020
            var fast: u8 @ zp
            /// An enemy.
            struct Enemy { x: u8, y: u16, hp: u8 }
            var enemies: [Enemy; 4]

            /// Moves one.
            /// @param i which enemy
            fn step(i: u8) {
                var dy: i8 = -1
                enemies[i].y += SPEED
                fast = dy as u8
            }

            fn main() {
                border = 0
                for k in 0..4 { step(k) }
            }
            """;
        string uri = Open("main.grousy", source);
        Assert.Contains("const SPEED = 40 ($28)", Hover(uri, source, "SPEED\n"));
        Assert.Contains("var border: u8 @ $D020", Hover(uri, source, "border = 0"));
        Assert.Contains("var fast: u8 @ zp", Hover(uri, source, "fast = dy"));
        string field = Hover(uri, source, "y += SPEED");
        Assert.Contains("y: u16", field);
        Assert.Contains("offset 1 in struct `Enemy`", field);
        string parameter = Hover(uri, source, "i].y");
        Assert.Contains("i: u8", parameter);
        Assert.Contains("which enemy", parameter);
        Assert.Contains("var dy: i8", Hover(uri, source, "dy as u8"));
        Assert.Contains("k: u8", Hover(uri, source, "k) }"));
        string type = Hover(uri, source, "Enemy; 4");
        Assert.Contains("struct Enemy", type);
        Assert.Contains("An enemy.", type);
    }

    [Fact]
    public void Hover_on_a_library_function_shows_its_doc_comment_and_what_its_use_needs()
    {
        const string source = """
            import c64

            interrupt fn tick() { }

            fn main() {
                c64.set_irq(addr(tick))
            }
            """;
        string uri = Open("main.grousy", source);
        string hover = Hover(uri, source, "set_irq");
        Assert.Contains("fn set_irq(", hover);
        Assert.Contains("'interrupt fn'", hover);
        Assert.Contains("import c64", Hover(uri, source, "c64\n"));
    }

    /// <summary>
    /// The library documents its constants, variables and register fields (decision 2026-12-12), so hover shows their
    /// text on each machine. The Apple II has no register structs: its registers are variables (apple2.kbd).
    /// </summary>
    [Theory]
    [InlineData("c64", "c64.vic.border = c64.BLACK", "BLACK", "Color 0, black.", "vic.", "The VIC-II's registers at $D000", "border", "The border color (0-15).")]
    [InlineData("atari", "atari.gtia.colbk = atari.MODE_TEXT; atari.sdmctl = 0", "MODE_TEXT", "ANTIC mode 2", "sdmctl", "Shadow of antic.dmactl", "colbk", "The background and border color.")]
    [InlineData("apple2", "apple2.invflg = apple2.kbd; var t: u16 = apple2.TEXT", "TEXT", "Text page 1's address.", "invflg", "The mask COUT applies", "kbd", "The keyboard: bit 7 is set")]
    [InlineData("nes", "nes.ppu.mask = nes.BTN_A", "BTN_A", "Button A,", "ppu.", "The PPU's registers at $2000.", "mask", "PPUMASK: what is drawn")]
    public void Hover_shows_the_librarys_text_for_constants_variables_and_registers_on_each_machine(
        string platform, string statement, string constant, string constantDoc, string variable, string variableDoc, string register, string registerDoc)
    {
        WriteProjectFor(platform);
        string source = $$"""
            import {{platform}}

            fn main() {
                {{statement}}
            }
            """;
        string uri = Open("main.grousy", source);
        Assert.Contains(constantDoc, Hover(uri, source, constant));
        Assert.Contains(variableDoc, Hover(uri, source, variable));
        Assert.Contains(registerDoc, Hover(uri, source, register));
    }

    /// <summary>
    /// Every library function documents its parameters and its result (decision 2026-12-12), so hover on a call shows
    /// the <c>@param</c> of an <c>asm fn</c>'s register parameter and of a plain <c>fn</c>'s parameter, and an
    /// <c>@returns</c>, on each machine.
    /// </summary>
    [Theory]
    [InlineData("c64", "import c64", "c64.set_irq(0); c64.print(c64.SCREEN as ptr u8, 0); var k = c64.getin()",
        "set_irq", "`handler` — the address of an `interrupt fn`", "print", "`n` — its length in characters", "getin", "the key's PETSCII code")]
    [InlineData("atari", "import atari\nimport io", "atari.put(0); atari.cursor(0, 0); var f = io.close()",
        "put", "`c` — the ATASCII character", "cursor", "`row` — the row to move to, 0 to 23", "close", "a full disk may show only here")]
    [InlineData("apple2", "import apple2", "var e = apple2.mli(0, 0); apple2.plot(0, 0); var k = apple2.key()",
        "mli", "`command` — the MLI command", "plot", "`x` — the pixel's column, 0 to 279", "key", "or 0 when no key is waiting")]
    [InlineData("nes", "import nes", "var b = nes.pad(1); nes.ppu_fill($2000, 0, 960)",
        "pad", "`n` — the pad: 1 or 2", "ppu_fill", "`value` — the byte written to each", "pad", "1 for pressed")]
    public void Hover_on_a_library_call_shows_its_parameters_and_result_on_each_machine(
        string platform, string imports, string statements, string asmFn, string registerParam, string plainFn, string param, string resultFn, string result)
    {
        WriteProjectFor(platform);
        string source = $$"""
            {{imports}}

            fn main() {
                {{statements}}
            }
            """;
        string uri = Open("main.grousy", source);
        Assert.Contains("*@param* " + registerParam, Hover(uri, source, asmFn + "("));
        Assert.Contains("*@param* " + param, Hover(uri, source, plainFn + "("));
        Assert.Contains("*@returns* — ", Hover(uri, source, resultFn + "("));
        Assert.Contains(result, Hover(uri, source, resultFn + "("));
    }

    // ---------- Go to definition ----------

    [Fact]
    public void Go_to_definition_finds_names_across_modules_and_in_the_library()
    {
        Write("shapes.grousy", """
            /// A point.
            struct Point { x: u8, y: u8 }
            /// How many moved.
            var moved: u8
            const STEP = 2

            /// Moves the point right.
            fn right(p: u8) -> u8 {
                return p + 1
            }
            """);
        const string source = """
            import shapes
            import text

            var p: shapes.Point

            fn main() {
                p.x = shapes.right(p.y)
                text.put(65)
                shapes.moved = shapes.STEP
            }
            """;
        string uri = Open("main.grousy", source);
        var right = Definition(uri, source, "right(p.y)");
        Assert.EndsWith("shapes.grousy", (string)right!["uri"]!);
        Assert.Equal(7, (int)right["range"]!["start"]!["line"]!);
        Assert.Equal(3, (int)right["range"]!["start"]!["character"]!);

        var field = Definition(uri, source, "y)");
        Assert.EndsWith("shapes.grousy", (string)field!["uri"]!);
        Assert.Equal(1, (int)field["range"]!["start"]!["line"]!);

        var module = Definition(uri, source, "shapes\nimport");
        Assert.EndsWith("shapes.grousy", (string)module!["uri"]!);

        var library = Definition(uri, source, "put(65)");
        Assert.EndsWith("text.grousy", (string)library!["uri"]!);
        Assert.StartsWith(Lsp.UriOf(GrousyCompiler.DefaultLibraryDirectory), (string)library["uri"]!);

        var moved = Definition(uri, source, "moved =");
        Assert.EndsWith("shapes.grousy", (string)moved!["uri"]!);
        Assert.Equal(3, (int)moved["range"]!["start"]!["line"]!);
        Assert.Contains("var moved: u8", Hover(uri, source, "moved ="));
        Assert.Contains("How many moved.", Hover(uri, source, "moved ="));
        var step = Definition(uri, source, "STEP");
        Assert.EndsWith("shapes.grousy", (string)step!["uri"]!);
        Assert.Equal(4, (int)step["range"]!["start"]!["line"]!);

        var global = Definition(uri, source, "p.x");
        Assert.Equal(Range(source, "p: shapes.Point", length: 1)["start"]!.ToJsonString(), global!["range"]!["start"]!.ToJsonString());
    }

    [Fact]
    public void Go_to_definition_finds_assembly_labels_and_addr_arguments()
    {
        const string source = """
            var count: u8
            var where: u16

            fn main() {
                where = addr(count)
                asm {
                    ldx #3
                .again:
                    dex
                    bne .again
                }
            }
            """;
        string uri = Open("main.grousy", source);
        Assert.Empty(Diagnostics(uri));
        var label = Definition(uri, source, "again\n    }", offset: 0);
        Assert.Equal(7, (int)label!["range"]!["start"]!["line"]!);
        var address = Definition(uri, source, "count)");
        Assert.Equal(0, (int)address!["range"]!["start"]!["line"]!);
        Assert.Equal(4, (int)address["range"]!["start"]!["character"]!);
    }

    // ---------- Signature help and the outline ----------

    [Fact]
    public void Signature_help_shows_the_current_parameter_and_its_doc()
    {
        const string source = """
            /// Draws a box.
            /// @param w its width
            /// @param h its height
            fn box(w: u8, h: u8) { }

            fn main() {
                box(3, 4)
            }
            """;
        string uri = Open("main.grousy", source);
        var (line, column) = Place(source, "4)");
        var help = Request("textDocument/signatureHelp", At(uri, line, column))!;
        var signature = help["signatures"]![0]!;
        Assert.Equal("box(w: u8, h: u8)", (string)signature["label"]!);
        Assert.Equal(1, (int)help["activeParameter"]!);
        Assert.Equal("its height", (string)signature["parameters"]![1]!["documentation"]!["value"]!);
        Assert.Equal("Draws a box.", (string)signature["documentation"]!["value"]!);
    }

    [Fact]
    public void Hover_and_signature_help_show_that_a_routine_never_returns()
    {
        const string source = """
            /// Goes back to BASIC.
            fn leave(code: u8 using A) -> never @ $E37B
            fn main() {
                leave(4)
            }
            """;
        string uri = Open("main.grousy", source);
        Assert.Contains("fn leave(code: u8 using A) -> never @ $E37B", Hover(uri, source, "leave(4)"));
        var (line, column) = Place(source, "4)");
        var help = Request("textDocument/signatureHelp", At(uri, line, column))!;
        Assert.Equal("leave(code: u8 using A) -> never", (string)help["signatures"]![0]!["label"]!);
    }

    [Fact]
    public void The_outline_lists_the_declarations()
    {
        const string source = """
            const MAX = 3
            data names = "AB"
            var count: u8
            struct Pair { a: u8, b: u8 }
            fn main() { count = MAX }
            """;
        string uri = Open("main.grousy", source);
        var symbols = Request("textDocument/documentSymbol", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri } })!.AsArray();
        Assert.Equal(["MAX", "names", "count", "Pair", "main"], symbols.Select(s => (string)s!["name"]!));
        Assert.Equal([14, 14, 13, 23, 12], symbols.Select(s => (int)s!["kind"]!));
        Assert.Equal(["a", "b"], symbols[3]!["children"]!.AsArray().Select(s => (string)s!["name"]!));
    }

    // ---------- Which program a file belongs to, and its target ----------

    private const string Sized = """
        module sized(N: u16 = 1)

        /// The size.
        const SIZE: u8 = N
        """;

    [Fact]
    public void A_uri_written_as_vs_code_writes_it_finds_the_files_imports()
    {
        // VS Code writes a drive's colon as %3A and the letter small: file:///c%3A/dir/main.grousy.
        Write("sized.grousy", Sized);
        string path = Write("main.grousy", "import sized(N = 3)\nvar s: u8\nfn main() { s = sized.SIZE }\n");
        string uri = System.Text.RegularExpressions.Regex.Replace(Lsp.UriOf(path), "^file:///([A-Za-z]):",
            m => "file:///" + char.ToLowerInvariant(m.Groups[1].Value[0]) + "%3A");
        Notify("textDocument/didOpen", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri, ["languageId"] = "grousy", ["version"] = 1, ["text"] = File.ReadAllText(path) } });
        Assert.Empty(Diagnostics(uri));
        Assert.True(Workspace.SamePath(path, Lsp.PathOf(uri)));
    }

    [Fact]
    public void A_module_is_checked_through_the_main_file_that_imports_it()
    {
        Write("main.grousy", "import sized(N = 300)\nvar s: u8\nfn main() { s = sized.SIZE }\n");
        string uri = Open("sized.grousy", Sized);
        var d = Assert.Single(Diagnostics(uri));
        Assert.Contains("300", (string)d["message"]!);
        Assert.Equal(3, (int)d["range"]!["start"]!["line"]!);
    }

    [Fact]
    public void A_module_no_main_file_imports_is_checked_alone_with_its_parameters_defaults()
    {
        string uri = Open("sized.grousy", Sized);
        Assert.Empty(Diagnostics(uri));
        Assert.Contains("const SIZE: u8 = 1", Hover(uri, Sized, "SIZE"));
        Assert.Null((string?)Status(uri)["main"]);

        string broken = Sized + "\nconst BAD: u8 = 256\n";
        Change(uri, broken);
        Assert.Contains("256", (string)Assert.Single(Diagnostics(uri))["message"]!);
    }

    [Fact]
    public void A_file_in_a_platform_folder_is_checked_for_its_platform()
    {
        WriteProjectFor("nes");
        Write("main.grousy", "import helper\nfn main() { helper.go() }\n");
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "nes"));
        const string source = "fn go() {\n    asm {\n        sed\n    }\n}\n";
        string uri = Open(Path.Combine("nes", "helper.grousy"), source);
        var d = Assert.Single(Diagnostics(uri));
        Assert.Contains("'sed' does nothing on the NES", (string)d["message"]!);
        var status = Status(uri);
        Assert.Equal("nes", (string)status["target"]!);
        Assert.True((bool)status["fixed"]!);
        Assert.EndsWith("main.grousy", (string)status["main"]!);
    }

    [Fact]
    public void A_file_in_a_platform_folder_belongs_to_the_platform_folders_main_file_before_one_above()
    {
        // The shared main file above has no cartridge, so it does not check for the NES (review M28b, finding 1).
        Write("check_helper.grousy", "import helper\nfn main() { helper.go() }\n");
        Write("main.grousy", "import helper\nfn main() { helper.go() }\n");
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "nes"));
        WriteProject("{ \"builds\": { \"nes\": { \"target\": \"nes\", \"main\": \"nes/main.grousy\"" + NromCartridge + " } } }");
        Write(Path.Combine("nes", "main.grousy"), "import helper\nfn main() { helper.go() }\n");
        string uri = Open(Path.Combine("nes", "helper.grousy"), "fn go() { }\n");
        Assert.Empty(Diagnostics(uri));
        var status = Status(uri);
        Assert.Equal("nes", (string)status["target"]!);
        Assert.EndsWith(Path.Combine("nes", "main.grousy"), (string)status["main"]!);
        lock (_sent) Assert.DoesNotContain(_sent, m => (string?)m["method"] == "textDocument/publishDiagnostics" && m["params"]!["diagnostics"]!.AsArray().Count > 0);
    }

    [Fact]
    public void Errors_for_one_target_are_cleared_when_another_is_chosen()
    {
        // Review M28b, finding 2: m.grousy is not open, and its error is the NES's only.
        string m = Lsp.UriOf(Write("m.grousy", "data T = \"hi\"\n"));
        WriteProject("""{ "builds": { "nes": { "target": "nes", "main": "main.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } },"""
            + """ "c64": { "target": "c64", "main": "main.grousy", "output": "main-c64" } } }""");
        string uri = Open("main.grousy", "import m\nfn main() { }\n");
        _server.RunPendingChecks();
        Assert.Contains("E0406", Published(m)[^1].Select(d => (string)d["code"]!));

        Notify("grousy/setTarget", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri }, ["build"] = "c64" });
        Assert.Equal("c64", (string)Status(uri)["target"]!);
        Assert.Empty(Published(m)[^1]);
    }

    // ---------- Text that does not compile ----------

    [Fact]
    public void When_the_text_does_not_check_hover_and_definition_answer_from_the_last_version_that_did()
    {
        string uri = Open("main.grousy", Counter);
        Assert.Empty(Diagnostics(uri));
        string broken = Counter.Replace("total = add(3)", "total = add(3) +");
        Change(uri, broken);
        Assert.NotEmpty(Diagnostics(uri));
        Assert.Contains("fn add(n: u8) -> u8", Hover(uri, broken, "add(3)"));
        Assert.NotNull(Definition(uri, broken, "add(3)"));
    }

    [Fact]
    public void With_an_error_elsewhere_hover_and_definition_answer_from_the_latest_check_first()
    {
        string uri = Open("main.grousy", Counter);
        Assert.Empty(Diagnostics(uri));
        // Review M28b, finding 3: a line inserted above, a new function, and an error elsewhere.
        string edited = "const BAD: u8 = 256\n" + Counter + "\n/// Brand new.\nfn brand_new() { }\n";
        Change(uri, edited);
        Assert.NotEmpty(Diagnostics(uri));
        Assert.Contains("Brand new.", Hover(uri, edited, "brand_new"));
        Assert.Equal(Range(edited, "add(n", 3).ToJsonString(), Definition(uri, edited, "add(3)")!["range"]!.ToJsonString());
    }

    [Fact]
    public void Text_that_never_checked_still_gets_its_errors_and_an_outline()
    {
        const string source = "fn main() {\n    var x: u8 = \n}\nfn helper() { }\n";
        string uri = Open("main.grousy", source);
        Assert.NotEmpty(Diagnostics(uri));
        var symbols = Request("textDocument/documentSymbol", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri } })!.AsArray();
        Assert.Contains("helper", symbols.Select(s => (string)s!["name"]!));
        Assert.Null(Request("textDocument/hover", At(uri, 2, 9)));
    }

    // ---------- The protocol ----------

    [Fact]
    public void An_unknown_request_is_an_error_and_an_unknown_notification_is_ignored()
    {
        Notify("$/somethingNew", []);
        int id = ++_id;
        _server.Handle(Message("textDocument/rename", [], id));
        var response = _sent.Last(m => (int?)m["id"] == id);
        Assert.Equal(-32601, (int)response["error"]!["code"]!);
    }

    [Fact]
    public void The_server_speaks_json_rpc_with_content_length_headers_over_streams()
    {
        using var toServer = new AnonymousPipeServerStream(PipeDirection.Out);
        using var serverIn = new AnonymousPipeClientStream(PipeDirection.In, toServer.ClientSafePipeHandle);
        using var fromServer = new MemoryStream();
        foreach (var m in new[]
        {
            Message("initialize", [], 1),
            Message("shutdown", [], 2),
            Message("exit", []),
        })
        {
            byte[] body = Encoding.UTF8.GetBytes(m.ToJsonString());
            toServer.Write(Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n"));
            toServer.Write(body);
        }
        toServer.Flush();
        Assert.Equal(0, LanguageServer.Run(serverIn, fromServer, GrousyCompiler.DefaultLibraryDirectory, Targets.Catalog));

        fromServer.Position = 0;
        var rpc = new JsonRpc(fromServer, Stream.Null);
        var initialize = rpc.Read()!;
        Assert.Equal(1, (int)initialize["id"]!);
        Assert.True((bool)initialize["result"]!["capabilities"]!["hoverProvider"]!);
        Assert.Equal(["c64", "atari", "apple2", "nes"], initialize["result"]!["capabilities"]!["experimental"]!["targets"]!.AsArray().Select(t => (string)t!));
        var shutdown = rpc.Read()!;
        Assert.Equal(2, (int)shutdown["id"]!);
        Assert.Null(rpc.Read());
    }

    [Fact]
    public void A_message_that_is_not_json_gets_a_parse_error_and_the_server_goes_on()
    {
        using var input = new MemoryStream();
        foreach (string body in new[] { "{not json", "[1]", Message("initialize", [], 1).ToJsonString(), Message("exit", []).ToJsonString() })
        {
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            input.Write(Encoding.ASCII.GetBytes($"Content-Length: {bytes.Length}\r\n\r\n"));
            input.Write(bytes);
        }
        input.Position = 0;
        using var output = new MemoryStream();
        Assert.Equal(0, LanguageServer.Run(input, output, GrousyCompiler.DefaultLibraryDirectory, Targets.Catalog));

        output.Position = 0;
        var rpc = new JsonRpc(output, Stream.Null);
        for (int i = 0; i < 2; i++)
        {
            var error = rpc.Read()!;
            Assert.Null(error["id"]);
            Assert.Equal(-32700, (int)error["error"]!["code"]!);
        }
        Assert.Equal(1, (int)rpc.Read()!["id"]!);
    }

    // ---------- The editor's side ----------

    private string Write(string name, string text)
    {
        text = text.ReplaceLineEndings("\n");
        string path = Path.Combine(_dir.FullName, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>
    /// A module in a platform package's folder (one with a platform.json) is checked against that folder's files, for that
    /// package's platform (decision 2026-12-15, "the library leaves src/"): a package being developed in a project folder,
    /// or this repository's platforms/.
    /// </summary>
    [Fact]
    public void A_module_in_a_package_folder_is_checked_against_that_folders_modules()
    {
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "vic20"));
        Write("vic20/platform.json", """
            { "name": "vic20", "title": "VIC-20", "description": "Commodore VIC-20", "cpu": "nmos6502", "load": "$1001",
              "memory": { "program": [ "$1001..=$1DFF" ], "zeropage": [ "$02..=$8F" ] }, "encoding": "petscii",
              "file": { "writer": "prg", "extension": ".prg" }, "labels": "vice" }
            """);
        Write("vic20/screen.grousy", "const BASE = $1E00\n");
        string uri = Open("vic20/vic.grousy", "import screen\nconst TOP = screen.BASE\n");
        Assert.Empty(Diagnostics(uri));
        // Checked for the package's platform: the C64's module is another platform's.
        Change(uri, "import screen\nimport c64\nconst TOP = screen.BASE\n");
        var d = Assert.Single(Diagnostics(uri));
        Assert.Equal("'c64' is a module for the c64 platform; this program is compiled for vic20. Remove the import, or use a module for vic20", (string)d["message"]!);
    }

    /// <summary>A board's module is checked in a build for its board, as install checks it: here in a copy of the NES's package.</summary>
    [Fact]
    public void A_boards_module_in_a_package_folder_is_checked_in_a_build_for_its_board()
    {
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "nes2"));
        foreach (var file in Directory.GetFiles(Targets.Nes.Folder, "*.grousy")) File.Copy(file, Path.Combine(_dir.FullName, "nes2", Path.GetFileName(file)));
        File.Copy(Targets.Nes.Plugin!.Name, Path.Combine(_dir.FullName, "nes2", Path.GetFileName(Targets.Nes.Plugin.Name)));
        Write("nes2/platform.json", File.ReadAllText(Path.Combine(Targets.Nes.Folder, "platform.json")).Replace("\"name\": \"nes\"", "\"name\": \"nes2\""));
        foreach (string module in new[] { "mmc1", "uxrom", "nes", "bcd" })
            Assert.Empty(Diagnostics(Open($"nes2/{module}.grousy", File.ReadAllText(Path.Combine(Targets.Nes.Folder, module + ".grousy")))));
    }

    /// <summary>
    /// A package's startup file is no module (spec 12.2, "Startup files"): open in the editor, it is checked in a build
    /// that uses it, where its build names have values, not as an import.
    /// </summary>
    [Fact]
    public void A_packages_startup_file_is_checked_as_the_startup_of_a_build()
    {
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "vic20"));
        Write("vic20/platform.json", """
            { "name": "vic20", "title": "VIC-20", "description": "Commodore VIC-20", "cpu": "nmos6502", "load": "$1001",
              "memory": { "program": [ "$1001..=$1DFF" ], "zeropage": [ "$02..=$8F" ] }, "encoding": "petscii",
              "file": { "writer": "prg", "extension": ".prg" }, "labels": "vice", "startup": "startup.grousy" }
            """);
        string uri = Open("vic20/startup.grousy", "asm fn reset() {\n    cld\n    jmp build.setup\n}\n");
        Assert.Empty(Diagnostics(uri));
        Change(uri, "asm fn reset() {\n    cld\n    jmp build.begin\n}\n");
        var d = Assert.Single(Diagnostics(uri));
        Assert.StartsWith("'build.begin' is not a build name", (string)d["message"]!);
    }

    /// <summary>
    /// The server reads the installed platforms again when their folder changes (spec 13, "Platform packages": "the
    /// server reads it at start and when the folders change"): a package installed while it runs can be chosen, its
    /// modules found, and the editor's menu gets the new list of targets; uninstalled, it goes again.
    /// </summary>
    [Fact]
    public void The_server_reads_the_installed_platforms_again_when_they_change()
    {
        string home = Path.Combine(_dir.FullName, "home");
        _server = new LanguageServer(m => { lock (_sent) _sent.Add(m); }, GrousyCompiler.DefaultLibraryDirectory, PlatformCatalog.Installed(home), home);
        Request("initialize", new JsonObject { ["initializationOptions"] = new JsonObject { ["checkDelay"] = -1 } });
        Directory.CreateDirectory(Path.Combine(_dir.FullName, "src"));
        string uri = Open("src/hello.grousy", "import vic\nvar at: u16\nfn main() { at = vic.SCREEN }\n");
        Notify("grousy/setTarget", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri }, ["target"] = "vic20" });
        Assert.NotEmpty(Diagnostics(uri));     // no vic20 yet: checked for the C64, which has no module vic
        Assert.Equal("c64", (string)Status(uri)["target"]!);

        string package = Directory.CreateDirectory(Path.Combine(_dir.FullName, "vic20")).FullName;
        Write("vic20/platform.json", """
            { "name": "vic20", "version": "1.0.0", "title": "VIC-20", "description": "Commodore VIC-20", "cpu": "nmos6502", "load": "$1001",
              "memory": { "program": [ "$1001..=$1DFF" ], "zeropage": [ "$02..=$8F" ] }, "encoding": "petscii",
              "file": { "writer": "prg", "extension": ".prg" }, "labels": "vice" }
            """);
        Write("vic20/vic.grousy", "//! The VIC-20's screen.\n/// The screen's address.\nconst SCREEN = $1E00\n");
        Assert.Equal(0, Tools.Cli.Run(["platform", "install", package], new StringWriter(), new StringWriter(), home));

        _server.RunPendingChecks();
        Assert.Empty(Diagnostics(uri));
        Assert.Equal("vic20", (string)Status(uri)["target"]!);
        Assert.Contains("vic20", TargetsSent()[^1]);

        Assert.Equal(0, Tools.Cli.Run(["platform", "uninstall", "vic20"], new StringWriter(), new StringWriter(), home));
        _server.RunPendingChecks();
        Assert.NotEmpty(Diagnostics(uri));
        Assert.Equal(["c64", "atari", "apple2", "nes"], TargetsSent()[^1]);
    }

    /// <summary>The lists of targets the server sent (<c>grousy/targets</c>), oldest first.</summary>
    private List<List<string>> TargetsSent()
    {
        lock (_sent)
            return _sent.Where(m => (string?)m["method"] == "grousy/targets")
                .Select(m => m["params"]!["targets"]!.AsArray().Select(t => (string)t!).ToList()).ToList();
    }

    private string Open(string name, string text)
    {
        text = text.ReplaceLineEndings("\n");
        string path = Write(name, text);
        string uri = Lsp.UriOf(path);
        Notify("textDocument/didOpen", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri, ["languageId"] = "grousy", ["version"] = 1, ["text"] = text } });
        return uri;
    }

    private void Change(string uri, string text) =>
        Notify("textDocument/didChange", new JsonObject
        {
            ["textDocument"] = new JsonObject { ["uri"] = uri },
            ["contentChanges"] = new JsonArray(new JsonObject { ["text"] = text.ReplaceLineEndings("\n") }),
        });

    /// <summary>The diagnostics the last check published for the file.</summary>
    private List<JsonObject> Diagnostics(string uri)
    {
        _server.RunPendingChecks();
        var all = Published(uri);
        Assert.NotEmpty(all);
        return all[^1];
    }

    private List<List<JsonObject>> Published(string uri)
    {
        lock (_sent)
            return _sent.Where(m => (string?)m["method"] == "textDocument/publishDiagnostics" && (string)m["params"]!["uri"]! == uri)
                .Select(m => m["params"]!["diagnostics"]!.AsArray().Select(d => d!.AsObject()).ToList()).ToList();
    }

    private JsonObject Status(string uri)
    {
        _server.RunPendingChecks();
        lock (_sent) return _sent.Last(m => (string?)m["method"] == "grousy/status" && (string)m["params"]!["uri"]! == uri)["params"]!.AsObject();
    }

    private string Hover(string uri, string source, string at, int offset = 0)
    {
        var (line, column) = Place(source, at, offset);
        var hover = Request("textDocument/hover", At(uri, line, column));
        Assert.True(hover is not null, $"no hover at '{at}'");
        return (string)hover["contents"]!["value"]!;
    }

    private JsonNode? Definition(string uri, string source, string at, int offset = 0)
    {
        _server.RunPendingChecks();
        var (line, column) = Place(source, at, offset);
        return Request("textDocument/definition", At(uri, line, column));
    }

    private static JsonObject At(string uri, int line, int column) => new()
    {
        ["textDocument"] = new JsonObject { ["uri"] = uri },
        ["position"] = new JsonObject { ["line"] = line - 1, ["character"] = column - 1 },
    };

    /// <summary>The line and column (from 1) of the first <paramref name="at"/> in the source, plus <paramref name="offset"/> characters.</summary>
    private static (int Line, int Column) Place(string source, string at, int offset = 0)
    {
        source = source.ReplaceLineEndings("\n");
        int index = source.IndexOf(at, StringComparison.Ordinal);
        Assert.True(index >= 0, $"'{at}' is not in the source");
        index += offset;
        int line = source[..index].Count(c => c == '\n') + 1;
        return (line, index - (source.LastIndexOf('\n', Math.Max(0, index - 1)) + 1) + 1);
    }

    private static JsonObject Range(string source, string at, int length = -1)
    {
        var (line, column) = Place(source, at);
        return new JsonObject
        {
            ["start"] = new JsonObject { ["line"] = line - 1, ["character"] = column - 1 },
            ["end"] = new JsonObject { ["line"] = line - 1, ["character"] = column - 1 + (length < 0 ? at.Length : length) },
        };
    }

    private static string RangeOf(JsonObject d) => d["range"]!.ToJsonString();

    private JsonNode? Request(string method, JsonObject p)
    {
        int id = ++_id;
        _server.Handle(Message(method, p, id));
        JsonObject response;
        lock (_sent) response = _sent.Last(m => (int?)m["id"] == id && m["method"] is null);
        Assert.True(response["error"] is null, response.ToJsonString());
        return response["result"];
    }

    private void Notify(string method, JsonObject p) => _server.Handle(Message(method, p));

    private static JsonObject Message(string method, JsonObject p, int? id = null)
    {
        var m = new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = p };
        if (id is not null) m["id"] = id;
        return m;
    }
}
