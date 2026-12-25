using Grousy.Compiler.Semantics;
using Grousy.Cpu;

namespace Grousy.Compiler.Syntax;

/// <summary>Declarations: the program, memory blocks, structs, variables, constants, functions and types.</summary>
internal sealed partial class Parser
{
    // ---------- Declarations ----------

    /// <summary>The declarations of one file, filed by kind as they are parsed.</summary>
    private sealed class FileDeclarations
    {
        public ModuleHeader? Header;
        public ExportTable? ExportTable;
        public readonly List<ConstDecl> Consts = [];
        public readonly List<VarDecl> Globals = [];
        public readonly List<FnDecl> Functions = [];
        public readonly List<ImportDecl> Imports = [];
        public readonly List<StructDecl> Structs = [];
        public readonly List<FnDecl> ConstFns = [];
        public readonly List<EncodingDecl> Encodings = [];
        public readonly List<DefaultEncoding> DefaultEncodings = [];
        public readonly List<AssertDecl> Asserts = [];
        public readonly List<ExportName> Exports = [];
        public readonly HashSet<string> PrivateNames = [];
        public readonly List<(string, SourcePos)> BrokenNames = [];
        /// <summary>Every declaration, in source order.</summary>
        public readonly List<Node> All = [];

        /// <summary>
        /// Files a declaration under its kind, with the <c>///</c> comment before it, and returns its name ("" for one without a name).
        /// </summary>
        public string Add(Node declaration, DocComment? doc = null)
        {
            All.Add(declaration);
            switch (declaration)
            {
                case ConstDecl d: Consts.Add(d); d.Doc = doc; return d.Name;
                case VarDecl d: Globals.Add(d); d.Doc = doc; return d.Name;
                case FnDecl { IsConst: true } d: ConstFns.Add(d); d.Doc = doc; return d.Name;
                case FnDecl d: Functions.Add(d); d.Doc = doc; return d.Name;
                case StructDecl d: Structs.Add(d); d.Doc = doc; return d.Name;
                case EncodingDecl d: Encodings.Add(d); d.Doc = doc; return d.Name;
                case AssertDecl d: Asserts.Add(d); return "";
                case ModuleHeader d: Header = d; return "";
                case ImportDecl d: Imports.Add(d); return "";
                case DefaultEncoding d: DefaultEncodings.Add(d); return "";
                case ExportName d: Exports.Add(d); return "";
                case ExportTable d: ExportTable = d; return "";
                default: throw new InvalidOperationException($"No list for {declaration.GetType().Name}");
            }
        }

        public ProgramSyntax Program(bool hasSyntaxErrors, DocComment? moduleDoc) => new(Consts, Globals, Functions)
        {
            Header = Header, ModuleDoc = moduleDoc, Asserts = Asserts, Imports = Imports, Exports = Exports, ExportTable = ExportTable, Structs = Structs,
            PrivateNames = PrivateNames, ConstFns = ConstFns, Encodings = Encodings, DefaultEncodings = DefaultEncodings, BrokenNames = BrokenNames,
            HasSyntaxErrors = hasSyntaxErrors, Declarations = All,
        };
    }

    /// <summary>
    /// A file: the module header, then the imports, the memory block, the default lines and the declarations in any order (spec 2.2, 8.4).
    /// After an error in a declaration, its name (if it got that far) is broken, and parsing goes on at the next one (spec 13).
    /// </summary>
    private ProgramSyntax ParseProgram()
    {
        var file = new FileDeclarations();
        FindImports();
        void Recover(Action parse)
        {
            int from = _pos;
            try { parse(); }
            catch (Exception e) when (Recovers(e))
            {
                Fail(e, from);
                if (DeclaredName(from) is { } broken) file.BrokenNames.Add(broken);
                SkipDeclaration(from);
            }
        }

        SkipTerminators();
        // The header is kept when only its line's end is wrong.
        if (At(TokenKind.Module)) Recover(() =>
        {
            int from = _pos;
            file.Add(Finish(ParseModuleHeader(), from));
            ExpectEndOfStatement();
        });
        SkipTerminators();
        DocComment? moduleDoc = null;
        bool moduleDocRead = false;
        while (!At(TokenKind.Eof))
        {
            // The //! lines before the first declaration other than the header, the imports, the memory block
            // and the default lines document the module (spec 2).
            if (!moduleDocRead && !(At(TokenKind.Import) || IsMemoryBlock() || IsDefaultTarget() || IsDefaultEncoding()))
                (moduleDoc, moduleDocRead) = (ModuleDocBefore(Current), true);
            Recover(() =>
            {
                var (from, doc) = (_pos, Current.Doc);
                bool hidden = ParsePrivate();
                if (ParseDeclaration(file) is { } declaration)
                {
                    string name = file.Add(Finish(declaration, from), doc);
                    if (hidden) file.PrivateNames.Add(name);
                }
            });
            SkipTerminators();
        }
        if (!moduleDocRead) moduleDoc = ModuleDocBefore(Current);
        return file.Program(hasSyntaxErrors: _failures > 0, moduleDoc);
    }

    private DocComment? ModuleDocBefore(Token t)
    {
        var lines = _moduleLines.Where(l => l.Pos.Line < t.Pos.Line).ToList();
        return lines.Count == 0 ? null : new DocComment(lines);
    }

