using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Semantics;

/// <summary>Declarations: names and scopes, constants, functions, global variables and types.</summary>
internal sealed partial class Checker
{
    // ---------- Declarations ----------

    /// <summary>0: the main file's memory block is not evaluated yet, 1: being evaluated, 2: done.</summary>
    private int _memoryState;
    /// <summary>The memory block had an error (reported): placing a variable in one of its regions adds none.</summary>
    private bool _memoryFailed;

    /// <summary>
    /// Evaluates the main file's memory block, once: at the main file's turn, or before, when a constant
    /// worked out early names a main-file global placed in a region (<c>len(map)</c>, spec 4).
    /// </summary>
    private void EnsureMemoryLayout()
    {
        if (_memoryState == 2 || !_module.IsMain) return;
        if (_memoryState == 1)
            throw new CompileError(_module.Syntax.Memory!, "The build's map depends on itself: a constant it uses needs a variable placed in one of its regions.", "Give that constant a value that does not use the variable", "E0299");
        _memoryState = 1;
        // After an error the default layout is kept, and the block is not evaluated again (spec 13).
        try { if (_module.Syntax.Memory is { } memory) _layout = EvaluateMemory(memory); }
        catch (Exception e) when (e is CompileError or FollowOnError) { _memoryFailed = true; throw; }
        finally { _memoryState = 2; }
    }

    private MemoryLayout EvaluateMemory(MemoryDecl memory)
    {
        long Value(Expr e)
        {
            CheckExpr(e);
            return e.ConstValue ?? throw new CompileError(e, "A memory range must be known at compile time.", "Use numbers and constants", "E0300");
        }
        return MemoryLayout.Build(_platform, memory.Lines.Select(l => (l, Value(l.First), Value(l.Last))).ToList(), memory.Cartridge, memory.Pos);
    }

    /// <param name="name">The name in this file's scope; for top-level declarations of a module, without the module name.</param>
    private void Declare(Symbol symbol, string? name = null)
    {
        name ??= symbol.Name;
        if (name == Word.Discard)
            throw new CompileError(symbol.Pos, "'_' is not a name: it stands for a value that is not wanted.", "Choose another name", "E0988");
        var scope = _scopes.Count > 0 ? _scopes[^1] : _module.Scope;
        if (_module.Imports.ContainsKey(name))
            throw new CompileError(symbol.Pos, $"'{name}' is the name of an imported module;", "Choose another name", "E0301");
        // A name reported as not declared, used before this declaration, is now declared (spec 13).
        if (Lookup(name, demand: false) is { } existing and not ErrorSymbol)
            throw new CompileError(symbol.Pos, $"'{name}' is already declared at {existing.Pos}.", "Rename one of them", "E0302");
        scope[name] = symbol;
    }

    /// <summary>
    /// Finds a name in the enclosing scopes and the current file, or <c>module.name</c> in an imported module.
    /// A <c>private</c> name of another module is not found.
    /// </summary>
    /// <param name="demand">Declare a constant that is not declared yet (<see cref="Demand"/>).</param>
    private Symbol? Lookup(string name, bool demand = true)
    {
        var found = Find();
        // A name whose declaration had an error, or an import that did: the error was reported (spec 13).
        if (demand && found is ErrorSymbol) throw new FollowOnError();
        return demand ? Named(found, name) : found;

        Symbol? Find()
        {
            int dot = name.IndexOf('.');
            if (dot > 0)
            {
                if (!_module.Imports.TryGetValue(name[..dot], out var module)) return _module.Scope.GetValueOrDefault(name[..dot]) as ErrorSymbol;
                if (demand) _usedImports.Add((_module, name[..dot]));
                string member = name[(dot + 1)..];
                if (module.Syntax.PrivateNames.Contains(member)) return null;
                return module.Scope.GetValueOrDefault(member) ?? (demand ? Demand(module, member) : null);
            }
            for (int i = _scopes.Count - 1; i >= 0; i--)
                if (_scopes[i].TryGetValue(name, out var s)) return s;
            return _module.Scope.GetValueOrDefault(name) ?? (demand ? Demand(_module, name) : null);
        }
    }

    /// <summary>The constants and globals being declared, innermost last, to find a value that depends on itself.</summary>
    private readonly List<(Module Module, string Name, Node Decl)> _declaring = [];
    private readonly HashSet<ConstDecl> _constsDone = [];

    /// <summary>
    /// A top-level name of <paramref name="module"/> used before its declaration's turn (spec 2.2, 4):
    /// a constant is declared now, in its own module. So is a global used while a constant or a global's
    /// type is worked out (<c>len(t)</c>); it is returned as soon as its type is known. Null if there is
    /// no such declaration.
    /// </summary>
    private Symbol? Demand(Module module, string name)
    {
        // A constant of the main file that a parameter value cannot use was tried already (ParameterScope).
        if (module == _parameterScope && _unusableConstants.ContainsKey(name)) return null;
        if (module.Syntax.Consts.FirstOrDefault(c => c.Name == name) is { } c)
        {
            InModule(module, () => DeclareConst(c));
            return module.Scope.GetValueOrDefault(name);
        }
        // Not in the copy of the main file that parameter values are checked in: its globals are not the program's.
        if (_declaring.Any(d => d.Decl is not EncodingDecl) && module != _parameterScope && module.Syntax.Globals.FirstOrDefault(g => g.Name == name) is { } g)
        {
            if (g.Symbol is { } partly) return partly;
            InModule(module, () => DeclareGlobal(g));
            return g.Symbol;
        }
        return null;
    }

