using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Semantics;

/// <summary>Expressions: operators, pointers, addresses and calls.</summary>
internal sealed partial class Checker
{
    // ---------- Expressions ----------

    private long Weight() => (long)Math.Pow(8, Math.Min(_body.LoopDepth, 5));

    private void CheckExpr(Expr e)
    {
        // A whole expression with a compile-time part is computed by the interpreter (spec 4.1).
        if (!InRuntimeCode && e is BinaryExpr or UnaryExpr or MemberExpr or IndexExpr && NeedsInterpreter(e))
        {
            EvaluateConstant(e);
            return;
        }
        switch (e)
        {
            case NumberExpr n:
                e.Type = GrousyType.IntLiteral;
                e.ConstValue = n.Value;
                break;

            case BoolExpr b:
                e.Type = GrousyType.Bool;
                e.ConstValue = b.Value ? 1 : 0;
                break;

            case CharExpr ch:
                e.Type = GrousyType.IntLiteral;
                e.ConstValue = Encode(ch.Value, EncodingOf(ch.Encoding, ch.Pos), ch.Pos);
                break;

            case StructLiteralExpr lit:
                throw StructLiteralInCode(lit, null);

            case RealExpr or ListForExpr:
                EvaluateConstant(e);
                break;

            case StringExpr:
                throw new CompileError(e, "A string can only be the value of data or a global array.", "Declare it as data, e.g. 'data HI = \"HI\"', and pass addr(HI), len(HI)", "E0421");

            case NameExpr n: CheckName(n); break;
            case UnaryExpr u: CheckUnary(u); break;
            case BinaryExpr b: CheckBinary(b); break;
            case CallExpr c: CheckCall(c); break;
            case IndexExpr ix: CheckIndex(ix); break;
            case MemberExpr m: CheckMember(m); break;
            case CastExpr c: CheckCast(c); break;

            case ArrayLiteralExpr:
                throw new CompileError(e, "An array literal can only be used to initialize a global array.", "Declare the list as data, and read it from there", "E0422");

            default:
                throw new InvalidOperationException(e.GetType().Name);
        }
    }

    /// <summary>A name: a constant, a variable, or an error for a function or type used as a value.</summary>
    private void CheckName(NameExpr n)
    {
        switch (Named(n.Bound, n.Name) ?? Lookup(n.Name))
        {
            case null when n.Name is "PI" or "TAU":
                EvaluateConstant(n);
                break;
            case null: throw NotDeclared(n.Name, n.Pos);
            case ConstFnSymbol:
                throw new CompileError(n, $"'{n.Name}' is a const fn;", "Call it with ()", "E0423");
            case ConstSymbol { Real: not null }:
                if (InRuntimeCode) throw InRuntime(n);
                EvaluateConstant(n);
                break;
            case ConstSymbol c:
                // An integer constant, typed or not, is computed exactly in constant expressions (spec 3.1).
                n.ConstValue = c.Value;
                if (c.Type.IsInteger) { n.Type = GrousyType.IntLiteral; n.ConstType = c.Type; n.ConstTypeFrom = c.Name; }
                else { n.Type = c.Type; n.IsBitPattern = c.IsBitPattern; }
                break;
            case VariableSymbol v:
                n.Symbol = v;
                UseGlobal(v, n.Pos);
                n.Type = v.Type;
                v.Weight += Weight();
                if (v.Type.IsStruct) n.Place = new StructPlace(PlaceKind.Memory, 0, Base: v);
                break;
            case FunctionSymbol:
                throw new CompileError(n, $"'{n.Name}' is a function;", "Call it with ()", "E0424");
            case StructSymbol:
                throw new CompileError(n, $"'{n.Name}' is a struct type, not a value.", $"Use sizeof({n.Name}) for its size, or a variable of the type", "E0425");
        }
    }

    /// <summary><c>a[i]</c>: an element of an array, or the target of a pointer.</summary>
    private void CheckIndex(IndexExpr ix)
    {
        CheckExpr(ix.Target);
        CheckExpr(ix.Index);
        Coerce(ix.Index, GrousyType.U8);
        if (CheckArrayFieldIndex(ix)) return;
        var indexed = Unwrap(ix.Target);
        if (ix.Target.Type.IsPointer)
        {
            var element = ix.Target.Type.Element!;
            if (element.IsStruct)
                throw new CompileError(ix,
                    "A pointer to a struct cannot be indexed: p[i] would need a multiply by the struct size.", $"Move the pointer instead: p = p + sizeof({element})", "E0426");
            if (element.Size == 2 && ix.Index.ConstValue is > 127)
                throw new CompileError(ix.Index,
                    $"Index {ix.Index.ConstValue} is too large: p[i] reaches 256 bytes, which is 128 {element} values.", "Move the pointer forward first: p + 256", "E0427");
            if (indexed is NameExpr { Symbol: { AliasOf: null } pv }) pv.Dereferenced = true;
            ix.Type = element;
            return;
        }
        if (indexed is not NameExpr { Symbol: VariableSymbol arr } || !arr.Type.IsArray)
            throw new CompileError(ix, "Only arrays and pointers can be indexed.", "Use .lo or .hi for a byte of a 16-bit value", "E0428");
        if (arr.Type.IsStructArray)
        {
            CheckRecordIndex(ix, arr);
            return;
        }
        if (arr.Type.Length > 256)
            throw new CompileError(ix,
                $"'{arr.Name}' has {arr.Type.Length} elements, too many for a u8 index.", $"Read it through a pointer: addr({arr.Name})", "E0429");
        CheckConstantIndex(ix, arr);
        CheckLoopIndex(ix.Index, arr.Name, arr.Type.Length);
        ix.Type = arr.Type.Element!;
        if (arr.Type.Linear) ix.Lowered = LinearIndex(ix);
    }

