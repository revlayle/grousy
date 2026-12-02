# Review: V1, Atari treasure colours (set C, without the marks)

Branch `v1-treasure-colours` (`a228eb1`), from `main` at `5eec03e`. Reviewed 2026-12-02.

Verdict: ready

The branch puts the developer's choice from the treasure colours test into smashy smashy on the Atari: set C,
without the marks. The change is small and does what it says: `atari/video.tern` recolours each treasure's body at
compile time (`treasure_row()`), and only the gold treasures keep the high bit in `tile_char`. `draw_tile()`,
`pages.put_tile()` and `highlight_tile()` are unchanged, and the program is the same size (22,095 bytes). No
compiler, library or test code changed; only the Atari validation's expected frame was rewritten.

`dotnet test` on the branch (in `../6502-language-dev`, at `a228eb1`): 12,135 compiler tests passed (7
skipped: `TERN_COMPARE` and the six `TERN_REAL` checks), 50 CPU tests passed; 7 m 6 s for the compiler tests.

The change is not in `docs/decisions.md` or the roadmap yet. The roadmap's test says a spec session records the
developer's decision and schedules the change; here the developer asked for the change directly, and
`docs/status.md` says the spec session still has to record it. That is for the spec session, not a finding against
this branch.

## What I checked

- **The recolouring** (`video.tern:207-235`). Treasure characters are 16-75 in this charset (`TILE_TREASURE_0_TL`
  80 less `TILE_FIRST_CHAR` 64), four to a treasure in the order `draw_tile()` uses (top left, top right, bottom
  left, bottom right), so `(c & 2) != 0` is the bottom half and `(c >> 2) % 5 + 1` the type in its tier. Each
  2-bit pixel is mapped on its own, so the bit order within the byte does not matter. Value 3 becomes 1 (PF0, dark
  grey) for type 1 and the top of type 3, 2 (PF1, silver) for type 2, and stays 3 for the rest: PF2 (red) for the
  bottom of type 3 and for type 4, PF3 (gold) for type 5, whose `tile_char` entries (treasures 4, 9, 14) are the
  only ones with `INVERSE`. The C64's colours for the types are green, cyan, purple, red and yellow
  (`assets.tern`), so red and gold land on the C64's red and yellow.
- **Byte for byte with the scratch build.** Built `src/main.tern --target atari` with the branch's compiler and
  compared `video.chars_coloured` (608 bytes, `$6F34`) with `video.chars_marked` in
  `C:\game-dev\treasure-colours\out\C-nomarks-level1.xex` (`$6F42`): the same. 138 bytes differ from
  `data/chars.bin`, all in characters 16-65; the gold treasures and type 4 of the last tier keep their bytes, as
  expected.
- **Nothing else reads the high bit of a treasure.** `INVERSE` is used only in `tile_char`, `highlight_tile()` (the
  fast-fall target, always a brick, as the test's review found) and the HUD flash. The SCORING page draws through
  `pages.put_tile()` with the same `tile_char`.
- **Pictures.** Looked at `800-pal-C-nomarks-show.png`: the five types are told apart in every tier, apart,
  touching side by side and stacked, and the red in the row above the floor stays red.
- **The expected frame** (`expected/atari-frame-2500.txt`): four screen rows change, the high bit going from
  `$9C`-`$9F`, `$90`-`$93` and `$98`-`$9B` to `$1C`-`$1F`, `$10`-`$13` and `$18`-`$1B`, that is treasures 3, 0
  and 2. Every other byte of the frame is the same, so the play is unchanged.
- **Docs.** README's Atari paragraph and the new note at the end of `gaps.md` match the code.

## Findings

1. **Suggestion.** `docs/status.md` (the branch's "Current" entry) says the expected frame's 4 rows change for "the
   dark grey and silver treasures' high bit". The frame has no silver treasure: the changed tiles are treasures 0
   (dark grey), 2 (dark grey over red) and 3 (red), all of which lose the high bit against `main`, where every
   treasure had it. Write "the dark grey, dark grey over red and red treasures' high bit".

## Done when

This change has no roadmap entry of its own; the roadmap's test ends with "add the colours (and whether to keep the
marks)", which this branch does as the developer chose.

- [x] The five looks of set C are in the game: dark grey, silver, dark grey over red, red, gold.
- [x] Without the marks.
- [x] The characters match the scratch build the developer chose from.
- [x] No cost in `draw_tile()` or `pages.put_tile()`; the program is the same size.
- [x] The validation's expected frame is rewritten, and only the treasures' high bit changes.
- [x] README and `gaps.md` describe the new look.
- [ ] The decision is recorded in `docs/decisions.md` and the roadmap (the spec session's step).
