using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Semantics;

/// <summary>The bytes of a global's initial value: strings, files, lists, struct literals and addresses (spec 3.3, 4, 4.1).</summary>
internal sealed partial class Checker
{
    /// <summary>The file whose bytes are a global's initial value, <c>include_bytes("name")</c>, or null.</summary>
    private static StringExpr? FileOf(VarDecl decl) =>
        decl.Init is CallExpr { Name: "include_bytes", Args: [StringExpr file] } ? file : null;

    /// <summary>
    /// The length that <c>linear data waves: [Wave; _] = include_bytes("waves.bin")</c> takes from the file: its whole records (spec 4.1).
    /// Null when the elements are not structs.
    /// </summary>
    private int? RecordsInFile(VarDecl decl, byte[] bytes)
    {
        if (FileOf(decl) is not { } file || decl.TypeSyntax is not ArrayTypeSyntax array || ResolveType(array.Element) is not { IsStruct: true } record) return null;
        if (!decl.IsLinear && !decl.IsIndexed) throw NotWholeRecords(decl, record);
        if (bytes.Length % record.Size != 0)
            throw new CompileError(file, $"'{file.Text}' has {bytes.Length} bytes, which is not a whole number of {record} records of {record.Size} bytes.", $"Use a file whose size is a multiple of {record.Size}", "E0995");
        return bytes.Length / record.Size;
    }

    /// <summary>A struct, or an array of whole structs, whose bytes are a file's (spec 4.1): exactly as many as it has.</summary>
    private static void CheckRecordFile(VarDecl decl, GrousyType type, int length, StringExpr file)
    {
        if (type.IsStructArray && !type.Linear) throw NotWholeRecords(decl, type.Element!);
        if (type.Size == length) return;
        int size = type.IsStruct ? type.Size : type.Element!.Size, records = length / size;
        throw new CompileError(file,
            $"'{file.Text}' has {length} byte{(length == 1 ? "" : "s")}, but '{decl.Name}' is {type}, {type.Size} bytes" + (type.IsStruct ? "." : $" ({type.Length} records of {size})."),
            type.IsStructArray && length % size == 0 && records <= 256 ? $"Change the length to {records}, or write '_' to take it from the file" : $"Use a file of {type.Size} bytes", "E0996");
    }

    private static CompileError NotWholeRecords(VarDecl decl, GrousyType record) =>
        new(decl.Init!, $"'{decl.Name}' is stored as one table for each byte of a {record}, so a file of whole records does not match it.",
            $"Declare it with 'linear {(decl.IsData ? "data" : "var")} {decl.Name}'", "E0997");

    /// <summary>The bytes of a string literal or <c>include_bytes()</c>, or null for other initializers.</summary>
    private byte[]? ByteSource(Expr init)
    {
        switch (init)
        {
            case StringExpr s:
                if (s.Text.Length == 0) throw new CompileError(s, "A string must have at least one character.", "Write at least one", "E0360");
                var encoding = EncodingOf(s.Encoding, s.Pos);
                return s.Text.Select(c => (byte)Encode(c, encoding, s.Pos)).ToArray();
            case CallExpr { Name: "include_bytes" } call:
                return IncludeBytes(call);
            default:
                return null;
        }
    }

    /// <summary>The encoding named by a literal's prefix, or the target's default.</summary>
    private CharEncoding EncodingOf(string? prefix, SourcePos pos) =>
        prefix is null ? DefaultEncodingFor(_module, pos) : NamedEncoding(prefix, pos);

    private static int Encode(char c, CharEncoding encoding, SourcePos pos)
    {
        if (Lexer.IsRawByte(c)) return c - Lexer.RawByteBase;
        if (encoding.Encode(c) is int value) return value;
        string shown = c == '\n' ? "\\n" : c.ToString();
        throw new CompileError(pos, $"'{shown}' has no code in the {encoding.Name} encoding.", "Write the byte as \\$NN", "E0361");
    }