    private static void CheckConstantIndex(IndexExpr ix, VariableSymbol arr)
    {
        if (ix.Index.ConstValue is long idx && idx >= arr.Type.Length)
            throw new CompileError(ix.Index, $"Index {idx} is past the end of '{arr.Name}' (length {arr.Type.Length}).", $"Use an index below {arr.Type.Length}", "E0430");
    }

    /// <summary><c>.lo</c>, <c>.hi</c>, or a field of a struct.</summary>
    private void CheckMember(MemberExpr m)
    {
        // addr(x).lo / .hi are the bytes of the address, even for a struct with a field named lo (spec 3.4).
        if (m.Member is "lo" or "hi" && m.Target is CallExpr { Name: "addr" } address)
            m.Target = new CastExpr(address.Pos, address, new NamedTypeSyntax(address.Pos, "u16"));
        CheckMemberTarget(m);
        CheckExpr(m.Target);
        // So are those of addr(x) plus or minus a constant, the forms an initial value allows (question 84).
        if (m.Member is "lo" or "hi" && m.Target is BinaryExpr { Type.IsPointer: true } && Placed(m.Target) is not null)
            m.Target = new CastExpr(m.Target.Pos, m.Target, new NamedTypeSyntax(m.Target.Pos, "u16")) { Type = GrousyType.U16 };
        if (m.Target.Type.IsStruct || m.Target.Type is { IsPointer: true, Element.IsStruct: true })
        {
            CheckField(m);
            return;
        }
        if (m.Member is not ("lo" or "hi"))
            throw new CompileError(m, $"Unknown member '.{m.Member}'.", "Use .lo or .hi, or a field of a struct", "E0431");
        // A typed 16-bit constant keeps its size (LINE.hi with LINE: u16 = 250 is 0), and so does an
        // untyped one, whatever its value (BASE.hi with BASE = $C0 is 0); a typed u8 or i8 is one byte.
        if (m.Target.Type.Kind == TypeKind.IntLiteral)
            Coerce(m.Target, m.Target.ConstType switch
            {
                { Size: 2 } wide => wide,
                null => m.Target.ConstValue < 0 ? GrousyType.I16 : GrousyType.U16,
                _ => LiteralType(m.Target),
            });
        if (m.Target.Type.IsPointer)
            throw new CompileError(m, $".{m.Member} needs a number;", $"Convert the pointer first: (p as u16).{m.Member}", "E0432");
        if (m.Target.Type.Size != 2 || !m.Target.Type.IsInteger)
            throw new CompileError(m, $".{m.Member} needs a 16-bit value, not {m.Target.Type}.", $"Remove '.{m.Member}': a {m.Target.Type} is one byte already", "E0433");
        m.Type = GrousyType.U8;
        if (m.Target.ConstValue is long mv)
            m.ConstValue = m.Member == "lo" ? mv & 0xFF : (mv >> 8) & 0xFF;
    }

    /// <summary><c>x as T</c> (spec 3.5).</summary>
    private void CheckCast(CastExpr c)
    {
        CheckExpr(c.Operand);
        RequireValue(c.Operand);
        var target = ResolveType(c.Target);
        var source = c.Operand.Type;
        if (!target.IsScalar) throw new CompileError(c, $"Cannot convert to {target}.", "Convert to a number, bool or pointer type", "E0434");
        if (target.Kind == TypeKind.Bool)
            throw new CompileError(c, "Numbers cannot be converted to bool;", "Compare instead, e.g. 'x != 0'", "E0435");
        if (target.IsPointer || source.IsPointer)
        {
            // Pointers convert to other pointers and to and from u16, with no code.
            if (source.Kind == TypeKind.IntLiteral) Coerce(c.Operand, GrousyType.U16);
            else if (!(source.IsPointer || source.Kind == TypeKind.U16))
                throw new CompileError(c, $"Cannot convert {source} to {target}; only u16 and pointers convert to a pointer.", "Convert to u16 first", "E0436");
            if (!(target.IsPointer || target.Kind == TypeKind.U16))
                throw new CompileError(c, $"Cannot convert {source} to {target}; a pointer converts only to u16 or another pointer.", "Convert to u16 first, then take .lo or .hi", "E0437");
        }
        else if (source.Kind == TypeKind.IntLiteral && c.Operand.ConstValue is long big && (big < -32768 || big > 65535))
        {
            // 'as' never checks a value: it keeps the low bits, of a constant of any size too (spec 3.5).
            c.Operand.ConstValue = Normalize(big, target);
            c.Operand.Type = target;
        }
        else if (source.Kind == TypeKind.IntLiteral)
            Coerce(c.Operand, c.Operand.IsBitPattern && c.Operand.ConstValue < 0 ? target : LiteralType(c.Operand));
        else if (!source.IsScalar)
            throw new CompileError(c, $"Cannot convert {source} to {target}.", "Convert one element or field of it instead", "E0438");
        c.Type = target;
        if (c.Operand.ConstValue is long cv) c.ConstValue = Normalize(cv, target);
    }