    /// <summary>Runs <paramref name="work"/> as a top-level declaration of <paramref name="module"/>, then restores the state.</summary>
    private void InModule(Module module, Action work)
    {
        var (saved, body) = (_module, _body);
        var scopes = _scopes.ToList();
        _scopes.Clear();
        (_module, _body) = (module, new BodyContext());
        try { work(); }
        finally
        {
            (_module, _body) = (saved, body);
            _scopes.Clear();
            _scopes.AddRange(scopes);
        }
    }

    /// <summary>Marks a constant or global as being declared; a second start is a value that depends on itself.</summary>
    private void StartDeclaring(string name, Node decl)
    {
        int first = _declaring.FindIndex(d => d.Decl == decl);
        if (first >= 0)
        {
            var chain = _declaring.Skip(first).Select(d => d.Decl is EncodingDecl ? $"encoding {d.Module.Qualify(d.Name)}" : d.Module.Qualify(d.Name)).Append(_module.Qualify(name));
            throw new CompileError(decl,
                $"'{name}' depends on itself: {string.Join(" -> ", chain)}.", "Give one of them a value that does not use the others", "E0303");
        }
        _declaring.Add((_module, name, decl));
    }

    /// <summary>The error for a name that is not declared. A module name on its own gets a hint.</summary>
    private CompileError NotDeclared(string name, SourcePos pos)
    {
        if (_module.Imports.ContainsKey(name))
            return new CompileError(pos, $"'{name}' is a module;", $"Use the names in it as {name}.name", "E0304");
        if (name == Word.Discard)
            return new CompileError(pos, "'_' cannot be read: a value given to it is dropped.", "Declare a variable for the value", "E0989");
        int dot = name.IndexOf('.');
        if (dot <= 0) return new CompileError(pos, $"'{name}' is not declared.", "Check the spelling, or declare it", "E0305") { Reason = new NotDeclared(name) };
        // s.a() where s is declared: a field or member, not a function in a module.
        switch (Lookup(name[..dot]))
        {
            case VariableSymbol { Type: var t } when t.IsStruct || t is { IsPointer: true, Element.IsStruct: true }:
                return new CompileError(pos, $"'{name}' is a field, not a function; only functions can be called.", "Remove the ()", "E0306");
            case { } s:
                return new CompileError(pos, $"'{name}' is not a function: '{name[..dot]}' is a {KindName(s)}, not a module.", "Check the spelling of the module name", "E0307");
        }
        if (!_module.Imports.TryGetValue(name[..dot], out var other))
            return MissingImport(name[..dot], pos);
        if (other.Syntax.PrivateNames.Contains(name[(dot + 1)..]))
            return new CompileError(pos, $"'{name}' is private to the module {other.Name}; only code in {other.Name} can use it.", "Remove 'private' there, or use another of its functions", "E0308");
        // Modules that import each other are declared one after the other, so a declaration
        // in the first one cannot use the second one's names yet.
        if (!other.Declared)
        {
            string here = _module.IsMain ? "the main file" : _module.Name;
            return new CompileError(pos,
                $"'{name}' cannot be used in a declaration of {here}: {other.Name} and {here} import each other, and {other.Name} is declared after {here}.", $"Move {name[(dot + 1)..]} to {here}, or to a module both import", "E0309");
        }
        return new CompileError(pos, $"'{name}' is not declared.", $"Check the spelling, or declare it in {other.Name}", "E0310") { Reason = new NotDeclared(name) };
    }

    private static string KindName(Symbol s) => s switch
    {
        VariableSymbol => "variable",
        ConstSymbol => "constant",
        FunctionSymbol => "function",
        ConstFnSymbol => "const fn",
        EncodingSymbol => "encoding",
        _ => "struct type",
    };

    /// <summary><c>text.put</c> where <c>text</c> is not declared: most likely a missing import.</summary>
    private static CompileError MissingImport(string module, SourcePos pos) =>
        new(pos, $"'{module}' is not declared.", $"Add 'import {module}' at the top of the file to use the module {module}", "E0732") { Reason = new NotDeclared(module) };

    /// <summary>Reports <c>name.member</c> where <c>name</c> is not declared as a missing import.</summary>
    private void CheckMemberTarget(MemberExpr m)
    {
        if (m.Member is not ("lo" or "hi") && m.Target is NameExpr { Bound: null } n && !n.Name.Contains('.') && Lookup(n.Name) is null && !_module.Imports.ContainsKey(n.Name))
            throw MissingImport(n.Name, n.Pos);
    }

    /// <summary>Records that the function being checked uses a global, so it is kept in the program.</summary>
    private void UseGlobal(VariableSymbol v, SourcePos pos)
    {
        CheckNotBinaryData(v, pos);
        if (v.InChr)
            throw new CompileError(pos,
                $"'{v.Name}' is tile data in the chr area '{v.Region}', in the PPU's memory, which the CPU cannot read.", $"Use addr({v.Name}) for its PPU address, or len({v.Name})", "E0311");
        if (v.Kind != VariableKind.Global || _body.Function is null) return;
        // Overlays in one area share their memory: another one's variables are not there while this one runs.
        // A bank's variables are resident, in RAM; its data is in the bank.
        if (NotPresentWith(v, _body.Function.OverlayArea, _body.Function.OverlayUnit))
            throw new CompileError(pos,
                $"'{v.Name}' belongs to {v.Module!.Name}, which is {NeverTogether(v.Module, _body.Function.Module!)} as {_body.Function.Module!.Name}. They are never loaded together and share their memory.", "Keep shared state in a resident module or the main file", "E0312");
        if (_body.Dead) return;
        _body.Function.UsedGlobals.Add(v);
        // A table of function addresses keeps those functions in the program, also through a table it names.
        foreach (var f in GlobalsNamedBy(v.Storage).SelectMany(g => g.FunctionAddresses)) _body.Function.UsedAddresses.Add(f);
    }

