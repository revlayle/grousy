using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Doc comments (spec 2; M28a): <c>///</c> before any declaration that introduces a name, <c>//!</c> for the
/// module, <c>@param</c> and <c>@returns</c> in a function's comment, and the warnings for bad tags.
/// Spec 2 (source files).
/// </summary>
public sealed class DocCommentTests
{
    private static List<string> Warnings(string source) =>
        GrousyCompiler.Check(source, new() { Platform = TestTarget.Default, Build = TestTarget.Build(source, TestTarget.Default) }).Warnings.Select(w => $"{w.Pos.Line}:{w.Pos.Column}: {w.Description}").ToList();

    // ---------- What is kept ----------

    [Fact]
    public void A_functions_comment_has_a_description_params_and_returns()
    {
        var f = Parser.Parse("""
            /// Moves the ship.
            /// **Fast.**
            /// @param dx how far, in pixels:
            ///   negative is left
            /// @returns the new x
            fn move(dx: i8, dy: i8) -> u8 { return 0 }
            """).Functions[0];
        var doc = f.Doc!;
        Assert.Equal("Moves the ship.\n**Fast.**", doc.Description);
        Assert.Equal("how far, in pixels:\n  negative is left", doc.Param("dx"));
        Assert.Null(doc.Param("dy"));
        Assert.Equal("the new x", doc.Returns);
        Assert.Equal((1, 5), (doc.Pos.Line, doc.Pos.Column));
        Assert.Equal((3, 5), (doc.Tags[0].Pos.Line, doc.Tags[0].Pos.Column));
    }

    [Fact]
    public void Every_declaration_that_introduces_a_name_keeps_its_comment()
    {
        var program = Parser.Parse("""
            /// The table.
            data table: [u8; 2] = [1, 2]
            /// A point.
            struct P {
                /// Across.
                x: u8
                y: u8
            }
            /// Letters.
            encoding letters: petscii { 'a' = 1 }
            /// Doubles.
            const fn twice(n: int) -> int { return n * 2 }
            /// Waits.
            inline fn wait() { }
            /// Ticks.
            interrupt fn tick() { }
            /// Reads.
            asm fn read() { rts }
            fn main() {
                /// A count.
                var count: u8 = 0
                /// A limit.
                const LIMIT = 3
                count = LIMIT
            }
            """);
        Assert.Equal("The table.", program.Globals[0].Doc!.Text);
        Assert.Equal("A point.", program.Structs[0].Doc!.Text);
        Assert.Equal("Across.", program.Structs[0].Fields[0].Doc!.Text);
        Assert.Null(program.Structs[0].Fields[1].Doc);
        Assert.Equal("Letters.", program.Encodings[0].Doc!.Text);
        Assert.Equal("Doubles.", program.ConstFns[0].Doc!.Text);
        Assert.Equal(["Waits.", "Ticks.", "Reads.", null], program.Functions.Select(f => f.Doc?.Text));
        var body = program.Functions[3].Body.Statements;
        Assert.Equal("A count.", ((VarDecl)body[0]).Doc!.Text);
        Assert.Equal("A limit.", ((ConstDecl)body[1]).Doc!.Text);
    }

    [Fact]
    public void Module_comments_are_the_lines_at_the_top()
    {
        var program = Parser.Parse("""
            //! Sound effects.
            //!
            //! Uses voice 3.
            module sound(VOICE: u8 = 3)
            const X = 1
            //! not the module's
            """);
        Assert.Equal("Sound effects.\n\nUses voice 3.", program.ModuleDoc!.Text);
    }

    [Fact]
    public void Module_comments_may_follow_the_header_and_imports() =>
        Assert.Equal("Sprites.\nOn the C64.", Parser.Parse("""
            module sprites(COUNT: u8 = 8)
            //! Sprites.
            import mem
            //! On the C64.
            const X = 1
            //! not the module's
            """).ModuleDoc!.Text);

    /// <summary>Top-level order is free (decision 2026-12-12): the module comment may follow the imports and the default lines too.</summary>
    [Fact]
    public void Module_comments_may_follow_the_imports_and_the_default_lines() =>
        Assert.Equal("The game.\nIts main file.", Parser.Parse("""
            //! The game.
            import mem
            default encoding screen
            //! Its main file.
            fn main() { }
            //! not the module's
            """).ModuleDoc!.Text);

    [Fact]
    public void A_file_without_module_lines_has_no_module_comment() =>
        Assert.Null(Parser.Parse("const X = 1\n//! late\n").ModuleDoc);

    [Fact]
    public void Plain_comments_may_come_between_but_not_a_blank_line()
    {
        var program = Parser.Parse("""
            /// The first.
            // a plain comment
            const A = 1

            /// Documents nothing.

            const B = 2
            const C = 3 /// after code: a plain comment
            const D = 4
            """);
        Assert.Equal("The first.", program.Consts[0].Doc!.Text);
        Assert.Null(program.Consts[1].Doc);
        Assert.Null(program.Consts[3].Doc);
    }