    private void CheckUnary(UnaryExpr u)
    {
        CheckExpr(u.Operand);
        RequireValue(u.Operand);
        var t = u.Operand.Type;
        long? v = u.Operand.ConstValue;
        switch (u.Op)
        {
            case TokenKind.Bang:
                if (t.Kind != TypeKind.Bool) throw new CompileError(u, "'!' needs a bool;", "Use '~' to flip bits", "E0439");
                u.Type = GrousyType.Bool;
                if (v is not null) u.ConstValue = v == 0 ? 1 : 0;
                return;
            case TokenKind.Minus or TokenKind.Plus:
                if (t.Kind == TypeKind.IntLiteral)
                {
                    u.Type = t;
                    u.ConstValue = u.Op == TokenKind.Minus ? ConstNegate(u.Pos, v!.Value) : v;
                    KeepConstType(u, u.Operand);
                    u.IsBitPattern = u.Op == TokenKind.Plus && u.Operand.IsBitPattern;
                    return;
                }
                if (!t.IsInteger) throw new CompileError(u, $"Unary '{(u.Op == TokenKind.Minus ? "-" : "+")}' needs a number.", "Use '!' to negate a bool", "E0440");
                u.Type = t;
                if (v is not null) u.ConstValue = Normalize(u.Op == TokenKind.Minus ? -v.Value : v.Value, t);
                return;
            case TokenKind.Tilde:
                if (t.Kind == TypeKind.IntLiteral)
                {
                    // Exact, and negative: it takes the width of the type it is used as (x & ~$0F on a u8 is and #$F0).
                    u.Type = t;
                    u.ConstValue = ~v!.Value;
                    KeepConstType(u, u.Operand);
                    u.IsBitPattern = true;
                    return;
                }
                if (!t.IsInteger) throw new CompileError(u, "'~' needs a number;", "Use '!' for bool", "E0441");
                u.Type = t;
                if (v is not null) u.ConstValue = Normalize(~v.Value, t);
                return;
        }
        throw new InvalidOperationException();
    }

