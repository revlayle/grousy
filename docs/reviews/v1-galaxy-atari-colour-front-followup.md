# Follow-up review: V1, Galaxy Stars' Atari colour in ANTIC mode 4, the front end (`v1-galaxy-atari-colour-front`)

Reviewed 2026-12-05, branch at `6fdf23e` (the first review was at `0f3ac49`; since then `e50f084` merges `main`, `d596509` fixes the six suggestions, `6fdf23e` updates `docs/status.md`).

## Verdict

Verdict: ready

The first review was ready with six suggestions and no must-fix items. `d596509` fixes all six, each as the review asked or in an equal way. The change to the gradient's DLIs, the only one that affects how the game runs, is correct: the even rows' bits, the heads of rows 3 and 10, the odd rows' bits and `skip[]` now all change together in the VBI's `odd_dlis()`. Before, the main program changed some of them mid-frame. `dotnet test` in `../6502-language-dev` on `6fdf23e`: 12,264 compiler tests passed, 14 skipped (`TERN_COMPARE` and the `TERN_REAL` checks), 0 failed; 50 CPU tests passed. The build grows from 23,400 to 23,472 bytes, and the README and `gaps.md` say so. `expected/atari-frame-2400.txt` is unchanged, as it should be, since play does not use the gradient. One new suggestion, about a case no caller reaches today.

## Findings

1. **Suggestion: `update_sets()` called while the gradient is shown would give one frame of wrong row colours.** `validation/all/galaxy-stars/src/atari/video.tern:584-600`. After the fix, `update_sets()` always writes `dli_fast` or `dli_chg` to the heads of rows 3 and 10, and only the next VBI's `odd_dlis()` puts `dli_grad` back. Until then the display list still has the gradient's bits (the even rows 4-14 off, apart from 8). So the DLI at the end of row 2 runs `dli_fast`, whose `dli_body` counts rows one DLI at a time. `skip[]` covers only the odd rows, so the next DLI comes at the end of row 8 while `dli_next` says row 4, and rows 9-24 get the colours (and `CHBASE`) of the wrong rows for that frame. No caller reaches this today. The title switches every row to set B (`text_screen()`) before `gradient_bits(true)`, so `to_set_b()` returns early for its messages, and `title.run()`, `pages.tern` and `main.tern` all call `wait_frame()` before `clear_screen()` after `gradient_bits(false)`. It is a trap for a later change, such as a title message on a row in set A. Before the fix, `update_sets()` picked `dli_grad` itself, so this case could not happen. Fix: in `update_sets()`, use `dli_grad` for rows 3 and 10 when `grad_shown` is true (not `gradient_on`). `grad_shown` is written only in the VBI, together with the display list's bits, so the heads would always match the bits.

## Earlier review's findings (`v1-galaxy-atari-colour-front.md`)

All six were suggestions; each is fixed:

1. DLI vectors written as two bytes: `ValidationTests.GalaxyAtari.cs:62-63` checks that `dli_fast`, `dli_chg` and `dli_grad` share a high byte, and `update_sets()`'s comment says why. Fixed. (`odd_dlis()` writes the heads in the VBI, where no DLI can come in between its two stores.)
2. The skill's `WSYNC` prose: `rowpal.tern`'s head stores to `WSYNC` before PF2, and the prose, the budget (reach `WSYNC` within about 26 cycles) and the listing excerpt match. `SkillTests` passes. Fixed.
3. `gradient_bits()` mid-frame: it now sets only `gradient_on`, `pal2[3]`/`pal2[10]` and `odd_due`, and `odd_dlis()` changes the even bits (when `grad_shown` differs from `gradient_on`) and the two heads. Fixed. `pal2[3]`/`pal2[10]` still change from the main program, so for one frame the DLI at the end of row 2 or row 9 may load the gradient slot's colour (gradient going on) or yellow (going off). The logo is blank at the start and the screen is cleared at the end, so nothing shows. Not a finding. See finding 1 for the case the move opens.
4. Sprite groups inside the logo: a comment at `FLIERS` (`title.tern:25-26`). Fixed.
5. A slot ORed into a char code: `pages.tern:84` puts `SWELL_SMALL` alone. Fixed.
6. Reads past `head_lo`/`head_hi`: both have `ROWS + 1` entries, with a comment. Fixed.

`dl_op()` lost its last caller and is removed. `docs/status.md` updates the line count of `atari/video.tern` (1,468) under Known limitations.

## Provisional choices

- **The spread keeps each kind's body on PF2/PF3** (`spread_perm`): unchanged since the first review. Not blocking, cheap to undo.

## Done when ("V1: Galaxy Stars' Atari colour in ANTIC mode 4", after the choice)

- [x] All four built: the spread, the row palette with an assembly head before `WSYNC`, cycling with cyan's step moved, the title's PF2 gradient (its DLIs now changed in the VBI).
- [x] Colours per video standard from `PAL` at start-up, the sprites' included.
- [x] The DLI body measured, Tern against assembly, made assembly, numbers and gap 35 in `gaps.md`.
- [x] Known results: `expected/atari-frame-2400.txt` unchanged by the fixes; the Altirra SCORING shots (PAL and NTSC) pass with `TERN_REAL=1` per `docs/status.md` (not rerun here).
- [x] Frame time measured on PAL and NTSC; NTSC accepted as built (question 211). The fixes add VBI work on the title only and were not measured again, which is reasonable.
- [x] `README`'s numbers (23,472 bytes).
- [x] The skill's Atari page has the palette per character row, now with `WSYNC`, checked by `SkillTests`.
- [x] No compiler or library change; the shared logic and the other front ends unchanged.
- [x] `dotnet test` passes.