    /// <summary>The main file with the constants it can declare without any import, for evaluating module parameter values.</summary>
    private Module? _parameterScope;
    /// <summary>Constants of the main file that a parameter value cannot use, with the reason.</summary>
    private readonly Dictionary<string, string> _unusableConstants = [];

    /// <summary>Declares a module's parameters as constants, using the values from the main file's import or the defaults.</summary>
    private void DeclareParameters(Module module, Module main)
    {
        var header = module.Syntax.Header;
        var import = module.ImportedBy;
        if (header is not null && module.IsMain)
            throw new CompileError(header, "The main file has no module header; 'module' is only for modules that have parameters.", "Remove the header", "E0313");
        if (header is not null && header.Name != module.Name)
            throw new CompileError(header, $"The module header says '{header.Name}' but the file is {module.Name}.grousy; the name must match the file.", "Rename one of them", "E0314");
        var parameters = header?.Parameters ?? [];
        if (import is not null)
        {
            var seen = new HashSet<string>();
            foreach (var arg in import.Args)
            {
                if (parameters.All(p => p.Name != arg.Name))
                    throw new CompileError(arg, header is null ? new Message($"Module '{module.Name}' has no parameters (it has no 'module {module.Name}(...)' header).", "Remove the arguments from the import", "E0315") : new Message($"Module '{module.Name}' has no parameter '{arg.Name}'; its parameters are {string.Join(", ", parameters.Select(p => p.Name))}.", "Use one of those names", "E0316"));
                if (!seen.Add(arg.Name))
                    throw new CompileError(arg, $"Parameter '{arg.Name}' is set twice.", "Remove one", "E0317");
            }
        }
        var saved = _module;
        foreach (var p in parameters)
        {
            var type = ResolveType(p.Type);
            if (!(type.IsInteger || type.Kind == TypeKind.Bool))
                throw new CompileError(p.Type, "A module parameter is an integer type or bool.", "Use u8, i8, u16, i16 or bool", "E0318");
            var arg = import?.Args.FirstOrDefault(a => a.Name == p.Name);
            Expr value = arg?.Value ?? p.Default;
            var setting = VariantSetting(module, p.Name);
            if (setting is not null)
            {
                // The build's variant sets it (decision 2026-12-15, "platform variants"), for every import.
                if (arg is not null)
                    throw new CompileError(arg, $"'{module.Name}.{p.Name}' is set by the build's variant '{setting.Variant}', so an import cannot set it.",
                        "Remove the argument, or name another variant in the build's \"variants\"", "E0901");
                value = setting.IsBool ? new BoolExpr(setting.Pos, setting.Value != 0) : new NumberExpr(setting.Pos, setting.Value);
                arg = null;
            }
            if (arg is not null)
            {
                // The value may use literals and the main file's constants that need no import.
                _parameterScope ??= ParameterScope(main);
                _module = _parameterScope;
                try { CheckExpr(value); }
                catch (CompileError e) when (e.Reason is NotDeclared { Name: var missing })
                {
                    // Made from the reason, with one fix (review R6, suggestion 2); other errors have their own.
                    if (_unusableConstants.TryGetValue(missing, out var why))
                        throw new CompileError(e.Pos, $"'{missing}' cannot be used in a parameter value, since it does not check without the rest of the program: {why}.", "Write the value as a number", "E0319");
                    throw new CompileError(e.Pos, $"'{missing}' is not a constant that a parameter value can use: a parameter value uses literals and the main file's constants that do not depend on imported modules.", "Write the value as a number, or check the spelling", "E0320");
                }
                finally { _module = saved; }
            }
            else
                CheckExpr(value);
            if (value.ConstValue is not long v)
                throw new CompileError(value, $"The value of parameter '{p.Name}' is not known at compile time.", "Use numbers and constants", "E0321");
            try { Coerce(value, type); }
            catch (CompileError) when (setting is not null && module.Role == ModuleRole.Startup && !module.IsLibrary && TypeFor(setting) is { } fits)
            {
                // The build's own file: the user can change it, and not the platform.json that gives the value.
                string from = _platform.Parameters.GetValueOrDefault(PackageStartup()!)?.ContainsKey(p.Name) == true ? "variant" : "board option";
                throw new CompileError(p, $"The build's {from} '{setting.Variant}' sets '{p.Name}' to {(setting.IsBool ? setting.Value != 0 ? "true" : "false" : setting.Value)}, which its type {type} cannot hold.",
                    $"Declare it as '{p.Name}: {fits}'", "E0940");
            }
            Declare(new ConstSymbol(p.Name, p.Pos, type, v) { UsedParameters = [p.Name] });
        }
    }

    /// <summary>The first type a module parameter can have that holds <paramref name="setting"/>'s value, or null.</summary>
    private static GrousyType? TypeFor(VariantParameter setting) => setting.IsBool ? GrousyType.Bool
        : new[] { GrousyType.U8, GrousyType.I8, GrousyType.U16, GrousyType.I16 }.FirstOrDefault(t => setting.Value >= t.MinValue && setting.Value <= t.MaxValue);