    private void CheckBinary(BinaryExpr b)
    {
        CheckExpr(b.Left);
        CheckExpr(b.Right);
        // Before an operand is converted to the other's type, which for a void call said "Expected void, found a number".
        RequireValue(b.Left);
        RequireValue(b.Right);
        long? l = b.Left.ConstValue, r = b.Right.ConstValue;
        if ((b.Left.Type.IsStruct || b.Right.Type.IsStruct)
            && b.Op is not (TokenKind.EqEq or TokenKind.NotEq or TokenKind.Less or TokenKind.LessEq or TokenKind.Greater or TokenKind.GreaterEq))
            throw new CompileError(b, "A struct is not a number;", $"Use one of its fields, e.g. s.x {OpText(b.Op)} 1", "E0442");

        switch (b.Op)
        {
            case TokenKind.AmpAmp or TokenKind.PipePipe:
                if (b.Left.Type.Kind != TypeKind.Bool || b.Right.Type.Kind != TypeKind.Bool)
                    throw new CompileError(b, $"'{OpText(b.Op)}' needs bool values;", $"Use '{(b.Op == TokenKind.AmpAmp ? "&" : "|")}' for bits", "E0443");
                b.Type = GrousyType.Bool;
                if (l is not null && r is not null)
                    b.ConstValue = (b.Op == TokenKind.AmpAmp ? l != 0 && r != 0 : l != 0 || r != 0) ? 1 : 0;
                return;

            case TokenKind.EqEq or TokenKind.NotEq or TokenKind.Less or TokenKind.LessEq or TokenKind.Greater or TokenKind.GreaterEq:
            {
                if (b.Left.Type.IsStruct || b.Right.Type.IsStruct)
                    throw new CompileError(b, "Structs cannot be compared;", "Compare their fields, e.g. a.x == b.x", "E0444");
                if (b.Left.Type.IsPointer || b.Right.Type.IsPointer)
                {
                    if (b.Left.Type.Kind == TypeKind.IntLiteral) Coerce(b.Left, b.Right.Type);
                    else if (b.Right.Type.Kind == TypeKind.IntLiteral) Coerce(b.Right, b.Left.Type);
                    else if (!b.Left.Type.SameAs(b.Right.Type))
                        throw new CompileError(b, $"Cannot compare {b.Left.Type} with {b.Right.Type};", "Convert one side with 'as'", "E0445");
                }
                else if (b.Left.Type.Kind == TypeKind.Bool || b.Right.Type.Kind == TypeKind.Bool)
                {
                    if (b.Left.Type.Kind != b.Right.Type.Kind || b.Op is not (TokenKind.EqEq or TokenKind.NotEq))
                        throw new CompileError(b, "bool values can only be compared with == and !=.", "Use one of those", "E0446");
                }
                else
                {
                    var t = Unify(b.Left, b.Right, b.Pos);
                    // Two constants are compared as plain numbers: sizeof(T) * 32 <= 256 must not wrap to u8.
                    if (t.Kind == TypeKind.IntLiteral && !(l is not null && r is not null)) { Coerce(b.Left, DefaultType(b.Left)); Coerce(b.Right, b.Left.Type); }
                }
                b.Type = GrousyType.Bool;
                if (l is not null && r is not null)
                    b.ConstValue = b.Op switch
                    {
                        TokenKind.EqEq => l == r, TokenKind.NotEq => l != r, TokenKind.Less => l < r,
                        TokenKind.LessEq => l <= r, TokenKind.Greater => l > r, _ => l >= r,
                    } ? 1 : 0;
                return;
            }

            case TokenKind.Shl or TokenKind.Shr:
            {
                var t = b.Left.Type;
                if (!(t.IsInteger || t.Kind == TypeKind.IntLiteral))
                    throw new CompileError(b, "Only numbers can be shifted.", "Convert the value to a number with 'as'", "E0447");
                CheckShiftCount(b.Right, t);
                b.Type = t;
                if (l is not null)
                {
                    long shifted = t.Kind == TypeKind.IntLiteral
                        ? ConstArithmetic(b.Pos, b.Op, l.Value, r!.Value)
                        : b.Op == TokenKind.Shl ? l.Value << (int)r!.Value : l.Value >> (int)r!.Value;
                    b.ConstValue = t.Kind == TypeKind.IntLiteral ? shifted : Normalize(shifted, t);
                    if (t.Kind == TypeKind.IntLiteral) { KeepConstType(b, b.Left); b.IsBitPattern = b.Left.IsBitPattern; }
                }
                return;
            }

            case TokenKind.Star or TokenKind.Slash or TokenKind.Percent:
            {
                if (l is null || r is null)
                    throw new CompileError(b,
                        $"'{OpText(b.Op)}' only works on constants.", "Use a library function at run time (mul8, div8, ...), or shifts for powers of two", "E0448");
                var t = Unify(b.Left, b.Right, b.Pos);
                if (b.Op != TokenKind.Star && r == 0) throw new CompileError(b, "Division by zero.", "Check the divisor", "E0449");
                long value = ConstArithmetic(b.Pos, b.Op, l.Value, r.Value);
                b.Type = t;
                b.ConstValue = t.Kind == TypeKind.IntLiteral ? value : Normalize(value, t);
                if (t.Kind == TypeKind.IntLiteral) KeepConstType(b, b.Left, b.Right);
                return;
            }

            default: // + - & | ^
            {
                if (b.Left.Type.IsPointer || b.Right.Type.IsPointer)
                {
                    CheckPointerArithmetic(b);
                    return;
                }
                // Before Unify, which said "Cannot combine bool and bool. Convert one side with 'as'" (review R6 follow-up, finding 2).
                if (b.Left.Type.Kind == TypeKind.Bool || b.Right.Type.Kind == TypeKind.Bool)
                    throw new CompileError(b, $"'{OpText(b.Op)}' needs numbers.", "Use '&&', '||' and '!' for bool values", "E0450");
                var t = Unify(b.Left, b.Right, b.Pos);
                b.Type = t;
                if (l is not null && r is not null)
                {
                    long value = ConstArithmetic(b.Pos, b.Op, l.Value, r.Value);
                    b.ConstValue = t.Kind == TypeKind.IntLiteral ? value : Normalize(value, t);
                    if (t.Kind == TypeKind.IntLiteral)
                    {
                        KeepConstType(b, b.Left, b.Right);
                        b.IsBitPattern = b.Op is TokenKind.Amp or TokenKind.Pipe or TokenKind.Caret && (b.Left.IsBitPattern || b.Right.IsBitPattern);
                    }
                }
                return;
            }
        }
    }

    /// <summary>
    /// The type a constant expression takes from its typed constants (spec 3.1): the wider of the two
    /// operands' types. With signed and unsigned ones mixed it has none, and is a plain number.
    /// </summary>
    private static void KeepConstType(Expr result, Expr left, Expr? right = null)
    {
        var (a, b) = (left.ConstType, right?.ConstType);
        if (a is null || b is null || a.IsSigned == b.IsSigned)
        {
            bool fromLeft = b is null || (a is not null && a.Size >= b.Size);
            result.ConstType = fromLeft ? a : b;
            result.ConstTypeFrom = fromLeft ? left.ConstTypeFrom : right!.ConstTypeFrom;
        }
    }

