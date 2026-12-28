# Roadmap archive

Finished milestones, moved here from `docs/roadmap.md` in the order they stood there. Owned by the spec session; `/merge` moves a milestone here. Search this file; do not read it whole. "Above" and "below" may point to a milestone that is still in `docs/roadmap.md`.

## M1: Core compiler (done)

`u8`/`i8`/`u16`/`i16`/`bool`, constants, globals and locals, `@ $addr`, `@ zp`, `u8`/`u16` arrays (split), functions with memory and `using` register parameters, returns in A / A-X / flags, `if`/`while`/`for` (direction, `step`, `using X`, `_`), `break`/`continue`, operators, `.lo`/`.hi`, zero-page allocation, shared frames, built-in assembler with long-branch fixing, C64 `.prg`, CLI.

## M2: Pointers, data and strings

Spec: 2.1 (char and string literals), 3.4, 3.5 (pointer conversions), 4 (`data`), 4.1 (`include_bytes`), 8.2 (dereferenced pointers in zero page).

- `ptr T`, `addr(name)`, `p[i]` with `(zp),y`, `p + n`, pointer `as` conversions, `ptr` ↔ `u16`
- Dereferenced pointers are forced into zero page; error if it is full
- `data` declarations for read-only arrays and strings
- Char literals `'A'` and string literals in PETSCII; `screen"..."` for screen codes
- `include_bytes("file")`, path relative to the source file

Done when: a program can copy a string to the screen through a pointer, a `data` table is readable by index, and pointer arithmetic across page boundaries is tested.

## M2 follow-up (small, at the start of M3)

Spec: 2.1, 3.4. From the M2 questions settled in `docs/decisions.md`.

- `p - q` of two pointers gives a `u16`
- Prefixed char literals (`screen'A'`)
- The `petscii_mixed` and `screen_mixed` encodings; explicit `petscii` prefix
- The encoding is part of the platform description (default per target)

## M3: Assembly blocks and KERNAL calls

Spec: 6.6, 9.

- `asm { }` blocks and `asm fn` with typed signatures, parsed into the compiler's instruction objects
- Operands may name Grousy variables, constants, arrays, functions; `name+1`; `.lo`/`.hi`; local `.labels`
- The compiler computes registers and variables used by each block
- Routines at a fixed address: `fn name(...) @ $addr keeps X, Y` with no body; calls are `jsr $addr`; register parameters only; calls allowed in `using X`/`using Y` loops when the routine keeps that register; fixed inputs (`true using carry`, `3 using X`); `-> u16 using XY` (and `AY`)
- An example calling KERNAL `CHROUT` ($FFD2) declared as a routine at a fixed address, inside a `for ... using X` loop

Done when: the example prints text in VICE, the call compiles to a direct `jsr $FFD2` (checked in the listing), and asm blocks mixing with compiled code are tested in the emulator.

## M4: Imports and the first standard library

Spec: 2.2, 10.1.

- `import name`, qualified names (`text.put`), module lookup in the compiler's `lib/` folder then next to the source file, each module loaded once, platform modules only on their platform
- Multi-file programs through the same mechanism
- `lib/math`, `lib/mem`, `lib/text`, and the KERNAL part of `lib/c64` (needs `asm fn` from M3)
- Library functions tested exhaustively (8-bit) or on edge values (16-bit), with cycle counts recorded

Done when: an example imports `text` and `c64`, prints a message and a number with the KERNAL and writes text to screen memory, verified in VICE; an unused import adds no bytes to the program.

## M5: Structs

Spec: 3.3.

- Struct declarations, field offsets, `@` offsets for register maps, nesting
- Struct variables, structs at fixed addresses (volatile), access through `ptr`, `sizeof`
- Arrays of structs as one array per field; `linear` arrays of whole records
- Errors: struct assignment, comparison, struct parameters, `p[i]` on struct pointers, variable index into array fields of struct arrays

- `lib/c64` register structs for the VIC-II, SID and CIA chips

Done when: a VIC-II register struct at `$D000` works in VICE, and a list of enemies updates through both indexing and pointers.

## M5 follow-up (small, at the start of M6)

Spec: 2.2 (`private`), 3.2 (`linear` number arrays), 3.4 (`addr()` of fields). From the M4/M5 questions settled in `docs/decisions.md`.

- `private` on top-level declarations, enforced in Grousy code and assembly; mark the library's work variables and tables `private`
- `addr(player.name)` for fields of struct variables and fixed-address structs
- `linear` arrays of `u16`/`i16`/pointers: interleaved layout, `pts[i]` with `asl` (spec 11 shape), at most 128 elements, `addr()` gives `ptr u16`; error on one-byte elements

## M6: match, interrupts and function modifiers

Spec: 5 (`match`), 6.2, 6.3, 8.1 (interrupt roots).

- `match` with values, `,` alternatives, `..=` ranges, `_`; jump tables for dense cases, compare chains otherwise
- `interrupt fn` (saves used registers, `rti`), its own frame root; error for functions reachable from both main and an interrupt
- `inline fn`, `noinit`
- An example raster interrupt on the C64

Done when: the raster example runs in VICE and `match` code shapes are checked in tests.

## M7: Optimizer, first pass

M6 follow-up first (spec 6.3, 6.5, 8.1; settled in `docs/decisions.md`):

- `addr(f)` of functions without memory parameters; frames of address-taken functions and what they reach overlap nothing
- Functions with no memory of their own may be reached from two roots; the error names a hidden temporary when that is the reason
- `lib/c64` functions to install an interrupt handler (e.g. `set_irq`); the coding session proposes the exact set, and the raster example uses them

Then:

- Volatile memory (spec 4): platform volatile areas, the `volatile` keyword, variables shared between roots, pointer accesses; the error for a fixed-address variable overlapping the program
- Keep register parameters in registers when the function does not need the register
- Track register contents to remove redundant loads (e.g. `lda` after `sta` of the same value)
- Remove unreachable code (e.g. `rts` after an endless loop)
- Loop variables in X/Y automatically when the body allows it
- A benchmark set with byte and cycle counts; a regression fails the tests

## M8: Benchmarks against other compilers

M7 follow-up first (spec 3.2, 6.5, 8.1, 12.2; settled in `docs/decisions.md`, 2026-11-02):

- **Private variables shared with the module's own handler** (spec 8.1). In `Checker.CheckPrivateGlobalsPerRoot`, skip a private variable when one of the two roots is an `interrupt fn` declared in the variable's own module. Tests in `InterruptTests`:
  - a `timer` module with `private var ticks: u16`, an `interrupt fn tick()` that increments it, and `fn now() -> u16` that returns it; a main file that calls `timer.now()` compiles and, run with `irqEvery`, sees `ticks` grow (it is volatile, so a wait loop rereads it);
  - the existing case stays an error: `math.mul8` in main and `math.div8` in a handler declared in the main file;
  - a module handler sharing a private variable with main through a *different* module (handler in `a`, variable in `b`) stays an error.
- **A `for` loop with constant bounds that indexes past the end of an array is a compile error** (spec 3.2), e.g. `for i in 0..20 { a[i] }` on a `[u8; 10]`, when the index is the loop counter itself. The message names the array, its length and the loop's last value. Test in the array tests.
- **`c64.interrupts_on()` and `interrupts_off()` inline**: `cli` / `sei` with no `jsr`. Check the listing in `C64LibraryTests`. The comments of `set_irq` and `set_nmi` say the handler must be an `interrupt fn`.

Then:

- The same tasks in Grousy, hand-written assembly, Prog8 and cc65
- A report of bytes and cycles per task

## M9: Closing the gap with assembly

Spec: 5.1 (variable step), 6.2 and 7 (`inline asm fn`), 11. From the M8 comparison questions settled in `docs/decisions.md` (2026-11-02); the gaps are in `tests/benchmarks/comparison.md`.

- **Variable `u8` step** in `for` loops that count up with a `u8` counter: evaluated once, stops when adding the step carries past 255; `..=255` gives `adc` / `bcc` with no compare (spec 11 shape, listing test). Errors: a negative or 16-bit variable step, a variable step in a loop counting down. Tests at edge values (step 1, 128, 255; start 0 and 255; end below 255).
- **`inline asm fn`**: the assembly is copied in place of the `jsr`, no `rts` added; register parameters only (memory parameters and fixed inputs are errors); flag returns give `if f()` / `!f()` / `v = f()` with only the branch or store. An empty body reads the flag left by an `asm` block directly before the statement; nothing that changes flags is placed between them. For `while f()` the same holds for the test after each pass when the loop body ends with an `asm` block (added 2026-11-02, M9 question 43; listing test); no diagnostic in any case. `c64.interrupts_on()`/`interrupts_off()` become `inline asm fn`.
- **Optimizer** (no spec change; each with an `OptimizerTests` case and its benchmark delta in the commit):
  - `x & $80 != 0` followed by `x << 1` on the same byte as one `asl` and a carry test (`crc8`);
  - a constant offset folded into the `abs,x` address: `stack[sp - 1]` as `ldx sp` / `lda stack-1,x` (`interp`);
  - X (or Y) reused across array accesses with the same index;
  - shorter `match` exits: an arm that ends the loop body branches to the loop test directly; the range check uses a short branch when the default is in range;
  - asm `cli`/`sei` (and other blocks) forget only what `AsmEffects` says they change (M8 part 1 review finding 2).
- Rewrite `tests/benchmarks/sieve.grousy` with the variable step, and other benchmarks where the new features fit; update the baseline and `comparison.md`.

Done when: `sieve`'s inner loop compiles to the same instructions as `tests/benchmarks/asm/sieve.asm` (listing test); the comparison totals are below M8's 1373 bytes / 526134 cycles, with the new numbers in `comparison.md`; all tests pass.

## M10: Cross-platform standard library

Spec: 2.2 (module parameters), 4.1 (`assert`), 6.3 (`cld` in handlers, `interrupt fn` parts), 10.1 ("Planned for M10").

Language first:

- Module parameters: the `module name(P: type = default, ...)` header, `import name(P = value)` in the main file only; errors for a header name that differs from the file, a header in the main file, parameters set outside the main file, unknown or repeated names, values that do not fit
- Compile-time `assert cond, "message"` at the top level; reported at the importing line when a module parameter caused it
- `interrupt fn` called from another `interrupt fn` as a part (`rts`, no saving), with register parameters and return values; installing a part that has them is an error; calling one from non-interrupt code is an error; decision 34 extended to parts. Test: two module parts sharing private state with their module's main-side functions, combined in one handler under `irqEvery`

Then the library:

- Interrupt handlers start with `cld` unless they execute no `adc`/`sbc` and no `jsr`; listing tests both ways
- `wide`: `U24`/`U32` structs; set, copy, add, subtract (also with a `u16`), increment, compare, multiply, divide, decimal (optionally fixed width) and hex output, for both widths
- `bcd`: 1-4 byte packed decimal counters: add, subtract, compare, digits
- `math`: `muls8`, `divs8`, `abs8`, `abs16`, `min`/`max`/`clamp` for `u8` and `i8` as `inline asm fn`, `sin8`/`cos8`
- `random`: 8- and 16-bit xorshift, seed, value below `n`
- `text`: `dec8s`, `dec16s`, fixed-width decimal; `mem.copy_back`
- Spec 10.1 tables updated with the signatures as built; cycle counts in `docs/status.md`'s library table

Tests as in M4: 8-bit routines for every input, 16/24/32-bit on edge values (0, 1, 255/256 boundaries of each byte, the maximum, wrap-around) and against C#; `bcd` on every two-digit pair; `random` checked for its full period. An unused module adds no bytes.

Done when: an example keeps a 32-bit score with `wide` and a BCD score with `bcd`, shows both on screen and plays a sound or moves a sprite with `sin8` and `random`, checked in VICE; a test runs a `bcd` add in main while an IRQ handler with arithmetic fires, and both give correct results.

## M11: C64 graphics library: sprite multiplexer and scrolling

Spec: 10.1 ("Planned for M11"), 6.3 (parts).

- `lib/c64/sprites.grousy` with `module sprites(COUNT: u8 = 32, FLICKER: bool = false)` and asserts on `COUNT`
- `lib/c64/scroll.grousy`: fine scroll helpers, double-buffered eight-way character scrolling, color RAM fixed or shifted, filling from a character map
- Cycle budgets recorded in `docs/status.md`: `update()` for 32 sorted and unsorted sprites, the raster handler per group, a coarse scroll step

Tests: the handler's register writes per raster line in the emulator (as the raster test), sprite order after `update()` against C#, `COUNT` at 8 and 64, more than 8 sprites on a line with and without `FLICKER`; scroll buffers after each coarse step in all eight directions; both modules combined in one handler.

Done when: an example scrolls a character map in eight directions with at least 24 multiplexed sprites over it, without visible glitches in VICE, using `import sprites(COUNT = 24)` or more, with one program-owned handler calling both modules.

## M12: Memory layout and binaries without `main`

Spec: 8.4 (memory layout, `data` at a fixed address), 12.3 (programs without `main`).

- `memory { ... }` in the main file: `program`, `zeropage`, `reserved`, `region name`, `volatile` (`overlay name` parsed, "not supported yet" until M13); constants from imports in ranges; replace/add rules as in 8.4; errors for a block outside the main file, overlapping ranges, a `main` program whose first area does not start at the platform's code start, code that does not fit (listing the areas)
- `@ region` on `var` and `data`; `data x @ $addr` in a `program` or `reserved` area; the program file covers lowest to highest used address, gaps zero-filled, file size in the report
- `export f, ...` without `main`: jump table (`jmp setup`, then the exports in order), `setup` without the call to `main`, `.prg` with no BASIC line; exports from the main file with register parameters only; all entries one root
- `name_api.grousy`: each entry as a routine at a fixed address with `keeps` from the code, constants for every range the binary uses

Tests: placement in each kind of area, functions never crossing an area, a zero-filled gap, every new error; a binary called entry by entry in the emulator (`setup` first), its `_api` module imported by a host that reserves the binary's memory, and the host's calls checked; `keeps` in the `_api` file matching the code.

Done when: a music player built as a binary at `$C000` (`init`, `play`) is loaded by a Grousy host that calls `play` from its raster handler, checked in VICE; a game-style program places sprite data with `data ... @ $2000` in a reserved range.

## M13: Overlays

Spec: 8.5.

Follow-up first (settled 2026-11-02/03):

- A module's function called only from the module's own `interrupt fn`s counts as its interrupt side for private variables (spec 8.1, question 48); `sprites.put` can become a plain `fn`. Tests: such a helper using a private variable shared with main-side functions compiles; the same helper also called from main is still the error.
- Constant conditions folded before reachability (spec 2.2, question 49): an `if` on a constant compiles only the branch taken, and functions called only from the other branch are not compiled or allocated. Test: `sprites` without `FLICKER` has no `build_flicker` and no `shown`/`disp`; bytes before and after in the commit message.
- A region named like a constant or other main-file symbol is an error (spec 8.4, question 51), with a test.
- `{` on the line after a block header (spec 2), for every construct listed there; tests in `ErrorTests` or the parser tests for each, plus a `{` after a line break where no block is expected still being an error.

Then:

- `overlay name` areas; `import m @ area` in the main file only; one file per overlay module, loading at its area's start, holding its code, `data` and variables with initial values
- Errors: a call between overlays of the same area, the main file in an overlay, an overlay that does not fit (with its size), `@ area` outside the main file or naming a non-overlay area
- Overlays in one area share their variables' memory (RAM and zero page)
- `c64.load` through the KERNAL

Tests: two overlays in one area loaded in turn in the emulator (stand-in for the KERNAL load), each finding its variables at their initial values; resident code calling each; shared memory shown in the report; every new error.

Done when: an example loads two levels from disk into one area in turn and runs each, checked in VICE with a `.d64` image.

## M13 follow-up (small, at the start of the next coding session)

Spec: 4, 8.4, 8.5. Settled 2026-11-03, after the M13 re-review.

- A `volatile` fixed-address variable may overlap an overlay's file (M13 review finding 3 made every such overlap an error). Without `volatile` the error stays, and its message suggests `volatile` for an intended overlap or naming the overlay's variable. A write to such a variable makes the optimizer forget every variable, as a write through a pointer does. Overlapping the resident program stays an error with `volatile` too.
- Fixed `data` in an overlay module (spec 8.5, question 58): `data x @ addr` inside the module's own area goes in its file, with the module's code, data and variables laid out around it. Errors: overlap with the module's other fixed data or fixed variables; an overlay module's fixed data outside its own area; a resident module's fixed data in an overlay area. Tests: two levels in one area, each with a header at the area's start and code after it, loaded in turn and read by resident code through a `volatile` fixed variable; the file's bytes (data at its address, gap zero-filled); each error.
- Uses of a sibling overlay (spec 8.5, question 56): `addr()` of a function or `data` of another overlay in the same area is an error, as using its `data` is; resident code may still take such addresses. Error tests for each.
- Fixed zero-page addresses in an overlay (spec 8.5, question 55): `var p: ptr u8 @ $FB` works in an overlay module, is not part of its file, and can be dereferenced; the main program naming the same address shares it. The `@ zp` error message suggests a local variable or a fixed address. Tests in `OverlayTests`.
- Long byte buffers (spec 3.2, decision 2026-11-04): `var x: [u8; n]` / `[i8; n]` with `n` above 256, zeroed or `noinit`, no initial value; in the variable area, a region or at a fixed address. Indexing it is an error suggesting a pointer; `addr(x)` gives `ptr u8`, `len(x)` a `u16`. Errors: an initial value, multi-byte elements, indexing (also for long `data`). Tests: a 2048-byte buffer in a region filled and read back through a stepped pointer in the emulator, cleared at startup unless `noinit`, region full, each error.
- `const` declarations before the `memory` block (spec 8.4, decision 2026-11-04): after the imports, only `const` lines may precede the block; any other declaration before it is still the error, whose message becomes "the memory block goes after the imports and constants, before other declarations". Tests in `MemoryTests`: a range using a constant declared above the block, one declared below, and a `var` before the block (error).
- Tests in `OverlayTests`: with `volatile`, the variable reads a value the overlay loaded and a write changes the overlay's variable, which the overlay then reads (both overlays loaded in turn); without it, the error and its message; `volatile` over the resident program is still the error; an optimizer test that a resident function reading an overlay variable, writing the aliased fixed variable, then reading the overlay variable again reloads it.

## M14: C64 device I/O library

Spec: 10.1, 6.6. No language change (decision 2026-11-03).

- `lib/c64/io.grousy` (working name `io`; the coding session may propose another): the KERNAL routines `SETLFS`, `SETNAM`, `OPEN`, `CLOSE`, `CHKIN`, `CHKOUT`, `CLRCHN`, `CHRIN`, `CHROUT`, `READST`, `LOAD`, `SAVE` as routines at a fixed address
- Whole files: `load(name, device, address)` and `save(name, device, first, last)`
- Sequential files: open, read and write bytes or blocks, close
- The drive's command channel (15): send a command (scratch, rename, ...), read the status message
- Errors from `READST` and the KERNAL's carry
- `c64.load` built on the same routines (same signature and behavior, spec 8.5)
- Needs the KERNAL banked in (not after `kernal_off()`); the module header says so. Fast loaders are out of scope.
- Signatures in spec 10.1 as built

Tests: KERNAL stand-ins in the emulator (`Run.Program` traps) checking arguments, call order and error results for each function.

Done when: an example saves a high-score file to disk, reads it back and shows the drive's status message, checked in VICE with a `.d64` image.

## M15: Indexing small linear struct arrays

Spec: 3.3 (planned; decisions 2026-11-03 and 2026-11-07).