    /// <summary>
    /// The value the build's variants, or its board's options, give a parameter of one of the platform's own modules, or of
    /// a module of a package it extends (decision 2026-12-20, question 248 (g)), or null. The build's startup file, its own
    /// too, takes what they give the package's startup file (spec 12.2).
    /// </summary>
    private VariantParameter? VariantSetting(Module module, string name)
    {
        string? target = module.Role == ModuleRole.Startup ? PackageStartup() : module.IsPackages ? module.Name : null;
        if (target is null) return null;
        if (module.Role == ModuleRole.Startup && _platform.StartupUses.TryGetValue(name, out var uses))
            return new VariantParameter(uses.Names.Any(n => ProgramUses(n.Name)) ? 1 : 0, true, "startupUses", uses.Pos);
        return _platform.Parameters.TryGetValue(target, out var set) && set.TryGetValue(name, out var setting) ? setting : OptionSetting(target, name);
    }

    private Module ParameterScope(Module main)
    {
        // A fresh copy of the main file, so that checking its constants here changes nothing in the real syntax tree.
        var scope = new Module
        {
            Name = "", Path = main.Path, Directory = main.Directory, Source = main.Source,
            Syntax = Parser.Parse(main.Source, main.Path),
        };
        _parameterScope = scope;
        var saved = _module;
        _module = scope;
        // Structs first, so that sizeof works. One that needs an import is left out.
        foreach (var st in scope.Syntax.Structs)
        {
            try { DeclareStruct(st); LayOut((StructSymbol)scope.Scope[st.Name]); }
            catch (CompileError) { scope.Scope.Remove(st.Name); }
        }
        foreach (var f in scope.Syntax.ConstFns)
        {
            try { DeclareConstFn(f); }
            catch (CompileError) { }
        }
        foreach (var e in scope.Syntax.Encodings)
        {
            try { DeclareEncoding(e); }
            catch (CompileError) { }
        }
        foreach (var c in scope.Syntax.Consts)
        {
            try { DeclareConst(c); }
            catch (CompileError e)
            {
                // Needs an import, data or a later constant: why, without the error's own fix.
                _unusableConstants[c.Name] = e.Parts.Fix is null ? e.Description : e.Parts.Problem[..^1];
            }
        }
        _module = saved;
        return scope;
    }

    private void CheckAssert(AssertDecl a, Module module)
    {
        CheckExpr(a.Condition);
        if (a.Condition.Type.Kind != TypeKind.Bool)
            throw new CompileError(a.Condition, "An assert condition is a bool.", "Write a comparison, e.g. COUNT <= 64", "E0322");
        if (a.Condition.ConstValue is not long v)
            throw new CompileError(a.Condition, "An assert condition must be known at compile time.", "Use constants, sizeof and len", "E0323");
        if (v != 0) return;
        // A wrong parameter is reported where the main file set it, also when the condition only
        // uses constants computed from it.
        var import = module.ImportedBy;
        var used = new HashSet<string>();
        CollectNames(a.Condition, used);
        var parameters = used.SelectMany(n => module.Scope.GetValueOrDefault(n) is ConstSymbol c ? c.UsedParameters : []).ToHashSet();
        if (import is not null && import.Args.Any(arg => parameters.Contains(arg.Name)))
            throw new CompileError(import, Message.OfAssert($"{a.Message} (assert at {a.Pos})", "E0324"));
        throw new CompileError(a, Message.OfAssert(a.Message, "E0707"));
    }

    private static void CollectNames(Expr e, HashSet<string> names) =>
        names.UnionWith(e.Descendants().OfType<NameExpr>().Select(n => n.Name));

    private void DeclareConst(ConstDecl decl)
    {
        if (_constsDone.Contains(decl)) return;
        StartDeclaring(decl.Name, decl);
        _constValues++;
        try { DeclareConstValue(decl); }
        finally { _declaring.RemoveAt(_declaring.Count - 1); _constValues--; }
        _constsDone.Add(decl);
    }

    private void DeclareConstValue(ConstDecl decl)
    {
        if (decl.Value is StructLiteralExpr lit)
            throw new CompileError(lit, "A constant cannot be a struct.", $"Declare it as data: 'data {decl.Name} = {lit.StructName} {{ ... }}'", "E0325");
        if (DeclaredRealConst(decl)) return;
        CheckExpr(decl.Value);
        if (decl.Value.ConstValue is not long value)
            throw new CompileError(decl.Value, $"The value of '{decl.Name}' is not known at compile time.", "Use numbers and constants, or a var for a value computed at run time", "E0326");
        var type = decl.Value.Type;
        if (decl.TypeSyntax is not null)
        {
            type = ResolveType(decl.TypeSyntax);
            if (!type.IsScalar) throw new CompileError(decl, "Constants must be numbers or bool.", "Use data for an array or a string", "E0327");
            Coerce(decl.Value, type);
        }
        var names = new HashSet<string>();
        CollectNames(decl.Value, names);
        Declare(new ConstSymbol(decl.Name, decl.Pos, type, decl.Value.ConstValue!.Value)
        {
            // A constant has a type only when its declaration writes one (spec 3.1).
            IsBitPattern = type.Kind == TypeKind.IntLiteral && decl.Value.IsBitPattern,
            UsedParameters = names.SelectMany(n => _module.Scope.GetValueOrDefault(n) is ConstSymbol c ? c.UsedParameters : []).ToHashSet(),
        });
    }