    /// <summary>
    /// <c>p + n</c>, <c>n + p</c> and <c>p - n</c>: a pointer moved by a number of bytes.
    /// <c>p - q</c>: the distance between two pointers in bytes, a <c>u16</c>.
    /// </summary>
    private static void CheckPointerArithmetic(BinaryExpr b)
    {
        bool leftPtr = b.Left.Type.IsPointer;
        if (b.Op is not (TokenKind.Plus or TokenKind.Minus))
            throw new CompileError(b, $"'{OpText(b.Op)}' does not work on pointers.", "Convert to u16 first: (p as u16)", "E0451");
        if (leftPtr && b.Right.Type.IsPointer)
        {
            if (b.Op == TokenKind.Plus)
                throw new CompileError(b, "Two pointers cannot be added.", "Convert them to u16 first: (p as u16)", "E0452");
            if (!b.Left.Type.SameAs(b.Right.Type))
                throw new CompileError(b, $"Cannot subtract {b.Right.Type} from {b.Left.Type};", "Convert one side with 'as'", "E0453");
            b.Type = GrousyType.U16;
            return;
        }
        if (!leftPtr && b.Op == TokenKind.Minus)
            throw new CompileError(b, "A pointer cannot be subtracted from a number.", "Convert the pointer with 'as u16'", "E0454");
        // w + p would be a pointer while w + (p as u16) is a number: only a constant may come first (spec 3.5).
        if (!leftPtr && b.Left.ConstValue is null)
            throw new CompileError(b,
                "A number before a pointer is not pointer arithmetic.", $"Write '{Describe(b.Right) ?? "p"} + {Describe(b.Left) ?? "n"}' to move the pointer, or convert the pointer with 'as u16' for a number", "E0455");
        CheckPointerOffset(leftPtr ? b.Right : b.Left);
        b.Type = leftPtr ? b.Left.Type : b.Right.Type;
        // A constant pointer plus or minus a constant is a constant (spec 3.4), which wraps as at run time.
        if (b.Left.ConstValue is long l && b.Right.ConstValue is long r)
            b.ConstValue = Normalize(b.Op == TokenKind.Plus ? l + r : l - r, b.Type);
    }

    /// <summary>The number of bytes a pointer moves by: an unsigned number.</summary>
    private static void CheckPointerOffset(Expr offset)
    {
        if (offset.Type.Kind == TypeKind.IntLiteral)
        {
            if (offset.ConstValue < 0)
                throw new CompileError(offset, "A pointer moves by an unsigned number;", "Use '-' to move back", "E0456");
            Coerce(offset, offset.ConstValue <= 255 ? GrousyType.U8 : GrousyType.U16);
            return;
        }
        if (!offset.Type.IsInteger || offset.Type.IsSigned)
            throw new CompileError(offset, $"A pointer moves by a u8 or u16, not {offset.Type}.", "Convert the offset with 'as u16'", "E0457");
    }

    private void CheckShiftCount(Expr count, GrousyType shifted)
    {
        if (count.ConstValue is not long n)
            throw new CompileError(count, "The shift count must be a constant.", "Use shl8/shr8 for a variable count", "E0458");
        int bits = shifted.Kind == TypeKind.IntLiteral ? 64 : shifted.Size * 8;
        if (n < 0 || n >= bits)
            throw new CompileError(count, $"Shift count must be 0 to {bits - 1}.", "Use a count in that range", "E0459");
        if (count.Type.Kind == TypeKind.IntLiteral) Coerce(count, GrousyType.U8);
    }

    /// <summary>
    /// <c>pts[i]</c> on a linear array of 16-bit values: the index counts elements, so it is doubled.
    /// A variable index is <c>i &lt;&lt; 1</c> (one <c>asl</c>), a constant one a fixed offset.
    /// </summary>
    private static IndexExpr LinearIndex(IndexExpr ix)
    {
        var u8 = GrousyType.U8;
        Expr index = ix.Index.ConstValue is long c
            ? new NumberExpr(ix.Index.Pos, 2 * c) { Type = u8, ConstValue = 2 * c }
            : new BinaryExpr(ix.Index.Pos, TokenKind.Shl, ix.Index, new NumberExpr(ix.Index.Pos, 1) { Type = u8, ConstValue = 1 })
            {
                Type = u8,
                ScalesIndexOf = ix.Target is NameExpr { Symbol: VariableSymbol v } ? (v.QualifiedName, v.Type.Length) : null,
            };
        return new IndexExpr(ix.Pos, ix.Target, index) { Type = ix.Type };
    }

    /// <summary>Makes <c>addr(...)</c> a constant address: the variable's, or a view's (its storage plus an offset).</summary>
    private static void TakeAddress(CallExpr c, VariableSymbol v)
    {
        v.AddressTaken = true;
        if (v.AliasOf is { } storage) storage.AddressTaken = true;
        c.AddressOf = v;
        // An array gives a pointer to its first element. A split array of 16-bit
        // values gives a pointer to its table of low bytes; a linear one, a pointer to its first value.
        c.Type = !v.Type.IsArray ? GrousyType.PointerTo(v.Type)
            : v.Type.Element!.IsStruct ? GrousyType.PointerTo(v.Type.Element)
            : v.Type.Element!.Size == 1 || v.Type.Linear ? GrousyType.PointerTo(v.Type.Element!)
            : GrousyType.PointerTo(GrousyType.U8);
    }

    /// <summary><c>addr(f)</c>: a <c>u16</c> known when the program is placed (spec 6.5).</summary>
    /// <summary>An overlay may not take the address of a function of another overlay in its area (spec 8.5).</summary>
    private void CheckSiblingAddress(FunctionSymbol f, SourcePos pos)
    {
        if (_body.Function is not null && NotPresentWith(f, _body.Function.OverlayArea, _body.Function.OverlayUnit))
            throw new CompileError(pos,
                $"addr({f.Name}) is in {f.Module!.Name}, which is {NeverTogether(f.Module, _body.Function.Module!)} as {_body.Function.Module!.Name}. They are never loaded together, so the address would point at the wrong code.", "Take the address in resident code, or put one of them in another area", "E0460");
    }

