# Review: Galaxy Stars split, shared logic and a `c64/` front end (`v1-galaxy-split`)

Branch `v1-galaxy-split` (9 commits, `317c105`..`e55740e`, from `main` at `a58f2af`). Roadmap V1, "Then Galaxy
Stars on the Atari, the Apple II and the NES", first batch: "a batch that splits the C64 port into shared logic
and a `c64/` front end, with its known result and `compare.py` runs unchanged".

## Verdict

Verdict: ready

- The split is done the way smashy smashy's was: `main`, `game`, `demo`, `stars`, `explode`, `hostiles`,
  `player`, `quasar`, `score` and the new `tilemap` in `src/`; `video`, `input`, `sound`, `assets`, `title` and
  `pages` in `src/c64/`, found through the platform folder (spec 2.2). No shared module imports `c64` or places
  anything at a literal address; the new test `Galaxy_stars_shared_modules_name_no_machine` guards that.
- The known result is unchanged: `expected/frame-3000.txt` is not touched and `Galaxy_stars_plays_its_demo`
  passes.
- I ran `compare.py` myself against the Prog8 build (`C:\game-dev\galaxy-star\build`), with the branch's compiler
  and a fresh py65: `--scenario game` gives **all frames the same** and 4,727 cycles per play frame (Prog8 5,586),
  the status's numbers; `--scenario stars` with `src/check_stars.tern` gives **all results the same**. The build is
  18,605 bytes (`.prg` 18,607 with the load address), as the README says.
- `dotnet test` on the branch (coding worktree at `e55740e`): 12,260 passed, 12 skipped (`TERN_COMPARE` and the
  eleven `TERN_REAL` checks), 0 failed.
- No compiler, library or benchmark change, so no listing or benchmark checks apply.

## Findings

No must-fix items and no suggestions. What I checked, for the record:

- **Behavior kept where logic moved into the front end.** `stars.hit` used to index `hit1_color` /
  `hit2_color` by `star_color[kind] & 7`; it now reads `video.star_hit1` / `star_hit2` by kind, built by const
  fns over the same `assets.TILE_STAR_n_COLOR`. For each colour the tables give the old value (`hit1`: 7 -> white,
  else yellow; `hit2`: white or yellow -> cyan, else white), and the `| MC` that `set_color` / `set_look` used to
  add is now in every colour they are passed (`star_hit*`, `SWELL_*_COLOR`, `WARNING_COLOR`, `star_color`), so
  `shown[]` holds the same bytes as before. `color_tile` / `look_tile`, `explosion_start` / `explosion_step` and
  `draw_hostiles` are the old code with the names qualified (`tilemap.row_start`, `explode.cover`,
  `hostiles.x+hostiles.MAX`, ...). `score.update_high()` moved from `title.game_over` to `main` just before it,
  the same order. The compare runs above confirm all of this frame by frame.
- **Provisional choices** (status, "Choices made"). The front end places `tilemap.tiles` and `explode.cover`
  (`video.TILES_AT`, `COVER_AT`) only so that `compare.py` finds them; each later front end must name an address
  for both. That is cheap to undo (two `@` clauses) and fits the NES batch, which must put the logic's variables
  in `mmc1`'s work RAM anyway, so it stays non-blocking. The front end owning the art, colours and the
  assembly that mixes drawing with logic state (`explosion_start` counting `cover` and listing caught stars) keeps
  the C64's frame time; the README's "front end's interface" lists what the next platform folder must provide,
  including those side effects. `input.seed_random` writing `stars.rnd_*` matches smashy smashy's
  `levelgen.rnd_*`.
- **Not caught by the guard test, and documented:** the messages in `game.tern` and `demo.tern` are
  `screen"..."` strings (C64 screen codes), and a message's place is a cell of a 40 x 25 screen. The README says
  so, as smashy smashy's does; how the Atari front end takes them is the next batch's work.
- **Gap 34** (a function whose body is one call compiles to `jsr` / `rts`, not `jmp`) is real, measured (12
  cycles a frame for `hostiles.draw`) and logged in `gaps.md` for a spec session to sort; it needs no change here.
- **Tests:** the one new test is not C64-only, reads only files, and the status records it failing on an added
  `var bad: u8 @ $C800`. No new language feature or error, so no emulator or error tests are owed.

## Done when (roadmap V1, the split batch)

- [x] The C64 port is split into shared logic (`src/`) and a `c64/` front end (`src/c64/`), with platform
  folders (spec 2.2).
- [x] Its known result is unchanged (`expected/frame-3000.txt` untouched; `Galaxy_stars_plays_its_demo` passes;
  the VICE check passed with `TERN_REAL=1` per the status, not rerun here).
- [x] `compare.py` runs unchanged: `--scenario game` all frames the same (7 runs), `--scenario stars` all
  results the same, rerun by this review.
- [x] Bytes and cycles recorded in the README and `gaps.md` (18,554 -> 18,605 bytes; 4,718 -> 4,727 cycles per
  play frame).
- [x] New gaps go in `gaps.md` (gap 34).
- [x] `dotnet test` passes.