    /// <summary><c>module name(P: type = default, ...)</c>, the first line of a module with parameters, up to the end of its line.</summary>
    private ModuleHeader ParseModuleHeader()
    {
        var kw = Advance();
        var hname = Expect(TokenKind.Identifier, "the module name after 'module'");
        var parameters = new List<ModuleParam>();
        Expect(TokenKind.LParen, "'(' after the module name; a module without parameters needs no header");
        while (!At(TokenKind.RParen))
        {
            var pname = Expect(TokenKind.Identifier, "a parameter name");
            Expect(TokenKind.Colon, "':' and a type after the parameter name");
            var ptype = ParseType();
            Expect(TokenKind.Eq, "'= default value' (every module parameter has a default)");
            parameters.Add(new ModuleParam(pname.Pos, pname.Text, ptype, ParseExpr()));
            if (!Accept(TokenKind.Comma)) break;
        }
        Expect(TokenKind.RParen, "')'");
        return new ModuleHeader(kw.Pos, hname.Text, parameters);
    }

    /// <summary><c>import name(P = value) @ area[bank] implements a, b</c> (spec 2.2, 8.5), up to the end of its line.</summary>
    private ImportDecl ParseImport()
    {
        Advance();
        var name = Expect(TokenKind.Identifier, "a module name after 'import'");
        if (!_imported.Add(name.Text))
            throw new CompileError(name, $"'{name.Text}' is imported twice.", "Remove one of the imports", "E0618");
        var args = new List<ImportArg>();
        if (Accept(TokenKind.LParen))
        {
            while (!At(TokenKind.RParen))
            {
                var aname = Expect(TokenKind.Identifier, "a parameter name");
                Expect(TokenKind.Eq, "'= value' after the parameter name");
                args.Add(new ImportArg(aname.Pos, aname.Text, ParseExpr()));
                if (!Accept(TokenKind.Comma)) break;
            }
            Expect(TokenKind.RParen, "')'");
        }
        string? area = null;
        var areaPos = default(SourcePos);
        Expr? bank = null;
        if (Accept(TokenKind.At))
        {
            var areaName = Expect(TokenKind.Identifier, "the name of an overlay or bank area after '@'");
            area = areaName.Text;
            areaPos = areaName.Pos;
            // @ area[n]: bank n of a bank area (spec 8.5).
            if (Accept(TokenKind.LBracket))
            {
                bank = ParseExpr();
                Expect(TokenKind.RBracket, "']' after the bank's number");
            }
        }
        var implements = new List<(string, SourcePos)>();
        if (Accept(TokenKind.Implements))
            do
            {
                var iname = Expect(TokenKind.Identifier, "the name of an interface module after 'implements'");
                implements.Add((iname.Text, iname.Pos));
            } while (Accept(TokenKind.Comma));
        return new ImportDecl(name.Pos, name.Text) { Args = args, Area = area, AreaPos = areaPos, Bank = bank, Implements = implements };
    }

    /// <summary>Reads <c>private</c> before a declaration, if it is there (spec 2.2).</summary>
    private bool ParsePrivate()
    {
        if (!At(TokenKind.Private)) return false;
        var p = Advance();
        // Any declaration that has a name, with its modifiers; not 'private' again, and 'asm' only of 'asm fn'.
        if (!(IsDeclarationKeyword(Current.Kind) || Current.Kind is TokenKind.Linear or TokenKind.Interrupt or TokenKind.Noinit or TokenKind.Volatile or TokenKind.Inline
              || IsIndexedWord() || IsEncodingWord() || (At(TokenKind.Asm) && PeekAt(1).Kind == TokenKind.Fn)))
            throw new CompileError(p, $"'private' goes before a declaration (const, var, data, struct or fn); found {Describe(Current)}.", "Write it at the start of the declaration it hides", "E0619");
        return true;
    }

    /// <summary>A const fn with an error in its body is dropped whole, since its body would run at compile time.</summary>
    private FnDecl ParseConstFnWhole()
    {
        int failures = _failures;
        var d = ParseConstFn();
        if (_failures > failures) throw new FollowOnError();
        return d;
    }