    private void TakeFunctionAddress(CallExpr c, FunctionSymbol f, SourcePos pos)
    {
        if (f.IsInline)
            throw new CompileError(pos, $"'{f.Name}' is inline: it is copied into each caller and has no address of its own.", "Remove 'inline'", "E0461");
        if (f.Parameters.FirstOrDefault(p => p.PassedIn is null) is { } memoryParam)
            throw new CompileError(pos,
                $"'{f.Name}' takes '{memoryParam.Name}' in memory, which a call through an address cannot set.", $"Pass it in a register ({memoryParam.Name}: {memoryParam.Type} using A)", "E0462");
        CheckSiblingAddress(f, pos);
        if (!_body.Dead) f.AddressTaken = true;
        c.FunctionAddress = f;
        c.Type = GrousyType.U16;
        if (!_body.Dead) _body.Function?.UsedAddresses.Add(f);
    }

    /// <summary><c>addr(player.name)</c>: a field of a struct variable or of a struct at a fixed address.</summary>
    private void CheckAddrOfField(CallExpr c, MemberExpr field)
    {
        CheckExpr(field);
        string name = DescribePlace(field);
        var place = field.Place ?? Unwrap(field) switch
        {
            NameExpr { Symbol: { AliasOf: not null } } => null,
            IndexExpr { Target: NameExpr { Symbol.AliasOf.Type.Linear: true } } => new StructPlace(PlaceKind.Records, 0),
            IndexExpr { Target.Type.IsArray: true } => new StructPlace(PlaceKind.Table, 0),
            _ => new StructPlace(PlaceKind.Pointer, 0),
        };
        CheckHasAddress(field, name, place?.Kind);
        var view = place is { Kind: PlaceKind.Memory } at
            ? View(at.Base!, at.Offset, field.Type, name)
            : ((NameExpr)Unwrap(field)).Symbol!;
        TakeAddress(c, (VariableSymbol)view);
    }

    /// <summary>A field at a place that is not one address known when the program is built is an error (spec 3.4).</summary>
    private static void CheckHasAddress(Expr field, string name, PlaceKind? kind)
    {
        switch (kind)
        {
            case PlaceKind.Pointer:
                throw new CompileError(field,
                    $"'{name}' is reached through a pointer, so it has no fixed address. addr() works on fields of struct variables.", "Add the field's offset to the pointer: p + offset(T.field)", "E0463");
            case PlaceKind.Table:
                throw new CompileError(field,
                    $"'{name}' is in an array of structs, which is stored as one table per field, so the record has no address. addr() works on fields of struct variables.", "Declare the array 'linear' to keep each record in one piece", "E0464");
            case PlaceKind.Records:
                throw new CompileError(field,
                    $"'{name}' has a variable index, so its address is not known at compile time.", "Use a constant index, or add the record's offset to the array's address", "E0465");
        }
    }

    /// <summary>
    /// <c>addr(buf[4])</c>, <c>addr(list[2])</c>: an element with a constant index, whose address is known when the program is built
    /// (spec 3.4). A long byte array, which code cannot index, has such elements too.
    /// </summary>
    private void CheckAddrOfElement(CallExpr c, IndexExpr ix)
    {
        CheckExpr(ix.Target);
        CheckHasAddress(ix.Target, DescribePlace(ix.Target), ix.Target.Place?.Kind);
        if (ix.Target.Type.IsPointer || Unwrap(ix.Target) is not NameExpr { Symbol: VariableSymbol { Type.IsArray: true } arr })
        {
            CheckExpr(ix);
            string? pointer = Describe(ix.Target), by = Describe(ix.Index);
            throw new CompileError(ix, "This element is reached through a pointer, so it has no fixed address.",
                ix.Type.Size == 1 && pointer is not null && by is not null ? $"Write {pointer} + {by}" : "Add the element's offset in bytes to the pointer", "E0974");
        }
        CheckExpr(ix.Index);
        var element = ix.Type = arr.Type.Element!;
        string array = DescribePlace(ix.Target);
        if (element.IsStruct && !arr.Type.Linear)
            throw new CompileError(ix, $"'{array}' is stored as one table per field, so its records have no address.", "Declare it 'linear var' to store whole records", "E0975");
        if (element.Size == 2 && !element.IsStruct && !arr.Type.Linear)
            throw new CompileError(ix, $"'{array}' is stored as a table of low bytes and a table of high bytes, so the two bytes of an element have no one address.",
                arr.AliasOf is null ? "Declare the array 'linear' to keep them together" : $"Use addr({array}) for the table of low bytes", "E0976");
        if (ix.Index.ConstValue is not long i)
            throw new CompileError(ix.Index, "This index is known only at run time, so the element's address is not known when the program is built.",
                element.Size == 1 && !element.IsStruct ? $"Write addr({array}) + {Describe(ix.Index) ?? "the index"}" : "Use a constant index, or add the element's offset in bytes to the array's address", "E0977");
        Coerce(ix.Index, i > 255 && arr.Type.Length > 256 ? GrousyType.U16 : GrousyType.U8);
        CheckConstantIndex(ix, arr);
        TakeAddress(c, View(arr.AliasOf ?? arr, arr.AliasOffset + (int)i * element.Size, element, $"{array}[{i}]"));
    }

