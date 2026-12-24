# Grousy gap log

Findings from porting Smashy Smashy to Grousy, for the Grousy spec session (roadmap V1, batch 2). Format in
`AGENTS.md`. Numbered from 1; Galaxy Stars' log (`C:\game-dev\galaxy-star\grousy\gaps.md`) has its own numbers.

## Summary

Step 1 done (2026-11-22, Grousy `main` at `9462661`, commit `c342864`): `video.p8` and `sound.p8` ported, the
frame IRQ through `$0314`, the HUD labels and an empty level with its floor.

Step 2 done (2026-11-22): `input.p8`, `actors.p8`, `player.p8`, and with them `score.p8` and `popup.p8`, which
the player calls (`nav.grousy` has only an empty `tile_destroyed()` until step 4). `main.grousy` plays a fixed layout
with no enemies; 7,641 bytes. Checked in VICE with `input.SCRIPTED` on in a scratch build (run, fall off a
platform, collect two treasures with their popups, jump, fast-fall cracking a tile; the target highlight and the
timer) and with no input.

Step 3 done (2026-11-22): `levelgen.p8`, the platform-map half of `nav.p8` (the generator's route check needs
it), `video.frame_lines()`, and `main.p8`'s game flow (READY?, play, pause, the level-complete dissolve, game
over) without enemies or title; 12,740 bytes. `tools/compare.py --scenario levels` runs `levelgen.generate()`
and `nav.new_level()` of both builds in py65 from the same random state: 200 levels (levels 1, 2, 5, 9, 15),
every tile map, attempt count, random state and platform map (both table sets, every route) the same.
`generate` averages 123,448 cycles in Grousy, 131,586 in Prog8 (6% fewer). The fallback layout was not reached in
those 200 (its parts, `explore` and `place_treasures`, were). In VICE: generated levels, READY?, and in scratch
builds the level-complete screens, level 2 with +60 s, and game over.

Step 4 done (2026-11-22): the rest of `nav.p8` (decisions, the carrier role, steering) and `enemies.p8`;
18,315 bytes. It compiled on the first try. `tools/compare.py --scenario play` plays generated levels in both
builds frame by frame (player, enemies, contact, popups, shake, timer, map rebuild slices) with the same random
joystick input and compares the whole game state after every frame: 40 levels (levels 1, 3, 6, 12), 60,000
frames with kills, stomps, hits, pickups, drops and map rebuilds, every frame the same. A play frame's parts
average 6,845 cycles in Grousy, 8,666 in Prog8 (21% fewer). In VICE: enemies spawning, chasing, carrying
treasures and hitting the player.

Step 5 done (2026-11-22): `title.p8`, `pages.p8` and the rest of `main.p8` (the attract cycle); the whole game
is ported, 21,436 bytes (Prog8: 25,932, with its self-tests). It compiled on the first try. In VICE, at the same
cycle counts, the title (letters dropping, then the colour sweep), HOW TO PLAY and SCORING are pixel for pixel
the same as Prog8's, once a timing race in `pages.p8` is kept from showing (below). The `levels` and `play`
comparisons are unchanged.

Step 6 done (2026-11-22): `tools/compare_game.py` (`compare.py --scenario game`) runs both builds whole, from
their start addresses, with a raster line from the cycle count, a frame IRQ every PAL frame and a scripted
joystick, and compares the game state, the screen, colour RAM and the popup sprites at every `wait_frame()`
call: 3 runs of 15,000 frames (title, pages, games, levels 1-9, level complete, game over), 39,620 calls, every
one the same.

## Step 1: video.p8, sound.p8 and the frame IRQ

Ported as Galaxy Stars' `video.grousy` and `sound.grousy`, which came from near copies of these files: the same
frame IRQ (unrolled, now with `spr_dy` added to each y), and `sound.step` in plain Grousy (Galaxy Stars measured
it as fast as the asm). Differences from the Prog8 code, none visible: `tile_color` is `data` with the MC bit in
each entry instead of a table `init()` ORs it into; `set_sprite` and `hide_sprite` take the sprite's bit from a
table (`1 << n` needs a constant count); `message()` takes the text's length and finds its row in a table of row
addresses (`row * 40` at runtime is a multiply); the HUD labels go through `text.put`.

### 1. `SCREEN + col` as a pointer argument: the first fix leads to a second error

`video.p8` `hud_digits`: `put_digits(SCREEN + col, bcd, digits)`, with `const SCREEN = $C000`, `col: u8` and
`put_digits(dst: ptr u8, ...)`.

```text
video.grousy:204:16: error: 49152 does not fit in u8 (0 to 255), the type of 'col', which it is combined with. Convert 'col' with 'as u16'
```

Done as told (`SCREEN + col as u16`), the next compile says:

```text
video.grousy:204:23: error: Expected ptr u8, found u16. Convert with 'as ptr u8'
```

What works: `(SCREEN + col as u16) as ptr u8`. `text.put(SCREEN + 3, ...)` with a constant needs neither, and
`tile_row_addr[row] + (col << 1)` (a `ptr u8` plus a `u8`) neither. What would have helped: the first message
giving the whole fix where a pointer is expected (`'(SCREEN + col as u16) as ptr u8'`), or an untyped address
constant plus a `u8` being a `ptr u8` where one is expected, as `SCREEN + 3` is.

## Step 2: input.p8, actors.p8, player.p8 (and score.p8, popup.p8)

Ported line by line; the differences, none visible:

- `actors.walk_anim` and `popup.draw` are assembly in Prog8 and plain Grousy here (a loop over the 7 rows, not
  unrolled). Both are per-frame; their cycles are measured against Prog8's in step 6.
- `popup.p8` builds its four shifted font tables in `init()`; here they are `data` built at compile time
  (`[(font[i] << 3) & $FF for i in 0..77]`). The compile-time shift is exact, so the `& $FF` that Prog8's
  `ubyte` gives for free must be written; the error said so ("Use '& $FF' to keep the low byte").
- Prog8's `bcd.adduw(points, x)` returns the sum; Grousy's `bcd` adds to a counter in memory, so `score.grousy`
  adds in place: `bcd.add_byte(addr(points) as ptr u8, 2, x)`. `addr()` of a `u16` is a `ptr u16`, hence the
  `as ptr u8` (the error gives it). `LEVEL_TIME_BONUS` and `HIT_PENALTY` are `u8` (`$60`, `$10`): the
  library adds one BCD byte with the carry going up, which is all these values need.
- `input.read()`'s port reading is its own function, `read_ports()`, so `SCRIPTED` picks one of two calls.

### 2. `grousy run` cannot hold the joystick for a program that also scans the keyboard

`input.p8` `read()` reads the joystick at `$DC00`, then writes `$DC00` to select keyboard rows (Run/Stop, F1)
and `$FF` after. `grousy run` treats `$DC00` as plain RAM, so `--set '$DC00=$F7'` (right held) lasts until the
first `read()`: after it, `$DC00` reads `$FF`, nothing held. On a C64, port A reads the output register ANDed
with the joystick lines, so the joystick stays held. So `grousy run` cannot check the player under the joystick;
this port used `input.SCRIPTED` in VICE instead. What would have helped: `grousy run` modelling CIA 1 port A as
the C64 reads it (the written value ANDed with the `--set` joystick state), or a `--joy` option.

## Step 3: levelgen.p8, nav.p8's platform map, the game flow

Ported line by line; the differences, none visible:

- `levelgen.rnd()` is Prog8's `math.rnd` (the x-abc generator) as an `asm fn`, as in Galaxy Stars: its last
  `adc` takes the carry from `lsr`, which plain Grousy cannot say. `seed()` is `math.rndseed` with the same reads.
- `cell_col` and `cell_row` are `data` built at compile time (`[i % 20 for i in 0..220]`), not tables `init()`
  fills.