    private void DeclareFunction(FnDecl decl)
    {
        if (BuiltinNames.Contains(decl.Name))
            throw new CompileError(decl, $"'{decl.Name}' is a built-in function;", "Choose another name", "E0328");
        var fn = new FunctionSymbol(_module.Qualify(decl.Name), decl.Pos) { Declaration = decl, IsInterrupt = decl.IsInterrupt, IsInline = decl.IsInline, NeverReturns = decl.Never is not null };
        decl.Symbol = fn;
        fn.Module = _module;
        if (decl.Never is { } never)
        {
            if (decl.IsAsm && decl.IsInline)
                throw new CompileError(never, $"'{decl.Name}' is copied into its callers, so there is nothing to jump to: an inline asm fn cannot be '-> never'.", "Remove 'inline' or '-> never'", "E0960");
            if (!decl.IsAsm && decl.Address is null) throw NeverNotAllowed(decl.Name, never);
            if (decl.Keeps.Count > 0)
                throw new CompileError(decl.Keeps[0].Pos, $"'{decl.Name}' never returns, so no caller uses a register it keeps.", "Remove 'keeps'", "E0961");
        }

        var usedRegisters = new HashSet<char>();
        foreach (var p in decl.Parameters)
        {
            if (p.FixedValue is not null)
            {
                // Checked with the routine's address, after the globals are declared.
                if (decl.Address is null)
                    throw new CompileError(p, decl.IsAsm ? new Message("Fixed inputs are only for routines at a fixed address. An asm fn sets up its inputs in its own code.", "Remove it", "E0329") : new Message("Fixed inputs are only for routines at a fixed address (fn name(...) @ $addr).", "Give the parameter a name and a type: 'name: type'", "E0330"));
                continue;
            }
            var type = ResolveType(p.Type);
            if (type.IsStruct)
                throw new CompileError(p, "A struct cannot be passed to a function, since structs are never copied.", $"Pass a pointer (ptr {type}) or an index", "E0331");
            if (!type.IsScalar) throw new CompileError(p, "Parameters must be numbers or bool.", "Pass a pointer to an array: ptr u8", "E0332");
            var param = new VariableSymbol(p.Name, p.Pos, type, VariableKind.Parameter, fn);
            if (fn.Parameters.Any(x => x.Name == p.Name))
                throw new CompileError(p, $"Parameter '{p.Name}' is declared twice.", "Rename one of them", "E0333");
            if (p.UsingRegister is { } reg)
            {
                CheckRegisterFits(reg, type, p.Pos, allowFlags: false);
                foreach (char r in reg.ToString().Where(char.IsUpper))
                    if (!usedRegisters.Add(r))
                        throw new CompileError(p, $"Register {r} is used by more than one parameter.", "Use another register for one of them", "E0334");
                param.PassedIn = reg;
                // An asm fn or a fixed-address routine uses register parameters where they arrive; they have no memory.
                if (decl.IsAsm || decl.Address is not null) param.Register = reg;
            }
            else if (decl.IsAsm && decl.IsInline)
                throw new CompileError(p,
                    $"Parameter '{p.Name}' of an inline asm fn must be passed in a register (using A, X, Y, AX, AY or XY): it is copied into each caller, which has no memory for it.", "Add 'using A', 'using X' or 'using Y'", "E0335");
            else if (decl.Address is not null)
                throw new CompileError(p,
                    $"Parameter '{p.Name}' must be passed in a register (using A, X, Y, AX, AY or XY): a routine at a fixed address has no memory for parameters.", "Add 'using A', 'using X' or 'using Y'", "E0336");
            fn.Parameters.Add(param);
            if (param.InMemory) fn.FrameVariables.Add(param);
        }

        if (decl.ReturnType is not null)
        {
            fn.ReturnType = ResolveType(decl.ReturnType);
            if (fn.ReturnType.IsStruct)
                throw new CompileError(decl.ReturnType, "A function cannot return a struct, since structs are never copied.", $"Return a pointer (ptr {fn.ReturnType}) or an index", "E0337");
            if (!fn.ReturnType.IsScalar) throw new CompileError(decl.ReturnType, "Functions can only return numbers or bool.", "Return a pointer to an array: ptr u8", "E0338");
            fn.ReturnRegister = decl.ReturnUsing ?? fn.ReturnType.Kind switch
            {
                TypeKind.Bool => Register.Carry,
                TypeKind.U16 or TypeKind.I16 or TypeKind.Ptr => Register.AX,
                _ => Register.A,
            };
            CheckRegisterFits(fn.ReturnRegister.Value, fn.ReturnType, decl.ReturnType.Pos, allowFlags: true);
            if (fn.ReturnRegister == Register.Overflow && !decl.IsAsm && decl.Address is null)
                throw new CompileError(decl.ReturnType,
                    "Only an asm fn, an inline asm fn or a routine at a fixed address can return a bool using overflow: no instruction sets the V flag, so a fn cannot 'return true' in it.", "Return it using carry, zero or negative", "E0339");
        }
        else if (decl.ReturnUsing is not null)
            throw new CompileError(decl, "'using' needs a return type.", "Write it before 'using': -> u8 using A", "E0340");
        // A routine at a fixed address lists them after its address (DeclareRoutine).
        if (decl.Address is null) DeclareKeeps(decl, fn);

        Declare(fn, decl.Name);
    }

    /// <summary><c>-> never</c> on a function that is neither a routine at a fixed address nor an <c>asm fn</c> (spec 6.6).</summary>
    private static CompileError NeverNotAllowed(string name, SourcePos pos) =>
        new(pos, $"'-> never' is for a routine at a fixed address or an asm fn, and '{name}' is neither.", "Remove '-> never'", "E0959");

