# Review: V1, Galaxy Stars on the NES, follow-up (`v1-galaxy-nes`)

Reviewed 2026-12-07, branch at `2035f7f`. Follows `v1-galaxy-nes.md` (ready, no must-fix, one suggestion). New since
then: `9e7d62a` (main merged), `8f98bbd` (the developer's three findings in Mesen, and the review's suggestion),
`2035f7f` (status).

## Verdict

Verdict: ready

- The three findings are fixed and each has a test that failed before the fix (status, item 6):
  HOW TO PLAY's star centred on its three lines, SCORING's supernova tile beside its two lines with two empty rows
  between items, and the whole player at the top of the playfield.
- The earlier review's suggestion is done: `raise_next` (6 cases, the carry out of 999999 included) and `add_acc`
  (6 cases, the wrap at 9999 included) are checked against C#.
- `dotnet test` in `../6502-language-dev` on `2035f7f`: 12,309 compiler tests passed, 16 skipped (`TERN_COMPARE` and
  the `TERN_REAL` checks), 0 failed; 50 CPU tests passed. The suite took 10 m 38 s on this machine.
- Still no change outside the NES front end, its tests and the game's docs: `git diff main...v1-galaxy-nes` on `src`,
  `examples`, `validation/c64`, the shared `src/*.tern` and the `c64`, `atari` and `apple2` folders is empty.
- No must-fix items, no suggestions. The developer still has to approve one done-when item in Mesen: the markers,
  the messages and the HUD, and the provisional colours. `docs/status.md` says that approval comes after these fixes.
  Merge after the developer approves it.

## Findings

None.

## What was checked

- **The player at the top** (`sprites.add_object`, `src/nes/sprites.tern:170-174`): `top = y + PF_LINE` (32) wraps,
  and a half is shown when its line is in `TOP_LINE` (24) to 239. I traced each band of `y`:
  - y 248-255: both halves shown from line 24 or later. This is the fixed case; the old check hid them.
  - y 232-247: only the lower half is shown, which is right.
  - y 224-231: hidden. These frames are wholly above the playfield.
  - y 208-223 (below the playfield): the halves land on lines 240 and up, or wrap below 24. Hidden.

  Removing the check therefore shows no frame that should stay hidden. Lines 24-31 are the empty row 3 under the HUD
  row, so a sprite there touches neither the HUD nor the split: the split waits only on sprite 0's hit, on the HUD's
  E. `Galaxy_stars_shows_the_whole_player_at_the_top_on_the_nes` holds up and finds the player's sprites on both
  halves, 16 lines apart.
- **HOW TO PLAY's star** (`art.candidate_pixel`, `art.page_star`, `pages.how_to_play`):
  - The 6 tiles take the white variant of star shape 1, moved down 4 lines. Tile row `(k - PAGE_STAR) / 2` and column
    `% 2` map to source line `row * 8 + r - 4`; lines outside 0-15 are blank. The source character is
    `VARIANT_W + 4 * shape + (y / 8) * 2 + column`, which is below `LOGO_ORANGE`, so the variant path draws it.
  - Drawn in char rows 6-8, so its middle is line 60, the middle of rows 6-8.
  - Its cells are (5,6) and (7,8). Neither is shared with the explosion's cells, which start at row 9. Both are
    yellow.
  - 247 of 256 tiles are used.
- **SCORING** (`pages.scoring`): the text rows are 1, 3-4, 7-9, 12, 15, 18-19, so every item after the first has two
  empty rows before it. The supernova star (cell rows 3-4) sits beside its lines. `SCORE_HOSTILE_Y` and the chain's
  values moved up with the text. The single-char icons (time, multiplier, lives) stay on their own row, as on the
  C64; the test checks that. I looked at the rewritten `expected/mesen-scoring.png`: the layout is as described.
- **The tests:**
  - `Galaxy_stars_lines_up_its_page_icons_with_their_text_on_the_nes` measures painted lines in the PPU's nametable
    and CHR, not the source's row numbers. It checks each tile picture against the text group it overlaps (within 2
    pixels) and that each picture uses one palette.
  - The BCD tests take `raise_next`, `add_acc` and `digit_add` from the file itself (`FunctionText`), so they follow
    any change to it. They compare with decimal sums in C#.
- **The known result:** `expected/nes-frame-2700.txt` changed only in the player's x and frame and the camera (80 to
  78). The removed check changes `render`'s cycles, and the demo follows them, as the commit says; the HUD, cells and
  attributes are unchanged.
- **Provisional choices:** the same as in the first review (colours, markers, HUD columns, pages' wording, question
  213). All are cheap to undo; none needs to be blocking.
- **Methods:** none over 100 lines in the new Tern or C#.

## Done when

- [x] Galaxy Stars builds for the NES (MMC1, 32 KB; the logic's variables fit, in the board's RAM).
- [x] Its known results in the test suite's emulator (`expected/nes-frame-2700.txt`, rewritten for the cycles).
- [x] Its known result in Mesen with `TERN_REAL=1` (`expected/mesen-scoring.png` rewritten and looked at by the coding
  session; not rerun here).
- [x] The playfield scrolls, the HUD held still by a sprite 0 split.
- [x] Markers for off-screen hostiles, the quasar and stars; tested on each side.
- [x] The centre messages centred within 4 pixels, the camera still, the tiles restored after.
- [x] The HUD whole within the 256 pixels and out of the top and bottom 8 lines.
- [x] 50 ticks a second at 60 Hz and at 50 Hz.
- [ ] The developer has approved the markers, the messages and the HUD in Mesen: waiting (`docs/status.md`). The
  developer's first look found three glitches, now fixed; approval comes after them.
- [x] Its `README` and `gaps.md` are updated (now with "The developer's findings in Mesen" and gap 36's new tests).
- [x] The C64, Atari and Apple II builds and smashy smashy are unchanged.
