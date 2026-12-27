# Review: Cartridges 1 follow-up, the C64's `standard` cartridge copies itself to RAM (`cartridges-1-followup`)

Branch `cartridges-1-followup` at `33460cf6`, from `main` at `890a69f5`. The file has this name because `cartridges-1-followup.md` is already the second review of the milestone Cartridges 1.

Verdict: ready

Every item of the roadmap entry is done, the copy works in VICE at both sizes, and the three fields are gone from the code, the schema and the packages. There is no must-fix item. There is one suggestion, on the fix that E1012 gives. Question 267 (c) needs an answer from the spec session, since a likely program now hangs with no error.

What was run, all on the branch, in Debug unless it says otherwise:

- `dotnet test`: 14,704 compiler tests passed, 24 skipped, none failed; 51 CPU tests passed.
- `GROUSY_REAL=1`, `ValidationTests+Cartridges`: 14 of 15 passed in one run. In the other (`graphics`), VICE crashed at start three times (exit codes -1073740940 and -1073741819, on the `.prg`); it passed when repeated. This is the crash that `docs/status.md` names.
- `GROUSY_BOARD=standard` with `Platform!=c64`, without the validation, skill, optimizer time and benchmark tests:
  - `atari`: 30 failed, as before.
  - `c64`: 15 failed. The Cartridges 1 follow-up review had 9 with this filter. The causes seen are those in `docs/status.md`: reads of `$02` by the copy (five), a limit of cycles that the copy uses up (three), the export table at `$0900` (five), a page crossing (one) and a message about binaries (one).
- Release: the cartridge, platform file, startup file, NES, skill and benchmark tests, 582 passed, 3 skipped.

Not run: the whole suite in Release and on the other targets, and `GROUSY_PUBLISHED` (`docs/status.md` reports them); the other programs' `GROUSY_REAL` checks.

## Findings

### 1. Suggestion: E1012 says "Make the program smaller" when one table or function is too large for the free pieces

`src/Grousy.Compiler/Output/CartridgeBuild.cs:133` (`Full`) replaces the fix of every E0007 on a board. E0007 is also given when the program fits the board and one piece of it does not fit between fixed data. The old fix was "Make an area larger, or split the code into smaller functions". Its useful half is now lost, and the new text is wrong for these programs:

- NES, `nrom`: `data h: [u8; 1] @ $C100` and a table of 17,000 bytes. The program is about 17 KB of the 32, and the message says "holds at most 32 KB of the program ... Make the program smaller, or use a board with banks: uxrom, mmc1". Those boards have 16 KB for one piece, so the table fits in neither. On `main` this was E0007 with its own fix, so the NES's message is worse here than before.
- Atari, `standard`: one table of 9,000 bytes, in a program of about 9 KB. The byte at `$9FFC` splits the ROM, so a piece has at most 8,189 bytes (spec 12.2). `main` had the same fault through `rules.full`.
- C64, `standard`: `data h: [u8; 1] @ $A000` and a table of 9,000 bytes.

When the free bytes of the areas together hold the piece, the fix should be to split the table or function (or to move the fixed data that divides the ROM). A test with one of these programs would cover it.

## Provisional choices (question 267)

None becomes blocking.

- **(a) Always 16 KB:** the roadmap allows it, and `docs/status.md` says so. Changing it later touches the startup file only.
- **(b) Graphics in the copy:** checked again in VICE with the branch's test.
- **(c) A store to `$8000-$BFFF` changes the copy, with no error. The spec session should settle this one soon.** `import scroll` with its default screens (`$8000`, `$8400`) on a cartridge was E1019 on `main`, through `scroll.start()`. It now compiles without a warning, and `scroll.draw()` writes over the copy that the program then runs from. Tried in VICE: `scroll.set_map`, `draw(2, 2)`, `start()`, 100 frames, then a green border, with a map of `A`s. The `.prg` shows the letters and the green border. The cartridge hangs with a wrong picture and never sets the border. Another map got as far as the border by luck. Spec 12.2 and the skill tell the user to give other screens, and the decision to drop E1019 stands, so this is not a finding against the branch. An error or a warning at the import would need a rule in the spec.
- **(d) The message names banked boards once they exist:** follows from the code.

## Checked, with no finding

- **The copy** (`platforms/c64/standard_startup.grousy`): 64 pages, after IOINIT has set `$01`, with interrupts off. Its pointer is cleared by RAMTAS's work, and RESTOR and `build.setup` come later. The 262,720 cycles in the comment and the test match a count of the loop.
- **Data at `$A000`** makes the image 16 KB, so it is in the ROM and in the copy.
- **E1012 on every board:** the size and the range are right on `standard` (C64 and Atari), `nrom`, `uxrom` and `mmc1`. A bank that is too full, and too many variables, keep their own messages.
- **The fields:** no use of `rules.full`, `startupCallsRom`, `function` in `forbid`, E1016 or E1019 is left in the sources, the schema, the packages or the skill. Only guide chapter 15 names `startupCallsRom`, which the spec session removes after the merge.
- **`Run.HasStartupFile`** also turns on the stand-ins for the NES and the Atari's cartridges. The NES has no `start`, `idle` or `routines`, so its runs do not change.
- **Simplicity:** the branch removes more compiler code than it adds, and the new code has no part that is not needed.

## Done when

- [x] The startup code copies the ROM before `build.setup`; always 16 KB, and `docs/status.md` says so.
- [x] `c64.kernal_off()` is allowed; E1019 and `function` are gone, from the schema too.
- [x] `rules.full` is gone; the message comes from the ROM areas, on every board, and names the boards with banks when there are any (suggestion 1 is about its fix).
- [x] `run.startupCallsRom` is gone, the board's and the platform's.
- [x] The skill: `c64.md`, `packages.md` and `codes.md`.
- [x] The VIC-II shows graphics from the copy in bank 2 (question 267 (b)).
- [x] Tests: the RAM equals the ROM when `main` starts, at 8 and 16 KB; the size message on each of the five boards.
- [x] In VICE, at 8 and 16 KB, the same picture as from a `.prg`: `kernal_off` with `set_irq`, `scroll.start()`, `sprites.start()` and `c64.stable()`.

After the merge, for the spec session: question 267, the cartridge sections of guide chapters 6 and 7, and chapter 15's fields.