    /// <summary>A constant passed on every call of a routine at a fixed address: <c>true using carry</c>, <c>3 using X</c>.</summary>
    private void DeclareFixedInput(FunctionSymbol fn, ParamSyntax p, HashSet<char> usedRegisters)
    {
        var reg = p.UsingRegister!.Value;
        var value = p.FixedValue!;
        CheckExpr(value);
        if (value.ConstValue is not long v)
            throw new CompileError(value, "A fixed input must be a constant.", "Use a number, true, false or a const", "E0341");
        switch (reg)
        {
            case Register.Carry:
                if (value.Type.Kind != TypeKind.Bool)
                    throw new CompileError(value, "The carry takes true or false.", "Write 'true using carry' or 'false using carry'", "E0342");
                break;
            case Register.A or Register.X or Register.Y:
                Coerce(value, GrousyType.U8);
                break;
            default:
                throw new CompileError(p, $"A fixed input goes in A, X, Y or the carry, not {reg}.", "Use one of those", "E0343");
        }
        char key = reg == Register.Carry ? 'c' : reg.ToString()[0];
        if (!usedRegisters.Add(key))
            throw new CompileError(p, reg == Register.Carry ? new Message("The carry is set more than once.", "Remove one", "E0344") : new Message($"Register {reg} is used by more than one parameter.", "Use another register for one of them", "E0345"));
        fn.FixedInputs.Add((reg, v));
    }

    /// <summary>A routine that already exists at a fixed address: the address and the registers it keeps.</summary>
    private void DeclareRoutine(FnDecl decl, FunctionSymbol fn)
    {
        CheckExpr(decl.Address!);
        if (decl.Address!.ConstValue is not long a)
            throw new CompileError(decl.Address, "The address must be known at compile time.", "Use a number or a constant", "E0346");
        if (a < 0 || a > 0xFFFF)
            throw new CompileError(decl.Address, $"Address ${a:X} is outside memory.", "Use an address from $0000 to $FFFF", "E0347");
        fn.FixedAddress = (int)a;

        var usedRegisters = fn.Parameters.SelectMany(p => p.PassedIn!.Value.ToString().Where(char.IsUpper)).ToHashSet();
        foreach (var p in decl.Parameters.Where(p => p.FixedValue is not null))
            DeclareFixedInput(fn, p, usedRegisters);

        DeclareKeeps(decl, fn);
        foreach (var entry in decl.Changes) fn.Changes.Add((ChangedRange(entry), entry.Pos));
    }

    /// <summary>The addresses of one entry after <c>changes</c> (spec 6.6).</summary>
    private AddressRange ChangedRange(ChangedMemory entry)
    {
        int first = Address(entry.First);
        int last = entry.Last is null ? first : Address(entry.Last) - (entry.Inclusive ? 0 : 1);
        if (last < first)
            throw new CompileError(entry, "This range has no address in it.", "Write the lower address first, and '..=' to include the last one", "E0981");
        return new AddressRange(first, last);

        int Address(Expr e)
        {
            CheckExpr(e);
            if (e.ConstValue is not long a)
                throw new CompileError(e, "An address after 'changes' must be known at compile time.", "Use a number or a constant", "E0982");
            // The end of a range written '..' may be $10000, just after the last byte of memory.
            if (a < 0 || a > (e == entry.Last && !entry.Inclusive ? 0x10000 : 0xFFFF))
                throw new CompileError(e, $"Address ${a:X} after 'changes' is outside memory.", "Use an address from $0000 to $FFFF", "E0983");
            return (int)a;
        }
    }

    /// <summary>
    /// The registers after <c>keeps</c>: a promise on a routine at a fixed address or an <c>asm fn</c>
    /// (6.6), checked in the code of a compiled function (6.1).
    /// </summary>
    private static void DeclareKeeps(FnDecl decl, FunctionSymbol fn)
    {
        foreach (var (reg, pos) in decl.Keeps)
        {
            if (reg is not (Register.A or Register.X or Register.Y))
                throw new CompileError(pos, $"'keeps' lists the registers A, X and Y, not {reg}. Flags always count as changed.", $"Remove {reg}", "E0348");
            if (!fn.Keeps.Add(reg))
                throw new CompileError(pos, $"{reg} is listed twice after 'keeps'.", "Remove one", "E0349");
            if (fn.ReturnRegister is { } ret && ret.Uses(reg))
                throw new CompileError(pos, $"'{fn.Name}' returns a value in {reg}, so it cannot keep {reg}.", $"Remove {reg} from 'keeps'", "E0350");
        }
    }

    private static void CheckRegisterFits(Register reg, GrousyType type, SourcePos pos, bool allowFlags)
    {
        bool ok = reg switch
        {
            Register.A or Register.X or Register.Y => type.Size == 1,
            Register.AX or Register.AY or Register.XY => type.Size == 2,
            _ => allowFlags && type.Kind == TypeKind.Bool,
        };
        if (!ok) throw new CompileError(pos, $"A {type} value cannot be passed using {reg}.", $"Use {(type.Size == 2 ? "AX, AY or XY" : "A, X or Y")}", "E0351");
    }

    /// <summary>Globals of the file being declared whose initial values hold addresses (spec 4), worked out after its last global.</summary>
    private readonly List<(VarDecl Decl, VariableSymbol Variable, Module Module)> _addressInits = [];

    private void DeclareGlobal(VarDecl decl)
    {
        StartDeclaring(decl.Name, decl);
        try { DeclareGlobalValue(decl); }
        catch
        {
            decl.Symbol = null;   // not declared: tried again at its module's turn, to break its name (spec 13)
            throw;
        }
        finally { _declaring.RemoveAt(_declaring.Count - 1); }
    }