    private void CheckCall(CallExpr c)
    {
        switch (c.Name)
        {
            case "len":
            {
                if (c.Args.Count != 1) throw new CompileError(c, "len() takes one array.", "Write len(name)", "E0466");
                if (IsCompileTimeArray(c.Args[0]))
                {
                    c.Type = GrousyType.IntLiteral;
                    c.ConstValue = CompileTimeArray(c.Args[0]).Items.Length;
                    return;
                }
                // Tile data (NES): its length, though the CPU cannot read it.
                if (c.Args[0] is NameExpr { Name: var tiles } && Lookup(tiles) is VariableSymbol { InChr: true } chrData)
                {
                    c.Type = GrousyType.IntLiteral;
                    c.ConstValue = chrData.Type.IsArray ? chrData.Type.Length : throw new CompileError(c, "len() needs an array.", "Use sizeof() for the size of a type", "E0467");
                    return;
                }
                CheckExpr(c.Args[0]);
                if (!c.Args[0].Type.IsArray) throw new CompileError(c, "len() needs an array.", "Use sizeof() for the size of a type", "E0468");
                c.Type = GrousyType.IntLiteral;
                c.ConstValue = c.Args[0].Type.Length;
                return;
            }
            case "include_bytes":
                throw new CompileError(c, "include_bytes() can only be the value of data or a global array.", "Declare data with it: data name = include_bytes(\"file.bin\")", "E0469");
            case "addr":
            {
                if (c.Args.Count == 1 && c.Args[0] is MemberExpr { Member: not ("lo" or "hi") } field)
                {
                    CheckAddrOfField(c, field);
                    return;
                }
                if (c.Args.Count == 1 && c.Args[0] is IndexExpr element)
                {
                    CheckAddrOfElement(c, element);
                    return;
                }
                if (c.Args.Count != 1 || c.Args[0] is not NameExpr name)
                    throw new CompileError(c, "addr() takes the name of a variable, array or data, a field of a struct variable, or an element with a constant index.", "Write addr(name)", "E0470");
                switch (Lookup(name.Name))
                {
                    // Constants are declared before the file's functions.
                    case null when _module.Syntax.Functions.Any(f => f.Name == name.Name):
                        throw new CompileError(name,
                            $"addr({name.Name}) is known only when the program is placed, so it cannot be part of a constant.", "Use it in a var, data or code", "E0471");
                    case null: throw NotDeclared(name.Name, name.Pos);
                    case ConstSymbol: throw new CompileError(name, $"'{name.Name}' is a constant, which has no address.", "Use data for a value in memory", "E0472");
                    case FunctionSymbol f:
                        TakeFunctionAddress(c, f, name.Pos);
                        return;
                    case VariableSymbol { InChr: true } tiles:
                        // Its PPU address, a u16: not a pointer, since the CPU cannot read there (spec 12.2).
                        name.Symbol = tiles;
                        name.Type = tiles.Type;
                        if (!_body.Dead) _body.Function?.UsedGlobals.Add(tiles);
                        c.AddressOf = tiles;
                        c.Type = GrousyType.U16;
                        return;
                    case VariableSymbol v:
                        if (!v.InMemory) throw new CompileError(name, $"'{name.Name}' lives in a register and has no address.", "Remove 'using' to keep it in memory", "E0473");
                        name.Symbol = v;
                        name.Type = v.Type;
                        UseGlobal(v, name.Pos);
                        if (v.Type.IsStructArray && !v.Type.Linear)
                            throw new CompileError(name,
                                $"'{name.Name}' is stored as one table per field, so there is no record to point to.", "Declare it 'linear var' to store whole records", "E0474");
                        TakeAddress(c, v);
                        return;
                }
                throw new InvalidOperationException();
            }
            case "offset":
                c.Type = GrousyType.IntLiteral;
                c.ConstValue = OffsetOf(c);
                return;
            case "sizeof":
            {
                if (c.Args.Count != 1 || c.Args[0] is not NameExpr typeName)
                    throw new CompileError(c, "sizeof() takes one type name.", "Write e.g. sizeof(Enemy)", "E0475");
                c.Type = GrousyType.IntLiteral;
                c.ConstValue = ResolveType(new NamedTypeSyntax(typeName.Pos, typeName.Name)).Size;
                return;
            }
        }

        var symbol = Lookup(c.Name);
        if (symbol is ConstFnSymbol || (symbol is null && CompileTime.Interpreter.Builtins.Contains(c.Name)))
        {
            EvaluateConstant(c);
            return;
        }
        if (symbol is null && c.Name.Contains('.')) throw NotDeclared(c.Name, c.Pos);
        if (symbol is not FunctionSymbol fn)
            throw new CompileError(c, symbol is null ? new Message($"'{c.Name}' is not a function.", "Check the spelling, or declare it", "E0476") : new Message($"'{c.Name}' is not a function.", "Remove the ()", "E0477"));
        if (fn.IsInterrupt)
        {
            if (_body.Function is not { IsInterrupt: true })
                throw new CompileError(c,
                    $"'{c.Name}' is an interrupt fn, which only the CPU or another interrupt fn calls.", "Install its address in the interrupt vector, or call it from an interrupt fn", "E0478");
        }
        if (c.Args.Count != fn.Parameters.Count)
            throw new CompileError(c, $"'{fn.Name}' takes {fn.Parameters.Count} argument(s), not {c.Args.Count}.", $"Pass {fn.Parameters.Count}: {fn.Name}({Signature.Parameters(fn)})", "E0479");
        for (int i = 0; i < c.Args.Count; i++)
        {
            CheckValueFor(c.Args[i], fn.Parameters[i].Type);
            Coerce(c.Args[i], fn.Parameters[i].Type);
        }
        // Nothing after a routine that never returns needs a loop's register (spec 6.6).
        IEnumerable<Register> loopRegisters = fn.NeverReturns ? [] : _body.LoopRegisters;
        for (int i = 0; i < fn.Parameters.Count; i++)
            foreach (var held in loopRegisters)
                if (fn.Parameters[i].PassedIn is { } pr && pr.Uses(held)
                    // The loop variable itself, to a function that keeps its register: already in place (spec 6.6).
                    && !(pr == held && fn.Keeps.Contains(held) && c.Args[i] is NameExpr { Symbol: VariableSymbol { Register: var r } } && r == held))
                    throw new CompileError(c, $"'{fn.Name}' takes '{fn.Parameters[i].Name}' in {held}, which holds the loop variable.", $"Remove 'using {held}' from the loop", "E0480");
        foreach (var (reg, _) in fn.FixedInputs)
            if (loopRegisters.Contains(reg))
                throw new CompileError(c, $"'{fn.Name}' takes a fixed input in {reg}, which holds the loop variable.", $"Remove 'using {reg}' from the loop", "E0481");
        c.Function = fn;
        c.Type = fn.ReturnType;
        if (_body.Function is not null)
        {
            AddCall(_body.Function, fn, c.Pos);
            if (!_body.Dead && fn is { IsInline: false, NeverReturns: false }) _body.Function.HasJsr = true;
        }
    }