    /// <summary>
    /// One top-level declaration after the memory block, with its modifiers. An <c>export</c> or
    /// <c>default encoding</c> line is filed as it is read, so that what came before an error in it counts
    /// (spec 13); for those it returns null.
    /// </summary>
    private Node? ParseDeclaration(FileDeclarations file)
    {
        switch (Current.Kind)
        {
            case TokenKind.Import:
            {
                // Kept when only its line's end is wrong.
                int from = _pos;
                file.Add(Finish(ParseImport(), from));
                ExpectEndOfStatement();
                return null;
            }
            case TokenKind.Module:
                throw new CompileError(Current, "'module' must be the first line of the file, before the imports.", "Move it there", "E0621");
            case TokenKind.Assert:
            {
                var t = Advance();
                var cond = ParseExpr();
                Expect(TokenKind.Comma, "',' and a message string after the condition");
                var msg = Expect(TokenKind.String, "a message string");
                ExpectEndOfStatement();
                return new AssertDecl(t.Pos, cond, msg.Text);
            }
            case TokenKind.Export:
                ParseExport(file);
                return null;
            case TokenKind.Identifier when IsMemoryBlock(): throw MovedMemoryBlock(file);
            case TokenKind.Identifier when IsIndexedWord(): return ParseIndexedVar();
            case TokenKind.Identifier when IsEncodingWord(): return ParseEncoding();
            case TokenKind.Identifier when IsDefaultEncoding():
            {
                int from = _pos;
                var word = Advance();
                Advance();
                var (name, pos) = ParseEncodingName("the name of an encoding after 'default encoding'");
                file.Add(Finish(new DefaultEncoding(word.Pos, name, pos), from));
                ExpectEndOfStatement();
                return null;
            }
            case TokenKind.Identifier when IsDefaultTarget(): throw MovedDefaultTarget();
            case TokenKind.Const when PeekAt(1).Kind == TokenKind.Fn: return ParseConstFnWhole();
            case TokenKind.Const: return ParseConst();
            case TokenKind.Var: return ParseVar();
            case TokenKind.Linear: return ParseLinearVar();
            case TokenKind.Struct: return ParseStruct();
            case TokenKind.Data: return ParseData();
            case TokenKind.Fn: return ParseFn();
            case TokenKind.Noinit or TokenKind.Volatile: return ParseModifiedVar();
            case TokenKind.Inline:
            {
                var t = Advance();
                if (At(TokenKind.Interrupt)) throw InlineInterrupt(t);
                bool isAsm = At(TokenKind.Asm) && PeekAt(1).Kind == TokenKind.Fn;
                if (isAsm) Advance();
                if (!At(TokenKind.Fn))
                    throw new CompileError(t, $"'inline' goes before 'fn', e.g. 'inline fn wait_frame() {{ ... }}'; found {Describe(Current)}.", "Write 'inline fn' or remove 'inline'", "E0623");
                var d = ParseFn(isAsm);
                if (d.Address is not null)
                    throw new CompileError(d, "An inline function needs a body; '@ $addr' declares a routine that is already there.", "Remove 'inline' or the address", "E0624");
                d.IsInline = true;
                return d;
            }
            case TokenKind.Interrupt:
            {
                var t = Advance();
                if (At(TokenKind.Inline)) throw InlineInterrupt(t);
                if (!At(TokenKind.Fn))
                    throw new CompileError(t, At(TokenKind.Asm) ? new Message("An interrupt handler in assembly is an 'asm fn' that saves what it changes and ends with rti; 'interrupt' is for handlers in Grousy.", "Remove 'interrupt'", "E0625") : new Message($"'interrupt' goes before 'fn', e.g. 'interrupt fn raster() {{ ... }}'; found {Describe(Current)}.", "Write 'interrupt fn' or remove 'interrupt'", "E0626"));
                var d = ParseFn(isInterrupt: true);
                if (d.Address is not null)
                    throw new CompileError(d, "An interrupt handler needs a body; '@ $addr' declares a routine that is already there.", "Remove 'interrupt' or the address", "E0627");
                d.IsInterrupt = true;
                return d;
            }
            case TokenKind.Asm when PeekAt(1).Kind == TokenKind.Fn:
                Advance();
                return ParseFn(isAsm: true);
            case TokenKind.Asm:
                throw new CompileError(Current,
                    "An asm block must be inside a function.", "Use 'asm fn name() { ... }' for a whole function in assembly", "E0628");
            default:
                if (LeadingOperator() is { } lead) throw lead;
                throw new CompileError(Current, $"Expected 'const', 'var', 'data', 'struct' or 'fn', found {Describe(Current)}.", "Check that statements are inside a function, and that each '{' has its '}'", "E0629");
        }
    }

    /// <summary><c>inline interrupt fn</c> or <c>interrupt inline fn</c>, at its first word (spec 6.3).</summary>
    private static CompileError InlineInterrupt(Token first) =>
        new(first, "An interrupt fn is never copied: code to copy into a handler is a plain 'inline fn', which a handler may call.", "Remove 'interrupt'", "E0965");

    /// <summary>
    /// <c>noinit</c> and <c>volatile</c> before a variable (spec 4), in any order: the words, then the
    /// variable, then the words' checks, from the one next to the variable outwards.
    /// </summary>
    private VarDecl ParseModifiedVar()
    {
        var words = new List<Token>();
        while (Current.Kind is TokenKind.Noinit or TokenKind.Volatile)
        {
            var t = Advance();
            if (!(Current.Kind is TokenKind.Var or TokenKind.Linear or TokenKind.Noinit or TokenKind.Volatile || IsIndexedWord()))
                throw new CompileError(t, t.Kind == TokenKind.Noinit ? new Message($"'noinit' goes before 'var', e.g. 'noinit var buffer: [u8; 256]'; found {Describe(Current)}.", "Write 'noinit var' or remove 'noinit'", "E0630") : new Message($"'volatile' goes before 'var', e.g. 'volatile var flags: u8 @ $C000'; found {Describe(Current)}.", "Write 'volatile var' or remove 'volatile'", "E0631"));
            words.Add(t);
        }
        var d = At(TokenKind.Var) ? ParseVar() : At(TokenKind.Linear) ? ParseLinearVar() : ParseIndexedVar();
        // An error here drops the declaration, so it is not checked too (spec 13: one error per declaration; review code-quality-syntax 18).
        foreach (var t in Enumerable.Reverse(words))
        {
            if (t.Kind == TokenKind.Noinit)
            {
                if (d.IsData) throw new CompileError(t, "'noinit' is for variables; data is never zeroed.", "Remove 'noinit'", "E0632");
                if (d.IsNoinit) throw new CompileError(t, "'noinit' is written twice.", "Remove one", "E0633");
                d.IsNoinit = true;
            }
            else
            {
                if (d.IsData) throw new CompileError(t, "'volatile' is for variables; data is read-only, so nothing changes it.", "Remove 'volatile'", "E0634");
                if (d.IsVolatile) throw new CompileError(t, "'volatile' is written twice.", "Remove one", "E0635");
                d.IsVolatile = true;
            }
        }
        return d;
    }