    private void DeclareGlobalValue(VarDecl decl)
    {
        // A string or include_bytes() gives a [u8; N] array, which may be longer than 256 bytes.
        var bytes = decl.Init is null ? null : ByteSource(decl.Init);
        bool longBytes = !decl.IsLinear && !decl.IsIndexed;
        // [T; _] takes its length from a list, a string or a file (spec 4).
        int? listLength = decl is { TypeSyntax: ArrayTypeSyntax { Length: null } } ? decl.Init switch
        {
            ArrayLiteralExpr list => list.Elements.Count,
            _ when bytes is not null => RecordsInFile(decl, bytes) ?? bytes.Length,
            { } other when IsCompileTimeArray(other) => CompileTimeArray(other).Items.Length,
            _ => null,
        } : null;
        var type = bytes is not null && decl.TypeSyntax is null ? GrousyType.ArrayOf(GrousyType.U8, bytes.Length) : DeclaredType(decl, longBytes, listLength);
        if (!decl.IsData && decl.TypeSyntax is not null && decl.Init is not null && type.IsArray && type.Length > 256)
            throw new CompileError(decl.Init,
                $"'{decl.Name}' is a long byte array ({type.Length} bytes), which is zeroed at startup and has no initial value.", "Fill it at run time, or declare it with 'data'", "E0352");
        var v = new VariableSymbol(_module.Qualify(decl.Name), decl.Pos, type, VariableKind.Global, null)
        {
            IsData = decl.IsData, NoInit = decl.IsNoinit, DeclaredVolatile = decl.IsVolatile, IsIndexed = decl.IsIndexed,
        };
        decl.Symbol = v;
        v.Module = _module;
        ApplyPlacement(decl, v, allowAddress: true);
        if (decl.IsNoinit && decl.Init is not null)
            throw new CompileError(decl.Init, $"'{decl.Name}' is noinit, so it cannot have an initial value.", "Leave out one or the other", "E0353");
        if (decl.IsNoinit && v.FixedAddress is not null)
            throw new CompileError(decl, $"'{decl.Name}' is at a fixed address, which is never zeroed;", "Leave out 'noinit'", "E0354");

        // A single value placed with '@' is bytes the hardware reads, such as the NES's interrupt vectors
        // (spec 12.2: data nmi_vector: u16 @ $FFFA = addr(frame)); provisional, question 157.
        if (decl.IsData && !type.IsArray && !type.IsStruct && v.FixedAddress is null && v.Region is null)
            throw new CompileError(decl, "Data must be an array, a string or a struct, unless it is placed with '@'.", "Use 'const' for a single value", "E0355");
        if (decl.Init is not null)
        {
            if (v.FixedAddress is not null && !decl.IsData)
                throw new CompileError(decl.Init, "A variable at a fixed address cannot have an initial value.", "Assign it at the start of main, or use data", "E0356");
            if (v.Region is not null && !decl.IsData)
                throw new CompileError(decl.Init, "A variable in a region cannot have an initial value: the region is not part of the program file.", "Assign it at the start of main", "E0357");
            if (bytes is not null && FileOf(decl) is { } file && (type.IsStruct || type.IsStructArray))
            {
                CheckRecordFile(decl, type, bytes.Length, file);
                v.InitialBytes = bytes;
            }
            else if (bytes is not null)
            {
                if (!type.IsArray || type.Element!.Kind != TypeKind.U8)
                    throw new CompileError(decl.Init, $"This value is a [u8; {bytes.Length}] array, but '{decl.Name}' is {type}.", $"Change the type to [u8; {bytes.Length}]", "E0358");
                if (type.Length != bytes.Length)
                    throw new CompileError(decl.Init, $"Expected {type.Length} bytes, found {bytes.Length}.", $"Change the length to {bytes.Length}, or write '_' to take it from the value", "E0359");
                v.InitialBytes = bytes;
            }
            else if (UsesAddr(decl.Init)) _addressInits.Add((decl, v, _module));
            else
                v.InitialBytes = ConstantBytes(decl.Init, type, v);
        }
        Declare(v, decl.Name);
        _globals.Add(v);
    }

