# Review: V1, Galaxy Stars' Atari colour in ANTIC mode 4, the front end (`v1-galaxy-atari-colour-front`)

Reviewed 2026-12-05, branch at `0f3ac49` (from `main` at `c79a979`, `main` merged again at `9ec3d2b`).

## Verdict

Verdict: ready

The branch builds all four of the developer's choices (decision 2026-12-05, "the choice") into the Atari front end: the art spread over PF0-PF3, the palette per character row (assembly heads and an assembly body, as the "interrupt prologue control, later" decision asks once the body measured past 5%), colour cycling in the VBI with cyan's step moved, the title's scan-line gradient, and every colour (the sprites' included) from a PAL or an NTSC table chosen at start-up. The frame time misses the bar on NTSC, which the developer accepted as built (question 211). No compiler, library or shared-logic change. `dotnet test` in `../6502-language-dev` on `0f3ac49`: 12,264 passed, 14 skipped (`TERN_COMPARE` and the `TERN_REAL` checks), 0 failed. Both expected Altirra shots (PAL and NTSC SCORING) were looked at: the stars, the hostile and the text are as described. The findings below are suggestions; none breaks the game as built.

## Findings

1. **Suggestion: the DLI vectors are written as two bytes from the main program while DLIs read them.** `validation/all/galaxy-stars/src/atari/video.tern:591-608` (`update_sets()`, called from `to_set_b()`, `set_all_rows()` and `gradient_bits()` in the main program) writes `head_lo[row]` and then `head_hi[row]`, and `dli_body` copies both into `VDSLST`. It is safe today only because `dli_fast` (`$6549`), `dli_chg` (`$655C`) and `dli_grad` (`$6574`) are on one page (`dli_hud`, `$649E`, is only ever written to row 1). If a later change moves one of them across a page boundary, a DLI that falls between the two stores loads a vector with the new low byte and the old high byte and jumps into the middle of other code. Fix: assert in `ValidationTests.GalaxyAtari.cs` (the test that checks `head_lo`/`head_hi`, or the build test) that the three heads share a high byte, or keep the heads together and say why in a comment.

2. **Suggestion: the skill's row-palette example says no `WSYNC`, while Galaxy Stars' heads use one.** `.claude/skills/tern/atari.md` (the new "A palette per character row" section): "no `WSYNC` here, since waiting for the next line would be too late". `WSYNC` waits only for the end of the current line, and `dli_fast`/`dli_chg`/`dli_hud` (`video.tern:651-691`) write it 12 cycles in, then store PF2/PF3 in the horizontal blank before the next row. Without it the example's store lands partway along the row's last scan line (the DLI starts that line, and the visible playfield begins about 24 cycles in), so the colour changes partway across that line. Fix: show the example with `sta atari.antic+10` before the stores, as the game does, and say the budget is to reach `WSYNC` within about 26 cycles; or explain why the example leaves it out.

3. **Suggestion: `gradient_bits()` changes the even rows' DLI bits mid-frame, before the VBI updates `skip[]` and the odd bits.** `video.tern:839-861` runs from the main program (`title.run()`, start and end). The even rows 4, 6, 10, 12 and 14 lose or gain their bits at once and `head_lo[3]`/`[10]` change, but the odd rows' bits and `skip[]` follow only in the next VBI's `odd_dlis()`. For that one frame the DLIs below the change load the wrong rows' colours. If an odd row from 3 to 7 still has its bit on (a set change or a sprite group from the screen before), its DLI fires during `grad_dli`'s 40-line loop. The NMI comes in again through `dli_grad`, and the nested `gradient()` overwrites the outer one's static locals. Each case lasts one frame and the logo is still blank then, so nothing visible was found. Fix: set the even bits in `odd_dlis()` (the VBI) as well, keyed on `gradient_on`, so all the bits and `skip[]` change together.

4. **Suggestion: the title's gradient assumes no sprite groups inside the logo's rows.** `grad_dli` (`video.tern:781-815`) applies every group up to row 9 at the end of row 2, and `odd_dlis()` (`video.tern:627-629`) turns the odd rows 3-14 off whatever their groups. Today the title has 5 objects for 5 slots, so `place()` makes no groups and nothing moves early. A sixth object on the title would be moved up to 40 lines early with no warning. Fix: a comment at `FLIERS` in `title.tern` (or at `grad_dli`) saying the title must keep to one object per slot while the gradient is on.

5. **Suggestion: a colour slot ORed into a character code.** `validation/all/galaxy-stars/src/atari/pages.tern:84`: `put_tile(11, 0, video.SWELL_SMALL | video.SWELL_SMALL_COLOR)`. `SWELL_SMALL_COLOR` is now a slot (`SL_YELLOW`), not an inverse bit, and this works only because that slot is 0. Lines 83 and 111 dropped the OR for the star tiles; do the same here.

6. **Suggestion: the last DLI reads past `head_lo`/`head_hi`.** `head_lo`/`head_hi` have `ROWS` (25) entries. The DLI at the end of row 23 (or at the end of row 22 when row 23's is off) works out values for row 25 and loads `head_lo[25]`/`head_hi[25]`, the bytes after the tables, into `VDSLST`. It is harmless, since no DLI comes before the VBI sets the vector again, but it reads outside the tables without saying so. Fix: give the two tables `ROWS + 1` entries (as `row_set`), or add a comment.

Not a finding: `atari/video.tern` is 1,454 lines, past the convention's 1,000; `docs/status.md` lists it under Known limitations, with a way to split it.

## Provisional choices

- **The spread keeps each kind's body on PF2/PF3** (`spread_perm`, swapping only core and glow). Not blocking, cheap to undo (one table), and the reason is sound: the test's spread hid the row palette's colour. No change needed.

## Earlier reviews

This branch had no review before. The test's reviews (`v1-galaxy-atari-colour.md`, `-followup.md`) were ready and left nothing open for the front end.

## Done when ("V1: Galaxy Stars' Atari colour in ANTIC mode 4", after the choice)

- [x] All four built: the spread, the row palette with an assembly head before `WSYNC` (`CHBASE` first on set-change rows, in `dli_chg`/`dli_hud`), cycling as tested with cyan's step to hue 8 on PAL (`$9C` to `$8C`), and the title's PF2 gradient with the colour band still rolling.
- [x] Colours per video standard from `PAL` at start-up, the sprites' included (`set_sprite()` maps C64 colour numbers through `c64_pal`/`c64_ntsc`).
- [x] The DLI body measured, Tern against assembly (114/89 and 165/132 cycles), made assembly past 5%, both numbers and gap 35 in `gaps.md` (decision "interrupt prologue control, later").
- [x] Known results rewritten: `expected/atari-frame-2400.txt`; the Altirra SCORING shots, PAL rewritten and NTSC new with its own `TERN_REAL` test; both looked at.
- [x] Frame time measured again on PAL and NTSC (`gaps.md` table); NTSC misses the bar, accepted as built (question 211). The attract cycle has only a partial comparison (120 s on PAL), as `gaps.md` says.
- [x] `README`'s numbers (23,400 bytes, the checks, the frame time).
- [x] The skill's Atari page has the palette per character row, measured (`rowpal.tern`, checked by `SkillTests`); see finding 2 on its `WSYNC` prose.
- [x] No compiler or library change; the shared logic and the other front ends unchanged.
- [x] `dotnet test` passes.