    /// <summary><c>export f, g</c>, or <c>export f, g @ $0900</c> in a program with main (spec 12.3).</summary>
    private void ParseExport(FileDeclarations file)
    {
        Advance();
        // export fn f() { } (Rust's pub fn, JavaScript's export function): export only lists names.
        if (At(TokenKind.Fn))
        {
            string name = PeekAt(1).Kind == TokenKind.Identifier ? PeekAt(1).Text : "f";
            throw new CompileError(Current,
                "'export' lists functions declared elsewhere, so it is not followed by 'fn'.", $"Remove 'fn' here and declare the function on its own: 'export {name}' and 'fn {name}() {{ }}'", "E0636");
        }
        do
        {
            int from = _pos;
            var f = Expect(TokenKind.Identifier, "a function name after 'export'");
            file.Add(Finish(new ExportName(f.Pos, f.Text), from));
        } while (Accept(TokenKind.Comma));
        // export f, g @ $0900: a program with main puts its jump table there (spec 12.3).
        if (At(TokenKind.At))
        {
            int from = _pos;
            var at = Advance();
            if (file.ExportTable is not null)
                throw new CompileError(at, "A program has one export table.", "Write all its functions on the 'export' line with the '@'", "E0637");
            file.Add(Finish(new ExportTable(at.Pos, ParseExpr()), from));
        }
        ExpectEndOfStatement();
    }

    private bool IsMemoryBlock()
    {
        if (!AtWord(Word.Memory)) return false;
        int i = 1;
        while (PeekAt(i).Kind == TokenKind.Newline) i++;
        return PeekAt(i).Kind == TokenKind.LBrace;
    }

    /// <summary>Where a block must follow a header, line breaks before the '{' are skipped (spec 2).</summary>
    private void SkipBreaksBeforeBrace()
    {
        int i = 0;
        while (PeekAt(i).Kind == TokenKind.Newline) i++;
        if (PeekAt(i).Kind == TokenKind.LBrace) _pos += i;
    }

    /// <summary><c>struct Name { field: type, field: type @ offset }</c>; fields are separated by ',' or line breaks.</summary>
    private StructDecl ParseStruct()
    {
        var start = Expect(TokenKind.Struct, "'struct'");
        var name = Expect(TokenKind.Identifier, "struct name");
        SkipBreaksBeforeBrace();
        Expect(TokenKind.LBrace, "'{' after the struct name");
        var fields = new List<FieldSyntax>();
        while (true)
        {
            while (Accept(TokenKind.Newline)) { }
            if (Accept(TokenKind.RBrace)) break;
            if (At(TokenKind.Eof)) throw new CompileError(start, $"Struct '{name.Text}' is not closed with '}}'.", "Add '}' after its last field", "E0643");
            var field = Expect(TokenKind.Identifier, "a field 'name: type'");
            Expect(TokenKind.Colon, "':' and the field's type");
            var type = ParseType();
            bool placed = Accept(TokenKind.At);
            if (placed && AtWord(Word.Align) && PeekAt(1).Kind == TokenKind.LParen)
                throw new CompileError(Current, "A struct field's '@' is its offset from the start of the struct, so it cannot be aligned.", "Write the offset, as in '@ 2'", "E0644");
            Expr? offset = placed ? ParseExpr() : null;
            fields.Add(new FieldSyntax(field.Pos, field.Text, type, offset) { Doc = field.Doc });
            if (Accept(TokenKind.Comma) || At(TokenKind.Newline) || At(TokenKind.RBrace)) continue;
            throw new CompileError(Current, $"Expected ',' or a line break after the field, found {Describe(Current)}.", "Separate the fields with ',' or a line break", "E0645");
        }
        ExpectEndOfStatement();
        return new StructDecl(start.Pos, name.Text, fields) { NameToken = name };
    }

    /// <summary><c>encoding</c> is a word only at the start of a top-level declaration (spec 2.1), so it is still a usable name elsewhere.</summary>
    private bool IsDefaultTarget() => AtWord(Word.Default) && Word.Is(PeekAt(1), Word.Target);

    private bool IsEncodingWord() => AtWord(Word.Encoding) && PeekAt(1).Kind == TokenKind.Identifier;

    /// <summary><c>default</c> is a word only before <c>encoding</c> (spec 2.1).</summary>
    private bool IsDefaultEncoding() => AtWord(Word.Default) && Word.Is(PeekAt(1), Word.Encoding);

