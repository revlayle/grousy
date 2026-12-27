# Follow-up review: Cartridges 1 follow-up (`cartridges-1-followup`)

Branch `cartridges-1-followup` at `5c69d4b6`. It covers what changed since the first review of this branch (`docs/reviews/cartridges-1-copy.md`, at `33460cf6`, verdict ready with one suggestion): the merge of `main`, which brought only that review file, and `4ec068d3`, the new error E1023.

Verdict: ready

The suggestion is fixed as it was described, with a test on each of the five boards. There is no must-fix item. There is one new suggestion, on a case where E1023's fix does not help.

What was run, on the branch:

- `dotnet test` in Debug: 14,711 compiler tests passed, 24 skipped, none failed; 51 CPU tests passed.
- Release: the cartridge, platform file, startup, NES, skill and benchmark tests, 622 passed, 7 skipped.
- Four small programs, three on boards with a divided ROM that ran out of room (finding 1 has two of them).

Not run: `GROUSY_REAL`. The change since the first review is on the path of an error only, so no image can differ. Not run either: the whole suite in Release and on the other targets, which `docs/status.md` reports.

## Findings

### 1. Suggestion: E1023 says to split a piece that would fit in an earlier part of the ROM

`src/Grousy.Compiler/Backend/Assembler.Layout.cs:149` (`LayInAreas`) fills the parts in order and never goes back to one it has left, as spec 8.4's "in the list's order" says. The new test for `DividedPiece` counts the free bytes of every part, also of those it has left. So a small piece gets E1023 when the last part is full and an earlier one is almost empty:

- Atari, `standard`: `data a` of 100 bytes, `b` of 8,180 and `c` of 500, in that order. The error: "'c' needs 500 bytes, and no program area has room for them in one piece ... Areas: $8000-$9FFB: 121 of 8188 bytes used ...; $9FFD-$BFF9: 8180 of 8189 bytes used (b). The free ROM of the board 'standard' would hold the rest of the program, but not in one piece. Make this piece smaller (split a table or a function in two)".
- NES, `nrom`: `data h: [u8; 1] @ $C100`, then `a` of 1,000 bytes, `b` of 16,000 and `c` of 500. The same, with 15,560 bytes free in `$8000-$C0FF`. Here the second half of the fix, to move `h`, does help.

On the Atari, splitting `c` in two halves of 250 bytes gives the same error, since 9 bytes are left after `b`. What helps is to declare `c` before `b`. Before `4ec068d3` the fix was "Make the program smaller", which was no better, so this is not a step back.

When one of the parts already left has room for the piece, the fix could say to put it before the piece that went on to the next part ("Move it before 'b' in the source"). The areas in the message already show the room. A test with the Atari program above would cover it. Making the layout go back to earlier parts would remove the case, but it changes the order that the spec gives, so it is a question for the spec session and not for this branch.

## Earlier review

- [x] Suggestion 1 of `cartridges-1-copy.md` (E1012's fix when one piece is too large for the free parts): fixed. All three programs named there now give E1023, and moving the data is suggested only when it would make a part large enough (not for the Atari's byte at `$9FFC`).
- There were no must-fix items.

## Checked, with no finding

- A program that is too large however it is divided is still E1012. On the C64 with data at `$A000`, 300 bytes that remain against 280 free ones give E1012.
- The new parameter of `AreasFull` does not change which errors the build retries (`GrousyCompiler.Build.cs`): with `JoinRom`, the joined layout is tried first, and E1023 comes from the last one.
- E1023 is in `MessageStages` and in the skill's `codes.md`.
- Question 267 has no new part that blocks. Its (c), `scroll`'s default screens over the copy, still needs an answer soon.

## Done when

The items of the roadmap entry were all met in the first review, and nothing since changes them: the copy, `c64.kernal_off()`, `rules.full`, `run.startupCallsRom`, the skill, the VIC-II check, the tests, and the pictures in VICE.

- [x] The tests pass.
- [x] The four programs run in VICE as they do from a `.prg` (checked at `33460cf6`; no generated code changed since).
