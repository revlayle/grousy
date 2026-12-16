using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>Modules and imports (spec 2.2): <c>import name</c>, qualified names, lookup, platform modules.</summary>
[Trait("EveryOs", "true")]
public sealed class ModuleTests : TempFolderTest
{
    /// <summary>A temporary folder for the program's files, with a library folder inside it.</summary>
    private string Lib => Path.Combine(_dir.FullName, "lib");
    private string Src => Path.Combine(_dir.FullName, "src");

    public ModuleTests()
    {
        Directory.CreateDirectory(Lib);
        Directory.CreateDirectory(Src);
    }

    private void Write(string folder, string name, string text)
    {
        var path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>The platforms with their packages in the library folder (<c>lib/c64/</c>), so a test writes a platform's modules there.</summary>
    private PlatformCatalog Catalog => _catalog ??= Targets.In(Lib);
    private PlatformCatalog? _catalog;

    private Run RunMain(string source, string? build = null) =>
        Run.Program(source, sourcePath: Path.Combine(Src, "main.grousy"), libraryDirectory: Lib, build: build, platform: Catalog.ByName(TestTarget.Default.Name));

    private CompileResult CompileMain(string source, Platform? platform = null) =>
        GrousyCompiler.Compile(source, new() { Platform = Catalog.ByName((platform ?? TestTarget.Default).Name), Platforms = Catalog, SourcePath = Path.Combine(Src, "main.grousy"), LibraryDirectory = Lib });

    private const string Util = """
        const LIMIT = 200
        var counter: u8
        data table: [u8; 4] = [10, 20, 30, 40]

        fn add(a: u8, b: u8) -> u8 { return clamp(a + b) }
        fn clamp(v: u8) -> u8 {
            if v > LIMIT { return LIMIT }
            return v
        }
        fn bump() { counter += 1 }
        asm fn twice(v: u8 using A) -> u8 {
            asl
        }
        """;

    [Trait("Platform", "c64")]
    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_program_in_several_files()
    {
        Write(Src, "util.grousy", Util);
        var r = RunMain("""
            import util
            var a: u8
            var b: u8
            var c: u8
            var d: u8
            var e: u8
            fn main() {
                a = util.add(5, 6)
                b = util.add(150, 100)
                for i in 0..3 { util.bump() }
                c = util.counter
                d = util.table[2] + util.LIMIT
                e = util.twice(21)
                asm {
                    jsr util.bump
                    lda util.counter
                    sta util.counter
                }
            }
            """);
        Assert.Equal(11, r.U8("a"));
        Assert.Equal(200, r.U8("b"));
        Assert.Equal(3, r.U8("c"));
        Assert.Equal((30 + 200) & 0xFF, r.U8("d"));
        Assert.Equal(42, r.U8("e"));
        Assert.Equal(4, r.U8("util.counter"));
        Assert.Contains("jsr util.add", Listing.Instructions(r));
        // VICE labels keep the dots, so a module name and a similar main-file name do not clash.
        Assert.Contains($"al C:{r.Address("util.counter"):x4} .util.counter{Environment.NewLine}", r.Result.Labels);
    }

    [Fact]
    public void Names_in_different_modules_do_not_clash()
    {
        Write(Src, "left.grousy", "var x: u8\nfn init() { x = 1 }\nfn get() -> u8 { return x }");
        Write(Src, "right.grousy", "var x: u8\nfn init() { x = 2 }\nfn get() -> u8 { return x }");
        var r = RunMain("""
            import left
            import right
            var x: u8
            var l: u8
            var rr: u8
            fn init() { x = 3 }
            fn main() {
                left.init()
                right.init()
                init()
                l = left.get()
                rr = right.get()
            }
            """);
        Assert.Equal(1, r.U8("left.x"));
        Assert.Equal(2, r.U8("right.x"));
        Assert.Equal(3, r.U8("x"));
        Assert.Equal(1, r.U8("l"));
        Assert.Equal(2, r.U8("rr"));
    }

    [Fact]
    public void A_module_is_loaded_once_and_modules_may_import_each_other()
    {
        Write(Src, "shared.grousy", "var total: u8\nconst STEP = 5");
        Write(Src, "ping.grousy", "import shared\nimport pong\nfn hit(n: u8) { shared.total += shared.STEP\n if n > 0 { pong.hit(n - 1) } }");
        Write(Src, "pong.grousy", "import shared\nfn hit(n: u8) { shared.total += 1 }");
        var r = RunMain("""
            import shared
            import ping
            var t: u8
            fn main() {
                ping.hit(1)
                shared.total += 100
                t = shared.total
            }
            """);
        Assert.Equal(106, r.U8("t"));
        Assert.Single(r.Result.Symbols.Keys, k => k == "shared.total");
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Constants_of_an_imported_module_can_be_used_in_declarations()
    {
        Write(Src, "sizes.grousy", "const N = 3\nconst BASE = $C000");
        var r = RunMain("""
            import sizes
            const LAST = sizes.N - 1
            var buf: [u8; sizes.N]
            var hw: u8 @ sizes.BASE + 1
            fn main() {
                buf[LAST] = 7
                hw = 9
            }
            """);
        Assert.Equal(7, r.U8("buf", 2));
        Assert.Equal(9, r.Ram.Bytes[0xC001]);
    }

    [Fact]
    public void Modules_come_from_the_library_and_the_source_folder()
    {
        // A file in both is an error (A_program_module_with_a_library_module_name_is_an_error).
        Write(Lib, "pick.grousy", "const WHO = 1");
        Write(Src, "mine.grousy", "const WHO = 3");
        var r = RunMain("""
            import pick
            import mine
            var a: u8
            var b: u8
            fn main() {
                a = pick.WHO
                b = mine.WHO
            }
            """);
        Assert.Equal(1, r.U8("a"));
        Assert.Equal(3, r.U8("b"));
    }

    [Fact]
    public void A_library_module_imports_user_modules_next_to_itself()
    {
        Write(Lib, "outer.grousy", "import inner\nconst V = inner.V + 1");
        Write(Lib, "inner.grousy", "const V = 10");
        var r = RunMain("import outer\nvar v: u8\nfn main() { v = outer.V }");
        Assert.Equal(11, r.U8("v"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Platform_modules_load_only_on_their_platform()
    {
        Write(Path.Combine(Lib, "c64"), "hw.grousy", "const BORDER = $D020");
        var r = RunMain("import hw\nvar b: u16\nfn main() { b = hw.BORDER }");
        Assert.Equal(0xD020, r.U16("b"));

        var e = Assert.Throws<CompileError>(() => CompileMain("import hw\nfn main() { }", Targets.Atari));
        Assert.Equal("'hw' is a module for the c64 platform; this program is compiled for atari. Remove the import, or use a module for atari", e.Description);
    }

    [Fact]
    public void An_unused_import_adds_no_bytes()
    {
        Write(Src, "util.grousy", Util + "\nvar big: [u8; 200]\ndata more: [u8; 3] = [1, 2, 3]\nvar zp_ptr: ptr u8 @ zp");
        var with = CompileMain("import util\nfn main() { }");
        var without = CompileMain("fn main() { }");
        Assert.Equal(without.Image, with.Image);
        Assert.DoesNotContain("util.table", with.Symbols.Keys);
        Assert.DoesNotContain("util.counter", with.Symbols.Keys);
        Assert.Equal(without.Report, with.Report);

        // Using one function keeps only it and the globals it names.
        var one = CompileMain("import util\nvar v: u8\nfn main() { v = util.add(1, 2) }");
        Assert.Contains("util.clamp", one.Symbols.Keys);
        Assert.DoesNotContain("util.bump", one.Symbols.Keys);
        Assert.DoesNotContain("util.counter", one.Symbols.Keys);
        Assert.DoesNotContain("util.table", one.Symbols.Keys);
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_listing_names_the_module_file()
    {
        Write(Src, "util.grousy", Util);
        var r = CompileMain("import util\nvar v: u8\nfn main() { v = util.add(1, 2) }");
        Assert.Contains("; util.grousy:5: fn add(a: u8, b: u8) -> u8 { return clamp(a + b) }", Listing.Header(r, "util.add"));
        Assert.Contains(";    3: fn main() { v = util.add(1, 2) }", Listing.Header(r));
    }

    [Fact]
    public void Include_bytes_in_a_module_is_relative_to_the_module()
    {
        Write(Lib, "gfx.grousy", "data ship = include_bytes(\"ship.bin\")");
        File.WriteAllBytes(Path.Combine(Lib, "ship.bin"), [7, 8, 9]);
        var r = RunMain("import gfx\nvar v: u8\nfn main() { v = gfx.ship[2] }");
        Assert.Equal(9, r.U8("v"));
    }

    /// <summary>Top-level order is free (spec 2.2, decision 2026-12-12): imports may follow the declarations.</summary>
    [Fact]
    public void Imports_may_come_after_functions()
    {
        Write(Src, "util.grousy", Util);
        Write(Src, "five.grousy", "const FIVE = 5");
        var r = RunMain("""
            var a: u8
            fn main() { a = util.add(7, SIX) + five.FIVE }
            import util
            const SIX = 6
            import five
            """);
        Assert.Equal(18, r.U8("a"));
    }

    /// <summary>The <c>default encoding</c> line may come first, before the imports (decision 2026-12-12), and the build's ranges use a constant declared last.</summary>
    [Trait("Platform", "c64")]
    [Fact]
    public void The_default_line_may_come_first_and_a_constant_the_build_uses_last()
    {
        Write(Src, "util.grousy", Util);
        var r = RunMain("""
            default encoding screen
            import util
            var b: [u8; 4] @ buf
            fn main() { b[1] = util.add(1, 2) }
            const BASE = $C000
            """, """{ "memory": { "regions": { "buf": "BASE..=BASE + $FF" } } }""");
        Assert.Equal(0xC000, r.Address("b"));
        Assert.Equal(3, r.Ram.Bytes[0xC001]);
    }

    /// <summary>The module header still has a fixed place, the file's first line (E0621).</summary>
    [Fact]
    public void A_module_header_after_a_declaration_is_an_error()
    {
        Write(Src, "late.grousy", "fn f() { }\nmodule late(N: u8 = 1)");
        Expect.Message(Assert.ThrowsAny<CompileError>(() => CompileMain("import late\nfn main() { late.f() }")),
            2, 1, "'module' must be the first line of the file, before the imports. Move it there");
    }

    [Fact]
    public void Errors_in_a_module_name_its_file()
    {
        Write(Src, "bad.grousy", "fn f() {\n    x = 1\n}");
        var e = Assert.Throws<CompileError>(() => CompileMain("import bad\nfn main() { }"));
        Assert.Equal("'x' is not declared. Check the spelling, or declare it", e.Description);
        Assert.Equal(new SourcePos(2, 5, Path.Combine(Src, "bad.grousy")), e.Pos);
        Expect.Message(e, 2, 5, "'x' is not declared. Check the spelling, or declare it");
    }

    [Theory]
    [InlineData("import nothing\nfn main() { }", 1, 8, "Cannot find module 'nothing': there is no nothing.grousy in the library ({dir}lib) or in {dir}src. Check the spelling, or put nothing.grousy next to the importing file")]
    [InlineData("import util\nimport util\nfn main() { }", 2, 8, "'util' is imported twice. Remove one of the imports")]
    [InlineData("import 5\nfn main() { }", 1, 8, "Expected a module name after 'import', found '5'")]
    [InlineData("import util\nfn main() { util = 1 }", 2, 13, "'util' is a module; use the names in it as util.name")]
    [InlineData("import util\nvar v: u8\nfn main() { v = util }", 3, 17, "'util' is a module; use the names in it as util.name")]
    [InlineData("import util\nvar v: u8\nfn main() { v = util.nope }", 3, 17, "'util.nope' is not declared. Check the spelling, or declare it in util")]
    [InlineData("import util\nfn main() { util.nope() }", 2, 13, "'util.nope' is not declared. Check the spelling, or declare it in util")]
    [InlineData("import util\nfn main() { util.LIMIT() }", 2, 13, "'util.LIMIT' is not a function. Remove the ()")]
    [InlineData("import util\nfn main() { util.add(1) }", 2, 13, "'util.add' takes 2 argument(s), not 1. Pass 2: util.add(a: u8, b: u8)")]
    [InlineData("import util\nfn main() { var util: u8 = 1 }", 2, 13, "'util' is the name of an imported module; choose another name")]
    [InlineData("import util\nfn util() { }\nfn main() { }", 2, 1, "'util' is the name of an imported module; choose another name")]
    [InlineData("import util\nfn main() { for util in 0..3 { } }", 2, 13, "'util' is the name of an imported module; choose another name")]
    [InlineData("import util\nfn main() { util. }", 2, 19, "Expected a name in module 'util' after '.', found '}'")]
    [InlineData("import util\nvar v: u8\nfn main() { v = clamp(1) }", 3, 17, "'clamp' is not a function. Check the spelling, or declare it")]
    [InlineData("import util\nfn main() { asm {\n jsr util.nope\n } }", 3, 6, "'util.nope' is not declared. Check the spelling, or declare it in util")]
    [InlineData("import withmain\nfn main() { }", 1, 4, "Only the program's main file has 'fn main()'; 'withmain' is a module. Rename the function")]
    [InlineData("import util", 1, 1, "The program has no 'fn main()'. Add 'fn main() { }', or an 'export' line for a binary that another program calls")]
    // A missing import (review M4, finding 1).
    [InlineData("fn main() { text.put(1, 2, 3) }", 1, 13, "'text' is not declared. Add 'import text' at the top of the file to use the module text")]
    [InlineData("var x: u16\nfn main() { x = c64.SCREEN }", 2, 17, "'c64' is not declared. Add 'import c64' at the top of the file to use the module c64")]
    [InlineData("fn main() { asm {\n jsr c64.chrout\n } }", 2, 6, "'c64' is not declared. Add 'import c64' at the top of the file to use the module c64")]
    [InlineData("import util\nvar v: u8\nfn main() { v = other.f() }", 3, 17, "'other' is not declared. Add 'import other' at the top of the file to use the module other")]
    [InlineData("var v: u8\nfn main() { v = nothing.lo }", 2, 17, "'nothing' is not declared. Check the spelling, or declare it")]
    public void Reports_errors(string source, int line, int column, string expected)
    {
        Write(Src, "util.grousy", Util);
        Write(Src, "withmain.grousy", "fn main() { }");
        // {dir} stands for the test's folder.
        Expect.Error(() => CompileMain(source), line, column, expected.Replace("{dir}", _dir.FullName + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void The_module_name_must_match_the_file_name_exactly()
    {
        // Review M4, finding 2: on Windows the file is found whatever the case, but it must not be
        // loaded twice under two names. Elsewhere it is not found at all; both are errors.
        Write(Src, "util.grousy", Util);
        Write(Src, "other.grousy", "import util\nfn go() { util.bump() }");
        var e = Assert.Throws<CompileError>(() => CompileMain("import Util\nimport other\nfn main() { Util.bump()\n other.go() }"));
        Assert.True(e.Description is "The module file is named util.grousy; write 'import util'"
            || e.Description.StartsWith("Cannot find module 'Util'"), e.Description);
    }

    [Fact]
    public void The_main_file_cannot_be_imported()
    {
        // Gap 23: demo imports main for its game flow.
        Write(Src, "demo.grousy", "import main\nfn steer() { main.play() }");
        var e = Assert.Throws<CompileError>(() => CompileMain("import demo\nfn play() { }\nfn main() { demo.steer() }"));
        Assert.Equal("'main' is the program's main file, which cannot be imported. Move what demo needs from it into a module that both import", e.Description);
        Assert.Equal(Path.Combine(Src, "demo.grousy"), e.Pos.File);
        Assert.Equal((1, 8), (e.Pos.Line, e.Pos.Column));   // at the module name

        // Also from the main file itself.
        e = Assert.Throws<CompileError>(() => CompileMain("import main\nfn main() { }"));
        Assert.Equal("'main' is this file, the program's main file, which cannot be imported. Remove this import", e.Description);

        // Also when the main file is on disk, where the import would find it.
        Write(Src, "main.grousy", "import demo\nfn play() { }\nfn main() { demo.steer() }");
        e = Assert.Throws<CompileError>(() => CompileMain("import demo\nfn play() { }\nfn main() { demo.steer() }"));
        Expect.Message(e, 1, 8, "'main' is the program's main file, which cannot be imported. Move what demo needs from it into a module that both import");
    }

    [Fact]
    public void A_main_file_named_like_a_library_module_imports_the_library_module()
    {
        // Review M20 follow-up 3, finding 1: the library comes first, so the import is not the main file.
        Write(Lib, "random.grousy", "var last: u8\nfn seed(s: u8) { last = s }");
        var source = "import random\nfn main() { random.seed(5) }";
        Write(Src, "random.grousy", source);
        var r = Run.Program(source, sourcePath: Path.Combine(Src, "random.grousy"), libraryDirectory: Lib);
        Assert.Equal(5, r.U8("random.last"));
    }

    [Fact]
    public void A_program_module_with_a_library_module_name_is_an_error()
    {
        // Spec 2.2: the library would silently hide the program's own file.
        Write(Path.Combine(Lib, "c64"), "io.grousy", "fn open() { }");
        Write(Src, "io.grousy", "fn open() { }");
        var e = Assert.Throws<CompileError>(() => CompileMain("import io\nfn main() { io.open() }"));
        Assert.Equal($"'io' is both a library module ({Path.Combine(Lib, "c64", "io.grousy")}) and your file {Path.Combine(Src, "io.grousy")}. Rename your file, e.g. to my_io.grousy, and import it by its new name", e.Description);
        Assert.Equal((1, 8), (e.Pos.Line, e.Pos.Column));

        Write(Lib, "random.grousy", "fn seed(s: u8) { }");
        Write(Src, "random.grousy", "fn seed(s: u8) { }");
        e = Assert.Throws<CompileError>(() => CompileMain("import random\nfn main() { random.seed(1) }"));
        Assert.Equal($"'random' is both a library module ({Path.Combine(Lib, "random.grousy")}) and your file {Path.Combine(Src, "random.grousy")}. Rename your file, e.g. to my_random.grousy, and import it by its new name", e.Description);

        // Also from another of the program's modules.
        Write(Src, "game.grousy", "import random\nfn go() { random.seed(1) }");
        e = Assert.Throws<CompileError>(() => CompileMain("import game\nfn main() { game.go() }"));
        Expect.Message(e, 1, 8, $"'random' is both a library module ({Path.Combine(Lib, "random.grousy")}) and your file {Path.Combine(Src, "random.grousy")}. Rename your file, e.g. to my_random.grousy, and import it by its new name");

        // grousy --json gives the fix as the suggestion.
        var d = Grousy.Compiler.Tools.Diagnostic.From(e, "main.grousy");
        Assert.Equal("Rename your file, e.g. to my_random.grousy, and import it by its new name", d.Suggestion);
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void Library_modules_import_each_other_whatever_is_in_their_folders()
    {
        // A library module importing another finds it in the library, even when a platform folder
        // has its own version: its own folder is the library, not a program's.
        Write(Lib, "mem.grousy", "import text\nfn go() { text.put() }");
        Write(Lib, "text.grousy", "var n: u8\nfn put() { n = 1 }");
        Write(Path.Combine(Lib, "c64"), "text.grousy", "var n: u8\nfn put() { n = 2 }");
        Assert.Equal(2, RunMain("import mem\nfn main() { mem.go() }").U8("text.n"));
    }

    [Fact]
    public void Constants_work_across_an_import_cycle()
    {
        // b is declared before a; a's constant is worked out when b's declaration uses it (spec 2.2).
        Write(Src, "a.grousy", "import b\nconst N = 4\nfn fa() { b.fb() }");
        Write(Src, "b.grousy", "import a\nvar buf: [u8; a.N]\nfn fb() { buf[0] = 1 }");
        Assert.Equal(4, CompileMain("import a\nfn main() { a.fa() }").Variables["b.buf"].Size);

        // A function's address is known only after a is declared: the error says what to move.
        Write(Src, "b.grousy", "import a\nvar f: u16 = addr(a.fa)\nfn fb() { }");
        var e = Assert.Throws<CompileError>(() => CompileMain("import a\nfn main() { a.fa() }"));
        Assert.Equal("'a.fa' cannot be used in a declaration of b: a and b import each other, and a is declared after b. Move fa to b, or to a module both import", e.Description);

        // Bodies may use names in both directions.
        Write(Src, "b.grousy", "import a\nvar n: u8\nfn fb() { n = a.N }");
        var r = RunMain("import a\nvar v: u8\nfn main() { a.fa()\n v = b2() }\nfn b2() -> u8 { return 0 }");
        Assert.Equal(4, r.U8("b.n"));
    }

    [Fact]
    public void A_module_cannot_use_names_its_importer_did_not_give_it()
    {
        // Each file sees only its own names and the modules it imports.
        Write(Src, "a.grousy", "import b\nfn f() -> u8 { return b.V }");
        Write(Src, "b.grousy", "const V = 1");
        Write(Src, "c.grousy", "fn g() -> u8 { return b.V }");
        var e = Assert.Throws<CompileError>(() => CompileMain("import a\nimport c\nfn main() { }"));
        Assert.Equal("'b' is not declared. Add 'import b' at the top of the file to use the module b", e.Description);
    }

    [Fact]
    public void Structs_of_a_module_are_used_with_qualified_names()
    {
        Write(Lib, "shapes.grousy", """
            struct Point { x: u8, y: u8 }
            struct Box { min: Point, max: Point }
            var origin: Point
            const BOX_SIZE = sizeof(Box)
            fn width(b: ptr Box) -> u8 { return b.max.x - b.min.x }
            """);
        var r = RunMain("""
            import shapes
            var b: shapes.Box
            var p: ptr shapes.Point
            var out: [u8; 4]
            fn main() {
                b.min.x = 3
                b.max.x = 10
                shapes.origin.y = 7
                p = addr(shapes.origin)
                out[0] = shapes.width(addr(b))
                out[1] = sizeof(shapes.Box)
                out[2] = shapes.BOX_SIZE
                out[3] = p.y
            }
            """);
        Assert.Equal(new byte[] { 7, 4, 4, 7 }, r.Ram.Bytes[r.Address("out")..(r.Address("out") + 4)]);
        Assert.Equal(7, r.U8("shapes.origin", 1));
    }

    [Fact]
    public void Struct_type_errors_across_modules()
    {
        Write(Lib, "m.grousy", "var v: u8\nstruct S { x: u8 }");
        var e = Assert.Throws<CompileError>(() => CompileMain("import m\nstruct T { x: u8 @ m.v }\nfn main() { }"));
        Assert.Equal("A field offset must be known at compile time. Use a number or a constant", e.Description);
        e = Assert.Throws<CompileError>(() => CompileMain("import m\nvar t: m.T\nfn main() { }"));
        Assert.Equal("'m.T' is not declared. Check the spelling, or declare it in m", e.Description);
        e = Assert.Throws<CompileError>(() => CompileMain("var t: m.S\nfn main() { }"));
        Assert.Equal("'m' is not declared. Add 'import m' at the top of the file to use the module m", e.Description);
    }

    private const string Secret = """
        private const STEP = 3
        private var count: u8
        private data TABLE: [u8; 3] = [7, 8, 9]
        private struct Pair { a: u8, b: u8 }
        private var pair: Pair
        private fn helper() { count += STEP }
        private asm fn twice(v: u8 using A) -> u8 {
            asl
        }

        // Public functions use the private names freely, also in assembly.
        fn bump() -> u8 {
            helper()
            pair.b = TABLE[2]
            asm {
                inc count
            }
            return twice(count) + pair.b
        }
        """;

    [Fact]
    public void Private_names_are_usable_inside_their_module()
    {
        Write(Src, "secret.grousy", Secret);
        var r = RunMain("""
            import secret
            var v: u8
            private var w: u8
            fn main() {
                v = secret.bump()
                w = 1
            }
            """);
        Assert.Equal((3 + 1) * 2 + 9, r.U8("v"));
        Assert.Equal(1, r.U8("w"));
    }

    [Theory]
    [InlineData("fn main() { secret.helper() }", 2, 13, "'secret.helper' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("fn main() { var x = secret.twice(1) }", 2, 21, "'secret.twice' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("var x: u8\nfn main() { x = secret.count }", 3, 17, "'secret.count' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("var x: u8\nfn main() { x = secret.TABLE[0] }", 3, 17, "'secret.TABLE' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("var x: u8\nfn main() { x = secret.STEP }", 3, 17, "'secret.STEP' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("var x: u8\nfn main() { x = secret.pair.a }", 3, 17, "'secret.pair' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("var x: secret.Pair\nfn main() { }", 2, 8, "'secret.Pair' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("var x: u8\nfn main() { x = sizeof(secret.Pair) }", 3, 24, "'secret.Pair' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("var p: ptr u8\nfn main() { p = addr(secret.count) }", 3, 22, "'secret.count' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("fn main() { asm {\n inc secret.count\n } }", 3, 6, "'secret.count' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("fn main() { asm {\n jsr secret.helper\n } }", 3, 6, "'secret.helper' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("fn main() { asm {\n lda #secret.TABLE.lo\n } }", 3, 7, "'secret.TABLE' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions")]
    [InlineData("fn main() { private var x: u8 }", 2, 13, "'private' is only for top-level declarations; names inside a function are always private to it. Remove 'private'")]
    [InlineData("private private var x: u8\nfn main() { }", 2, 1, "'private' goes before a declaration (const, var, data, struct or fn); found 'private'. Write it at the start of the declaration it hides")]
    [InlineData("var private: u8\nfn main() { }", 2, 5, "Expected variable name, found 'private', which is a keyword. Use another name")]
    public void Private_names_are_errors_outside_their_module(string body, int line, int column, string expected)
    {
        Write(Src, "secret.grousy", Secret);
        Expect.Error(() => CompileMain("import secret\n" + body), line, column, expected);
    }

    [Fact]
    public void Private_goes_before_a_declaration()
    {
        var e = Assert.Throws<CompileError>(() => CompileMain("private import util\nfn main() { }"));
        Assert.Equal("'private' goes before a declaration (const, var, data, struct or fn); found 'import'. Write it at the start of the declaration it hides", e.Description);
    }

    [Fact]
    public void A_module_interrupt_handler_is_kept_only_when_named()
    {
        Write(Src, "irq.grousy", "var ticks: u8\ninterrupt fn tick() { ticks += 1 }\nfn other() { }");
        var unused = CompileMain("import irq\nfn main() { irq.other() }");
        Assert.DoesNotContain("irq.tick", unused.Symbols.Keys);
        var used = CompileMain("import irq\nfn main() { asm {\n lda #irq.tick.lo\n sta $FFFE\n } }");
        Assert.Contains("irq.tick", used.Symbols.Keys);
        Assert.Contains("irq.ticks", used.Symbols.Keys);
    }

    [Fact]
    public void Private_names_are_private_between_modules_too()
    {
        Write(Src, "secret.grousy", Secret);
        Write(Src, "other.grousy", "import secret\nfn go() { secret.helper() }");
        var e = Assert.Throws<CompileError>(() => CompileMain("import other\nfn main() { other.go() }"));
        Assert.Equal("'secret.helper' is private to the module secret; only code in secret can use it. Remove 'private' there, or use another of its functions", e.Description);
        Assert.Equal("other.grousy", Path.GetFileName(e.Pos.File));
    }

    [Theory]
    [InlineData("c64")]
    [InlineData("atari")]
    public void A_program_may_have_its_own_module_named_digits(string target)
    {
        // Review of the M25 follow-up, suggestion 1: text's table is the library module text_digits,
        // so a common name such as digits stays free for programs.
        Write(Src, "digits.grousy", "const N = 3");
        var r = GrousyCompiler.Compile("""
            import digits
            import text
            var x: u8
            var h: [u8; 2]
            fn main() {
                x = digits.N
                text.hex8(addr(h), x)
            }
            """, new() { Platform = Targets.ByName(target), SourcePath = Path.Combine(Src, "main.grousy") });
        Assert.Contains("text_digits.DIGITS", r.Symbols.Keys);
    }
}