    /// <summary>An encoding's name, <c>tiles</c> or <c>font.tiles</c>, and where it starts.</summary>
    private (string Name, SourcePos Pos) ParseEncodingName(string what)
    {
        var first = Expect(TokenKind.Identifier, what);
        if (!Accept(TokenKind.Dot)) return (first.Text, first.Pos);
        var member = Expect(TokenKind.Identifier, $"the name of an encoding in {first.Text} after '.'");
        return ($"{first.Text}.{member.Text}", first.Pos);
    }

    /// <summary><c>encoding name: base { 'c' = value, 'a'..='z' = value }</c> (spec 2.1).</summary>
    private EncodingDecl ParseEncoding()
    {
        var start = Advance();
        var name = Expect(TokenKind.Identifier, "the encoding's name");
        string? baseName = null;
        var basePos = default(SourcePos);
        if (Accept(TokenKind.Colon)) (baseName, basePos) = ParseEncodingName("the name of the encoding it is based on after ':'");
        SkipBreaksBeforeBrace();
        Expect(TokenKind.LBrace, "'{' after the encoding's name");
        var entries = new List<EncodingEntry>();
        while (true)
        {
            while (Accept(TokenKind.Newline)) { }
            if (Accept(TokenKind.RBrace)) break;
            if (At(TokenKind.Eof) || StartsCurrentDeclaration()) throw new CompileError(start, $"Encoding '{name.Text}' is not closed with '}}'.", "Add '}' after its last line", "E0646");
            var first = EntryChar();
            char last = first.Text[0];
            if (At(TokenKind.DotDot))
                throw new CompileError(Current, "A range of characters includes its last one.", "Write '..=', as in 'a'..='z'", "E0647");
            if (Accept(TokenKind.DotDotEq))
            {
                var lastToken = EntryChar();
                last = lastToken.Text[0];
                if (last < first.Text[0])
                    throw new CompileError(first, $"The range '{first.Text}'..='{lastToken.Text}' goes down.", $"Write the lower character first: '{lastToken.Text}'..='{first.Text}'", "E0648");
            }
            Expect(TokenKind.Eq, "'= byte' after the character");
            entries.Add(new EncodingEntry(first.Pos, first.Text[0], last, ParseExpr()));
            if (Accept(TokenKind.Comma) || At(TokenKind.Newline) || At(TokenKind.RBrace)) continue;
            throw new CompileError(Current, $"Expected ',' or a line break after the byte, found {Describe(Current)}.", "Separate the lines with ',' or a line break", "E0649");
        }
        ExpectEndOfStatement();
        return new EncodingDecl(start.Pos, name.Text, baseName, basePos, entries) { NameToken = name };

        Token EntryChar()
        {
            var t = Expect(TokenKind.Char, "a character in quotes, such as 'A'");
            if (t.Encoding is not null)
                throw new CompileError(t, "An encoding lists characters, not bytes of another encoding.", $"Remove '{t.Encoding}' before the quote", "E0650");
            if (Lexer.IsRawByte(t.Text[0]))
                throw new CompileError(t, "'\\0' and '\\$NN' are bytes, not characters, so an encoding has no code to give them.", "Write a character, such as 'A' or '\\n'", "E0651");
            return t;
        }
    }

    /// <summary><c>indexed</c> is a word only before <c>var</c> (spec 3.3), so it is still a usable name elsewhere.</summary>
    private bool IsIndexedWord() => AtWord(Word.Indexed) && PeekAt(1).Kind is TokenKind.Var or TokenKind.Linear or TokenKind.Data;

    /// <summary><c>indexed var name: [T; n]</c></summary>
    private VarDecl ParseIndexedVar()
    {
        var word = Advance();
        if (At(TokenKind.Linear))
            throw new CompileError(word, "'indexed' replaces 'linear': it stores records the same way.", "Write 'indexed var', not 'indexed linear var'", "E0652");
        if (At(TokenKind.Data))
            throw new CompileError(word, "'indexed' is for arrays of structs, which cannot be data.", "Write 'indexed var list: [Enemy; 8]'", "E0653");
        var decl = ParseVar(word);
        decl.IsIndexed = true;
        return decl;
    }

    /// <summary><c>linear var name: [T; n]</c> or <c>linear data name: [T; n] = ...</c></summary>
    private VarDecl ParseLinearVar()
    {
        var linear = Expect(TokenKind.Linear, "'linear'");
        if (AtWord(Word.Indexed))
            throw new CompileError(Current, "'indexed' replaces 'linear': it stores records the same way.", "Write 'indexed var', not 'linear indexed var'", "E0654");
        if (!At(TokenKind.Var) && !At(TokenKind.Data))
            throw new CompileError(Current, $"'linear' goes before 'var' or 'data', e.g. 'linear var list: [Enemy; 8]'; found {Describe(Current)}.", "Write 'linear var' or remove 'linear'", "E0655");
        var decl = At(TokenKind.Data) ? ParseData(linear) : ParseVar(linear);
        decl.IsLinear = true;
        return decl;
    }

    private ConstDecl ParseConst()
    {
        var start = Expect(TokenKind.Const, "'const'");
        var name = Expect(TokenKind.Identifier, "constant name");
        TypeSyntax? type = Accept(TokenKind.Colon) ? ParseType() : null;
        Expect(TokenKind.Eq, "'='");
        var value = ParseExpr();
        ExpectEndOfStatement();
        return new ConstDecl(start.Pos, name.Text, type, value) { NameToken = name };
    }