    /// <summary>The variable's type: written out, or taken from the initializer.</summary>
    /// <param name="longBytes">A global's byte array may be longer than 256 (spec 3.2).</param>
    /// <param name="listLength">The length of a global's list initial value, for <c>[T; _]</c> (spec 4).</param>
    private GrousyType DeclaredType(VarDecl decl, bool longBytes = false, int? listLength = null)
    {
        if (decl.IsIndexed)
        {
            var t = decl.TypeSyntax is null ? null : ResolveType(decl.TypeSyntax, listLength: listLength);
            if (t is null || !t.IsStructArray)
                throw new CompileError(decl,
                    "'indexed' is for arrays of structs, e.g. 'indexed var list: [Enemy; 20]'. Arrays of numbers are indexed directly.", "Remove 'indexed'", "E0365");
            if (t.Size > 256)
                throw new CompileError(decl,
                    $"An indexed array is at most 256 bytes, so that every byte is reachable with an 8-bit offset; '{decl.Name}' is {t.Size} ({t.Length} records of {t.Element!.Size}).", "Use fewer records, or step through it with a pointer", "E0366");
            return GrousyType.ArrayOf(t.Element!, t.Length, linear: true);
        }
        if (decl.IsLinear)
        {
            var t = decl.TypeSyntax is null ? null : ResolveType(decl.TypeSyntax, listLength: listLength);
            if (t is null || !t.IsArray)
                throw new CompileError(decl,
                    "'linear' is for arrays of 16-bit values or structs, e.g. 'linear var pts: [u16; 32]' or 'linear var list: [Enemy; 8]'.", "Remove 'linear'", "E0367");
            if (t.Element!.Size == 1 && !t.Element.IsStruct)
                throw new CompileError(decl, $"'linear' is only for arrays of 16-bit values or structs: the elements of a {t} are one byte each, so they are already stored in order.", "Remove 'linear'", "E0368");
            if (!t.Element.IsStruct && t.Length > 128)
                throw new CompileError(decl,
                    $"A linear array of 16-bit values has at most 128 elements, so that the doubled index fits in a register; '{decl.Name}' has {t.Length}.", "Leave out 'linear' to store it split", "E0369");
            return GrousyType.ArrayOf(t.Element, t.Length, linear: true);
        }
        if (decl.TypeSyntax is not null) return ResolveType(decl.TypeSyntax, longBytes: longBytes, listLength: listLength);
        if (decl.Init is null) throw new CompileError(decl, $"'{decl.Name}' needs a type or an initial value.", $"Write one: var {decl.Name}: u8", "E0370");
        if (decl.Init is ArrayLiteralExpr || IsCompileTimeArray(decl.Init))
            throw new CompileError(decl, decl.IsData ? new Message("Data arrays need a written type.", $"Write data {decl.Name}: [u8; _] = [...], where '_' takes the length from the list", "E0371") : new Message("Array variables need a written type.", $"Write var {decl.Name}: [u8; _] = [...], where '_' takes the length from the list", "E0372"));
        if (decl.Init is StructLiteralExpr lit) return ResolveType(new NamedTypeSyntax(lit.Pos, lit.StructName));
        CheckExpr(decl.Init);
        if (decl.Init.Type.IsStruct) Coerce(decl.Init, decl.Init.Type); // "A struct cannot be used as a value"
        return DefaultType(decl.Init);
    }

    /// <param name="layOut">False for the target of a pointer, which may be a struct still being laid out (<c>next: ptr Enemy</c>).</param>
    /// <param name="longBytes">
    /// A global's type: a byte array may be longer than 256 (spec 3.2). Like <paramref name="listLength"/>, it is
    /// for the outer type only, not for an element, a struct laid out or a constant declared while it is resolved
    /// (review code-quality-semantics 9).
    /// </param>
    /// <param name="listLength">The length of a global's list initial value, for <c>[T; _]</c> (spec 4).</param>
    private GrousyType ResolveType(TypeSyntax syntax, bool layOut = true, bool longBytes = false, int? listLength = null)
    {
        switch (syntax)
        {
            case NamedTypeSyntax n:
                switch (n.Name)
                {
                    case "u8": return GrousyType.U8;
                    case "i8": return GrousyType.I8;
                    case "u16": return GrousyType.U16;
                    case "i16": return GrousyType.I16;
                    case "bool": return GrousyType.Bool;
                    case "ptr": throw new CompileError(n, "'ptr' needs the type it points to.", "Write e.g. 'ptr u8'", "E0393");
                }
                switch (Lookup(n.Name))
                {
                    case StructSymbol s:
                        if (layOut) LayOut(s);
                        return s.Type;
                    case null when n.Name.Contains('.'):
                        throw NotDeclared(n.Name, n.Pos);
                    case null:
                        throw new CompileError(n, $"Unknown type '{n.Name}'.", "Check the spelling, or declare a struct of that name", "E0394");
                    default:
                        throw new CompileError(n, $"'{n.Name}' is not a type.", "Use a number type, bool, ptr, an array or a struct", "E0395");
                }
            case PointerTypeSyntax p:
                var target = ResolveType(p.Target, layOut: false);
                if (!target.IsScalar && !target.IsStruct) throw new CompileError(p, "A pointer must point to a number, bool, pointer or struct.", "Use the array's element type: ptr u8", "E0396");
                return GrousyType.PointerTo(target);
            case ArrayTypeSyntax a:
                var element = ResolveType(a.Element);
                if (!element.IsScalar && !element.IsStruct) throw new CompileError(a, "Array elements must be numbers, bool, pointers or structs.", "Use one array per row, or a longer array", "E0397");
                long len;
                if (a.Length is null)
                {
                    len = listLength ?? throw new CompileError(a,
                        "The length '_' is taken from a list or string initial value, include_bytes(), a list built with 'for' or a const fn's array, so it works only on a global var or data with one, as in 'data t: [u8; _] = [1, 2, 3]'.", "Write the length here", "E0398");
                }
                else
                {
                    CheckExpr(a.Length);
                    len = a.Length.ConstValue ?? throw new CompileError(a.Length, "Array length must be known at compile time.", "Use a number or a constant", "E0399");
                }
                if (len < 1 || len > 256 && !(longBytes && element.Size == 1 && element.IsInteger))
                    throw new CompileError(a.Length?.Pos ?? a.Pos, len > 256 ? new Message($"An array of {element} has at most 256 elements. Only a global var or data of u8 or i8 may be longer (spec 3.2), and it is used through a pointer.", "Split it into arrays of at most 256", "E0400") : new Message($"Array length must be 1 to 256, not {len}.", "Use a length in that range", "E0401"));
                if (len > 0x10000)
                    throw new CompileError(a.Length?.Pos ?? a.Pos, $"An array of {element} has at most 65536 elements, all of memory, not {len}.", "Use a smaller length", "E0402");
                return GrousyType.ArrayOf(element, (int)len);
            default:
                throw new InvalidOperationException();
        }
    }
}