    private byte[] IncludeBytes(CallExpr call)
    {
        if (call.Args is not [StringExpr { Encoding: null } file])
            throw new CompileError(call, "include_bytes() takes a file name in quotes.", "Write include_bytes(\"file.bin\")", "E0362");
        var path = Path.Combine(_module.Directory, file.Text);
        byte[] bytes;
        try
        {
            bytes = _files.ReadBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new CompileError(file, $"Cannot read '{file.Text}' ({path}): {e.Message.TrimEnd('.')}.", "Check the file name, relative to the source file", "E0363");
        }
        if (bytes.Length == 0) throw new CompileError(file, $"'{file.Text}' is empty.", "Use a file with at least one byte", "E0364");
        return bytes;
    }

    /// <param name="target">Collects the function addresses (<c>addr(f)</c>) in the value.</param>
    private byte[] ConstantBytes(Expr init, GrousyType type, VariableSymbol target, int at = 0)
    {
        if (type.IsStruct) return StructBytes(init, type, target, at);
        if (type.IsArray)
        {
            if (init is not ArrayLiteralExpr list)
            {
                if (IsCompileTimeArray(init)) return ArrayBytes(CompileTimeArray(init), type, init.Pos);
                throw new CompileError(init, "An array must be initialized with [ ... ].", "Write the elements in brackets", "E0373");
            }
            if (list.Elements.Count != type.Length)
                throw new CompileError(init, $"Expected {type.Length} values, found {list.Elements.Count}.", $"Change the length to {list.Elements.Count}, or write '_' to take it from the list", "E0374");
            var bytes = new List<byte>();
            foreach (var e in list.Elements) bytes.AddRange(ConstantBytes(e, type.Element!, target, at + bytes.Count));
            return bytes.ToArray();
        }

        if (init is StructLiteralExpr lit) throw LiteralForScalar(lit, type, null);
        if (UsesAddr(init)) return AddressBytes(init, type, target, at);
        CheckExpr(init);
        Coerce(init, type);
        if (init.ConstValue is not long value)
            throw new CompileError(init, "A global's initial value must be known at compile time.", "Assign it at the start of main instead", "E0375");
        return type.Size == 1 ? [(byte)value] : [(byte)value, (byte)(value >> 8)];
    }

    /// <summary>A struct literal where a number, bool or pointer is expected; <paramref name="field"/> names the field, if any.</summary>
    private static CompileError LiteralForScalar(StructLiteralExpr lit, GrousyType type, string? field)
    {
        if (!type.IsPointer) return new CompileError(lit, $"Expected {type}, found a {lit.StructName} literal.", "Use a struct literal only for a struct", "E0376");
        string what = field is null ? "This value" : $"'{field}'";
        string write = field is null ? "addr(name)" : $"{field} = addr(name)";
        return new CompileError(lit,
            $"{what} is {type}, an address, not a {lit.StructName}.", $"Declare the record as data and write '{write}'", "E0377");
    }

    /// <summary>
    /// The bytes of a struct literal (spec 3.3), in the record's memory layout; fields not listed are 0.
    /// <paramref name="at"/> is the record's first byte in the global's value, for addresses filled in later.
    /// </summary>
    private byte[] StructBytes(Expr init, GrousyType type, VariableSymbol target, int at)
    {
        var s = type.Struct!;
        var named = s.Fields.Where(f => f.Name != "_").Select(f => f.Name).ToList();
        if (init is not StructLiteralExpr lit)
            throw new CompileError(init,
                $"A {s.Name} is initialized with a struct literal.", $"Write '{s.Name} {{ {named.FirstOrDefault() ?? "field"} = ... }}'", "E0378");
        var written = ResolveType(new NamedTypeSyntax(lit.Pos, lit.StructName));
        if (!written.IsStruct)
            throw new CompileError(lit, $"'{lit.StructName}' is not a struct, so '{lit.StructName} {{ ... }}' is not a struct literal.", "Check the spelling of the struct name", "E0379");
        if (written.Struct != s)
            throw new CompileError(lit, $"This is a {written.Struct!.Name} literal, but the value here is a {s.Name}.", $"Write '{s.Name} {{ ... }}'", "E0380");
        var bytes = new byte[s.Size];
        var given = new HashSet<string>();
        foreach (var f in lit.Fields)
        {
            if (f.Name == "_")
                throw new CompileError(f.Pos, "'_' is padding, which has no value; fields not listed are 0.", "Remove '_ = ...'", "E0381");
            var field = s.Field(f.Name)
                ?? throw new CompileError(f.Pos, $"'{s.Name}' has no field '{f.Name}'.", $"Use one of its fields: {string.Join(", ", named)}", "E0382");
            if (!given.Add(f.Name))
                throw new CompileError(f.Pos, $"'{f.Name}' is given twice in this {s.Name} literal.", "Remove one", "E0383");
            FieldBytes(f.Value, field, target, bytes, at);
        }
        return bytes;
    }