    /// <param name="first">The declaration's first word, when a word such as <c>linear</c> comes before <c>var</c>.</param>
    private VarDecl ParseVar(Token? first = null)
    {
        var start = first ?? Current;
        Expect(TokenKind.Var, "'var'");
        var name = Expect(TokenKind.Identifier, "variable name");
        TypeSyntax? type = Accept(TokenKind.Colon) ? ParseType() : null;

        var placement = ParsePlacement(allowZeroPage: true);

        Expr? init = Accept(TokenKind.Eq) ? ParseExpr() : null;
        ExpectEndOfStatement();
        return new VarDecl(start.Pos, name.Text, type, placement, init) { NameToken = name };
    }

    /// <summary>The optional <c>@ zp</c>, <c>@ align(n)</c>, <c>@ address</c> or <c>@ region</c> after a variable's type.</summary>
    private Placement ParsePlacement(bool allowZeroPage)
    {
        if (!Accept(TokenKind.At)) return Placement.None;
        if (At(TokenKind.Zp))
        {
            if (!allowZeroPage) throw new CompileError(Current, "Data is read-only and lives in the program; '@ zp' is for variables.", "Remove '@ zp', or make it a var", "E0656");
            Advance();
            return OneLocation(new Placement(PlacementKind.ZeroPage));
        }
        // 'align' is a word only after '@' (spec 4).
        if (AtWord(Word.Align))
        {
            Advance();
            Expect(TokenKind.LParen, "'(' and the alignment, as in '@ align(256)'");
            var n = ParseExpr();
            Expect(TokenKind.RParen, "')'");
            return OneLocation(new Placement(PlacementKind.Align, n));
        }
        return OneLocation(new Placement(PlacementKind.Address, ParseExpr()));
    }

    /// <summary>A second location after the first, such as <c>@ zp align(2)</c>, is an error: '@' takes one (spec 4).</summary>
    private Placement OneLocation(Placement placement)
    {
        bool second = placement.Kind == PlacementKind.Align
            ? At(TokenKind.Zp) || At(TokenKind.Identifier) || At(TokenKind.Number)
            : AtWord(Word.Align);
        if (second)
            throw new CompileError(Current,
                "'@' takes one location (an address, a region, 'zp' or 'align(n)'), and this has two.", "Remove 'align(n)', or the other location", "E0657");
        return placement;
    }

    /// <param name="first">The declaration's first word, when <c>linear</c> comes before <c>data</c>.</param>
    private VarDecl ParseData(Token? first = null)
    {
        var start = first ?? Current;
        Expect(TokenKind.Data, "'data'");
        var name = Expect(TokenKind.Identifier, "data name");
        TypeSyntax? type = Accept(TokenKind.Colon) ? ParseType() : null;
        var placement = ParsePlacement(allowZeroPage: false);
        Expect(TokenKind.Eq, "'=' and the data's value");
        var init = ParseExpr();
        ExpectEndOfStatement();
        return new VarDecl(start.Pos, name.Text, type, placement, init) { IsData = true, NameToken = name };
    }

    /// <summary>True while the body of a <c>const fn</c> is parsed, where <c>emit { ... }</c> is a statement.</summary>
    private bool _inConstFn;

    /// <summary><c>const fn name(p: int, ...) -> type { ... }</c> (spec 4.1).</summary>
    private FnDecl ParseConstFn()
    {
        var start = Expect(TokenKind.Const, "'const'");
        using var mode = new Mode<bool>(ref _inConstFn, true);
        var fn = Current.Pos;
        var f = ParseFn(first: start);
        if (f.Address is not null)
            throw new CompileError(fn, "A const fn runs at compile time and has no address.", "Remove '@' and the address, and give it a body", "E0658");
        if (f.Keeps.Count > 0)
            throw new CompileError(f.Keeps[0].Pos, "A const fn runs at compile time, so it has no registers to keep.", "Remove 'keeps'", "E0659");
        // A generator is called from asm lines, where a mnemonic is read as the instruction (review code-quality-syntax 13).
        if (f.ReturnType is null && Enum.GetNames<Mnemonic>().Contains(f.Name, StringComparer.OrdinalIgnoreCase))
            throw new CompileError(fn, $"'{f.Name}' is a 6502 instruction, so an asm line cannot call a generator of that name.", "Use another name", "E0660");
        f.IsConst = true;
        return f;
    }