    [Fact]
    public void A_comment_before_a_statement_documents_nothing()
    {
        var f = Parser.Parse("fn main() {\n var x: u8 = 0\n /// a plain comment\n x = 1\n /// at the end\n}").Functions[0];
        Assert.Null(((VarDecl)f.Body.Statements[0]).Doc);
        Assert.Empty(Warnings("var x: u8\nfn main() {\n /// @nonsense\n x = 1\n}"));
    }

    // ---------- Warnings ----------

    [Fact]
    public void Good_tags_give_no_warnings() =>
        Assert.Empty(Warnings("""
            var out: u8
            /// Adds.
            /// @param a the first
            /// @param b the second
            /// @returns the sum
            fn add(a: u8, b: u8) -> u8 { return a + b }
            fn main() { out = add(1, 2) }
            """));

    [Fact]
    public void An_unknown_tag_is_warned() =>
        Assert.Equal(["2:5: '@see' is not a doc comment tag. Use @param or @returns, or write the text without '@'"], Warnings("""
            var out: u8
            /// @see main
            fn main() { out = 1 }
            """));

    [Fact]
    public void A_tag_outside_a_functions_comment_is_warned() =>
        Assert.Equal([
            "1:5: '@param' documents a function, and this comment is not a function's. Remove the tag, or write its text without '@'",
            "3:5: '@returns' documents a function, and this comment is not a function's. Remove the tag, or write its text without '@'",
            "6:9: '@param' documents a function, and this comment is not a function's. Remove the tag, or write its text without '@'",
            "10:9: '@returns' documents a function, and this comment is not a function's. Remove the tag, or write its text without '@'",
        ], Warnings("""
            //! @param none
            var out: u8
            /// @returns nothing
            struct P {
                x: u8
                /// @param y
                y: u8
            }
            fn main() {
                /// @returns
                var p: P
                p.x = 1
                out = p.x + p.y
            }
            """));

    [Fact]
    public void A_param_that_names_no_parameter_is_warned() =>
        Assert.Equal(["2:5: 'f' has no parameter 'b'. Write the name of one of its parameters after '@param'"], Warnings("""
            var out: u8
            /// @param b the second
            fn f(a: u8) { out = a }
            fn main() { f(1) }
            """));

    [Fact]
    public void A_param_without_a_name_is_warned() =>
        Assert.Equal(["2:5: '@param' needs the name of a parameter. Write the name after '@param'"], Warnings("""
            var out: u8
            /// @param
            fn f(a: u8) { out = a }
            fn main() { f(1) }
            """));

    [Fact]
    public void A_param_named_twice_is_warned() =>
        Assert.Equal(["3:5: '@param a' is written twice in the comment of 'f'. Remove one"], Warnings("""
            var out: u8
            /// @param a one
            /// @param a again
            fn f(a: u8) { out = a }
            fn main() { f(1) }
            """));

    [Fact]
    public void Returns_on_a_function_that_returns_nothing_is_warned() =>
        Assert.Equal(["2:5: 'f' returns nothing, so '@returns' documents nothing. Remove it"], Warnings("""
            var out: u8
            /// @returns nothing
            fn f() { out = 1 }
            fn main() { f() }
            """));

    [Fact]
    public void A_const_fns_tags_are_checked() =>
        Assert.Equal(["1:5: 'twice' has no parameter 'm'. Write the name of one of its parameters after '@param'"], Warnings("""
            /// @param m
            const fn twice(n: int) -> int { return n * 2 }
            const X = twice(2)
            var out: u8
            fn main() { out = X }
            """));

    [Fact]
    public void A_mid_line_at_sign_is_not_a_tag() =>
        Assert.Empty(Warnings("var out: u8\n/// Placed @ $C000, see @see\nfn main() { out = 1 }\n"));

    /// <summary>A tag's warning covers the tag's name, and the parameter an <c>@param</c> names (review m28a, 2).</summary>
    [Fact]
    public void A_tags_warning_covers_the_tag() =>
        Assert.Equal(
            ["1:5-1:14 W0005", "3:5-3:14 W0006", "4:5-4:11 W0004", "5:5-5:9 W0001", "6:6-6:14 W0003", "9:5-9:13 W0002"],
            GrousyCompiler.Check("""
                /// @param zz nobody
                /// @param a  first
                /// @param  a again
                /// @param
                /// @see other
                ///  @returns nothing
                fn add(a: u8, b: u8) { out = a + b }
                var out: u8
                /// @param x
                const C: u8 = 1
                fn main() {
                    add(1, C)
                }
                """, new() { Platform = TestTarget.Default, Build = TestTarget.Build("", TestTarget.Default) }).Warnings
                .Select(w => $"{w.Pos.Line}:{w.Pos.Column}-{w.End?.Line}:{w.End?.Column} {w.Parts.Code}").ToList());

    // ---------- The library ----------