    /// <summary>
    /// One field's value into <paramref name="record"/>: a nested literal, a list or string for an array
    /// field (an array of 16-bit values split into low and high bytes inside the record, spec 3.3), or a
    /// value as any initial value of the field's type allows.
    /// </summary>
    private void FieldBytes(Expr value, StructField field, VariableSymbol target, byte[] record, int at)
    {
        var type = field.Type;
        int offset = field.Offset;
        if (type.IsStruct)
        {
            StructBytes(value, type, target, at + offset).CopyTo(record, offset);
            return;
        }
        if (!type.IsArray)
        {
            if (value is StructLiteralExpr lit) throw LiteralForScalar(lit, type, field.Name);
            ScalarInto(value, type, target, record, offset, type.Size == 2 ? offset + 1 : null, at);
            return;
        }
        int n = type.Length;
        var element = type.Element!;
        if (ByteSource(value) is { } text)
        {
            if (element.Size != 1 || !element.IsInteger)
                throw new CompileError(value, $"A string is a [u8; {text.Length}] array, but the field '{field.Name}' is {type}.", $"Change the field to [u8; {text.Length}]", "E0384");
            if (text.Length != n)
                throw new CompileError(value, $"The field '{field.Name}' is {type}: expected {n} bytes, found {text.Length}.", $"Write a string of {n} characters", "E0385");
            text.CopyTo(record, offset);
            return;
        }
        if (IsCompileTimeArray(value))
        {
            // An array from a const fn, repeat() or a list built with for (spec 3.3).
            var array = CompileTimeArray(value);
            if (array.Items.Length != n)
                throw new CompileError(value, $"The field '{field.Name}' is {type}: expected {n} values, found an array of {array.Items.Length}.", $"Return an array of {n} values", "E0386");
            var items = ArrayBytes(array, type, value.Pos);
            for (int i = 0; i < n; i++)
            {
                record[offset + i] = items[i * element.Size];
                if (element.Size == 2) record[offset + n + i] = items[i * 2 + 1];
            }
            return;
        }
        if (value is not ArrayLiteralExpr list)
            throw new CompileError(value, $"The field '{field.Name}' is {type}, so its value is a list or an array from a const fn.", $"Write [ ... ] with {n} values", "E0387");
        if (list.Elements.Count != n)
            throw new CompileError(value, $"The field '{field.Name}' is {type}: expected {n} values, found {list.Elements.Count}.", $"Write {n} values", "E0388");
        for (int i = 0; i < n; i++)
            ScalarInto(list.Elements[i], element, target, record, offset + i, element.Size == 2 ? offset + n + i : null, at);
    }

    /// <summary>A number, bool or pointer into <paramref name="record"/>: the low byte at <paramref name="lo"/>, the high byte (if any) at <paramref name="hi"/>.</summary>
    private void ScalarInto(Expr e, GrousyType type, VariableSymbol target, byte[] record, int lo, int? hi, int at)
    {
        if (e is StructLiteralExpr lit) throw LiteralForScalar(lit, type, null);
        if (UsesAddr(e))
        {
            AddressBytes(e, type, target, at + lo, hi is { } h ? at + h : null);
            return;
        }
        var bytes = ConstantBytes(e, type, target);
        record[lo] = bytes[0];
        if (hi is { } high) record[high] = bytes[1];
    }

    /// <summary>The error for a struct literal outside an initial value of a global or data (spec 3.3).</summary>
    private static CompileError StructLiteralInCode(StructLiteralExpr lit, string? name)
    {
        string example = lit.Fields.FirstOrDefault() is { } f
            ? $"{name ?? "s"}.{f.Name} = {Describe(f.Value) ?? "..."}"
            : $"{name ?? "s"}.field = ...";
        return new CompileError(lit,
            "A struct literal is only the initial value of a global or of data: structs are never copied, so here it would be stores at run time.", $"Assign the fields one by one, e.g. '{example}'", "E0389");
    }