    /// <param name="first">The declaration's first word, when <c>const</c> comes before <c>fn</c>.</param>
    private FnDecl ParseFn(bool isAsm = false, Token? first = null, bool isInterrupt = false)
    {
        var start = first ?? Current;
        Expect(TokenKind.Fn, "'fn'");
        var name = Expect(TokenKind.Identifier, "function name");
        Expect(TokenKind.LParen, "'('");
        var parameters = new List<ParamSyntax>();
        if (!At(TokenKind.RParen))
        {
            do
            {
                // A fixed input: a constant in place of the name, e.g. "true using carry".
                if (!((At(TokenKind.Identifier) || Lexer.IsKeyword(Current.Kind)) && PeekAt(1).Kind == TokenKind.Colon))
                {
                    var value = ParseExpr();
                    if (!At(TokenKind.Using))
                        throw new CompileError(Current, $"Expected a parameter 'name: type', or a fixed input such as 'true using carry'; found {Describe(Current)}.", "Write the parameter as 'name: type'", "E0661");
                    Advance();
                    parameters.Add(new ParamSyntax(value.Pos, "", new NamedTypeSyntax(value.Pos, ""), ParseRegister()) { FixedValue = value });
                    continue;
                }
                var pname = Expect(TokenKind.Identifier, "parameter name");
                Expect(TokenKind.Colon, "':'");
                var ptype = ParseType();
                Register? reg = Accept(TokenKind.Using) ? ParseRegister() : null;
                parameters.Add(new ParamSyntax(pname.Pos, pname.Text, ptype, reg));
            } while (Accept(TokenKind.Comma));
        }
        Expect(TokenKind.RParen, "')'");

        TypeSyntax? returnType = null;
        Register? returnUsing = null;
        SourcePos? never = null;
        if (Accept(TokenKind.Arrow))
        {
            // 'never' is a word only here (spec 6.6); no type can have that name here, since functions return no structs.
            if (AtWord(Word.Never))
            {
                never = Advance().Pos;
                if (At(TokenKind.Using))
                    throw new CompileError(Current, "A function that never returns has no value to pass in a register.", "Remove 'using' and the register", "E0958");
            }
            else
            {
                returnType = ParseType();
                if (Accept(TokenKind.Using)) returnUsing = ParseRegister();
            }
        }
        // keeps on a function with a body (spec 6.1): after the return type, before the body.
        var bodyKeeps = ParseKeeps();
        var savesPos = Current.Pos;
        var saves = ParseSaves(isInterrupt);
        if (saves is not null && (bodyKeeps.Count > 0 || At(TokenKind.Keeps)))
            throw new CompileError(bodyKeeps.Count > 0 ? bodyKeeps[0].Pos : Current.Pos, "A handler with 'saves' restores what the list says, so 'keeps' has no use beside it.", "Remove 'keeps'", "E0966");
        var excludes = ParseExcludes(isInterrupt);
        if (bodyKeeps.Count > 0 && At(TokenKind.At))
            throw new CompileError(Current, "For a routine at a fixed address, 'keeps' comes after the address.", $"Write fn {name.Text}(...) @ $addr keeps {bodyKeeps[0].Register}", "E0662");

        if (AtWord(Word.Changes))
            throw new CompileError(Current, "'changes' comes last, after the address of a routine that is already there; the compiler sees what a function with a body writes.", "Write it after the address, or remove it", "E0978");

        // A routine that already exists at a fixed address: no body.
        if (At(TokenKind.At))
        {
            var at = Advance();
            if (isAsm)
                throw new CompileError(at, "An asm fn at a fixed address is not supported yet.", "Remove 'asm' and the body to declare a routine that is already there, or remove the address", "E0663");
            var address = ParseExpr();
            var keeps = ParseKeeps();
            ParseSaves(isInterrupt);
            ParseExcludes(isInterrupt);
            var changes = ParseChanges();
            if (At(TokenKind.LBrace))
                throw new CompileError(at, "A function with a body at a fixed address is not supported yet. Without a body, it declares a routine that is already there.", "Remove the address or the body", "E0664");
            ExpectEndOfStatement();
            return new FnDecl(start.Pos, name.Text, parameters, returnType, returnUsing, new BlockStmt(at.Pos, []))
            {
                Address = address,
                Keeps = keeps,
                Changes = changes,
                Never = never,
                NameToken = name,
            };
        }

        var body = isAsm ? new BlockStmt(Current.Pos, [ParseAsmBody(isFn: true)]) : ParseBlock();
        return new FnDecl(start.Pos, name.Text, parameters, returnType, returnUsing, body) { IsAsm = isAsm, Keeps = bodyKeeps, Saves = saves, SavesPos = savesPos, Excludes = excludes, Never = never, NameToken = name };
    }

    /// <summary><c>keeps A, X, Y</c>, or nothing.</summary>
    private List<(Register Register, SourcePos Pos)> ParseKeeps()
    {
        var keeps = new List<(Register, SourcePos)>();
        if (Accept(TokenKind.Keeps))
        {
            do keeps.Add((ParseRegister(), PeekAt(-1).Pos)); while (Accept(TokenKind.Comma));
        }
        return keeps;
    }