- `band * MAX_SEGS` is `band << 2` (no runtime multiply; Prog8 makes the same shift).
- `nav.scan_row` is plain Grousy here, assembly in Prog8. With it, `generate` (which runs `scan_row` for every
  row of every attempt's route check) is 6% faster than Prog8's.
- `video.frame_lines()` was left out of step 1 as self-test code by mistake: `nav.idle_build()` uses it to start
  map rebuild slices only while the frame has time left. Ported now.

### 3. `a[f()] += 1` is not supported

`levelgen.p8` `make_band`: `gap_extra[rand_below(n + 1)]++`.

```text
levelgen.grousy:189:38: error: Compound assignment to an element whose index calls a function is not supported. Store the index in a variable first
```

Written as the error says: `var g: u8 = rand_below(n + 1)` then `gap_extra[g] += 1`. The message is clear; the
gap is the rule itself: `a[f()] = g()` is allowed and its order is defined (`f` first), so `a[f()] += 1`, which
calls `f` once, could be too.

### Not a Grousy gap: a bug in the Prog8 game, found by the comparison

`nav.p8` `scan_row` ends with its `%asm` block and no `return`. Prog8 puts no `rts` after a sub's final asm
block (`popup.p8`'s `draw` has a `return` for this reason, with a comment), so every row scan runs on into
`make_links(p)` with `p` = A (mostly 255): junk links at the start of the link table, and `plat_link`,
`plat_nlinks` and `plat_*` reads at `bp + 255`, past the 64-entry tables. The port does what the code means
(the designer's choice, 2026-11-22). `tools/compare.py` compares against the Prog8 build with the `rts` it was
meant to have: in the simulator, a fall-through from `scan_row` into `make_links` returns instead
(`PROG8_FALLTHROUGH`). The Prog8 game itself is unchanged.

## Step 4: nav.p8's decisions, enemies.p8

Ported line by line. No new gaps: it compiled on the first try. Differences, none visible:

- `nav.find_hideout`'s two passes are assembly in Prog8 (with self-modifying loads of the row addresses) and
  plain Grousy here, with three pointers to the rows.
- The self-test switches `nav.no_mistakes` and `enemies.frozen` and the debug counters are left out.

Cycles per play frame, `compare.py --scenario play` (40 levels, 60,000 frames; the frame IRQ, input reading
and the VIC are not in it; Grousy's plain `walk_anim`, `popup.draw`, `scan_row` and `find_hideout` against
Prog8's assembly are inside these parts):

| Part | Prog8 | Grousy |
|---|---|---|
| `score.flash_step` | 13 | 12 |
| `player.update` | 814 | 738 |
| `enemies.update` | 4,532 | 3,636 |
| `enemies.contact` | 552 | 411 |
| `player.draw` | 305 | 262 |
| `enemies.draw` | 2,175 | 1,573 |
| `popup.update` | 94 | 85 |
| `video.shake_step` | 34 | 30 |
| `score.tick` | 49 | 35 |
| `nav.idle_build` | 93 | 59 |
| all parts | 8,666 | 6,845 |

## Step 5: title.p8, pages.p8, the attract cycle

Ported line by line. No new gaps: it compiled on the first try. Differences, none visible:

- `title.move_rows` (moving a letter down one row, before the beam comes back to the letters) is assembly in
  Prog8 and plain Grousy here. It keeps to the frame: in VICE the title is the same as Prog8's at the same
  cycle counts, with no torn rows.
- `title.p8` fills `row_addr` and `top_addr` in `init()`; here `top_addr` is `data` built at compile time, and
  `video.text_row` (from step 1) is `row_addr`. `1 << c` is a table (`bit`). The shapes are `data` strings
  passed with their length.
- The page texts are a table of `Line` struct literals (row, column, text, length), as in Galaxy Stars.

### Not a Grousy gap: a timing race in pages.p8, shown by the faster code

On SCORING the chain values 400 and 800 (colours 8 and 10, which need the page's hi-res split below row 15)
showed garbled in the Grousy build. VICE's monitor showed why: `pages.wait()` clears multicolour at line 170 as
it should, but its next `video.wait_frame()` returns at once, at line 172, and turns multicolour back on. A
`frame_ready` left over from before the page was drawn lets the first `wait_frame()` return mid-frame; if that
is between lines 170 and 251, the loop locks one frame out of step for the whole page. Prog8's slower page
drawing happens to end where it does not show; Grousy's ends where it does. The port clears `frame_ready` before
the loop (as `main.p8`'s `level_start` does, "start the first frame on a fresh one"), and the page is then the
same as Prog8's. The Prog8 game has the same race; it would show if its drawing got faster.

## Step 6: the whole game side by side

`tools/compare_game.py` runs each build from its `SYS` address in py65 with hooks for what a C64 adds: `$D012`
(and bit 8 in `$D011`) from the cycle count; a frame IRQ at line 251 every 19,656 cycles through `$FFFE` to a
KERNAL IRQ entry stub at `$FFC0` (the real one, `$FF48`, is under `popup.frame_data` in RAM); the KERNAL's own
handler and its exit done in Python; CIA 1 port A from the joystick script, indexed by `input.read()` calls; other
KERNAL calls return at once. The builds run at different speeds, so four things are set apart from the game:

- `levelgen.seed()` sets the same random state in both (it reads the raster and a CIA timer);
- `video.frame_lines()` returns 61 and, inside `nav.idle_build()`, `frame_ready` reads clear, so a map rebuild
  ends in the frame it starts in both builds (the game slices it into the time each frame has left, so a faster
  build finishes it sooner, by design);
- Prog8's start-up is longer, so its `video.frames` is behind at the first call: Grousy's is set to Prog8's once;
- a frame that overruns drops a frame IRQ, and then `video.frames` differs: counted, Grousy's set to Prog8's, and
  that one call not compared (the float pose takes its picture from `video.frames`). The counts per run (Prog8 /
  Grousy dropped more): 7 / 4, 7 / 6, 10 / 3. They were not looked into; the forced whole rebuilds above may cause
  some of them.

Every 1,500 calls `score.treasures_left` is set to 0 in both builds, which completes the level being played, since
random play rarely collects all 10 treasures.

Result: 3 runs of 15,000 frames, 39,620 `wait_frame()` calls, the game state (every actor, the enemy AI and its
routes, tiles, score and timer, popups, sprite shadows, the random generator), the screen, colour RAM and the
popup digits the same at every call; levels 1-9 reached in each run, game over in two.

## V1 fixes 2: measured again (2026-11-22)

Roadmap "V1 fixes 2", with the compiler of Grousy's `v1-fixes-2` branch (gaps 1 and 3 above fixed, and Galaxy
Stars' gaps 30-33 and some small shapes). The source is unchanged; the port has no assembly left to measure, so the
numbers are the whole game's. 21,436 -> 20,944 bytes. `compare.py --scenario play` (40 levels, 52,340 frames, every
frame the same):

| Part | Prog8 | Grousy before | Grousy now |
|---|---|---|---|
| `score.flash_step` | 13 | 12 | 12 |
| `player.update` | 812 | 757 | 737 |
| `enemies.update` | 4,526 | 3,741 | 3,623 |
| `enemies.contact` | 556 | 414 | 414 |
| `player.draw` | 305 | 276 | 256 |
| `enemies.draw` | 2,173 | 1,647 | 1,544 |
| `popup.update` | 93 | 86 | 81 |
| `video.shake_step` | 34 | 30 | 30 |
| `score.tick` | 54 | 38 | 37 |
| `nav.idle_build` | 84 | 52 | 51 |
| all parts | 8,654 | 7,056 | 6,789 |

Most of it is zero page: temporaries and register parameters that no instruction names no longer get memory, so
more variables fit in zero page (4-cycle stores become 3-cycle ones, a byte shorter); then gap 31's fix (the 16-bit
temporaries in `nav.steer` and `nav.link_done` go, 60 bytes, 42 cycles a frame). Gap 3 changes nothing here, since
the port stores the index first; gap 1 is a message. `compare.py --scenario game`: see Grousy's `docs/status.md`.

## V1 batch 3, Atari step 1: the screen, HUD, input and sound (2026-11-22)

Kept in this copy (`validation/c64/smashy-smashy/`, since moved to `examples/smashy-smashy/`; the batch works here, not in the game repository). The shared
modules with a new front end in `src/atari/`: `video` (a display list built at startup, the C64's `chars.bin` as
ANTIC mode 4 characters, the HUD in ANTIC mode 2, messages in a 3-pixel font made from the ROM font, two DLIs, the
shake through VSCROL, the frame interrupt as the OS's deferred VBI, `frame_lines()` from VCOUNT), `sound` (POKEY,
the C64's effect tables), `input` (STICK0/STRIG0 and Esc from POKEY); `title`, `pages` and `popup` are placeholders,
and sprites are not shown yet. `assets.grousy` moved from `src/c64/` to `src/`: both front ends use the art's names
(the C64 build is byte for byte the same). It compiled on the first try; Altirra shows the title and a level being
played (no sprites) on an 800 and an 800XL.

The screen, character set and player-missile memory are `noinit var`s with `@ align(n)`, since `main.grousy`, the
only file that may have a `memory` block, is shared: a `var` at a fixed address inside the Atari's program area is
an error once the variables reach it, and `align` lets the compiler place them.

### 4. A table of a variable's address plus an offset cannot be built with a comprehension

```
noinit var screen: [u8; 1040] @ align(2048)
data rows: [ptr u8; _] = [addr(screen) + r * 40 for r in 0..25]
```

gives "Element 0 is a label, but the table holds ptr u8. Use round() or floor() for a real number". The same
elements written out as a list (`[addr(screen), addr(screen) + 40, ...]`) compile, for `ptr u8` and `u16` tables,
and `addr(screen).lo` / `.hi` work in a list. The message's fix is about real numbers and does not apply. Worked
around: `video.init()` fills `text_row` and `tile_row_addr` at startup (the C64's `video` builds the same tables
from the constant `SCREEN` at compile time).

### 5. A local set once from a link-time constant is stored and reloaded

Review V1 batch 3 Atari step 1, finding 2. In the DLI,

```
var page: u8 = addr(charset).hi
atari.antic.wsync = 0
atari.antic.chbase = page
```

compiles to `lda #video.charset.hi` / `sta video.dli.page`, then after the WSYNC store `lda video.dli.page` /
`sta atari.antic+9`: the local holds nothing in a register over the volatile store, so it is 6 bytes and 2 cycles
(in the DLI, after WSYNC) more than writing `atari.antic.chbase = addr(charset).hi`, which the front end now does.
A local that is only ever set from a constant (here a link-time one, `addr(x).hi`) could be folded into its uses.

## V1 batch 3, Atari step 2: sprites (in progress, 2026-11-23)

Player-missile graphics reused down the screen, chosen by measuring the C64 build's own play in the test
harness (30,000 frames of the suite's joystick script, 26,641 play frames): the most sprites touching one
8-line character row was 1-4 in 26,396 frames, 5 in 220, 6 in 25, never more; counting each popup as two slots
(it is two players wide on the Atari), more than 5 in 37 frames (0.14%), more than 4 in 257 (1.0%). So 5 slots (4
players and the missiles as a fifth player) leave an object out in about 1 frame in 700. Software sprites in a
character mode were not built: 117 of ANTIC mode 4's 128 characters already hold the tiles and the message font,
and an object needs about 9.

No new gap. The DLI is plain Grousy; its moves land a few lines into the next row (about 100 cycles before its
WSYNC: the OS's NMI dispatch, the `interrupt fn`'s saves of A, X and Y, the HUD test, two table lookups), which
the slot rule allows for rather than the code. Whether an assembly DLI would reach WSYNC within the line is not
measured yet.

**The cost** (`grousy run --profile` on a scratch program that places 6 actors and 2 popups and calls `render()`
and `vbi()` 3 times):

| Version | `render()` per frame |
|---|---|
| first: a loop per row to draw, `mem.fill` to clear, a 25-row index for the DLIs, every row's DLI | about 13,300 |
| the copies and clears unrolled (`draw16`, `clear16`, ...: about 11 cycles a byte against 20) | about 12,100 |
| a part drawn at the same place with the same picture in that copy is not drawn again; the DLI bits only on rows with moves, set by the VBI; the position in colour clocks and the graphics pointer worked out in `set_actor` | about 9,000 when nothing moved vertically or changed picture, 10,800 averaged over the 3 calls |

What is left is bookkeeping, about 1,000 cycles per object: the insertion sort, the slot search, and in
`draw_parts` the compares of two pointers per part (`new_at[i] != old || new_src[i] != drawn_src[d + i]` is 86
cycles) and the copies of pointers between arrays. The DLIs now cost only on the rows with moves and the floor's
row (typically 2 to 5 a frame, against 23).

**Where the frame's time went:** the first version drew the sprites in `video.wait_frame()`, after
`nav.idle_build()`, which fills the frame's spare time up to its budget (`BUILD_START_LINES`, as on the C64, where
the frame IRQ only copies shadows), so `render()` ran past the next VBI: a scratch build that counted the frames
where `wait_frame()` found the next frame already begun showed hundreds in about 1,000 play frames on PAL. Drawn
in `video.shake_step()`, the play loop's last drawing call before `idle_build()`, and with the cheaper version:
9 in about 1,250 frames on PAL (levels, game over and rebuild slices together; step 5 measures the rebuild's
budget) and none on NTSC. Every map rebuild gets less of the frame than on the C64 (decision 189: each machine
its own budget).

## V1 batch 3, Atari step 4: the known result in the test harness (2026-11-23)

The harness's Atari pieces (`AtariChips`, Grousy's `tests/Grousy.Compiler.Tests/Harness/`): ANTIC's `VCOUNT` and
`WSYNC`, the VBI at line 248 and the DLIs where the display list asks for them (read each frame, with its vertical
scroll), the joystick through the OS's `STICK0`/`STRIG0`, no key, a PAL GTIA, `RANDOM` a fixed sequence (one byte per read, so the seed does not move with the timing); an OS
stub for the NMI entry, `SYSVBV` and `XITVBV`. `ValidationTests.Smashy_smashy_plays_a_scripted_game_on_the_atari`
runs 2,500 frames with the C64 test's joystick script and compares the game state, the sprite shadows and the
screen with `expected/atari-frame-2500.txt`. ANTIC's DMA is not modelled (every line gives the CPU 114 cycles), so
the rebuild slices get more of a frame than on the machine: the result is the harness's (question 189).
`GROUSY_REAL=1`: `Smashy_smashy_shows_its_title_in_altirra`, the title on an 800 (PAL) 6 s after the start,
against `expected/altirra-800-pal-title.png` (two runs gave the same pixels).

No new gap.

### Not a Grousy gap: a read outside the tile map in `levelgen`, found by the emulator's index check

The first run of the Atari known result stopped on "Index 255 is outside 'tilemap.tiles', which has 240 elements"
at `if tilemap.tiles[rise - 1] != tilemap.T_EMPTY` in `levelgen.reachable`'s jump search: a standing cell in column
0 of map row 1 rises into row 0, where `rise - 1` is -1. The Prog8 game reads there too (`video.tiles[rise - 1]`,
the byte before the map). It changes nothing: at column 0 `left_covered` is already false, and the read at column
19 (`rise + 1`, the next row's first cell) can only clear `right_covered`, which is false there too. The C64 runs
never generated such a level; the Atari run's seed (POKEY's `RANDOM` in the harness) did. Both reads are now only
made within the row (`c != 0`, `c != MAP_W - 1`), which gives the same result: the C64 known result is unchanged
(20,983 -> 20,993 bytes). Grousy's index check in the emulator did its job: the read was silent in Prog8.

The message font's digits are the popups' hand-made 3 x 7 digits now (the ROM font's slashed 0 read as 8 in
"HIGH SCORE 000000").

## V1 batch 3, Atari step 3: the title and the attract pages (2026-11-23)

`atari/title.grousy` is `c64/title.grousy` with the same shapes, drop order, timing and shake; the letters are 5 new
characters (a block and four corner triangles, the C64's hi-res triangles made 4 pixels wide), all PF2. The C64
colours each letter cell from its screen row (colour RAM); here a DLI on every row sets PF2, so a step of the
colour sweep is a table of 25 colours, not a pass over the letter cells. The title has its own DLI: through the
game's DLI (its title test, then a VCOUNT lookup before WSYNC) each band's first line showed the colour above; the
title's DLI writes a colour worked out on the DLI before and looks the next one up after WSYNC, 12 cycles from its
entry to WSYNC, and the bands' edges are clean. `atari/pages.grousy` is `c64/pages.grousy` without its raster split
(text and tiles share one mode here); the chain values are in the text's colour. Both compiled on the first try.

The message font is hand-made, 3 x 7 (`video.letter_nib`, `digit_nib`, `punct_nib`): the ROM font halved across
read R as A and made M, N and W blocks. N is a lowercase n at full height, to tell it from H and M (the developer's
suggestion; a usual way on 8-bit machines).

`GROUSY_REAL=1`: the Altirra check photographs SCORING at 26 s (the page that stands still longest, 20-32 s); a shot
at 15 s of HOW TO PLAY once caught the title still on screen (Altirra's start takes a varying time), so a run that
misses is tried once more.

No new gap.

## V1 batch 3, Atari step 5: the frame's time on the Atari (2026-11-23)

**A correction to step 2's overrun counts:** the scratch counter showed 2 BCD digits, so its "9" on PAL and "none"
on NTSC were counts modulo 100. Counted again with 3 digits and split by whether a map rebuild was in progress
(the play loop only, about 2,000 play frames of the suite's joystick script in Altirra each):

| Build | PAL: rebuilding / other | NTSC: rebuilding / other |
|---|---|---|
| step 2's (`render()` about 7,600 cycles) | 51 / 104+ | 35+ / 92+ (wrapped) |
| now (`render()` about 6,900, the NTSC reserve) | 0 / 22 (about 1%) | 0 / 727 (about a third) |

**The cycles of a play frame** in the test harness (no DMA; 4,568 play frames of 6,000), per frame:

| Part | average | 90% | 99% | max |
|---|---|---|---|---|
| the game's logic, with the VBI and the DLIs | 8,143 | 9,635 | 12,422 | 13,786 |
| `render()` | 6,923 | 8,261 | 9,964 | 11,881 |
| logic and `render()` | 15,066 | 17,446 | 20,114 | 23,832 |

A PAL frame is 35,568 cycles; ANTIC's DMA for this screen (the mode 4 rows' character and font fetches, the HUD,
player-missile graphics on every line, refresh) takes about 13,000 and the OS's VBI about 1,500, so about
19,000-20,000 are left; the 1% of PAL frames over it are the logic's and `render()`'s worst together. An NTSC frame
is 29,868 cycles with the same DMA, about 15,000 left: the average frame does not fit, so on NTSC the game drops a
frame in about three, and in effect runs at about PAL's speed (question 190's 20% is then mostly gone, by
accident). The C64's frame IRQ copies 8 sprites' shadows to the VIC-II in about 300 cycles; the Atari's sprites cost
`render()`, and this is the difference.

**What was tried:** the parts' places and pictures as bytes instead of pointers, and `video.set_sprite` reaching
`sprites.set_actor` inline (`render()` 7,592 -> 6,923, the logic 8,461 -> 8,143); keeping the last frame's slots
while no object changed rows (taken back: objects change rows often, and the check cost as much as it saved). What
is left is bookkeeping per object (the sort, the slot search, the tables for the DLIs and the drawn parts: about 40
cycles for each empty part of 10 and some hundreds per object), and plain Grousy's code for it is about what one
would write by hand for the same tables; the cut that NTSC needs (to about 3,000) means fewer passes over fewer
tables, or assembly. Question 191.

**The rebuild's budget** (decision 189): `nav.BUILD_START_LINES` (185) stays; `video.frame_lines()` counts scan lines
since the VBI, and on NTSC 11 more (`NTSC_RESERVE`), so a slice (up to about 80 scan lines here) starts only while
it ends before the next VBI. With it, no overrun came during a rebuild on either.

No new gap.

### The frame-time decision built (decision 2026-11-23, questions 190-191)

`video.grousy`: the VBI owes ticks (at most 2) and `wait_frame()` runs one whenever one is owed; `frame_ready` is
true while one is owed (`nav.idle_build()`'s test); on NTSC the VBI owes no tick every sixth frame, and `frames` and
`sound.step()` follow ticks, so the game, its timer and its sounds run at PAL's 50 a second on both. The game's own
immediate VBI (`atari.set_vbi_immediate`) copies the shadows it uses (`SDLST`, `SDMCTL`, `CHBAS`, `GPRIOR`, the
colours) in place of the OS's frame work; `input.grousy` reads `PORTA` and `TRIG0`. Nothing in play read the OS's
clock or other shadows (checked). `AtariChips` gives `PORTA` and `TRIG0` too.

Counted in Altirra as play frames that ended with a tick already owed (about 2,000 each): PAL 6, none during a
rebuild; NTSC 612 (108 during a rebuild). No tick is lost now, but such a frame's sprites show a frame late, and
the developer still sees that under heavy activity. An NTSC frame leaves about 15,000 cycles; the skipped tick
every sixth frame gives the game time to catch up, not more time per frame.

Memory: variables reach `$B7A5`, about 1,150 bytes under `$BC1F`. A scratch build with about 300 bytes more code
failed: the variables' block then started past a 2 KB boundary and the aligned player-missile memory no longer
fitted. Each copy's first `$300` bytes are unused by ANTIC (single-line players start at +`$400`, missiles at
+`$300`), and the padding before an aligned variable stays empty (spec 4: the compiler may place other variables
in it but does not yet): about 3.5 KB in all. Recorded as a constraint, not a gap: the spec already names it.

### PAL first (the developer: "lets get PAL working great - worry about NTSC later")

The worst PAL frames in the harness (logic and `render()` over 19,000 cycles: 100 of 4,630 play frames) averaged
11,500 cycles of the game's logic and 8,500 of `render()`: both matter, and only `render()` is the front end's.
Two cuts in plain Grousy: `place()` makes the DLIs' groups as it makes the entries, which come in row order already
(no sort, no `make_groups` pass), and the sort compares a parallel array of keys instead of `need_row[order[i - 1]]`
(34 cycles a test). `render()` 6,813 -> 6,385 cycles a frame on average (99%: 9,671 -> 9,041); frames over 19,000:
100 -> 57; 247 bytes less. The decision's other follow-ups were not taken: compiled sprites would take about 2 KB
(about 1,150 bytes are free), and chained DLIs, padded frames and values before WSYNC are each worth 100-200 cycles
a frame at most. In Altirra on PAL, two runs of about 2,750 play frames: 15 and 12 frames ending with a tick owed
(about 0.5%; the level layouts differ between runs), none during a rebuild. The developer: "pal version
performance looking great".

## V1 batch 4, Apple II step 1 (2026-11-29)

### What fits (measured first, as the roadmap asks)

Outside the hi-res pages there are 30,464 bytes (`$0800-$1FFF` and `$6000-$BEFF`).

| | Code and data | Variables |
|---|---|---|
| The shared logic, with an empty front end | 13,563 | 7,577 |
| With step 1 (screen, HUD, text, input, sound, ticks; placeholders for the rest) | 17,162 | 7,576 |

After step 1, 5,479 bytes are free after the variables (which end at `$A998`) and 64 at the end of `$1FFF`.
Still to come besides the sprites: the title, the pages and the popups (3,501 bytes of code and data on the C64,
an estimate for here) and the sprite routine.

The sprites, pre-shifted (7 shifts of 23 frames, 7 colour pixels by 14 lines, 3 bytes a line), worked out from
`sprites.bin` with a script: 13,524 bytes with masks, 6,762 without. Trimmed to each frame's used rows and
columns: 11,512 and 5,756. Slimming nav's route tables frees at most the `next` and `pof` tables, about 2.5 KB. So
pre-shifted, masked sprites do not fit, slimmed or not (question 195).

### Gaps and notes

- **A shared main file cannot have one target's `memory` block** (question 196). Only the main file may have one
  (spec 8.4), and a main file cannot import a module that has `fn main`. The game's states moved from `main.grousy`
  to a module, `game`, and each main file calls `game.run()`: 4 bytes more on the C64 and the Atari.
- **Not a Grousy gap:** READY? waited in an empty loop on `video.frames`, which an interrupt counts on the C64 and
  the Atari. The Apple II has none, so the first build hung there. The loop now calls `video.idle()`, empty on
  the other two (7 bytes more on each); both known results are unchanged.
- **Ticks** in the harness, over 300 frames of 60 Hz: 250 on a IIe (exactly 50 a second, none lost, with no sprites
  to draw yet) and 263 on a II+ (a fixed delay after each tick's work).
- **The map rebuild** has one slice a tick (a slice is up to about 4,400 cycles on the C64). Neither the slice's
  cost nor how long a rebuild takes is measured here yet: no rebuild has run in a test.
- The joystick's loop takes 32 cycles a pass (from the listing; 34 before V2 fixes 3): about 2,100 cycles a tick at most.

## V1 batch 4, Apple II step 2: the sprites (2026-11-29)

Built as decided (question 195): each frame and its mask once, shifted through tables at draw time, on the page
not on show. The masks are worked out from the shifted data through two 128-byte tables (the decision's second
choice): 256 bytes against 644 for stored masks. They are the frame's pixels and their neighbours in the byte,
which suits this art: its only black pixels are an enemy's eyes, inside the body. Nothing is saved under an
object: erasing draws the map's tiles again (save-under buffers for both pages would take 616 bytes).

| | Bytes |
|---|---|
| 31 frames (the C64's 23, and 8 more for an enemy carrying a treasure), 28 bytes each | 868 |
| Shift tables (7 shifts, 2 tables of 128 each) | 1,792 |
| Mask tables | 256 |
| The whole build with sprites and popups (title and pages still placeholders) | 22,128 |
| Free after the variables (to `$BEFF`), and at the end of `$1FFF` | 363 and 144 |

Cycles, in the harness over the scripted game on a IIe (6,000 frames, 3,781 ticks of play; a
scratch test on the final build):

| | Cycles |
|---|---|
| `draw_lines`, an actor's 14 lines of 3 bytes | 2,372 on average |
| `draw`, an object with its place worked out | 2,785 on average |
| `erase`, an object | 1,417 on average (`blank`, the lines of one tile row of empty tiles: 819) |
| `render`, all of it | 22,894 on average, 32,426 at most |
| `put_char`, one character on one page | 517 |

So a drawing takes a bit more than a tick (20,460), and the game draws about every second tick: 1,908 drawings in
3,781 ticks, 25 a second. The logic keeps its 50 ticks a second: 20,410 cycles a tick on a IIe (20,436 is exactly
50 ticks in 60 frames). On a II+ the ticks are estimated from what was done. The speeds first given for it here
(20,575 and 20,885 cycles a tick) were without the joystick it needs: "Apple II review fixes", below.

- **The vertical blank was missed at first** (a IIe ran 44 ticks a second): it lasts 4,550 cycles, and the shared
  logic had gaps of more than 13,000 with no `video.poll()`. The logic now calls it before each enemy, after an
  enemy's decision and before `enemies.contact()`. On the C64 and the Atari it is an empty `inline fn`: the
  `.prg` and `.xex` are byte for byte the same. The longest gap in play on the final build is 3,958 cycles, and 4,299 was the
  longest on a build shortly before it (another level).
  Not a rule the compiler checks: more work in one piece can bring the problem back (the test measures it).
- **Level complete** takes 129 ticks' time (the C64's takes 100): its text is drawn again on every tick. It took
  292 until `message()` was changed to draw line by line instead of character by character.

### Plain Grousy against assembly

`draw_lines` alone in `grousy bench` (the same data, the same result in hi-res memory; two calls averaged):

| | Bytes | Cycles a call |
|---|---|---|
| Plain Grousy, written the obvious way, the address from two byte tables (gap 6) | 129 | 2,863 |
| The same, the address from a table of pointers plus a `u16` | 113 | 2,565 |
| And each byte through an `inline fn` with a `using X` parameter (gap 7): the game's | 101 | 2,326 |
| Assembly, the same method | 94 | 2,254 |

3.2% slower than the assembly, so it stays plain Grousy (the 5% rule, question 181). The assembly was not checked
for further speedups, such as table addresses written into the code.

### 6. A pointer built from two bytes goes through a 16-bit temporary

`p = ((hi[y] ^ page) as u16 << 8 | (lo[y] + col) as u16) as ptr u8`: each half is widened and stored, with a 0
in its other byte, and the two are then `ora`ed together (15 instructions, 44 cycles after `ldy y`). Each byte
goes to its place unchanged: `lda lo,y` / `clc` / `adc col` / `sta p` / `lda hi,y` / `eor page` / `sta p+1` (7
instructions, 22 cycles). Workaround, as good: a `data` table of `ptr u8` (two byte tables underneath) plus a
`u16`.

**Also as good, the halves of a local `u16`:**

```
var t: u16 = 0
t.lo = lo[y] + col
t.hi = hi[y] ^ page
p = t as ptr u8
```

As a whole function with its `rts`: 18 bytes and 31 cycles, the seven instructions above. The shift and the `|` are
34 and 53, and the same halves of a global `u16` 26 and 43.

**Sorted** (decision 2026-11-30): a technique, not a compiler change before the release. It is in guide 11.12 and the
skill's `costs.md`, section 11. `draw_lines` does not change: its table of pointers costs the same.

### 7. A loop counter in X pushes every other index into Y, beside `p[k]`

In `p[0] = (p[0] | opaque[b]) ^ flip[b]`, `p[0]` needs Y, and so does `[b]` while X holds the loop's counter.
`b` is stored, and Y is loaded three times (0, `b`, 0). With `b` in X: `tax` / `ldy #0` / `lda (p),y` /
`ora opaque,x` / `eor flip,x` / `sta (p),y`, 6 cycles less for each of the 42 bytes
(252 a call; the workaround below saves 239). The counter is used only
to load Y (`l[i]`, `r[i]`). Counting in memory with `while` did not help: the compiler kept the variable in X
for the loop. Workaround: an `inline fn` that takes the byte `using X`. It writes through a global pointer, one
function for each offset: passing the pointer and the offset copied them to its parameters on each call (an
inline call's plain parameters are stored, constants too).

**Sorted** (decision 2026-11-30): a technique, not a compiler change before the release. It is in guide 11.13 and the
skill's `costs.md`, section 12, with the advice to compare both versions, since the helper moves the loop's counter
to memory. Small loops of 14 passes, measured on 2026-11-30 (`grousy bench`, C64, whole function):

| Loop | Without the helper | With it |
|---|---|---|
| One byte a pass, its index read through a pointer | 833 | 808 |
| Three bytes a pass, the first index read through a pointer | 1,775 | 1,626 |
| One byte a pass, its index read from an array (`ldy image,x`) | 678 | 793 |
| One byte a pass, its index two array bytes combined with `|` | 819 | 850 |
| Three bytes a pass, each index two array bytes combined | 1,850 | 1,795 |

So with one byte a pass the helper was slower when the index came from arrays. `draw_lines` does not change.

## V1 batch 4, Apple II step 3: the title and the attract pages (2026-11-29)

`attract.grousy` holds the title (lo-res blocks and four lines of text) and both pages. It is an overlay in hi-res
page 2's memory, 1,979 bytes of 7,168 (`$4000-$47BA`). `title.grousy` and `pages.grousy` stay resident: the loader
and calls into the overlay. The resident program is 22,172 bytes, with 360 free after the variables and 3 at the end
of `$1FFF`. In AppleWin (an enhanced IIe, and a II+ with a language card): the title, and a scratch build that
plays a 5-second game by itself and goes back to the title, which loads again; on the IIe also HOW TO PLAY and
SCORING. Nothing on the pages moves. The time a load takes was not measured.

- **A title letter's cell** is one byte of text page 1 (two blocks, one over the other), so the C64's layout is
  used as it is. Its corner triangles are one block of the two, and the colour bands are one block high.
- **The pages draw on page 1 while it is on show**, never with `video.message()`, which draws on both pages and
  would overwrite the overlay.
- **Tiles are at even byte columns only:** at an odd one, blue and orange swap (so do violet and green). The
  scoring grid starts at column 2, not 3.

### 8. An overlay's import that only other modules use is warned as unused

Only `title` and `pages` call `attract`, and the main file has `import attract @ page2`. The build warns "'attract'
is imported but not used. Remove the import", but removing it would move the module into the resident program.
Spec 8.5 leaves out this warning for an import that places a module in a bank, and says an overlay import is
warned as before. Workaround: `const _ATTRACT = attract.LETTERS` in the main file.

**Fixed** (decision 2026-11-30, question 198; the MMC1 follow-up): an import that places a module in an overlay is
never warned as unused, as for banks. The constant is gone: the `.system` file, `attract.bin` and the labels are the
same, and in the listing and the `.lines` file only the main file's line numbers moved.

### 9. `io`'s 1 KB file buffer cannot go anywhere else

`io.load_bin()` needs `io`'s private 1 KB buffer, on a page boundary, and more bytes for its code, path and
parameter lists. The buffer alone is more than the game has free, though 6 KB of page 2 would be free for it
during a load. The decision (question 195) names `load_bin`, but its estimate of the room left (about 670 bytes)
does not name the buffer. Workaround (kept, question 197): `title.load()` makes the OPEN, READ and CLOSE calls
itself with `apple2.mli`, with the buffer at `$5C00`. Unlike `load_bin`, it loads to a fixed address, so it does
not look at the file's type or aux type, and it cannot tell that a file is cut short.

## V1 batch 4, Apple II steps 4 and 5: known results and the map rebuild (2026-11-29)

- **The Apple II known result** (`expected/apple2-tick-2000.txt`) is the logic's state after 2,000 ticks of play on a
  IIe. The harness sets each game's seed and moves the script on by ticks of play. It is the same with the drawing
  slowed down and done on every tick, checked in a scratch change. The picture is not part of it, since
  which ticks are drawn depends on the time.
- **Across the machines** (question 189, `expected/levels.txt`): 20 levels (4 seeds each of levels 1, 2, 5, 9 and 15)
  and their finished platform maps and route tables are the same on the C64, the Atari and the Apple II.
- **AppleWin's SCORING page** (`GROUSY_REAL=1`, `expected/applewin-iie-scoring.png`) matched in 3 runs of 3. The first
  image written for it showed the title and was thrown away. That run took a shot at 31 s, with each shot from a
  separate start of AppleWin; why it showed the title was not found. Now one start takes four shots, at 28, 31, 34
  and 37 s, and the closest is compared.
- **AppleWin ran at about 82% of real speed on this computer:** a delay of 10.04 million cycles (9.8 s) took about
  12 s by the clock, sampled every half second. HOW TO PLAY lasted 12 to 13 s there, not 10. Its frames are the
  right length: 59,902 passes of a 17-cycle loop in 60 frames, about 17,000 cycles a frame. So no tick is lost.
- **A II+ showed the pages too briefly** (HOW TO PLAY for 297 ticks' time, SCORING for 353), since its estimate
  counted a tick of play's logic. `video.logic` now has the estimate: 27 units for the title and 2 for a page. The numbers here are
  from before the review fixes below. The title, HOW TO PLAY and SCORING take 502, 515 and 614 ticks' time on a II+, and 500, 510 and 609 on a IIe, with
  the pages' drawing. A pause and the game over still count a tick of play's logic, so on a II+ their ticks are short.
- **The map rebuild's slices:** one slice a tick (step 1's choice) took 44 to 50 ticks for a rebuild. In the same
  harness, finished or restarted rebuilds took 16 or 17 frames on the C64 and 10 to 14 on the Atari. With three
  slices a tick it takes 15 or 16, so `BUILD_STEPS` is 3. (Each machine also showed one longer first value, 48 to
  202, which was not looked into.) A slice takes 1,672 cycles on average and 3,103 at most on the Apple II (91
  slices); `frame_lines()` polls before each, and the II+'s estimate counts 6 units for each.
- **The polls with three slices:** the longest time between two in the scripted game is 4,177 cycles. The limit is
  4,550, so the margin is small. Level generation does not poll; it runs only during READY?.

## V1 batch 4, Apple II review fixes: the II+'s speed and the random seed (2026-11-29)

**The II+'s speed.** A II+ needs a joystick, and the harness had none, so the joystick's time was never measured.
With one added to `Apple2Chips` (11 cycles a count), a scripted game ran at 44.3, 43.6 and 43.9 ticks a second on
levels 1, 5 and 9 (6,000 frames each). There were two causes:

- **The joystick was not in the estimate:** `read_stick()` takes 1,450 to 2,200 cycles, about 1,750 on average.
- **Time was lost after each drawing:** at most 70 units were carried to the next tick, less than a drawing of 6
  objects (90). Drawing every second tick, the estimate came to 154 units for 140, but the 14 over were dropped each
  time, so it never skipped a second drawing to catch up. `MAX_SPENT` is now more than a drawing of 6 objects.

Measured in the same runs, and the estimate now. A unit is a pass of `pass()`, 321 cycles: 290 before, but it now also
looks at the buttons and the keyboard for the seed, below.

| | Cycles | Units |
|---|---|---|
| A tick | 20,436 (exactly 50 a second) | 64 (`TICK`) |
| A tick of play, without the joystick, the drawing and the waits | 8,740 to 9,080 | 28 (`LOGIC`) |
| `read_stick()` | 1,710 | 5 (`STICK`) |
| An object drawn, with its share of the erasing | 4,330 to 4,600 | 14 (`DRAWN`) |
| A rebuild slice | 1,680 | 5 (`SLICE`) |
| The most carried | | 90 (`MAX_SPENT`) |

`spent`, a `u8`, can reach at most 250 in play (90, 3 slices, the joystick, the logic and 8 objects); in the runs it
reached 197. The speed is sensitive to the estimates: `STICK` as 6 gave 50.9 to 51.3 ticks a second, and `DRAWN` as
13 (with `STICK` as 5 and `MAX_SPENT` as 100) gave 48.5 to 48.8. The final build:

| II+ with a joystick | 6,000 frames (a scratch test) | 2,500 frames (the suite's test) |
|---|---|---|
| Level 1 | 20,366 cycles a tick, 50.2 a second | 20,708, 49.4 |
| Level 5 | 20,386, 50.2 | 20,652, 49.5 |
| Level 9 | 20,223, 50.6 | 20,373, 50.2 |

It draws in about two ticks of five (about 20 drawings a second; before, in about half the ticks). What is
left of the difference from 50 is the estimate's error, which changes with the game. That is for one script: with
others, the follow-up review measured 49.5 to 52.6 ticks a second on this build, and the final one ran at 49.0 to
52.8 ("the suggestions", below). The title, HOW TO PLAY and
SCORING take 501, 505 and 602 ticks' time with a centred joystick, and 504, 508 and 606 without one (500, 511 and
609 on a IIe).

**The random seed.** On a II+ (and a IIc) the wait's passes were not counted, so there were only 256 seeds, all from
the number of reads. On a IIe they were counted to the end of the tick, so all presses in one tick gave the same
seed: the 8 presses in one tick of the new test gave one seed on each machine. Now `input.count_wait()`, in
each pass of both waits, stops counting when a button or a key goes down. The 8 presses, 600 cycles apart, give 8
seeds on both machines, and a press 256 reads later gives another. A press during a tick's work, not in its wait, is
not told apart from others in the same work. On a II+ a pass is 321 cycles, so presses closer than that may not be either.

The build is 22,214 bytes (45 more), with 363 free after the variables and 23 at the end of `$1FFF`, as before.
The longest time between polls in the sprite test's game is still 4,177 cycles.

## V1 batch 4, Apple II follow-up review: the AppleWin check (2026-11-29)

The check with four shots, the last at 37 s, failed in 3 of the review's 6 runs of one binary. At least in the
third, the title was on show at 28 and at 37 s. The check now takes a shot every 3 s until one matches, for 5
minutes, and stops there. A bad capture is passed over, since the next shot is compared too. A run with no match
fails, and keeps its shots.

| Run | Result |
|---|---|
| As first built, 2 runs | matched at 27 s in both |
| The final check but for a message, 5 runs | matched at 27 s, then at 162 s in 4 (AppleWin was slow by itself) |
| AppleWin slowed on purpose (below), 2 runs | matched at 174 s in both |
| Another picture as the expected one (the Atari's, of another size) | failed after 300 s |

Each of these matches was exact (0.00% of the pixels different). One more run, with the last change (a
message), matched at 27 s with 0.61% different, which was not looked into. The old check would have failed in the 4 slow runs and the 2 slowed ones.

- **The slow state can be made.** A control program fills one text cell for each 0.1 s of emulated time. It ran
  at 82 to 84% of real speed, and at 13% when Windows was told to ignore AppleWin's timer resolution
  (`SetProcessInformation` with `PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION`). The first review saw 12%.
- **What slows AppleWin by itself is still not known.** The same throttle is one candidate. Covering its window,
  minimizing it, 40 busy processes and Windows' other throttle (execution speed) did not change the control
  program's speed. While the check's AppleWin was slow, the control program, started by another script, ran
  at 82 to 84%, with the throttle turned off for it and without. So turning it off was not shown to help, and
  the script does not do so.
- **A new expected picture** (`GROUSY_UPDATE_VALIDATION=1`) is still one shot at 31 s, which a person must look at: in
  a slow run it shows another page.

## V1 batch 4, Apple II second follow-up review: the suggestions (2026-11-30)

**The polls.** Scratch runs in the harness: a IIe with the joystick, 6,000 frames each, on levels 5, 9 and 14, with 8
pseudo-random scripts each, with pauses and completed levels.

| Build | The longest time between polls in play, 24 runs |
|---|---|
| Before | 4,481 cycles (`nav.decide()`, through `find_hideout`, to the enemy's next poll) |
| A poll after `find_hideout`, and one after `input.read()` | 4,072 (to the end of `find_hideout`) |
| Also one before `find_hideout` | 3,539 (a sound's burst) |

- The limit is 4,550. The follow-up review's gap of 4,580 was not reproduced: its set-up is not recorded in full.
  The final build, with the noise change below, has 3,538 in 36 runs: these 24, and 12 without pauses (levels 1, 5,
  9 and 14, the suite's script and 2 pseudo-random ones).
- These are gaps in play. At the end of a level, before its first wait, `level_complete()` draws the HUD's score
  again and starts the player's float, in up to 5,183 cycles. A blank missed there only makes that screen a tick
  longer. This was not changed.
- The C64's and the Atari's builds are byte for byte the same. The sprite test also plays level 5 with the joystick,
  and its limit is 4,000 cycles: without the polls its two cases have 4,177 and 4,118, and fail.

**A IIe with a joystick runs a little slow,** which the gaps do not explain. The 36 runs ran at 49.1 to 50.0 ticks a
second, and 12 without a joystick (the build with the first two polls) at 50.0 to 50.1. No blank is missed: the frames that
`poll()` counted are the frames that passed, within 5 in each run, where the counts start and stop. The ticks are
dropped when three are already owed (`MAX_OWED`): 7 to 69 in each run, about what is missing from the total. Reading the joystick adds about
1,700 cycles to a tick, so there is more to catch up, and `MAX_SKIP` has a drawing at least every third tick. Nothing
was changed for this.

**A II+ with a joystick, the final build:** 20 runs of 6,000 frames, without pauses, on levels 1, 5, 9 and 14.

| Stick script | Ticks a second |
|---|---|
| The suite's (levels 1, 5, 9, 14) | 50.0, 50.0, 50.4, 50.1 |
| Pseudo-random, 2 scripts for each level | 49.0 to 51.7 |
| Centred | 52.7, 52.6, 52.7, 52.8 |
| Held down and right | 50.0, 49.8, 51.5, 50.0 |

So the range is 49.0 to 52.8, at most 5.6% from 50. The follow-up review's, on the build before these changes, was
49.5 to 52.6.

**The joystick's limits** in `input.read_stick()`, in the harness, on a IIe and on a II+: left up to 62, right from
195 and down from 195, 196 or 197 (with x at 0, 128 or 255; y did not change left's or right's). The intended
limits are 64 and 192, and a pass of the loop is 3 counts. Up is not used in the game. Its limit counts only in the
look for a joystick at the start, which is tested at 60 and 68. A limit moved by 8 counts fails the tests. The
joystick has still not been tried in AppleWin.

**The noise** now keeps its place in the ROM's page from burst to burst. Its 8 bursts for a cracked tile, with set
bytes in place of the ROM's, all had the same times between their 4 clicks; now each has its own. Two instructions in
each click take 8 cycles more. **It was not heard, before or after.**

The build is 22,247 bytes (33 more: 11 for the polls, 22 for the noise). There are 10 bytes free at the end of
`$1FFF` and 358 after the variables. `noise()` itself grew by 4 bytes: its new variable, in zero page, moved
`video.tile_ptr.t` out of it.

**The AppleWin check:** it matched at 30 s on this build (one run, 0.00% of the pixels different). An error while
a shot is compared now stops the script and is the error shown (a test, with `GROUSY_REAL=1`).

## V1 batch 4, Apple II third follow-up review, and the space bar with an arrow held (2026-11-30)

**The poll in `pick()`.** One before each try for a respawned enemy's place. Scratch runs in the harness: 6,000 frames
each, without pauses, on levels 1, 5, 9, 14 and 20, with 4 pseudo-random scripts each. The scripts for the keys use
the space bar as fire in half of the runs and button 0 in the others.

| Machine | Runs | Ticks a second | Longest gap between polls | Without the poll in `pick()` |
|---|---|---|---|---|
| IIe, keys | 20 | 49.98 to 50.10 | 3,525 | 3,604 |
| IIe, joystick | 20 | 49.3 to 49.9 | 3,525 | 3,534 |
| II+, joystick | 20 | 49.3 to 50.9 | not used there | not run |

The review's gaps of 3,836 and 3,703 (3,507 and 3,467 with the poll) come from its own scripts, which are not
recorded, so they were not reproduced here. Its estimate of 4,800 for four slow tries no longer applies. The 3,538
above is from the build before this one, with other scripts, which were not run again. All 60 runs are on the final
build, and none had an index error.

**The space bar with an arrow held** (found by the developer, on a IIe's keys): the player jumped straight up. The
keyboard has only the last key pressed, so the space bar hid the arrow.

A probe in AppleWin (an enhanced IIe) printed `$C000`, `$C010` and a count of frames at each press and each change
of the bit for a key down. Window messages were the keys:

| Keys | What the program saw |
|---|---|
| Right down, then space down | the space bar's code; a key is down |
| Space held for 2 s, with no repeats sent | nothing more |
| 30 repeats of the space bar, sent about every 50 ms | presses, 2 to 8 frames apart |
| Space let go, right still down | nothing: still the space bar's code, and a key is down |
| Space again | one press |
| Space and right let go | no key is down |

So keeping the arrow is not enough: while it is down, each later press of the space bar would look like the first one
still held, and only the first would jump. `input.read()` now does two things:

- **It keeps the left or right arrow held just before the space bar** (`key_dir`), until no key is down or another
  key is pressed. Down is not kept, since it would end the jump. READY? does not read the controls, so
  `draw_level()` forgets the arrow.
- **While an arrow is kept, the space bar again is a new press** if 10 reads (`NEW_PRESS`) have passed since the
  last press or repeat. AppleWin's repeats above were at most 8 frames, about 7 reads, apart. With no other key
  down, the bit for a key down shows when the space bar is let go, so nothing changes. (With another key down but no
  arrow kept, it does not show that: the next section has the fix.)

What is left, since the keyboard does not show it:

- An arrow let go while the space bar is down still counts until the space bar is let go too.
- The space bar let go while the arrow is down still counts as fire, so such a jump always has its full height.
- The first repeat of a held space bar counts as a press. It comes after a longer wait, when a jump is usually
  still in the air, where it does nothing. After a short jump, under something low, it can make one more.
- Presses less than 10 reads (0.2 s) apart count as repeats.
- An arrow pressed during a jump hides the space bar, as before, so the jump ends early.
- **A real IIe's own repeat was not tried.** If it goes on with the space bar's code after the space bar is let go
  with the arrow down, later presses are taken as repeats until the arrow is let go. An Apple key as fire has none
  of these limits.

Tests: the reads (what is kept and what is not, and a II+), presses 3, 9, 10 and 40 reads apart with each arrow and
with none, the arrow forgotten over READY?, and two jumps to the right in play with the arrow down all the time (55 and
56 pixels). The first versions of four cases failed on the old code: the steps, the
two later presses, and the jumps. The reads' tests then moved from the title to play, and the READY? test was added.
Each part of the fix undone alone (the kept arrow, the new press, the wait, the check for an arrow, 11 reads, the
READY? line) fails at least one test.

In AppleWin (an enhanced IIe), with the same kind of messages and no repeats: the space bar started a game. With right
down all the time, two presses of the space bar each gave a jump, and the player went to the right. Two of the 8 shots
were black, and the cause was not looked into. Nobody has played it with a real keyboard yet.

The build is 22,340 bytes (93 more: 3 for the poll, 90 for the keys). There are 46 bytes free at the end of `$1FFF`
and 103 after the variables, and 143 bytes of padding before them. The variables moved up by a page, so the room
after them went down by 255. The overlay grew by 66 bytes, to 2,053 of its 7,168. `attract.grousy` did not change, but
several of its variables are no longer in zero page (found by the fourth follow-up review). The C64's and the Atari's builds are byte for byte the same.

## V1 batch 4, Apple II fourth follow-up review: the space bar after another key (2026-11-30)

**The finding:** after Down or Esc with an arrow still held, only the first press of the space bar counted. A later
press counted only while left or right was kept, and any other key cleared that, though the arrow could still be down.

**The fix:** `key_dir` is now `OTHER` (`$80`, not a control's bit) after any key but left, right and the space bar.
It is not a direction, so the arrow is still forgotten and Down is not kept. But the space bar's next press counts,
by the same rule of 10 reads. With right down all the time, then Down or Esc tapped, presses of the space bar at
reads 4, 19 and 35 all count now (before, only the one at 4). Each read starts from `OTHER` when a key is down, so
these keys need no code of their own. The whole fix, with READY? below, is 6 bytes. The review's version, with a
line for each key and without READY?, was 17.

**Over READY?** `draw_level()` now sets `OTHER`, not 0, since any key may be down when play starts. The old code
failed the new test: button 0 starts the game, the space bar goes down over READY?, and reads 0, 20 and 40 of play
should each have a press, but none did. The other choice was to leave this as a limit.

The cost is for a space bar held alone from before play, which gives the same reads: a repeat 10 reads or more after
the last press or repeat counts as a press. Scratch runs, with button 0 starting the game, the space bar down from
then on, and a repeat every 7 reads:

| The first repeat in play | Reads that start a press |
|---|---|
| Read 0 | 0 |
| Read 5 | 0 |
| Read 12 | 0 and 12 |
| Read 25 | 0 and 25 |

The press at read 0 is the space bar's own, so these runs had at most one more, which can make one more jump. A space
bar that starts the game itself and stays down, with a repeat every 7 reads, gives no press in play (a test). From
the code, one held from 10 reads or more before the end of a level, with no repeat read until play starts again,
gives a press then. That was not run.

What is left, besides the list in the section before:

- After another key, as after an arrow, the first repeat of a held space bar counts as a press.
- A jump after Down or Esc goes straight up, also with the arrow still down. The keyboard does not show the arrow.
- Another key and then the space bar, both pressed between two reads, look like the space bar alone: no direction,
  and its later presses do not count until no key is down or another key is pressed. Only `draw_level()` sets
  `OTHER` for a time with no reads, so the same can happen in the wait of the game over and while the title loads.
  This is worked out from the code, not run.
- **Esc has the same kind of problem, as before:** with right down all the time, Esc pressed three times, 21 reads
  apart, gave one press (a scratch run). So the second does not end a pause until a read finds no key down or
  another key. Down gave one press too, but the game uses only whether Down is held. From the code, Down let go with
  an arrow down still counts as held until a read finds no key down or another key.

Tests: the presses 3, 9, 10 and 40 reads apart now also after Down, Esc and A; right, then Down or Esc, then three
presses of the space bar, with only fire held after the tap; and the two READY? cases. Five cases failed on the old
code: the presses 10 and 40 reads apart, both sequences, and the press over READY?. The other READY? case is for the
wait between presses. Each of these changes alone fails at least one test: no `OTHER` in the reads; in
`draw_level()`, 0 in its place or no line at all; `OTHER` not masked out of the controls; no wait between presses;
no check of `key_dir`.

The build is 22,346 bytes (6 more), which the padding before the variables takes (137 bytes now). There are still 46
bytes free at the end of `$1FFF` and 103 after the variables, and the overlay is still 2,053 bytes. The new
instructions take at most 7 cycles in each read of the controls. The speeds and the longest gap between polls were
not measured again, but the suite's tests of them pass. The AppleWin check of SCORING matched (0.00% different). The
new sequences were not tried in AppleWin or on a real keyboard.

## Requested by the developer: jump on the Apple keys (2026-11-30, done)

**Done on `v1-apple2-controls`** (the next section): the space bar was dropped, with its code and tests. The request
as it was written:

Played in AppleWin (enhanced IIe) after the merge: with the keyboard, the space bar cannot give a high jump with
control in the air, since the IIe's keyboard gives only the last key and whether any key is down, so an arrow
pressed while the space bar is held is not seen as held. Open Apple and Solid Apple are joystick buttons 0 and 1
(`$C061`, `$C062`), read apart from the keyboard, so they can be held with an arrow. The developer's request: on the
keyboard, jump is a modifier key (Open Apple or Solid Apple; Left and Right Alt in AppleWin). Open question for the
developer: drop the space bar as fire (and with it `key_dir`, `key_age`, `NEW_PRESS` and their tests), or keep it
as a fallback. Either way the help page, the README, the skill's Apple II page and the tests change with it. A
II+ loses nothing: its keyboard shows no key held, so it already needs a joystick.

## V1, Apple II controls and 50 Hz (2026-11-30)

**1. Fire is the buttons only.** The space bar does nothing. `key_dir`, `OTHER`, `key_age`, `NEW_PRESS` and
`draw_level()`'s reset are gone: 115 bytes less with the new text (22,231). The title says PRESS FIRE OR OPEN APPLE,
since a player with a keyboard sees it before HOW TO PLAY. HOW TO PLAY has a new line, FIRE - OPEN APPLE OR SOLID
APPLE, on row 9, and the line below it moved from row 10 to 11. The overlay is 2,038 bytes.

`input.count_wait()` stopped at any key. A key pressed before fire in the same tick then hid the time of fire's
press: with the old line, the new test (8 presses of fire in one tick, after a key) fails on a IIe and on a II+. Now
only the buttons stop it. That also makes a pass of a II+'s wait 4 cycles shorter: a unit is about 317 cycles (it
was 321), and a tick of 64 about 20,300. The estimates themselves did not change.

**2. 50 Hz on a IIe: it fits,** in 32 bytes more (22,263). There are 8 bytes free at the end of `$1FFF` and 363 after
the variables. `start_frame_irq()` waits for the start of a blank, then for `apple2.wait(84)`, 18,787 cycles. A 60 Hz
frame (17,030 cycles) is then over, and `$C019` shows the next blank. A 50 Hz frame (20,280) is not over, and it
shows the picture. The harness's frames of 275 lines count as 60 Hz and of 300 as 50 Hz. The ROM routine at `$FE1F`
tells a IIgs (Apple's technical note Misc #7; only summaries of it in search results were read). Without that check,
the harness's 50 Hz IIgs at a IIe's speed is taken for a 50 Hz IIe. An accelerator card in a IIe could also be taken
for 50 Hz (worked out, not run).

**3. The speeds, measured again** (scratch runs in the harness, not committed): 6,000 frames each on levels 1, 5, 9, 14
and 20, with 4 scripts each. One script of each 4 has no input in play (the joystick stays centred); the others are
pseudo-random. A second is 1,021,800 cycles at 60 Hz and 1,014,000 at 50 Hz (60 or 50 whole frames). There were no
index errors.

| Machine | Runs | Ticks a second | Longest gap between polls |
|---|---|---|---|
| IIe, keys, 60 Hz | 20 | 49.90 to 50.08 | 3,552 |
| IIe, keys, 50 Hz | 20 | 49.96 to 50.10 | 3,552 |
| IIe, joystick, 60 Hz | 20 | 49.24 to 50.06 | 3,538 |
| IIe, joystick, 50 Hz | 20 | 49.13 to 50.08 | 3,552 |
| II+, joystick, 60 Hz | 20 | 49.02 to 51.30 | not used there |

A blank is 4,550 cycles at 60 Hz and 7,800 at 50 Hz. The scripts are not those of the sections before, so their gaps
(3,525) are not compared with these. A 50 Hz II+ was not run.

**4. AppleWin** (1.32.1.0, an enhanced IIe, no joystick, window messages as the keys):

- **The reads:** a probe with the game's own `input` and `video` modules printed what was held and pressed. Left Alt
  and Right Alt were tried with the left arrow, and Left Alt with the right and down arrows and with Esc, with the
  key or Alt first for the right arrow and Esc. All 25 changes were as expected, at 60 Hz and at 50 Hz. The space bar
  gave none.
- **50 Hz:** with `-50hz` the probe showed `hz50` as 1, and with `-60hz` as 0, so `$FE1F` in the IIe's real ROM keeps
  the carry. Ticks were not counted in AppleWin.
- **The game at 50 Hz:** the space bar did not start it, and Left Alt did. Right with Left Alt jumped to the right.
  Right Alt with Esc, with the right arrow down and the player in the air, paused it. A second Esc with the arrow
  still down did not end the pause (the known limit). The title and HOW TO PLAY were looked at, at AppleWin's default
  rate. The SCORING check matched at 30 s (0.00% different).
- **Alt+Esc in Windows:** AppleWin's manual says that it keeps Alt+Esc from Windows unless it is started with
  `-no-hook-system-key`, so pausing during a jump should not switch windows. **Nobody has pressed it on a real
  keyboard:** window messages do not go through Windows' shortcuts.

**Tests:** either Apple key with each arrow and Esc, with either first, and with another arrow pressed while fire is
held; the jump's height (93 pixels, 23 when the key is let go after 10 ticks, and 93 with the arrow changed on the
way up); the space bar in play, on a II+ and on the title; the seed with a key pressed first; which machines count as
50 Hz; the ticks in 300 frames (250 on a 60 Hz IIe, 300 at 50 Hz, 250 on a IIgs at either rate); the known result and
the sprites at 50 Hz too. Four changes were tried alone, and each fails at least one test: `count_wait()` also
stopping at a key, only button 0 as fire, no check for a IIgs, and the skip also at 50 Hz. The 60 Hz known results did
not change, and the C64's and the Atari's builds are byte for byte the same.

## V1 batch 5, the NES (2026-12-01)

`src/nes/`, on the `mmc1` board, with its own main file. The rules of the game did not change, and the only shared
changes are `score.grousy`'s arithmetic (gap 10) and `game.grousy`'s calls that centre messages (below). The C64's, the Atari's and the Apple II's files, `attract.bin` too, are
byte for byte the same as before, built with the same compiler.

### What fits

| | Used | Of |
|---|---|---|
| Fixed bank (the game, the enemies, the player and most of the front end) | 12,171 bytes, with the 16 at the end (spec 12.2) | 16,384 |
| Bank 0 (`levelgen`, `nav`, `art`, `title`, `pages`) | 14,931 bytes | 16,368 |
| RAM from `$0200`, with the 256-byte sprite buffer and the padding for pages | 1,533 bytes | 1,536 |
| RAM from `$6000`, with the padding for pages | 8,108 bytes | 8,192 |

The image has 32 KB of program. The startup code selects bank 0 and it stays selected, so the game never selects a bank
and does not import `mmc1`. The variables fit with the placing by page. If more are added, the compiler makes the
layout again without it (spec 12.2), and indexed reads then cost a cycle more where they cross a page.

### The screen

- **The playfield keeps its size** (question 207, settled on 2026-12-01 as built). It is 320 pixels wide and the NES shows 256. So it is
  in two nametables side by side, and the screen scrolls with the player, up to 8 empty pixels past each end. The
  other ways were not built. At 4/5 of the width a tile is 12.8 pixels. At 3/4 it is 12, so the tiles share characters
  and the palettes (16 x 16 pixels) do not match the tiles. Between 64 and 72 pixels of the playfield's width
  are off the screen at a time, so an enemy there is not seen.
- **PAUSED and the game over's lines are centred on the screen** (the same decision). They were centred on the
  playfield, so up to 40 pixels off. Now each is background text at the column nearest to the screen's centre, at most
  4 pixels off. HIGH SCORE and its score are one line of 17 characters. The game calls `video.center_line(n)`
  before each line, and `video.center_end()` after them, or after a pause once the tiles are back. On the NES, the
  first works out the camera again, since the player moves in the tick in which the time runs out, and then a shift
  that the text and `restore_tiles()` add to their column. It takes 84 bytes. On the other machines both are empty inline
  functions, and the builds are byte for byte the same. A call that returned the column did not work out: as an
  inline function it changed those builds (the order in which the arguments are stored), and as a `const fn` it did
  not compile, since one cannot be called in a function's code. HIGH SCORE's 17 is a number, since a constant made
  with `len(HIGH_SCORE)` moved that text to the start of the data. READY?, and LEVEL COMPLETE with its bonus lines, stay centred on the playfield.
- **The HUD's row does not scroll.** Sprite 0 is behind the E of SCORE, on its bottom row of pixels. The handler waits
  for its hit and sets the playfield's scroll in the empty lines below. MMC1 has no scan-line interrupt, so this wait
  is the handler's: at 60 Hz it ends about 5,000 cycles after the NMI. It waits only once the HUD has been sent, and
  each of its two loops ends by itself after 500 passes.
- **Cells and the queue.** A cell of the map is 2 x 2 tiles with its own palette. Drawing changes a copy in RAM and
  puts the cell in a queue, unless it is there already. So the queue (256 entries for 240 cells) cannot overflow, and
  no drawing waits for it. The handler sends at most 9 cells in a vblank, about 140 cycles each by the listing. When
  the HUD is sent (32 bytes, unrolled by a generator) it sends 3 fewer, and with the palette 2 fewer. A whole level
  takes 27 frames.
- **In time:** in 2,000 ticks of play and at a level's end, the handler's
  last write to the PPU came at most 1,953 cycles into the vblank, which is 2,273 cycles at 60 Hz. No write to
  `$2006`, `$2007` or `$4014` with rendering on came outside it, also on the title and the pages, and every split was set in lines 23-31 (25-31 in a
  shake).
- **Colours:** white is colour 3 of all four background palettes, so text needs no palette of its own. Red is with the
  bricks, and green and cyan, and purple and yellow, share a palette. So every treasure has its C64 colour, also next
  to others, but not the C64's dark grey shading. The score flashes yellow with a second set of digits.
- **Sprites:** 8 x 16. The player is first in the buffer, and the other objects start from a different one each tick.
  With all 8 objects on one line (20 sprites, and the PPU draws 8), each was drawn whole at least once in 7 ticks, and
  the player in all 7. Objects that overlap also change places. A sprite whose left edge is off the left of the screen
  is left out, so an object there goes in steps of 8 pixels. The popups have the C64's colours.
- **The title's** letters fall as white sprites and land as tiles. Their 10 rows use 10 of the 12 colours of the
  background palettes, so a step of the colour bands sends 16 bytes of palette. **The pages** are laid out again for 32
  columns. The chain values are white, since no background palette has all of the popups' colours.

### Ticks, the rebuild and the seed

- **50 ticks a second,** as on the other machines (question 190's rule; on the NES, question 207, settled as built). At
  60 Hz every sixth frame has no tick. `start_frame_irq()` times a frame with a loop of 17 cycles a pass. The harness's
  60 Hz NES, 50 Hz NES and 50 Hz clone are told apart. **Found by the test:** the first version timed a frame with the
  split's wait in it, which is longer at 50 Hz, and took a 50 Hz NES for a 60 Hz one.
- **The time:** from reading the pad to the wait for the next tick, with any handler that ran in between, over 3,001
  ticks a run (scratch runs in the harness, not committed):

  | | Average | Longest |
  |---|---|---|
  | 60 Hz, level 1 | 10,299 cycles | 20,002 |
  | 60 Hz and 50 Hz, level 9 | 10,018 | 17,573 |

  A 60 Hz frame is 29,781 cycles, and the handler takes about 5,000 of them (from the line it ends on), so about 24,700 are left. No tick was owed
  at the start of a wait in any run. `sprites.render()` took at most 3,962 cycles. It is plain Grousy and was not
  compared with assembly.
- **The rebuild** (question 189): 3 slices a tick, as on the Apple II. The slowest took 15 ticks.
- **The random seed:** the number of pad reads, and the passes of the waits for a tick until a button that starts a game
  goes down. Presses at 8 times in one wait, and one 256 reads later, gave 9 different states.

### Sound

Pulse 1 (a duty cycle of 50% for the C64's pulse, 25% for its saw) and the noise channel, with the registers' values for
all 113 ticks of the effects worked out at compile time. `$4003` is written only when it changes, since each write
restarts the wave. The periods are a 60 Hz NES's. A 50 Hz one's clock is 7% slower, so its notes are about a semitone
lower. The developer played the game in Mesen and,
asked about the sound, found no problem (below).

### 10. The library's decimal arithmetic is wrong on the NES (a library bug)

The NES's CPU has no decimal mode (spec 12.1), so `sed` does nothing there. The routines of `bcd` that add and subtract
use it, and so do `wide`'s decimal output and `float.dec`. They compile for the NES without an error and give wrong
results. Found in Mesen: the timer went from 060 to 05F, which the HUD showed as "05?". With this branch's compiler, in
`grousy run` (the library has not changed):

| | C64 | NES |
|---|---|---|
| `bcd.dec` of `$60, $00` | `$59, $00` | `$5F, $00` |
| `wide.dec32` of 12345 | `12345`, 5 digits | `3039`, 4 digits |
| `float.dec` of 1234, 0 decimals | `1234`, 4 characters | the codes `$34 $04 $32`, 3 characters |

The tests of `bcd` and `wide` that check these results have the trait "Platform c64", since their fixed addresses
(`$4000`) are not RAM on the NES. So the runs with `GROUSY_TARGET=nes` leave them out (without the filter, 22 of the 27
tests in `BcdTests` and `WideTests` fail; not all of them need decimal mode).

Not changed here, since validation programs are written without changing the compiler or its library (question 206).
**Workaround:** `score.grousy` calls a module of its own, `decimal`, which calls `bcd`. `nes/decimal.grousy` replaces it and
works a digit at a time. Once the library is fixed, both modules can go. `decimal` has score's five changes, not
general routines: an inline function with a pointer parameter copied the pointer first, which made the C64's build 19
bytes larger. Its values are `using A`: as plain parameters, the sizes stayed the same but zero page addresses moved.
A test compares every two digits, at 11 starting values, with C# on all four machines.

**Fixed** (milestone "Decimal arithmetic on the NES", branch `nes-decimal`): the NES has its own `bcd`
(`lib/nes/bcd.grousy`), and `wide` and `float` convert to decimal through `bcd.double_add`, so all three give the C64's
results on the NES. The workaround is gone: `score.grousy` and `nes/popup.grousy` call `bcd` again. The C64's, the Atari's
and the Apple II's files (`attract.bin` too) are byte for byte the same as with the workaround; the NES's fixed bank is
48 bytes smaller (12,123), and its RAM did not change. The test of every two digits now calls `bcd` as `score.grousy`
does, on all four machines.

### Known results

- **`expected/nes-tick-2000.txt`:** the state after 2,000 ticks of play, with the Apple II test's seeds and script. It
  is the same at 60 Hz, at 50 Hz and on the clone, and the same as `apple2-tick-2000.txt` but for the title line. Both
  machines run 3 rebuild slices a tick, so the whole logic did the same on both.
- **`expected/levels.txt`:** the NES makes the same levels and route tables as the other three machines.
- **Mesen** (2.1.1): the SCORING page at frame 1,500, `expected/mesen-scoring.png`.
- **Also looked at in Mesen, at 60 Hz:** the title, HOW TO PLAY, READY?, play with the scroll at both ends, a shake,
  the score's flash, level complete and game over. At 50 Hz (Mesen takes a file with `(E)` in its name for a PAL one):
  a shake and the pause. The game's own `ntsc` was 1 and 0. A script pressed the buttons.
- **PAUSED and the game over's lines, in Mesen:** with the player at each wall, at 60 and 50 Hz, they were in the
  middle of the screen, and the tiles were back after the pause. A script pressed the buttons, and set the player's
  place and the end of the time.
- **Played by the developer** in Mesen to level 3, with no problems found: the build of `d3b7375`, before the messages
  were centred on the screen. The sound, the shake and busy scenes were asked about. The frame rate was not noted.
- **Not checked:** play by hand since the messages were centred, a real NES, and a 50 Hz clone in Mesen. The harness's PPU has the vblank,
  the NMI and sprite 0's hit, but no pixels and no limit of 8 sprites a line (the test of it takes the first 8 from
  the buffer).

## V1, the Atari treasure colours test (2026-12-02)

Roadmap "V1: Atari treasure colours, a test" (decision 2026-11-30). A test only: **the game did not change.** The
builds were scratch copies of `examples/smashy-smashy` outside the repository, in `C:\game-dev\treasure-colours\`
(`README.txt` there lists the files), with this repository's compiler at `d242ed1`. The pictures are in its
`pictures\` folder for the developer, who decides next (roadmap).

### What was tried

Each treasure (15: three tiers of shapes, five types each) has its own four characters, so a look made of other
pixels costs no characters: the characters are recoloured at compile time, as the marks are today (`marked_row()`).
In `chars.bin` a treasure's body is pixel value 11 (the cell's own colour), its highlight 10 (PF1, light grey `$0A`
in play) and its shadow 01 (PF0, dark grey `$04`). In ANTIC mode 4 the high bit of a character makes its 11 pixels
PF3 (gold, `$1C`) instead of PF2 (red, `$34`; blue on the floor's rows).

| Look | How | Used for |
|---|---|---|
| gold | as today: body 11, the high bit set | type 5 (the C64's yellow) |
| red | body 11, the high bit clear (PF2, the bricks' and red enemies' colour) | type 4 (the C64's red) |
| silver A | body as PF1, highlight PF1 (none), shadow PF0 | type 2 (cyan), set A |
| silver B | body as PF1, highlight as 11 with the high bit (a gold glint), shadow PF0 | type 2, set B |
| dark grey A | body as PF0, highlight PF1, shadow PF0 (merges with the body) | type 1 (green), set A |
| dark grey B | body as PF0, highlight as gold glint, shadow PF0 | type 1, set B |
| two-tone A | the high bit per character: the top two gold, the bottom two red | type 3 (purple), set A |
| two-tone B | pixels only: gold body, the bottom half's body as PF1 (gold over silver) | type 3, set B |

The types were given the look nearest their C64 colour, which also orders them by value within a tier: dark grey
(100), silver, two-tone, red, gold (500). Set A and set B were each built with and without today's marks (dots and
bar, 11 pixels in the top characters: gold where the top characters have the high bit, red on the red type, whose
characters cannot have it).

Scenes, each on an 800 (48 KB, PAL) and an 800XL (64 KB, NTSC), AltirraOS, through `tests/tools/altirra-shot.ps1`:
`show` (a still playfield: each tier's five types 3 columns apart; all 15 touching side by side and stacked with
different types next to each other, bricks under them and beside them; a row of them right above the floor), a
generated level 1 and level 11 straight from startup (shots at 7, 13 and 19 s, with enemies moving), and the SCORING
page. Today's game is the `today` set (the scratch build with today's looks), 80 pictures in all.

### What the pictures show

- **All five types are told apart** without the marks, in every tier, apart and touching, on both machines, in set
  A. In set B, the two-tone (gold over silver) and the silver with a gold glint are both gold and grey and are
  harder to tell apart at a glance, more so on NTSC; set A's gold over red is clear.
- **Dark grey on black:** `$04` is dim but readable on both machines; the light grey highlight (A) gives it an edge,
  the gold glint (B) less so. On the black background nothing else is that dark, so it is not confused.
- **Red next to bricks and enemies:** the red type is the bricks' colour (PF2) and the red enemies' (`$34`). On a
  brick row the treasure still reads by shape (the bricks have the mortar pattern), but in a level a red treasure
  beside a red enemy is the same colour, on PAL (crimson) and NTSC (rust brown, close to the bricks' brown). Gold
  was already the colour of enemies carrying a treasure (`$1C`), so this is not new in kind.
- **The row above the floor:** the floor's DLI changes PF2 to blue only from the floor's row; red treasures and the
  red halves of two-tone A right above it stay red on both machines.
- **NTSC:** gold `$1C` is yellow-green on the 800XL (it is today too), and red is brown.
- **Marks:** with five colours the marks are not needed to tell the types apart; with them, set A's red type has
  red marks (the gold marks need the high bit). Without marks the tiles look cleaner, as on the C64.
- **SCORING:** the page shows the five looks per tier, readable on both machines.

### What the best version would cost

Set A (the clearest) without marks or with them: the dark grey, silver, red and gold looks cost nothing (the
characters are made at compile time, the same 608 bytes; red only clears the high bit in `tile_char`). Two-tone A
needs the bottom characters' high bit apart from the top's: a second table `tile_low` (31 bytes, as `tile_char`),
and `draw_tile()` and `pages.put_tile()` read it for the bottom two characters (`ch = tile_low[t]` after the top
two). Measured in the scratch build's listing:

| | today | two-tone A |
|---|---|---|
| `video.draw_tile` | 68 bytes, 115 cycles | 72 bytes, 121 cycles |
| `pages.put_tile` | 56 bytes | 58 bytes |
| `tile_low` | | 31 bytes |
| total | | **+37 bytes**, **+6 cycles a tile** (1,440 for a whole `draw_level()`, 48 a frame in the level-complete dissolve) |

Two-tone B (pixels only) costs nothing, but reads less clearly (above). Both cost nothing in RAM.

### The choice: set C, without the marks (2026-12-02)

After the review the developer asked for a set C: set A, but type 3 dark grey over red by pixels (the top two
characters' body as PF0, the bottom two's left as their own colour, red, with no high bit). The developer played
it and chose it without the marks, and it is now the game's (`atari/video.grousy`, `treasure_row()`): dark grey,
silver, dark grey over red, red, gold. Only gold has the high bit in `tile_char`; every other look is pixels made
at compile time, so `draw_tile()` and `pages.put_tile()` are unchanged and the program is the same size (22,095
bytes). The characters match the scratch build `C-nomarks-level1.xex` byte for byte; its `tile_char` also set the
high bit on the dark grey and silver treasures, which have no pixels of their own colour left, so it showed nothing.