    /// <summary>Calls from an overlay's function to an inline function of another module, for <see cref="CheckInlineCallsBetweenOverlays"/>.</summary>
    private readonly List<(FunctionSymbol Caller, FunctionSymbol Callee, SourcePos Pos)> _inlineCalls = [];

    /// <summary>
    /// An inline function is copied into its caller, so what its body uses must be there when the caller
    /// runs: an inline function of another overlay in the same area may not use that overlay's variables
    /// or call its functions (spec 8.5).
    /// </summary>
    private void CheckInlineCallsBetweenOverlays()
    {
        foreach (var (caller, callee, pos) in _inlineCalls)
        {
            var area = caller.OverlayArea;
            if (callee.OverlayArea != area) continue;
            var seen = new HashSet<FunctionSymbol>();
            void Visit(FunctionSymbol inline)
            {
                if (!seen.Add(inline)) return;
                foreach (var g in inline.UsedGlobals.Where(g => NotPresentWith(g, area, caller.OverlayUnit)))
                    throw new CompileError(pos,
                        $"'{caller.Name}' calls the inline function '{callee.Name}', which is copied into it and uses '{g.Name}', {(g.IsData ? "data" : "a variable")} of {g.Module!.Name}. " + $"{caller.Module!.Name} and {g.Module.Name} are {NeverTogether(caller.Module, g.Module)}, never loaded together, and share their memory.", "Keep shared state in a resident module or the main file", "E0482");
                foreach (var f in inline.UsedAddresses.Where(f => NotPresentWith(f, area, caller.OverlayUnit)))
                    throw new CompileError(pos,
                        $"'{caller.Name}' calls the inline function '{callee.Name}', which is copied into it and takes addr({f.Name}). " + $"{caller.Module!.Name} and {f.Module!.Name} are {NeverTogether(caller.Module, f.Module)}, never loaded together, so the address would point at the wrong code.", "Take the address in resident code", "E0483");
                foreach (var next in inline.Callees)
                    if (next.IsInline) Visit(next);
                    else if (NotPresentWith(next, area, caller.OverlayUnit))
                        throw new CompileError(pos,
                            $"'{caller.Name}' calls the inline function '{callee.Name}', which is copied into it and calls '{next.Name}'. " + $"{caller.Module!.Name} and {next.Module!.Name} are {NeverTogether(caller.Module, next.Module!)}, so they are never loaded together.", "Call between them from resident code", "E0484");
            }
            Visit(callee);
        }
    }

    /// <summary>
    /// Records a call. Two overlays in the same area are never loaded together, so one cannot call
    /// the other (spec 8.5).
    /// </summary>
    private void AddCall(FunctionSymbol caller, FunctionSymbol callee, SourcePos pos)
    {
        if (!_body.Dead) caller.Callees.Add(callee);
        if (!_body.Dead && callee.IsInline && caller.OverlayArea is not null && callee.OverlayUnit != caller.OverlayUnit) _inlineCalls.Add((caller, callee, pos));
        if (NotPresentWith(callee, caller.OverlayArea, caller.OverlayUnit) && !callee.IsInline)
            throw new CompileError(pos, caller.Module!.InBank ? new Message($"'{caller.Name}' calls '{callee.Name}', but the modules {caller.Module.Name} and {callee.Module!.Name} are {NeverTogether(caller.Module, callee.Module)}, and only one bank is selected at a time.", "Put both modules in the same bank, or call between them from resident code", "E0485") : new Message($"'{caller.Name}' calls '{callee.Name}', but the modules {caller.Module.Name} and {callee.Module!.Name} are both in the overlay area '{caller.OverlayArea}', so they are never loaded together.", "Call between them from resident code, or put one of them in another area", "E0486"));
    }
}
