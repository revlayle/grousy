# Review: V1, Galaxy Stars' Atari multicolour HUD and fixes (`v1-galaxy-atari-hud`)

Reviewed 2026-12-06, branch at `7d7a229` (from `main` at `937b0c9`; `main` has since gained `6b44d07`, which adds the pages' icons to this milestone's scope).

## Verdict

Verdict: not ready

The two bug fixes, the HUD in mode 4, the pages' sprites, `altirra-shot.ps1` and the known results are done and correct. `dotnet test` in `../6502-language-dev` on `7d7a229`: 12,266 compiler tests passed, 14 skipped (`TERN_COMPARE` and the `TERN_REAL` checks), 0 failed (the CPU tests' line was outside the captured output). One roadmap item is not done: the roadmap (since `6b44d07`, decision 2026-12-06) says the pages use the HUD's 2-character icons, SCORING's time, multiplier and lives in place of `PAGE_TIME`, `PAGE_MULT` and `PAGE_LIVES`. The branch started before that change, so it still has the old single-character icons on SCORING. The developer's approval of the HUD's pictures is also still open (a done-when item, `docs/status.md` "Waiting"). It should come after the fix, so one set of pictures covers both the HUD and SCORING.

## Findings

1. **Must fix: SCORING still uses the single-character page icons.** `validation/all/galaxy-stars/src/atari/pages.tern:120-122` puts `video.PAGE_TIME`, `video.PAGE_MULT` and `video.PAGE_LIVES` (`video.tern:373-375`: two 4-pixel characters from `chars.bin` and the font's X). Roadmap, "The HUD in mode 4": "The pages use the same 2-character icons (SCORING's time, multiplier and lives, in place of `PAGE_TIME`, `PAGE_MULT` and `PAGE_LIVES`)". Failing case: the SCORING page in either Altirra shot shows the old narrow hourglass and the font's X, not the HUD's hourglass and small x. Fix: draw the three icons on SCORING from `icon_lines` in two characters each, with the multiplier icon in place of the X, and remove `PAGE_TIME`, `PAGE_MULT`, `PAGE_LIVES` and their branch in `set_b_byte()`. Then check the text after each icon still fits, since each icon is now one column wider, and rewrite the Altirra SCORING shots (PAL, NTSC). Room: set B frees `PAGE_TIME` and `PAGE_LIVES` (2 codes) and has 5 free (123-127), so 7 codes for the 6 the three icons need. SCORING's rows are in set B, so the icons must be there, not only in `hud_set`. This changes question 212's numbers: the HUD's 8 icon characters, the quasar's included, are still one more than set B can hold, so `hud_set` stays unless one more code is freed. Update question 212 to say so.

2. **Suggestion: `hud_set` leaves codes 1 to `FONT_FIRST - 1` and those after the icons unset** (`video.tern` `init()`, `mem.fill(addr(hud_set), 0, 8)`). The comment says the HUD shows no code there today, which is true: `hud_text` goes through `font_char`, the digits through `FONT_DIGITS`, and `hex_digit` through `hex_code`. But a later write of a set A code to the HUD (for example `CHAR_SPACE`'s neighbours) would show whatever `noinit` memory holds, and differently from run to run. A one-line note at `hud_set`'s declaration, saying only codes 0, the font and the icons are set, would make that clear. Blanking the whole set moved the demo by a frame (`gaps.md`), so a comment is the cheap fix.

## Checked and correct

- **The crash at start** (`start_frame_irq()`, `video.tern:1450-1456`): one read of `VCOUNT` per pass, `vcount - 116 < 8` (lines 232-247), after the last DLI (row 24 ends before line 232) and before the VBI at line 248. If the VBI comes between the loop and `set_dli()`, it runs first and sets the chain, which is also safe. `AtariChips`' new `startCycle` moves the clock, `_checkedLine` and `WSYNC` consistently and is 0 for every other test. The test starts at every eighth line and checks every DLI vector for 12 frames. `docs/status.md` says it fails without the fix.
- **Rows back in set A** (`draw_playfield()`): `update_sets()` only when a row changed. It is called from the main program during play, the same as `to_set_b()`, so the earlier review's case (the gradient shown) cannot happen. The test clears galaxy 1 and checks all 24 rows 200 frames into galaxy 2.
- **The HUD:** `hud_icon_byte()` puts pixels 4-3 in the left character's pixels 2-3 and pixels 2-0 in the right one's pixels 0-2, as decided. Value 3 (PF2) for lives, whose PF2 on the HUD row is the shadow `color[2]`, set to the standard's yellow in `start_frame_irq()` after `c64_col` is chosen and copied in the VBI. The column moves (each value one column right) are consistent across `hud_time`, `hud_mult`, `hud_lives`, `hud_invincible` (3 columns cleared) and the layout comment. `hex_digit` maps A-F to the font's letters.
- **The pages' sprites:** `TEXT_MID` = 7 - 10 = -3 applied to all four `_Y` constants. The changed sprite 7 line in `expected/atari-frame-2400.txt` (166 to 173) is that same shift, a stale shadow.
- **`altirra-shot.ps1`:** turns only `X:/Program Files/Git/<one component>` back into a switch, so a real path argument (the `.xex`, the shot) is not touched.
- **Unchanged builds:** the diff touches only `src/atari/`, the Atari tests, `expected/`, the README, `gaps.md` and the script. The shared logic and the C64 front end are untouched, so smashy smashy and the C64, Apple II and NES builds are unchanged.

## Provisional choices

- **Question 212, `hud_set`** (not blocking): cheap to undo, and the 1 KB was already `hud_font`'s. Not blocking. Its numbers need updating after finding 1.

## Done when

- [ ] The developer has approved the HUD's pictures (PAL and NTSC): still waiting (`docs/status.md`), and SCORING changes with finding 1.
- [x] Both bugs' tests pass (and fail without their fixes, per `docs/status.md`).
- [x] Galaxy Stars builds and gives its known results in the test suite's emulator. Altirra with `TERN_REAL=1` on PAL and NTSC passed per `docs/status.md` (not rerun here); to be redone after finding 1.
- [x] Its `README` and `gaps.md` are updated (22,428 bytes; the batch's section in `gaps.md`).
- [x] Smashy smashy and the C64, Apple II and NES builds of Galaxy Stars are unchanged.
- [ ] Roadmap scope: the pages use the HUD's 2-character icons (finding 1). The other items (two fixes, HUD in mode 4, `hud_font` replaced, the pages' sprites, `altirra-shot.ps1`, frame time no worse on the galaxy 21 demo: PAL 7,376 against 7,262 ticks, NTSC 7,247 against 7,251) are done.