- `list[i].field` with a variable index on a struct array of at most 256 bytes stored as records:
  - `linear var`: shifts; struct size 1, 2, 4 or 8, otherwise an error at the index suggesting `_` padding (to the next size) or `indexed` (with the table's size)
  - `indexed var`: a compile-time table of `i * sizeof(T)` (n bytes, only when indexed with a variable), any struct size; a word only before `var`; `indexed linear`, `indexed` on a non-struct array or on one over 256 bytes are errors
  - a constant index is a fixed address; a variable index into a linear array over 256 bytes is an error suggesting a pointer
- Padding fields `_` in structs: several allowed, may have `@`, cannot be read or written (error)

Tests: listing tests for the shift shapes (sizes 1, 2, 4, 8) and the table shape, the table's bytes in the report, every element and field against C# for both forms, `_` padding giving the expected `sizeof` and offsets, each error and its suggestion.

Done when: the tests pass and spec 3.3 describes the feature as built.

## M16: Locals of inline functions in each caller's frame

Spec: 6.2, 14.2 (decision 2026-11-02, M10 review finding 5).

- An inline function's locals and parameters go in each caller's frame, so an inline helper with locals can be called from any root
- `var` lines in an `inline asm fn` body
- Move the `math` inline helpers' work byte into a local

Tests: one inline helper with a local called from main and from a handler under `irqEvery`, both results correct; frames of two callers holding separate copies; `BenchmarkTests` (bytes and cycles in the commit message).

Done when: `math.min8` in main and in a handler compiles and runs correctly.

## M17: Analysis of the gap to hand-written assembly

Spec: 11 (code shapes); no language change in this milestone. Decision 2026-11-05.

The result is a report, `tests/benchmarks/analysis.md`, not features. The spec session reads it and schedules the fixes as later milestones.

- **llvm-mos first**: add the llvm-mos C compiler (`mos-c64-clang`, from the llvm-mos SDK) to `ComparisonTests` as a fifth column, built from the same C sources as cc65 so the two C columns compare compilers, not programs. Flags `-Os` (stated in the report, as cc65's are); the path set with an environment variable like the other tools (`MOS_CLANG`), and nothing runs without `GROUSY_COMPARE=1`. Bytes counted from `main` on, with the runtime routines it calls (e.g. multiply) and without its startup code; cycles from `main` to its return. If its code reveals a technique none of the others use, it goes into the analysis below like an asm difference.
- **Benchmarks**: for each of the nine tasks in `comparison.md`, compare Grousy's listing with the assembly version instruction by instruction, and account for the difference in bytes and cycles. Start with the largest gaps (`bubble`, `fib16`, `enemies`, `copy`, `sum16`).
- **Library**: pick at least six asm routines in `src/lib` (from `math`, `wide`, `bcd`, `text` and `sprites`), write each in plain Grousy, and compare bytes and cycles with the asm version. These are measurements and stay out of the library.
- **Classify every difference** as one of:
  1. *optimizer*: the compiler could produce the better code from the same source, with no language change;
  2. *how the Grousy is written*: a different way to write the source already gives the better code. These become advice for the guide;
  3. *language*: a feature would let the source say what the assembly does, e.g. a value kept in a register across a loop or call, or a carry passed between statements. Each one is checked against the design rules;
  4. *assembly only*: a trick that should stay in asm, e.g. self-modifying code, unusual uses of flags, or a layout chosen for one task.
- For each difference: bytes and cycles, the listing lines on both sides, and an estimate of what fixing it would save on the benchmark totals.
- Ranked summary: the changes worth making, the largest saving first, with their class.

Done when the report covers every benchmark and the chosen library routines, the class totals add up to the measured gap, and the spec session has a ranked list to schedule from.

## M18: Fixes from the analysis

Spec: 3.2, 11; decisions 2026-11-07. All class 1 (optimizer) items from `tests/benchmarks/analysis.md` section 7; no language change. Three parts, each reviewed before the next starts; the `F` numbers are the report's findings, with its estimated savings (cycles / bytes over the nine benchmarks).

Working material: `analysis.md` section 2 gives each finding with Grousy's instructions against the assembly's, section 3 the items per benchmark; `tests/benchmarks/profiles/<task>.txt` and `<task>.asm.txt` give every instruction with its execution count and cycles (regenerate with `GROUSY_COMPARE=1 dotnet test`, which needs 64tass for the assembly side). Start each fix from the benchmark where the report counts it, then generalize it with tests of its own.

**Part 1: local code shapes** (code generator and peepholes, about 90,000 / 190)

- F2: `a[i + c]` folded into the address (`lda a+c,x`) when the loop counter's bounds prove `i + c` does not wrap: constant bounds, or a variable end of the counter's type (`for i in 0..last` with `last: u8` gives `i <= 254`, so `i + 1` folds). Not from other accesses in the body (question 63 (b), deferred). Tests: the fold in a loop with constant and with variable bounds (listing); no fold for a 256-element ring buffer `buf[head + 1]` with `head = 255` (result is `buf[0]`), for `i + 2` under `0..last`, and outside a loop
- F1: an indexed or indirect operand used directly by `adc`, `sbc`, `cmp`, `and`, `ora`, `eor` (`lda b,x / adc a,x`, `lda (p),y / cmp (q),y`), 8- and 16-bit
- F4: `x > c` with a constant as `cmp #c+1 / bcc skip` (and `x <= c` likewise), keeping x in A; edge values `c = 0`, `254`, `255` (`x > 255` is never true)
- F6: `w += b as u16` as `lda b / clc / adc w / sta w / bcc + / inc w+1` (spec 11), and `-=` likewise
- F8: a 16-bit shift by a constant with one byte in A, without a memory copy
- F10: the small shapes, led by `p += 256` / `n -= 256` as `inc p+1` / `dec n+1` (spec 11); also no `clc` when the carry is known clear, negation as `lda #0 / sec / sbc`, no `cmp #0` after a load, no stores of 0 into memory the startup cleared and main has not written, a field bound used directly, Y known 0 after a `0..=255` loop, zeros stored together, `a[i] += 1` as `inc a,x`, `iny` for `ldy #c` after `ldy #c-1`
- F19: a commutative operand in A used as is (`eor crc` instead of `lda crc / eor b`)
- F21: a `bool using carry` result returned as the compare's own carry, without branches; also `>` and `<=` through `clc / sbc` where that is shorter

**Part 2: dataflow in the optimizer** (about 44,000 / 15)

- F3: no store to a local or temporary that is never read from memory afterwards
- F18: a local copy of an array element that is not written in between is replaced by the element (`cmp values,x`), and loaded into a free register only on the path that needs it after the element is overwritten
- F16: a `using A` (and `using AX`) parameter kept in its register while the body does not need it
- F17: A known on both paths after `bcc / inc hi` (`inc` does not change A)
- F5: after `sta a,x` the optimizer knows A holds the element

**Part 3: registers across loops, and layout** (about 12,000 / 50)

- F7, F11, F15: a global used by one root, or a local, kept in a free register across a loop with no call that reads it, stored back before the loop exits or a call; also across a `match` jump table (`interp`'s `sp` in Y); then the `jmp` over an `else` that became empty goes
- F13: an outer loop counter in a free register when the inner loop takes X
- F9: loop entry `jmp` and empty-range test dropped when the first test is known true; `dec / bne` where the decrement already set Z
- F12: an indexed array placed so its indexed range does not cross a page when there is room (RAM, no bytes in the file); the report shows the placement

Deferred: F20 (moving an independent shift before a bit test, 50 cycles) and F14 (no `match` range check when the value's range is known, 350 cycles; wants a value-range analysis once more cases need it). Question 63 (b), the fold proved from another access, is deferred too. Since 2026-11-08: F20 is rejected and F14 is replaced by `indexed match` (M19).

For every fix: correctness tests on programs other than the benchmarks, at edge values (0, 255, 256, wrap-around), compared with C#; a listing test of the new shape; the benchmark delta in the commit message (`BenchmarkTests` baseline rewritten in the same commit); in `analysis.md`, the measured saving next to the report's estimate.

Done when: the three parts are merged, `comparison.md` has the new totals, and the "how the Grousy is written" advice the fixes made unnecessary (`bubble.minus` with F2) is dropped from the report. The guide advice is written by the spec session after M18, from what is still true.

## M19: Tools and skills for coding agents

Decisions 2026-11-05, 2026-11-07 and 2026-11-08; after M18, so the skill does not teach workarounds the optimizer has since removed. Grousy is new, so a model has seen no Grousy code; what it needs must come from a skill and from tools that answer quickly and exactly. Two parts, each reviewed before the next starts.

**Before part 2 (spec session):** the "writing fast Grousy" advice in `docs/guide.md`, from what is still true after M18 (`tests/benchmarks/analysis.md` section 8: `copy`'s records of 4, `enemies`' element stored before its tests, `interp`'s `running` flag). The skill takes its advice from there. Written 2026-11-08: guide section 7.

**Part 1: compiler, tools and two small features**

- **`-> bool using overflow`** (spec 6.1, decision 2026-11-07): the V flag as a return of `inline asm fn`, `asm fn` and routines at a fixed address. Tests: `if f()`, `!f()`, `while f()` and `v = f()` on a flag set by `bit` (bit 6) and by a signed `adc` overflow; the empty-body form after an `asm` block; the error on a plain `fn` and as a fixed input.
- **`cpu` library module** (spec 10.1, decision 2026-11-07): `carry()`, `zero()`, `negative()`, `overflow()` as empty-body `inline asm fn`s. Tests: each function, plain and with `!`, in `if` and `while` after an `asm` block, against the flag the block set; the listing shows only the branch.
- **`indexed match`** (spec 5.2, 11; decisions 2026-11-08): always a jump table with no range check; a plain `match` becomes always a compare chain, and the programs that relied on the automatic table (`interp`, the raster example, others found by the tests) say `indexed match`. `BenchmarkTests` (bytes and cycles in the commit message; `interp` should lose its range check, about 350 / 5). Tests: `u8` and `i8` (negative lowest value), with and without `_`, gaps in the span, ranges, a value masked into the span, the listing shape and the tables in the report; a plain `match` of 8 or more compares stays a chain (listing)
- **From questions 65-67** (decision 2026-11-08): the two-roots error for a loop counter names the loop and suggests `using X` or `using Y` (spec 8.1), with a test; the `MatchTests` program that expects a read of `var reg: u8 @ $C000` to stay declares it `volatile` (spec 4).
- **Agent-friendly compiler output**: diagnostics as JSON (`grousy --json`: file, line, column, message, suggestion); a listing that links each source line to its instructions, bytes and cycles.
- **A measuring tool**: compile a snippet or a function, run it in the built-in emulator, and report bytes, cycles and chosen memory, so an agent can compare two ways of writing the same code. It should be a `grousy` subcommand, such as `grousy bench`, not a separate script.
- **A run tool**: run a program in the emulator for n cycles or until `main` returns, and dump memory ranges or the screen as text, so an agent can check behavior without VICE.
- Tests: each tool's output format.

**Part 2: the Grousy skill** (a Claude Code skill in this repository, usable as a plugin elsewhere)

- The language in brief, with the restrictions an agent would not guess (no recursion, arrays of at most 256, one-byte indexes, `using` registers, roots and private variables, flags as values and `cpu`); the cost of each construct; the "writing fast Grousy" advice from the guide; common errors and their fixes; when to use an `asm` block; how to use the part 1 tools.
- Tests: the skill's examples compile and give the stated costs, so the skill cannot drift from the compiler.

Done when an agent with only the skill and tools can write, check and measure a small program (e.g. a sprite moving under joystick control), and the skill's examples are checked by the test suite.

## M20: Index checks in the emulator, and signed loop variables

Spec: 14.4, 3.2, 5.1, 5.2.

- In test runs (`Run.Program`, and the M19 run tool), the built-in emulator reports a variable array index outside its array (`a[i]`, not pointer accesses), with the source line, using the compiler's debug information (the M19 source-to-instruction map). No code is added to the program. Arithmetic overflow is not checked (decision 2026-11-07).
- The check also reports an `indexed match` value outside its span (spec 5.2; built in M19)
- `for` loops with `i8` and `i16` counters, counting up and down, with constant and variable bounds and constant steps (spec 5.1, "Signed loop variables", and the spec 11 rows; decision 2026-11-08). A variable step and `using` on an `i16` counter are errors.
- **First, small** (question 75, spec 13): dedicated errors for `n++` / `n--`, a `*` dereference, `%` binary literals and a keyword used as a name, each with its fix. The skill's `errors.md` shows the new messages (`SkillTests`). Also `x += 2` / `x -= 2` on a `u8` in memory, not `volatile`, as two `inc` / `dec` (spec 11); `BenchmarkTests` and `SkillTests` are rewritten in the same commit, with the old and new totals.

Tests: the check fires on an index past the end (also through a folded offset such as `a[i - 1]`) and on an `indexed match` value outside its span, and stays quiet on a correct program, including one whose arithmetic wraps; loops at edge values (-128, 127, 0, wrap) against C#, the listing shapes of spec 11, the signed empty check with variable bounds, a non-±1 step that overflows past 127 or -128, and the errors for mixed signedness and a variable step; each new C-habit error, and that `a++b` and `a--b` still parse.

## M20 follow-up (before M21)

Spec: 3.1, 3.4, 4, 10.1, 11. Decisions 2026-11-08: "M20 provisional choices", "addresses of variables and data in initial values" and "Galaxy Stars port, first gaps". Small items from M20 and from the Galaxy Stars port (`C:\game-dev\galaxy-star\grousy\gaps.md`); done before M21 so the port can continue without workarounds.

- **Tools** (from M20): `grousy run --set $DC00=$FF` (and `grousy bench`) sets a memory byte before the run, so a whole game loop can be checked with a joystick value; `grousy bench` prints index errors (`RunResult.IndexErrors`) and fails a variant that has them.
- **`v += 2` / `v -= 2` on a variable held in X or Y** is `inx` / `inx` (`dex`, `iny`, `dey`), the spec 11 row.
- **`addr()` in initial values** (spec 4): of globals, `data`, struct-global fields and functions, alone, plus or minus a constant, or as `.lo` / `.hi`. Tested with split and `linear` 16-bit tables, one-byte `.lo` / `.hi` tables, fields, an overlay's data from resident code, and each remaining error.
- **Constant expressions computed exactly** (spec 3.1, 3.4). Tested at the edges: `320 - BOX` in a `u16`, `400 / 50` in a `u8`, a constant sum as a pointer argument, `~$0F` on `u8` and `u16`, a constant that no longer fits, typed constants with runtime values unchanged. A type error in a runtime expression names the operand that set the type.
- **A typed constant next to a wider value** (question 79, decision 2026-11-09; spec 3.1): the operation's type is chosen first, then the constant part is computed at that width, in an expression and in a compound assignment alike. Tested: `w & ~M`, `w &= ~M` and `w = ~M` with `const M: u8` all give `$FFF0` as the mask; `w + BOX * 30` adds 390; `x + BOX * 30` is an error; `x op= e` gives the same result as `x = x op e` for each operator with a typed constant.
- **An untyped constant computed from typed ones is a plain number** (question 81, decision 2026-11-09; spec 3.1). Tested: with `const BOX: u8 = 13` and `const AREA = BOX * 30`, `w + AREA` adds 390, `var v = AREA` is a `u16`, `x + AREA` is an error that names `x`; `const D = BOX * 2` next to an `i8` is allowed, as `26` is.
- **`.lo` / `.hi` on `addr(...)` in code** (question 83, decision 2026-11-09; spec 3.4), as already in initial values: `lo = addr(map).lo` loads `#<map`. Tested in code and tables, including a struct with a field named `lo`, where `addr(s).lo` is still the address byte.
- **`.lo` / `.hi` on `addr(...) ± constant` in code** (question 84, decision 2026-11-09; spec 3.4): `h = (addr(map) + 299).hi` is `lda #>(map+299)`, as in a table. A pointer variable's `p.hi` stays an error. The error for a runtime number before a pointer (question 85) names the operands as written (`Write 'p + n'`), not `addr() + n`.
- **A pointer converts to `u16` where a `u16` is expected** (decision 2026-11-09; spec 3.5, 4): assignment, initial value and table element, argument, return value, with no code. Tested: each of those, `[u16; n]` tables of `addr()` with offsets, and the errors that remain: `w + p`, `p == w` (a pointer in an operator) and a `u16` variable into a pointer.
- **`[T; _]`** (spec 4), with its errors.
- **`c64.sprite_xy` and `c64.set_kernal_irq`** (spec 10.1), checked in VICE with the KERNAL in and an `io` call. The skill's interrupt notes are updated (`cld`, the KERNAL).

`BenchmarkTests` and `SkillTests` are rewritten in the same commit as any change that moves them, with the old and new totals.

Done when: every item above has its end-to-end and error tests, and the Galaxy Stars workarounds for gaps 1, 3, 4, 5, 7, 8, 9 and 10 compile in their plain form (checked by porting each into a test program).

## M20 follow-up 2 (before M21)

Spec: 2.1, 3, 3.1, 3.3, 4, 4.1, 8.5, 11, 12.2. Decisions 2026-11-09: "struct literals in initial values" and "open points from the consistency review". Small; the Galaxy Stars port would use struct literals for its parallel tables (`pages`, `title`, `score`) before it reaches them.

- **Struct literals in initial values** (spec 3.3): `Name { field = value, ... }` as the initial value of a global struct, the elements of a global array of structs, and `data` (also at a fixed address, also in an overlay module, 8.5). Fields not listed are 0. Values as for any initial value of the field's type, including `addr()` forms filled in at placement, lists and strings for array fields, and nested literals. Every array layout (tables, `linear`, `indexed`). Errors: an unknown field, a field given twice, a `_` field, a literal of another struct type, a value that does not fit, a struct literal in code or as a local's initial value (suggesting field assignments). Tests: each layout against C# (every byte of the tables), nested structs, 16-bit and pointer fields with `addr()`, array fields from a list and a string, `[T; _]`, fixed-address `data` in an overlay module, each error. The 8.5 example compiles.
- **Constant arithmetic in signed 64 bits** (spec 3.1, 4.1): a result outside the range at any step is an error (today it wraps silently: `4000000000 * 4000000000 * 4 / 1000000000 / 1000000000` gives 8, not 64); a constant shift count 0 to 63 (today 0 to 31). Tests at the edges, and the rounding of `/`, `%` and `>>` on negative constants as stated in 3.1.
- **`const` inside a function** (spec 4), scoped to its block, under the scope rules of spec 4. Tests: use, scope, a name clash, a local `const` as a `for` bound and an array length.
- **The string-literal error gets a fix sentence** (spec 2.1): "Declare it as data, e.g. 'data HI = "HI"', and pass addr(HI), len(HI)", with the suggestion in `grousy --json`.
- **16-bit shifts by 8 to 15 move a byte first** (spec 11 rows `w = v << 8`, `w = v >> 8`): today eight `asl`/`rol` pairs (32 bytes, 80 cycles for `<< 8`). Unsigned and signed, in place (`w <<= 8`) and into another variable; results against C# for every count 8 to 15 at edge values. `BenchmarkTests` and `SkillTests` rewritten if they move, with the totals.
- The new spec 11 rows for compares, `&&`, `||`, a compare stored in a `bool` and `i8 >> 1` describe the code as built; a listing test for each.
- **After the review, before the merge** (questions 86 and 87, decisions 2026-11-09): number literals up to 2^63 - 1 (spec 2.1), with an accumulation that cannot overflow, and "Use a value up to $7FFFFFFFFFFFFFFF (9223372036854775807)" in the error; `ConstantRangeTests` writes `MAX` and `MIN` as literals. Tests: the largest decimal and hex literals, one above each, `-9223372036854775807 - 1`. Line breaks between struct literal fields stay as built (spec 3.3); a test that a newline between list elements is still the missing-`,` error.

Done when: every item has its end-to-end and error tests, and one of the port's parallel-table groups (`pages.p8`'s `how_row` / `how_col` / `how_text`) compiles as an array of struct literals and gives the same tables as the parallel arrays.

## M20 follow-up 3 (before M21)

Spec: 2, 2.2, 4, 5, 9, 10.1, 11, 13. Decisions 2026-11-09: "Galaxy Stars port, remaining gaps". The open gaps from the finished port (`C:\game-dev\galaxy-star\grousy\gaps.md`, gaps 11 to 24).

- **Calls and `volatile` reads in one statement run left to right** (spec 5): operands, arguments, a call in an index. Tests: a function that logs its calls, in `|`, `+`, `-`, a compare, nested arguments, `a[f()] = g()`, `a[i] op= f()`; two `volatile` reads; the port's `(rand_below(K) + 1) << 2 | rand_below(4)` gives Prog8's order. `BenchmarkTests` should not move (no benchmark has two calls in one statement); say so if one does.
- **Constants resolved on demand across modules** (spec 2.2, 4): `len()` / `sizeof()` of a global or `data` in a `const`, in the same module and another; a constant used across an import ring of three modules; the error for a constant that depends on itself (directly and through another module), naming the chain.
- **`var` lines in a plain `asm fn`** (spec 9): in the frame (shared with a function that never runs at the same time; checked in the report), local names (the same name in two functions), a pointer used as `(p),y` placed in zero page; the errors as for `inline asm fn` (initial value, `@`, after an instruction).
- **`[u8; _]` from a string** (spec 4), with an encoding prefix and `\0`; a written length checked against the string.
- **`step` a keyword only after a `for` range** (spec 13): `fn step()`, a local and a field named `step`, `for i in 0..step step 2`. The keyword-name error's example moves to another keyword (`SkillTests`, `errors.md`).
- **A line starting with a binary operator** (spec 2): the error "Move '&&' to the end of the line before"; a test that a line ending with `&&` continues, and that `-1 =>` in a `match` is still an arm.
- **Spec 11 rows:** `p = q + (col << 1)` as an 8-bit add with a carry into the high byte; `s < 0` / `s >= 0` on `i8` and `i16`, and `(d as i8) < 0`, as `bpl` / `bmi`. Listing tests; results against C# at edge values. `BenchmarkTests` and `SkillTests` rewritten if they move, with the totals.
- **Importing the main file** is an error that says the main file cannot be imported and to move the shared code to a module (spec 2.2).
- **`c64.cia_irqs_off()`** (spec 10.1), checked in VICE with `set_kernal_irq` and a raster interrupt.
- The skill: the evaluation-order rule and its one exception (a variable a call changes) in `language.md` near the operators; `var` lines in `asm fn`; line continuation.

Done when: every item has its end-to-end and error tests, and the port's workarounds for gaps 11, 12, 15, 17, 18, 19, 23 (the error only) and 24 compile in their plain form (ported into a test program, as `GalaxyStarsGapTests`).

## M21: Plug-ins against a fixed interface

Spec: 12.3 (planned); 2.2 for the first item.

First, a small item (decision 2026-11-09, "the build's target decides the library"): `import name` that finds both a library module and `name.grousy` in the importing file's folder is an error naming both files, saying to rename the program's own. Tests: a program `io.grousy` next to `lib/c64/io.grousy`, a program `random.grousy` next to `lib/random.grousy`, a main file named `random.grousy` importing `random` (still allowed), the suggestion in `grousy --json`.

`export module` in a binary (exports matched by name to the module's fixed-address routines, with checks on parameters, return, `keeps`, the interface's fixed variables defined as `data`, `setup` at entry 0) and `export f, g @ addr` in a program with `main` (a jump table at a fixed address, `name_api.grousy` written). Tests: two level binaries built against one interface module, exported in different source orders, loaded in turn into one reserved slot and called by a host; a level calling the host's table; each error. Example: a game with levels on disk plus one built separately, checked in VICE

## M22: `const fn` and code generators

Spec: 4.1 (planned). One milestone, since generators are most of the reason to build `const fn` (decision 2026-11-03); it may take the full three sessions.

First, a small item (question 92, decision 2026-11-10): `level_api.header` in a binary that defines `data header` at the same address is the error "'level_api.header' is this binary's data 'header'. Use 'header'" (spec 12.3), in place of the general overlap error. Tests: the error, its suggestion in `grousy --json`, and an unrelated overlap that keeps the general error.

- Part 1: `const fn` with compile-time `int`, `real` (literals, math functions, the four roundings), `bool`, arrays and their return into `[T; _]` tables, reading constants and `data`, the step limit, `const fn` in modules, array-building syntax (decision 2026-11-10). Tests include each error of spec 4.1 and the tables against C# `Math`.
- Part 2: `emit` fragments in asm blocks, `label()`, the listing naming the `emit` line and the call for each generated instruction.
- Implementation (suggested; the coding session decides): a tree-walking interpreter, not code compiled to .NET, since errors, the step limit and `emit` need its state (position, call chain, locals, emitted lines). In `Grousy.Compiler`, in its own folder and namespace (`CompileTime/`), called by the checker to evaluate initializers and run generators; a separate project would need the AST and symbols moved out first. The spec session adds the folder to the layout in `CLAUDE.md` once it exists.

Done when: (part 1) a sine table and a screen-row address table are built by `const fn`s from a module and match C#; (part 2) an unrolled screen copy that skips given rows is generated, runs correctly in the emulator and its listing shows the source of each instruction.

## M22 follow-up (before M23)

Spec: 4, 4.1, 5.1, 10, 11. Decisions 2026-11-11 (M22 questions 94-103). On a branch from `main` after M22 is merged.

- **Real constants** (spec 4.1): `const SCALE = 1.5`, used in a `const fn`, a `for` list and another constant; in runtime code the error a `real` literal gets; `const T = f()` with an array result is "'T' is an array, which a const cannot hold. Use data".
- **`offset(T.field)`** (spec 10): an untyped constant like `sizeof`; nested fields; in a constant, a `const fn`, an `emit` operand and a plain asm operand (`ldy #offset(Enemy.hp)` / `lda (p),y` run in the emulator); errors for a type that is not a struct and a field it does not have.
- **`repeat(value, count)` replaces `[value; count]`** (spec 4.1): in `data`, a `var` initial value and a `const fn` (0 elements there); the runtime error; `[7; 4]` is "Write repeat(7, 4)".
- **`for` direction from the step alone** (spec 5.1, 11): without `step` a loop counts up; the errors for a constant range that counts up from a larger start (`9..=0`) and for an unsigned counter ending at constant 0 without `step`; a signed `n..=0` counting up from a negative `n`. The spec 11 rows with `step -1` keep their code (listing tests). Update the library, examples, tests and the skill that count down without `step`; `BenchmarkTests` should not move. The guide's loop examples are updated by the spec session after the merge.
- **Addresses as labels in generators** (spec 4.1): `addr()` of a global, `data` or function as a `label` argument or in a `const fn`, used in `emit` operands alone, with an `int` offset and as `.lo` / `.hi`; a `.label` of the calling asm block as an argument (`clear_rows(0, 3, .done)`), jumped to from the generated code. Errors: placing either kind with `name:`, a `.label` the block does not have, reading or comparing a label's number. Run in the emulator: a generator copying into a buffer the compiler places, and one that jumps to the caller's label.
- **`grousy --json` gives the call's location** for an error in a `const fn` or in generated code, as a field of its own (spec 4.1).

## M22 follow-up 2: examples (before M23)

Spec: 4.1, 5.1, 11. On a branch from `main` after the M22 follow-up is merged.

- `examples/sine.grousy`: a sine table built by a `const fn` with `real` math (`[... for i in 0..256]`) moves a sprite or raster bar smoothly. It shows that the table costs nothing at run time: only the bytes are in the .prg.
- `examples/speedcode.grousy`: a generator unrolls a per-frame loop (e.g. a colour-RAM cycle or a row copy that skips given rows), with a plain-loop version beside it. `grousy bench` compares the two (bytes and cycles) and the numbers go in a comment at the top. It uses `label()`, an `addr()` label argument and the calling block's `.label`.
- Both compile in the examples test, run in the emulator with memory checked, and are checked in VICE (screenshot).

Two small changes from questions 104 and 106 (decisions 2026-11-11), in their own commits:

- **`n..=0` without a negative step is allowed** (spec 5.1): an unsigned `n..=0` and `a..=0 step n` compile and run (once when the start is 0), with no warning. `9..=0`, `255..=0 step n` and an unsigned `n..0` keep the error; with a variable step its fix is "Use a constant negative step to count down". Tests in `LoopDirectionTests`, in the emulator for `n` = 0 and 5.
- **`for i in n..0 step -1` (n: `u8`) matches spec 11:** `ldx n` / `beq done`, without the dead `cpx #$00` / `bcc` (`CodeGen.CounterBranch`). A listing test checks the full shape (review suggestion 3 of the M22 follow-up). Rewrite the benchmark baseline if it moves.

Done when: both examples run in VICE and their listings show each generated instruction's `emit` line; the two loop changes are built. The spec session then writes the guide's section on `const fn` and generators from these two examples.

## Cleanup: split the large classes (before M23)

No language change. On a branch from `main` while no other branch is open, since moving code makes merges with open branches hard. Before M23, which adds a lot of code.

The largest classes are hard for a human reviewer to follow in one file. Split each into partial class files named `Class.Area.cs`, as `Checker.Asm.cs` already is, along the section markers already in the code. The coding session chooses the exact cuts; the aim is no file over about 1,000 lines. A starting point (lines as of 2026-11-11):

- `Backend/CodeGen.cs` (3,462): statements and assignment; 8-bit and 16-bit expressions; conditions; pointers, calls and assembly; `for` loops. The class's fields, emission helpers, functions and tree queries stay in `CodeGen.cs`.
- `Semantics/Checker.cs` (2,771): declarations; function bodies; expressions; type rules and the call graph.
- `Backend/Optimizer.cs` (1,233): dead stores; register contents and bit test.
- `Syntax/Parser.cs` (1,181): declarations; statements and assembly; expressions.

Rules: move code only. No renames, no changes to logic, comments or formatting, so `git diff --color-moved` shows only moved lines. Use one commit per class. The test count, `BenchmarkTests` and `SkillTests` don't change, and every example compiles to the same bytes.

Done when: no source file in `src/` is over about 1,000 lines (a file may stay a little over if a section would otherwise be cut in half), all tests pass unchanged, and a review confirms the diff is moves only.

## M23: Several errors per compile

Spec: 13 ("Several errors per compile"). Decision 2026-11-12. No language change. Today the compiler stops at its first error.

- **Parser:** after a syntax error, go on at the next statement at the same brace depth, or at the next top-level declaration. The coding session decides how lines inside `( )` and `[ ]` are skipped.
- **Checker:** at most one error per statement or declaration, then go on. A name whose declaration failed (unknown type, bad initializer, bad signature) is declared with an error type that accepts every use, so it causes no follow-on errors.
- Allocation, code generation and layout run only when the checks found no error; their errors stay one at a time.
- No limit on the number of errors by default; `--max-errors n` stops after `n`, with "more errors were not reported". Text output ends with the count ("3 errors"); `grousy --json` keeps its format, with several entries in `diagnostics`. `grousy run` and `grousy bench` report the same list.
- **Errors without a fix sentence:** a test runs every error test's message through `Diagnostic.Split` and lists those with no suggestion (e.g. "300 does not fit in u8 (0 to 255)"). Each gets a fix sentence, or is listed in the test as having none that helps, with the reason.
- The skill says that `grousy --json` lists several errors, so an agent can fix them in one pass.

Tests: a program with errors in several statements, functions and modules reports each once; a misspelled type, a misspelled function name in its declaration and a bad initializer each give one error, with no follow-on errors at their uses; a syntax error followed by a type error reports both; 25 errors report all 25, and with `--max-errors 5` report 5 and the note; an allocation error is still reported alone. Every existing error test still gets its error first.

Done when: the tests above pass, every error test's first error is unchanged, and the errors without a fix sentence are fixed or listed.

## M23 follow-up (before warnings)

Spec: 13. Decision 2026-11-12 (M23 questions 107-111). On a branch from `main`.

- **Errors sorted by place** (question 108): the main file first, then each module in the order it is first imported; within a file by line and column; errors at the same place keep the order found. `--max-errors n` keeps the first `n` after sorting, with the note. Text, `grousy --json`, `grousy run` and `grousy bench` give the same order. Tests whose first error changes are updated to the new first error; the error each test is about must still be reported.
- **An undeclared name is reported at every use** (question 107): `update()` called three times with only `fn updte()` declared gives three errors, each with "Check the spelling, or declare it"; the same for an undeclared variable, type or module member. A name whose declaration failed (`var e: Enmy`) still gives one error, at its declaration.

- **A function may be called from main and from a handler** (decision 2026-11-12, spec 8.1): the error goes. Its frame (temporaries included) shares memory with no frame of either root. The `InterruptTests` error cases become tests that the program compiles and that the shared function's frame overlaps no frame of main or the handler; a run in the emulator shows main's call getting the handler's values when the interrupt lands inside it. The skill's two-roots error examples (`errors.md`) and rules (`SKILL.md`, `language.md`) are updated; the private-variable error stays.

Tests: in `SeveralErrorsTests`, the order for errors found out of source order (a global's type after a function's parameter, lexer and parser errors of one file, two modules), `--max-errors 2` on that program, and the three calls above (three errors, at their lines).

Done when: the tests pass and the skill's error examples match the new order.

## Warnings (after the M23 follow-up, before `implements`)

Spec: 13 ("Warnings"), 5.1, 8.1. Decision 2026-11-12 ("warnings for code that does nothing"). No language change; front end and tools.

- **The four warnings** of spec 13: an unused local (a `for` variable too, with "Write '_' as the loop variable"), an unused `private` declaration of a module or top-level declaration of the main file, an unused import (not one that sets module parameters), an unreachable statement (one per block). Uses are counted in Grousy code and assembly operands, in any function, reachable or not. Names starting with `_`, `main`, exports, fixed-address globals of the main file, parameters, fields, module parameters, `pub` declarations and library modules are never warned.
- Each message says what is unused or unreached, then a fix sentence starting with a verb from `Diagnostic.FixVerbs`.
- Reported only when the checks found no error; sorted by place with later errors. Text `warning:` and the summary "1 error, 2 warnings"; `grousy --json` with `"severity": "warning"`, `ok` true with only warnings. `--max-errors` counts errors only.
- `--no-warnings`, `--warnings-as-errors` (each warning reported and counted as an error, the build stops), both together an error. `grousy run` reports warnings; `grousy bench` does not.
- **The report lists functions with memory reachable from two roots** (spec 8.1), with their roots.
- **Clean the repository:** examples, `src/lib` (with warnings turned on for it in a test, though users never see them) and the skill's examples compile with no warnings; a warning that shows deliberate code gets a `_` name or a change, not a switch.
- The skill says what each warning means and that `_` keeps a name; the guide (spec session) mentions them.

Tests (`WarningTests`): each warning and each case that is not warned (above, plus `0..COUNT` with `COUNT` 0, `if DEBUG { return }` followed by code, a `break` of an inner loop under `while true`, an `asm` block before the next statement); a name used only in assembly; a variable only written; a function used only by an unused function (one warning, then one for the callee after removing it); no warnings with a check error, warnings with an allocation error; the order with errors; `--json` severity and `ok`; both switches and the error for both; `grousy run` and `grousy bench` output; the report's two-roots list.

Done when: the tests pass, and the examples, library and skill compile with no warnings.

## `for _` follow-up (after warnings, before `implements`)

Spec: 5.1 (`_` as the loop variable), 11. Decision 2026-11-12 (question 118). No language change; code generator only.

- A `for _` loop is never slower than the same loop with a named counter the body does not read. Today the repeat path (`ldx #10` … `dex` / `bne`) does not hold a variable in the free index register across the loop, as the named-counter path does: `for _ in 9..=0 step -1 { n += 1 }` takes 107 cycles, `for i in ...` 83 (`ldy n` … `iny` … `sty n`). The repeat path holds a variable under the same conditions as the named path, or uses the named path's code where that is faster.
- The spec 11 row `for _ in 0..10` (`ldx #10` … `dex` / `bne loop`) stays the shape when nothing is held.

Tests: for each `for _` form (constant count, variable count, counting up and down, a count of 0 and 256 where the range allows), the loop and its named twin give the same memory, and the `_` loop takes no more cycles; a listing test for the example above; the skill's `flow.grousy` back to at most its 802 cycles from before its counters became `_`. Benchmark and skill outputs rewritten in the same commit if they move.

Done when: the tests pass.

## Overlay interfaces: `implements` (after the `for _` follow-up, before M24)

Spec: 8.5 ("Interfaces: `implements`"). Decision 2026-11-12. Small; reuses the checks of `export` naming a module (M21).

- `import m @ area implements i` (and `implements a, b`): a jump table at each routine's address, the module's code around it; the checks of 12.3; the call graph counts a call to an interface routine as a call to each implementation.
- The errors listed in 8.5, each with a test.
- An example: two levels as overlays implementing one interface, loaded in turn and called through it (`grousy run`, and VICE).
- The skill and guide mention `implements` next to overlays.
- Questions 119-122 (decision 2026-11-12): one change to build on the branch before the review: inside an implementing module, the interface's `volatile` variable that matches the module's `data` is an error ("'level_api.header' is this module's data 'header'. Use 'header'"), as in a binary (12.3), with a test.

Tests: calls through the interface reach the loaded overlay (load each in turn in the emulator); frames of the implementations are shared with other code; each check and error; a plain call next to an interface call.

Done when: the tests and the example pass.

## Encodings declared by the program (before M24)

Spec: 2.1 ("Encodings declared by the program"). Decision 2026-11-12. Small; front end only.

- `encoding name { ... }` with single characters and ranges, `encoding name: base { ... }`, `private encoding` and `module.name` prefixes, `default encoding name` in the main file (program files only, not library modules).
- Errors: a character listed twice, a range past `$FF`, an unknown base, a second `default encoding` line, `default encoding` outside the main file, a character the encoding lacks (suggesting `\$NN`), `\n` not mapped.
- An example: a C64 program with its own character set and an encoding for it.
- From the `implements` review (question 123, decision 2026-11-12): an interface module placed in an overlay or bank area is an error at the name after `implements` (spec 8.5), with a test.

Tests: bytes of strings and chars in a declared encoding (ranges, a base with changes, a non-ASCII character), a qualified prefix, the default in the main file and a program module but not in a library module, each error.

Done when: the tests and the example pass.

## M24: Floats as a library

Spec: 10.1 (`float`), 3.3 (an array field's value from a `const fn`). Decisions 2026-11-08 and 2026-11-13.

- The `float` module: the 4-byte format with the exponent in its own byte, rounding to nearest, `overflow`, and every function in the 10.1 table, `float.of` included.
- Language: a struct literal's array field takes an array returned by a `const fn` (3.3), with an error test for a wrong length.
- A C# model of the format (pack, unpack, each operation, rounding), used by the tests as the reference.

Tests: each operation matches the C# model bit for bit over edge values: 0, ±1, the smallest and largest values, ties in rounding, overflow (the result and the flag), division by zero, results that become 0; conversions at 0, -1, 32767, -32768, 65535 and out of range; `round_` on halves; `floor` and `trunc` on negative values with and without a fraction and on values of 2^23 or more; `dec` with 0 and several decimals; `float.of` against the model.

Done when: the tests pass, the bytes and cycles of each routine are in the spec 10.1 table, and an example prints computed values on the C64 (`grousy run` and VICE).

## M24 follow-up (small, before M25)

Spec: 4.1 (`assert` inside a `const fn`, a module function hiding a built-in), 10.1. Decision 2026-11-13 (questions 126-130).

- `assert` as a statement inside a `const fn`, reported at its line with "(called from ...)"; in runtime code the error "An assert is checked at compile time. Write it at the top level or in a const fn".
- `float.of` uses it for a value too large, in place of the index out of range; the skill's note about the old error is removed.

Tests: an assert that holds, one that fails (message, line, called-from, `calledFrom` in `grousy --json`), a condition on a parameter, one inside a const fn called by another, the runtime-code error, `float.of` of a value too large.

Done when: the tests pass and `float.of`'s error names the value.

## New platforms

In this order (decision 2026-11-07; renumbered 2026-11-08). The Commander X16 and the Commodore 128 come after the first release and the language server (decision 2026-11-13). Each starts with a spec session for the platform's memory map, output format, encoding and library; the scope below is a first outline.

### M25: Atari 8-bit

- `--target` (spec 12.2, decision 2026-11-12): required on `grousy`, `grousy run` and `grousy bench` once the Atari exists; scripts, tests' command lines, the skill and the guide name `--target c64`
- One `atari` target for every model with 48 KB or more, any OS version (spec 12.2, decision 2026-11-13); the library uses only the documented OS entry points and never writes PORTB
- Platform description (spec 12.2, settled 2026-11-13): code at `$2000`, variables up to `$BC1F`, zero page `$80–$FF`, the volatile areas, `atascii` and `atari_screen`; startup as on the C64, an endless loop after `main`
- `.xex` output: one load segment per used area, then the run address
- `grousy run`: stand-ins for CIO screen output
- `lib/atari`: OS routines as routines at a fixed address; register structs for ANTIC, GTIA, POKEY, PIA; display-list helpers; `set_dli`, `set_vbi`, `set_vbi_immediate`, `exit`; the Atari's `io` and screen text modules where they make sense
- Altirra checks in portable mode, with a command line that runs without a window and saves a screenshot (written into `CLAUDE.md` through a status question)
- Library modules that are not C64-only (`math`, `mem`, `text`, `wide`, `bcd`, `random`, `cpu`, the M24 floats) work unchanged

Done when: an example with a display list and a DLI color change runs in an Atari emulator (Altirra), on an 800 with 48 KB and on an 800XL, both with AltirraOS (decision 2026-11-13; the real OS-B and XL OS once their ROM images are installed), and the benchmarks compile for the Atari.

### M25 follow-up: Atari `io` and hex letters (before M26)

Spec: 10.1, 12.2. Decision 2026-11-13 (questions 131, 132).

- `lib/atari/io`: files through CIO on an IOCB the module picks (1-7). `open(name, n, mode)` (4 read, 8 write), `close`, `read(dst, n)` and `write(src, n)` (get and put bytes), `status`, and whole-file `load` and `save`. Names are ATASCII with their device (`"D1:SCORES.DAT"`). Errors as in the C64's `io`: the functions return true on failure, and `status` gives CIO's code.
- A loader for overlay files, which are built as `.xex` without a run address.
- `grousy run`: a stand-in for CIO's file calls that reads the build's own overlay files, as the C64's LOAD stand-in does (spec 13).
- `text.hex8`/`hex16` write `A`-`F` in ATASCII on the Atari (`$41`-`$46`), through a platform folder's own version of a module (spec 2.2). No language change, and no copy of the whole `text` module (e.g. the digit table in a small module that `lib/atari/` replaces).
- At the Altirra check, load the `.lbl` label file in Altirra's debugger, and fix the format if Altirra rejects it.

Done when: emulator tests cover `io` and the hex letters on both targets, and an example that saves a file and loads it back runs in Altirra on an 800 with 48 KB (AltirraOS), through the `H:` device or a disk image.

### M26: Apple II

Spec: 2.1 (`apple2`), 10.1 (`text_digits`), 12.2, 13. Decision 2026-11-13 (Apple II platform).

- First, label formats as writers named by the platform description (decision 2026-11-13, question 138), not chosen by output format; then the Apple II's, in AppleWin's symbol format
- `--target apple2`: ProDOS 8 system file (`.system`, loaded at `$2000`), one block whose areas the startup code copies into place when the `memory` block puts them elsewhere; code from `$2000`, variables up to `$BEFF`, zero page `$00–$1F` and `$50–$FF`, volatile `$C000–$CFFF`
- Startup: 40-column text page 1 with the ROM's hooks, reset vector to a close-and-quit routine, endless loop after `main`; `apple2.exit()` quits through the MLI
- The `apple2` encoding (high-bit ASCII, `\n` = `$8D`); `lib/apple2/text_digits` with `apple2` digits, sign, point and hex letters
- `grousy run`: stand-ins for COUT, HOME and QUIT, a 40×24 screen at `$0400` in the Apple II's row order
- `lib/apple2`: ROM and MLI entry points; screen text (`put`, `print`, `cursor`, inverse); hi-res (row table, clear, plot, page select); keyboard, speaker, soft switches; `exit`
- `tests/tools/apple2-disk.ps1` puts the `.system` file on a ProDOS 2.4.3 boot image with CiderPress II's `cp2` (`C:\Program Files\CiderPress\cp2.exe`); a window-capture script for AppleWin, like `altirra-shot.ps1`. AppleWin and the ProDOS 2.4.3 image are installed (`CLAUDE.md` gives the paths and command lines); the test disk holds `PRODOS` and the program as its first system file, so it boots straight into the program
- Check in AppleWin whether `$00–$1F` is free, and the size limit of the system file loader (ProDOS 2.4.3's Bitsy Bye)
- Library modules that are not platform-specific (`math`, `mem`, `text`, `wide`, `bcd`, `random`, `cpu`, the floats) work unchanged

Done when: an example draws text and hi-res graphics in AppleWin, on an enhanced IIe and on a II+ with 64 KB, with its code placed above the hi-res pages through the `memory` block, and the benchmarks compile for `apple2`.

### M26 follow-up: Apple II `io` (before M27)

Spec: 4 (`@ align(n)`), 8.5, 10.1 (`io` on the Apple II), 12.2. Decision 2026-11-13 (the Apple II's `io`).

- First, **`@ align(n)`** (spec 4): a global `var` or `data` at a multiple of `n` (a power of two, 2 to 32768), in RAM, a `program` area or an overlay's file; padding in the report, which other variables may fill. Errors: `n` not a power of two in range, on a local, with `zp` or a region, an aligned declaration that does not fit. Tests: alignments 2, 64, 256 and 2048 of `var`, long buffers and `data`, also in an overlay (its file's bytes), the report's padding, each error.
- `lib/apple2/io` through the ProDOS MLI (spec 10.1): `open` (`READ`, `WRITE` creating a BIN file or emptying an existing one), `close`, `read`, `write`, `status` (the MLI's code), whole-file `load` and `save` (aux type `src`), and `load_bin`, the overlay loader (GET_FILE_INFO, BIN with a non-zero aux type). One file at a time, with a 1 KB buffer `@ align(256)`; names copied with bit 7 cleared and a length byte, cut at 64. The system bit map is left alone.
- The startup code sets the prefix from `$0280` when ProDOS started the program with an empty one. Check in AppleWin whether the prefix is set at boot and from Bitsy Bye, and that lowercase names work; raise a question if the MLI rejects them.
- `grousy run`: a stand-in for the MLI's file calls (OPEN, READ, GET_FILE_INFO, CLOSE) that reads the build's own overlay files by name in capitals (`LEVEL1.BIN`); a write stops the run, as on the Atari.
- Overlay and binary files: headerless `.bin` (question 141), BIN type `$06` with the load address as aux type on the disk. `apple2-disk.ps1` adds them with their type and aux type; the coding session decides how the script gets the address from the build.
- Check the startup's 80-column switch-off in AppleWin with the firmware on (`PR#3`, then start the program; question 142).

Done when: emulator tests cover `io` against an MLI and disk modelled in C# (as `AtariIoTests`) and the `@ align` cases above, and an example that saves a file, loads it back and loads an overlay with `load_bin` runs in AppleWin on an enhanced IIe and a II+ with a language card.

### M27: NES

- First (decision 2026-11-13, question 150): the Apple II startup's prefix code only when the program imports `io`, its bytes counted under `io` in the report. Tests: an Apple II program without `io` has no GET_PREFIX call in its listing; one with `io` has it, and the report shows it under `io`.
- Bank switching (spec 8.4, 8.5, 14.1; direction settled 2026-11-12, syntax 2026-11-14): the `cartridge` line, `bank` areas, `import m @ area[n]`, plain calls, `implements`, one library module per board; boards `nrom` and `uxrom` (spec 12.2, decision 2026-11-14)
- `--target nes` (spec 12.2, decisions 2026-11-14): boards `nrom` and `uxrom`, `chr` areas, `@ area + offset`, vectors as `data`, placed `data` always kept, the memory map and startup, iNES 1.0 output; 2 KB of RAM, so frame sharing and zero page matter most
- `lib/nes` and `uxrom` (`lib/nes/uxrom.grousy`) as in spec 12.2: register structs, sprite buffer and DMA, the `nes.vblank()` part and `wait_frame()`, PPU memory writes, controllers; no default encoding, so examples declare one (`encoding`, `default encoding`, spec 2.1)
- `grousy run`: PPU memory and OAM modelled (not pixels), vblank and NMI each frame, scripted controllers, UxROM banks
- Questions 157-169 (decision 2026-11-14): three changes from the build, before merging. An error for two modules in one bank implementing the same interface (spec 8.5); an error for an interrupt vector into a bank area (12.2); a `program` line on the NES a plain error, not "not supported yet" (12.2). Each error gets a test.

Done when: an example scrolls a background and moves sprites in a NES emulator (Mesen), with code in more than one bank.

## Before the first release: fixes and cleanup

Decisions 2026-11-15: the code-quality review (`docs/reviews/code-quality.md`, with one file per area) was done so the release ships without its known bugs and with a well-built codebase. Its 93 findings and five spec questions are split into six milestones (R1-R6), each with its own branch, review and merge, so a session reads only the review files of its area. Order: the tests that find bugs first; then the bugs, each with a test that fails before its fix; then the construction cleanup, which those tests guard. The cleanup changes no behavior: no benchmark moves and no `grousy run` output changes, except where a cleanup milestone below says so.

Each of R1-R6 keeps a table in `docs/status.md`, one row per review finding it handles: the area and number (`backend 3`), the commit, the test that guards it, or "not fixed" with the reason. R7 reviews from the R1-R5 tables, and R6's review from its own. Each milestone also gets the usual review before its merge.

### R1: Tests that find bugs where features meet

Review theme 7 (`code-quality-tests.md`), the parts that find bugs.

- The emulator in end-to-end tests starts with random registers and memory (a fixed seed, so a failure repeats).
- A log of bus accesses checks that volatile variables, 16-bit ones included, are read and written exactly once (spec 4), replacing the count of listing lines.
- Optimized runs compared against unoptimized ones for the same program.
- Operands varied by kind and place (constant, variable, zero page, field, indexed element, pointer target, call result), not only by value, for the operators and statements.
- One shared listing reader in the tests instead of about 30 copies.

The new tests that fail are marked (skipped with the finding's number) and listed in `docs/status.md`; R2 and R3 fix them. Done when: the random start and the bus log are on for the whole suite, and every failure they show is marked and listed.

### R2: Fixes in the backend and the checker

`code-quality-backend.md`, `code-quality-semantics.md`, and the failures R1 found in these areas.

- Ranked bugs 1-6, 9, 12 and 13, and the other correctness findings of the two files.
- `@ region` from a module (spec 8.4) and the loop counter typed by the values it takes (5.1), decision 2026-11-15.

Done when: each fixed bug has a test that failed before its fix, R1's marked tests in these areas pass, and the benchmark baseline is rewritten in the commit of any fix that moves it.

### R3: Fixes in the lexer, the driver, the tools and the CLI

`code-quality-syntax.md`, `code-quality-tools.md`, and the failures R1 found in these areas.

- Ranked bugs 7, 8, 10, 11, 14 and 15, and the other correctness findings of the two files.
- ASCII-only names (spec 2), and in `grousy run` the NES vblank flag, NMI and `$2006` latch and `brk` with a program's IRQ handler (12.2), decision 2026-11-15.
- With the review's must-fix, questions 170-173 (decision 2026-11-15): a volatile 16-bit `+=` / `-=` writes both bytes (spec 4, the marked test `Open_question_170`); `grousy run` starts from the harnesses' seeded memory and registers (13); a `u8` variable start with an end of 256 (5.1); the nesting limit as built, now in spec 13.

Done when: as R2, and no marked test is left.

### R4: One description per fact, and the CPU variant

Review themes 1 and 2.

- One table of instruction effects (memory, registers, flags, control flow) for the optimizer, the checker's assembly analysis and the assembler; the CPU variant (spec 12.1) as a build setting passed to the backend, the checker and the emulator, with the variant's instructions in the table instead of hard-coded lists of branches, stores and transfers. The table is where M29's 65C02 rows go.
- One syntax-tree visitor used by every walk, so a new node is never skipped silently.
- One registry of `grousy run` stand-ins per machine.
- One CLI option table that the parsers and the help text are made from.
- Backend 10 (the generator predicts its own output) by debug-build checks of each prediction against the emitted code, not by reserving registers (decision 2026-11-16); a check that fails in the suite is a bug, fixed with a test as in R2.

Done when: no list of instruction effects, tree walk over every node kind, stand-in or CLI option exists twice, and the benchmarks and `SkillTests` are unchanged.

### R5: Structure, and readiness for the language server

Review themes 4 and 6.

- Long methods split by job: `GrousyCompiler.Build` (about 450 lines, six jobs), `ParseProgram`, the checker's `Run`; CodeGen's per-function state in one object instead of fields over four files; parser and checker modes set and reset by hand replaced with scoped helpers.
- For M28: end positions on tokens and nodes, comments kept by the lexer, a check-only entry that returns diagnostics without building, and deep nesting reported as an error instead of a stack overflow.

Done when: methods follow the method-length convention (`CLAUDE.md`: about 100 lines, over 300 only for a single `switch` or lookup, never over 500), with each one longer than 100 lines listed in `docs/status.md` and in the session's report to the developer, the check-only entry has tests, and the benchmarks and `SkillTests` are unchanged.

### R7: Follow-up review of the fixes

Decision 2026-11-15, moved before R6 on 2026-11-16. After R5 is merged and before R6 starts, one review session, on Claude Fable (the developer picks the model), checks that the code-quality review's findings handled by R1-R5 were fixed. Its scope is smaller than the first review's, for cost: it checks the earlier findings, it does not look for new ones. Started with `/review R7`, on `main`.

- **Input:** the five area files and the summary (`docs/reviews/code-quality*.md`), the R1-R5 finding tables in `docs/status.md`, and the R1-R5 review files. The code read is each fix's diff and the code its finding names, not the whole codebase.
- **Each of the 93 findings gets a verdict:** fixed, partly fixed, not fixed, left by a decision (with the decision's date), or left for R6. Not fixed includes a finding the table marks fixed when the fix does not cover the case the finding describes. A finding, or the part of one, that R6 owns (themes 3 and 5, the rest of theme 7, and what the R1-R5 tables leave for R6) is marked "left for R6" without being read; R6's own review checks it.
- **Order, most valuable first**, so that a session cut short has done the most important part:
  1. The ranked bugs (1-15): each demonstration program from the area file is compiled and run again on `main` and must now behave as the finding says it should.
  2. The other correctness findings the tables mark fixed, demonstration programs run again where the area file has one.
  3. The rows marked "partly": what is left is named in the table and given to R6, a later milestone or a decision.
  4. The construction themes of R4 and R5, checked by searching for what should be gone (a second list of instruction effects, a tree walk with its own node switch, methods over 300 lines not listed in `docs/status.md`), not by reading every file.
- **Committed after each step**, with the verdicts so far in the output file, so a session that stops early loses nothing and the next session (on any model) continues from the file.
- **Out of scope:** code no fix touched, new kinds of finding, style, R6's findings, and what the R1-R5 reviews already checked (the suite passing, the spec changes against the spec). A bug found inside a fix's own diff is reported.
- **Output:** `docs/reviews/code-quality-followup.md`: a table of the 93 verdicts, then must-fix items (findings not fixed or broken again with no decision to leave them), most serious first.

Done when: every finding has a verdict, and each must-fix item is fixed (by a coding session on a branch `r7-fixes`, reviewed as usual, before or after R6) or the developer accepts it for after the release, recorded in `docs/decisions.md`.

### R7 fixes: what no milestone owned

Decision 2026-11-16, from R7's review (`docs/reviews/code-quality-followup.md`, "Must fix"). R7 found no fix broken; its must-fix items are findings, or parts of them, that no milestone or decision owned. A coding session on the branch `r7-fixes`, after R7 and before R6, reviewed and merged as usual.

- Tests 10, the rest: a precedence theory (spec 3.6) and the runtime conversion table (3.5), each case compared against C#, before R6 changes more of the compiler. A failure is a bug, fixed with its test as in R2.
- Tools 18, the two parts a user sees: an unknown NES mapper is an error in `grousy run`, not a run as NROM; `Cli` no longer reports any `InvalidOperationException` as a binary without `main`. Each with a test that fails before its fix.
- Two one-line leftovers: the unused `platform` parameter of `Allocator.Allocate` (backend 7); a default that throws in `Inner` in `Checker.Warnings.cs` (semantics 14), so a new node is not skipped silently.

Done when: each item has its test, the benchmarks and `SkillTests` are unchanged, and the status table lists each item as in R1-R6.

### R6: Platforms as data, messages as data

After R7 and its fixes (decision 2026-11-16). Also tests 13 (`Run.Program` does all its work in its constructor), with the run model of tools 1. Its review also checks the code-quality findings it handles, as R7 does for R1-R5: a verdict per finding, the demonstration programs run again.

Review themes 3 and 5, and the rest of theme 7 except tests 9 and 11, which moved to R8 (decision 2026-11-21).

- Each platform fact in one place, in the platform description: no tests on platform names ("has boards" for the NES, "cartridge" for NES output), and an unknown platform an error instead of the C64's stand-ins. C64 cartridges, the X16 and the C128 then add a description, not branches.
- No control flow decided by matching error text, no exception changed after it is thrown, no meaning read from strings in the assembler.
- Tests check error positions and whole messages, not fragments, and every message has a test or a reason it cannot be reached (tests 4); the feature suite runs on every platform.

R6's status table keeps rows for tests 9 and 11, marked "moved to R8"; its review gives them that verdict without reading them.

Done when: adding a platform needs no change outside its description and its library, the feature suite passes on all four platforms, and the benchmarks and `SkillTests` are unchanged.

### R8: Listing tests, the suite on every platform, review R6's suggestions, test folders

Decision 2026-11-21, changed the same day (tests 4 stays in R6; review R6's suggestions added). After R6 is merged, before the release; its own branch (`r8-tests`), review and merge. The test findings R6 leaves, the rest of tests 6, `grousy run`'s idle input and review R6's suggestions. Apart from fixes for bugs the tests find and the messages, help text and test code of step 4, no compiler code changes, so no benchmark moves. Its review checks the findings in R7's way (a verdict per finding).

In this order:

1. `grousy run`'s idle input (question 175, spec 13): each machine's `Start` sets its input registers and the OS variables that hold input to "nothing pressed". Each value has a test that fails before it; the `SkillTests` outputs that move are rewritten in the same commit.
2. Tests 9, listing checks: each `Assert.Contains` / `DoesNotContain` on a listing scoped to the function it is about (`Listing.Code`), and each `DoesNotContain` paired with a positive check of the expected shape.
3. The suite on every platform (the rest of tests 6): run the whole suite with `GROUSY_TARGET` set to the Atari, the Apple II and the NES, and look at each test that fails. A test that fails because a C64 fact is written into it (an address such as `@ $C000`, `$D0xx` as the volatile example, `0xC0xx` in C#, no cartridge line) is marked as a C64 test with a trait, as `Shape` marks listing tests; a failure that is a compiler or library bug is fixed with its test, as in R2. A script may group the failures by their error first. Rewriting the marked tests to take their addresses from `TestTarget` is not part of R8.
4. Review R6's suggestions (`docs/reviews/r6.md`), each with a test that fails before it where it changes behavior:
   - 1: every command-line error has a `suggestion` in `--json`: its fix is a sentence of its own that starts with a fix verb ("Unknown target 'zx'. Use --target c64, ..."), the `--dump` byte-count error gets a fix, and command-line errors name no file. `CliTests` requires the suggestion.
   - 2: the module parameter's fallback message is made from the error's reason, with one fix, and has a test.
   - 3: no platform named in shared code: the cartridge messages in `MemoryLayout` use `Title` and name no other platform; the help's run-model paragraph comes from each `Machine`, listed from `Platform.All`; `ProDosSystem` finds the `io` module through a platform library property, not its name.
   - 4, its small part: `Run` counts the NES's NMIs in `Interrupts`, as `Runner` does. One step loop for `Run` and `Runner` is after the release.
   - 5: `TargetTests` uses `Command.Grousy`.
   - 6: `Diagnostic`'s doc comment moves from `Severity` to the record.
   - 7: the bool-to-number fix offers `as u8` first, with the names from the expression ("Convert with 'b as u8' (0 or 1), or use 'if' to choose another number"); for the literal `true` or `false`, "Write 1 for true, 0 for false" (question 178). The skill's example of this message moves; its `SkillTests` outputs are rewritten and its prose fixed in the same commit.
5. Tests 11, folders: test files moved into folders by spec section, with the section in each class comment; files moved, not changed, in a commit of their own, last, so the moves stay visible as renames.

Messages stay one text through R8 (question 177, decision 2026-11-21); their split into problem, fix and code is M28's.

Done when: `grousy run` starts with idle input on all four platforms, no listing check reads the whole listing, the suite without the tests marked as C64 tests passes with `GROUSY_TARGET` on all four platforms, the tests are filed by spec section, review R6's suggestions 1-3 and 5-7 and the NMI count of 4 are done, the benchmarks are unchanged, and `SkillTests` changes only by the idle input and the bool-to-number message.

### V1: Validation programs

Decision 2026-11-21. After R6 and R8, before the release; its own branches (one per batch of programs), reviews and merges. A check of the compiler, its library and the test suite's emulator on real programs: the ones listed below (32 with those planned; a list, not a count, decision 2026-12-02), each with a known right result, run in the test suite's emulator and on the platform's emulator. Includes the real-emulator checks of question 174 (`GROUSY_REAL`).

- **Galaxy Stars first** (`C:\game-dev\galaxy-star\tern\`, ported 2026-11-09, gap log `gaps.md`), as its own batch: (1) rebuilt with the current compiler and played against the Prog8 build with `tools/compare.py --scenario game` (7 runs, 13,211 frames), every frame the same, bytes and cycles recorded against the port's numbers; (2) each routine still in assembly (gaps 16, 20, 21, 25: tile and explosion drawing, `explode.hits`, hostile movement and sprite drawing, `rnd`, the logo recolor, `demo.dist`) written in plain Grousy again and measured with `grousy bench`, with M22's code generators where it unrolls; it becomes Grousy where it is close enough (within 5% of the assembly's cycles on the average frame and on the worst one; decision 2026-11-21, question 181), and stays assembly with its numbers recorded where not (the BCD adds stay: no decimal mode); (3) new gaps go in its `gaps.md`. Step 1 was run by the spec session on 2026-11-21 at `cf0a585`: every frame the same, 18,993 bytes (was 19,003) and 4,782 cycles per play frame (was 4,788; Prog8 5,586); the port's `build.cmd` needs `--target c64` (decision 2026-11-12). Its compare runs are its known result; it is checked in VICE too. Steps 2 and 3 were done on `v1-galaxy-stars` (2026-11-21): no routine was within reach yet (the closest `title.sweep_all`, 4% slower), gaps 27-29 found; they go to "V1 fixes" below. Measured again with V1 fixes (2026-11-21, the port's `gaps.md`, section "V1 fixes"): `title.sweep_all` (0.2% slower), `explode.restore_area` (as fast) and `hostiles.move` (3.4% / 2.0%) are within 5% and become plain Grousy at the start of batch 2; the rest stay assembly, mostly for gap 16. New gaps 30-33 go to "V1 fixes 2" below. At the end of the batch the Grousy source and the files its build reads are copied into `validation/c64/galaxy-stars/`; the Prog8 original, `compare.py` and the art tools stay in the game's repository. The suite's known result is the screen and memory after a set number of frames in the test suite's emulator; `GROUSY_REAL=1` takes a VICE screenshot (question 179; "the test suite's emulator", not `grousy run`, decision 2026-11-22, question 185).
- **Then smashy smashy**, the developer's first game in Prog8, as its own batch, after "V1 fixes", then "V1 fixes 2" with its gaps.
- **Then smashy smashy on the Atari, the Apple II and the NES** (decisions 2026-11-22), one batch each, in that order; the NES batch comes after the MMC1 milestone, its follow-up, the Apple II controls and the NES messages below, since the shared logic's variables (about 7 KB, mostly the map AI's two sets of route tables) do not fit in the NES's 2 KB (question 188). One game logic, shared, and a front end per machine that shows what that machine does well, with no change to the rules of the game. The first batch starts from `v1-smashy-nes`, where the C64 port is already split with platform folders (spec 2.2): the logic in shared modules; the front end in `c64/`; the random seed read from hardware behind a front-end call; the C64 known result kept. Each machine gives the map rebuild its own time budget (question 189): raster lines on the C64, `VCOUNT` on the Atari, a counted number of rebuild steps per tick on the Apple II and the NES (no line counter). Then:
  - **Atari:** 7 moving objects with 4 players: player-missile graphics reused down the screen with display list interrupts, or software sprites in a character mode, whichever the batch measures as better; the shake through `VSCROL`; POKEY for sound. Frame time (decision 2026-11-23, questions 190-191): the front end counts owed ticks (a long frame borrows from the next), runs at PAL's 50 ticks a second on NTSC, and uses its own immediate VBI; `render()` stays plain Grousy unless overruns remain visible after that. Then, optional and measured: chained DLIs, values loaded before `WSYNC`, the player in a fixed slot, compiled sprites from a code generator, padded sprite frames; then, before the Apple II batch, Atari pages in the skill as full as the C64's: display lists, DMA per mode, DLIs, player-missile graphics, scrolling, POKEY, the VBIs, PAL and NTSC, each measured (decision 2026-11-23). The Apple II and the NES get theirs with their batches.
  - **Apple II:** software sprites in hires (masked, frames stored once and shifted through tables at draw time, drawn on one page while the other shows; decision 2026-11-29, question 195: pre-shifted ones do not fit), the title in lo-res with mixed text, and the title and attract pages an overlay loaded into hi-res page 2's memory with direct MLI calls (decision 2026-11-30, question 197), the logic stepping once per tick whatever the drawing rate; no shake (the objects jitter and the speaker thumps instead); the speaker for sound. The sprite routine is written in plain Grousy and measured against assembly; a library module for it is a candidate after the batch, not part of it. The batch first measures whether the program, both hires pages and the logic's variables fit (about 30 KB outside the hires pages under ProDOS); only if they still do not after the overlay, nav's route tables are slimmed (`next_link` worked out from `hops` and the platform's links, `platform_of` from the platform lists), with `compare.py` showing the AI's choices unchanged and the cycle cost recorded on every machine.
  - **NES** (after the NES messages): its own main file, `src/nes/main.grousy`, names the board and places any banked modules (decision 2026-11-30, question 196); on the `mmc1` board, the logic's variables in its 8 KB of PRG RAM; the playfield at its full size (320 pixels) in two nametables, scrolled with the player, with the HUD kept still by a sprite 0 split (decision 2026-12-01, question 207); PAUSED and the game over's lines as background text, centred on the screen to within 4 pixels, with the other three machines' builds unchanged, and tests with the player at both walls and in the middle that check the text's place and that every tile is back after a pause (the same decision; READY? and the level complete text stay centred on the playfield); platforms as background tiles; the player, enemies and popups as 8x16 sprites; tile changes (cracked and broken bricks) queued for vblank; the APU for the sound effects; the shake through the scroll register; 50 ticks a second at 60 Hz too.
  - **A complete example in this repository:** `examples/smashy-smashy/`, the shared modules and one platform folder per machine, with a `README` that says how to build and run each version (the `grousy` command, the emulator, the controls), and the art in the form the build reads, so a user needs only the compiler to build it; the art tools stay in the game's repository. It is the guide's worked example of a program for several machines. The suite builds it for all four targets, and its known-result checks read it from there; `validation/` holds no second copy. The `README` gives its history and license: designed by the developer and written with Claude in Prog8, to show how a language model works with Prog8 given the right harness and tools; ported to Grousy the same way, from the `grousy` skill; MIT-licensed; the art is placeholder.
  - **The known result** (question 189): on each machine, the shared logic's state after a set number of ticks with a set seed and input script, and a screenshot on its emulator (`GROUSY_REAL=1`). Across all four machines, what does not depend on timing: the levels generated from a set of seeds, and the finished route tables of each, the same everywhere. A whole game is not compared across machines, since each finishes rebuilds at its own speed. Each is one of V1's programs for its machine.
- **Then V1 batch 6, programs written for the suite** (decision 2026-12-02), built for all four platforms, in `validation/all/<program>/`: a prime sieve, a sort, a checksum (CRC-16), Life, and maze generation. Each is shared logic in modules and a small front end per machine (spec 2.2's platform folders) that shows its result on the text screen; the logic is the same on every machine. Its known result is memory after the program ends (Life after a set number of generations, not frames: the same on every machine whatever its speed; decision 2026-12-02, question 209), checked against results computed in C#, the same on all four machines, and a screenshot on each emulator with `GROUSY_REAL=1`. Bytes and cycles of the logic are recorded per machine in its `README`. Written from the `grousy` skill in a session that does not change the compiler (below); gaps go in each program's `gaps.md`. No license check is needed: the programs are new. Branch `v1-suite-programs`.
- Then "V1 fixes 3" below, with batch 6's gaps (merged). Then, in this order (decision 2026-12-02):
  - **V1 batch 7, a program per machine that uses its hardware**, written for the suite (no license check), each in `validation/<platform>/<program>/`, on one branch, `v1-hardware-programs`: on the C64, raster interrupts, sprites and the SID; on the Atari, display list interrupts, player-missile graphics and POKEY; on the Apple II, hires and ProDOS files (a file written and read back); on the NES, scrolling, sprites, the controller and bank switching. Each is small (an effect or a small game) and has a known result as below; the test suite's emulator gets what each one needs, in the test project. Gaps go in each `gaps.md`, sorted by a spec session, with a "V1 fixes 4" if they call for one. An existing program takes the place of one of these only if the developer names and approves it.
  - **Then "V1 fixes 4"** below, with batch 7's gaps (decision 2026-12-02).
  - **Then Galaxy Stars on the Atari, the Apple II and the NES**, as smashy smashy was: first a batch that splits the C64 port into shared logic and a `c64/` front end, with its known result and `compare.py` runs unchanged, then one batch per machine in that order, each front end using what its machine does well. Each batch first checks that the logic's variables fit (on the NES, in `mmc1`'s work RAM). It is the developer's own game, so it needs no license check. Between the Atari batch and the Apple II batch: "V1: Galaxy Stars' Atari colour in ANTIC mode 4" and then "V1: Galaxy Stars' Atari multicolour HUD and fixes" below (decisions 2026-12-05 and 2026-12-06). The NES batch is "V1: Galaxy Stars on the NES" below (decision 2026-12-06, "Galaxy Stars' NES playfield").
  - Ports of others' programs only where the developer names and approves one (below).
- **Others' code is checked before it is ported.** Each program not the developer's own is examined first: who wrote it, its license, and whether a Grousy version of it may be published in this repository as a test program. Only code whose license allows changed copies to be redistributed (or that is in the public domain) is used; when that is unclear, the program is not used. The developer approves each one. Its `README` names the source, the author and the license; the original's code is in the repository only if its license allows it. No recreation of a commercial game (name, characters, art, levels); its mechanics in an original program are fine.
- **A port is the same behavior in natural Grousy**, not the assembly translated line by line (which would test `asm` blocks only). Where the original is assembly, its bytes and cycles for the same work are recorded beside Grousy's.
- **Written from the `grousy` skill**, as a user would, in a session that does not change the compiler; where the agent gets stuck is a finding for the skill or the messages.
- **Each program has a known right result**: memory or the text screen after a set number of frames or cycles, checked by the test suite in its emulator, and a screenshot on its emulator (VICE, Altirra, AppleWin, Mesen), run by a script when asked (`GROUSY_REAL=1`, as `GROUSY_COMPARE`, using `tests/tools/altirra-shot.ps1` and `mesen-shot.ps1`).
  - **The test suite's emulator** is `grousy run`'s CPU and memory plus what the harness adds for the programs that need it, such as the C64's `C64Chips` (the raster line and raster interrupt, CIA 1 port A read as the written value ANDed with the joystick) and a KERNAL IRQ entry stub. Each later batch adds what its machine's programs need in the same way (on the NES, the controller as a shift register, for example; on the Atari, `VCOUNT` and display list interrupts), in the test project. `grousy run` itself does not become a fuller machine (the developer, 2026-11-22); what it does not model is listed in guide 12.10.
  - **A screenshot matches when at most 1% of its pixels differ** from the expected PNG, which `GROUSY_UPDATE_VALIDATION=1` writes and a person looks at; a different image size fails. The same rule on all four emulators (decision 2026-11-22, question 184).
- **A gap log per program** (`gaps.md`, as for Galaxy Stars), sorted by a spec session into: the compiler breaks the spec, a small language change, a code shape, or not a gap. A compiler or library bug is fixed with its test on a coding branch.

Layout: `validation/<platform>/<program>/` (owned by the coding session, `docs/workflow.md`) with the source, the expected results, the `README` and `gaps.md`; a program built for all four platforms under `validation/all/`.

Done when: every program builds, gives its known result in the test suite's emulator and on its emulator(s) with `GROUSY_REAL=1`, each port's source and license is recorded and approved, and every gap is sorted and each bug fixed.

### V1 fixes: code from Galaxy Stars (after V1 batch 1, before batch 2)

Decision 2026-11-21 (questions 180, 181). A coding milestone on its own branch, reviewed and merged, in the way of M18: each fix measured over the benchmarks and Galaxy Stars' plain routines (the port's `gaps.md`, section "V1") before and after, the totals in its commit message.

- **16-bit `t = a + b` / `a - b` directly** (gap 27; spec 11 row): no copy of `a` into `t` first, the same code for either operand order (rule 4). A constant with a low byte of 0 adds only the high byte.
- **Constant parts of a pointer or 16-bit sum folded together** (gap 26; spec 11 row `p = q + e + K`, from Not scheduled).
- **Flags the last instruction set are reused** (gap 28; spec 11 rows): no reload after `dec` / `inc` before `== 0`; `d > 0` on an `i8` / `i16` as `beq` / `bmi` with no compare; a `bool` just computed is tested from the flags or A, not stored and loaded again.
- **`keeps` on a function with a body** (gap 29; spec 6.1): checked on `fn` and `inline fn`, a promise on `asm fn`; a `for ... using X` / `using Y` loop may call a function that keeps its register.
- **Small shapes:** a `jmp` that lands on a `jmp` goes straight to the target; `for a..=b` does not copy its bound or test for an empty range when the body cannot change the bound and the range is known not to be empty; a register parameter used once is not stored to memory on entry.

Not in it: keeping a value in A across a run of stores with known ranges (`ch + 1`, `ch + 2`, ...; gap 16), larger optimizer work, under Not scheduled.

Done when: each item has its listing test and matches its spec 11 row; the benchmark baseline is rewritten with each change; the plain versions of Galaxy Stars' assembly routines are measured again and the numbers recorded in the port's `gaps.md`. Batch 2 starts by moving the routines that are then within 5% into plain Grousy.

### V1 fixes 2: code from Galaxy Stars and smashy smashy (after V1 batch 2, before batch 3)

Decision 2026-11-22 (Galaxy Stars gaps 30-33). A coding milestone like "V1 fixes": each fix measured over the benchmarks, Galaxy Stars' plain routines (the port's `grousy/plain/`) and smashy smashy before and after, the totals in its commit message. It also takes the code shapes and small bugs that batch 2's gap log finds, as sorted by a spec session.

- **A sum of two widened bytes** (gap 30; spec 11 row `s = (a as u16) + e`): a byte add with the carry into the high byte, no 16-bit temporaries.
- **A 16-bit compare with a constant whose low byte is 0** (gap 30; spec 11 row `if w < K`): only the high byte compared (`$FF` for `<=` / `>`).
- **A 16-bit local used for its bytes** (gap 31; spec 11 row `var t: u16 = a + b`): each byte stored or tested while it is in A, the local not stored and reloaded when it is not read again.
- **The loop variable passed in its own register** (gap 32; spec 6.6): a `for ... using X` / `using Y` loop may pass its variable itself to a parameter in that register of a function that keeps it.
- **`if c { break }` / `continue` as one branch** (gap 33; spec 11 row) when the target is in reach.
- **The subtract is the compare** (spec 11 row `if a >= b { d = a - b }`, from `demo.dist` and `explode.hits`): one `sbc` and a branch on the carry, `u8` only.
- **A compound assignment whose index calls a function** (smashy smashy gap 3; spec 5, evaluation order): `a[f()] += 1` is allowed, the index evaluated once, with the code of `var i: u8 = f()` then `a[i] += 1` (`jsr f` / `tax` / `inc a,x`); when the value also calls a function (`a[f()] += g()`), the index is kept across the call as `a[f()] = g()` keeps it now, in the same statement temporary (one byte in the function's frame, reused by every statement that needs one, as `_t0` is now). For every indexed place: arrays, split 16-bit arrays, arrays of structs (`e[pick()].hp -= 1`) and pointers (`p[f()] += 1`, the index in Y). The error "Compound assignment to an element whose index calls a function is not supported" goes. Tests: the call runs once (it counts its calls in a global), at edge values (index 0, the last element, a `u16` element carrying into its high byte), a nested index (`a[b[f()]] += 1`), a `volatile` element read and written once (bus log), and the listing of `inc a,x`.
- **The error for an untyped address constant plus a `u8` where a pointer is expected** (smashy smashy gap 1; spec 3.4): `put(SCREEN + col, ...)` with `const SCREEN = $C000`, `col: u8` and a `ptr u8` parameter now says "Convert 'col' with 'as u16'", and then that a `u16` is not a `ptr u8`. Where the destination is a pointer and the value that does not fit is a named constant, the first error says instead to declare it as a pointer: "Declare 'SCREEN' as a pointer: 'const SCREEN: ptr u8 = $C000'" (the fix verb added to `FixVerbs` if it is not there). Where the destination is not a pointer, the message is as now. Tests: the message and its `--json` suggestion, an argument, an assignment to a pointer and an initial value; the typed constant then compiles to the plain pointer add.
- **Platform folders in a program** (spec 2.2; decision 2026-11-22): `import video` finds `<folder>/<target>/video.grousy` before `<folder>/video.grousy`; a file in a platform folder imports as if from the folder above; another platform's folder is never searched, and an import found only there is an error naming the platform; the library-name check covers platform folders. Tests: a program with shared modules and `c64/` and `nes/` folders built for both, each finding its own modules; a platform module replacing a shared one; a main file in a platform folder; the errors. Needed before smashy smashy's NES batch.
- **The shapes seen while building V1 fixes** (`docs/status.md`, Known limitations): a 16-bit value stored into an element with a constant index through a temporary; `u = q - v` with `v` in A storing `v`; a parameter whose store is removed keeping its frame byte. (`q + c as u16 + 3` was listed here and is dropped: no single carry chain does it; decision 2026-11-22, question 187.)

Not in it: gap 16 (a value kept in A across a run of stores), under Not scheduled.

Done when: each item has its listing test and matches its spec 11 row; the benchmark baseline is rewritten with each change; Galaxy Stars' and smashy smashy's plain routines are measured again and the numbers recorded in their `gaps.md`; routines then within 5% move to plain Grousy at the start of batch 3.

### MMC1: a NES board with work RAM (after smashy smashy's Apple II batch, before its NES batch)

Decision 2026-11-22 (question 188). A coding milestone on its own branch, reviewed and merged. The minimal MMC1 (SNROM-like), spec 12.2: one fixed setup, with what a game needs that NROM and UxROM lack.

- **`cartridge mmc1 vertical`** (or `horizontal`): UxROM's layout and syntax, a `$8000–$BFFF` bank area of 16 KB banks and the last bank fixed at `$C000`; the size from the highest bank used, up to 16 banks (256 KB). The option is the mirroring the startup sets.
- **8 KB PRG RAM at `$6000–$7FFF` for variables**, after `$0200–$07FF` is full; cleared by the startup like the NES's own RAM. No battery.
- **8 KB CHR RAM**, as on UxROM; a `chr` line is an error.
- **Startup:** a reset stub at the same place in every bank (MMC1's state at power-on is not known) that resets the shift register and jumps to the fixed bank; there, PRG mode 3, 8 KB CHR, the mirroring, bank 0 with the RAM on; then the NES startup.
- **`nes/mmc1`**: `mmc1.select(n)`, the five-write switch. A call reachable from an interrupt handler is an error ("Select banks in main only"), since an interrupt in the middle of the five writes breaks the switch.
- **Output:** iNES 1.0, mapper 1. **`grousy run`** and the test emulator's `NesBus` model the shift register, the bank switch and the PRG RAM.
- Not in it: CHR banks, mirroring set at run time, a battery and saves.

Done when: a program on `mmc1` with code in two banks and variables past `$0800` runs in the test emulator and in Mesen; each error has its test; the guide's NES chapter covers the board.

### MMC1 follow-up and overlay import warning (small, after MMC1, before smashy smashy's NES batch)

Decisions 2026-11-30 (questions 198 and 201, and the reviews of MMC1). Questions 199 and 200 are as built (spec 12.2).

- **A vector that names `mmc1.select` itself** gives its error at the vector's `data` line, not in the library's file (spec 12.2). Test: the error's position and message. For other handlers the error stays at the handler's declaration.
- **A NES program without `main` is an error** (spec 12.3). Today `export` without `main` ends in an internal error ("Label rti is not defined") on `nrom` and `uxrom`, and on `mmc1` writes a `.nes` file whose reset goes to the jump table.
  - The new error is at the `export` line. Suggested text: "A NES program is a cartridge that starts in 'main', so it cannot be a binary without one. Add 'fn main()', and remove the 'export' line or give its table an address". Following the fix must not lead to the error for `export` without an address in a program with `main`.
  - With neither `main` nor `export`, the message on the NES does not suggest an `export` line.
  - Tests: the new error on all three boards, also with `export level_api`; the NES's "no `main`" message; `export f @ address` in a program with `main` still builds on all three boards (it does today).

- **An import that places a module in an overlay is never warned as unused** (question 198; spec 8.5, 13), as for banks.
  - Tests: no warning for an overlay that only another module uses, one that nothing uses, and one with `implements`; an ordinary unused import is still warned.
  - Smashy smashy's Apple II main file drops the `_ATTRACT` constant, its built files stay the same, and `gaps.md` (gap 8) says it is fixed. The skill changes too if it recommends the workaround.

Done when: both errors and the warning's exception are built with their tests, the other targets' binaries and all other messages are unchanged, smashy smashy's Apple II build gives the same files without `_ATTRACT`, and the benchmarks are unchanged.

### V1: Apple II controls and 50 Hz (small, after the MMC1 follow-up, before smashy smashy's NES batch)

Decision 2026-11-30 (the developer's request, and question 194). Changes smashy smashy's Apple II build, its tests and documents, and the skill's Apple II page; no compiler or library change. Step 1 first, since it frees memory for step 2.

1. **Fire is joystick button 0 or 1, which are also Open Apple and Solid Apple; the space bar does nothing.**
   - **Code:** `KEY_SPACE`, `key_dir`, `OTHER`, `key_age` and `NEW_PRESS` go, and so does the reset in `video.draw_level()`. The arrows, Down and Esc otherwise work as now. `input.count_wait()` still times the press of fire for the random seed; it now stops at any key, which no longer needs to be fire, so check it.
   - **Text:** the help page and the README name Open Apple or Solid Apple, and the README adds Left or Right Alt in AppleWin. If "PRESS FIRE" on the title is not clear enough with a keyboard, the title names the key too, if it fits. `gaps.md` says that the request is done.
   - **Skill:** in place of how to make the space bar work as fire: use the Apple keys for an action held with a direction, and why the space bar cannot be (the keyboard gives only the last key and whether any key is down). The example game's controls change with it.
   - **Tests:** in place of the space bar's: an Apple key with each arrow, with either pressed first; a key let go early gives a short jump; the space bar does nothing; the random seed still depends on when fire is pressed.
   - **AppleWin:** an Alt key held with each arrow, and with Esc. Alt+Esc is a Windows shortcut, so pausing during a jump may switch windows; if it does, the README says so.
   - **Known limit, not changed:** with an arrow kept down, a second Esc is not seen, so the game stays paused until the arrow is let go or another key is pressed.
2. **A 50 Hz IIe runs at 50 ticks a second, if it fits.** Today the skip of every sixth frame gives 41.7 on a 50 Hz IIe or IIgs.
   - At the start, a IIe times one whole frame (about 17,030 cycles at 60 Hz, 20,280 at 50 Hz); at 50 Hz no frame is skipped. An IIgs is told apart and stays at the 60 Hz rule, since its faster CPU could look like 50 Hz to a loop that counts cycles.
   - Tests: the test emulator runs a IIe at both rates and checks for 50 ticks a second; the 60 Hz known results do not change. Check in AppleWin too, if it has a 50 Hz mode.
   - The code's size is not measured yet. If it does not fit in the room left after step 1, it is left out, with no feature removed to make room, and the README gives the 41.7.
3. **The README** gives the measured speeds: a IIe with the keys 50.0 to 50.1 ticks a second and with a joystick 49.1 to 50.0; a II+ with a joystick 49.0 to 52.8, at most about 6% fast. It says that the IIgs and the IIc are not tested, and that a 50 Hz IIgs runs at 41.7. Measure again if the changes move the speeds.
4. **Gaps 6 and 7 in the skill and the gap log** (guide 11.12 and 11.13). `costs.md` gets both techniques with their costs, in examples that `SkillTests` checks: a 16-bit value or a pointer built one half at a time in a local `u16`, and an `inline fn` with a `using X` index next to `p[k]`, with the advice to compare both versions. In `gaps.md`, gap 6 gets the local-halves form, and both gaps say that they are sorted. `draw_lines` does not change.

Done when: fire is the buttons only, with its tests; the 50 Hz change is built with its tests, or left out with its size recorded in `gaps.md`; the known results pass; the AppleWin checks are done; the help page, the README and the skill match; and gaps 6 and 7 are in `costs.md` and sorted in `gaps.md`.

### NES messages (small, after the Apple II controls, before smashy smashy's NES batch)

Decision 2026-12-01 (questions 202 and 203). Only error messages change. The errors for `export` without `main` stay as built (202 (a)).

- **`export` without an address in a program with `main`** (spec 12.3), still at the first name on the `export` line:
  - **NES, functions:** "A program with 'main' cannot export functions without an address. Give the table an address in ROM ('export f @ $E000'), or remove the 'export' line". It does not say that `export` alone builds a binary, and does not suggest removing `main`.
  - **A module** (`export level_api`), on every target: check for it before the message about addresses, and give the error that `export level_api @ address` gives today ("'export level_api' builds a binary that plugs into level_api's jump table, which a program with 'main' does not. Write the program's own functions instead: 'export f, g @ address'"). On targets other than the NES it ends with ", or remove 'main'" when the line names only the module.
  - **A module and functions** (`export level_api, go`): the module error too, without ", or remove 'main'". It is not the error that says to declare a routine for `go` in the module, since that fix leads to the module error.
  - **Other targets, functions:** no change. An `export` line with an address keeps its errors on every target.
- **A vector that names `mmc1.select` itself** (spec 12.2): "The vector 'irq_vector' names 'mmc1.select', and an interrupt between the five writes of a bank switch in main would break the switch. Select banks in main only", with the name that the `data` line declares. It stays at that line. The message for other handlers does not change.
- **Tests:** the exact message and position of each case, with the NES cases on all three boards and the module cases on the C64 too. `export f @ $E000` in a program with `main` builds on all three boards. Update the tests that expect an old text (`NesMmc1Tests` has the vector's), and the skill if it shows one.
- **Cleanup in `docs/status.md`:** remove the settled questions still listed as open (124, 125, 174, 175, 177, 178, 190, 191 and 202-204) and mark R1's bus log reading as accepted. Question 176 stays, marked as waiting for M28. Replace the "Provisional choices" pointer to questions 32-37 and 183, which are settled; if its note on reserved words is still needed, keep it.

Done when: each message is built with its tests, all other messages are unchanged, the benchmarks and the example builds are unchanged, and the cleanup is done.

### Decimal arithmetic on the NES (small, after smashy smashy's NES batch, before the Atari treasure colours test)

Decision 2026-12-01 (question 206). The NES's CPU has no decimal mode, so `bcd`, `wide`'s decimal output and `float.dec` give wrong results there (`bcd.dec` of 60 gives `$5F`, `wide.dec32` of 12345 writes `3039`). Spec 10.1 (`bcd`, decimal mode in the library), 12.1, 13 (warnings).

- **`bcd.double_add`** (`p = p + p + bit`): `wide`'s and `float`'s doubling loops call it instead of their own `sed` loops, so no other library module uses decimal mode. Measure `wide.dec32`, `wide.dec24` and `float.dec` before and after on the C64; if the call costs more than 1% of their cycles, make `double_add` an `inline fn`. Give the figures in `docs/status.md`.
- **`lib/nes/bcd.grousy`:** every `bcd` function, with the same signatures and results, without decimal mode (binary arithmetic with a correction for each digit). Measure each function's cycles on the NES next to the C64's.
- **Check the rest of `lib/`** for code that assumes decimal mode, and list what was found.
- **The warning for `sed`** in an `asm` block in a NES build, with its test (spec 13).
- **Tests on every target:** the tests of `bcd`, `wide`'s decimal output and `float.dec` no longer use fixed addresses, so they run with `GROUSY_TARGET` nes (and the others), and check against C# results: edge values (0, 9, 10, 99, 100, the largest value, wrap-around) and carries through every byte.
- **smashy smashy:** remove the `decimal` workaround (the shared `decimal` module and `nes/decimal.grousy`); `score.grousy` calls `bcd` again. Its known results stay the same on all four machines.
- **The skill:** remove the warnings about 206 from `nes.md` and `language.md` (`bcd`, `wide`, `float`), and give the NES's `bcd` cycles where the skill gives costs.
- **Cleanup in `docs/status.md`:** remove questions 205 and 206 and the `decimal` workaround from the provisional choices.

After the merge, the spec session gives the NES's cycles in guide chapter 5 and says there that the routines work on every target.

Done when: the decimal routines give the C# results on all four targets, the warning is built with its test, the other machines' benchmarks change only by `double_add`'s measured cost (or not at all), smashy smashy builds without its workaround with its known results unchanged, and the skill no longer warns about 206.

### V1: Atari treasure colours, a test (small, after smashy smashy's NES batch, or earlier when the developer asks)

**Done** (merged at `5eec03e`); the developer chose set C without the marks, now the game's (merged at `ee1e630`; decision 2026-12-02).

Decision 2026-11-30. A test to see whether more treasure colours are worth adding to smashy smashy on the Atari. **It does not change the game:** it uses a scratch build that is not committed, and the developer decides from the pictures. It does not hold up the NES batch or the release.

The colour is in each treasure's own characters, so it works wherever the treasure is. Treasures can touch, side by side and stacked: the 3-cell spacing holds only when a level is made, not for the ones enemies drop (`enemies.drop()`, `fall_treasures()`). So nothing that sets a colour for a whole row or needs a gap between treasures is tried.

- **The five looks of a tier:** gold (PF3, as now), red (PF2, the high bit clear), silver (the body's pixels as PF1), dark grey (as PF0), and two-tone. Two-tone either sets the high bit for each character (`draw_tile()` now uses the same one for all four) or is made of PF0, PF1 and PF3 pixels. Silver and dark grey need other pixels for the highlight and shadow. Try more than one version of a look where it helps, and choose which of the five types gets which look.
- **Pictures in Altirra**, on an 800 (PAL) and an 800XL (NTSC), of all three tiers' shapes, each with and without today's marks (dots and bar), next to today's game:
  - all five types in one row, 3 columns apart;
  - all five touching, side by side and stacked, with different types next to each other;
  - in a real level, among bricks, enemies and the floor. By the code, a treasure cannot be in the floor's rows, where PF2 is blue: check that the row above them still shows red;
  - the SCORING page.
- **Record in `gaps.md`:** what was tried, the pictures' findings (dark grey on black, red next to bricks and enemies), and the bytes and cycles that the best version would add, for tile drawing too. The pictures are kept for the developer, outside the repository.
- **Then the developer decides:** add the colours (and whether to keep the marks), or keep today's gold treasures with marks. A spec session records the decision, and schedules the change if there is one. The findings about mode 4's colours may go in the skill's Atari page then.

Done when: the developer has seen the pictures, the findings are in `gaps.md`, and the game's builds are unchanged.

### V1 fixes 3: code from the suite's programs (after V1 batch 6, before the ports)

Decision 2026-12-02 (the gaps of `validation/all/*/gaps.md`). A coding milestone like "V1 fixes 2": each fix measured over the benchmarks and the five programs of batch 6 before and after, the totals in its commit message. The programs keep the form a user writes; their `README`s and `gaps.md` get the new bytes and cycles.

- **A compound assignment's computed index worked out once** (sieve gap 1; spec 5 already requires it, so this is a bug): `composite[(m >> 3) as u8] |= BIT[m.lo & 7]` gives the code of `var at: u8 = (m >> 3) as u8` then `composite[at] |= ...`, for every indexed place (arrays, split 16-bit arrays, struct arrays, pointers). Tests: a listing test that the two forms' code is the same, and the sieve's known result.
- **16-bit shifts by 7, and 8-bit shifts by 6 and 7** (sort gap 1, maze gap 1; spec 11 rows `w = v << 7` and `b << 7`): through the carry with the bytes moved, not 6 or 7 shifts.
- **A widened byte shifted left** (sieve gap 2, Life gap 1; spec 11 row `t = (b as u16) << k`): the high byte known to start at 0; for k from 3 to 7 each byte made from `b` on its own.
- **A 16-bit `&` with a constant that has a `$00` or `$FF` byte** (CRC gap 1; spec 11 row `w & K`): only the other byte worked on, and a test against 0 with no temporary (`bmi` / `bpl` for `$80`).

**Tests for the shifts** (the developer's condition for taking them): every input, compared with results computed in C#: all 256 values for each 8-bit row and each k of the widened shift, and all 65,536 values for `<< 7` and `>> 7` on a `u16` (in chunks if one run is too slow); edge values named in the test (0, 1, `$7F`, `$80`, `$FF`, `$100`, `$7FFF`, `$8000`, `$FFFF`); the destination the same as the source (`x = x << 7`, `x ^= x << 7`), a local, a global in zero page and outside it, an array element, and the shift as an operand inside a larger expression; a listing test for each row. For the `&` row: masks with a `$00` low byte, a `$00` high byte, an `$FF` byte, and `$8000` / `$0080`, with values that have only the masked-off bits set. On all four targets (`GROUSY_TARGET`).

**Validation:** the five programs give their known results on all four machines in the test suite's emulator, and their screenshots still match with `GROUSY_REAL=1`. The sort and the maze run `x ^= x << 7` 256 times and more, and the sieve and Life the widened shift thousands of times, so a wrong shape changes their checked results.

Done when: each item has its tests and matches its spec 11 row; the benchmark baseline is rewritten with each change; the five programs pass as above with their new numbers recorded.

### V1 fixes 4: code from the hardware programs (after V1 batch 7, before Galaxy Stars on the other machines)

Decision 2026-12-02 (the gaps of batch 7's `gaps.md` files). A coding milestone like "V1 fixes 3": each fix measured over the benchmarks, the five programs of batch 6 and the four of batch 7 before and after, the totals in its commit message. The programs keep the form a user writes; their `README`s and `gaps.md` get the new bytes and cycles.

- **A byte added within a longer 16-bit sum** (picture gap 1a; spec 11 row `t = a + e` within a longer sum): a widened `u8` term, or a 16-bit term whose high byte is known to be 0, goes into the add from where it is (`adc (p),y`, then `adc #0`), with no 16-bit temporary.
- **16-bit shifts by 15** (picture gap 1b; spec 11 row `w = v >> 15`): the kept bit through the carry, not seven shifts. No rotate shape.
- **A 16-bit store of an expression that reads the place** (valley gap 1; spec 11 row `a[i] = a[i] + e`): each byte stored when worked out, with no temporary pair, unless a later byte reads a stored one or the place is `volatile`.
- **An indexed place's index kept across statements** (valley gap 2; spec 11 row `list[i].f = v` then `list[i].g = w`): worked out once while nothing in between changes the index or its register.
- **The skill's sprite page** shows a sprite pointer from a `data` table's address: `(addr(ball) as u16 >> 6) as u8` (bars gap 1).
- **`bars` without jagged edges** (the developer's, watching it in VICE; decision 2026-12-02): its bars' left edges step by a line, since bars 6 lines apart land on bad lines (the CPU stopped about 40 cycles) and the interrupt's entry varies by up to 7 cycles. The bars go 8 lines apart, starting on a line that is not a bad line, and each `$D021` write lands while the beam is in the side border. A program change only; its `expected/`, the VICE shot and the README are rewritten and looked at.
- **`rainbow`'s band ends cleanly** (decision 2026-12-02): the first text row's borders keep the band's last colour for a few colour clocks, since the black written after the last `WSYNC` lands on the next line. Black is written as the band's last colour instead (or a blank line follows the band, whichever the shot shows clean); `expected/` and the Altirra shot rewritten and looked at.

**Tests:** for the shifts, every input against C# (all 65,536 values for `>> 15` and `<< 15`, edge values named: 0, 1, `$7FFF`, `$8000`, `$FFFF`), signed `>> 15` unchanged, the destination the same as the source, and the shift as an operand. For the sums: terms from `(p),y`, an `abs,x` element, zero page and a function result, `+` and `-`, with values that carry and borrow (`$00FF + $01`, `$FFFF + $FF`, `$0100 - $01`), against C#. For the stores: `u16` array elements (split and `linear`), struct fields and pointer targets, a value that carries into the high byte, an expression that reads the stored low byte (keeps the temporary), and a `volatile` place (keeps the temporary, checked with the bus log). For the kept index: two and three fields in a row, then each thing that ends it (a call, an `asm` block, a change to `i`, a value that needs the register) giving correct results. A listing test for each row. On all four targets (`GROUSY_TARGET`).

**Validation:** batch 6's five programs and batch 7's four give their known results in the test suite's emulator, and their screenshots still match with `GROUSY_REAL=1`. `picture`'s checksum and `valley`'s birds and sprites use the new shapes, so a wrong shape changes their checked results.

Done when: each item has its tests and matches its spec 11 row; the benchmark baseline is rewritten with each change; the nine programs pass as above with their new numbers recorded.

### V1: Galaxy Stars' Atari colour in ANTIC mode 4 (after Galaxy Stars on the Atari, before its Apple II batch)

Decision 2026-12-05, "Galaxy Stars' Atari colour in ANTIC mode 4" (replaces the same day's GTIA mode 10 plan). The developer's: Galaxy Stars' Atari front end looks monochrome (a cell's own colour is one register for the whole playfield: the PAL demo almost all orange, NTSC yellow-brown; star kinds told apart only by shape), which is un-Atari. The playfield stays in ANTIC mode 4 at today's resolution and gets more colour from the three things below. **It does not hold up the first release** (as the treasure colours test). No compiler or library change is expected; a gap found goes in the game's `gaps.md`. smashy smashy is not in it: treasure set C (decision 2026-12-02) takes each treasure's colour from PF0-PF3 in its own characters, which a palette per row would change.

- **A test first,** with a scratch build that is not committed, as the treasure colours test: Altirra pictures on an 800 (PAL) and an 800XL (NTSC), each next to today's game, of:
  - **the colours spread over the registers:** the C64 art's colours mapped over PF0, PF1, PF2 and PF3 (the inverse bit, per character), so tile kinds use different mixes and star kinds differ by colour where they can, instead of one register for most of the screen;
  - **a palette per character row, chosen from the map:** a DLI at each character row (two per map row) loads the colour registers from that row's entry in a table; the front end rebuilds a row's entry when its cells change (a star appears, changes kind or is hit, an explosion passes), so each row shows the colours its cells need. Where a row holds more kinds than it has registers, a rule for which share, chosen in the test. Measured: the DLI's cycles per row and per frame, its timing next to the multiplexer's DLIs (which already write the next row's character set) and the HUD's, and the cost of rebuilding a row's entry;
  - **colour cycling on the stars:** in the VBI, the stars' colours step through hues and luminances (each kind its own cycle or rate), a few cycles a frame;
  - **scan-line gradients on the title:** one picture of the title with a colour register rewritten on each scan line of the logo's rows, next to today's title. The title only, never in play (it holds the CPU for every line it colours).

  The frame time with all of them measured as in Galaxy Stars' step 4 (a scripted game in the harness; ticks owed at `wait_frame()` in Altirra). The developer decides from the pictures what goes into the game. Findings in `gaps.md`.
- **The test is done** (merged at `be4dbb4`; findings in Galaxy Stars' `gaps.md`, scratch code in `C:\game-dev\galaxy-colour\`). **The developer chose all four** (decision 2026-12-05, "Galaxy Stars' Atari colour: the choice").
- **Then the front end,** built from the scratch code:
  - **the colours spread over the registers**, and **the palette per character row** with its DLI as tested: an `asm fn` head of about 12 cycles before `WSYNC` (`CHBASE` first on rows whose next row changes character set), then an `interrupt fn` for the rest;
  - **first, the DLI's body rewritten from tables the VBI builds** (the next row's values and the next handler; about 150 cycles a row now, about 50 expected in assembly), **in Grousy first**, measured with `grousy bench` against the same thing in assembly: it stays Grousy within 5% of the assembly's cycles, as Galaxy Stars' routines (decision 2026-11-21, question 181), and becomes assembly with both numbers recorded in `gaps.md` otherwise; then the frame time measured. The head before `WSYNC` stays an `asm fn` (timing);
  - **colour cycling on the stars** as tested (8 steps per slot in the VBI, each kind at its own rate, a luminance dip of at most 4, every star of a kind in step), with cyan's hue step going to hue 8 instead of `$A` so it stays blue on PAL;
  - **the title's scan-line gradient** as tested (PF2 on each of the logo's lines, the colour band still rolling);
  - **colours per video standard:** the front end reads `PAL` (`$D014`) at start-up and takes each colour from a PAL or an NTSC table, from the palette charts in the test (the same register value shows another hue on NTSC), **the sprites' colours included** (the hostiles' `$34` reads dark brown on NTSC).
- **The frame time it must meet:** the galaxy 21 demo for 150 s (the test's `MEASURE` scene) on an 800 (PAL) and an 800XL (NTSC) loses no ticks outright and runs late no more often than today's build did (13 late ticks on PAL, 76 on NTSC); the attract cycle (galaxies 3-5) likewise against today's. If it does not, the coding session cuts more (the row rebuild, about 3,550 cycles a row, spread over frames; rows that match the row above skipped) and reports, rather than dropping an option.
- **Built on `v1-galaxy-atari-colour-front`; its frame time is accepted as built** (decision 2026-12-05, question 211): PAL keeps its ticks; NTSC loses about 2.5% and is late 122 times against 76, which the developer finds still playable. The cuts offered for NTSC are not taken.
- **Not in scope:** GTIA modes 9-11 (a pixel is 2 colour clocks, so a 2 x 2-character tile is 4 pixels across instead of 8); bitmap modes (mode E has 4 colours on a line, one fewer than mode 4 with the inverse bit, and a tile is 32 bytes to draw instead of 4); multicolour players (an overlapping pair shows 3 colours but halves the objects per band; later, with a count of objects sharing lines); players behind the playfield (the multiplexer uses them all); two palettes in alternate frames (flicker); hand-drawn sprite art.
- **After the choice:** the known results (`expected/`) and the Altirra shots rewritten and looked at; the frame time measured again on PAL and NTSC; the `README`'s numbers. The skill's Atari page gets the palette per character row (a DLI loading the colour registers from a table), measured.

Done when: the developer has approved the pictures (done 2026-12-05), the frame time above is met (or accepted as built: NTSC, done 2026-12-05), Galaxy Stars builds and gives its known results in the test suite's emulator and in Altirra with `GROUSY_REAL=1` on PAL and NTSC, its `README`, `gaps.md` and the skill's page are updated, and smashy smashy and the C64, Apple II and NES builds of Galaxy Stars are unchanged.

### V1: Galaxy Stars' Atari multicolour HUD and fixes (after Galaxy Stars' Atari colour, before its Apple II batch)

Decision 2026-12-06, "Galaxy Stars' Atari: multicolour text everywhere", in place of the hi-res text milestone (decision 2026-12-05, withdrawn; its branch `v1-galaxy-atari-hires-text` is not merged). Branch `v1-galaxy-atari-hud`, from `main`. It does not hold up the first release. No compiler or library change is expected; a gap found goes in the game's `gaps.md`.

- **Two bug fixes first,** each with a test that fails without it. Both were already built and committed on `v1-galaxy-atari-hires-text` (`f80c030`, `87d36a5`); carry them over (cherry-pick, or build them again where they depend on that branch's title commits): (1) the crash at start, now and then (Altirra's "program error"): `video.start_frame_irq()` turned the DLIs on mid-frame, before the game's VBI had set up the chain; (2) from galaxy 2 on, a horizontal line of a supernova showed letters: GALAXY CLEAR and TIME BONUS left screen rows 10 and 12 in set B.
- **The HUD in mode 4,** in the 3 x 7 font the title and pages use, so the whole game has one look. Its icons (time, multiplier, lives, and the quasar's if the HUD shows one) are each 2 characters wide, drawn on 5 of their 8 wide pixels (the right 2 of the left character, the left 3 of the right), about square on screen. Recognisable comes first: one colour unless a second clearly reads better; lives plain yellow. The HUD's font copy (`hud_font`) goes if nothing else needs it. The pages use the same 2-character icons (SCORING's time, multiplier and lives, in place of `PAGE_TIME`, `PAGE_MULT` and `PAGE_LIVES`). The title's and pages' text stays as on `main`.
- **The pages' sprites placed with their text:** the player, hostile and quasar on HOW TO PLAY and the hostile on SCORING are about 3-4 lines too high (`atari/pages.grousy`'s `_Y` constants put the art's middle at the top of its first text row); set them from a measured Altirra picture.
- **`tests/tools/altirra-shot.ps1` from Git Bash:** Git Bash turns a Windows program's argument `/skipsetup` into `C:/Program Files/Git/skipsetup`, so Altirra shows "Cannot open C:\Program" and loses the switch. The script turns such switches back (`C:/Program Files/Git/<x>` to `/<x>`), so it works from either shell.
- **Then:** the known results (`expected/`) and the Altirra scoring-page shots (PAL and NTSC) rewritten and looked at; the frame time checked on the galaxy 21 demo (no worse than today); the `README`; the skill's Atari page if it learns something.

Done when: the developer has approved the HUD's pictures (PAL and NTSC), both bugs' tests pass, Galaxy Stars builds and gives its known results in the test suite's emulator and in Altirra with `GROUSY_REAL=1` on PAL and NTSC, its `README` and `gaps.md` are updated, and smashy smashy and the C64, Apple II and NES builds of Galaxy Stars are unchanged.

### V1: Galaxy Stars on the NES (after its Apple II batch)

Decision 2026-12-06, "Galaxy Stars' NES playfield". Branch `v1-galaxy-nes`, from `main`. The last of Galaxy Stars' machine batches, as smashy smashy's NES batch was: its own main file (`src/nes/main.grousy`) naming the board, the logic's variables in `mmc1`'s work RAM (checked first), the shared logic unchanged, a front end using what the NES does well (background tiles, 8x16 sprites, the APU), 50 ticks a second at 60 Hz too. It does not hold up the first release.

- **The playfield scrolls:** 320 pixels at full size in two nametables, 16-pixel tiles, the camera on the player and clamped at the walls, the HUD kept still by a sprite 0 split (smashy smashy's NES front end is the model).
- **Off-screen markers** at the screen's left and right edges: one for each hostile and the quasar out of view on that side, at its height, and one on each tile row with a star out of view on that side. 8-pixel sprites that give way before the objects on a line with more than 8. The developer approves their look in Mesen.
- **The centre messages centred on the screen** (GALAXY nn, GALAXY CLEAR and the time bonus, GAME OVER and the high score): background text at the column nearest the screen's centre (at most 4 pixels off), the camera still while one shows, the tiles under it redrawn after. Tests with the player at both walls and in the middle check the text's place and that every tile is back after.
- **The HUD whole on the screen:** within the 256 pixels and out of the top and bottom 8 scan lines.
- **The known result:** the demo's state and screen after a set number of frames in the test suite's emulator, and a Mesen screenshot with `GROUSY_REAL=1`; the title and the pages ported. A test that the markers show for an off-screen hostile and star, on each side.

Done when: Galaxy Stars builds for the NES and gives its known results in the test suite's emulator and in Mesen with `GROUSY_REAL=1`, the developer has approved the markers, the messages and the HUD in Mesen, its `README` and `gaps.md` are updated, and the C64, Atari and Apple II builds and smashy smashy are unchanged.

### C64 stable raster (after V1, before the first release)

Decisions 2026-12-02 and 2026-12-07. A routine in the `c64` library that starts an interrupt handler's code on the same cycle of its line every time (the usual two-interrupt method, in `asm`), so raster effects written from the skill have straight edges. The interface (decision 2026-12-07): `c64.stable()`, an `interrupt fn` part the program's handler calls first (spec 10.1, the `c64` table); the handler is installed with `set_irq` after `kernal_off()`; `stable()` returns at the start of the horizontal blank at the end of the second line after the interrupt's, so the handler's first store takes effect from the third line's first visible pixel (decision 2026-12-07, "`c64.stable()` returns at the start of the horizontal blank"). No `align` for code: the routine's timing must not depend on where it is placed (straight-line waits, no delay loops, no indexed accesses that can cross a page), and a test builds it at several placements, one of them straddling a page, and finds the same cycle. The test harness's `C64Chips` gets bad lines (the CPU stopped on every eighth line of the text area) and the cycle within the line, so a test can check that the handler's first store lands on the same cycle in every frame and on bad lines. The skill gets a page on raster timing: bad lines, the interrupt's entry jitter, writes in the side border, and the routine. `bars` stays as V1 fixes 4 leaves it; an example in `examples/c64/` uses the routine and is checked in VICE.

Done when: the routine, its tests in the harness, the skill page and the examples (`stable.grousy`, and `raster.grousy` using the routine) are merged, and the examples' edges are straight in VICE at both borders: no visible pixel of a band's first line keeps the old colour.

### Release check (small, after the C64 stable raster, before the first release)

Decision 2026-12-08 (the developer's). The last coding milestone before the release: no language or library change.

- `docs/status.md` brought up to date: questions 176, 208 and 212-214 removed (settled in `docs/decisions.md`), the current milestone and next step corrected.
- Stale texts fixed: the skill's raster page (`raster.md`) says `stable()` takes "two lines and a half"; it takes nearly three (182 cycles from the start of line N; spec 10.1). Smashy smashy's README calls its Apple II version "in progress"; it is merged and tested.
- A test that builds every example in `examples/` for each platform it is written for, and every overlay, plug-in and binary with its host, so the release's "every example builds for its platforms" stays true. Modules that are not main files are built through the main file that imports them.
- The last check: the whole suite on every platform (`GROUSY_TARGET`), the benchmarks and `SkillTests` unchanged, and the real-emulator checks (`GROUSY_REAL`) in VICE, Altirra, AppleWin and Mesen.

Done when: the above is merged, and the suite and the `GROUSY_REAL` checks pass on `main`.

### Rename to Grousy (small, after the release check, before the first release)

Decision 2026-12-08 (the developer's; spec 14.8). The language is called Grousy; "Tern" was a working title. A rename only: no change to the language, the library's behavior or the generated code.

- **Coding session:** the CLI `grousy` (`grousy run`, `grousy bench`, `grousy --json`); source files `.grousy`, also the interface modules the compiler writes (`player_api.grousy`); the projects, folders and namespaces (`src/Grousy.Cpu`, `src/Grousy.Compiler`, `src/Grousy.Cli`, the test projects); the environment variables (`GROUSY_TARGET`, `GROUSY_REAL`, `GROUSY_COMPARE`, `GROUSY_UPDATE_BENCHMARKS`, `GROUSY_UPDATE_SKILL`); messages, help and `--json` text that name the language; the library, examples and `validation/` files renamed to `.grousy`; the skill (`.claude/skills/grousy/`, its name and pages) and the plug-in (`.claude-plugin/`); `README.md`, `docs/status.md` and the test tools' scripts. A `.tern` file is not accepted: nothing has been released.
- **Spec session, right after the merge:** (done 2026-12-08, question 215) `docs/spec-v0.md`, `docs/guide/`, `docs/roadmap.md`, `docs/workflow.md`, `CLAUDE.md` and `.claude/commands/`. `docs/decisions.md` and `docs/reviews/` keep "Tern" as history.
- **The developer's:** the GitHub repository's name and description (tagline "a small language for 6502 machines"). Reserving `grousy` on NuGet is not a release item: it comes with "NuGet package", after the first release. The game repositories outside this one are not renamed: their `tern-port` branches are frozen and never pushed, and the ports in `validation/` are the ones kept up.

Done when: no "Tern" or `tern` is left outside the history (decisions, reviews, git), except where it names the bird or the old name on purpose; the suite passes on every platform (`GROUSY_TARGET`), the real-emulator checks pass, the benchmarks are unchanged in bytes and cycles, `SkillTests` passes after its rewrite (the diff read), and every example builds for its platforms.

### Release package (done; small, after the rename, before the first release)

Decision 2026-12-08 (the developer's; was "A release package" under "Not scheduled"). The first release is `v0.1.0`, a GitHub release with downloads, so trying Grousy needs no .NET SDK. Built by GitHub Actions on a tag, not on the developer's PC: the compiler has only run on Windows, and Linux and macOS machines catch what Windows hides (case-sensitive paths such as `lib/`, separators, line endings). The repository is public, so Actions costs nothing. Branch `release-package`.

- **Trimmed builds:** `JsonOutput` (`Tools/JsonOutput.cs`) moves to source-generated JSON, so a trimmed single file (about 15 MB against 70) keeps `--json` working; a test runs `--json` on the trimmed build. No Native AOT.
- **The workflow** (`.github/workflows/release.yml`), on a pushed tag `v*`: (1) `dotnet test` on Windows, Linux and macOS (the `GROUSY_REAL` checks skip, as they do without the variable); a failure found only on Linux or macOS is fixed in this milestone; (2) a self-contained, trimmed single file for `win-x64`, `linux-x64`, `osx-x64` and `osx-arm64`, each zipped with `lib/`, `README.md` and `LICENSE` (`grousy-0.1.0-linux-x64.zip`); (3) on each machine, its own zip unpacked and an example built for the four platforms with it, so the download works without the SDK and finds its `lib/` (`osx-x64` only where GitHub still has an Intel macOS machine; otherwise it is built and not run); (4) a **draft** release with the zips. Nothing is published by the workflow. Version from the tag; `grousy --version` prints it.
- **Not on every push:** the workflow runs on tags only (and by hand, `workflow_dispatch`, which makes the zips without a release, to try it before tagging).
- **Release notes** drafted by the coding session in `docs/release-notes/v0.1.0.md`: what Grousy is, the four machines, how to install (unzip; on macOS, the binaries are not signed, so `xattr -d com.apple.quarantine grousy` or System Settings, Privacy & Security), links to the guide.
- **Spec session, after the merge:** guide 1.1 describes the downloads first and keeps the `dotnet publish` commands for building from source.
- **The developer's:** push the tag `v0.1.0`, read the draft release, and publish it.

Done when: a `workflow_dispatch` run passes on all three machines and its zips work as in (3); the suite, benchmarks and `SkillTests` are unchanged on Windows; then the tag's run makes the draft release.

## First release (done: `v0.1.0`, published 2026-12-08)

Decision 2026-11-08, changed 2026-11-13: the first release comes once the four platforms C64, Atari, Apple II and NES work; the Commander X16 and the Commodore 128 come after it. Done when: M27, R1-R6, R8, V1 (the Atari treasure colours test, Galaxy Stars' Atari colour batch and its multicolour HUD and fixes do not hold up the release), V1 fixes, V1 fixes 2, MMC1, the MMC1 follow-up, the NES messages and decimal arithmetic on the NES, V1 fixes 3, V1 fixes 4, the C64 stable raster, the release check, the rename to Grousy and the release package are merged, R7's must-fix items are fixed or accepted, the developer guide covers every behavior in its list, the guide (`docs/guide/`) and spec 10.1 describe the compiler and library as built, and every example builds for its platforms.

## After the first release

### Release follow-up: the skill in the download and faster CI (done; small, first after the first release)

Decision 2026-12-08, "after v0.1.0, the skill in the download and a faster release workflow". Branch `release-followup`. No language, library or code generator change: benchmarks and `SkillTests`' numbers stay as they are.

- **The skill in each zip:** the release workflow copies `.claude/skills/grousy/` into each package as `skills/grousy/`, and the try step checks it is there. The skill's line about where the compiler is (SKILL.md, "Elsewhere, ask the user") names the download's layout: `grousy` two folders above the skill, `lib/` next to it; the repository's `dotnet run` line stays. The release notes and README name the folder and say how to add it to an agent (Claude Code: copy it into `~/.claude/skills/` or a project's `.claude/skills/`).
- **The plugin on the release tag:** `marketplace.json`'s `grousy` entry takes the repository at a tag (a `github` source with `ref`), `plugin.json` gets `version`; a test checks that `src/Directory.Build.props`' version, `plugin.json`'s and the marketplace's tag (`v` + version) agree. The README's plugin lines (`/plugin marketplace add revlayle/grousy`, `/plugin install grousy@grousy`) say it follows the latest release.
- **The workflow's tests:** job `test` runs the full `dotnet test` on `ubuntu-latest`; on `windows-latest` and `macos-latest` it runs only the tests that touch the machine (`PublishedBuildTests` with `GROUSY_PUBLISHED=1`, the CLI tests, path and file tests), chosen with a trait or a filter that a test checks is not empty. The package jobs and their try steps are unchanged.
- **`ValidationTests` split** into one class per game and platform (and one for the shared helpers), so xUnit runs them in parallel; no test lost (the count before and after in the commit message), `GROUSY_REAL` checks still serial where emulators cannot share (one Altirra at a time).
- **The three warnings:** `AtariLibraryTests.A_vbi_handler_can_be_replaced_while_vertical_blanks_happen` uses or drops `vector`; `PlatformFolderTests.Main` renamed; the null warning at `Semantics/Checker.Banks.cs:33` fixed without a behaviour change. `dotnet build` with no warnings.
- **Docs:** `CLAUDE.md`'s time for `dotnet test` (4-6 minutes locally, 10-11 on GitHub, as of `v0.1.0`) is the spec session's, updated after the merge with the measured time.

Done when: a `workflow_dispatch` run on `main` passes, with no build warnings and no Node.js 20 warning, its zips hold `skills/grousy/`, and its test jobs take under half of the 611 s and 660 s of the `v0.1.0` run; local `dotnet test` wall time measured before and after (in the commit message and `status.md`); the version test passes.

Closed on 2026-12-10 (decision of that date): released as `v0.2.0`. The `v0.2.0` run's Windows and macOS test jobs took about 1-1.5 minutes; the Linux job, the full suite, about 7.5 minutes, over the target, which the developer accepted.

### M28: Doc comments and a language server

Decision 2026-11-12 (was M23); the first milestone after the first release (after the release follow-up, decision 2026-12-08), before the X16 and the C128 (decision 2026-11-13). Designed on 2026-12-10 (spec 2, doc comments; spec 12, `default target`; spec 13, messages in parts, the language server, completion and the VS Code extension) and split into three milestones, each reviewed on its own.

#### M28a: Messages in parts, doc comments and `default target`

- **Messages in parts** (question 177, decision 2026-11-21): each message made as its parts, the problem, the fix sentence, a code (`E0042`, `W0003`) and a range with its end, at every place that makes one, in one pass; `FixVerbs` then checks the fix's first word instead of finding it. R8's whole-message tests guard it: the text a user sees does not change. `grousy --json` adds `endLine`, `endColumn` and `code` to each diagnostic; the guide lists the codes; the skill's `--json` example shows the new fields.
- **Doc comments** (spec 2, question 176): `///` before any declaration that introduces a name, struct fields included, `//!` for the module, `@param` and `@returns` with their names checked, bad tags as warnings. The library's comments become `///` and `//!`, with `@param` where a parameter needs explaining. The compiler keeps them for the language server.
- **`default target`** (spec 12): the line in the main file, `--target` overriding it, and its three errors.
- **`grousy --check`** (spec 13): the driver stops after the checker and writes no files; the stage M28b's server runs.

Done when: every message has its parts and a code, and every error and warning test passes unchanged; `--json` gives the range and the code (tests, and the codes in the guide); doc comments are kept and their tags checked (tests for each warning); the library uses them; `--check` gives a build's errors and warnings from the checker's stages and writes no files (tests, with `--json`; the skill names it); `default target` builds with and without `--target` (tests, and the examples that build for one machine use it where the developer agrees); benchmarks and `SkillTests`' numbers unchanged.

#### M28b: The language server and the VS Code extension

- **At the start, from M28a's questions** (decision 2026-12-10, questions 219 and 221): the assembly message becomes "';' is not used in assembly. Write one instruction per line, and comments with //", so its fix is reported as a `suggestion` (its code stays `E0703`); every example in `examples/atari/` gets `default target atari`, and every example in `examples/c64/` that uses C64 hardware gets `default target c64` (those that build everywhere stay without it).
- **An error at a whole declaration covers its name** (question 220), not the declaration's first line, so the editor underlines the name.
- **`grousy lsp`** (spec 13): JSON-RPC over stdio on `System.Text.Json`, no new NuGet package. It checks and never compiles (lexer, parser, checker; no code generation): errors and warnings as you type (a check about 300 ms after the last change), hover, go to definition, signature help and the document outline; the program a module belongs to and the target, as spec 13 says; answers from the last version that checked when the text does not.
- **The VS Code extension** in `editors/vscode/`: a TextMate grammar, a client on `vscode-languageclient` (npm; decision 2026-12-10), the settings `grousy.target` and `grousy.path`, and the status-bar menu of targets. The release workflow builds its `.vsix` and attaches it to the release; the README says how to install it. Not published to the Marketplace.
- Tests: the server in C#, driven by JSON-RPC messages as an editor sends them (open, change, hover, definition, signature help, outline), on programs of one and several modules, a module no main file imports, a platform folder, and text that does not compile. The extension's own code is small enough to check by hand in VS Code (the review session does it once).

Done when: the server's tests pass on all four platforms; in VS Code, Galaxy Stars' and smashy smashy's ports show errors as you type, hover with types, values and doc comments, and go to definition across modules and into `lib/`; the release workflow attaches the `.vsix`; the guide has a chapter section on the editor; benchmarks and `SkillTests` unchanged.

#### M28c: Completion, the cheap version

- **Completion** (spec 13): names in scope, `module.` and `struct.field` after a simple name, from the last version that checked and the tokens before the cursor, with no parsing of the half-written statement. Each item shows its type or signature and its doc comment's first line.

Done when: tests in C# for each case above, and for the cases that offer nothing (`enemies[i].`, inside `asm`); it answers within 100 ms on Galaxy Stars' largest module (measured in the commit message); the guide's editor section covers it.

### NES `bcd` performance (small, after M28c)

Decision 2026-12-07 (the developer's). `lib/nes/bcd.grousy` gives the same results as decimal mode, but an add of a 3-byte counter takes 267-303 cycles against the C64's 88, and `wide.dec32` 9,781-10,007 against 6,558-6,725 (guide 5.5). Every byte goes through a `jsr` to a shared step, which spends 12 cycles on the call and saves the carry with `php` / `plp`. Make the routines faster with the same results: inline the step in each routine's loop, keep the carry in the flag where the step allows it, and look at a table for the digit correction. Tests over every pair of byte values, and the existing tests against C# and the C64's decimal mode, on all four machines; the NES column of guide 5.5 is measured again.

Done when: every `bcd` routine on the NES is faster than today's (cycles before and after in the commit message and the guide), the results are unchanged on every input the tests cover, and the other machines' `bcd` and the benchmarks are unchanged.

### Galaxy Stars' score on `bcd` (small, after the NES `bcd` performance item)

Decision 2026-12-08 (question 213). Galaxy Stars' shared `score.grousy` adds BCD with `sed` in three `asm` functions, so the NES build has its own copy in plain Grousy (`src/nes/score.grousy`, kept in step by a test). Move the shared module onto the `bcd` library, as smashy smashy's is, and remove the NES copy. Its C64, Atari and Apple II builds change, so `compare.py`'s numbers are measured again.

Done when: one `score.grousy` for all four machines, using `bcd`; Galaxy Stars' known results unchanged on every machine; the new sizes and cycles in its README and `gaps.md`.

### `bcd` returns the wrap (small, after Galaxy Stars' score on `bcd`)

Decision 2026-12-12 (the developer's). `bcd.add`, `sub`, `add_byte`, `sub_byte`, `inc` and `dec` return `-> bool using carry`, true when the counter wrapped (spec 10.1): the adds the carry out of the top byte, the subtractions the borrow (the 6502's carry inverted).

- **Both library versions:** `lib/bcd.grousy` (decimal mode) and `lib/nes/bcd.grousy` (tables). An early exit when the carry or borrow stops (`add_byte`, `inc`, ...) returns false.
- **Tests on every target,** against C#: each function at the values where it wraps and next to them (99...9 + 1, 0 - 1, 99 + 99 in the top byte, a carry or borrow that runs through every byte), for 1-4 bytes; and the existing tests' results unchanged.
- **Galaxy Stars' score** (`validation/all/galaxy-stars/src/score.grousy`): `add_once` and `raise_next` test `bcd.add`'s result instead of calling `bcd.less`; a score event measured again with `grousy bench` on the C64 and the NES (231 and 319 cycles today; about 140 expected on the C64), and `compare.py` run again. Smashy smashy's score is looked at the same way where it compares after an add.
- **Measured:** the guide 5.5 table's figures for the six functions on both columns (the subtractions grow by a few cycles on the C64), given in `docs/status.md` for the spec session to put in the guide.

Done when: the six functions return the wrap on all four machines (tests); Galaxy Stars' known results unchanged and its score event's new cycles in its README and `gaps.md`; the benchmarks and `SkillTests` rewritten if they move, with the totals in the commit message.

### The library's doc comments, the rest (small, after M28c)

Decision 2026-12-12 (the developer's). M28a gave every library module a `//!` comment and every public function a `///` comment, and `DocCommentTests.The_library_uses_doc_comments` checks those only. The library's other public names have none, so hover shows no text for them: about 150 top-level constants, variables, `data` tables and structs (most in `c64.grousy`, `atari.grousy` and `nes.grousy`, the rest in `sprites`, `scroll`, each platform's `io` and `text_digits`, `wide`, `float` and `math`), and the fields of the structs, the chip registers (`vic.border`) above all. Many have a plain trailing comment (`const SCREEN = $0400  // 40 x 25 screen codes`), which becomes a `///` line above the name.

- **At the start, from question 223** (decisions 2026-12-12): top-level order is free (spec 2.2): imports, the `memory` block, the `default` lines and declarations in any order; only a `module` header stays the first line. E0620 ('import' must be at the top) is no longer made; E0622 is only a second memory block (its text no longer gives a place); codes are never reused. Tests: imports after functions, the memory block last, the `default` lines first, a module's `//!` comment after them, and a module header not on the first line (still an error).
- Groups of related names, such as the 16 colour constants on each machine, get a line each (decision 2026-12-12): spec 2's rule, that a doc comment documents the declaration directly after it, stays.
- The test checks every public `const`, `var`, `data`, `struct`, struct field and `encoding` in `lib/`, as it checks functions.

Done when: programs with their top-level items in any order build as before (tests); the extended test passes on every library module; hover shows the text for a constant, a variable and a register field on each of the four machines (`LspServerTests`); benchmarks and `SkillTests` unchanged.

### The library's doc comments, parameters and results (small, after the library's doc comments, the rest)

Decision 2026-12-12 (the developer's). Every public function in `src/lib/` (every kind, `asm fn`s and ROM routines included) gets an `@param` for each named parameter, register parameters included, and `@returns` when it returns something; today 196 of 235 lack one (363 parameters, 112 results). The text says what the value means and its units or range where that helps (a count of bytes, a row 0-24, true on failure); the register is in the signature already. Wording follows the function's description; no change to the description itself unless it repeats what the tags now say.

- **What the comments say:** `CLAUDE.md`'s rule for library doc comments: a `bool` says what true means; an `asm fn` also says what it changes that its signature does not show (memory it writes, the decimal flag, interrupts, zero page it uses); no tag only repeats its parameter's name or register.
- **The test, first:** `DocCommentTests.The_library_uses_doc_comments` checks the tags on every public function of every kind (`fn`, `inline fn`, `asm fn`, ROM routines declared with `@ $addr`, `part`, `const fn`, overlay interfaces), from the checker's symbols, over every module under `src/lib/` and its platform folders, built for each platform whose modules it reads; a parameter with no name is skipped. It fails with the whole list of what is missing (module, function, parameter or result), not the first one, and also on a tag with empty text or text that is only the parameter's name. Written and run before any comment is added: `docs/status.md` gives the counts it found (about 196 functions, 363 parameters and 112 results; a different count is explained) and then 0.
- **Hover:** `LspServerTests` shows a parameter's `@param` text for a register parameter of an `asm fn` and for a parameter of a plain `fn`, and an `@returns`, on each of the four machines.
- **The review** reads every changed comment against its function's body (an `asm` body above all: the registers and memory it reads and writes, what a `bool` result is true for) and lists each wrong or vague one as must-fix.

Done when: the test's counts before and after are in `docs/status.md`, and it passes on every library module; the hover test passes; no doc comment warnings in a build of the library; the review found no wrong or vague comment; benchmarks and `SkillTests` unchanged.

### Timing loop page checks (small, after the library's parameters and results)

Decision 2026-12-12 (question 230). Smashy smashy's and Galaxy Stars' Apple II `input.read_stick` assume a loop pass of `STICK_LOOP` cycles, taken from the listing, which holds only while the loop's taken branch does not cross a page. A test for each game (`ValidationTests`) builds the Apple II game, finds `read_stick`'s loop in the listing and fails, when its branch crosses a page, with a message naming the function and saying that the pass is then one cycle longer than `STICK_LOOP`. No language, library or code generator change; smashy smashy's `add_points` stays as it is.

Done when: both tests pass on today's builds, and fail with that message on a build where the loop is moved across a page (checked once, e.g. with padding before it, not committed); benchmarks and `SkillTests` unchanged.

### Architecture review: SOLID (done; review session, before the platform packages design)

Decision 2026-12-13. No language change and no code change: a review session reads the C# solution (`Grousy.Cpu`, `Grousy.Compiler`, `Grousy.Cli`, the language server and the tools) on `main`, not a branch, and writes `docs/reviews/architecture-solid.md`. It follows this brief instead of its usual branch checks. It comes before the platform packages design because P1 is the largest restructuring on the roadmap, and its findings about platforms, output formats and machines feed that design.

**Scope, by where change is coming** (the developer's: a solution-wide change would reach far and change most tests):

- **The front door is examined, and changes only on its own.** The tests reach the compiler only through `GrousyCompiler.Compile` (about 300 calls) and `GrousyCompiler.Check` (about 20), the result object they read (bytes, listing, labels, report, diagnostics) and the harness's `Run` and `TestTarget`; none of the 188 test files constructs the checker, code generator, parser, optimizer, allocator or memory layout. The review looks at this API too: members that are too many, ill-defined, or expose internals, and what tests or the language server work around. Its findings there are recommendations: a change to the front door is decided by the spec session and built in its own milestone, with the tests' changes made mechanically and nothing else in that milestone. The cleanup itself keeps the front door as it is (new overloads that take a dependency, with the old calls unchanged, are allowed), so it changes no test beyond rule 2's setup.
- **Tier 1, in depth: the platform boundary**, what P1, the cartridges and the 65C02 will change: `Platform.cs`, `Cartridge.cs`, `CharEncoding.cs`, `LabelFormat.cs`, `Apple2Rom.cs`; `Output/`; the `grousy run` machines in `Tools/` (`Machine`, `C64Machine`, `AtariMachine`, `Apple2Machine`, `NesMachine`, `NesBus`, `TextScreen`, `OverlayDisk`, `StartState`); `Grousy.Cpu`'s bus and memory interface; `Semantics/MemoryLayout.cs`; and every place in the checker, the code generator, the tools or the language server that asks which platform, board or format it is on. The review lists what adding a platform, a board, an output format or a CPU variant touches today. These findings go to the platform packages design.
- **Tier 2, normal depth: the pipeline's edges:** the driver (`GrousyCompiler.*`: how it creates and wires the stages, and whether it is the one place that does), the tools (`Runner`, `Bench`, `JsonOutput`, `Diagnostics`, `IndexChecker`, `LineTable`, the CLI), the language server (`Server/`), and seams for tests (files, the console, the clock, the transport, and what the harness works around).
- **Tier 3, a light pass: the core** (parser, checker, compile-time interpreter, allocator, optimizer, code generator, about 17,000 lines). Only a class that mixes unrelated jobs, static or global state, and one large context passed everywhere. No new structure for how the passes walk the tree: most of the code and the most risk to code shapes, for the least gain.
- **C# only** (the developer's). No Grousy code changes: the standard library, the examples, the validation games and the programs inside tests stay as they are, and SOLID is never a goal for the language or for code written in it. A language for 6502 machines is shaped by the machines (spec 1, the design rules), not by object-oriented design. The unchanged Grousy code is also what rule 1's comparison builds.
- **Out of scope as well:** the test projects (except as users of the seams), the VS Code extension, the scripts, and speed tuning that is not a structural finding.
- **At most about 25 findings**, ranked, with a short "fine as it is" note for each tier.

**SOLID as a guide, not a rule** (the developer's): a principle is applied where it makes the code easier to change and to read, never at the cost of speed or of a reader following one feature through more indirection. What each principle means here:

- **Single responsibility:** a class has one reason to change. Partial files are not separate classes (`Checker` in 14 files is one class). A long `switch` over syntax nodes is not a finding; it is how compilers are written (`CLAUDE.md` allows it). A finding is a class that mixes unrelated jobs, e.g. code generation that also decides memory layout or formats the report.
- **Open/closed:** adding a platform, output format, board, CPU variant or warning should not mean editing branches in several places. A finding is a test or `switch` on a platform, format or board outside one place. A new language feature touching the parser, checker and code generator is normal and not a finding.
- **Liskov substitution:** a subtype keeps its base's promises. Mostly the AST, the symbols and `grousy run`'s machines: an override that throws "not supported", or callers that check the concrete type.
- **Interface segregation:** a class does not depend on members it does not use, e.g. one large context passed everywhere, or a platform description every consumer sees whole.
- **Dependency inversion:** the core (checker, allocator, code generator) does not depend on concrete outputs, machines, files or the console. A finding is a `new` of a concrete platform, output or machine class deep in the pipeline, or static state.

**Limits on the review itself:**

- **It changes no code and commits only its report.** It may build and run things to check a finding (a temporary worktree, removed afterwards), but no experiment, script or tool is committed.
- **Every finding has evidence:** files and lines, and counts where it claims a spread ("the platform is tested by name in 9 places in 6 files"), not an impression. A finding it cannot show is left out.
- **No rewrites:** a finding proposes a change that can be made in steps, each keeping the outputs identical (rule 1), not a new design for a whole area. A larger idea goes in a short closing section for the spec session, outside the ranked findings.
- **It does not reopen language or spec decisions**, and does not ask for behaviour changes. Behaviour it doubts goes in the report as a question for the spec session, apart from the findings.

**Limits on every finding:**

- **IoC kept simple, if there is any:** dependencies are passed explicitly, through constructors or parameters, and wired by hand in plain code in one place (the driver, `GrousyCompiler`, and the CLI and language server that call it), so a reader sees in code what is created and what uses it. No container library (no new NuGet dependency), no reflection-based or general-purpose container written here, no service locator.
- **Looking up an extension by name is not dependency inversion; it is open/closed's extension point, and stays.** The target (`--target`, `default target`), and after P1 and the cartridges the packages, boards, output formats and emulator profiles, are chosen by name from what is installed or built in; the language server dispatches requests by method name. Such registries are fine, ideally resolved once where the name arrives (the driver, the CLI, the server) and the result passed on. What the brief rules out is the other thing: a class fetching its own collaborators from a global or static registry. One large context passed everywhere for any class to pull from counts as that, and is reported under interface segregation.
- **Interfaces where they pay:** at a seam that tests use to put in a fake (files, the console, the clock, a machine or a platform in `grousy run`, the language server's transport), even with one real implementation, or where a second implementation is on the roadmap (platform packages, the 65C02, cartridges, a second emulator profile). Fakes may use Moq (approved by the developer, 2026-12-13): in the test projects only, never in `src/`, at version 4.20.2 or later (4.20.0 shipped SponsorLink, which sent a hash of the developer's git email at build time; later versions removed it), pinned to an exact version. Moq is allowed, not required: the coding session uses it only where it is simpler than a hand-written fake, and does not add it at all if no test needs it. No factories, wrappers or abstract base classes added only to satisfy a principle.
- **No change that slows the compiler or the emulator:** a finding that touches the emulator's instruction loop, the allocator, the optimizer or the code generator's hot paths says so, and is held to rule 4's measurements and threshold when it is built.
- **Each finding** gives where it is, the principle, what changes, the benefit in concrete terms ("a new output format touches one class instead of four"), the cost (lines moved, risk, readability), and a recommendation: do it, fold it into P1, or leave it. Findings are ranked by benefit against lines moved. Things that are fine as they are may be said briefly, so the review is not only a list of changes.

**Rules for every change made from the findings** (the cleanup milestone, and P1's work on them):

1. **Behaviour stays the same, checked by a comparison written first.** Before the first refactoring commit, a script (in `tests/tools/`) builds every example and every validation game for each of its targets and keeps every output: the binary, the listing, the label files and the report; it also runs a corpus of programs with errors through `grousy --json`. After each commit the script runs again and the outputs must be identical. A difference is a behaviour change, even a harmless-looking one.
2. **Tests follow the structure, not the other way round.** A test's setup may change where a class moved or now takes its dependencies through its constructor; no assertion or expected value changes, and the test count stays the same. `BenchmarkTests` and `SkillTests` do not move.
3. **A behaviour change is never part of a refactoring commit.** A bug or doubtful behaviour found while refactoring goes to `docs/status.md` as a question for the spec session. If the spec session approves a change, it is made in its own commit with its own test, and the comparison lists it as an expected difference.
4. **Speed is measured, with a threshold.** Before and after a milestone (and after a commit that touches the emulator's instruction loop, the allocator, the optimizer or the code generator): the median compile time of the largest builds (Galaxy Stars and smashy smashy, every target) over 20 runs, and the emulator's instructions per second on a long `grousy run`. More than 5% slower on either: the change is reverted, or the finding is dropped. The figures go in the commit message and `docs/status.md`.
5. **Decisions above the class level are the spec session's.** A new project or assembly, a change to `Grousy.Compiler`'s public API used by the CLI and the language server, or to the CLI's switches, output files or messages, is recommended by the review and decided by the spec session before it is built.
6. **`CLAUDE.md`'s conventions still apply:** methods about 100 lines at most, files about 1,000, partial files `Class.Area.cs`. Splitting a class into many small files to look SOLID is not the aim; a reader should find a feature in fewer places, not more.
7. **Only findings ranked "do it" with a concrete benefit are built.** The rest are left, with the review's reason kept in the report.

**After the review:** the spec session sorts the findings. Those about platforms, output formats, boards and machines go to the platform packages design; the rest become a cleanup milestone under the rules above, one finding a commit, on a branch while no other branch is open (as "Cleanup: split the large classes" was; unlike that item, code may be renamed and changed, not only moved, as long as rule 1's outputs stay identical).

Done when: `docs/reviews/architecture-solid.md` is on `main` with the findings ranked, each with its recommendation, and the spec session has sorted them.

Done: the review is on `main` (15 findings), and the spec session sorted them on 2026-12-13 (decisions.md): findings 1-4, 8's first step and 12 are the cleanup below; 13 is the front-door milestone after it; 5-11 and 14 are inputs to the platform packages design and are built in P1 (5 also in the cartridges); 15 is left.

### Cleanup: architecture findings (next, before the front-door milestone)

Decision 2026-12-13. No language change. The cleanup the architecture review's brief describes, under its rules 1-7 (above): the comparison script first, one finding a commit, on a branch from `main` while no other branch is open. Each finding as `docs/reviews/architecture-solid.md` describes it:

1. **Finding 1:** one `Platform.Default`, used by `Check`, `CompileHere` and the language server's `Workspace`.
2. **Finding 2:** `MemoryLayout` holds the platform's volatile areas, and its `IsVolatile` answers for both; the three call sites ask it alone.
3. **Finding 3:** one step loop in `src/` (in `Tools/`, beside `Runner`), with the hooks the harness needs (traps before a stand-in, a stop condition, a wrapped bus, a bus that raises IRQs and NMIs); `Runner.Run`, the harness's `Run` and `Library` become set-ups around it. It touches the emulator's instruction loop: rule 4's measurements before and after this commit, and the per-step hooks are plain null checks.
4. **Finding 4, the small form:** `SourceFiles` gets the reads it lacks (bytes, the name as on disk, a folder's subfolders, whether a folder exists), the checker reads `include_bytes` through it, and the driver creates it in one place. No new `Compile` or `Check` overload: finding 13's options record is where a caller will pass it. The comparison's `--json` corpus includes E0363, E0594 and E0596.
5. **Finding 8, its first step only:** the table from platform name to `grousy run` machine moves into `Machine.For`, so that `Platform` no longer references `Tools`. The rest of finding 8 is the design's.
6. **Finding 12, last:** every type in `Grousy.Compiler` becomes internal except the front door: `GrousyCompiler` (with `DefaultLibraryDirectory`), `CompileResult`, `CheckResult`, `CompileError`, `Platform`, `Cli` (`Cli.Run`) and `LanguageServer` (`LanguageServer.Run`), and the types their public members name. The tests keep seeing internals through `InternalsVisibleTo`. A type that must stay public beyond this list goes to `docs/status.md` as a question for the spec session (rule 5), not public by default.

Done when: the six changes are on `main`, each in its own commit; rule 1's comparison shows identical outputs after every commit; the test count, every assertion, `BenchmarkTests` and `SkillTests` are unchanged; rule 4's figures (before and after the milestone, and around finding 3's commit) are in `docs/status.md` and within 5%; and a review confirms that no behaviour changed.

### Front door: one options record (after the cleanup, before the platform packages design)

Decision 2026-12-13 (architecture review finding 13). No language change. `GrousyCompiler.Compile` and `Check` take one options record instead of their optional parameters (today 8 and 7, in different sets): platform, paths, limits, warnings, optimizer, and the files (`SourceFiles`, finding 4). Members that apply to one of the two are still in the one record. The tests' calls (about 300 `Compile`, about 20 `Check`), the CLI, the language server and the tools change mechanically to the record, and nothing else changes in this milestone. The record's member names, and any helper the tests use to build it, are the coding session's choice; the old signatures are removed, not kept beside it. Rules 1-7 of the review's brief apply, except rule 2's "setup only": here the tests' calls are the change, but no assertion or expected value changes.

Done when: `Compile` and `Check` take the record and no other optional parameter; rule 1's comparison shows identical outputs; the test count, every assertion, `BenchmarkTests` and `SkillTests` are unchanged; and a review confirms the diff is the signature change and its call sites only.

### Platform packages: design (spec session, after the front-door milestone; its open items settled while Project files is built, before P1)

Decision 2026-11-21. A spec session settles a published interface for platforms, so that other developers can add 6502 targets without changing the compiler, and so that the four built-in platforms use it too. After R6 a platform is its description and its library, but the description, its output format and its `grousy run` machine are C# inside the compiler (`Platform.cs`, `Output/`, `Tools/*Machine.cs`, `NesBus.cs`), and `Platform.All` is fixed when the compiler is built. Notes from the spec session of 2026-11-21, a starting point, not decisions:

- **A platform package is a folder** (e.g. `platforms/vic20/`): a description file (JSON; no new NuGet package), its library `.grousy` files, and its startup code in Grousy or `asm`. The description holds what `Platform` holds today: memory map, zero page, volatile areas, load address, header, encoding, CPU variant, its default emulator profile (below), the idle input values, and the text screen's address, size, characters and row addresses. A package may extend another (`c128` extends `c64`: its library searched first, then the other's), which answers M30's library question.
- **Output formats** are chosen from the built-in set (`.prg` with or without a BASIC line, `.xex`, raw, iNES, ProDOS `.system`); to settle: whether a header template (load address, length, run address as fields) covers the formats a new target needs.
- **`grousy run`'s stand-ins as 6502 code**: a package supplies a small fake ROM, in Grousy or `asm`, at the ROM routines' addresses, run by the built-in CPU like the program. What 6502 code cannot do (read one of the build's files, stop the run, report an error) goes through a few host calls, fixed and published (e.g. a `jsr` to a reserved address with a service number in A). The description file and the host calls are the published interface, with a version number; a package names the version it was written for.
- **Hardware that is more than memory** (the NES PPU behind `$2006`/`$2007`, its vblank and NMI timing, a raster counter, timers): to settle whether simple devices can be declared as data, and whether the rest needs a .NET plugin (a DLL in a plug-in folder) with a published C# interface. A DLL tier is added only if a target needs it; its costs: a public API kept stable across releases, and plug-in code running inside the compiler and the language server.
- **Emulator profiles, separate from platforms**: the machine and the emulator are different things (a C64 program is the same bytes in VICE, Hoxs64 or Denise). A profile is a small data file: the emulator's name, the platforms it runs, a label-line template (e.g. `al C:{addr} .{name}`), a launch command template (`{file}`, `{labels}`, `{model}`), the file it wants (`.prg` or `.d64`; `.po`, `.dsk` or `.woz`), and optionally how to run a check (stop after N frames or cycles, save a screenshot, read the exit code). A platform names a default profile; `--emulator <name>` chooses another and writes that emulator's label file. Changes question 138 (label writers named by the platform). The scripts in `tests/tools/` become the profiles for VICE, Altirra, AppleWin and Mesen. To settle: whether a check's automation can be data or needs a script; whether a profile can also send a program to real hardware (an Ultimate 64, a flash cartridge).
- **Cartridges** (decision 2026-12-13): the interface must describe the C64's and the Atari's cartridges as spec 12.2 settles them, built after P1 (Cartridges 1 and 2): a board's ROM areas and bank areas, its image format (`.crt` with CHIP packets, `.car` with a header and checksum), its startup code (the C64's `CBM80` header and KERNAL setup, the Atari's header at `$BFFA`), per-bank bytes the compiler owns (the Magic Desk header, the AtariMax stub, as `mmc1`'s), the bank register for `grousy run`, and errors that depend on the board (`program` lines, the Atari's `io`). The NES's boards move into its package the same way.
- **Inputs from the architecture review** (`docs/reviews/architecture-solid.md`, sorted 2026-12-13), each to be answered by the design and built in P1: finding 5 (a board as one object: its options, startup steps and stubs, file layout and bank register model; also the cartridges'), 6 (the installed platforms passed from the CLI and the language server through the driver; `Platform.All` goes), 7 (one class for the library and platform folder layout), 8 (the rest: `Platform` split by its readers, a description with no code in it), 9 (a label's place as a record that a profile's label template renders), 10 (a machine's inputs as an object, its chips through one typed accessor), 11 (the compile help built from the platform's format and profile) and 14 (what a run needs grouped in one member of `CompileResult`, with finding 10). Also the review's two notes: the tests' chips (`C64Chips`, `FakeVic`, `AtariChips`, `NesChips`, `Apple2Chips`) as evidence for which devices data can declare, and a board today as about one third data and two thirds behaviour.
- **Questions to research:** which 6502 targets users want (VIC-20, PET, Plus/4, Oric, BBC Micro, Atari 7800, KIM-1, homebrew boards such as Neo6502 and the Foenix F256) and what each needs beyond the data tier; how the CLI, `--json`, the help, the skill and the guide find and list installed packages.

**Settled on 2026-12-14** (decisions.md, "Platform packages: the description and `grousy run`"):

- **Three tiers.** Static facts are data; behaviour the compiler can run itself is Grousy or `asm`; a C# plug-in (a DLL in the package) only where neither can do the job: a file writer for a new format, or `grousy run`'s devices. A plug-in is loaded by the build's output step, `grousy run` and the test harness, never by the checks or the language server, so editing code never loads a package's C#. A package's DLL is trusted code that runs when you build; the guide says so, and the CLI's list of installed packages shows which carry one. Of the built-in platforms only the NES needs devices (the PPU, controllers, MMC1).
- **`platform.json`**, read with comments allowed (no new NuGet package), addresses and bytes as strings holding a Grousy number literal (decimal, `$` hex or `0b` binary; decision 2026-12-16), with a published JSON schema and an interface version. It holds: name, title, help text, CPU, load address, header bytes, zero page, program and variable areas, volatile and ROM areas, encoding, file format, boards, default emulator profile, startup file; and a run section: memory at start, idle input, the text screen (address, size, row addresses, the encoding of its screen codes), how the file loads (the image, or the file at an address), frame timing, the ROM routines and the text console they print to (below), the plug-in, and the help's text on what is not modelled. Out of `Platform`: the label format (to the profile), the machine's name (to the run section), `PrefixModule` (gone: the program calls `io.set_prefix()`, decision 2026-12-15), `CartridgesPlanned` (gone).
- **The platform's map is a `memory` object** (8.4; decision 2026-12-14, "Project files", which replaced the `memory`-block lines settled earlier the same day): fields per kind, `"program": ["$0801..=$9FFF"]`, `"rom": ["$A000..=$BFFF"]`, named kinds as objects from name to range; in `platform.json` a range is two number literals. `rom` (ROM as the machine starts) and `ram` (the NES's variable RAM) are kinds only a platform's map may use; in a build they are errors, as `chr` is off the NES. The compiler's default areas never use a `rom` area. A build's `program`, `regions`, `reserved` or `overlays` range may cover one: the program switches the ROM out itself (`c64.kernal_off()`, `$01`), and the compiler does not check that it does, as with banks (14.1). This keeps a loader that uses the KERNAL and loads overlays or a separately built binary (12.3) under BASIC or the KERNAL. `grousy run` treats a `rom` area as ROM except where the build placed code or data (its overlays included), as today. A platform's `volatile` area stays volatile whatever a build declares over it.
- **Variants inside one `platform.json`**: a variant lists only what differs from the base (the PET's ROM versions, the VIC-20's expansions, PAL and NTSC timing, the Apple II+, IIe and IIgs). How a build names one was settled on 2026-12-15 (decisions.md, "platform variants"; accepted to be judged in use, after P1's sample package): variants in groups (`"variants": { "memory": { "unexpanded": {...}, "8k": {...} }, "video": { "pal": {...}, "ntsc": {...} } }`), each group's first entry the base, changing nothing; a variant's field replaces the base's whole, `memory` and `run` member by member; two chosen variants that change the same field are an error in the package, found when it is read; a variant sets module parameters of the platform's library modules (`"parameters": { "c64": { "LINE_CYCLES": 65 } }`), which a program's import cannot set. A build names at most one per group: `"variants": [ "8k", "ntsc" ]`. Variants are for differences fixed at build time; what a program can detect at run time stays a run-time check. P1 builds the mechanism and the sample package (the VIC-20: memory expansions and PAL/NTSC) uses it; the four built-in platforms get no variants in P1.
- **`extends` inherits the library only** (the package's folder searched first, then the parent's); every description is complete in itself, its variants aside.
- **Encodings:** `"encoding"` names a built-in one or one declared in the package's library (spec 2.1).
- **Formats are C# file writers against one published, versioned interface.** A writer receives one record with what a file needs (the image and its segments, the run address, the banks in the board's order, CHR, the board and its options, the file's name) and returns the file's bytes. The writers this codebase provides (`.prg`, `.xex`, raw, ProDOS `.system`, iNES, then `.crt` and `.car`) are a project of their own, built and released with the compiler and loaded through the same interface as another developer's, so the suite exercises it. `platform.json` names a writer and the extension: `"file": { "writer": "prg", "extension": ".prg" }`, and `"plain"` for overlays and binaries when they differ (the Apple II's `.bin`). A package ships a DLL only for a format this codebase does not provide (or for devices); most targets reuse `.prg` or raw. One file per writer: disk images are the emulator profiles' tools. Size errors that depend on the board are the writer's. To check in P1: loading plug-ins in the trimmed published compiler.
- **`grousy run`'s ROM routines are named routines from a library** (decisions 2026-12-15, "ROM routines as data, the rest in C#" and "a library of named ROM routines", which replaced the fake ROM in Grousy or `asm` settled on 2026-12-14). `platform.json`'s run section maps each ROM address to a routine by name, with settings: `"$FFD2": { "routine": "print" }`, `"$FFE4": { "routine": "return", "set": { "A": "$00", "C": 0 } }`, `"$FFD5": { "routine": "cbm.load" }`. When the CPU reaches the address, `grousy run` runs the routine instead of 6502 code there, then returns as an `rts` would; the address holds nothing. **The core library** is C#, built and released with the compiler and loaded through the same published interface as another developer's plug-in (as the file writers): `print` (to the text console, which the run section describes with the cursor's bytes and the codes for a new line and a clear screen, and to the run's output), `return` (registers and flags set, and with `write` bytes in memory, as the routine leaves them), `stop` (with a message), and the four machines' file protocols, written once each: `cbm.setnam`, `cbm.setlfs`, `cbm.load` (any Commodore KERNAL), `atari.cio` (which prints too), `prodos.mli`. **A package's plug-in may add routines**, named with its plug-in's name (`oric.cload`); a routine gets the CPU, memory, the build's files and the run's output, and may stop the run. A routine name that neither provides is an error in the package, found when it is read. A ROM address with no routine stops the run. No host calls and no reserved opcode. **Routines take no cycles**, as today, so runs give the same results. So the C64, Atari and Apple II packages are data and Grousy only; the NES's carries its devices.
- **Bank registers** as data in two forms: a write to a range selects the bank written, under a mask (UxROM, Magic Desk's `$DE00`); an access to address A+n selects bank n (AtariMax's `$D500-$D57F`). Others (MMC1's serial register) are the plug-in's.
- **A project file** (decision 2026-12-14, "Project files"; spec 12.4): `grousy.json` holds a program's builds, each a target, a variant, a main file, its `memory` map and `cartridge`, an output name, warnings and a description; `grousy grousy.json` builds them all. The `memory` block and `default target` leave the language. Built in the milestone "Project files", before P1.
- **Boards** (decision 2026-12-15, "boards in platform.json"): a board is an object in `platform.json`'s `boards`: `title`; `rom` (the resident program's ROM, filled in order); `banks` (`area`, one or a list of windows, and `max`; question 245); `ram` (the board's RAM); `module` (the library module with `select`); `options` in groups, like platform variants, each setting module parameters and the file writer's settings, and `required` (groups a build must choose from); `startup` (a Grousy or `asm` file in the package that replaces the platform's startup file); `eachBank` (`first` or `last` N bytes of every bank, from a file); `file` (a named writer and its settings: mapper, `.crt` and `.car` types); `run` (a bank register in one of the two data forms, or a named device: `nes.mmc1`); `rules` (`needsMain`, and `forbid` for imports and map kinds, each with the reason the message gives); `vectors` (`default`, and `required`, the vectors the program's image must set; question 245). Startup and per-bank files are source delivered in the package, like its library: the same code for a board and its options. They read the build's description (options, variant, map) as module parameters, and facts the layout decides (the resident program's place and length, moved areas, banks used) as names of a `build` module that only `asm` operands in a package's startup and per-bank files may use, resolved as labels are; P1 settles the list from what the built-in startups read today. Settled by question 241 (decision 2026-12-20): a startup file's `asm fn reset()` comes first and ends with `jmp build.setup` or `jmp build.setup_values`; the names are `build.start`, `build.setup`, `build.setup_values`, `build.bank_count` and `build.move_areas`; a per-bank file is assembled once and copied, naming only its own labels and `build.start`; vectors in ROM are `data`, reset the startup file's, NMI and IRQ the program's, and the compiler fills an unset one with the board's default (question 243); the iNES layout moves into the `ines` writer; bank models are the two data forms or a named model through `IPlugin.BankModels`. A build may name its own startup file in `grousy.json` (spec 12.4).
- **A guide to platform packages** (decision 2026-12-15, the developer's): a detailed guide chapter, written by the spec session while P1 is built and finished before its sample package, on every part of a package: `platform.json` field by field (memory, run section, ROM routines, variants, boards with every field, startup and per-bank files, `build` names, a build's own startup, file writers), the plug-in interface (routines, devices, writers), the published versions, and a walk through one built-in package (the NES, which uses every part) and the sample package. P1's sample package is written from it alone. Written on 2026-12-20 (question 246): [`docs/guide/15-platform-packages.md`](guide/15-platform-packages.md). It gives the decided forms of `vectors.required` and `banks` as a list, which P1 builds ("Bank windows and the reset vector"); its last section, the sample package, stays a plan until the package is written, then gets the walk through.
- **Label formats, not emulator profiles** (decision 2026-12-15, "label files as data; no emulator profiles"): a label format is a small JSON file (extension, header lines, a line template with `{addr}`, `{name}`, and for machines whose emulator names a byte by its place in the image, `{place}` with a prefix per kind of memory, `{offset}`, and a rule for characters the emulator's names cannot hold); the built-in formats (VICE, MADS for Altirra, AppleWin, Mesen) ship as such files, and a package may bring its own; a format may give a file name per kind of memory (`files`, with `{image}` and `{bank}`; decision 2026-12-16, question 238 (h)), so FCEUX's file per bank is data too; a format a template cannot express is a named C# writer, built only when one needs it. Where each label is (the NES's PRG ROM offset, CHR, the board's RAM) is the platform's and the board's to say, as a record the template renders (architecture review finding 9). `platform.json` names its default format; `--labels <name>` writes another. No emulator profiles, no launch, no checks or disk steps in the interface.
- **Installing packages** (decision 2026-12-15, "installing platform packages"; spec 12.4, 13): built-in packages next to the compiler (reserved names, never uninstalled), installed ones in the user's data folder (`GROUSY_HOME` overrides it), project ones from `grousy.json`'s `platforms`; `grousy platform install`, `uninstall` and `list` (`--json`); install checks the package first; `platform.json` has the package's `version`.
- **Still open:** the plug-in interface's members (P1 settles them with the code; data routines first); which targets users want and what each needs beyond the data tier (the research question), and P1's sample package.

### Project files (done; after the front-door milestone, before P1)

Decision 2026-12-14, "Project files"; it starts before the platform packages design's open items are settled (decision 2026-12-14, "Project files before the rest of the platform packages design"). Spec 2.2, 8.4, 8.5, 12.2, 12.3, 12.4, 13 (the language server's target). The build's description moves out of the source into `grousy.json`.

- **The project file** as spec 12.4 gives it: `$schema` with its version, `description`, `default`, `warnings`, and `builds` (`target`, `main`, `variant` once a platform has variants, `memory`, `cartridge`, `output`, `warnings`, `description`); comments allowed, read with `System.Text.Json` (no new NuGet package); unknown fields are errors. The JSON schema is published in the repository (where it is served from is the developer's choice; the compiler never fetches it).
- **The `memory` object** (8.4), its ranges' constant expressions resolved at the main file's top level, errors at their place in the project file. Its reader is the one P1's `platform.json` uses.
- **The CLI:** `grousy grousy.json [build...]`, `--target` with a project, `grousy file.grousy` finding its project, a heading with the build's name and description per build, `--json`'s list of results; `grousy run` and `--check` with a project.
- **Removed from the language:** the `memory` block, its `cartridge` line and `default target`, with their words, grammar and errors (guide 13). A source that still has one gets an error that says to move it to the project file, with the build's JSON for it in the message's fix where it fits.
- **The language server** (spec 13): reads the nearest project and offers its builds in the target menu; watches `grousy.json` and checks the open files again when it changes; reports the project file's errors in it; hover, go to definition and completion for placement names after `@`. Go to Implementations, and hover's "Also in" line, for names in modules that platform folders replace (spec 13).
- **The harness** compiles a source with a build description as well as a source alone; the about 40 test files with a `memory` block, and the tests of `default target`, move to it. Tests: every field, each error, a project with several builds, the build found from a file, constants from modules in ranges (the 12.3 player and host as two builds of one project).
- **Programs:** the examples' and validation programs' `memory` blocks and `default target` lines move to project files: one `grousy.json` per example folder listing its programs as builds, one per validation program. `compare-outputs.ps1` (the architecture brief's rule 1) builds through them.
- **The guide and the skill** show project files where they showed `memory` blocks and `default target`.

Done when: the `memory` block and `default target` are gone from the parser and the guide; every program builds from its project file with the same bytes as before (rule 1's comparison, through the projects); the suite passes on all four platforms; `BenchmarkTests` and `SkillTests` are unchanged except where they show a `memory` block, rewritten as a project.

### Build folders and project defaults (done; small, after Project files; before P1)

Decision 2026-12-15, "project files: a folder per build, and defaults for the builds". Spec 12.3 (the interface module), 12.4.

- **Build folders:** each build writes its files into `build/<build name>/` in the project file's folder; the folder is created when missing. The error for two builds writing the same files goes; a new error for two builds writing the same interface module (`name_api.grousy`, still written next to the main file). A file built without a project writes next to itself, as before. `--json`'s `files` and the CLI's output name the new paths.
- **Defaults:** `target`, `main`, `output` and `warnings` at the top of the project (and `variants` once P1 reads it), overridden by a build's own; a build with no `target` or `main` after that is an error at the build that says to give one there or at the top. The schema (`schema/project-1.json`) gains the top-level fields. The language server's hover on a build shows its values with the defaults applied, and a file that is a build's main file through the default is found as one (CLI, `grousy bench`, language server).
- **Programs:** the examples' and validation programs' project files use the defaults where they repeat (`main` and `output` in the games, `target` in single-machine example folders), and drop `"output": "main-<target>"` for a project-level name (`"output": "smashy"`, `"output": "galaxy"`). One line, `build/`, in `.gitignore`; the READMEs, `compare-outputs.ps1` and the tests that read output paths follow.
- **The skill** shows the defaults where its project files repeat a field, and the build folder where it names an output file.

Done when: every program builds from its project file with the same bytes as before (rule 1's comparison, outputs compared by build rather than by path); each new error has a test; the suite passes on all four platforms; `BenchmarkTests` unchanged; `SkillTests` unchanged except where the skill shows a project file or an output path.

### The schema's conditional rules (done; small, after Build folders and project defaults; its platform rules replaced by the next milestone)

Decision 2026-12-15, "the schema states the format's rules" (question 234 (f)). Spec 12.4 (`$schema`).

- **`schema/project-1.json`** states every rule of the file's shape that JSON Schema (draft 2020-12) can express, with `if`/`then` where a rule depends on another field: a build's `target` and `main` are required unless the top gives them; a `cartridge` is required on a build whose target, its own or the top's, is `nes`. The coding session lists any other rule of the reader that the schema could state and does not yet, and adds it; rules it cannot state (build names that differ only in case, a `default` that names no build, a main file that exists) stay with the compiler.
- **Tests:** `ProjectSchemaTests` checks, for each conditional rule, a project the schema accepts and one it rejects, and that the compiler agrees with the schema on each.

Done when: the schema rejects each case the compiler rejects for these rules and accepts the programs' project files; the suite passes.

### The schema's format and hints (small, next, after the schema's conditional rules; before the emulators skill)

Decision 2026-12-15, "the schema states the format, platforms give hints" (question 235). Spec 12.4 (`$schema`).

- **`schema/project-1.json`** keeps the format's rules (fields, types, patterns, unknown fields, `builds` not empty, `target` and `main` required unless the top gives them, a cartridge's `board` required) and drops every platform fact from its validation: the `target` enum becomes a string with a name pattern; `nesBuild`, `otherBuild` and the board `if`/`then`s go; `board` and `options` become strings (`options` an array of them, no count); `banks` and `chr` lose `maxProperties`; `variant` becomes a string.
- **Hints:** `examples` on `target` (`c64`, `atari`, `apple2`, `nes`), `board` (every board the compiler knows, across platforms) and `options` (every option), one flat list each. The tests' `JsonSchema` validator accepts `examples` as an annotation.
- **Tests:** `ProjectSchemaTests` keeps a case per format rule (schema and compiler agree). Each platform case (a cartridge on the C64, none on the NES, an unknown board or option, banks on `nrom`, CHR on `uxrom`, two bank areas, `variant`) is accepted by the schema and rejected by the compiler with its code. `The_schemas_boards_and_options_are_the_platforms` becomes a check that every board and option the platforms have is in the hints, and that the schema's validation keywords name no target, board or option.

Done when: the schema validates no platform fact, its hints list every built-in target, board and option, the repository's project files still pass, and the suite passes.

### The emulators skill (small, after the schema's format and hints; before P1)

Decision 2026-12-15, "an emulators skill". The emulator instructions in `CLAUDE.md` (this repository's only) and the `grousy` skill's machine pages (published, but leaning on `tests/tools/` scripts and `C:\` paths that the release does not ship) become one published skill.

- **`.claude/skills/grousy-emulators/`**: `SKILL.md` (when to use it: run a Grousy program in an emulator, debug it with its labels, take a screenshot to check it; the build folder's paths; which page for which machine) and a page per emulator, `vice.md`, `altirra.md`, `applewin.md`, `mesen.md`, each with: starting it with the image and its labels on Windows, macOS and Linux; machine models (PAL/NTSC, 800 and 800XL, IIe and II+); the labels in its debugger (breakpoints and watches by name); an automated screenshot-and-stop for agents; what the machine needs beyond the image (the ProDOS boot disk with CiderPress II's `cp2`, overlay files on a disk or a host folder); known pitfalls (Git Bash rewriting `/` switches, Altirra copies sharing their `.ini`, AppleWin's empty slot 0).
- **Scripts in the skill's folder**, moved from `tests/tools/` (`altirra-shot.ps1`, `applewin-shot.ps1`, `apple2-disk.ps1`, `mesen-shot.ps1`), PowerShell 7, with no install paths in them (found on `PATH`, or given); the window captures are Windows-only and the pages say so. The tests call them from the skill's folder, so the published scripts are the tested ones.
- **No install paths in the skill**: it says to find the emulator on `PATH` or ask the user. Nothing in it depends on a file the release does not ship.
- **The `grousy` skill's pages** (`SKILL.md`, `atari.md`, `apple2.md`, `nes.md`) link to the new skill instead of naming `tests/tools/` or `C:\` paths. The plugin (`.claude-plugin/`) and the release download carry the new skill.
- **Tests:** `SkillTests` (or a new test) checks that every script and page the skill names exists and that the skill names no `tests/` path or drive letter; the `GROUSY_REAL` checks pass through the moved scripts.

Done when: the skill is in the plugin and the release download; an agent outside this repository can follow it for each machine (checked from a folder with only the release unpacked: each page's start and screenshot commands run against an example); the `GROUSY_REAL` checks pass; `SkillTests` unchanged except where pages moved. After the merge the spec session trims `CLAUDE.md`'s emulator section to an "on this machine" block (install paths, `.ini` files, the OS images not registered yet) that points to the skill.

### P1: Platform packages

Decision 2026-11-21. After the design session, before the 65C02 analysis and M29. The four built-in platforms become packages first ("eat our own dogfood"): the C64, Atari, Apple II and NES descriptions, startup code, stand-ins and libraries move into `platforms/<name>/` and are loaded the same way as a package from another developer, with no list of platforms in the compiler. The four emulators' label formats (VICE, MADS for Altirra, AppleWin, Mesen) become data files (decision 2026-12-15, "label files as data; no emulator profiles"); the `GROUSY_REAL` checks stay test code. The X16 (M29) and the C128 (M30) are then built as packages.

Installing packages as spec 13 gives it (decision 2026-12-15, "installing platform packages"): `grousy platform install`, `uninstall` and `list`, the three places, `GROUSY_HOME`, `platform.json`'s `version`, and `platforms` in `grousy.json` (the schema gains the field). A package's name follows the rule for platform names (spec 12.4, question 236): install and `platforms` reject one that does not, each with a test. Install's library check compiles each module for a build of the package; once boards are data, a package whose every program is a cartridge (a NES-like package) passes it, with a test (question 238 (f)). The sample package is installed with `grousy platform install` in its tests, into a temporary `GROUSY_HOME`, and also built as a project package.

**The repository's Grousy code leaves `src/`** (decision 2026-12-15, "the library leaves `src/`"), so `src/` holds only the C# projects. First, a commit that only moves `src/lib/` to a top-level `lib/` with `git mv` (the portable modules and the MIT-0 `LICENSE`), with the csproj's copy step, the tests and `Checker.Warnings`' comment following it, and `compare-outputs.ps1` showing the same outputs (rule 1); then the platform folders move on to `platforms/<name>/` with the rest of P1. The root `LICENSE` and the MIT-0 `LICENSE` name `lib/` and `platforms/`, since the platforms' libraries are compiled into programs as the standard library is and stay MIT-0, and the release's copies carry the same text. `README.md` names the new folders (its layout, the library paragraph and the license link) and lists `skills/grousy-emulators/` in the download (question 237 (e)). The language server checks a module being edited in a package folder (`platforms/<name>/`, or a project's package named in `platforms`) against that folder's files, as it does today for a file in `lib/<platform>/`, with a test for each.

**Startup files** (decision 2026-12-20, question 241; spec 12.2, "Startup files"): the NES's and the Apple II's startups, and MMC1's per-bank stub, become source files in their packages on that interface, and a build's `startup` field (spec 12.4; the schema gains it) replaces the board's or platform's file, with tests: a build's own file used before the board's and the platform's, an unknown `build` name, a per-bank file that names a name that differs per bank, and a C64 build with its own startup. Vectors in ROM as question 243 settles them (decision 2026-12-20): the startup and per-bank files set reset with `data`, `build.nmi` and `build.irq` go, and the compiler fills an unset vector with the board's `vectors.default`, with tests (a startup file's reset `data`, an unset NMI, an overlap of the file's and the program's `data`). The `jmp build.setup` at the end of the NES's and the Apple II's startups (3 bytes, 3 cycles at reset), and the Apple II's reset through `apple2.exit` (up to 22 more bytes, question 244 (a)), are stated exceptions to the same bytes; the C64's and the Atari's outputs do not change. `rules.selectOnlyInMain` is a board rule, and `cartridgeRequired` goes (question 242).

The Apple II's prefix code becomes `io.set_prefix()`, which the program calls (decision 2026-12-15, "the program sets the Apple II's prefix"); its validation programs that read files call it, and the outputs of Apple II programs that import `io` are the stated exception to the same bytes.

**Bank windows and the reset vector** (decision 2026-12-20, questions 240 and 245): the NES boards' `vectors` gain `"required": ["reset"]`, and E0925 becomes the general check that every required vector is set, with the board's name in its text; `banks` takes one area or a list, and the schema says so; `BankStart` passes the windows, and `NesBus` copies each window's size instead of a 16 KB constant; `IFileWriter.BankCount` answers in banks of the board's size and the `ines` writer packs them into its 16 KB and 8 KB units, so the compiler keeps no iNES unit. Tests: a board with two windows of different sizes, through a data form, selects and copies each (a test package, not a built-in board); a startup file with no reset `data` gives the board's message. The NES's outputs do not change.

Done when: the four platforms load as packages through the published interface only, with no platform-specific C# left in the compiler except what the design session puts in a plug-in tier; the whole suite passes on all four platforms (`GROUSY_TARGET`), and `grousy run` gives the same results; the four label formats load as data and give the same label files, and a second format for one platform works through `--labels`: FCEUX's `.nl` files for the NES, a file per PRG bank and one for RAM, as a data file (`labels/fceux.json`, decision 2026-12-16), checked by loading it in FCEUX with an NROM and a banked program; a build's own startup file works through `grousy.json`; the benchmarks and `SkillTests` are unchanged; a sample package for a target not built in (chosen by the design session) is written from the guide alone and passes the portable suite, and its plug-in runs in the trimmed published compiler (question 240 (d)), with builds for two of its variants that differ in their map and in a parameter the program reads (decision 2026-12-15, "platform variants"); the guide documents the interface and its version, and what version 1 does not model (banks on a second bus, interrupts from a board or from devices, RAM banks, bus conflicts); `src/` holds no Grousy source, and the language server checks a package folder's modules against its own files.

### P1 follow-up: a parent's module parameters, `base` variants, `platform verify` (small, after P1, before message stages)

Decisions 2026-12-20, questions 247 (f) and 248 (g), "platform verify"; spec 12.4 (`variants`), 13 ("Platform packages").

- **`base`:** a variant names another variant of its group as its `base` and gives only what differs. A cycle and a base in another group are errors in the package, each with a test. The check that two groups do not change the same field runs on the resolved variants. The sample package's `16k` and `24k` use `"base": "8k"`, and its builds' outputs do not change.
- **`grousy platform verify [name]`:** install's checks run again on installed packages, with `--json` and exit code 1 when one fails. Tests: a package that passes, one whose library no longer checks (installed, then changed in its folder), and an unknown name.
- **A parent's module parameters:** a variant, or a board's option, of a package that `extends` another can set the parameters of the parent's modules (`"parameters": { "vic20": { ... } }` in a package that extends `vic20`); E0898 stays for a module that neither the package nor a parent has. The search order is the module search order: the package's own folder, then each parent's.

Done when: a test package that extends the sample package sets a parameter of `vic20` from a variant, and a program reads it; E0898 still has its test for an unknown module; the sample package uses `base` with the same outputs; `platform verify` has its tests. After the merge the spec session updates guide 15.8 (`base`, and "the default variant" for a group's first variant, which the guide calls "the base" today) and the guide's `platform` commands.

### P1 follow-up 2: a title for every variant, parameter values checked (small, after the P1 follow-up, before bytes in `asm`)

Decisions 2026-12-21, questions 249 (a) and (d); spec 12.4 (`variants`), 13 ("Platform packages").

- **`title` is required in every variant**, with or without a `base`: a missing one is an error in the package at the variant's place, and `title` is in the `required` list of the variants in `schema/platform-1.json`.
- **Tests:** a variant with no title; one with a `base` that has a title and none of its own; the default variant with none; the schema refuses each. Test packages whose variants lack a title gain one.
- **Install and `verify` check a parameter's value against its type**, for what a variant or a board's option gives a module of the package or of a parent: an error at the value in `platform.json`. Tests: 300 for a `u8` from a variant and from a board's option, a parent's module, a number for a `bool`, and the largest value of the type accepted.

Done when: the tests above pass, and the sample package and its builds' outputs do not change.

### Bytes in `asm` (small, after the P1 follow-up 2, before message stages)

Decision 2026-12-20, "bytes in `asm`"; spec 9 ("Bytes lines"), 14 item 13. `.byte` and `.word` lines in `asm` blocks, `asm fn` and startup files: the operands spec 9 gives, no cycles, skipped by the analysis of what a block uses, and in the listing with their bytes.

- **Errors**, each with a test: an operand out of range or of the wrong kind (`#` on an operand, a string, a whole address in `.byte`); a bytes line after an instruction that falls through, and first in a block; a `jmp`, `jsr` or branch to a label that a bytes line follows; `.byte` or `.word` as a label name.
- **Tests:** each operand form, checked byte for byte in memory; a `jsr` to a test routine that reads its inline bytes and returns past them, with the registers after it as the analysis says; a table after `rts` read with `lda .table,x`; an `asm fn` ending in bytes after `jsr` (gets the `rts`) and after `rts` (does not); an `inline asm fn` with bytes, inlined twice.
- **The Apple II:** the startup's close-and-quit routine on reset makes its MLI calls with inline bytes instead of going through `apple2.exit`, and `apple2.exit` does the same, so a program that does not call `apple2.mli` no longer includes it (up to 22 bytes back, question 244 (a)). `apple2.mli` keeps its self-modifying code, since its command is known only at run time. The Apple II's outputs are the stated exception to the same bytes; benchmarks and `SkillTests` rewritten if they move, with the old and new totals. Checked in AppleWin: a program that returns to ProDOS through `apple2.exit`, and reset during a program.

Done when: the errors and tests above pass on every platform (the Apple II's in its own tests); the Apple II's quit and reset work in AppleWin; after the merge the spec session adds bytes lines to the guide's assembly chapter and the grammar (chapter 13).

### Message stages (small, after P1, before the guide proofreading)

Decisions 2026-12-20, "message stages", and 2026-12-21, question 252; spec 13. Each message's definition gets its stage (`syntax`, `check`, `compile-time`, `layout`, `platform`, `write`, `command`, `project`); `grousy --json` reports it as `"stage"`, after the existing fields, and `codes.md` gains a column. A test fails on a message with no stage. Codes are not renumbered. If a message fits no stage, the coding session asks the spec session rather than adding one.

Done when: every message has a stage, in `--json` and `codes.md`; the `--json` tests check the field for one message of each stage; `SkillTests` rewritten where the skill shows `--json` output.

### Benchmark comparison as a dated snapshot (small, after P1, before the guide proofreading)

Decision 2026-12-17, "the benchmark comparison as a dated snapshot". `ComparisonTests` writes `tests/benchmarks/comparison.md`; the report it generates gains:

- **A header with the date of the run and each tool's version and options** (64tass, Prog8, cc65, llvm-mos, and the Grousy commit), read from the tools where they report it.
- **One neutral line:** the other compilers have their own goals, and the numbers are from the versions named.
- **A section "What these numbers are"**, before "How the numbers are taken": Claude wrote the assembly versions (M8, 2026-11-02), and no experienced 6502 programmer has reviewed them; M17 and M18 tuned the optimizer against these nine programs, so the Grousy-to-assembly figure measures a known target; the tasks are nine small ones chosen for the suite; the numbers come from Grousy's emulator, from `main` to its `rts`, without startup code or the machines' DMA. V2 measures against assembly that people wrote.

Also in this milestone, a test only (decision 2026-12-22, question 251 (c)): `jmp ($10FF)`, with the vector's address as a number, compiles with no error or warning and gives `6C FF 10`.

Done when: `GROUSY_COMPARE=1 dotnet test` writes the report with the header, the line and the section, the refreshed `comparison.md` is committed, and the `jmp ($10FF)` test passes.

### Guide proofreading (spec session, after P1, before V2)

Decision 2026-12-15, "the guide's project files now, a proofreading pass after P1". The guide was rewritten for project files right after that milestone, before Build folders and project defaults, the emulators skill and P1, each of which changes what the guide shows. One pass after P1 reads the whole guide against the compiler as built:

- **Build folders and defaults:** output paths under `build/<build name>/` (1.3, 1.4, the examples' commands, 3.3-3.5's file names), project files that use the top-level defaults where they repeat a field (1.2, 2.11, 14.1), and the error for two builds writing one interface module (3.3).
- **The emulators skill:** 1.4's commands and `tests/tools/` paths point to the `grousy-emulators` skill.
- **The library's place in the repository:** 1.4 and 5 say "source in `src/lib/`"; after P1 the source is in `lib/` and `platforms/<name>/` (decision 2026-12-15, "the library leaves `src/`").
- **P1:** platform packages, variants (`variants` in a build), boards in `platform.json`, label formats and `--labels`, `io.set_prefix()` on the Apple II (chapter 8), and anything the four machines' chapters say about the compiler that is now the package's.
- **Chapter 15 gains what P1 found** (questions 247 (b) and (e)): the interface members `DeviceStart.BankWindows`, `IDevices.BankAt(address)` and `BankStart.BanksOf(window)`; that the code starts right after `header`, so a variant that moves `load` gives its own `header`; the types of `IRun`'s registers and memory (bytes); how to run one of several builds of a file (`grousy run grousy.json expanded`); and that a program's main file must not be beside the package's folder (spec 2.2).
- **Every example and command** in the guide checked against the compiler: each JSON block and program builds, and each output shown is what the compiler gives.

Progress: the index and chapters 1-5, then 6-9, then 10-14, on 2026-12-22; chapter 15 the same day, with a walk through the sample package (15.16).

Done when: the guide describes the compiler as built after P1, with no stale path, field or syntax; the spec session commits the corrections, and reports to the coding session anything in the compiler that disagrees with the spec.

### The guide in the release (small, before the next release; may go before V2)

Decision 2026-12-22, "the guide ships in the release". A coding session's: `.github/workflows/release.yml`, and a script beside it if the step needs one.

- **The zip gains `docs/guide/` and `docs/logo.svg`**, copied from the repository as they are but for the links.
- **Links:** in the zip's copies of the guide and `README.md`, a relative link (an image included) to a file or folder that the zip does not hold at that path becomes `https://github.com/revlayle/grousy/blob/<tag>/<path>` (`tree` for a folder), with its `#section` kept. A run by hand has no tag and uses the commit. Links inside the guide, and those from `README.md` to the guide, the logo and `LICENSE`, stay relative.
- **The check:** the job's step that tries the unpacked zip also tests that `docs/guide/README.md` is there and that every relative link in the guide and `README.md` names a file or folder in the zip, and fails with the file and the link.
- **The release notes** of the next release say that the guide is in the download.

Done when: the workflow run by hand makes the four machines' zips with the guide, the link check passes on each, and it fails when a link is broken on purpose (tried once, not committed).

### The schemas' address (small, before Cartridges 1; independent of V2)

Decision 2026-12-23, "the schemas' address". Spec 12.4. The files name `https://grousy.dev/schema/`, a domain that does not exist, so VS Code gives no completion or checks for them.

- **The address:** every `$schema` in `examples/`, `validation/`, `platforms/` and `labels/`, the compiler's message E0835 (and the skill's `codes.md`), and the tests name `https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/<name>-<version>.json`. The spec and the guide already do. Release notes and reviews stay as written.
- **`schema/labels-1.json`:** the label formats name it and it was never written. It states the format of guide 15.10, as the other two schemas do for theirs, and a test checks every file in `labels/` against it.
- **The VS Code extension carries `project-1.json`** and matches it to `grousy.json` (`jsonValidation`), copied from `schema/` when the extension is built, so there is one source. VS Code uses it only for a file without `$schema`, which always comes first. `platform.json` is not matched: other tools use that name.

Done when: no file outside `docs/` names `grousy.dev/schema` (the spec and the guide are done); a test fails when a `$schema` address in the repository names a file that `schema/` does not have; and in VS Code a `grousy.json` without `$schema` gets completion with the network off, and one with the address gets it after the domain is trusted.

### V2 fixes 1: code shapes and routines that never return (next, before V2's Atari batch)

Decision 2026-12-23, "V2's first gaps". A coding milestone like "V1 fixes 4", here, not in `../grousy-wild`: each fix measured over the benchmarks before and after, with the totals in its commit message. The tests are this repository's own and hold nothing from V2's programs; neither do the commit messages or `docs/status.md` (no program names, no numbers from them).

Language and library:

- **`-> never`** (spec 6.6, 13): on routines at a fixed address and `asm fn`; `never` a word only after `->`. `atari.exit()` and `apple2.exit()` declare it. A binary's `name_api.grousy` writes it for an exported `asm fn` that has it. The language server and its hover show it.
- **`c64.set_kernal_irq_fast`, `kernal_irq_end`, `kernal_irq_next`, `warm_start`** (spec 10.1), and an example beside `examples/c64/kernal_irq.grousy`: two raster handlers that install each other and go on to the KERNAL's work, with no `asm`.
- **`mem.fill` keeps its value in A** in its whole-page loop: 11 cycles a byte, not 13.
- **An unknown label format version is an error** (question 253), with its own code, naming both versions.

Code shapes (each a spec 11 row marked "From V2 fixes 1"):

- **A 16-bit term whose low byte is 0** in `+`, `-`, `|` and `^`.
- **Bits moved from one variable to the next**, `a << k | b >> (n - k)` and its mirror, 8 and 16 bits.
- **Trees of 16-bit bitwise operators**, a byte at a time.
- **`x += y` then `if x < y`** as the carry, and the chain into `z += w`.
- **`inx` / `iny` for the next element** of an array or pointer.
- **A call in last place as `jmp`.** Check `grousy run`'s profile and its reports by function, which may count on `jsr` and `rts` pairs, and `c64.stable()`.
- **A signed `i8` compare with a constant.**
- **A constant pointer indexed** as an array at that address.
- **Clearing an array in zero page at startup** with a loop (`sta a-1,x`) where that is shorter than one `sta` a byte (no spec row: startup code).

A prototype of four shapes is in the private repository, `../grousy-wild`, as `code-shapes.patch` (bits moved, bitwise trees, the carry, the next element); it is for measuring and may guide the work, but is not merged as it is.

The skill: the new library routines, `-> never`, and short notes on `noinit` for arrays that need no clearing, register parameters, loops that count down, a loop of one's own for whole pages, going back to BASIC, and `data` in a module that nothing names being left out.

**Tests:** each shape against C# at edge values, with the destination the same as each source, both operand orders, and the cases that must keep the old code (`volatile`, a call in the expression, `x += x` then `if x < x`, an index still needed). The bit moves: every k for 8 and 16 bits, all 65,536 pairs for 8 bits. The signed compare: all 256 values against every constant. The index: 254 and 255, which wrap. `-> never`: a `jmp` in the listing from `main`, an `if`, a loop with `using X` and an `interrupt fn`; no `return` needed after it; the unreachable warning; each error (a value used, a compiled `fn`, an `inline fn`, `keeps`); `never` as an ordinary name elsewhere. Optimized against plain (R1's comparison) covers the shapes.

Done when: each item has its tests and matches its spec text; the benchmark baseline and the skill's outputs are rewritten with each change that moves them; the validation programs give their known results, with `GROUSY_REAL=1` too, and one whose known result depends on its timing is looked at, not just rewritten; the new example runs in VICE with BASIC's cursor blinking. After the merge: V2's C64 programs are measured again in `../grousy-wild` (a session there), and the spec session updates the guide (2, 6, 10, 11, 13, and the README's or guide's figures if they moved).

### V2 fixes 2: wider shapes and the Atari's vertical blank (done 2026-12-23)

Decision 2026-12-23, "V2's second gaps". A coding milestone like "V2 fixes 1", with its rules: each fix measured over the benchmarks before and after, with the totals in its commit message, and nothing from V2's private programs in tests, commits or `docs/status.md`. In this order:

Library and docs:

- **`atari.set_vbi_fast`, `set_vbi_immediate_fast`, `vbi_end`, `vbi_next`** (spec 10.1, 12.2), and an example beside `examples/atari/dli.grousy` with no `asm`: an immediate handler that goes on to the OS's work. Check in Altirra on PAL and NTSC that the handler, its locals and the OS's clock work.
- **`c64.irq_vector`** (spec 10.1), used by `examples/c64/basic_split.grousy`'s handlers.
- **`text_digits(SCREEN_CODES = true)`** on the Atari (spec 10): `text`, `wide`, `bcd` and `float` in screen codes; without it, the same bytes as today.
- **The skill:** a variable at a fixed address is not zeroed (`SKILL.md`, `language.md`); `random`'s reads at least 8 cycles apart (`atari.md`, and the `///` comment in `atari.grousy`); `DL_JMP` is a blank line; `atari_screen"..."`; a display list of several modes as `data` from a `struct` of its parts; `inline` for a function with one caller; a pointer local, not a cast to a pointer in place.
- **The test harness** (`Harness/AtariChips.cs`) against Altirra: the line that a `DL_JMP` takes, `WSYNC` letting the CPU go at cycle 105, and `NMIST` as the OS leaves it for the vertical blank's handler.

Compiler (spec 3.4 and the spec 11 rows marked "From V2 fixes 2"):

- **A constant pointer plus a constant**, in code, in an argument and in a `const`; `addr(x) + constant` in code.
- **`inc` / `dec` for a byte at a known address.**
- **The carry shape for array elements and fields.**
- **Moved bits of a 16-bit and an 8-bit value.**
- **A fill loop's value loaded once.** If `mem.fill` in plain Grousy then gives its assembly's code, make it plain.
- **A and the carry past a branch.** One mechanism in the optimizer, not a pattern for each example.
- **The small ones:** an index loaded into Y or X from a table; no `jmp` to the next instruction (check `grousy run`'s profile, which counts a `jmp` to a function's start as a call); a result in A stored in a temporary and loaded again before a `jmp` to a routine that never returns.
- **The report's loops that cross a page** (spec 13), also in `--json`.
- **An `inline fn` that uses the variable behind its pointer** (spec 6.2), last. Measure `inline` forms of `wide.inc24`, `inc32` and `add32`, and of `mem.copy` and `text.put` for up to 256 bytes, and put the numbers in `docs/status.md` for the spec session; add none to the library.

**Tests:** each shape against C# at edge values, seen failing or seen in the listing first; the cases that must keep the old code: `volatile` values and memory through a pointer, `x` and `y` in the same array, an index that the statements change, a label reached from two places, a loop whose body calls a function or changes the value, a pointer parameter that the body assigns. Constant addresses across a page and at `$FFFF`. For the inlined pointer: arrays, `linear` arrays, structs, 16-bit values, a variable shared with a handler, and the same variable given for two parameters.

Done when: each item has its tests and matches its spec text; the benchmark baseline and the skill's outputs are rewritten with each change that moves them; the validation programs give their known results, with `GROUSY_REAL=1` too, and one that follows its timing is looked at, not just rewritten; the new example runs in Altirra. After the merge the spec session updates the guide (2, 5, 6, 7, 11 and its figures).

### Release 0.4.5 (done 2026-12-24)

Decisions 2026-12-23, "A volatile word shifted by 8, question 254, and release 0.4.5", and 2026-12-24, "Question 255, the `_fast` functions of `wide`, and two errors for 0.4.5". A small coding milestone.

- **The volatile shift** (spec 4): an operation that shifts a `volatile` 16-bit value by 8 or more reads both bytes once, low byte first. All forms: `>>` and `<<`, by 8 and by 9 to 15; stored, combined (`u + (w << 8)`, `u | (w << 8)`), compared, narrowed (`(w >> 8) as u8`), moved bits (`u << 8 | w >> 8`), `w >>= 8`; a declared variable, a variable shared by two roots, an array element, a struct field, a constant pointer and an ordinary pointer. `w.lo`, `w.hi` and `w as u8` still read one byte.
- **`wide.inc24_fast`, `inc32_fast`, `add32_fast`** (spec 10): `inline fn`s in plain Grousy, with `///` comments; `add32_fast`'s says that its two operands must be different variables. The skill names them, and shows the one-line loop (`for i in 0..count { dst[i] = src[i] }`, a `u8` count) in place of `mem.copy` and `text.put` for up to 255 bytes at known addresses. Measure them, and correct the figures in spec 10 through `docs/status.md` if they differ.
- **Two 16-bit variables one byte apart are an error** (spec 4): `u16`, `i16` or pointers at fixed addresses that differ by 1, `volatile` or not, in the same module or in two, but not in two overlays of one area. The message names both variables and their addresses.
- **A label format with an empty name in `replace`** (`{ "": "_" }`) is an error in the format's file, not a .NET exception when the labels are written.
- **The release commit**, last, as `5cb33dd4` was for 0.4.1: the version in `src/Directory.Build.props`, `.claude-plugin/` (plugin and marketplace), and the VS Code extension; `docs/release-notes/v0.4.5.md` (what "V2 fixes 1", "V2 fixes 2" and this milestone changed, and that `never` is coloured in the editor); the README's latest release and history. The release notes and the README with the `ste-writing` skill.

**Tests:** rows for `VolatileShiftTests` with the reads in order, seen failing first; ordinary words keep their code (the listing); the benchmarks do not move. The `_fast` functions against C# at edge values (each carry, the wrap to 0), on variables in and outside zero page and through a run-time pointer, and their listing. The overlap error for each pair of types, in either order; no error for the same address, a `u8` on either byte, addresses 2 apart, or two overlays of one area. The label format's error.

Done when: the tests pass, the validation programs give their known results, and the version is 0.4.5 in every place `EditorTests` and `ReleaseTests` check. After the merge the spec session adds the `_fast` functions and the overlap error to the guide (chapters 3, 5 and 10), which ships in the release. Then the developer pushes `main` and the tag `v0.4.5`, and publishes the draft release.

### V2 fixes 3: bits tested by the carry, and register parameters (after Release 0.4.5, before V2's Apple II batch)

Decision 2026-12-24, "V2's third gaps". A coding milestone like "V2 fixes 2" (`roadmap-archive.md`), with its rules: each fix measured over the benchmarks before and after, with the totals in its commit message, and nothing from V2's private programs in tests, commits or `docs/status.md`. Spec 6.1, 6.2 and the spec 11 rows marked "From V2 fixes 3". In this order:

- **A bit shifted out, tested by the carry** (spec 11). Extend the mechanism of V2 fixes 2 that keeps what A and the carry hold past a branch: the carry of a shift is a known bit of a known value, also where two ways meet. The goal for the bit reader in the spec's row: 14 bytes and 10 cycles from `lsr bits` to the `bcc` in the usual case, not counting `next()` (as built now: 25 and 21).
- **A parameter `using X` or `using Y` that stays in its register** (spec 6.1).
- **A constant argument of an `inline fn`** (spec 6.2), built on `CodeGen.KnownPointers.cs`.
- **The small shapes:** the flags of a shift in memory; bit 7 by `bmi` / `bpl`; a `bool` from bit 0; `return flag`; `a + b + 1` and `a - b - 1`; `p += 128` and `p -= 128`; the wait loop with its value in A (`wait_frame` of each platform's modules uses it); a condition with a constant part.
- **E0193 names the function:** "The loop body calls 'step', which can change X.", at the call, with the same suggestion, and that a function that leaves X alone can say so with `keeps X`. The compiler still does not work it out by itself (spec 6.1).
- **The skill:** test the bit of the value from before the shift; `while true { ... break }` that runs once leaves a block early at no cost; what a parameter `using X` costs when the body calls something.

**Tests:** each shape against C# at edge values (every value of a byte where that is quick), seen in the listing first or seen failing. The cases that must keep the old code: `x & 1` of the new value after `x >>= 1`; a signed shift; a `volatile` variable; a call, an add or a compare between the shift and the test; a label reached with another carry; a parameter that the body assigns, or whose body calls something that does not keep X, or indexes a pointer with Y; a constant argument that wraps in the parameter's type, whose parameter is assigned or named in assembly, and a second copy with another constant; a wait loop with something in its body, and the number and order of its `volatile` reads.

Done when: each item has its tests and matches its spec text; the benchmark baseline and the skill's outputs are rewritten with each change that moves them; the validation programs give their known results, with `GROUSY_REAL=1` too, and one that follows its timing is looked at, not just rewritten. After the merge the spec session updates the guide (5, 6, 11 and its figures), and V2's Atari programs are measured again in their own repository.

### V2 fixes 4: loops, records and inline arguments (after V2 fixes 3, before C64 game kit 1)

Decisions 2026-12-24: "Fixes first: release 0.4.6 and V2 fixes 4", "The next release waits for the gap fixes", "`saves` on an `interrupt fn`" and "V2 fixes 4 closed: its questions settled" (with the reason for each gap left out). From V2's Apple II and NES programs, with the rules of "V2 fixes 3": each fix measured over the benchmarks before and after, and nothing from the private programs in tests, commits or `docs/status.md`. **The list is closed:** gaps of programs ported after this go in a later milestone. Two parts, in this order, each on its own branch with its review and merge.

#### V2 fixes 4a: messages, language and packages

**Errors, first:**

- **`[u8; _]` with `include_bytes`** (spec 4), for `data` and a global `var`. Today the message for a wrong length offers `_`, and the message for `_` then refuses it. Tests: files of 1, 255, 256 and more than 256 bytes, a missing and an empty file, and both messages.
- **No "imported but not used" for a module that puts something in the program by itself** (spec 13), such as one that has only tiles for the NES's CHR ROM. Following the message today removes the tiles from the cartridge with no error. Tests: a module with only placed `data`, and one with nothing placed, which is still warned.
- **The message for a negative constant in an unsigned type** (`d = -2` with `d: u8`) also offers the cast: "Write -2 as u8 for 254, or use a wider type", when the value fits the signed type of the same size.
- **The messages for `inline interrupt fn` and `interrupt inline fn`** (spec 6.3) say that code to copy into a handler is a plain `inline fn`: "Remove 'interrupt'".

**Language:**

- **`saves` on an `interrupt fn`** (spec 6.3, 13): `saves A, X`, `saves none`. Tests: each of the 8 sets, in the order written and in another, by what the interrupted code gets back in A, X and Y, `saves X` alone included; no change to a handler without it; a handler that calls a function, with a register promised wrongly (obeyed, no message); `return` in the middle; a handler with its own pushes and pulls; `cld` as before. The errors: on a part, on every other kind of function, with `keeps`, a register twice, a pair, a flag, an empty list, `none` with a register. The warning, and the cases that get none (a call, a `jmp` out, a call that never returns, A beside X or Y). `saves` and `none` as ordinary names.
- **`addr()` of an element with a constant index** and of its fields (spec 3.4), and the messages for the places that have no one address.
- **`changes` on a routine at a fixed address** (spec 6.6). Tests: zero page and other RAM, a routine that the program does not use (nothing is kept free), a map that puts code there, a variable placed there with `@`, zero page that no longer fits.
- **`_ = e`** (spec 5), with the read seen in the listing and in the emulator.
- **A `const fn` reads a field of a `data` table of structs** (spec 4.1).

**Packages** (spec 10.1, 12.2):

- `nes`: `vblank` an `inline fn`; `render_on` and `render_off` `inline`; `set_palette` with a `u8` count.
- `apple2`: `forget_key`, the arrow keys' names, `clear_lores` and `clear_lores_mixed` (the session checks the two ROM routines, and which registers they keep, on the II+ and the IIe); the display switches `inline`; `exit` linked only when it is used.

**Documentation, the skill:**

- `saves`, with its risk: a register that is changed and not listed comes back changed in the interrupted code, now and then and with no message; the three ways it happens unseen (spec 6.3); and to look at the listing after each change to the handler or to a function it calls.
- What a call costs a handler (`language.md` 11, `costs.md`, `nes.md`): any `jsr` counts as changing A, X and Y, so the handler saves all three and has a `cld`, and `keeps` on the function does not help; an `inline fn` or `saves` does.
- A sum that does not change in a loop goes in a local before it (`costs.md`).
- `addr(list[2].f)` with an `inline fn`, for a program's own layout of `nes.oam` (`nes.md` 5).
- Color 0 of a sprite palette and of the background palette with the same number are one byte, so a write to `$3F10` sets the screen's color (`nes.md` 3).
- Mesen (`grousy-emulators/mesen.md`): sprite memory reads 0 in bits 2 to 4 of the attributes, as on the machine, so a comparison with the buffer in RAM can fail for that alone; a screenshot taken at the end of a frame shows the frame before.

Done when: each item has its tests, seen failing first where the old compiler can show it; the examples and validation programs build and give their known results, with `GROUSY_REAL=1` too; the baseline and the skill's outputs are rewritten with each change that moves them.

#### V2 fixes 4b: code shapes

First measure V2's programs again with V2 fixes 3 and 4a, which may have closed some. The shapes are the rows of spec 11 marked "From V2 fixes 4", and spec 6.2. Smaller ones first:

- a loop with a constant step other than 1 and constant bounds
- three or more parts that need A: one temporary
- a constant added or subtracted where the carry is known
- a jump whose flags are known, as a branch; a compare whose flags are known on every way to it
- the same two values compared twice in a row, with an `else`
- a register parameter not loaded or stored while its register holds it
- a `main` that never returns, and no `rts` in a routine that never returns
- `x += 2` as an add when `x` is loaded next; the same sum twice in a row
- uses through an `inline fn`'s address parameter counted for zero page (8.2)

Then the larger ones, the last two together, since both are about what an `inline fn`'s parameter stands for:

- the place of an element, remembered in its register
- an address plus a constant as a known address, inside an `inline fn` and outside
- an argument that nothing changes, used where it is. Its conditions need tests that would fail without them: a body that assigns the variable, by name, through a pointer and in a function it calls, and a `volatile` one. Random helpers compared with the called form, as in V2 fixes 3.

Done when: every shape is in the listing tests and compared with plain code by its results; the benchmark baseline and the skill's outputs are rewritten with each change that moves them; no function of `examples/` and `validation/` gets longer or slower without its reason in `docs/status.md`; the validation programs give their known results, with `GROUSY_REAL=1` too.

**After both merges, the spec session:** the guide, with V2 fixes 3's part if that is not done yet: `saves` and its risk (2.9 and 10.6), what a call costs a handler, a sum that does not change in a loop (11), `changes`, `_ = e` and `addr()` of an element, a binary whose file starts 3 bytes before the address its host calls, and the grammar (13). V2's programs are measured again in their own repository.

### Game fixes 1: the gaps of a whole game (after the Apple II's reset, before the next release)

Decision 2026-12-25, "The gaps of a whole game (Emberline)". Found by writing a whole C64 game; one or two coding sessions. In this order:

1. **The crash with two routines at one fixed address** (`RegisterUse._routines`, keyed by address): a program with `export`, or an overlay with `implements`, that calls both `c64.load` and `io.load` gives "Internal error (ArgumentException)". A `jsr` to an address that several routines declare keeps only the registers that all of them promise to keep. Look for other tables keyed by a routine's address.
2. **Code shapes** (spec 11, the three rows marked "From "Game fixes 1""): `inc` and `dec` of a 16-bit element's high byte, an `i8` added to a 16-bit value, and two indexes in memory.
3. **`include_bytes` into a struct and a `linear` array of structs** (4.1).
4. **`excludes` on an `interrupt fn`** (6.3, 8.1).
5. **Several modules in one overlay**, `import song1 @ level1` (8.5), and the report's line for a resident module that only one overlay or bank uses (13).
6. **The skill, the grammar's words and the language server:** `language.md` and `costs.md` for each of the above; `excludes` and the names after `@` in completion and hover.

Tests: the crash with `export` and with `implements`, and what `keeps` says then; the code shapes at the edges (a signed byte of 0, 127, -1 and -128 with sums that carry and borrow; the index in X and in Y; each layout; `volatile` keeps its reads and writes); a struct from a file with 16-bit fields, a gap and an array field, read by the program and by a `const fn`, and the wrong sizes; two excluded handlers that share a private variable and frames, three handlers with one pair not excluded, and each error; an overlay of two modules on each platform with overlays, loaded over another one, with variables set again by the load and fixed `data` in both; the report's line for direct use, use through another module, and none where resident code uses the module too.

Done when: the tests pass; the baselines that move are rewritten, with the totals in the commit message; and the six programs of the gap file, as spec and decisions correct them, build and run. After the merge the spec session puts files into structs, `excludes` and its risk, and modules in one overlay in the guide (chapters 2, 3 and 10, and the grammar in 13).

### The Apple II's reset as a variant (small, before the next release)

Decision 2026-12-24, "Question 257, what the Apple II's reset does is a variant". Spec 12.2 (startup files, Apple II) and 12.4.

- **`platforms/apple2`:** a group `reset` with the variants `reset_quits` (the default) and `reset_restarts`, which sets the startup file's parameter. The parameter's own default is the one that quits.
- **Variants reach the startup file:** check that a variant's `parameters` can name the platform's startup file, as a board's option can, in the compiler, in the package checks and in the schema's text; build what is missing.
- **`startupUses` is removed:** from the compiler, the schema and the Apple II's package, with E0992 to E0994 and their tests.
- **The skill:** `apple2.md` (Ctrl-Reset) and `codes.md`. Also `language.md`, for question 262 (decision 2026-12-24): decimal arithmetic is `bcd` or a whole sum in `asm`; Grousy's operators after `sed` can give wrong results.

Tests: the startup code and what reset does with each variant, in a program that imports `io` and in one that uses neither `io` nor `apple2.exit`; `apple2.exit` named in code that is not compiled changes nothing; `reset_restarts` in a program that calls `apple2.exit`; both variants of the group in one build is an error; a build with its own `startup`.

Done when: the tests pass; the baselines and known results that move are rewritten, with the bytes given in the commit message; reset is checked in AppleWin with both variants. After the merge the spec session puts the variant in the guide's Apple II chapter, and a variant that sets a startup file's parameter in chapter 15.

### Release 0.5.0 (done 2026-12-26)

Decision 2026-12-24, "The next release waits for the gap fixes". The developer chooses when, and the version. A release commit as for 0.4.5 (`roadmap-archive.md`), after the guide has V2 fixes 3 and 4 (done 2026-12-26, with Game fixes 1 and the Apple II's reset). The release notes name the two wrong-code faults of 0.4.5 that V2 fixes 3 corrects (`docs/status.md` or its archive), with the source that shows each, and that `nes.vblank` is now an `inline fn`: it cannot be named with `jsr` or `addr()`. They also say that an overlay or bank area with the name of something in the main file, or of a module it imports, is now an error (E0268): rename the area.

### Joystick, and random numbers by position (next)

Decisions 2026-12-26, "What stays in Grousy, and the kit's name" and "`joystick`, `random.at`, and what belongs in Grousy". Spec 10.1 (`random`, `joystick`). Small: one coding session.

- **`joystick`** in `platforms/c64/`: `read1`, `read2`, `clear1`, `clear2`, and `one` and `two` with `held`, `pressed` and `released`.
- **`random.at(seed, n)`** in `lib/random.grousy`. The coding session compares a few formulas in bytes, cycles and how unrelated neighbours look, and says in `docs/status.md` why it chose one.
- **The skill:** both, with their costs; the C64 page's advice on ports.

Tests: each bit of each port, held, pressed and released over several reads; `clear` with a button down; port 1 with a key down, and port A's value after `read1`, also while joystick 2 is moved; a program that uses one port has no code or memory for the other. `random.at` against the same formula in C#, at 0, 1, 255, 256 and 65535 for both parameters; the same values in both orders, with `next8` calls between, whose sequence does not change; neighbouring `n` and seeds: each bit of the result changes about half the time, and each byte's values are spread evenly over the first 256 and 4,096 positions; on every platform.

Done when: the tests pass; the costs are in the skill and in `docs/status.md`; and `joystick` is checked in VICE on both ports, with keys held. After the merge the spec session writes the guide's part (chapter 6 and the library's), and the release notes say that a program's own module named `joystick` must be renamed for the C64.

### Cartridges 1: standard C64 and Atari cartridges (next)

Decision 2026-12-13. Spec 8.4, 12.2 (C64 and Atari, "Cartridges"), 12.3. The `cartridge` line on the C64 and the Atari, for the plain board of each: `cartridge standard`. Built after P1, as additions to the C64 and Atari platform packages through the published interface (decision 2026-12-13, "platform packages first"): the first feature added to a package after P1, so it shows whether a package can grow without a compiler change. What the interface cannot express is reported to the spec session, not worked around in the compiler.

- **Output:** a `.crt` on the C64 (type 0; EXROM and GAME for 8 or 16 KB), a `.car` on the Atari (type 1 or 2, with its checksum). The size follows from the program; more than 16 KB is an error that names the banked board.
- **Startup:** the C64's `CBM80` header and vectors, IOINIT, RAMTAS's work without its RAM test, RESTOR, CINT, `cli`, RESTORE to `$FEBC` (check the KERNAL variables RAMTAS sets against the KERNAL listing, and that `chrout`, `getin` and `c64.set_kernal_irq` work); the Atari's header at `$BFFA` with option `$04` and an init `rts`.
- **Memory:** code and `data` in ROM, variables in RAM (C64 `$0800–$7FFF`; Atari from `$0700` to `$9C1F` or `$7C1F`); `data` placed at a RAM address copied by the startup code.
- **Boards on a platform with program files** (question 248 (f)): a board field for the RAM that holds variables (today `ram` in `memory` replaces `program`, so without it a board's variables go in its ROM), and no `header` for a cartridge build (today the BASIC line makes every board's build E0715). The interface gains both before the C64's and the Atari's boards are written.
- **Errors**, each with a test: a `program` line; a variable at a fixed address in ROM; a program over 16 KB; no `main`; an overlay area; the Atari's `io` imported; an unknown board or an option (the message lists the boards).
- **`grousy run`:** ROM mapped as ROM (a store does not change it), the C64 stand-ins for IOINIT, RESTOR and CINT; the whole portable suite passes for a cartridge build where it can (a `TestTarget` setting, or a test per feature: the coding session chooses and says which).
- **Examples:** `examples/c64/cartridge.grousy` (sprites from `data` copied to RAM, text through the KERNAL) and `examples/atari/cartridge.grousy` (a display list and a character set left in ROM).
- **A test that fails on the Atari** (the review of the benchmark snapshot, 2026-12-22): `AsmTests.Jump_vectors_never_start_at_the_end_of_a_page` fails with `GROUSY_TARGET=atari`, since its 142-byte zero-page array does not fit the Atari's 128 free bytes. It gets a smaller array on that target, or the `c64` trait.
- **The examples' header comments:** `examples/c64/levels.grousy`, `examples/apple2/files.grousy` and any other that gives commands name the files next to the source; a build of the examples' project writes them in `build/<build name>/`. Correct the commands.
- **Stale text the guide proofreading found** (2026-12-22): `grousy --help` says a project's files are "written next to its main file" (they go in `build/<build name>/`), and the hi-res comment in `platforms/apple2/apple2.grousy` shows a `memory` block (the build's `"memory"` in the project file since 2026-12-14). Correct both; the source comments in `src/` that still say "memory block" may follow. The header of `examples/c64/speedcode.grousy` gives `_cycle_plain` as 66 bytes and 29,537 cycles; `grousy bench` gives 64 and 29,534.
- **The skill:** the C64 and Atari pages name `cartridge standard` and what changes (VIC-II data in RAM; no DOS on the Atari).

Done when: both examples build at 8 KB and at 16 KB (the 16 KB build with padding `data`) and run, the C64's in VICE (`-cartcrt`) and the Atari's in Altirra on an 800 with 48 KB and an 800XL, with screenshots; the images' headers are checked byte for byte against the formats in tests; each error has a test; benchmarks and `SkillTests` unchanged unless the skill's pages move. After the merge the spec session writes the cartridge sections of guide chapters 6 and 7.

### Cartridges 1 follow-up (next)

Decision 2026-12-27, "The C64's `standard` cartridge copies itself to RAM". Spec 12.2. Small: one coding session.

- **The copy:** the startup code of the C64's `standard` board copies the ROM to the RAM under it, before `build.setup`. Copy only the 8 KB of an 8 KB image if the startup file can know the size simply; otherwise always 16 KB (BASIC's ROM is then copied too, which does no harm), and say so in `docs/status.md`.
- **`c64.kernal_off()` is allowed there:** E1019 and `function` in `rules.forbid` go, from the schema too.
- **`rules.full` goes:** the compiler says what a board holds from its ROM areas, for every board, the NES's included; it names the package's boards with banks when there are any.
- **`run.startupCallsRom` goes,** the board's and the platform's: the test suite decides when a run keeps the stand-ins (for example, for any build with a startup file).
- **The skill:** `c64.md`'s cartridge section, whose advice on the KERNAL no longer holds; `packages.md` without the three fields.
- **Check:** whether the VIC-II shows graphics from the copy, in VIC bank 2 (`$8000-$BFFF`, but for `$9000-$9FFF`, where it sees the character ROM). If it does, the spec session says so in 12.2 and the guide.

Tests: the RAM under the ROM equals the ROM when `main` starts, at 8 and 16 KB; the message for a program that is too large, on each board. In VICE (`GROUSY_REAL`), at 8 and 16 KB: `kernal_off` with `set_irq`, `scroll.start()` with screens outside the ROM, `sprites.start()`, and `c64.stable()`.

Done when: the tests pass, and the four run in VICE as they do from a `.prg`. After the merge the spec session writes the cartridge sections of guide chapters 6 and 7 and the fields in chapter 15. The guide also says that a build's own startup file without the cartridge's header (`CBM80`, the Atari's at `$BFFA`) builds and does not start.

### `ultimax`: a C64 cartridge without the KERNAL (after the Cartridges 1 follow-up)

Decisions 2026-12-27. Spec 12.2 (C64, "Cartridges"). A board for `.crt` type 0 with EXROM 1 and GAME 0, designed from Commodore's seven Ultimax games. Before Cartridges 2.

- **ROM:** 8 KB at `$E000-$FFFF`, and 16 KB with `$8000-$9FFF` too when the program needs it. The two parts are not adjacent, so no table or function crosses them.
- **Vectors:** the CPU's, fixed in ROM, as on the NES.
- **Startup:** the board's own file sets up the VIC-II, the CIAs and the SID, since no KERNAL does.
- **Memory:** RAM is `$0000-$0FFF` only, the screen at `$0400` included. The KERNAL's zero page and `$0200-$03FF` are the program's.
- **Graphics in ROM:** the VIC-II sees `$F000-$FFFF` at `$3000-$3FFF`, so character sets and sprites may stay in `$F000-$FFF9`; `data` at a RAM address is copied there by the startup code, as on `standard`.
- **No KERNAL:** calling a function at an address in the KERNAL (`c64.chrout`, `c64.getin`), or importing `io`, is an error. The first needs no field in `platform.json`: the function's address is in the board's ROM.

First, two small items that do not wait for the open points below (decision 2026-12-27, question 267):

- **`addr()` of a variable at a fixed address is a known number** (spec 11): `CodeGen.AddressBytes` gives its two bytes as immediates, a struct field's and a constant offset included. The spec session tried it in a scratch copy: every compiler test it ran passed but Galaxy Stars' known result on the Apple II, whose code is 6 bytes smaller, and two `ReleaseTests` that pass in the repository (the copy was not a git repository). Not run: `SkillTests`, `OptimizerTimeTests`. Confirm that the new known result comes only from the changed timing before rewriting it.
- **`scroll` declares its screens:** `volatile var screen_a: [u8; 1024] @ SCREEN_A`, and `screen_b`, with `addr()` of them in place of `SCREEN_A as ptr u8`. Their comments say to set the parameter to an address in RAM on a cartridge. The skill's `c64.md` says that the default screens are an error there.

Tests: `addr()` of a fixed variable, a field and an offset, by value and in the listing, with two addresses that share a low byte; `scroll` with its default screens on a `standard` cartridge is E1013, and with others in RAM it builds; a program that scrolls is no larger as a `.prg` than before; a `.prg` that reaches `scroll`'s screens is an error.

Then the board. Its open points are settled for now (decision 2026-12-27, "The `ultimax` board's open points"; spec 12.2). The developer expects that they may change while the boards are built: a coding session that finds a reason to change one writes it as a question.

- **The VIC-II's address for `data` in ROM:** nothing in the library. The example computes it with constants (`(SHIP & $3FFF) / 64`, `(CHARS & $3800) >> 10`).
- **`zeropage` in a board:** a new optional field that replaces the platform's; `$02-$FF` here. Check that a variable which the compiler places in the platform's volatile areas (`$A0`, `$C5`) is not treated as volatile for it.
- **RAM for variables in two pieces,** `$0800-$0FFF` and `$0200-$03FF`: `variables` for the first and the existing `ram` for the second, whose description in the schema becomes wider than RAM on the board. Not tried: **test first** that the two work together on a machine that also runs program files. If they do not, `variables` has to take more than one range for a size: ask before changing its form.
- **Vectors:** `"vectors"` as on the NES, reset from the startup file and `ignore` for one that the program does not set.
- **`c64` declares the vectors at `$FFFA` and `$FFFE` as volatile variables,** and `kernal_off`, `set_irq`, `set_nmi` and `stable()` use them, with the same bytes and cycles as before (`irq_vector` is already the name of `$0314`). They are then E1013 on this board. E1013's fix for a CPU vector is to write it as `data`, not to move it to RAM.
- **`sprites.start()` and `scroll.start()`** are that error too, through `kernal_off`. Their comments say to install the raster code from the program's own handler, and what VIC-II registers to set. `scroll`'s screens fit at `$0400` and `$0800`.
- **`set_kernal_irq`** has no error; its comment says that it needs the KERNAL.
- **No `stable()`** on this board, and no 4 KB images.

Done when: an example with a character set and sprites left in ROM, and a raster interrupt, runs in VICE at 8 and 16 KB; `sprites.raster()` and `scroll.top()` run there from the program's own handler; each error has a test. After the merge the spec session writes the guide's part (chapter 6, and the fields in chapter 15).

### Cartridges 2: banked cartridges, `magicdesk` and `atarimax` (after `ultimax`)

Decision 2026-12-13. Spec 12.2 (C64 and Atari, "Cartridges"), 14.1. The banked board of each machine, both with no fixed bank, so they are built the same way: the resident program runs from RAM, copied by the startup code from bank 0 and the banks above the highest module bank, and modules are placed in banks 1 and up with `import m @ area[n]`.

- **`magicdesk`** (C64, `.crt` type 19): a `$8000–$9FFF` bank area, up to 128 banks, the size rounded up to a power of two; the first 9 bytes of every bank are the header; `platforms/c64/magicdesk` with `select(n)`, `rom_on()` and `rom_off()`.
- **`magicdesk`'s open points are settled** (decision 2026-12-27, "`magicdesk`'s open points"; spec 12.2): 128 banks, which VICE runs; banks with the KERNAL off through `rom_on()` and `rom_off()`, with one handler installed by both `c64.set_irq` and `c64.set_kernal_irq`; no copy of the selected bank; no check of a bank number above 127.
- **Variables under the bank area** are allowed, on both boards: `CartridgeBuild.CheckVariables` gives E1013 for a board's ROM today, and must leave out the bank windows. Check in Altirra when the RAM under an AtariMax bank can be read and written, and report it for spec 12.2.
- **Comments:** `scroll.start()` and `sprites.start()` say that their handler is for the KERNAL-off state only (`rom_on()` with their interrupt on hangs the program).
- **`atarimax`** (Atari, the 1 MB AtariMax type that selects bank 0 at power-on, its number from Altirra's list): a `$A000–$BFFF` bank area, 128 banks always; the last 16 bytes of every bank are the stub and the header, as on `mmc1`; `platforms/atari/atarimax` with `select(n)`.
- **Errors**, each with a test: bank 0 in an import; a module past its bank's room (`$8009–$9FFF`, `$A000–$BFEF`); `data` on the header or stub; the wrong board's module imported (as `uxrom` and `mmc1`); a vector into the bank area.
- **`grousy run`:** `$DE00` and `$D500–$D57F` select the bank seen in the window, through the boards' `run` data forms, which the core machine now honours (it ignored `run` until here, question 245 (c)); the windows are 8 KB (question 245); a test calls into two banks and checks memory. It does not model `$01` hiding a bank, unless that proves simple; the skill and the guide say which.
- **A VICE check of banks with the KERNAL off:** a cartridge whose main reads two banks between `rom_on()` and `rom_off()` while a raster interrupt installed both ways runs, with a variable at `$8000` written in both states and read after `rom_off()`. The spec session tried the two handlers in a `.prg` that read BASIC's ROM (200 interrupts, both states), not in a cartridge. Measure how much later the handler starts with the KERNAL on.
- **Examples:** one per machine with two modules in banks (e.g. two levels), run in VICE and Altirra; and a RESET check on the Atari (Altirra's warm reset with a module bank selected restarts the program).

Done when: both examples run in VICE and in Altirra (800 with 48 KB, 800XL) with screenshots, the Atari's after a RESET too; benchmarks and `SkillTests` unchanged unless the skill's pages move. After the merge the spec session writes the guide's bank sections for both machines.

### Release 0.6.0 (next)

Decision 2026-12-28, "Release 0.6.0, then the C64 fast loader". What `main` has since 0.5.0; no change to the compiler or the libraries. The guide is up to date. A small coding session makes the release commit, as for 0.5.0 (`e30d1f13`): the version in `src/Directory.Build.props`, `.claude-plugin/` (plugin and marketplace) and the VS Code extension; `docs/release-notes/v0.6.0.md`; and in `README.md` the latest release, the history and "Next", which still names the cartridges as future work. The release notes and the README with the `ste-writing` skill.

The release notes say what is new:

- `joystick` for the C64, and `random.at` (random numbers by position).
- Cartridges: `standard`, `ultimax` and `magicdesk` for the C64 (`.crt`), `standard` and `atarimax` for the Atari (`.car`); `grousy run` runs them.
- `addr()` of a variable at a fixed address compiles as a known number, which can make a program smaller.
- For authors of platform packages: the new fields of a board, and `build.moves` (guide chapter 15).

And under "Before you upgrade":

- `joystick`, and the boards' modules `magicdesk` (C64) and `atarimax` (Atari), are now names in the library: a program's own module with one of these names must be renamed if the library's gets in its way. Try it with a small program first, and write what really happens.
- `run.startupCallsRom` is gone from `platform.json`: a platform package that has it gets an error, and removes the line.
- `scroll` declares its two screens, so a program whose own code or data reaches them is now an error. Before, the scroller overwrote it.

Done when: the tests pass, in Release too, `GROUSY_PUBLISHED` included, and the version is 0.6.0 in every place that `EditorTests` and `ReleaseTests` check. Then the developer pushes `main`, waits for its tests on GitHub, pushes the tag `v0.6.0`, and reads and publishes the draft release. After that the game kit can release its 0.1.0, which needs `joystick` (its `docs/status.md`, "To release").
