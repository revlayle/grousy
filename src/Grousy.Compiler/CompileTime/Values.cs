using System.Globalization;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.CompileTime;

/// <summary>The kinds of compile-time values (spec 4.1). None of them exists at run time.</summary>
internal enum CtKind { Int, Real, Bool, Label, Array, Record }

/// <summary>A compile-time type: <c>int</c>, <c>real</c>, <c>bool</c>, <c>label</c>, or an array of one of them.</summary>
internal sealed class CtType
{
    public static readonly CtType Int = new(CtKind.Int), Real = new(CtKind.Real), Bool = new(CtKind.Bool), Label = new(CtKind.Label),
        Record = new(CtKind.Record);

    public CtKind Kind { get; }
    /// <summary>For an array: the elements' type.</summary>
    public CtType? Element { get; }

    private CtType(CtKind kind, CtType? element = null) => (Kind, Element) = (kind, element);

    public static CtType ArrayOf(CtType element) => new(CtKind.Array, element);

    public override string ToString() => Kind == CtKind.Array ? $"[{Element}; _]" : Kind.ToString().ToLowerInvariant();
}

/// <summary>A value computed at compile time.</summary>
internal abstract class CtValue
{
    public abstract CtType Type { get; }
    /// <summary>A copy that shares nothing that can change: arrays are values (spec 4.1).</summary>
    public virtual CtValue Copy() => this;
}

internal sealed class CtInt(long value) : CtValue
{
    public long Value { get; } = value;
    public override CtType Type => CtType.Int;
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

internal sealed class CtReal(double value) : CtValue
{
    public double Value { get; } = value;
    public override CtType Type => CtType.Real;
    /// <summary>With a decimal point, so that a whole number reads as a real: 1.0, not 1.</summary>
    public override string ToString()
    {
        string text = Value.ToString("R", CultureInfo.InvariantCulture);
        return text.Contains('.') || text.Contains('E') ? text : text + ".0";
    }
}

internal sealed class CtBool : CtValue
{
    public static readonly CtBool True = new(true), False = new(false);
    public bool Value { get; }
    private CtBool(bool value) => Value = value;
    public static CtBool Of(bool value) => value ? True : False;
    public override CtType Type => CtType.Bool;
    public override string ToString() => Value ? "true" : "false";
}

/// <summary>
/// A label (spec 4.1): an address decided when the program is placed. Made by <c>label()</c> in a
/// generator and placed by <c>emit { name: }</c>; or the address of a global, data or function
/// (<c>addr(name)</c>), placed by the compiler; or a <c>.label</c> of the asm block that calls the
/// generator, written as an argument on the call line and placed by that block.
/// </summary>
internal sealed class CtLabel(int id, SourcePos made) : CtValue
{
    /// <summary>For a label() value: its number, unique in the asm block. 0 for the other kinds.</summary>
    public int Id { get; } = id;
    /// <summary>Where it was made.</summary>
    public SourcePos Made { get; } = made;
    /// <summary>For <c>addr(name)</c>: the variable, data or function, and the name written.</summary>
    public Symbol? Address { get; init; }
    public string? AddressName { get; init; }
    /// <summary>For a label of the calling block: its name, with the dot (<c>.done</c>).</summary>
    public string? BlockLabel { get; init; }
    /// <summary>Bytes added to the address: <c>addr(back) + 1</c> is the label of <c>back</c> with offset 1.</summary>
    public long Offset { get; init; }
    public override CtType Type => CtType.Label;
    /// <summary>The same label with <paramref name="delta"/> more bytes of offset.</summary>
    public CtLabel Plus(long delta) => new(Id, Made) { Address = Address, AddressName = AddressName, BlockLabel = BlockLabel, Offset = Offset + delta };
    public override string ToString() => $"label {Id}";
}

/// <summary>An array of fixed length (spec 4.1): its elements all have <see cref="Element"/>'s type.</summary>
internal sealed class CtArray(CtValue[] items, CtType element) : CtValue
{
    public CtValue[] Items { get; } = items;
    public CtType Element { get; } = element;
    public override CtType Type => CtType.ArrayOf(Element);
    public override CtValue Copy() => new CtArray(Items.Select(i => i.Copy()).ToArray(), Element);
    public override string ToString() => $"an array of {Items.Length}";
}

/// <summary>
/// A record of a <c>data</c> table, or one inside another, read field by field (spec 4.1). It is never the value of an expression:
/// <see cref="Interpreter"/> takes a field of it, or reports it.
/// </summary>
/// <param name="read">The value of a field by its name; null if there is none.</param>
internal sealed class CtRecord(StructSymbol type, Func<string, CtValue?> read) : CtValue
{
    public StructSymbol Struct { get; } = type;
    public CtValue? Field(string name) => read(name);
    public override CtType Type => CtType.Record;
}

/// <summary>What the interpreter needs from the checker: the program's names, outside the const fn's own variables.</summary>
internal interface ICompileTimeHost
{
    /// <summary>
    /// The value of a top-level name in <paramref name="module"/> (null: where the evaluation started): a
    /// constant, a module parameter or a data table. Null if there is no such name; an error for a name
    /// compile-time code cannot read.
    /// </summary>
    /// <param name="inConstFn">The name is read in a const fn's body, for the wording of errors.</param>
    CtValue? Read(Module? module, string name, SourcePos pos, bool inConstFn);
    /// <summary>The const fn named, or null if there is none; an error for a function that runs on the 6502.</summary>
    ConstFnSymbol? ConstFn(Module? module, string name, SourcePos pos);
    long SizeOf(Module? module, string type, SourcePos pos);
    /// <summary>The value of <c>offset(T.field)</c> (spec 10), with the names in <paramref name="module"/>.</summary>
    long OffsetOf(Module? module, CallExpr c);
    /// <summary>The symbol a name in an emitted instruction names in <paramref name="module"/>: a variable, data or function.</summary>
    Symbol? Symbol(Module? module, string name);
    /// <summary>The global, data or function that <c>addr(name)</c> names in a const fn (spec 4.1); an error for anything else.</summary>
    Symbol AddressOf(Module? module, string name, SourcePos pos);
    long Encode(Module? module, CharExpr c);
}
