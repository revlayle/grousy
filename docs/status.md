# Status

Owned by the coding session. Updated at the end of every coding session. Merged milestones' entries are in `docs/status-archive.md`: search it, do not read it whole.

## Current

- **Milestone:** **V2 fixes 4b: code shapes** (roadmap; decisions 2026-12-24, "V2 fixes 4 closed"; spec 5.1, 6.2, 8.2 and the rows of 11 marked "From V2 fixes 4").
- **Branch:** `v2-fixes-4b`, from `main` at `3d99177e`. Every item of the list is done, and every finding of the review and its three follow-ups is fixed, except the suggestion that waits as question 261 (c); the last follow-up found the branch ready to merge. **Ready for review** of the fixes of its last two suggestions.
- **V2's programs measured first,** with V2 fixes 3 and 4a, from their own repository (built in a copy; nothing of them is here). Closed already: the same two values compared twice with an `else`, for ordinary memory (what was left is the compare with its sides turned round, item 4 below; a value reached through a pointer is volatile and is read each time), and register parameters loaded or stored while their register holds them (looked for in 18 forms: `n << 1` is `asl a`, and what is still stored is needed after a call, a loop or a change of A).
- **Done:**
  1. **A loop with a constant step other than 1** (`StepBetweenConstants`, `StepsInRegister`): also for `i8`, and `for _` with a step, which repeats its count. Past the end of the type a step above 4 (and one of 4 where that is shorter) is tested by the add's carry, with no compare.
  2. **Three or more parts that need A** (`JoinParts`): the parts that need A run in the order written, so calls and volatile reads among them keep theirs.
  3. **What is known** (`Optimizer.Known.cs`, new; it replaces `KeepComputedIndex`). The optimizer's state has values worked out from others (`Computed`, `ElementAt`, `Plus`, `Masked`), the values that N and Z are of (`State.FlagsOf`), and Z itself (`State.Zero`), each kept past labels where every way agrees. On it: the place of an element and the same sum (`ReuseComputedValue`), the carry before an add of a constant (`AddWithKnownCarry`), and a compare of a value whose flags are known.
  4. **A compare turned round** (`ReuseTurnedCompare`): `if a == b { } else if a > b { } else { }` is one compare.
  5. **A jump whose flags are known** (`JumpsToBranches`, last; `Instr.Always`): also by a known carry. The assembler makes it a `jmp` of 3 bytes where the label is out of reach.
  6. **`x += 2` as an add** where `x` is loaded next (`AddWhereLoadedNext`).
  7. **A `main` that never returns** (`CodeGen.MainNeverReturns`): it follows the startup code, with a `jmp` where it has no room there. Not a `main` with a `return`, or with assembly that has an `rts` or uses the return address. `CompileResult.HaltAddress` is then `NeverHalts` ($10000). An `asm fn` with `-> never` gets no `rts`.
  8. **An address plus a constant** is a known address, inside an `inline fn` and outside; **an argument that nothing changes is used where it is** (`StandsFor`, `MayChange`), and its uses, and those through an address, count for the variable in zero page. A pointer given a global that nothing else reads through puts that global in zero page, as reading through it by name does. One condition is not in the spec's list: question 260.
- **Tests first, seen failing:** the new tests run on `main`'s compiler: 57 of 202 failed: 18 loops, 6 sums, 13 of what is known, 14 inline arguments, 6 of `main` and `-> never`. The conditions of item 8, with `MayChange` left out: 35 of 65 failed, every one of the 11 ways to change a byte among them. The random programs found one mistake of the new code (a table read with an index register that had changed since, taken for the same value), fixed before its commit; after that, 350 seeds of `KnownAgainTests` and 300 of `InlineVariableTests` passed (24 of each are kept).
- **Measured:** benchmarks 1,254 to 1,252 bytes, 350,780 to 350,280 cycles. Of the 68 programs in `examples/` and `validation/`, 59 changed: 983 bytes smaller in all, with 244 functions shorter or faster, and four longer.
- **Functions that got longer or slower, all of Galaxy Stars:** `demo.think` (+6 bytes) and `sprites.draw` (+10) on the Apple II, only because two variables of theirs are no longer in its few bytes of zero page: another function needs one temporary less, and the variables are placed in another order. `video.clear_screen` and `video.start_frame_irq` (+3 each) on the NES, for the read of PPUSTATUS below.
- **Programs changed:** Galaxy Stars on the NES reads PPUSTATUS before it turns the NMI on; with the shorter startup, a vblank that had already started gave an NMI at once, whose work ran past the vblank's end in the first frame. Smashy smashy on the NES turns its NMI on in the same way and was left as it is (its timing checks pass). Smashy smashy on the Apple II has 51 bytes, not 8, that only keep the joystick's loop in one page.
- **Known results that moved, looked at:** Galaxy Stars' demo on the Apple II is another moment of the same game (two sprites are some lines away, in another frame of their shapes; the rest of the result is the same). Cycle counts: `text.dec16` 2 less; `bcd.add_byte` on the C64 1 more, since its branch in place of a `jmp` crosses a page there.
- **Tests before the review:** 14,226 compiler tests passed (20 skipped; 14,049 at the start) and 51 CPU tests. With `GROUSY_TARGET` set to `atari`, `apple2` and `nes`, without the C64, validation, skill and optimizer-time tests: 13,225 on each (one new test needed a longer run on the NES, and passed then). With `GROUSY_REAL=1`: all the emulator checks passed (VICE, Altirra, AppleWin, Mesen). After those runs only the condition of question 260 was added, which changes no program of the repository. Not run: `GROUSY_PUBLISHED`, `GROUSY_COMPARE`.
- **Review fix (`docs/reviews/v2-fixes-4b.md`, finding 1): decimal mode.**
  - `FunctionSymbol.MayBeDecimal`: the program's own assembly has a `sed`, or a library's has one with no `cld` after it. It is the same for every function, since a function may be called in decimal mode; false on the NES. The optimizer's state follows D from there (`State.Decimal`): `sed` and `cld` set it, a call or a `plp` may turn it on in such a program. Where it may be on, a sum is no known value, `adc #n-1` and `x += 2` as an add are left out, and Z is not that of the sum. A program with no `sed` of its own keeps every shape: no baseline moved.
  - **Not in the review: a loop with a constant step** (item 1) had the same fault, and could hang: `for i in 0..$25 step 5` in decimal mode never ended, since its counter passes over the value that it is compared with. Where `MayBeDecimal`, these loops are built as before this branch, also `for _` with a step.
  - The older fault that the review names (Z after a decimal sum) is fixed, also where the code generator left out the compare (`if a + 1 == 0`).
  - `DecimalModeTests` (new, 53 tests), run on the code before the fix: 28 failed, among them the review's programs, the loops, and 4 of 24 random programs that turn decimal mode on and off. 400 more seeds passed after it.
  - Finding 2, a suggestion, is not done: it is question 261 (c).
