using Grousy.Compiler.Backend;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Syntax;
using Grousy.Cpu;
using static Grousy.Cpu.AddressingMode;
using static Grousy.Cpu.Mnemonic;

namespace Grousy.Compiler.Tests;

/// <summary>What an instruction does to memory, the one answer the backend's passes use (review backend 8). Spec 13 (compiler design).</summary>
public class MemoryUseTests
{
    private static readonly FunctionSymbol F = new("f", default);
    private static readonly VarOperand V = new(new VariableSymbol("v", default, GrousyType.U16, VariableKind.Local, F), 1);

    // object: Instr and MemoryTarget are internal (architecture finding 12), and a test method is public.
    public static TheoryData<object, bool, bool, object> Cases() => new()
    {
        { new Instr(Lda, Absolute, V), true, false, MemoryTarget.Byte },
        { new Instr(Sta, ZeroPage, V), false, true, MemoryTarget.Byte },
        { new Instr(Inc, Absolute, V), true, true, MemoryTarget.Byte },
        { new Instr(Sta, AbsoluteX, V), false, true, MemoryTarget.Element },
        { new Instr(Lda, IndirectIndexed, V), true, false, MemoryTarget.Pointer },
        { new Instr(Sta, IndirectIndexed, V), false, true, MemoryTarget.Pointer },
        { new Instr(Jmp, Indirect, V), false, false, MemoryTarget.Pointer },
        { new Instr(Sta, Absolute, new AddrOperand(0xD020)), false, true, MemoryTarget.Number },
        { new Instr(Sta, Absolute, new LabelOperand(new Label("patch"), 1)), false, true, MemoryTarget.Code },
        { new Instr(Asl, Accumulator), false, false, MemoryTarget.None },
        { new Instr(Lda, Immediate, new Imm(1)), false, false, MemoryTarget.None },
        { new Instr(Jsr, Absolute, new LabelOperand(new Label("g"))), false, false, MemoryTarget.None },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Reads_writes_and_where(object instruction, bool reads, bool writes, object where)
    {
        var (i, target) = ((Instr)instruction, (MemoryTarget)where);
        var use = MemoryUse.Of(i);
        Assert.Equal((reads, writes, target), (use.Reads, use.Writes, use.Target));
    }
}