    /// <summary>
    /// An address in an initial value (spec 4): <c>addr()</c> of a function, global, data or field of a
    /// struct global, alone, plus or minus a constant, or its <c>.lo</c> / <c>.hi</c>. Filled in when the
    /// program is placed; the bytes are zeros until then.
    /// </summary>
    /// <param name="highAt">Where the high byte of a whole address goes, when not right after the low byte (a 16-bit array field, split inside its record).</param>
    private byte[] AddressBytes(Expr init, GrousyType type, VariableSymbol target, int at, int? highAt = null)
    {
        var part = AddressPart.Word;
        var e = init;
        if (init is MemberExpr { Member: "lo" or "hi" } half)
        {
            part = half.Member == "lo" ? AddressPart.Low : AddressPart.High;
            e = half.Target;
            if (type.Kind != TypeKind.U8)
                throw new CompileError(init, $"'.{half.Member}' of an address is one byte, a u8, but this value is {type}.", "Use a [u8; n] table, or the whole address", "E0390");
        }
        CheckExpr(e);
        if (part == AddressPart.Word) Coerce(e, type);
        if (Placed(e) is not var (function, variable, offset))
            throw new CompileError(init,
                "An address in an initial value is filled in when the program is placed, so it can only be used alone, plus or minus a constant, or as .lo / .hi.", "Assign other values at the start of main", "E0391");
        // Overlays in one area share their memory: the other one's code or data is not there while this one is loaded (spec 8.5).
        var (otherModule, name) = function is not null ? (function.Module, function.Name) : (variable!.Module, variable.QualifiedName);
        if (function is not null ? NotPresentWith(function, target.OverlayArea, target.OverlayUnit) : NotPresentWith(variable!, target.OverlayArea, target.OverlayUnit))
            throw new CompileError(init,
                $"'{name}' is in {otherModule!.Name}, which is {NeverTogether(otherModule, target.Module!)} as {target.Module!.Name}. They are never loaded together, so the address would point at the wrong memory.", "Take the address in resident code, or put one of them in another area", "E0392");
        var (fillVariable, fillOffset) = (variable?.AliasOf ?? variable, (int)offset + (variable?.AliasOffset ?? 0));
        if (part == AddressPart.Word && highAt is { } h && h != at + 1)
        {
            target.AddressFills.Add(new AddressFill(at, function, fillVariable, fillOffset, AddressPart.Low));
            target.AddressFills.Add(new AddressFill(h, function, fillVariable, fillOffset, AddressPart.High));
        }
        else target.AddressFills.Add(new AddressFill(at, function, fillVariable, fillOffset, part));
        return new byte[part == AddressPart.Word ? 2 : 1];
    }

    /// <summary>What an address in an initial value names, with its constant offset; null for any other use of an address.</summary>
    private static (FunctionSymbol? Function, VariableSymbol? Variable, long Offset)? Placed(Expr e)
    {
        switch (e)
        {
            case CallExpr { FunctionAddress: { } f }: return (f, null, 0);
            case CallExpr { AddressOf: { } v }: return (null, v, 0);
            case CastExpr { Type.Size: 2 } c: return Placed(c.Operand);
            case BinaryExpr { Op: TokenKind.Plus } b when b.Right.ConstValue is long r && Placed(b.Left) is var (f1, v1, o1): return (f1, v1, o1 + r);
            case BinaryExpr { Op: TokenKind.Plus } b when b.Left.ConstValue is long l && Placed(b.Right) is var (f2, v2, o2): return (f2, v2, o2 + l);
            case BinaryExpr { Op: TokenKind.Minus } b when b.Right.ConstValue is long r && Placed(b.Left) is var (f3, v3, o3): return (f3, v3, o3 - r);
            default: return null;
        }
    }

    /// <summary>Whether the expression has an <c>addr()</c> in it, before it is checked.</summary>
    private static bool UsesAddr(Expr e) => e.Descendants().Any(n => n is CallExpr { Name: "addr" });
}