- **Tests after the fix:** 14,279 compiler tests passed (20 skipped) and 51 CPU tests, on the C64. On the Atari, the Apple II and the NES only the decimal, `bcd`, `wide`, `float`, constant step and known value tests were run again (235 each). `GROUSY_REAL` was not run again.
- **Follow-up review fix (`docs/reviews/v2-fixes-4b-followup.md`, finding 1):** `StepIndex` leaves the `adc` of the next element's index where decimal mode may be on (`State.Decimal`), as `inx` is another value there. In `DecimalModeTests`, 8 new tests (four programs, and the review's seeds 7039, 7104, 7144 and 7447), run before the fix: all 8 failed. The other passes that match an `adc` were read again: they look at `State.Decimal`, or only exchange the two values of the sum. Finding 2, a suggestion, is done below.
- **Tests after the follow-up fix:** 14,287 compiler tests passed (20 skipped) and 51 CPU tests, on the C64. On the Atari, the Apple II and the NES only the decimal, known value, `bcd` and `wide` tests were run again (188 each). `GROUSY_REAL` was not run again. No baseline moved.
- **Second follow-up's suggestion (`docs/reviews/v2-fixes-4b-followup2.md`, finding 1; the same fault is on `main`):** where `MayBeDecimal`, a sum has no largest value: `CarryClearAfter` and `MaxOf` say nothing of it, so the add after it, or after a shift of it, gets its `clc`.
  - **Not in the review:** the largest value of a counter (`CounterMax`) had the same fault: `for i in 0..$82 step 5` reaches $80 in decimal mode, not $7D, so `(i << 1) + c` needs its `clc`. There the loop's end is now the limit where the step is not 1.
  - 8 new tests in `DecimalModeTests`, run before the fix: 7 failed; the eighth checks that a program with no `sed` of its own keeps the shape.
  - Left as it is, and added to question 262: an index with a constant folded into the address is a binary sum.
- **Tests after it:** 14,295 compiler tests passed (20 skipped) and 51 CPU tests, on the C64. On the Atari, the Apple II and the NES only the decimal, known value, `bcd` and `wide` tests were run again (196 each). `GROUSY_REAL` was not run again. No baseline moved.
- **Third follow-up's suggestions (`docs/reviews/v2-fixes-4b-followup3.md`, findings 1 and 2),** both only where `MayBeDecimal`:
  - Finding 1 (on `main` too): `x - v` is an `sbc` of a temporary, not `x + ~v + 1`. **Not in the review:** the same form in `-v` where v needs code, and in the high byte of `w - ((h as u16) << 8)`.
  - Finding 2: `JoinParts` leaves an add as it is grouped. **Not in the review** (on `main` too): `WithoutOne`, which puts a sum's 1 in the carry, added the constants as binary ones, so `a + b + $80 + $81` was `a + b + 1`, with decimal digits only. It is left out there too, so `a + b + 1` is two adds in such a program.
  - 9 new tests in `DecimalModeTests`, each seen failing before its fix. A throwaway test then compared 36,000 random 8-bit expressions of `+`, `-`, `&`, `<<` and `>>` in decimal mode with a C# model of the decimal `adc` and `sbc`: no difference (301 with `WithoutOne` as it was).
  - Left as it is, and added to question 262: 16-bit sums.
- **Tests after it:** 14,304 compiler tests passed (20 skipped) and 51 CPU tests, on the C64. On the Atari, the Apple II and the NES only the decimal, known value, `bcd` and `wide` tests were run again (203 each). `GROUSY_REAL` was not run again. No baseline moved.
- **Methods over 100 lines:** `Optimizer.Step` is 127 (was 107): one instruction's effect on each part of the state, in order. `GenA` is 119 (was 106): a case for `-v` in decimal mode.
- **Next step:** `/review v2-fixes-4b`, then `/merge`; then the spec session's guide work (roadmap, "After both merges").
- **Open problems:** none blocking. Questions 260 to 262 are new and do not block.

## Library numbers

### Library cycle counts

Including `jsr` and `rts`; from the tests.

