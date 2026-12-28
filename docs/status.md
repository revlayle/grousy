# Status

Owned by the coding session. Updated at the end of every coding session. Merged milestones' entries are in `docs/status-archive.md`: search it, do not read it whole.

## Current

- **Milestone:** **Cartridges 2: banked cartridges, `magicdesk` and `atarimax`** (roadmap; decisions 2026-12-13 and 2026-12-27, "`magicdesk`'s open points"; spec 12.2, 14.1).
- **Branch:** `cartridges-2`, from `main` at `54883681`. Every item is done. Reviewed at `e08ef9b2`: ready, three suggestions (`docs/reviews/cartridges-2.md`), all fixed. Merged into `main` at `450e0f4b`; the follow-up review (`docs/reviews/cartridges-2-followup.md`) had one suggestion, and the merge found four test cases that fail on a CRLF checkout. Both are fixed, on the same branch. **Ready for `/review` of these two fixes.**
- **Done:**
  1. **Both boards are data in their packages,** each with a library module and a startup file (`magicdesk_startup`, `atarimax_startup`); `atarimax_stub` is the end of every AtariMax bank. AtariMax's `.car` type is 75.
  2. **The build** (`Output/RamCartridgeBuild.cs`), a class of its own beside `CartridgeBuild`: the program is laid out as a `.prg`'s, the startup file in bank 0, then the program's bytes, which go on above the highest module's bank. The startup file copies them by the list `build.moves`. That list's length changes the room in bank 0, so the program is assembled again until it is right; the room for the list only grows, so that this ends.
  3. **The `crt` writer** writes a packet for each bank, and holds a power of two of banks.
  4. **`grousy run`:** the core machine shows the banks that a board's `run` selects (`RomBus`), also for a board with fixed ROM, and the profile tells the banks apart.
  5. **Variables under the bank area** are allowed (E1013 and E0108 leave the windows out, on every board with banks in a machine with RAM there).
  6. **Errors:** E1026 to E1042, each with a test. The size errors of `standard` and `ultimax` now name the banked board.
  7. **The examples** `examples/c64/banks.grousy` and `examples/atari/banks.grousy`: two places, each with a picture in a bank of its own, behind one interface.
  8. **The skill:** `c64.md` (section 4), `atari.md`, `language.md`, `packages.md`, `SKILL.md`, `codes.md`, and `vice.md` and `altirra.md` in the emulators' skill. `altirra-shot.ps1` has `-Reset <seconds>`, which presses RESET.
  9. **The comments** of `scroll.start()`, `sprites.start()` and `c64.set_kernal_irq` say what `rom_on()` needs.
- **After the merge:**
  1. **`BankedCartridgeTests` with CRLF line endings,** as in the main checkout: two tests (four cases) looked for `\n` in a raw string before its line endings were made `\n`. With a CRLF copy of the file, the four cases failed, and pass now; the file's other cases passed both ways.
  2. **E1042** said "at least" for a number that is not the least, since modules can share a bank. It says "needs {n} banks" now, counted with the modules in as many banks as they have. Where the board's banks could be enough for all of the modules' bytes, the fix is "Make the program smaller, or put modules together in one bank". Three new cases, which failed first; one builds the program with its two modules in one bank.
- **The first review's suggestions:**
  1. A program that needs more banks than the board has, also with its modules in the lowest banks, is E1042 ("Make the program smaller"), also with no module in a bank; E1038 is only for modules whose numbers leave banks empty. The built-in boards reach E1042 only with modules in nearly all of their 127 banks.
  2. E0108 leaves out the banks of a board with fixed ROM too, when its machine has RAM there (a board with `variables`). The NES's boards keep E0108.
  3. The tests: variables that nearly fill the RAM stay below the bank area, and a few more are E1037; a handler in a bank, in a `data` table and as a variable's initial value (E1036), on both boards.
  Written first: of the new cases, 4 failed on the code as it was (E0108 for a variable at `$8001`, and three programs told to use lower bank numbers). The cases of item 3 passed, since the compiler was right.
