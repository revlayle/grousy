# Review: Bytes in `asm`

Branch `asm-bytes` at `d60a364f`, from `main` at `0272b7a0`, reviewed 2026-12-21. Scope: roadmap "Bytes in `asm`"; decision 2026-12-20, "bytes in `asm`"; spec 9 ("Bytes lines").

Verdict: ready

`.byte` and `.word` do what spec 9 says in every place they can stand, each error the roadmap lists has a test, and the Apple II quits and resets through the new `apple2.exit`. There is one suggestion, a missing test.

What was run on the branch, on Windows:

- `dotnet test`: 13,030 compiler tests passed, 20 skipped. `BenchmarkTests` and `SkillTests` are among them, and the benchmark baseline is not in the diff.
- `GROUSY_TARGET` set to `atari`, `apple2` and `nes`, `Platform!=c64`, the assembly, startup and Apple II tests only: 302 passed on each.
- AppleWin, an enhanced IIe and a II+ with a language card: a program that calls `apple2.exit`, and one that jumps through the ROM's reset vector (`jmp ($FFFC)`), both come to ProDOS's selector.
- By hand, with `grousy.exe` built from the branch: the cases below.
- Not run: the rest of the suite on the other targets, `compare-outputs.ps1`, `GROUSY_REAL`, `GROUSY_PUBLISHED`, and Ctrl+Reset pressed on the keyboard, which the coding session reports as checked.

## Findings

1. **Suggestion: no test for an address outside memory on a bytes line.** `EncodeInlineBytes` (`src/Grousy.Compiler/Backend/Assembler.Layout.cs`) calls `CheckInMemory`, and `BytesValue` (`src/Grousy.Compiler/Semantics/Checker.Asm.cs`) calls `CheckAsmOffset`. Both work: `.word v+65000` gives E0711 and `.word v+70000` gives E0133. But `AsmBytesTests` has neither, and without the first check the assembler would keep 16 bits of the address and say nothing. Add both to `AsmBytesTests`, and one with `.byte (v+65000).lo`.

## Checked by hand

- **Operands:** a local array and struct fields named only on bytes lines keep their memory, and the listing has their addresses; a register parameter named by `.byte n.lo` is stored and read again after the block; a routine at a fixed address (`.word CHROUT`), the enclosing function itself, `main`, `fz-1`, `.label-1`, a character, `true`.
- **Wrong operands:** `1.5`, `-v.lo`, `v.lo+1`, a loop variable in X, an inline function, a missing comma, `;`, a line that ends in a comma, no operand. Each gives an error at its place.
- **Placement:** bytes first in a second `asm` block of a function, after `brk`, a jump back to a label of bytes after a `jsr`, `beq` to the first of two labels before bytes: errors. `jmp (.t)`, and `bit`, `lda`, `sta` and `inc` of a label of bytes: accepted.
- **Size:** a table of 256 bytes over a page end reads right at both ends. A branch over 128 bytes of `.word` is out of range, with the right distance.
- **Generators:** one that emits a jump over its own bytes, with a `label()` in `.byte` and `.word`, called twice in a block: each copy has its own label.
- **Dead code:** `if false` with `.word fz` leaves `fz` out of the program.
- **`grousy run` on the Apple II** reads the bytes after `jsr $BF00` and reports "The program quit (MLI QUIT)".

## Code read

- **Control flow:** the optimizer never treats a bytes line as an instruction. The passes that look for the next or the last instruction stop at one, and `ExitsOf` goes over it, which is right after a `jsr` and unreachable after a `jmp`, `rts` or `rti`. The labels it names count as entered from elsewhere.
- **Variables:** a name on a bytes line has its address taken, so its stores stay and its value is read again after a call. An `inline asm fn`'s frame variables move with each copy.
- **Functions:** `TakeAddress` is shared with `#f.lo`, and the call graph sees a function named on a bytes line.
- **The final `rts`:** decided by the last instruction before the closing bytes; a label at the end still gets one.

Two things that are not findings:

- `.lines` has no row for a bytes line, since it is made from the instructions. `data` has none either, and `grousy bench` and the report do count the bytes. The spec session may want to say so in the guide's sentence on `game.lines`.
- `jmp ($10FF)`, with a number, still compiles with no error, though the 6502 reads its high byte from `$1000`. It did before this branch. E0155 covers variables at a fixed address, and E0957 now covers labels.

## Provisional choices (question 251)

None is blocking; each is cheap to undo.

- (a) **The reset still goes through `apple2.exit`**, which differs from the roadmap's words. The aim is met: a program that does not call `apple2.mli` no longer includes it. A second copy in the startup would save nothing.
- (b) **`emit` takes bytes lines:** follows from generators giving the block's lines, and the placement rule is applied after they run.
- (c) **E0957:** right to report, since a table of vectors in a block is a use this milestone adds. The fix it gives works.
- (d) **A jump to a label of bytes with an offset is an error:** agrees with spec 9's rule.

## Done when

- [x] **Errors, each with a test:** out of range, `#`, a string, a whole address in `.byte`; after an instruction that falls through, and first in a block; `jmp`, `jsr` and a branch to a label of bytes; `.byte` and `.word` as label names.
- [x] **Tests:** each operand form byte for byte; a `jsr` to a routine that returns past its bytes, with the registers after it; a table after `rts` read with `lda .table,x`; an `asm fn` that ends in bytes after `jsr` and after `rts`; an `inline asm fn` with bytes, inlined twice.
- [x] **On every platform:** see above for what this review ran on each.
- [x] **The Apple II:** `apple2.exit` has inline bytes, `apple2.mli` is left out unless called, 21 bytes less in a program. `apple2.mli` is unchanged.
- [x] **AppleWin:** quit and reset come to the selector on both models.
- [ ] **After the merge, for the spec session:** bytes lines in the guide's assembly chapter and in the grammar (chapter 13).