| Routine | Cycles | Notes |
|---|---|---|
| `math.mul8` | 151-183 | every input |
| `math.mul8_fast` | 65-73 | every input; 1 KB of tables |
| `math.div8` | 187-243 | every input, b > 0 |
| `math.mul16` | 37-853 | edge values; stops when no bits of the multiplier are left |
| `math.div16` | 699-1051 | edge values |
| `math.shl8`, `shr8` | 17 + 7 per step | |
| `math.shl16`, `shr16` | 17 + 12 per step | |
| `mem.fill` | 11768 for 1000 bytes | 11 per byte inside whole pages, 14 in the rest (V2 fixes 2: plain Grousy; was 17 in the rest) |
| `mem.copy` | 16777 for 1000 bytes | 16 per byte inside whole pages, 19 in the rest (+1 when a read crosses a page) |
| `text.put` | 778 for 40 bytes | 19 per byte |
| `text.dec8` | 61-258 | every value |
| `text.dec16` | 277-1449 | edge values and a spread |
| `text.hex8` | 56-58 | every value |
| `text.hex16` | 100-104 | |
| `math.muls8` | 199-252 | every input |
| `math.divs8` | 250-320 | every input, b != 0 |
| `math.abs8` / `abs16` | 17-22 / 17-37 | |
| `random.next8` / `next16` | 57 / 64 | |
| `random.below` | 235-267 | uses `math.mul8` |
| `wide.add32` / `sub32` / `add24` | 109 / 109 / 86 | |
| `wide.add32_u16` | 76 | |
| `wide.inc32` | 32-109 | |
| `wide.less32` | 85 | |
| `wide.copy32` | 77 | |
| `wide.mul24` / `mul32` | 1212-2100 / 1998-3566 | edge values |
| `wide.div24` / `div32` | 1958-2966 / 3183-4943 | edge values |
| `wide.dec24` / `dec32` | 4227-4331 / 6481-6657 | doubling with `bcd.double_add` (`nes-decimal`; was 2535-2639 / 3871-4047); convert when the value changes. NES: 5558-5680 / 8703-8902 (V2 fixes 1: the last call is a `jmp`; before `nes-bcd` 6206-6351 / 9781-10007; `WideTests.Dec_cycle_counts`) |
| `bcd.add` (3 bytes) | 88 | `sub` 94, `add_byte` 76, `sub_byte` 88, `inc` 79, `dec` 85 (`bcd-wrap`: the subtractions invert the carry to return the wrap; `BcdTests.Cycle_counts`). NES (`bcd-wrap`): `add` 175-179, `sub` 185-193, `add_byte` 60-146, `sub_byte` 64-149, `inc` 45-132, `dec` 47-127 |
| `bcd.text` (3 bytes) | 395-635 | |

### M24: float sizes and cycles

Cycles including `jsr` and `rts`, best and worst over the test values (`FloatTests.Cycle_counts`). Bytes of each routine's own code; the shared steps (`unpack_a`, `normalize`, `finish`, `store_zero`, `store_max`: 214 bytes) come once with the first routine that needs them, and `unpack_b` (32) with the first that takes two values. With every routine used: about 2,450 bytes of code and tables, and 124 bytes of variables (19 in zero page).

| Routine | Bytes | Cycles | Notes |
|---|---|---|---|
| `add` / `sub` | 22 / 28, + 329 shared | 108-961 / 116-951 | the most after cancelling, with a long normalization |
| `mul` | 32 + 128 | 153-2490 | 153 when an operand is 0 |
| `div` | 37 + 146 | 218-4418 | 32 steps of shift-and-subtract |
| `neg` / `abs` | 14 / 9 | 22-36 / 27 | |
| `cmp` | 94 | 58-138 | |
| `is_zero` | 5 | 19 | |
| `copy` | 10 | 77 | |
| `from_u16` / `from_i16` | 19 / 36, + 34 shared | 102-509 / 106-524 | |
| `to_u16` / `round_u16` | 13 / 13, + 55 + 130 shared | 158-461 / 158-487 | `to_unsigned`, `int_part` |
| `to_i16` / `round_i16` | 13 / 13, + 76 + `int_part` | 164-469 / 164-495 | |
| `trunc` | 31 + 60 + 8 | 94-306 | `chop` and a mask table |
| `floor` | 116 + `chop` + 8 | 94-394 | |
| `dec` | 225 + 363 + 16 (before `nes-decimal`; not measured again) | 1205-8473 below 65536; up to 101786 (`nes-decimal`, doubling with `bcd.double_add`; was 1239-7618, 91101). NES: below 65536 up to 10532, up to 156872 | the most for 39-digit values near 1.7e38; the 16 are `text_digits.DIGITS`, shared with `text` and `wide` |
| `of` | none | none | compile time |

## Known limitations and technical debt

- `AsmTests.Jump_vectors_never_start_at_the_end_of_a_page` fails with `GROUSY_TARGET=atari`: its `zp1` of 142 bytes does not fit the Atari's zero page (review `benchmark-snapshot`, notes). It needs a smaller array there, or the `c64` trait.
- **Running the suite faster:** `dotnet build`, then parts of it at the same time with `dotnet test --no-build --filter ... -- xUnit.MaxParallelThreads=<n>` (at most 32 threads in all). xUnit runs one class's tests one after another, so split `ValidationTests+SmashyNes` by test name, and give the other `ValidationTests` classes more than one part (as one part they took 128 s, the longest). `SkillTests` and `OptimizerTimeTests` run alone, after the others. Check that the parts' totals add up to the suite's.
- `tests/benchmarks/library.md`, `variants.md` and some of `profiles/` are older than the compiler: `GROUSY_COMPARE=1 dotnet test` writes them too, and on 2026-12-22 a few of their numbers moved (`div8`, `mul16`, `abs16`, `add32`, `calls.inline`, `calls.regs`, all smaller or faster). They are not part of the dated snapshot, and `analysis.md` refers to them, so that milestone left them as they were.
- Methods over 100 lines (the method-length convention; none is over 300), with the reason each stays whole: `Lexer.Tokenize` 239, of which the local `Next` is 153: one dispatch on the character, sharing the lexer's position, line and bracket count, which reads best whole (review R3, suggestion 5); `Cpu6502.Step` 160: one switch over the instructions; `InstructionSet.Nmos` 130: the opcode table; `ParsePrimaryBody` 113, `ParseStatementBody` 114 and `Interpreter.Exec` 106: one switch over token or statement kinds; `CheckCall` 125, `GenCall` 123, `GenA` 119, `CheckBinary` 112, `CheckFor` 103, `ReadCopiesFromSource` 103, `GenMatch` 109, `GenCompare` 103, `Optimizer.Step` 127: each a sequence of cases of one construct, a few lines over; `Gen16` 119: one switch over the expression kinds, each case a call or a few lines.
- `grousy` writes in the console's code page on Windows without `--json`, so a text message quoting a non-ASCII character can show '?'; with `--json` it writes UTF-8 (R6, `b5a8785`). The name error names the code point too.
- `GrousyCompiler.Compile` starts a thread for each compile (`OnLargeStack`), about 0.1 ms; callers that catch `CompileError` see it rethrown with its stack trace kept.

