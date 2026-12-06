# Review: V1, Galaxy Stars' Atari multicolour HUD and fixes, follow-up (`v1-galaxy-atari-hud`)

Reviewed 2026-12-06, branch at `c2ec998`. Since the first review (`v1-galaxy-atari-hud.md`, at `7d7a229`, not ready): a merge of `main` (`30b5b5b`, which brings the review and decision `6b44d07`), the fix for finding 1 (`d59b2cd`) and the docs (`c2ec998`).

## Verdict

Verdict: ready

The earlier review's must-fix (SCORING's icons) is fixed and tested, and its suggestion is done. `dotnet test` in `../6502-language-dev` on `c2ec998`: 12,267 compiler tests passed, 14 skipped (`TERN_COMPARE` and the `TERN_REAL` checks), 0 failed. The code is ready. One done-when item is left, and only the developer can do it: approve the HUD's pictures and, since finding 1, SCORING's (`docs/status.md` "Waiting" lists the files). Merge after that approval, not before.

## Earlier review's findings

1. **Must fix, SCORING's single-character icons: fixed.** `video.tern` replaces `PAGE_TIME`, `PAGE_LIVES` and the font's X with `PAGE_ICONS` (6 codes after the logo), made in `set_b_byte()` by `hud_icon_byte((c - PAGE_ICONS) * 8 + row)`. That indexes `icon_lines` the same way as `hud_set`'s icons: time, multiplier, lives in that order, matching `ICON_TIME`, `ICON_MULT` and `ICON_LIVES`. `pages.tern` `put_char()` writes `ch` and `ch + 1` (columns 4-5). The text still starts at column 9. `BURST_FIRST` moves up 4 and `LOGO_HIDDEN` ends at 126, under 128 (`..._switches_message_rows_to_the_font_set` checks `46 + 40 + 9` and the bound). The new test `Galaxy_stars_on_the_atari_shows_the_huds_icons_on_scoring` compares each icon's set B bytes with `hud_set`'s and checks columns 6 and 9. The lives icon uses value 3 (PF2), as the old `PAGE_LIVES` did, so its colour on the page row is unchanged. The rewritten Altirra shots (PAL 800, NTSC 800XL) show the hourglass, the small x and the yellow star, with the text where it was. Question 212 is updated: 1 code free, so the quasar's 2 do not fit and `hud_set` stays.
2. **Suggestion, `hud_set`'s unset codes: done.** A note at its declaration says only code 0, the font and the icons are set.

## Findings

None.

## Provisional choices

- **Question 212, `hud_set`** (not blocking): still cheap to undo (free 1 burst code and the HUD can use set B). Its numbers are now correct. Not blocking.

## Done when

- [ ] The developer has approved the HUD's pictures (PAL and NTSC) and SCORING's: waiting, by design (`docs/status.md`).
- [x] Both bugs' tests pass (unchanged since the first review).
- [x] Galaxy Stars builds and gives its known results in the test suite's emulator. Altirra checks with `TERN_REAL=1` passed (PAL, NTSC) with the new shots, per `docs/status.md`; not rerun here.
- [x] Its `README` (22,468 bytes) and `gaps.md` are updated.
- [x] Smashy smashy and the C64, Apple II and NES builds of Galaxy Stars are unchanged: the fix touches only `src/atari/`, the Atari test, `expected/` and docs.
- [x] Roadmap scope: the pages use the HUD's 2-character icons. The other items were done at the first review.