- **Tests first (the milestone):** `BankedCartridgeTests` was written before the build. Its first run failed on the startup files themselves (a label named `.byte`, and bytes at the start of an `asm fn`), and then on two mistakes of the tests' own. The first full run then failed 12 older tests, all on the new boards' names, codes and schema.
- **In VICE** (`ValidationTests.Cartridges`, `GROUSY_REAL`): the example's two pictures; a 20,000-byte program with a module in bank 1, 9 or 120; two banks read between `rom_on()` and `rom_off()` for 200 raster interrupts, with one handler installed both ways, at least 20 in each state, and a variable at `$8000` written in both states; an NMI with each bank selected, as RESTORE gives; and `scroll` with its own screens at `$8000`, `sprites` and `stable()`, with no pixel different from the same program as a `.prg`.
- **In Altirra** (the 800 with 48 KB, PAL, and the 800XL, NTSC; AltirraOS): the example's two pictures, before RESET and after it; and a program that counts its starts, with bank 2 selected at each of two RESETs.
- **Test runs:** after the merge's two fixes, 14,858 compiler tests and 51 CPU tests passed, 33 skipped, in Debug; `BankedCartridgeTests` passed with CRLF too (80 cases). After the first review's fixes, 14,855 compiler tests and 51 CPU tests passed, 33 skipped, in Debug; no benchmark moved. The other runs are from before the review: 14,843 passed in Debug and in Release. No benchmark moved. `GROUSY_TARGET` set to `atari`, `nes` and `apple2`, without the c64 trait, the validation, skill and optimizer time tests: 13,757 passed each. `GROUSY_REAL`: all 32 checks of `Cartridges`, the older ones too. `GROUSY_PUBLISHED` passed; it now builds and runs both banked boards. Not run: `GROUSY_COMPARE`, the `GROUSY_REAL` checks of the other programs.
- **The portable suite on a cartridge** (`GROUSY_BOARD`, without the validation, skill, benchmark and optimizer time tests): `magicdesk`, 84 failures of 14,579; `atarimax`, 46 of 13,719. Each was read: they are facts of the tests that a cartridge changes (values that a test's setup puts under the ROM or that the startup clears, volatile reads that the copy makes too, an interrupt during the copy, the end of the program area, cycle counts, `io` on the Atari), but one, an unused import in the new C64 example, which is fixed. `standard`: 108 on the C64, the same tests as on `main`, and 30 on the Atari, as before.
- **Next step:** `/review cartridges-2` (the two fixes after the merge only), then `/merge`. Then the spec session: question 269, and the guide's bank sections for both machines (chapters 6 and 7) and the new fields and `build.moves` in chapter 15.
- **Open problems:** none. Question 269 does not block.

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
| `random.at` | 132 | every input, with its parameters in zero page; 77 bytes |
| `joystick.read1` / `read2` (C64) | 66 / 56 | 43 / 35 bytes; `clear1` / `clear2` 44 / 34, 27 / 19 bytes (`JoystickTests.The_costs_of_a_read`) |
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

- **Running the suite faster:** `dotnet build`, then parts of it at the same time with `dotnet test --no-build --filter ... -- xUnit.MaxParallelThreads=<n>` (at most 32 threads in all). xUnit runs one class's tests one after another, so split `ValidationTests+SmashyNes` by test name, and give the other `ValidationTests` classes more than one part (as one part they took 128 s, the longest). `SkillTests` and `OptimizerTimeTests` run alone, after the others. Check that the parts' totals add up to the suite's. With smashy smashy on the Apple II and Galaxy Stars on the NES in two parts each, too, it takes 61 s where the nine parts took 86 (`joystick-random-at`). In Cartridges 1, with smashy smashy on the NES in two as well, 60 s. In `ultimax`, with it in three, smashy smashy on the Apple II in three (`Keys`, `Play`, the rest) and at most 28 threads, 62 s. In nine parts at once it takes about 60 s (Game fixes 1): `OperandMatrix`, `DecimalMode`, `ByteTermSum`, `MovedBits`, `KnownAgain`, `ConstFnTests` and `NesMmc1` together, the rest without validation, Galaxy Stars on the NES, its other machines, smashy smashy on the Apple II, on the NES in two, the other validation tests, and the CPU tests.
- `grousy run` on a C64 cartridge models neither `$01` nor the RAM under the ROM: with the KERNAL off the CPU still reads the ROM. On `standard` that is the same as the copy, unless the program writes to `$8000-$BFFF`. On `magicdesk` a bank stays visible, and a store to a variable under it is lost; the same on `atarimax`, whose `$D580` (the cartridge off) is not modelled.
- VICE crashes at its start now and then (exit codes -1073740940 and -1073741819), also on a plain `.prg`, sometimes three times in a row, which fails a `GROUSY_REAL` check with "VICE wrote no screenshot". A repeat passes.
- Cartridges, not checked on a real machine's emulator: a key pressed on a C64 cartridge, the real Atari OS ROMs (none is registered here; the RESET checks and the RAM under an AtariMax bank ran on AltirraOS).
- The banked boards, not checked: a real cartridge or Kung Fu Flash; a jump to the KERNAL's reset (`$FCE2`) with a module's bank selected, which would start in that bank at bank 0's address (a hardware reset selects bank 0 first).
- `ValidationTests.Cartridges.The_ataris_cartridge_example_shows_its_text_in_altirra` on the NTSC 800XL fails now and then by a few pixels (41 seen), on an image that is the same byte for byte as before (seen in the Cartridges 1 follow-up). It compares which pixels are black. Probably the bricks' glow is at its darkest in the shot, and NTSC's colours then make some of their edges black. A repeat passes.
- **The suite builds in Debug,** so code inside the arguments of a `[Conditional("DEBUG")]` check (`CodeGen.Checks.cs`) runs there and not in the released compiler: Game fixes 1 had a `LoadIndex` in one, which every test passed and which left out an `ldx` in a Release build. After a change to the code generator, run the suite with `-c Release` too (about 50 s in parts), or compare the listings of a Release build.
- `tests/benchmarks/library.md`, `variants.md` and some of `profiles/` are older than the compiler: `GROUSY_COMPARE=1 dotnet test` writes them too, and on 2026-12-22 a few of their numbers moved (`div8`, `mul16`, `abs16`, `add32`, `calls.inline`, `calls.regs`, all smaller or faster). They are not part of the dated snapshot, and `analysis.md` refers to them, so that milestone left them as they were.
- Methods over 100 lines (the method-length convention; none is over 300), with the reason each stays whole: `Lexer.Tokenize` 239, of which the local `Next` is 153: one dispatch on the character, sharing the lexer's position, line and bracket count, which reads best whole (review R3, suggestion 5); `Cpu6502.Step` 160: one switch over the instructions; `InstructionSet.Nmos` 130: the opcode table; `ParsePrimaryBody` 113, `ParseStatementBody` 114 and `Interpreter.Exec` 106: one switch over token or statement kinds; `CheckCall` 125, `GenCall` 123, `GenA` 119, `CheckBinary` 112, `CheckFor` 103, `ReadCopiesFromSource` 103, `GenMatch` 109, `GenCompare` 103, `Optimizer.Step` 127: each a sequence of cases of one construct, a few lines over; `Gen16` 123: one switch over the expression kinds, each case a call or a few lines.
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

**Question 269 (not blocking): what `magicdesk` and `atarimax` were built with, beyond the settled points,** for spec 8.4, 12.2 and the guide. Each is cheap to change; (a) and (b) are provisional names:
- (a) **New fields of a board in `platform.json`:** `program`, the RAM that the resident program runs in, in place of `rom` (it needs one bank window and a `startup`); `eachBank.first`, the bytes at the start of every bank, in place of `last`; `banks.min`, the fewest banks an image has (AtariMax's 128). On such a board bank 0 is the startup file's, and its `eachBank` bytes come from bank 0. `magicdesk` needs no per-bank file: its header is `data` in the startup file, as on `standard`.
- (b) **A new `build` name, `build.moves`:** the list of what the startup file copies, 7 bytes a piece (the bank, the address there, the address in RAM, the count, words low byte first), ended by `$FF`. The startup file has the code that copies, since only the package knows how the board selects a bank. `build.move_areas` stays the Apple II's.
- (c) **The copier runs at `$0100`,** the bottom of the stack's page, with 9 bytes of zero page (`$02` or `$80` up). Code or data that would be copied below `$0200` is an error (E1035). 16 cycles a byte: a program of 30 KB takes about half a second.
- (d) **The program's own `data` in the bank window is an error** (E1033), on both boards. On the C64 a copy to the RAM there would work, and the VIC-II would show it (a sprite at `$8000` in bank 2), as on `standard`. A program can copy it itself.
- (e) **An `interrupt fn` in a bank is an error where its address is used** (E1036), by `addr()`, `#f.lo` or a table, since the vectors of these machines are set at run time. A plain `fn` that a fast handler installs (`c64.set_kernal_irq_fast`, `atari.set_vbi_fast`) is not found.
- (f) **`select`, `rom_on` and `rom_off` are `inline asm fn`s,** so they have no address. `select` changes no register.
- (g) **The RAM under an AtariMax bank** (for spec 12.2; tried in Altirra on the 800 and the 800XL, with AltirraOS): while the cartridge is on, a read gives the bank's byte, and a store does not reach the RAM, unlike on the C64. An access to `$D580-$D5FF` switches the cartridge off; then the RAM can be read and written, and `atarimax.select(n)` switches it on again. On an XL or XE, BASIC's ROM was there with the cartridge off, so it takes bit 1 of PORTB too, which the library never writes. The program went on through 30 frames with the cartridge off, but a real XL OS may check that the cartridge is still there (`TRIG3`); not tried. So such a variable is of little use on the Atari: should it stay allowed there, or should `atarimax` get functions for it?
- (h) **With the KERNAL on, the handler starts 50 cycles later** (measured in VICE, with the screen off: 50 for the earliest start, 51 for the latest).
- (i) **Sizes:** a `magicdesk` image is a power of two from 8 KB (one bank, no modules). VICE ran images of 1, 2, 4, 8, 32 and 128 banks.
- (j) **`grousy run`** does not model `$01`: it would need a board's data for what hides a bank. The skill says so.

Question 268 was settled on 2026-12-27 (decisions.md): as built; its limits are in the guide. It is removed here.

Question 267 was settled on 2026-12-27 (decisions.md): (a), (b) and (d) as built; (c), `scroll`'s declared screens, is built in this milestone. It is removed here.

Question 266 was settled on 2026-12-27 (decisions.md): (a) and (b) changed, built in the Cartridges 1 follow-up; (c) to (g) as built. It is removed here.

Questions 263 to 265 were settled on 2026-12-26 and 2026-12-27 (decisions.md). They are removed here.

Questions 257 to 262 were settled on 2026-12-24 (decisions.md): 258 to 261 as built; 262, Grousy's operators promise nothing in decimal mode, with no change to the compiler; 257, a variant in place of `startupUses`, is built ("The Apple II's reset as a variant"). They are removed here.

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
