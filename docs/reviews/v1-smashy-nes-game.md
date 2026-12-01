# Review: V1 batch 5, smashy smashy on the NES

Branch `v1-smashy-nes-game` at `92e2236`, against `main` at `90dd7a7`. Roadmap V1 (smashy smashy, NES); decisions
2026-11-22 (questions 188-189), 2026-11-23 (190) and 2026-11-30 (196). The branch changes the example, the test harness
and its tests, the skill and the status. It makes no compiler or library change.

## Verdict

Verdict: not ready

There is one must-fix, and it needs a decision, not code. The scrolling playfield (the first choice in question 207)
was built as a non-blocking guess, but the status's own entry says it is more than a small change to undo. The workflow
makes such a choice blocking, so the spec session has to answer it before the merge. If the answer is "as built",
nothing in the game has to change for this finding. I found no error in the front end, the NMI handler, the tests or
the known results. There are also three suggestions, all about text.

What I ran:

- **`dotnet test`** (the coding worktree): 12,087 compiler tests passed and 7 were skipped. These are the status's
  numbers. The output I kept did not include the CPU tests' count.
- **The tests without the C64 ones**, with `TERN_TARGET` nes, atari and apple2: 11,415 passed and 2 were skipped on
  each. I left out the tests with "Smashy" in their name here. The status says the whole suite was not run on these
  targets.
- **The Mesen SCORING check** (`TERN_REAL=1`): passed. The name filter I used matched two more tests, which also
  passed. I did not run the checks in the other emulators.
- **The builds:** the C64's, the Atari's and the Apple II's files, and `attract.bin`, are byte for byte the same from
  the branch's source and from `main`'s, both built with the branch's compiler. The NES build's memory figures are
  those in `gaps.md` (12,087, 14,931, 1,533 and 8,108 bytes). `.gitignore` covers its output files.
- **The NES game in Mesen, apart from the harness** (scratch Lua scripts, not committed). `NesChips` is new and came
  with the game, so I checked its main results against another emulator:
  - **Writes to the PPU:** a script pressed the buttons for 12,000 frames at 60 Hz and again at 50 Hz. From frame 20
    on, with rendering on, no write to `$2006`, `$2007` or `$4014` came outside vblank. The latest came on line 258 at
    60 Hz and on line 259 at 50 Hz. Vblank starts on line 241, so at 60 Hz that is about 1,960 cycles in. It agrees
    with `gaps.md`'s 1,953 of 2,273.
  - **60 or 50 Hz:** `start_frame_irq()` counted 1,703 passes at 60 Hz and 1,906 at 50 Hz. Its limit is 1,800, so there
    are about 100 passes to spare on both sides. I did not run a clone in Mesen.
  - **Pictures:** 10 at each rate, of play, READY?, a game over, a popup and the fast-fall target, with the camera at
    several places; and 7 of the title and 1 of HOW TO PLAY at 60 Hz. In them the HUD is whole and in its place, and I
    saw no wrong tile, palette or sprite.
- **Question 206, in `tern run` for the NES:** `bcd.dec` of `$60, $00` gives `$5F, $00`, and `wide.dec32` of 12345
  writes `3039`, as reported. In `src/lib`, I found `sed` only in `bcd`, `wide` and `float`. I did not run `float.dec`.

I did not play by hand, listen to the sound, or use a real NES.

## Findings

### 1. Must fix: question 207's scrolling playfield is costly to undo, so it is Blocking

`docs/status.md:1479`, question 207, first item; `examples/smashy-smashy/src/nes/video.tern`, `sprites.tern`,
`art.tern`.

The playfield is 320 pixels wide and the NES shows 256. The roadmap does not say how it fits: its NES item names
neither a camera nor a fixed part of the screen. The branch draws the playfield at full size in two nametables, scrolls
it with the player, and keeps the HUD still with a sprite 0 split. The status marks this provisional and not blocking.
The same entry says that only this choice is "more than a small change to undo", and that showing the whole playfield
"would mean new tiles, sprites and drawing code". `/code` step 8 says a guess that is costly to redo is blocking, and
the review has to check this.

Much depends on it:

- **Code:** the cell tables and each cell's palette, the camera, the split and its time in every frame (about 5,000
  cycles at 60 Hz, 10,000 at 50 Hz), the sprites' places, and the sizes of the tiles and sprites.
- **Tests:** the map, sprite, camera and split checks, and possibly the SCORING screenshot. The logic's known result
  should not change, since it does not depend on the drawing.
- **Documents:** the README, `gaps.md`, and the parts of `nes.md` that give this game's numbers.

It also changes what the player sees, so it is the developer's choice:

- **Enemies off the screen:** 64 to 72 pixels of the playfield are always off it, so an enemy there is not seen. The
  status says this is not so on the other machines. The rules of the game are the same.
- **Messages off centre (not in question 207 or `gaps.md`):** READY?, PAUSED, LEVEL COMPLETE and GAME OVER are
  centred on the playfield and move with the camera. With the player at a wall they are up to 40 pixels to one side.
  Their columns stay on the screen at both ends of the camera. The 50 Hz picture of GAME OVER with the player at the
  right shows it well left of the middle.

**What to do:** treat this part of question 207 as **Blocking**. This review cannot edit the status, so this finding is
the mark. The spec session decides between:

- **(a) As built,** which I suggest. It keeps the tiles' size and shape, one palette for each cell and the treasures'
  colours, and the drawing met its vblank limit in every check. The decision should also say whether the messages may
  stay off centre. Centring them on the screen would be a separate, smaller change.
- **(b) The whole playfield on the screen,** with narrower tiles. This would replace much of the front end.

After the decision, the coding session updates question 207, and changes the game only if the decision asks for it.
The other choices in 207 (50 ticks a second, the controls and the look) are cheap to undo and need not block.

### 2. Suggestion: the skill's `float` row does not warn about the NES

`.claude/skills/tern/language.md:779`.

The rows for `bcd` and `wide` now say that they are wrong on the NES, but the row for `float` still lists `dec` (text)
with no warning. `float.dec` has the same problem, with no error (question 206 and `gaps.md`, gap 10). `nes.md` says
so, but someone who looks up `float` in `language.md` does not see it. Add "`dec` is wrong on the NES (`nes.md`)" to
the row. The status mentions that this row has no warning but gives no reason.

### 3. Suggestion: the README calls the NES version single-screen

`examples/smashy-smashy/README.md:3`.

The first sentence now says "A single-screen platformer for the Commodore 64, the Atari 8-bit and the NES", but the
NES version scrolls. The README explains the scrolling only further down, under `src/nes/`. If 207 is decided as
built, say near the start that the NES version scrolls across the level.

### 4. Suggestion: the skill's 12 colour bands do not match the title

`.claude/skills/tern/nes.md`, section 3, "Moving colors are cheap".

It says "With 4 palettes of 3 colors, 12 bands can each have their own, as in smashy smashy's title". The title has 10
bands (`BANDS` in `title.tern`), because the other two colours are the white of its text. An earlier point in the same
list says to give all four palettes the same third color for text, which would leave only 8 colours for bands. A
reader who follows both points runs out of colours. Say that there are 12 at most, and that each palette used for text
gives up one; the title has 10 bands, with white in two palettes.

## Provisional choices

- **206** (the decimal workaround): not blocking. `decimal.tern` and `nes/decimal.tern` are small, and the other three
  builds are the same with them. The library's fix is outside this batch, which does not change the library. The
  library gives wrong results with no error, so I agree with the status that it should be fixed before the release.
- **207:** the first item is Blocking (finding 1). The rest is not.
- **205** is from the previous milestone, and this branch does not change it.

## Checked and correct

Read in the source, and in the listing where it says so:

- **The queue:** a cell's copy is written before `changed()` is called. In the listing, `changed()` sets `waiting`,
  then stores the cell, then moves `head` with one `inc`. If the handler sends a cell while it is being changed, the
  cell is queued again. 240 cells cannot overflow the 256 entries. `owed -= 1` in `wait_tick()` is one `dec`.
- **Sprites and scroll together:** `building` is set before the first change and cleared after the last. The handler
  takes the buffer and the scroll position together, or neither.
- **The split:** it waits only once the HUD has been sent, and both waits end by themselves. The marker moves with the
  shake, and the shake's scroll (238) does not reach the attribute bytes.
- **The title's sprites:** at most 5 letters are sprites at once. Any 5 in a row of the drop order have at most 17
  columns, so there are at most 51 sprites, and the marker's place. The buffer has 64.
- **The camera:** it uses the player's collision box, so the sprite's slightly negative x at the left wall does not
  send the camera to the other end. A scroll of -8 to -1 uses the second nametable.
- **The decimal code:** I found no error in the carries and borrows. The test compares every two digits, at 11 starting
  values, with C# on all four machines.
- **The sound:** the request is one byte, which the handler takes. The longest pulse timer I worked out, at the start
  of `LEVEL_DONE`, is about 930 and fits in 11 bits.
- **`NesChips`:** I found no error in its lines, vblank and NMI for the three machines. Its result, that no write is
  late, and its latest write at 60 Hz agree with Mesen.

## Done when

The batch has no "done when" list of its own. These are the roadmap's items for it:

- [x] Its own main file, `src/nes/main.tern`, names the board and places the banked modules (question 196)
- [x] `mmc1`, with its 8 KB of RAM for the variables that do not fit in the NES's own RAM, which is filled first
      (decision 2026-11-22)
- [x] Platforms as background tiles
- [x] The player, the enemies and the popups as 8 x 16 sprites
- [x] Tile changes queued for vblank
- [x] The APU for the sound effects (nobody has listened to it)
- [x] The shake through the scroll register
- [x] A counted number of rebuild steps per tick (3; question 189)
- [x] No change to the rules of the game
- [x] The known results: the logic's state after 2,000 ticks (the same at 60 Hz, at 50 Hz and on a 50 Hz clone), the
      same levels and route tables on all four machines, and the Mesen screenshot
- [x] The complete example: the README says how to build and run the NES version, and the suite builds it
- [x] The gap log (gap 10 is new)
- [x] The skill's NES page, with its examples checked by `SkillTests` (suggestions 2 and 4 are about the skill's text)
- [ ] Provisional choices that are cheap to undo, as the workflow asks (finding 1)

## Not findings

- **The time of the tests:** the compiler tests took 2 minutes 43 seconds here. The status says this batch's NES tests
  add more than a minute. `CLAUDE.md` says "about 2 seconds" for all tests.
- **RAM:** 3 bytes are free at the end of the NES's own RAM and 84 at the end of MMC1's, with the variables placed by
  page, as the status says.