    /// <summary>
    /// The standard library documents each module with <c>//!</c>, and each public function (M28a), constant, variable,
    /// <c>data</c> table, encoding, struct and struct field with <c>///</c> (decision 2026-12-12).
    /// </summary>
    [Fact]
    public void The_library_uses_doc_comments()
    {
        var missing = new List<string>();
        var files = Directory.GetFiles(GrousyCompiler.DefaultLibraryDirectory, "*.grousy", SearchOption.AllDirectories)
            .Concat(Targets.All.Append(Targets.Vic20).SelectMany(p => Directory.GetFiles(p.Folder, "*.grousy", SearchOption.AllDirectories)));
        foreach (var path in files)
        {
            var program = Parser.Parse(File.ReadAllText(path), path);
            string name = Shown(path);
            if (program.ModuleDoc is null) missing.Add($"{name}: the module");
            bool Public(string n) => !program.PrivateNames.Contains(n);
            foreach (var f in program.Functions.Concat(program.ConstFns).Where(f => f.Doc is null && Public(f.Name)))
                missing.Add($"{name}: {f.Name}");
            foreach (var c in program.Consts.Where(c => c.Doc is null && Public(c.Name)))
                missing.Add($"{name}: {c.Name}");
            foreach (var v in program.Globals.Where(v => v.Doc is null && Public(v.Name)))
                missing.Add($"{name}: {v.Name}");
            foreach (var e in program.Encodings.Where(e => e.Doc is null && Public(e.Name)))
                missing.Add($"{name}: {e.Name}");
            foreach (var st in program.Structs.Where(st => Public(st.Name)))
            {
                if (st.Doc is null) missing.Add($"{name}: {st.Name}");
                foreach (var field in st.Fields.Where(field => field.Doc is null))
                    missing.Add($"{name}: {st.Name}.{field.Name}");
            }
        }
        var tags = MissingTags();
        Assert.True(missing.Count == 0 && tags.Count == 0,
            (missing.Count > 0 ? "No doc comment:\n" + string.Join("\n", missing) + "\n" : "") +
            $"{tags.Count} tags missing or empty, in {tags.Select(t => t[..t.LastIndexOf(':')]).Distinct().Count()} functions:\n" + string.Join("\n", tags));
    }

    /// <summary>
    /// Every public function of every library module (decision 2026-12-12), found in the checker's symbols of a
    /// build for each platform whose modules it reads: an <c>@param</c> for each named parameter and <c>@returns</c>
    /// when it returns something, with text that is not empty and not only the parameter's name.
    /// </summary>
    /// <summary>A library file's path from the compiler's folder: <c>lib/math.grousy</c>, <c>platforms/c64/c64.grousy</c>.</summary>
    private static string Shown(string path) => Path.GetRelativePath(AppContext.BaseDirectory, path).Replace('\\', '/');

    private static List<string> MissingTags()
    {
        var library = GrousyCompiler.DefaultLibraryDirectory;
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var platform in Targets.All.Append(Targets.Vic20))
            foreach (var file in Directory.GetFiles(library, "*.grousy").Concat(Directory.GetFiles(platform.Folder, "*.grousy")))
            {
                string moduleName = Path.GetFileNameWithoutExtension(file);
                // A startup or per-bank file is no module: it is built with the board that names it (spec 12.2).
                string fileName = Path.GetFileName(file);
                bool buildFile = platform.BuildFileNames.Contains(fileName);
                var board = platform.Boards.FirstOrDefault(b => b.BankModule == moduleName || b.Startup == fileName || b.EachBankFile == fileName) ?? platform.Boards.FirstOrDefault();
                string? build = board is not null ? $$"""{ "cartridge": { "board": "{{board.Name}}", "options": [ "vertical" ] } }""" : null;
                var result = GrousyCompiler.Check(buildFile ? "fn main() { }\n" : $"import {moduleName}\nfn main() {{ }}\n", new() { Platform = platform, Build = TestTarget.Build("", platform, build) });
                Assert.True(result.Ok, $"{moduleName} on {platform.Name}: " + string.Join("\n", result.Errors.Select(e => e.Message)));
                foreach (var module in result.Modules.Where(m => m.IsLibrary))
                {
                    string name = Shown(module.Path!);
                    foreach (var (fnName, symbol) in module.Scope)
                    {
                        if (module.Syntax.PrivateNames.Contains(fnName)) continue;
                        var decl = symbol switch { FunctionSymbol f => f.Declaration, ConstFnSymbol c => c.Declaration, _ => null };
                        if (decl is null) continue;
                        foreach (var p in decl.Parameters.Where(p => p.FixedValue is null))
                            if (!Says(decl.Doc?.Param(p.Name), p.Name)) found.Add($"{name}: {fnName}: @param {p.Name}");
                        if (decl.ReturnType is not null && !Says(decl.Doc?.Returns, null)) found.Add($"{name}: {fnName}: @returns");
                    }
                }
            }
        return [.. found];

        static bool Says(string? text, string? parameter)
        {
            string t = (text ?? "").Trim().TrimEnd('.').Trim();
            return t.Length > 0 && (parameter is null || !t.Equals(parameter, StringComparison.OrdinalIgnoreCase) && !t.Equals(parameter.Replace('_', ' '), StringComparison.OrdinalIgnoreCase));
        }
    }
}
