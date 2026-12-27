# Review: Cartridges 1, standard C64 and Atari cartridges (`cartridges-1`)

Branch `cartridges-1` at `f80b20c8`, from `main` at `017946f0`. First review.

Verdict: ready

The two boards build correct images, both examples run at 8 and 16 KB on the real machines' emulators, each error in the roadmap has a test, and what the package interface lacked was added as general fields and reported (question 266). There is no must-fix item. The five suggestions are about messages, the skill and one stale line; none is about generated code.

What was run, all on the branch in Debug:

- `dotnet test`: 14,692 compiler tests passed, 23 skipped, none failed.
- `GROUSY_REAL=1`, `ValidationTests+Cartridges`: 10 of 10 passed (VICE; Altirra on the 800 with 48 KB and the 800XL, with AltirraOS).
- `GROUSY_BOARD=standard`, without the validation, skill and optimizer time tests:
  - `atari`, `Platform!=c64`: 13,633 passed, 30 failed, the ones that `docs/status.md` lists (27 of `AtariIoTests`, and three about `io`, the `.xex` and binaries).
  - `c64`, `Platform!=c64`, also without the benchmarks: 13,617 passed, 9 failed, which are the six tests that `docs/status.md` explains.

Not run: the Release build's tests, `GROUSY_PUBLISHED`, the whole suite on the other targets, and the other programs' `GROUSY_REAL` checks. For these the review relies on `docs/status.md`.

## Findings

### 1. Suggestion: the fix for `sprites.start()` on a cartridge leaves out `sprites.init()`

`platforms/c64/platform.json:60` (the fix of E1019) and `.claude/skills/grousy/c64.md:67`.

Both say to install a handler with `c64.set_kernal_irq` and to call `sprites.raster` from it. `sprites.start()` also calls `sprites.init()`, which fills the sort order; without it every entry is sprite 0. A program that follows the message builds with no error and shows the wrong picture.

Seen in VICE, on a cartridge with `sprites(COUNT = 12)`, 12 visible sprites, and the skill's handler and set-up: one sprite on the screen without `sprites.init()`, all 12 with it. The same way of working with `scroll` is complete: a program with `scroll.top()` in the handler scrolled correctly.

Name `sprites.init()` in the fix and in the skill's text. The skill's snippet is a `text` block, so no test compiles it; a compiled example would keep it right.

### 2. Suggestion: E0112 says that the image cannot put bytes in RAM, which these boards do

`src/Grousy.Compiler/Output/CartridgeBuild.cs:177`.

`data` that starts in RAM and ends in the ROM's range is not copied, and gets the NES's message:

```
data A1: [u8; 512] @ $7F00 = repeat(1, 512)      // with "reserved": [ "$7F00..=$80FF" ]
'A1' at $7F00-$80FF is outside the cartridge's ROM ($8000-$BFFF), and the image cannot put bytes in RAM. Make it a
'var' with an initial value and no fixed address, ...
```

`data A1 @ gfx` in a region `$7000..=$8FFF` on the Atari gives the same, for bytes at `$7000-$7001`. An error is right, but the reason and the fix are not: on a board with `variables`, `data` that is wholly in RAM is copied there. Say that the data, or its region, is partly in the ROM's range, and to move it wholly to RAM or to ROM.

### 3. Suggestion: a map range over `$8000` on the C64 gives an error in the startup file

`src/Grousy.Compiler/GrousyCompiler.cs:377` (E0106).

With `"regions": { "gfx": "$7000..=$8FFF" }` on the C64's `standard`, the only error is at `platforms/c64/standard_startup.grousy:6:1`: "'standard_startup.cold_start' at $8000-$8001 is not in a program or reserved area. ... Add a "reserved" range for it". The user did not write that name, and the fix cannot help, since the region is what covers the address. For the startup file's `data`, report the build's range that covers it and say to move that range.

### 4. Suggestion: the error for a large copied table names an internal label

`src/Grousy.Compiler/Backend/Allocator.cs:104`, used as the section's name in `src/Grousy.Compiler/GrousyCompiler.cs:582`.

`data A1: [u8; 20000] @ $1000 = ...` on either board gives "'data_1000' needs 20000 bytes, and no program area has room for them in one piece". The program has no `data_1000`. Name the run's `data` (`A1`), as the startup code's comment in the listing does.

### 5. Suggestion: a stale line in `docs/status.md`

"Known limitations" still says that `AsmTests.Jump_vectors_never_start_at_the_end_of_a_page` fails with `GROUSY_TARGET=atari` and needs a smaller array or the `c64` trait. The test has the trait (`tests/Grousy.Compiler.Tests/Asm/AsmTests.cs`), so the roadmap's item is met. Remove the line. The trait is above the test's doc comment; below it, with the other attributes, it is easier to see.

## Checked, with no finding

- **The C64's startup against the KERNAL,** by its bytes in VICE's ROM images (901227-01, -02 and -03): the calls and their order are those of `$FCE2`, the cleared pages and variables those of `$FD50`, without the test's pointer in `$C1`/`$C2`. The first revision has no code at `$FF5B`, but the bytes there are `tax` up to its `jmp` to CINT at `$FF81`, so the call works there too. This was read, not run.
- **The headers,** in the examples' files: the `.crt`'s lengths, type, EXROM and GAME, and CHIP packet; the `.car`'s type; `CBM80` and its vectors; the six bytes at `$BFFA`.
- **Copied data:** 7,000 bytes (27 whole pages, where the loop is too long for a short branch) and 6,144 + 256 bytes in one copy arrive whole. Data and variables in one region do not disturb each other.
- **The size:** `data` of 9,000 bytes copied to RAM makes a C64 image 16 KB; reserved ranges at the start and the end of the ROM move the code, and the header stays.
- **Reaching `kernal_off`** from a `jsr` in assembly and from an interrupt handler is found, with the path.
- **Code shapes:** the startup code and `main` of the C64's example in the listing match section 11, with no BASIC line.
- **Simplicity:** the new code is general (`Board.InRamMachine`), with no name of a machine in the compiler.

## Provisional choices (question 266)

None becomes blocking.

- (a) The new names in `platform.json`: only the two built-in packages use them, so a change is cheap now. It is costly once a release has them, so the spec session should settle this before the next release.
- (b) The error for `c64.kernal_off`: it can be relaxed later without breaking a program. `c64.set_irq` still builds on a cartridge and does nothing there, which the question says.
- (c) to (g): messages, a name in the header, the byte at `$9FFC` and what counts as ROM. Each can change without a change to the language.

## Done when

- [x] Both examples build at 8 KB and at 16 KB and run: the C64's in VICE, the Atari's in Altirra on an 800 with 48 KB and an 800XL, with screenshots
- [x] The images' headers are checked byte for byte in tests
- [x] Each error has a test: a `program` range, a variable in ROM, more than 16 KB, no `main`, an overlay area, the Atari's `io`, an unknown board, an option; and E1012 to E1019
- [x] Benchmarks unchanged; `SkillTests` pass
- [x] `grousy run`: ROM as ROM, the stand-ins for IOINIT, RESTOR and CINT, and the portable suite on a cartridge build (`GROUSY_BOARD`)
- [x] The board's field for the RAM of variables, and no `header` in a cartridge build
- [x] The test that failed on the Atari, the examples' header comments, `--help`, the hi-res comment, `speedcode.grousy`'s numbers
- [x] The skill's C64 and Atari pages name the board and what changes

After the merge, for the spec session: the cartridge sections of guide chapters 6 and 7, the new fields in chapter 15, and question 266.