- `OptimizerTests.A_long_function_is_optimized_quickly` (5 seconds for 4500 statements) can fail when the whole suite runs in parallel on a loaded machine; it passes alone in about 0.5 s. Seen once at the start of R1, and in about one full run in four during R2 (the R2 optimizer is about 10% slower on it, 620 ms against 560 ms from the CLI, from the jump-table check in `NzLiveAfter`; the failures come from the parallel load). Seen again in one of three full runs in the release follow-up's review round; since then (`OptimizerTimeTests`) it runs alone after the parallel tests, which removes the parallel load.
- A 16-bit volatile `w += 256` is still `inc w+1`, which reads and writes only the high byte; it is the same question as 170.
- The optimized-against-plain comparison (R1) leaves out programs with `addr(` or `noinit`, pointer variables and runs with setup, traps, IRQs or buttons; their values may depend on the layout or timing.
- Two interface modules whose fixed routines overlap (`api1.value` and `api2.other` both at `$8000`) give "... are placed at overlapping addresses" at `main.grousy:1:1`, not at either declaration (review M27 follow-up, outside the branch; for a later milestone).
- NES: `grousy run` has no option for the pads (only tests script them with `NesBus.Buttons`), no dump of PPU memory but `--screen`, and models no other timing within a frame (sprite 0 hits; the length of vblank is modelled since R3).
- NES: `addr()` of a function or variable inside `chr` data would be zeros in CHR ROM (the address fill is not applied there); tile data has no use for one.
- NES: the optimizer treats a bank module's variables as it treats an overlay's (`OverlayArea` is set), so it keeps some loads and stores it could remove; they are resident RAM.
- NES: the error for `implements` on a module with no area still says "overlay" only.
- `grousy run` tells banks apart by place; overlays on the C64, Atari and Apple II still share addresses in the index check and profile (a loaded overlay's code is checked as whichever overlay compiled first at that address).
- NES: the benchmarks are not compiled for the NES (not in M27's done-when).
- Apple II: the system file stays at `$2000` after the startup code copied it, so hi-res page 1 holds it until the program clears the page (`apple2.clear()`); the example and the skill say so.
- Apple II: the assembler's error for a first program area too small for the startup code says "BASIC line and startup code", as on the Atari; only the C64 has a BASIC line.
- Apple II: `apple2.plot` takes 120-136 cycles a call; there are no line, color or erase routines.
- `float.dec` takes up to about 91,000 cycles for values near the largest (39 digits), since it converts a 128-bit integer to decimal; below 65536 at most about 7,700. `float.div` (up to 4,418) could save about 1,000 cycles with its work bytes in zero page or an unrolled loop.
- `float` uses 19 bytes of zero page once any routine is used (the compiler places its small work variables there).
- Encodings: a character outside the Basic Multilingual Plane (most emoji) cannot be listed, since a character literal holds one UTF-16 unit ("exactly one character"); in a string each half has no code.
- Encodings: "a literal without a prefix on a platform with no default encoding is an error" (spec 2.1) is not built; every platform so far (the C64) has a default.
- Warnings: an unused import is reported at the module name.
- M23: after an error in a `for` or `match` header, its body is not checked (an `if`/`while` body is). An error in an `asm` block, `match` arm, struct or memory block skips the rest of it: one error each.
- M23: after an unclosed `(` or `[`, the lines of the statement that start further right than it are skipped with it (the lexer gives no line breaks inside brackets).
- M23: a function whose signature has an error is not checked; its body's errors appear once the signature is fixed.
- M23: a module that cannot be loaded is reported at each file that imports it.
- M23: `grousy --json` does not say that `--max-errors` left errors out (its format is kept); the text output does.
- M22: an initial value that mixes `addr()` with compile-time code (`addr(buf) + round(1.5)`) is an error: the whole expression goes to the interpreter, which cannot take addresses. Write the offset as an int constant first.
- M22: inside an expression computed by the interpreter, typed constants lose their type (`const W: u8 = 40`, then `const K = round(W * 1.5)` is an untyped constant). The value is exact either way.
- M22: a struct field's array cannot take a compile-time array (`FieldBytes` wants a list literal); a table of structs cannot be built by a const fn (structs are not compile-time values, spec 4.1).
- M22: an asm operand outside a generator cannot call a const fn or a built-in (`lda #round(1.5)` is an error, as in any runtime code); declare a constant. Inside `emit` operands it works.

- `.gitignore` covers `examples/*.prg` (and `.lst`, `.vs`) but not the subfolder `examples/plugins/`, so building the plug-in example leaves untracked `.prg`, `.lst`, `.vs`, `.lines`, `.d64` and generated `*_api.grousy` files there (`level_api.grousy` is the hand-written one). `.gitignore` belongs to no session in `docs/workflow.md`; the spec session could add `examples/plugins/*` patterns.
- The compiler does not check that a host calls a binary's or plug-in's `setup` before its other entries, nor that the loaded level matches the interface it was built against (spec 12.3: the program's responsibility).

- `using X` with a call in the loop suggests removing `using X` but not why an `inline fn` does not help.
- `grousy run` has no KERNAL, so a program using `c64.set_kernal_irq` can be checked only in VICE (the tests put the KERNAL's IRQ entry bytes at `$FF48`).
- The skill's outputs include addresses and cycles, so a code generator or library change that moves code fails `SkillTests` until `GROUSY_UPDATE_SKILL=1 dotnet test --filter SkillTests` rewrites them (read the diff: a prose claim next to an output may need changing too). Listing excerpts (```` ```lst ````) are updated by hand. Question 74 asks for this as a CLAUDE.md convention.
- `grousy run` / `grousy bench` (M19): memory is plain RAM, so the VIC-II, SID and CIAs are not emulated (a raster wait never ends; the cycle limit stops it). The KERNAL stand-ins (CHROUT, GETIN, PLOT, and SETNAM, SETLFS, LOAD for the build's overlay files) take no cycles; any other ROM call stops the run. The run profile names a function by its address, so two overlays' functions at the same address are counted under one name. A dumped local may not hold its last value: the compiler may keep it in a register or remove stores nobody reads.
- The source map gives an instruction to the last source line before it in the listing. Code the optimizer moves (a store sunk out of a loop) counts under the line it lands after.
- `Diagnostic.Split` finds a suggestion only after a sentence that starts with a fix verb (question 69).
- An `indexed match` on a value already held in X or Y (a loop counter), with a lowest value of 0, copies it through A (`txa` / `tay`) instead of indexing with that register (review M19, suggestion 4: 4 cycles, 2 bytes). Matches spec 11 as written.
- The run profile adds cycles by address (`Profile`), so if the runner ever loads overlays, two overlays sharing an area would share their counts (review M19, suggestion 6).

Not bugs; things to improve, mostly in M7 (optimizer).

- Register parameters in A, register pairs, and X/Y parameters of bodies that need the register are stored on entry and reloaded where A was changed.
- A fill in a `while` loop (`while i != 0 { i -= 1; a[i] = 0 }`) loads its value on each pass: the loop is entered at its test, not from above (`Optimizer.LoadBeforeLoop`).
- A `for` bound that is a global variable is copied to a temporary (only locals and parameters are used directly, since calls could change a global).
- Loop counters get a register automatically for innermost loops and (M18 F13) for a loop with one level of `for` loops inside; deeper nesting, a `while` inside, or a call keeps the outer counter in memory. A variable other than the counter is held in a register (F7/F11) only in a loop with no loop, call, asm or `return` inside, and only a `u8`.
- The optimizer forgets everything at labels reached from a jump table or by address and at every `jsr` or `brk` (an asm instruction only forgets what it changes); it does not track values across calls to functions it could see into.
- The register analysis tracks values worked out from memory with constants, not from two variables; it does not fold constants (`lda #3` / `clc` / `adc #1` stays).
>>>

- Only one zero-page range per platform is used (C64: `$02-$8F`; `$FB-$FE` is unused unless a variable is placed there with `@`).
- When the value of `p[i] = v` changes Y (it reads through a pointer with another index, or calls a function), A is still saved to a temporary while Y is loaded.
- `VariableSymbol.AddressTaken` is set by `addr()` and by `#name.lo`/`#name.hi` in assembly. The M7 optimizer must not cache such variables in registers across pointer writes or asm blocks.
- `AsmEffects` are unions over the whole block (a register "read" may be one the block set itself first, as in `clc` / `adc`). Good enough for the current checks; the optimizer may want "read before written".
- Inside a `for ... using X` loop, only routines that declare `keeps X` may be called. An `asm fn` that never touches X is still rejected; `AsmEffects` would make allowing it easy (spec 6.1: the compiler may use each function's actual register use).
- A `for` bound such as `count.hi` is used in place only when `count` is a local or parameter the body does not change; a global's byte is copied to a temporary before the loop.
- Evaluation order (spec 5): parts with no call and no volatile read may still be computed in any order, e.g. an index after the value (`k[i] = k[j] + w`); that cannot be seen. A compound assignment whose index calls a function (`a[f()] += 1`) computes the index first (V1 fixes 2).
- Layout changes move code across page boundaries: M18 part 1 made `math.mul16`'s `beq` cross a page. F12 places zeroed and noinit global arrays in RAM; arrays with initial values (in the file, such as `interp`'s `code`), local arrays in frames, and branches inside routines are not placed.
- Import cycles: constants (and globals, for `len()` in a constant) are declared when first needed, in any module, but other declarations are still processed module by module: in a cycle, a declaration of the earlier module cannot name a function of the later one (`var f: u16 = addr(a.fa)`). The error says so and suggests moving it. Function bodies are not affected.
- A pointer that is a field of a struct variable (`player.next.hp`) is always copied to a zero-page temporary, even when the struct is in zero page and could be used as `(player+3),y` directly.
- A field used as a `for` bound (`for i in 0..s.count`) is copied to a temporary, like any bound that is not a plain local or parameter.
- Structs are not put in zero page by usage (step 3 of 8.2), only with `@ zp`, like arrays.
- Struct field offsets use a constant expression; since M20 follow-up 3 a constant declared below the struct works too (question 88). Globals cannot be used at all (an offset must be a constant anyway).
- A struct with `@` gaps in an array of structs costs one table (n bytes) per gap byte.
- A `match` jump table always checks the bounds (`cmp #span` / `bcs`), even when the value cannot be out of range (e.g. `band` in the raster example, which is always 0-7).
- A `match` on a value already in a register (a `using X` loop variable) copies it to A first (`txa`).
- An argument of an inline function that is an expression, or a variable that its body may change, goes through its frame in memory, as for a call.
- Calling an inline function counts as a call: it is not allowed inside a `for ... using X` loop. (Sharing one with no memory between main and a handler is allowed since M7.)
- An interrupt handler saves every register that any of its instructions changes, on every path.
- A function that is both called as a part and installed as a handler is an error: it is compiled in one form only (question 45).
- The multiplexer's raster code costs about 220 cycles per interrupt plus 110 per sprite (9 interrupts a frame with 24 sprites): grouping more sprites per interrupt, or skipping the multicolor and expand-x updates when no sprite uses them, would save about 1,000 cycles a frame. `update()` costs 233 cycles per sprite.
- The scroller copies 14 cycles a byte; an unrolled version with absolute addressing for each direction would take about 10.
- The color redraw (`COLORS = true`) is untested against the beam (the stand-in VIC does not read color RAM). It can fall behind the beam in the lower rows when combined with the multiplexer's interrupts (review finding 4); the scroll header says so.
- `src/lib/wide.grousy` has the 24- and 32-bit code written out twice (generated once from a template).
- An asm `jmp` that leaves the function (a tail call into ROM, as `atari.put`'s `jmp CIOV`) adds no register effects to the block's summary: the listing says `put` changes only X. Callers are safe (the optimizer forgets every register after a `jsr`, and a register loop rejects any call), but the summary comment is wrong; it should count such a `jmp` like a `jsr`.

- Seen while building V1 fixes: three done in V1 fixes 2; `t = q + c as u16 + 3` dropped (question 187: no single carry chain; keeping the low byte in A with `inc t+1` for each carry would save 5 cycles, an optimizer idea for later).
- V1 fixes 2: a local no instruction names keeps its memory (a run can dump it, and tests of frame placement use such locals); only temporaries and register parameters are dropped. `StoreWhereComputed` does not move a store whose index register is loaded between the reload and the store (`lda t / ldx s / sta spr_x,x`), nor a volatile store (question 186: as built, volatile accesses keep their place).
- V1 fixes 2: code that got shorter can put a loop's branch across a page, a cycle per pass (Galaxy Stars' `stars.next_busy` after gap 31). The layout does not place code to avoid it.

Still open in entries that moved to `docs/status-archive.md` on 2026-12-21:

- `grousy --labels` accepts a format that the machine cannot fill (review `platform-packages`, suggestion 10).
- `--target` with a project's package, for a file that is no build's main file: `grousy bench` accepts it, a build and `grousy run` give "Unknown target" (review `platform-packages-followup`, suggestion 4).
- A board's option that sets a parameter of a parent package's startup file (the same review, suggestion 5): the P1 follow-up built it for the parents' modules; no test covers a startup file.
- No test reaches E0771; whether anything can is open.
- `grousy platform install` checks a startup file that only a variant names as if it were a module, so one that uses `build.setup` is refused (`Platform.BuildFileNames` has the default form's files only). Seen while testing review V2 fixes 4a, finding 2; older than that milestone.
- After a syntax error, the loosened statement end is not limited to one statement: it needs the line breaks that the lexer drops inside brackets (code-quality review, syntax 9 and 20).
- The CPU emulator has no test for invalid BCD digits (Bruce Clark's test), the `cli`/`sei` delay or dummy reads (tools 17).
- Automatic inlining (spec 6.2) is not built: a function whose body is one call compiles to a `jmp` (V2 fixes 1; Galaxy Stars, gap 34).
- Accepted for after the release (decisions 2026-11-16 and 2026-11-21): backend 11, 16, 17; semantics 5's last part, 21, 22; syntax 11's last part, 22; tools 18's other four parts; one step loop for the tests' `Run` and `Runner`. The findings are in `docs/reviews/code-quality.md`.
- Sound is not checked by any session, since the emulator checks run without it: the sound effects of smashy smashy and Galaxy Stars are for the developer to listen to.

## Questions for the spec session

**Question 260 (not blocking): an argument in a bank or an overlay** (spec 6.2, "A parameter that stands for a variable"). The body of an `inline fn` may show another bank, and then the argument's address holds something else, so using the variable where it is gives a wrong value. Built, provisional: a variable of a bank or overlay module is copied, as before, unless the function that has the copy is in the same module. Should 6.2's list of exceptions name it?

**Question 262 (not blocking): which code may run in decimal mode** (spec 6.3 names an `asm` block with `sed`; found by the review of V2 fixes 4b). Built, provisional: the compiler takes decimal mode for possible where the program's own assembly has a `sed`, or a library module's has one with no `cld` after it. It does not see decimal mode that comes from elsewhere: a host that calls a binary or a plug-in in decimal mode, a ROM routine that leaves it on, `sed` written as `.byte $F8`, or a `plp` of a value that the program made. There the shapes of V2 fixes 4 may give binary results, or another result than a decimal `adc`. Should 6.3 or 12.3 say that a binary's routines are called with decimal mode off? Also, on `main` too: `a[i - 1]`, and `a[i + 1]` with a loop's counter `i`, put the constant in the address (3.2, 11), so there the index is the binary sum also in decimal mode, where any other `a[i + 1]` is a decimal one. Should 6.3 say so? And, on `main` too, 16-bit sums are not decimal ones in the shapes of spec 11: `w += b as u16` steps the high byte with `inc` ($0999 + 1 is $0A00), and constants in a sum are added together as binary ones (`w - $10 + x` adds $FFF0, so $0999 - $10 + $0100 is $76E9). Should 6.3 say that only 8-bit `+` and `-` are decimal, or should these shapes be left out where decimal mode is possible?

**Question 261 (not blocking): small choices in V2 fixes 4b,** each as built:
- (a) A jump becomes a branch by a known carry too (`bcs`, `bcc`), where Z is not known. Spec 11 names `bne` and `beq` only.
- (b) A loop with constant bounds and a step above 4 whose last add passes 255 (or 0, down) ends on the carry with no compare (`adc #4` / `tax` / `bcc loop`), where spec 11's row for these loops has a `cmp`: 2 bytes less.
- (c) A pointer argument that is a global makes that global one that is read through, so it must be in zero page (8.2, step 2). A program whose zero page is nearly full may then get the error for it, where the copy shared the bytes of a frame.
- (d) A `main` with a `return` inside its `while true` is called as before, though its end is never reached.

**Question 257 (not blocking): how the Apple II's startup file knows that the program quits.** Spec 12.2 says in which programs reset quits, not how the startup file finds out; it is `asm`, and nothing in the language or in `platform.json` said it. Built, provisional: a field of `platform.json`, `"startupUses": { "QUITS": [ "apple2.exit", "apple2.mli", "io" ] }`, which sets a `bool` parameter of the startup file (`module startup(QUITS: bool = false)`): true when a file of the program imports the module or names the name, also in code that is not compiled. The startup file's `const fn` then emits one of the two versions. It is in the schema, and only the Apple II's package uses it, so it is cheap to change. Is this the way, and does it belong in the guide's chapter 15? A wrong parameter, module or name in it is an error (E0992 to E0994).

**Question 258 (not blocking): small choices in V2 fixes 4a,** each as built:
- (a) `addr(map[300])` works for a long byte array (3.2 says that it cannot be indexed), since its address is known when the program is built (3.4).
- (b) `_` can no longer be the name of a variable, constant, parameter or function (E0988): `_ = e` would otherwise be a store to it. No file of the repository had one.
- (c) `changes` and a region: a variable placed with `@ region` and no offset skips the memory, since the compiler chooses its address; with an offset it is the program's choice. `data` at an address or an offset there is an error (E0985).
- (d) In a `const fn`, `_ = f()` runs the call, and the fields of a single `data` struct can be read (`p.x`), as those of a table's element.
- (e) The cast is offered where the constant is given to the type (`d = -2`), not where it is combined with a variable (`d + -2`, `d == -2`), whose messages name the variable to convert.
- (f) A listed register is not warned in a library module's handler.

**Question 259 (not blocking): a required variable that would cross two zero-page ranges, when `changes` made one of them.** Spec 8.4 says that it is an error; spec 6.6 says that the compiler places its variables elsewhere. Built, provisional: when a used routine's `changes` takes bytes out of the free zero page, no variable crosses any gap, also not one that the platform or the build lists: it goes to a later range. In every other program 8.4 holds as written (E0004). Should 8.4's error go for those too? The allocator can do it by one argument, and the Apple II's `$FF`/`$00` would then need no care from the program. Either way 8.4 needs a sentence.

Question 256 was settled on 2026-12-24 (decisions.md): as built, the order is not promised. It is removed here.

Question 255 was settled on 2026-12-24 (decisions.md): as built. It is removed here.

Question 254 was settled on 2026-12-23 (decisions.md, "A volatile word shifted by 8, question 254, and release 0.4.5"): (a)-(c) as built. It is removed here.

Question 253 was settled on 2026-12-23 (decisions.md): an error, built in this milestone (E0962). It is removed here.

Question 251 was settled on 2026-12-22 (decisions.md): as built, and so was `Platform.MachineName`; the test (c) asks for is in this milestone. It is removed here.

Question 252 was settled on 2026-12-21 (decisions.md): (a) `command` and `project` and (b) `layout` with registers, built in this milestone; (c) and (d) as built. It is removed here.

Question 250 was settled on 2026-12-21 (decisions.md): as built. It is removed here.

Question 249 was settled on 2026-12-21 (decisions.md): (b), (c) and (e) as built; (a) and (d) built in the P1 follow-up 2. It is removed here.

Questions 247 and 248 were settled on 2026-12-20 (decisions.md): as built, except 247 (f) and 248 (g), built in the P1 follow-up; 247 (b) and (e) go into the guide's chapter 15, and 248 (f) into Cartridges 1. They are removed here.

Questions 240, 245 and 246 were settled on 2026-12-20 (decisions.md): 240 as built; 245 as built but the reset vector's rule and the bank windows, built in `e97a166e`; 246 by the guide's chapter 15. They are removed here.

Question 243 was settled on 2026-12-20 (decisions.md, "question 243, the vectors in ROM; question 244"): built in `29c33753`. Question 244 was accepted as built the same day. Both are removed here.

Question 241 was settled on 2026-12-20 (decisions.md, "question 241, startup files and the compiler's part; a build's own startup; question 242"): (a)-(d) built (`1dcf3008`) but the vectors (question 243); (e) and (f) are plan item 12's open parts. Question 242 was settled the same day: as built; (b) `selectOnlyInMain` stays a board rule, (c) built (`79545f31`), (e) the hover shows the board's extension. Both are removed here.

Question 239 was settled on 2026-12-16 (decisions.md, "question 239, the plug-in interface"): (a) the `plugin` field, (b) install's checks, (d) install's reference check and (e) E0876 at the field are built (`f55fd2e`); (c) as built. It is removed here.

Question 238 was settled on 2026-12-16 (decisions.md, "question 238, P1's first steps as built", and (h), FCEUX's labels as data, plan item 11c). It is removed here.

Question 237 was settled on 2026-12-15 (decisions.md, "question 237, the emulators skill as built"); (e), `README.md`'s download, is done in P1 step 2. It is removed here.

Question 236 was settled on 2026-12-15 (decisions.md, `02ada0c`): as built, with platform names in kebab case stated in spec 12.4. It is removed here.

Question 235 was settled on 2026-12-15 (decisions.md, `3ff72db`): the schema states the format, platforms give hints, built in this milestone. It is removed here.

Question 234 was settled on 2026-12-15 (decisions.md, `0ad37ac`): (a)-(e) and (g) as built, (f) built in the milestone "The schema's conditional rules". It is removed here.

Questions 231-233 were settled on 2026-12-13 and 2026-12-15 (decisions.md): 231 and 233 as built; 232 as built except (l), which the build folders replace (this milestone).

Question 230 was settled on 2026-12-12 (decisions.md, `deab928`): a test check for timing loops that cross a page, no language change (roadmap "Timing loop page checks").

Questions 223-229 were settled on 2026-12-12 (decisions.md, `5499a55`, `43adebc`, `2b453a9`): 223, default lines anywhere at the top level and top-level order free; 224-229 as built, with the guide's parts in guide 1.6 and 5.5. Gap 35 (Galaxy Stars' row palette DLI body) was settled on 2026-12-08: after the first release, kept in `gaps.md`. They are removed here.

Questions 218-222 were settled on 2026-12-10 (decisions.md): 218 (the guide links to `codes.md`), 220 and 222 as built; 219, 220's move onto the name and 221 are built at the start of M28b (`m28b-lsp`, items 1-2).

Question 217 was settled on 2026-12-09 (decisions.md): as built; it is removed here.

Questions 209-211 were settled on 2026-12-02 and 2026-12-05 (decisions.md): 209 and 210 as built; 211 (a), accepted as built, with (b)-(e) kept in `gaps.md`. They are removed here.

Question 215 was settled on 2026-12-08 (the spec session renamed its files, `f9d2295`). Questions 212-214 were settled on 2026-12-08 (decisions.md): 212 and 214 as built; 213's copy of `score.grousy` stays for the release, and the shared module moves to `bcd` after it. Question 208 was settled on 2026-12-02 (decisions.md): as built. Question 176 was settled on 2026-12-02 (decisions.md): the doc comment rule, built in M28; the rule built in R5 stays until then.

Questions 205 and 206 were settled on 2026-12-01 (decisions.md): 205 as built; 206 is built on `nes-decimal`.

Question 207 was settled on 2026-12-01 (decisions.md): as built, except that PAUSED and the game over's lines are centred on the screen, which is built on `v1-smashy-nes-game` (`021ba82`).

Questions 202-204 were settled on 2026-12-01 (decisions.md): 202 (a) as built; 202 (b) and 203 are built on `nes-messages`; 204 is in guide 11.13.

Questions 190-191 were settled on 2026-11-23 (decisions.md): 190, 50 ticks a second on an NTSC Atari too; 191, `render()` stays plain Grousy.

Questions 192-194 and 196-201 were settled on 2026-11-30 (decisions.md): 196, 197, 199 and 200 as built. 192's Atari figures are in the guide, and 193's patterns are in `.gitignore`. 194's 50 Hz part is in the milestone "V1: Apple II controls and 50 Hz", and the rest is as built. 198, and the part of 201 that changed, are built on `mmc1-followup`. Gaps 6 and 7, which 198's entry also named, were settled the same day as techniques to document, in that V1 milestone too.

Questions 188-189 were settled on 2026-11-22 (decisions.md, `20841cc`): 188, an MMC1 milestone before the NES batch, with the Atari, then the Apple II, first; 189, each machine its own map rebuild budget, and the cross-machine known result compares generated levels and finished route tables.

Questions 186-187 were settled on 2026-11-22 (decisions.md, `25c3ac1`): 186, a volatile access keeps its place, as built; 187, `q + c as u16 + 3` dropped from V1 fixes 2 (an optimizer idea for later).

Questions 184-185 were settled on 2026-11-22 (decisions.md, `95bc4ab`): 184 as built; 185's gaps 1 and 3 built in V1 fixes 2, gap 2 a wording change (the test suite's emulator).

Questions 182-183 were settled on 2026-11-21 (decisions.md): as built.

Questions 179-181 were settled on 2026-11-21 (decisions.md): 181's fixes are the V1 fixes milestone (built on `v1-fixes`) and its 5% threshold is in the roadmap; 180's gaps 27-29 are spec 11 rows and `keeps` on functions (built); 179, `validation/`, is the coding session's (Galaxy Stars is copied there at the end of batch 1, not done yet).

Questions 174, 175, 177 and 178 were settled on 2026-11-21 (decisions.md): 174, 177 and 178 as built (174's real-emulator checks became part of V1, and 177's separate fix is M28's); 175 is built in R8 (`798284b`).

Questions 170-173 (from R1, R2 and R3) were settled on 2026-11-15 (decisions.md) and are built at the start of R4 (173 as built).

- Accepted (R1; decision 2026-12-01): "the bus log on for the whole suite" (roadmap R1, done when) is read as: every `Run` can log (`watch:`), and every test that checked volatile reads or writes by counting listing lines now uses the log. The log does not check anything by itself, since only the test knows what the source reads and writes.

Questions 157-169 (from M27) were settled on 2026-11-14 (decisions.md): as built, except 160, 166 and 169 (errors), built on `m27-followup`.

Questions 149-156 were settled on 2026-11-13 (decisions.md): as built, except 150 (the prefix code only with `io`), built at the start of M27.

Questions 140-148 were settled on 2026-11-13 (decisions.md): as built; 141 (the `.bin` format) and the 80-column check of 142 are built in the M26 follow-up.

Questions 138 and 139 were settled on 2026-11-13 (decisions.md): as built; 138's label writers are built at the start of M26.

Questions 131, 132 and 136 were settled on 2026-11-13 and are built on `m25-atari-io` (136 differently: question 138). Question 135 was settled as built.

Questions 133, 134 and 137 (from M25) were settled on 2026-11-13 (CLAUDE.md, the guide, `.gitignore`; decisions.md for 137).

Questions 124-125 were settled on 2026-11-13 (decisions.md): as built.

Questions 126-130 were settled on 2026-11-13 (decisions.md): 126, 127, 129 and 130 as built; 128 (assert in a const fn) is built in the M24 follow-up.

Question 123 was settled on 2026-11-12 (decisions.md) and is built on the `encodings` branch.

Questions 119-122 were settled on 2026-11-12 (decisions.md): 119, 121 and 122 as built; 120 changed (a module names its own data) and is built in the review fixes.

Question 118 was settled on 2026-11-12 (decisions.md) and is built in the `for _` follow-up.

Questions 114-117 were settled on 2026-11-12 (decisions.md): 114-116 as built (now in spec 13); 117 done in the guide.

Questions 112-113 were settled on 2026-11-12 (decisions.md): as built.

Questions 107-111 were settled on 2026-11-12 (decisions.md): 107 and 108 changed and are built in the M23 follow-up; 109-111 as built.

Questions 104-106 were settled on 2026-11-11 (decisions.md) and are built in M22 follow-up 2. Questions 100-103 were settled on 2026-11-11 (decisions.md): as built; the additions (addresses and the calling block's `.label` as labels, the call's location in `grousy --json`) are in the M22 follow-up. Questions 94-99 were settled on 2026-11-11 (decisions.md): 96, 98 and 99 as built; 94 (real constants), 95 (`offset()`) and 97 (`repeat()`) and the `for` direction rule are the M22 follow-up. Questions 89-93 were settled on 2026-11-10 (decisions.md): as built, except 92, built at the start of M22. Question 88 was settled on 2026-11-09 (as built). Questions 86 and 87 were settled on 2026-11-09 and are built. Questions 79-85 were settled on 2026-11-09 and are built. Questions 76-78 were settled on 2026-11-08 (decisions.md), as built.

Questions 1-63 and 65-75 are settled (decisions.md; 44, 45 and 59-63 on 2026-11-07, 65-75 on 2026-11-08). Question 64 was withdrawn.


## Provisional choices made while coding

- The public surface's extras: question 231 (settled on 2026-12-13, as built).