    /// <summary><c>saves A, X, Y</c> or <c>saves none</c> on an <c>interrupt fn</c> (spec 6.3), or null without it. Both are words only here.</summary>
    private List<(Register Register, SourcePos Pos)>? ParseSaves(bool isInterrupt)
    {
        if (!AtWord(Word.Saves)) return null;
        var word = Advance();
        if (!isInterrupt)
            throw new CompileError(word, "'saves' belongs to 'interrupt fn': only a handler that the CPU runs saves registers.", "Remove 'saves'", "E0967");
        var saves = new List<(Register Register, SourcePos Pos)>();
        Token? none = null;
        do
        {
            var t = Current;
            if (AtWord(Word.None)) none ??= t;
            else switch (t.Kind == TokenKind.Identifier ? Registers.Named(t.Text) : null)
            {
                case Register.A or Register.X or Register.Y:
                    var register = Registers.Named(t.Text)!.Value;
                    if (saves.Any(s => s.Register == register))
                        throw new CompileError(t, $"{register} is listed twice after 'saves'.", "Remove one", "E0968");
                    saves.Add((register, t.Pos));
                    break;
                case Register.AX or Register.AY or Register.XY:
                    throw new CompileError(t, "'saves' lists the registers one by one, not in pairs.", $"Write {t.Text[0]}, {t.Text[1]} in place of {t.Text}", "E0969");
                case not null:
                    throw new CompileError(t, "The CPU saves the flags itself, and rti restores them, so 'saves' lists only A, X and Y.", $"Remove '{t.Text}'", "E0970");
                default:
                    throw new CompileError(t, $"Expected a register to save (A, X or Y) or 'none', found {Describe(t)}.", "Write e.g. 'saves A, X', or 'saves none'", "E0971");
            }
            Advance();
        } while (Accept(TokenKind.Comma));
        if (none is not null && saves.Count > 0)
            throw new CompileError(none.Value, "'none' stands alone after 'saves': the handler saves no register.", "Remove 'none', or the registers", "E0972");
        return saves;
    }

    /// <summary><c>excludes game_irq, irq.page</c> on an <c>interrupt fn</c> (spec 6.3), or nothing. A word only here.</summary>
    private List<(string Name, SourcePos Pos)> ParseExcludes(bool isInterrupt)
    {
        var excludes = new List<(string, SourcePos)>();
        if (!AtWord(Word.Excludes)) return excludes;
        var word = Advance();
        if (!isInterrupt)
            throw new CompileError(word, "'excludes' belongs to 'interrupt fn': it names other handlers, which never run at the same time.", "Remove 'excludes'", "E0998");
        do
        {
            if (!At(TokenKind.Identifier))
                throw new CompileError(Current, $"Expected the name of a handler after 'excludes', found {Describe(Current)}.", "Write e.g. 'excludes game_irq'", "E0999");
            var name = Advance();
            string text = name.Text;
            if (Accept(TokenKind.Dot)) text += "." + Expect(TokenKind.Identifier, $"the name of a handler in module '{name.Text}' after '.'").Text;
            excludes.Add((text, name.Pos));
        } while (Accept(TokenKind.Comma));
        if (AtWord(Word.Saves))
            throw new CompileError(Current, "'saves' comes before 'excludes'.", "Write it first: 'saves A, X excludes game_irq'", "E1000");
        return excludes;
    }

    /// <summary><c>changes $5E..=$CD, $FB</c> on a routine at a fixed address (spec 6.6), or nothing. A word only here.</summary>
    private List<ChangedMemory> ParseChanges()
    {
        var changes = new List<ChangedMemory>();
        if (!AtWord(Word.Changes)) return changes;
        Advance();
        do
        {
            if (Current.Kind is TokenKind.Newline or TokenKind.Semicolon or TokenKind.Eof)
                throw new CompileError(Current, "Expected an address that the routine writes to after 'changes'.", "Write an address or a range, as in 'changes $5E..=$CD'", "E0979");
            var first = ParseExpr();
            bool inclusive = At(TokenKind.DotDotEq);
            var last = Accept(TokenKind.DotDotEq) || Accept(TokenKind.DotDot) ? ParseExpr() : null;
            changes.Add(new ChangedMemory(first.Pos, first, last, inclusive));
        } while (Accept(TokenKind.Comma));
        if (At(TokenKind.Keeps))
            throw new CompileError(Current, "'changes' comes last.", "Move 'keeps' and its registers before 'changes'", "E0980");
        return changes;
    }

    private Register ParseRegister()
    {
        var t = Expect(TokenKind.Identifier, "a register or flag (A, X, Y, AX, AY, XY, carry, zero, negative, overflow)");
        return Registers.Named(t.Text)
            ?? throw new CompileError(t, $"Unknown register or flag '{t.Text}'.", "Use A, X, Y, AX, AY, XY, carry, zero, negative or overflow", "E0665");
    }

    private TypeSyntax ParseType()
    {
        Enter();
        int from = _pos;
        try { return Finish(ParseTypeBody(), from); }
        finally { _depth--; }
    }

    private TypeSyntax ParseTypeBody()
    {
        if (At(TokenKind.LBracket))
        {
            var start = Advance();
            var element = ParseType();
            Expect(TokenKind.Semicolon, "';'");
            Expr? length = null;
            if (AtWord(Word.Discard)) Advance();
            else length = ParseExpr();
            Expect(TokenKind.RBracket, "']'");
            return new ArrayTypeSyntax(start.Pos, element, length);
        }
        var name = Expect(TokenKind.Identifier, "a type");
        if (name.Text == Word.Ptr && (At(TokenKind.Identifier) || At(TokenKind.LBracket)))
            return new PointerTypeSyntax(name.Pos, ParseType());
        // A struct type in a module: c64.Vic (the checker reports a missing import).
        if (At(TokenKind.Dot) && PeekAt(1).Kind == TokenKind.Identifier)
        {
            Advance();
            return new NamedTypeSyntax(name.Pos, name.Text + "." + Expect(TokenKind.Identifier, $"a type name in module '{name.Text}' after '.'").Text);
        }
        return new NamedTypeSyntax(name.Pos, name.Text);
    }
}
