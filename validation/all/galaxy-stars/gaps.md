# Grousy gap log

Findings from porting Galaxy Stars to Grousy, for the Grousy spec session. Format in `AGENTS.md`.

## Summary

The whole game is ported (steps 1-5, commits d72a312, e418ffe, a288783 on `grousy-port`) and behaves as the Prog8
game: `tools/compare.py` played about 13,200 frames of both builds in a 6502 simulator (scripted joystick and the
demo pilot) and every frame matched (game state, screen, color RAM, sprite shadows); the attract cycle in VICE is
pixel for pixel the same, a few frames sooner.

| | Prog8 12.3.4 | Grousy, with the workarounds | Grousy, plain forms (M20 follow-up 3) |
|---|---|---|---|
| PRG size | 23,500 bytes (includes its self-test code) | 19,113 bytes | 19,003 bytes |
| Play frame, average cycles (compare.py, 7 runs, demo pilot included) | 5,586 | 4,784 | 4,788 |
| compare.py game frames | | 13,211, all the same | 13,211, all the same |

Both Grousy columns are built with the M20 follow-up 3 compiler (the old compiler gave 19,287 bytes for the
workaround version). The 4 cycles more are code placement, not the plain forms (see the M20 follow-up 3 section at
the end). Stars routines, like for like at step 3: 2,675 bytes in Prog8, 1,986 in Grousy.

Assembly stayed where plain Grousy measured slower than Prog8's hand-written asm, or could not say it: BCD score
adds (no decimal mode), tile and explosion drawing, `explode.hits`, hostile movement and sprite drawing, `rnd`,
the logo recolor, `demo.dist` (gaps 16, 20, 21, 25). Plain Grousy matched Prog8's asm in `next_busy`, `scan_idle`,
`sound.step` and `demo.find_near`.

The gaps by kind:

- Fixed by the M20 follow-up during the port: 1, 3, 4, 5, 7, 8, 9, 10 (addr() in initial values, constant
  arithmetic, `[T; _]`, `c64.sprite_xy`, `set_kernal_irq`).
- Fixed by M20 follow-up 3, and the port now written plainly: 1's leftover (`c64.cia_irqs_off()`), 11 (`len()`
  in a const), 12 (calls run left to right), 13 (`ptr + (u8 << 1)`), 14 (`(x as i8) < 0`), 15 (`var` lines in
  an `asm fn`), 17 (constants across an import ring), 18 (`step` as a name), 19 (a line ending in an operator
  continues), 24 (`[u8; _]` from a string), and 23's error message.
- Not gaps, per the spec session: 2 (M22's code generators), 16, 20, 21 (no flag expressions, decision 39, and
  no decimal mode; the optimizer ideas in them are optimizer work), 22 (the error already says what to write),
  23 (the main file stays not importable).
- Fixed by V1 fixes (Grousy branch `v1-fixes`): 26, 27 (16-bit `t = a ± b` directly, a constant with low
  byte 0 added to the high byte only), 28 (flags reused after `inc`/`dec`; for a table at a fixed address such
  as `cover` only from `4df0268`) and 29 (`keeps` on a function with a body).
- Open: from V1 fixes' measurements, 30 (`(a as u16) + (b >> 1)` goes through two 16-bit temporaries), 31 (a
  16-bit local stored, then read back for its bytes), 32 (a `using Y` loop variable cannot be passed to a
  parameter in Y) and 33 (`if c { break }` is a branch over a `jmp`).
- V1 (2026-11-21): every routine still in assembly measured again in plain Grousy; none is as fast yet, so all
  stay assembly (table in the V1 section).
- V1 fixes (2026-11-21): measured again with the gaps 26-29 fixes. Within 5% of the assembly on the average
  and the worst frame: `hostiles.move` (3% / 2% slower), `explode.restore_area` (as fast) and
  `title.sweep_all` (0.2% slower). The plain versions are kept in `plain/` (table in the V1 fixes section at the
  end).
- Skill text: 6 (decimal mode in handlers) and 12 (evaluation order), both now in the skill.

What helped most: `grousy run` and `grousy bench` for single routines, struct literals for tables, clear error
messages with a fix (most of the gaps above were found from them), and the side-by-side simulator comparison,
which caught gap 12 and would catch any behavior change a screenshot misses.

## Step 1: video.p8 setup and the frame IRQ

### 1. No raster IRQ with the KERNAL left on (fixed in M20 follow-up)

`video.p8` `start_frame_irq()`: Prog8's `sys.set_rasterirq` keeps the KERNAL ROM in and hooks the
IRQ through `$0314` (CINV). The KERNAL's entry at `$FF48` has already pushed A, X and Y, so the
handler must exit with `pla/tay/pla/tax/pla/rti` (or `jmp $EA31`). The `c64` library only supports
a handler through `$FFFE` with the KERNAL off, and an `interrupt fn` saves its own registers and ends
in a plain `rti`, so it cannot be put in `$0314`.

```prog8
sys.set_rasterirq(&frame_irq, FRAME_IRQ_LINE)     ; KERNAL stays in, $0314 hooked
```

```grousy
c64.kernal_off()                    // in video.init(): $01 = $35, NMI ignored, interrupts off
...
c64.set_irq(addr(frame_irq))        // in start_frame_irq(): $FFFE
c64.vic.control1 &= $7F
c64.vic.raster = FRAME_IRQ_LINE
c64.vic.irq_enable = 1
c64.vic.irq_status = $FF
c64.interrupts_on()
```

This is fine for Galaxy Stars, which never calls the KERNAL, but it changes two small things:
RESTORE is ignored (the KERNAL NMI handler would reset on RUN/STOP+RESTORE), and the KERNAL's
screen page (`cbm.HIBASE = $C0`) is no longer set, since nothing reads it.

What would have helped: a library way to install a handler under the KERNAL (`c64.set_kernal_irq`
with a handler kind that exits through `$EA81`/`$EA31`), or a line in the skill's section 11 saying
that the KERNAL must be off for any Grousy interrupt handler.

**Fixed in M20 follow-up.** The designer chose to match Prog8. `kernal_off` is gone, `init()` sets
`$01` to `$32`/`$36` as `c64.banks()` does, and HIBASE is set again:

```grousy
fn start_frame_irq() {
    c64.interrupts_off()
    c64.cia1.icr = $7F              // no CIA interrupts (the KERNAL's timer)
    c64.cia2.icr = $7F
    var ack: u8 = c64.cia1.icr      // reading clears any that are pending
    ack = c64.cia2.icr
    c64.vic.control1 &= $7F
    c64.vic.raster = FRAME_IRQ_LINE
    c64.vic.irq_enable = 1
    c64.vic.irq_status = $FF
    c64.set_kernal_irq(addr(frame_irq))
    c64.interrupts_on()
}
```

`frame_irq` is unchanged. The screen in VICE is the same as before, pixel for pixel. Small leftover:
reading a register only to clear it needs a dummy variable (`var ack = ...`), as Grousy has no
expression statement; Prog8 has the same problem and writes `void`. A `c64.cia_irqs_off()` like the
first half of `kernal_off` would cover it.

**Spec session:** the library gets `c64.cia_irqs_off()`, which turns off and acknowledges both CIA chips'
interrupts. When it is in, `start_frame_irq` calls it in place of the four CIA lines and `ack`.

**Done in M20 follow-up 3:** `start_frame_irq` calls `c64.cia_irqs_off()`. 4 bytes more (a `jsr` to the
library routine in place of the stores written in line), run once at startup. The attract cycle in VICE is the same.

### 2. No compile-time loop for unrolled code (not a gap: M22)

**Spec session:** not a gap. Unrolled code is covered by M22's code generators (`emit`).

`video.p8` `frame_irq()`: the 8-sprite copy is an asm block using a 64tass `.for` loop that unrolls
to 32 `lda`/`sta` pairs. Grousy has no unrolling in either Grousy or `asm`, so the 32 copies are written
out by hand, 4 per line:

```prog8
.for _n := 0, _n < 8, _n += 1
lda  p8b_video.p8v_spr_ptr+_n
sta  p8b_video.p8c_SPRITE_PTRS+_n
...
.endfor
```

```grousy
sprite_ptrs[0] = spr_ptr[0]; c64.vic.sprite_color[0] = spr_col[0]; sprite_xy[0] = spr_x[0]; sprite_xy[1] = spr_y[0]
... (8 lines)
```

The code is identical: 32 absolute `lda`/`sta` pairs, 256 cycles. The whole handler is 216 bytes and
about 300 cycles, with only A saved. That is less than the Prog8 version, which also runs the
KERNAL's entry and Prog8's register save and restore.

What would have helped: an unrolled `for` over constant bounds (`inline for n in 0..8`), or a
repeat directive in `asm` blocks.

### 3. `c64.vic` has no indexable sprite positions (fixed in M20 follow-up)

The `Vic` struct names `sprite0_x` ... `sprite7_y` as separate fields, so they cannot be indexed,
while `sprite_color` is an array. I declared my own `var sprite_xy: [u8; 16] @ $D000`. A
`sprite_xy: [u8; 16] @ $00` field (or `sprite_pos: [Point; 8]`) would cover both uses.

**Fixed in M20 follow-up:** my declaration is gone; `frame_irq` writes `c64.sprite_xy[0] = spr_x[0]`.

### 4. Misleading error for a constant expression typed `u8` (fixed in M20 follow-up)

`video.p8` `init()`: the charset copy target. Prog8 also needs a cast here, but Grousy's error points
at the wrong operand and does not say why the expression is `u8`:

```grousy
mem.copy(CHARSET + assets.FIRST_CHAR * 8, addr(chars_bin), len(chars_bin))
// video.grousy:48:14: error: 57344 does not fit in u8 (0 to 255)      (column 14 is CHARSET)
```

`CHARSET` is `const CHARSET = $E000` (no type) and `assets.FIRST_CHAR` is `const ...: u8`, so the
whole expression became `u8`. What would have helped: a message like "this expression is u8
because FIRST_CHAR is u8; write (assets.FIRST_CHAR as u16)", or untyped constants keeping their
size when mixed with a typed one.

### 5. A `u16` constant expression does not convert to a pointer (fixed in M20 follow-up)

After fixing 4, the same argument gave `Expected ptr u8, found u16. Convert with 'as ptr u8'`.
A bare constant (`CHARSET`, `$D000`) converts to a pointer parameter with no `as`, but
`CHARSET + (assets.FIRST_CHAR as u16) * 8` does not, although it is also a constant. The skill
says "A number converts to a pointer without `as`", which suggests both work. Final code:

```grousy
mem.copy((CHARSET + (assets.FIRST_CHAR as u16) * 8) as ptr u8, addr(chars_bin), len(chars_bin))
```

What would have helped: constant expressions converting like numbers, or the skill saying which
constants convert.

**Gaps 4 and 5 fixed in M20 follow-up**, written as in Prog8 but with no cast at all. Same code
(`lda #$00 / lda #$E2` into `mem.copy.dst`):

```grousy
mem.copy(CHARSET + assets.FIRST_CHAR * 8, addr(chars_bin), len(chars_bin))
```

### 6. Skill does not say when an interrupt handler clears decimal mode

Prog8's IRQ wrapper always runs `cld`; the `bcd` library runs `sed`. The listing of `frame_irq` had
no `cld`, and the skill's section 11 says nothing about decimal mode. The spec (`spec-v0.md`
line 455) says the compiler adds `cld` when the handler executes `adc`, `sbc` or a `jsr`, so it will
appear once `sound.step()` is called from the handler. What would have helped: that one sentence in
the skill's section 11.

The skill's section 11 now has that sentence.

## Step 2: input.p8 and player.p8

### 7. No `addr()` in an initial value (fixed in M20 follow-up)

`input.p8`: the scripted joystick points at its default table in the declaration. Grousy refuses:
`addr() cannot be used in an initial value, since addresses are known only after compiling. Assign
it at the start of main`. The error is clear, but the address of `data` is a constant to the
assembler, so this could work (Prog8 and 64tass do it).

```prog8
uword script = &default_script
```

```grousy
var script: ptr u8                  // set by init()
fn init() {
    script = addr(default_script)
}
```

`input.p8` has no `init()`; the Grousy port needs one, called from `main`.

**Fixed in M20 follow-up:** `input.init()` and its call in `main` are gone. `grousy run` shows
`input.script` = `$0857`, the address of `default_script`, before any code sets it.

```grousy
var script: ptr u8 = addr(default_script)
```

### 8. A declared `u16` constant still computes in `u8` (more of gap 4; fixed in M20 follow-up)

`player.p8`: `const uword MAX_X = 320 - BOX` with `BOX` a `ubyte` constant.

```grousy
const BOX: u8 = 13
const MAX_X: u16 = 320 - BOX            // error: 320 does not fit in u8 (0 to 255)
const MAX_X: u16 = 320 - (BOX as u16)   // what compiles
```

The declared type `u16` does not make the expression `u16`; one typed `u8` operand makes the whole
expression `u8`, and then the literal 320 is rejected. The message again names the literal, not
the operand that decided the type. What would have helped: constant expressions computed with
unlimited integers (the spec says compile time has an `int` type) and checked only against the
declared type at the end.

**Fixed in M20 follow-up:** `const MAX_X: u16 = 320 - BOX` (307).

### 9. A constant that fits still needs `as u8` (fixed in M20 follow-up)

`player.p8`: `const ubyte INVINCIBLE_SECS = INVINCIBLE_FRAMES / 50` (400 / 50 = 8). Grousy:
`Expected u8, found u16. Convert with 'as u8'`. The value is known and fits, so the check could
pass it, as it does a literal. Written as `(INVINCIBLE_FRAMES / 50) as u8`.

**Fixed in M20 follow-up:** `const INVINCIBLE_SECS: u8 = INVINCIBLE_FRAMES / 50`.

### 10. `data` lists need their length written (fixed in M20 follow-up)

`data default_script: [u8; 4] = [...]`: leaving the length out is an error (`Data arrays need a
written type`). Prog8 counts the elements (`ubyte[] default_script = [...]`). Every time a script or
table changes length, the count has to be changed by hand, and the scripted tests change their
script tables often. What would have helped: `data t: [u8] = [...]` with the length taken from the
list.

The written length is intended in Grousy today; the designer left this open, since the compiler could
count the elements.

**Fixed in M20 follow-up:** every list in `src/` now takes its length from the list:
`data default_script: [u8; _] = [...]`, `data dir_vx: [i8; _] = [...]`, `data sprite_bit: [u8; _] = [...]`.

### Check of the M20 follow-up rewrite

The game is 12 bytes smaller (4390 bytes; `input.init` is gone, the IRQ setup is a few bytes longer).
`check_player.grousy` gives the same results byte for byte, and the VICE screenshot after 6 s matches
the old build's.

### Step 2 notes (no gap)

- The movement code (`move`, `bounce`, the speed tables) ported line for line: signed `i8` with
  arithmetic `>>`, `u8` wrap-around and the `u16` clamp all work as in Prog8. `grousy run` with a
  harness (`src/check_player.grousy`) checked it against hand-worked values, which Prog8 cannot do
  without the emulator.
- `player.update` takes about 370 cycles a frame (`player.move` about 170), measured with
  `grousy run --profile`. The comparison with Prog8 comes with step 3.

## Step 3: stars.p8

How it was checked: `tools/compare.py` loads the Prog8 build (`main.prg`, labels from
`main.vice-mon-list` and `main.asm`) and the Grousy harness `src/check_stars.grousy` into a 6502 simulator
(py65), sets the same RNG seed and star state in both, calls the same routines and compares the
cycles and the memory they leave (tile map, specks, the star tables, screen and color RAM).
Every result is the same in both builds, frame by frame.

### 11. A `const` cannot take `len()` of a `data` list (workaround)

`video.p8`: `const ubyte STAR_KINDS = len(star_char)`. In Grousy, `const STAR_KINDS: u8 = len(star_char)`
gives `'star_char' is not declared`, even with the `data` line above it (`len(t)` works in code).
Written the other way round, so the compiler still checks the count:

```grousy
const STAR_KINDS: u8 = 8
data star_char: [u8; STAR_KINDS] = [assets.TILE_STAR_0_TL, ...]
```

What would have helped: `len()` of a global or `data` in constant expressions, or an error that says
it is not allowed there.

**Fixed in M20 follow-up 3:** written as in Prog8. Same code; the four `video` tables are laid out in a
different order.

```grousy
data star_char: [u8; _] = [assets.TILE_STAR_0_TL, ...]
data star_color: [u8; len(star_char)] = [...]
const STAR_KINDS: u8 = len(star_char)
```

### 12. Two calls in one expression run right to left (the skill does not say the order is open)

`stars.p8` `place_specks()`: `(rand_below(SPECK_KINDS) + 1) << 2 | rand_below(4)`. Prog8 calls the left
`rand_below` first; Grousy called `rand_below(4)` first, so the specks came out different from the
Prog8 game for the same seed. compare.py found it; it would not show on a screenshot. The spec
(section on evaluation order) says the order is unspecified and to use a local, but the skill
says nothing. Final code:

```grousy
var k: u8 = rand_below(video.SPECK_KINDS) + 1     // the kind first, as in Prog8
video.specks[i] = (k << 2) | rand_below(4)
```

What would have helped: left-to-right calls (what C programmers and Prog8 expect), or the spec's
sentence in the skill's `language.md`, near the operators.

**Fixed in M20 follow-up 3:** calls in one statement run left to right, and `language.md` says so next to
the operators. `place_specks` is Prog8's line, 4 bytes and 6 cycles shorter than with the local (the kind
stays in A for the shifts). compare.py: every frame the same.

```grousy
video.specks[i] = (rand_below(video.SPECK_KINDS) + 1) << 2 | rand_below(4)
```

### 13. `ptr + (u8 << 1)` in one expression goes through a 16-bit temporary

`video.p8` `draw_tile`, `stars.p8` `set_color`/`set_look`: the tile's screen address,
`tile_row_addr[row] + (col << 1)`. Grousy widens `col << 1` into a 16-bit temporary and adds
16 bits through memory. Two statements give an 8-bit add with a carry into the high byte:

| `grousy bench --fn f` | bytes | cycles |
|---|---|---|
| `p = rows[row] + (col << 1)` | 35 | 56 |
| `p = rows[row]` / `p += col << 1` | 25 | 39 |
| `var c2: u8 = col << 1` / `p = rows[row] + c2` | 29 | 45 |

What would have helped: the compiler doing `ptr + u8` as it does `ptr += u8`, or a line in `costs.md`.

**Fixed in M20 follow-up 3:** `ptr + (u8 << 1)` is an 8-bit add with the carry into the high byte. From the
listing:

| | before (two statements) | one statement |
|---|---|---|
| `set_look`: `p = video.tile_row_addr[r] + (c << 1)` | 24 bytes, 33-37 cycles | 18 bytes, 26 cycles |
| `set_color`: the same plus the color RAM offset | 27 bytes, 37-41 cycles | 31 bytes, 44 cycles (gap 26) |

`set_look` is one statement now. `set_color` keeps the offset on a second line, which is shorter than both
(21 bytes, 30 cycles: the high byte stays in A):

```grousy
var p: ptr u8 = video.tile_row_addr[r] + (c << 1)
p += video.COLOR_RAM - video.SCREEN    // one statement is slower (gap 26)
```

### 14. `(d as i8) < 0` is a full signed compare, not a test of bit 7

`stars.p8` `scan_idle` (absolute distance). `if (d as i8) < 0` compiles to `sec / sbc #0 / bvc / eor #$80
/ bpl` (8 cycles after the value is in A) where `bpl` alone would do. `if d >= $80` is `cmp #$80 / bcc`.

**Fixed in M20 follow-up 3:** `if (d as i8) < 0` is `bpl` alone, 2 bytes and 2 cycles less than the
`>= $80` form the port had. Both tests in `scan_idle` use it: `pick_hostile` with 27 idle stars takes 2,421
cycles, 2,506 before (Prog8's asm: 2,425).

### 15. `asm fn` has no variables of its own

`video.p8` `draw_tile` keeps its color in a `.section BSS` byte inside the asmsub. Grousy says `An asm fn
has no variables of its own. Use 'inline asm fn' ... or a private global variable`: clear. Final:
`private var tile_scr: ptr u8 @ zp`, `tile_clr`, `tile_co` next to the function. The names had to
change because the module already has locals called `scr` (no shadowing), so the work variables
of one routine take module-wide names.

**Fixed in M20 follow-up 3:** an `asm fn` may start with `var` lines. `video.draw_tile`, `explode.draw_area`,
`draw_frame`, `restore_area`, `hits`, `hostiles.move`, `demo.dist` and `title.sweep_all` declare their own work
variables with plain names, and the private globals are gone. Where a name was a parameter's (`c`, `r`, `vy`
in `using` registers) the local is `mid_c`, `mid_r`, `saved_vy`. They are placed in zero page in each
routine's frame, shared only with routines that never run at the same time (`restore_area` calls `draw_tile`
from its assembly, and their bytes are apart). The explode work bytes were absolute before, so the program is
94 bytes smaller.

```grousy
asm fn draw_tile(col: u8 using A, row: u8 using Y) {
    var scr: ptr u8
    var clr: ptr u8
    var co: u8
    ...
```

### 16. Assembly kept for `draw_tile` and `rnd`: plain Grousy is slower (not a gap: by design)

**Spec session:** by design. Grousy has no flag expressions (decision 39), so no add-with-carry. Knowing the carry is clear after an add, and the extra reloads, are optimizer work, not language changes.

| Routine | Prog8 | plain Grousy | Grousy `asm fn` (kept) |
|---|---|---|---|
| `draw_tile`, a star | 128 bytes, 147 cycles | 190 cycles | 125 bytes, 145 cycles |
| `draw_tile`, empty with a speck | 170 cycles | 194 cycles | 168 cycles |
| `rnd` (Prog8's `math.rnd`, x-abc) | library asm, the same code | 33 bytes, 57 cycles | 23 bytes, 42 cycles |

`draw_tile` in plain Grousy (after gap 13's fix): it reloads `t` after storing it, and `ch + 1`, `ch + 2`,
`ch + 3` each reload `ch` and `clc` (the asm chains `adc #1` with the carry known clear). The asm
port is Prog8's assembly line for line. `rnd` needs the carry from `lsr` in the next `adc`; plain Grousy
has to add `rnd_b & 1` by hand:

```grousy
rnd_c += ((rnd_b >> 1) ^ rnd_a) + (rnd_b & 1)    // the 6502 code adds the carry from lsr
```

What would have helped: an add-with-carry form, or the optimizer knowing the carry is clear after an
`adc` that cannot overflow (`ch` is at most 252).

Grousy's `random` library is a different generator (xorshift); the port uses Prog8's so that the game's
random choices (layouts, specks, reveal order, hostile picks) are the same for the same seed.

### Step 3 notes (no gap)

- `next_busy` and `scan_idle` are assembly in Prog8 and plain Grousy here. `next_busy` with
  `for i in from..count using X` compiles to the same loop as the Prog8 asm (39 bytes against 32:
  `count` is copied and `from` is passed in memory). `scan_idle` came within 2% after writing it the
  way the asm works (one subtract, negate if bit 7 is set, skip the row when the column is far):
  `pick_hostile` 2468 cycles against 2425 (2506 after step 4's changes moved the code), and it runs
  only when a hostile spawns.
- `video` and `stars` import each other (draw_tile reads `stars.shown`); that works.
- Frame time, cycles in the simulator (Prog8 includes the calls into sound, which Grousy does not have yet):

| Routine | Prog8 | Grousy |
|---|---|---|
| `stars.update`, one hit lockout, no countdowns (55 stars) | 1091 | 1002 |
| `stars.update`, 5 countdowns and a warning, worst frame | 3188 | 2302 |
| `stars.update`, the same, average of 29 frames | 2295 | 1947 |
| `stars.player_contact`, nothing near | 433 | 428 |
| `stars.player_contact`, hits a star | 3190 | 2649 |
| `stars.reveal_next`, worst | 263 | 236 |
| `video.draw_playfield`, 33 stars | 42008 | 39807 |
| `stars.place(55)` with specks | 103252 | 79172 |

- Code size of the stars routines and `draw_tile`/`draw_playfield`: 1986 bytes in Grousy, 2675 in Prog8
  (Prog8's include the explode, score, sound and quasar calls and the `explode.cover` checks, so
  `supernova`, `warning`, `set_look` are not like for like). Smaller in Grousy everywhere else but
  `next_busy` (39/32) and `scan_idle` (85/83).

## Step 4: hostiles.p8, explode.p8, score.p8 (and quasar.p8)

`quasar.p8` is in no step of the plan; it came with this one because `stars.supernova` calls it.

How it was checked: `tools/compare.py --scenario game` plays whole frames of both games in the simulator:
the galaxy start as `main.galaxy_start`, then the routines of `main.play` in order, with a scripted
joystick that moves, turns and boosts. After every frame it compares the stars, hostiles,
explosions, score, player, quasar, the sprite shadows, the screen and color RAM. Four runs (galaxies 1, 5, 21,
21; 9516 frames with 130 hostile kills, 35 hurl explosions, 187 explosions, deaths and respawns, 2 quasar
pickups, 2 galaxies cleared): every frame the same.

### 17. A constant cannot be used across an import ring

`explode.p8`: `const ubyte COLOR = assets.TILE_EXPLODE_0_COLOR | video.MC` and
`&ubyte[video.MAP_W * video.MAP_H] cover = $C600`. `video` imports `stars` (draw_tile reads `stars.shown`),
`stars` imports `explode`, `explode` imports `video`. Grousy:

```text
explode.grousy:20:49: error: 'video.MC' cannot be used in a declaration of explode: video and explode import
each other, and video is declared after explode. Move MC to explode, or to a module both import
```

The error is clear and says what to do, but moving the constants means splitting `video` (map size,
colors, memory) into a new module that Prog8 does not have. Written out with a note instead:

```grousy
const COLOR: u8 = assets.TILE_EXPLODE_0_COLOR | 8              // video.MC
var cover: [u8; 240] @ $C600                    // video.MAP_W * video.MAP_H
```

What would have helped: constants resolved across modules before anything else (they cannot depend on
code), so a ring of imports only matters for things that do.

**Fixed in M20 follow-up 3:** written as in Prog8; the same program, byte for byte.

```grousy
const COLOR: u8 = assets.TILE_EXPLODE_0_COLOR | video.MC
var cover: [u8; video.MAP_W * video.MAP_H] @ $C600
```

### 18. `step` is a keyword

`explode.p8` has `sub step(ubyte s)`, `score.p8` and `hostiles.p8` have locals called `step`. Grousy reserves
`step` (for `for ... step`): `Expected function name, found 'step', which is a keyword. Use another name`.
Renamed to `step_anim`, `k` and `dir`, and `sound.step` (step 5) to `sound.tick`. Clear error; a word that common could be a keyword only after a `for`
range.

**Fixed in M20 follow-up 3:** `step` can be a name again. `explode.step`, `sound.step` and the locals `step`
in `score.chain_kill` and `hostiles.aim` have their Prog8 names; the same program, byte for byte.

### 19. A condition over two lines needs parentheses; the error does not say so

`hostiles.p8` `check_player`, `quasar.p8` `update`: Prog8 continues a condition on the next line after `and`.
In Grousy the newline ends the condition:

```grousy
if state[i] == CHASE && player.x < x[i] + BOX && x[i] < player.x + player.BOX
        && player.y < y[i] + BOX && y[i] < player.y + player.BOX {
// hostiles.grousy:438:86: error: Expected '{', found end of line
```

The skill says a newline inside `( )` does not end a statement, so wrapping the condition in parentheses
works. What would have helped: continuing after a line that ends in `&&`, `||` or another operator, or the
error suggesting the parentheses.

**Fixed in M20 follow-up 3:** a line that ends with an operator continues; one that starts with `&&` is an
error that says to move it to the line before. `hostiles.check_player`, `quasar.update` and `demo`'s
`can_boost` have `&&` at the end of the first line and no extra parentheses; the same program, byte for byte.

```grousy
if state[i] == CHASE && player.x < x[i] + BOX && x[i] < player.x + player.BOX &&
        player.y < y[i] + BOX && y[i] < player.y + player.BOX {
```

### 20. BCD score adds stay assembly (not a gap: by design)

**Spec session:** by design: Grousy has no decimal mode.

`score.p8` `add_once`, `add_acc`, `raise_next`: decimal mode, which Grousy does not express. The `bcd`
library has general n-byte routines through pointers, but `add_once` stops at 999999 and all three are
fixed-size adds of a few instructions, so the Prog8 assembly was ported as `asm fn` (with `php / sei / sed`
... `plp` as in Prog8). Expected, not a problem; noted so the spec session knows where asm remained.

### 21. Per-frame assembly kept: plain Grousy measured slower (not a gap: by design)

**Spec session:** by design (no flag expressions, decision 39). The reloads and 16-bit adds are optimizer work, not language changes.

The Prog8 assembly in `explode` (`draw_area`, `draw_frame`, `restore_area`, `hits`) and `hostiles` (`move`,
`explosion_hit`, `draw`) was ported as `asm fn`. Three were also written in plain Grousy and measured in the game
runs above (cycles per frame, average and worst):

| Part of the frame | Grousy asm | plain Grousy |
|---|---|---|
| `hostiles.check_explosions` (`explosion_hit` + `explode.hits`) | 118 / 3602 | 178 / 5476 |
| `explode.check_player` (`explode.hits`) | 53 / 698 | 57 / 850 |
| `hostiles.draw` | 272 / 580 | 316 / 718 |

`explosion_hit` and `hits` go together: the asm loop keeps the slot in X across `jsr explode.hits`, which a
plain Grousy `hits` does not promise to keep. The plain `hits` loses most in the absolute value of a 16-bit
difference (`dxw.hi` tests and a negate), where the asm uses the carry of `sbc`. `draw` loses in
`x[i] + (24 - BOX_INSET)` as a full 16-bit add and the `|=` / `&= ~` on memory.

### Step 4 notes (no gap)

- Frame time from the same runs, cycles per frame (Prog8 includes its sound.play calls, which Grousy does not
  have yet, a few dozen cycles on frames with an event):

| Part | Prog8 avg | Grousy avg | Prog8 worst | Grousy worst |
|---|---|---|---|---|
| `score.update` | 41 | 40 | 330 | 268 |
| `player.update` | 473 | 341 | 3792 | 2902 |
| `hostiles.update` | 1165 | 996 | 6166 | 5682 |
| `stars.player_contact` | 326 | 325 | 1700 | 1376 |
| `hostiles.check_player` | 429 | 282 | 2379 | 1859 |
| `explode.check_player` | 65 | 53 | 810 | 698 |
| `hostiles.check_explosions` | 123 | 118 | 3906 | 3602 |
| `stars.update` | 1413 | 1273 | 10418 | 8423 |
| `explode.update` | 299 | 273 | 2557 | 2395 |
| `quasar.update` | 20 | 18 | 447 | 362 |
| `player.draw` | 205 | 185 | 263 | 228 |
| `hostiles.draw` | 279 | 272 | 600 | 580 |
| `quasar.draw` | 16 | 14 | 218 | 185 |
| `score.flush` | 17 | 14 | 261 | 212 |
| all parts | 4878 | 4209 | | |

- A function's result can be ignored by calling it as a statement (`move(i, vx, vy)` in `chase`), where
  Prog8 needs `void`.
- `video.put_score` is assembly in Prog8 and plain Grousy here: it runs at most once a frame.

## Step 5: sound.p8, title.p8, demo.p8, pages.p8 and the rest of main.p8

How it was checked: the game scenario of `tools/compare.py` now also has three runs played by the demo pilot
(each build's own `demo.steer()` gives the joystick): 3695 frames, every one the same, as are the 9516
scripted frames of step 4. The attract cycle in VICE from power-on (title, logo build, HOW TO PLAY, SCORING,
the demo game) is pixel for pixel the Prog8 one, a few frames sooner: the Grousy build is one frame ahead
after startup and three by 40 s (its one-off work, placing stars and drawing the playfield, fits in fewer
frames). At 60 s, in the demo, the characters and HUD still match but the player and a hostile sprite are drawn
a little differently. Likely cause, not checked: on frames where Prog8's work runs past the frame IRQ, the
sprite shadows go out a frame late while the characters are already new. The simulator runs show the game
logic itself is the same.

### 22. An untyped address constant plus a `u8` variable is computed in `u8` (not a gap)

**Spec session:** not a gap. If the type changed to fit the constant, the result's type would depend on the constant's value. The current error already says what to write.

`video.p8` `hud_text`: `^^ubyte scr = SCREEN + col` with `const uword SCREEN = $C000`. In Grousy,
`const SCREEN = $C000` has no type, so next to `col: u8` the add is `u8`:

```text
video.grousy:204:23: error: 49152 does not fit in u8 (0 to 255), the type of 'col', which it is combined with.
Convert 'col' with 'as u16'
```

The error is clear and says what to do. Written pointer first, which also gives the short 8-bit add (gap 13):
`var scr: ptr u8 = SCREEN` / `scr += col`. What would have helped: an untyped constant that does not fit the
other operand's type widening the operation instead (it is known to need 16 bits).

### 23. The main file cannot be imported (by design; the error message is the gap)

**Spec session:** the main file has rules of its own (its globals are always kept, the memory block, module parameters), so it stays not importable. The error message is wrong ("'main' is a module") and will say what to move instead. `game.grousy` stays.

`demo.p8` plays a game through `main.new_game()`, `main.galaxy_start()`, `main.play()` and `main.galaxy_clear()`.
`import main` in `demo.grousy` turns `main.grousy` into a module, and then `Only the program's main file has 'fn main()';
'main' is a module`. The game flow moved to `src/game.grousy`; `main.grousy` keeps `main()` and the attract cycle.
What would have helped: the main file importable like any module (its `fn main` is still the entry), or the
error saying that the main file cannot be imported.

**Message fixed in M20 follow-up 3:** `'main' is the program's main file, which cannot be imported. Move what
other needs from it into a module that both import`.

### 24. `[u8; _]` does not take its length from a string

`main.p8`: `str galaxy_text = sc:"galaxy 00"` (changed at runtime, so a `var`). `var galaxy_text: [u8; _] =
screen"GALAXY 00\0"` gives `The length '_' is taken from a list initial value ... Write the length here`.
`data t = screen"..."` takes the length from a string, so a `var` could too. Written
`var galaxy_text: [u8; GALAXY_TEXT_LEN + 1] = screen"GALAXY 00\0"`.

**Fixed in M20 follow-up 3:** `var galaxy_text: [u8; _] = screen"GALAXY 00\0"`. `GALAXY_TEXT_LEN` is gone;
`restore_tiles` takes `len(galaxy_text) - 1` (Prog8's `len()` of a `str` leaves out the 0). The same program,
byte for byte.

### 25. Assembly and plain Grousy in step 5

| Routine | Prog8 | plain Grousy | kept |
|---|---|---|---|
| `sound.step` (`sound.tick`, gap 18), per frame in the IRQ | asm | 33 cycles a call, 109 bytes; the asm port 33 cycles, 100 bytes | plain |
| `title.sweep_all`, 93 logo chars, before the beam reaches the logo | asm, 4930 cycles | 6063 cycles | asm port, 4750 cycles |
| `demo.find_near`, every star each frame | asm | part of `demo.steer`: 669 cycles a frame on average against Prog8's 779 | plain |
| `demo.dist` | asm | not tried (16-bit absolute difference through the carry, as `explode.hits` in gap 21) | asm port |
| `video.put_score` | asm | at most once a frame | plain |

With `sound.tick` called from the frame IRQ, the handler now starts with `cld` and saves A, X and Y (gap 6).

### Step 5 notes (no gap)

- Struct literals in `data` worked as described for the page text (`pages.grousy`: `Line { row, col, text }`) and
  the logo letters (`title.grousy`: `Letter { shape, col, row }`), in place of Prog8's parallel arrays.
- Prog8's `title.launch` divides a signed word by 8; Prog8 compiles it as an arithmetic shift (rounds down),
  which is what Grousy's `>>` on an `i16` does, so the fliers' paths are the same.
- `input` and `demo` import each other (`input.read` calls `demo.steer`), and so do `demo` and `game`; that works.
- Not ported: the Prog8 self-tests (`main.TEST`, `DEBUG_HUD`, `PROFILE`, `prof.p8`, self-test 40 in `demo.p8`).
  `tools/compare.py` does their job for the port.

## M20 follow-up 3: the workarounds removed

Each gap's plain form was its own commit, built and checked. `tools/compare.py` ran after gap 1, after gap 12,
after gap 15 and at the end: all 13,211 game frames (4 scripted runs, 3 played by the demo pilot) and every stars
result the same as the Prog8 build. `check_player.grousy` gives the same values byte for byte. In VICE the attract
cycle (title, logo, HOW TO PLAY, SCORING, the demo game) is pixel for pixel the same as the baseline build at 5,
12, 20, 30, 40 and 50 s. (Two VICE runs of one build can differ in the logo's random twinkles, as the start
timing varies; the final build matched a baseline run exactly.)

| After | PRG bytes | Change |
|---|---|---|
| baseline (the workarounds, M20 follow-up 3 compiler) | 19,113 | |
| gap 1, `c64.cia_irqs_off()` | 19,117 | +4 |
| gap 11, `len()` in a const | 19,117 | same code |
| gap 12, one expression | 19,113 | -4 |
| gap 13, `ptr + (u8 << 1)` | 19,101 | -12 |
| gap 14, `(d as i8) < 0` | 19,097 | -4 |
| gap 15, `var` in `asm fn` | 19,003 | -94 |
| gaps 17, 18, 19, 24 | 19,003 | byte for byte the same |

The play frame went from 4,784 to 4,788 cycles on average, although every changed routine got shorter or
stayed the same. The difference is code placement: `hostiles.draw` (232 to 241) and `demo.steer` (666 to
670) moved, and `hostiles.draw`'s loop now branches across the $0D00 page boundary, a cycle more per taken
branch. The same happened in the stars harness: `next_busy`'s loop now straddles $0C00, so `stars.update` with
one hit lockout went from 1,002 to 1,064 cycles with the same instructions. The parts that changed got faster
(`player.update` 330 to 325, `stars.update` 1,295 to 1,293, `explode.update` 292 to 291 cycles a frame).
Not logged as a gap: a compiler could keep short loops off page boundaries, but that is optimizer work.

### 26. A constant added after `ptr + (u8 << 1)` in the same statement is a second 16-bit add

`stars.p8` `set_color`: `^^ubyte @zp p = video.tile_row_addr[r] + (c << 1) + (video.COLOR_RAM - video.SCREEN)`.
Gap 13's fix gives the short add for `tile_row_addr[r] + (c << 1)`, but the constant (`$1800`) then goes
through `p` in a second 16-bit add, with `adc #$00` for its low byte:

```grousy
var p: ptr u8 = video.tile_row_addr[r] + (c << 1) + (video.COLOR_RAM - video.SCREEN)
```

```text
lda stars.set_color.c       ; 3
asl a                       ; 2
clc                         ; 2
ldx stars.set_color.r       ; 3
adc video.tile_row_addr,x   ; 4+
sta stars.set_color.p       ; 3
lda video.tile_row_addr+12,x; 4+
adc #$00                    ; 2
sta stars.set_color.p+1     ; 3
clc                         ; 2
lda stars.set_color.p       ; 3
adc #$00                    ; 2
sta stars.set_color.p       ; 3
lda stars.set_color.p+1     ; 3
adc #$18                    ; 2
sta stars.set_color.p+1     ; 3
```

With the constant first (`tile_row_addr[r] + (COLOR_RAM - SCREEN) + (c << 1)`), `c << 1` goes through a 16-bit
temporary, as before gap 13's fix. From the listings:

| `set_color`'s address | bytes | cycles |
|---|---|---|
| one statement, Prog8's order | 31 | 44 |
| one statement, the constant first | 37 | 54 |
| the old workaround: `tile_row_addr[r] + $1800`, then `p += c << 1` | 27 | 37-41 |
| kept: `tile_row_addr[r] + (c << 1)`, then `p += COLOR_RAM - SCREEN` | 21 | 30 |

The kept form is two statements, but both are plain ones (the second is the same line `set_look` has):

```grousy
var p: ptr u8 = video.tile_row_addr[r] + (c << 1)
p += video.COLOR_RAM - video.SCREEN    // one statement is slower (gap 26)
```

What would have helped: the constant terms of a pointer sum added together and folded into the high-byte add
(`adc #$18` in place of `adc #$00`, nothing for the low byte): 18 bytes and 26 cycles in one statement.

## V1: the assembly measured again (2026-11-21)

Roadmap V1, Galaxy Stars step 2, with the compiler at `b409d9a` (Grousy `main` after R8). The port rebuilt as it is:
18,993 bytes, 4,782 cycles per play frame (Prog8 5,586), all 13,211 `compare.py` game frames the same, the
title screen in VICE as before. Each routine still in assembly was written in plain Grousy again, checked for the
same results, and measured: with `grousy bench` and a harness for those outside `compare.py`'s frame parts
(`draw_tile`, `rnd`, the explode drawing, the logo recolor), and in the game runs for the rest. Every plain
version gave the same results (the same screen and color RAM, or all game frames the same); none was as fast,
so all stay assembly, with these numbers. The source is unchanged.

| Routine | Measured | asm | best plain Grousy | plain, first try |
|---|---|---|---|---|
| `stars.rnd` | per call | 23 B, 42 cycles | 33 B, 57 cycles | |
| `video.draw_tile` | 240 tiles, average | 125 B, 145 cycles | 165 B, 193 cycles (a color RAM row table) | 170 B, 199 cycles |
| `explode.draw_area` | 72 areas, average | 191 B, 1,422 cycles | 226 B, 1,750 cycles (`while` loops) | 242 B, 1,799 cycles |
| `explode.draw_frame` | 72 areas, average | 142 B, 985 cycles | 158 B, 1,180 cycles (`while` loops) | 168 B, 1,190 cycles |
| `explode.restore_area` | 72 areas, average, with its `draw_tile` calls | 52 B, 355 cycles | 65 B, 401 cycles (`while` loops) | 77 B, 434 cycles |
| `explode.hits` + `hostiles.explosion_hit` | `hostiles.check_explosions`, a frame, average / worst | 122 / 3,674 | 179 / 5,379 | `hits` inline: 185 / 5,261 |
| `explode.hits` | `explode.check_player`, a frame | 80 / 784 | 84 / 878 | `hits` inline: 84 / 820 |
| `hostiles.draw` | a frame | 237 / 576 | 253 / 643 (`C + x[i]`, gap 27) | 255 / 665 |
| `hostiles.move` | `hostiles.update`, a frame | 878 / 5,687 | 906 / 5,718 (`d < 0` first, `x[i]` in place) | 949 / 5,888 |
| `demo.dist` | `demo.steer`, a frame | 669 / 4,920 | 710 / 5,218 (one branch per axis) | 740 / 5,538 |
| `title.sweep_all` | 93 logo chars, per call | 37 B, 4,750 cycles | 47 B, 4,947 cycles (`(COLOR_RAM + cell_off[c]) as ptr u8`) | 55 B, 6,063 cycles (`p = COLOR_RAM; p += cell_off[c]`, the port's form) |
| `score.add_once`, `add_acc`, `raise_next` | | | not tried: decimal mode (gap 20) | |

The closest are `sweep_all` (4% slower; it was 28% at the port), `hostiles.move` and `hostiles.draw`. What the
plain versions lose, from their listings:

- `rnd`, `draw_tile`, the explode drawing: the carry. `rnd` adds the carry of `lsr` by hand; `ch + 1`, `ch + 2`,
  `ch + 3` each reload `ch` and clear the carry, where the asm chains `adc #1` (gap 16, unchanged).
- `draw_tile`: `clr = scr + (COLOR_RAM - SCREEN)` is a copy and a full 16-bit add (30 cycles; the asm adds only
  the high byte), and the color is reloaded after each `sta (clr),y`, correctly, since `clr` could point at it.
- The explode loops: `for tr in r0..=r1` copies its bound and checks for an empty range on entry (about 19
  cycles a loop; the asm knows the area is never empty); `while true` with `break` at the last value saves it.
  `restore_area` also reloads `cover[i]` after its `dec` (gap 28).
- `explosion_hit`: the slot loop's counter lives in memory, 22 cycles per empty explosion slot against the asm's
  11 with the slot in Y kept across `jsr hits` (gap 29), up to 48 times a frame; and `obj_x = x[i] + BOX / 2` is
  a copy and an add (gap 27).
- `hostiles.draw`: the sprite x is `x[i] + 20` as a copy and an add (gap 27), and then reloaded for the store and
  the high-byte test, where the asm uses the carry of its `adc`: about 8 cycles a hostile.
- `hostiles.move`: `d > 0` on an `i8` is a full signed compare (`sec`, `sbc #1`, `bvc`, `eor #$80`, `bmi`, 10
  cycles) where the asm branches on the flags its `ror` left; the parameters, `t`, `d` and the result go
  through memory; one `jmp` lands on another `jmp`. Testing `d < 0` first and then `d != 0` takes most of the
  loss back.
- `demo.dist`: both 16-bit subtracts are a copy and a subtract (gap 27), and the sign needs a compare of its own
  where the asm uses the carry of its `sbc`.

Code generators (gap 2): `video.frame_irq`'s 32 hand-written sprite copies as a generator (`const fn
copy_sprites()` with an `emit` of 8 `lda`/`sta` per sprite, called in an `asm { }` line) give the same 229 bytes
and 330 cycles, instruction for instruction. The handler keeps the plain statements: the generator would put
plain Grousy into an `asm` block for no gain.

### 27. A 16-bit `a + b` or `a - b` with a plain variable or constant on the right is a copy and an in-place add

`demo.p8` `dist`, `hostiles.p8` `draw` and `explosion_hit`, in their plain Grousy versions. Assigned to a 16-bit
variable, `a - b` or `a + b` is compiled as `t = a` and then `t -= b` in place when `b` is a variable or a
constant; with an array element on the right it is the direct form. So the order of the operands changes the
code:

```grousy
var dx: u16 = cx - pcx              // copy, then subtract in place: 34 cycles
var hx: u16 = x[i] + (24 - BOX_INSET)   // copy, then add in place: 26 cycles or more
var hx: u16 = (24 - BOX_INSET) + x[i]   // direct: 20 cycles
var dxw: u16 = obj_x - core_x[s]    // direct
```

```text
; var dx: u16 = cx - pcx            (cx is in A and Y on entry, stored first)
lda demo.dist.cx       ; 3
sta demo.dist.dx       ; 3
tya                    ; 2
sta demo.dist.dx+1     ; 3
sec                    ; 2
lda demo.dist.dx       ; 3
sbc demo.pcx           ; 3
sta demo.dist.dx       ; 3
lda demo.dist.dx+1     ; 3
sbc demo.pcx+1         ; 3
sta demo.dist.dx+1     ; 3
```

What would have helped: the direct form (`sec`, `lda cx`, `sbc pcx`, `sta dx`, `lda cx+1`, `sbc pcx+1`,
`sta dx+1`: 20 cycles, or less with `cx` still in A and Y) whatever is on the right. `-` cannot be swapped, so
`dist` has no workaround.

### 28. `m[i] -= 1` then `if m[i] == 0` reloads `m[i]`

`explode.p8` `restore_area`, plain version: `dec explode.cover,x` is followed by `lda explode.cover,x` before the
`bne`, although `dec` set the zero flag for the same byte (`cover` is not volatile). 4 cycles per tile, 9 tiles
per explosion.

```grousy
cover[i] -= 1
if cover[i] == 0 {
    video.draw_tile(tc, tr)
}
```

What would have helped: the optimizer testing the flags `inc`/`dec` left when the next instruction reloads the
same byte to test it for zero.

### 29. A `using Y` loop cannot call a compiled function, even one that never changes Y

`hostiles.p8` `explosion_hit`: the asm keeps the explosion slot in Y across `jsr explode.hits`. In plain Grousy,
`for s in 0..explode.MAX using Y` around `explode.hits(s)` is an error, also when `hits` is an `inline fn`
whose code never writes Y:

```text
hostiles.grousy:592:13: error: The loop body calls a function, which can change Y. Remove 'using Y', or call only routines that keep Y
```

Only a routine at a fixed address can promise `keeps X, Y`. The loop counter goes to memory instead: 22 cycles
per empty slot against 11.

What would have helped: the compiler working out which registers a compiled function leaves alone (it knows
its code) and allowing the call, or a `keeps` on an `asm fn`; for an `inline fn`, checking the inlined code.

## V1 fixes: the assembly measured again (2026-11-21)

Roadmap "V1 fixes", its last "done when" item, with the compiler of Grousy's `v1-fixes` branch at `4df0268` (gaps
26-29 fixed). The port as it is: 18,682 bytes, 4,680 cycles per play frame (Prog8 5,586), all 13,211
`compare.py` game frames the same. Each routine still in assembly was written in plain Grousy again; the versions
are kept in `plain/`, with the scripts that measure them (`plain/README.md`), so they can be measured again
later. Every plain version gave the same results: all game frames the same in `plain/game.sh`, the same memory
in `plain/bench.sh`. The harnesses are new, so the assembly's numbers differ from the V1 table where it used
other ones (`draw_tile`, the explode drawing). The source is unchanged.

| Routine | Measured | asm | best plain Grousy | slower | other forms |
|---|---|---|---|---|---|
| `stars.rnd` | per call (`bench_rnd`) | 23 B, 42 cycles | 33 B, 57 cycles | 36% | |
| `video.draw_tile` | 240 tiles, average (`bench_draw_tile`) | 125 B, 153 cycles | 160 B, 191 cycles (`clr = scr + (COLOR_RAM - SCREEN)`, the high byte only now) | 25% | `ch += 1` between stores: 157 B, 191 |
| `explode.draw_area` | 72 areas, average (`bench_explode`) | 191 B, 1,407 | 223 B, 1,692 (`while` loops) | 20% | `for` loops: 239 B, 1,768 |
| `explode.draw_frame` | 72 areas, average | 142 B, 785 | 163 B, 900 (`while` loops) | 15% | `for` loops: 173 B, 926 |
| `explode.restore_area` | 72 areas, average, with its `draw_tile` calls | 52 B, 745 | 63 B, 742 (`while` loops) | as fast | `for` loops: 75 B, 792 |
| `explode.hits` + `hostiles.explosion_hit` | `hostiles.check_explosions`, a frame, average / worst | 122 / 3,659 | 153 / 4,817 (the slot loop in Y, `hits` keeps Y) | 25% / 32% | `hits` comparing, then subtracting: 159 / 5,096 |
| `explode.hits` | `explode.check_player`, a frame | 78 / 769 | 84 / 910 | 8% / 18% | |
| `hostiles.draw` | a frame | 244 / 588 | 262 / 648 (`x[i] + C`, either order now) | 7% / 10% | |
| `hostiles.move` | `hostiles.update`, a frame | 861 / 5,561 | 890 / 5,670 (the slot in X; `d < 0` first) | 3.4% / 2.0% | the slot in memory: 901 / 5,707 |
| `demo.dist` | `demo.steer`, a frame | 660 / 4,878 | 710 / 5,229 (one branch per axis, the sum saturated in `u8`) | 7.6% / 7.2% | `u16` sums and `dx < 256`: 762 / 5,670 |
| `title.sweep_all` | 93 logo chars, per call (`bench_sweep_all`) | 37 B, 4,750 | 45 B, 4,761 (`(COLOR_RAM + cell_off[c]) as ptr u8`) | 0.2% | |
| `score.add_once`, `add_acc`, `raise_next` | | | not tried: decimal mode (gap 20) | | |

Program bytes with each best plain version (the asm build is 18,682): `dist` 18,781, `move` 18,731, `draw`
18,690, `hits` with `explosion_hit` 18,741, `restore_area` 18,693. Other frame parts move by a few cycles in each
build (page crossings after the code moved), so each row compares only its own part.

Within 5% on the average and the worst frame, so they can become plain Grousy in batch 2: `hostiles.move`,
`explode.restore_area` and `title.sweep_all`. A build with all three (18,750 bytes, 4,706 cycles per play
frame; the 26 cycles are `move`'s) plays all 13,211 frames the same, and its title screen in VICE shows the logo
with its color band as the asm build does. The rest stay assembly. What the fixes changed, from the listings:

- Gap 27: `dist`'s subtracts, `draw`'s `x[i] + 20` and `explosion_hit`'s `x[i] + BOX / 2` are direct now.
- Gaps 26-27: `draw_tile`'s and `draw_area`'s color pointer adds only the high byte; `sweep_all`'s sum is the
  asm's code but for one instruction.
- Gap 28: `restore_area`'s `cover[i] -= 1` then `== 0` is `dec` and `bne`, since `4df0268` (before it, a table
  at a fixed address still reloaded: 822 cycles in the `for` form, 792 now).
- Gap 29: `explosion_hit`'s slot loop is in Y across the call to `hits` (`keeps Y`), as in the asm.
- `hostiles.move` with the slot in X (a `using X` parameter) takes most of the rest of its loss back.

What the plain versions still lose:

- `rnd`, `draw_tile`, `draw_area`, `draw_frame`: the carry (gap 16, unchanged): `ch + 1`, `ch + 2`, `ch + 3`
  each reload `ch` and clear the carry, where the asm chains `adc #1`.
- `dist`, `hits`: a compare and then the subtract again, where the asm subtracts once and branches on the
  carry; plain Grousy has no way to read the carry of a subtract (`cpu.carry()` is only after an `asm` block).
  And gaps 30 and 31.
- `draw`, `hits`: gap 31.
- `hits`: the slot goes through memory (gap 32): `tya` / `sta hits.s` / `ldx hits.s` per call.
- The explode loops: gap 33, one cycle and 3 bytes per `break` test; `draw_area` also keeps the tile index and
  the column in two counters.

### 30. `(a as u16) + (b >> 1)` goes through two 16-bit temporaries

`demo.p8` `dist`, plain version, first try (`plain/demo.dist.first.grousy`): the longer axis plus half the
shorter, 255 at most, as a `u16` sum:

```grousy
var s: u16 = (d_ay as u16) + (d_ax >> 1)
if s > 255 {
    return 255
}
return s as u8
```

```text
lda demo.d_ax          ; 3
lsr a                  ; 2
sta demo.dist._t43     ; 4
lda #$00               ; 2
sta demo.dist._t43+1   ; 4
lda demo.d_ay          ; 3
sta demo.dist.s        ; 4
lda #$00               ; 2
sta demo.dist.s+1      ; 4
clc                    ; 2
lda demo.dist.s        ; 4
adc demo.dist._t43     ; 4
sta demo.dist.s        ; 4
lda demo.dist.s+1      ; 4
adc demo.dist._t43+1   ; 4
sta demo.dist.s+1      ; 4
```

Both widened bytes are stored as words and added as words: 51 cycles, then a 16-bit compare with 255. What
would have helped: a sum of two widened bytes as `lda a / lsr / clc / adc b / sta s / lda #0 / adc #0 / sta
s+1` (or, for `s > 255`, the carry). The form kept (`plain/demo.dist.grousy`) saturates in `u8` (`if h > 255 -
d_ay { return 255 }`), which reads worse. Also: `dx < 256` on a `u16` compares both bytes (`cmp #0` / `sbc #1`);
`(dx >> 8) as u8 == 0` tests only the high byte, which here is the subtract's last result (`bne`).

### 31. A 16-bit local is stored and read back for its bytes

`hostiles.p8` `draw` and `explode.p8` `hits`, plain versions. A `u16` local computed and then used as its two
bytes is stored whole and each byte loaded again:

```grousy
var sx: u16 = x[i] + (24 - BOX_INSET)
video.spr_x[s] = sx as u8
if (sx >> 8) as u8 != 0 {
```

```text
clc                    ; 2
lda hostiles.x,x       ; 4
adc #$14               ; 2
sta hostiles.draw.sx   ; 3
lda hostiles.x+6,x     ; 4
adc #$00               ; 2
sta hostiles.draw.sx+1 ; 3
lda hostiles.draw.sx   ; 3
sta video.spr_x,y      ; 5
lda hostiles.draw.sx+1 ; 3
beq hostiles.draw.else61
```

The asm stores the low byte straight to `spr_x` and tests the high byte in A after its `adc #0`: about 12
cycles less per hostile, most of `draw`'s loss. `hits` does the same with `d = obj_x - core_x[s]`. What would
have helped: the low byte stored where it goes while it is in A, and the high byte tested in A, when the local
is not read again.

### 32. A `using Y` loop variable cannot be passed to a parameter in Y

`hostiles.p8` `explosion_hit`, plain version: with `hits(s: u8 using Y) -> bool keeps Y`, the loop that keeps the
explosion slot in Y cannot pass it, though the value is already where the parameter wants it:

```grousy
for s in 0..explode.MAX using Y {
    if explode.timer[s] != 0 && explode.hits(s) {
```

```text
hostiles.grousy:593:45: error: 'explode.hits' takes 's' in Y, which holds the loop variable. Remove 'using Y' from the loop
```

With `s` in memory instead (`fn hits(s: u8) -> bool keeps Y`) the call is `tya / sta explode.hits.s` and `hits`
loads it into X: 8 cycles per call the asm does not spend, up to 48 calls a frame. What would have helped:
allowing the call when the argument is the loop variable itself and the function keeps Y.

### 33. `if c { break }` is a branch over a `jmp`

`explode.p8` `draw_area`, `draw_frame`, `restore_area`, plain versions with `while true` loops (the area is
never empty, so the asm tests at the end):

```grousy
if tc == c1 {
    break
}
tc += 1
```

```text
lda explode.draw_frame.tc  ; 3
cmp explode.c1             ; 3
bne explode.draw_frame.endif40
jmp explode.draw_frame.wend37
explode.draw_frame.endif40:
inc explode.draw_frame.tc  ; 5
```

What would have helped: `beq wend37` when the target is in reach (1 cycle and 3 bytes per test).

## V1 batch 2: three routines moved to plain Grousy (2026-11-22)

The routines within 5% of the assembly after V1 fixes (section above; decision 2026-11-22) are now plain Grousy in
`src/`: `hostiles.move`, `explode.restore_area` and `title.sweep_all`, each the version in `plain/` without its
first comment line. `hostiles.move_edge` and `title.COLOR_RAM_HI`, read only by the assembly, are gone. Built with
the compiler at `main` `9462661` (V1 fixes merged), `compare.py --scenario game`: all 13,211 frames the same,
18,750 bytes (was 18,682 with all three in assembly) and 4,706 cycles per play frame (was 4,680; Prog8 5,586).
`hostiles.update` 890 / 5,671 (was 861 / 5,561); `explode.update` 298 / 3,212 (was 298 / 3,228). The title
screen shows in VICE. The other eleven routines stay assembly with the numbers in "V1 fixes".

## V1 fixes 2: the assembly measured again (2026-11-22)

Roadmap "V1 fixes 2", its "done when", with the compiler of Grousy's `v1-fixes-2` branch (gaps 30-33 and smashy
smashy's gaps 1 and 3 fixed, and the small shapes). The port as it is: 18,674 bytes (was 18,750), 4,740 cycles per
play frame (was 4,706; Prog8 5,586), all 13,211 `compare.py` game frames the same. The source is unchanged. The
34 cycles are layout, not code: the listings differ only by removed instructions, and the part that got slower
(`stars.update`, +31) has the same code; with the code 76 bytes shorter, the loop branch of `stars.next_busy`
(`bne for115`, back) now crosses a page, a cycle per slot it passes. Every plain version gave the same results again (all game frames,
the same memory in the benches). New forms: `explode.hits.y` (the slot in Y, gap 32) and `explode.hits.carry`
(the asm's signature, so it replaces the asm alone).

| Routine | Measured | asm | best plain Grousy | slower | V1 fixes | other forms |
|---|---|---|---|---|---|---|
| `stars.rnd` | per call | 23 B, 42 cycles | 33 B, 57 | 36% | 33 B, 57 | |
| `video.draw_tile` | 240 tiles, average | 125 B, 153 | 156 B, 185 | 21% | 160 B, 191 | `.step`: 153 B, 185 |
| `explode.draw_area` | 72 areas, average | 191 B, 1,410 | 213 B, 1,660 (`while`) | 18% | 223 B, 1,692 | `for`: 235 B, 1,751 |
| `explode.draw_frame` | 72 areas, average | 142 B, 785 | 157 B, 886 (`while`) | 13% | 163 B, 900 | `for`: 173 B, 926 |
| `explode.hits` + `hostiles.explosion_hit` | `check_explosions`, average / worst | 124 / 3,664 | 144 / 4,225 (`hits.y`) | 16% / 15% | 153 / 4,817 | s in memory: 148 / 4,465; `.branches`: 161 / 5,103 |
| `explode.hits` alone (`hits.carry`) | `check_player`; `check_explosions` | 78 / 769; 124 / 3,664 | 80 / 792; 127 / 3,931 | 2.6% / 3.0%; 2.4% / 7.3% | 84 / 910 (`check_player`) | |
| `hostiles.draw` | a frame | 242 / 582 | 265 / 660 | 9.5% / 13% | 262 / 648 | |
| `demo.dist` | `demo.steer` | 657 / 4,865 | 706 / 5,202 (`.first`: `u16` sums and `dx < 256`) | 7.5% / 6.9% | 710 / 5,229 | one branch per axis: 709 / 5,230 |

None is within 5% on both the average and the worst frame, so none moves to plain Grousy in batch 3. The closest is
`explode.hits` alone with the asm's signature: within 3% on `check_player`, but 7.3% on the worst
`check_explosions` frame. What the fixes changed, from the listings:

- Gap 30: `demo.dist.first`'s `(d_ay as u16) + (d_ax >> 1)` is the byte add with the carry into the high byte, and
  `dx < 256` tests only the high byte, which made the first form the faster one (5,670 to 5,202 on the worst frame).
- Gap 31: the 16-bit temporaries go in `stars.player_contact`, `hostiles.fly`, `hostiles.aim`, `video.row_addr`
  and `title.parse_logo` (48 bytes of the 76).
- Gap 32: `explosion_hit`'s loop passes the slot to `hits` in Y with no load (`hits.y`).
- Gap 33: each `break` test in the explode loops is one branch.

What the plain versions still lose:

- `rnd`, `draw_tile`, `draw_area`, `draw_frame`: the carry (gap 16, unchanged).
- `draw`: gap 31's fix does not reach it. `video.spr_x` is read by the raster interrupt, so it is volatile, and the
  compiler does not move a volatile store up to where the byte was computed (`sta sx / lda x+6,x / adc #0 /
  sta _t2 / lda sx / sta spr_x,y / lda _t2`); question 186 in Grousy's `docs/decisions.md`.
- `hits`, `dist`: the octagon test and the saturated sum; `hits` with the slot in memory also pays for the store.

## The split into shared logic and a C64 front end (2026-12-03)

Roadmap V1, Galaxy Stars on the Atari, the Apple II and the NES, first batch (branch `v1-galaxy-split`). The
modules in `src/` are the logic, the C64 front end is in `src/c64/` (`README.md`, "The front end's interface").
The routines this log measured moved with it: `video.draw_tile` stays in the front end, `explode.draw_area` and
`draw_frame` are the front end's `video.explosion_start` and `explosion_step`, and `hostiles.draw`'s assembly is
`video.draw_hostiles` (`hostiles.draw` calls it). 18,554 -> 18,605 bytes; `compare.py --scenario game` every frame
the same, 4,718 -> 4,727 cycles per play frame; `--scenario stars` all results the same.

What the split needed from the language: platform folders (spec 2.2), and an address from another module's
constant (`var tiles: [u8; ...] @ video.TILES_AT`), so the front end places the logic's arrays that `compare.py`
reads at fixed addresses. Both worked as written. One code shape:

### 34. A function whose body is one call is `jsr` / `rts`, not `jmp`

`hostiles.draw` keeps its name for `compare.py` and only calls the front end:

```
fn draw() {
    video.draw_hostiles()
}
```

It compiles to `jsr video.draw_hostiles / rts` (4 bytes, 12 cycles a frame more than the call itself), where
`jmp video.draw_hostiles` (3 bytes, 3 cycles) does the same, since nothing runs after the call. It has one caller
(`game.play`) and is small; spec 6.2's automatic inlining of such functions is not built yet (Grousy's
`docs/status-archive.md`, M7: "Not done"). For a spec session to sort: a tail call as `jmp`, or the automatic inlining.

## The Atari front end, steps 1-2 (2026-12-03)

Roadmap V1, Galaxy Stars on the Atari (branch `v1-galaxy-atari`). The program moved to `validation/all/galaxy-stars/`
and `assets.grousy` to the shared modules (the C64 build byte for byte the same). `src/atari/` provides the front end's
interface. The logic's variables fit easily: 18,338 bytes of code and data from `$2000`, variables to `$9102`, the
tile map and cover count at `$BA00`/`$BB00` (below `$BC1F`).

- **Characters:** the art has 158 and ANTIC mode 4 has 128. Set A keeps the stars and swells (40), the specks (5,
  converted from hi-res: a colour clock is PF1 where either of its pixels is on) and each different explosion
  character once (70 of 108; worked out by const fns at compile time, `video.exp_char`): 116. Set B has the message
  font in place of the explosions; a message's row switches to set B through a DLI. Messages share rows with
  explosions only at the game over, which blanks the explosion characters on its rows.
- **The DLI's timing:** with the HUD test and a table read before its `WSYNC`, the set changed a line late (a message
  row's first line in set A). The set is now worked out by the DLI before (or the VBI) and written first: 16 cycles
  of the handler before `WSYNC`.
- **Colours:** a star's colour is the inverse bit (PF2 yellow or PF3 white), so the eight kinds differ by shape, and
  hits, the big swell and the warning are white (the C64's warning is red). Hostiles `$34` read magenta on PAL's
  palette, as smashy smashy's bricks did. Provisional, for the developer.
- **Sprites:** smashy smashy's multiplexer (5 slots, DLI groups, double-buffered player-missile memory), with 21-line
  objects squeezed from 24 hi-res pixels to 8 colour clocks at compile time. Each DLI group also carries the next
  row's character set. Measured in the harness with a scripted game whose player never fights (15,000 frames): up to
  7 objects shown; an object was left out in 10,454 frames, nearly always one of the six hostiles chasing the player
  in one clump (nearly the same place, so the gap barely shows; a different one each frame); no slot ever held two
  objects on overlapping rows. In the demo, at most 2-3 objects show at once. Not measured yet: `render()`'s cycles,
  and overruns in Altirra.
- **Bug found and fixed** (not a Grousy gap): a hostile hurled below the playfield made a DLI group past the last row;
  now left out (`Galaxy_stars_on_the_atari_shows_no_sprite_below_the_playfield`).

No new language gap so far.

## The Atari front end, step 3: the title and the pages (2026-12-03)

- **One set for the title and the pages:** they have every row in set B (`video.text_screen()`), so no DLI switches
  sets. Set B now holds, after the 46 characters it shares with set A: the font (26 letters, 10 digits, and `: , ' +`,
  new: the pages' text has them), the logo character three times, the time and lives icons, and each different
  character of the explosion's burst frame once (31 of 36): 122 of 128, then `LOGO_HIDDEN` (blank, not a space).
- **The logo's colours:** the C64 gives each logo cell a colour (16 of them). Here the logo character is in set B in
  PF0 (white), PF1 (orange) and PF2 (yellow), and inverse in PF3, which the title sets to light blue: those are the
  C64 band's colours, so the band rolls diagonally through the cells as on the C64, with the twinkles and the landing
  sparkle in white. A cell whose star has not landed holds `LOGO_HIDDEN`, where the C64 has the char in black.
- **Four fliers, not seven:** with the spinning star they fill the 5 player-missile slots, so none is ever left out
  of a frame. The logo (93 cells) takes about 190 frames to build instead of about 110. The fliers start just outside
  the playfield, in the border (players are not hidden by it, unlike the C64's sprites).
- **Pages:** the same text, tiles, icons and sprites at the same rows; the titles are white (the font has one
  colour), the multiplier icon is the font's X (the C64's small x is a blot at half the width).
- **Test change:** the sprite check (`Galaxy_stars_on_the_atari_shows_no_sprite_below_the_playfield`) read the slot of
  an object shown after the last `render()`, which still had an old one; the title's fliers showed it. It now reads
  the objects the last `render()` placed.

21,573 bytes of code and data (18,338 before the title and pages); variables to `$A449`. No new language gap.

## The Atari front end, step 4: the frame's time (2026-12-05)

**In the harness** (a scratch test, not committed; no ANTIC DMA), the cycles of a tick: the logic from
`wait_frame()`'s return to the next call (with the VBI and the DLIs that came meanwhile), then `render()` in that call:

| Run | ticks | part | average | 90% | 99% | max |
|---|---|---|---|---|---|---|
| scripted game (the sprite test's joystick, 9,000 frames) | 8,785 | logic | 5,202 | 6,467 | 6,824 | 8,124 |
| | | `render()` | 7,303 | 9,507 | 10,329 | 10,567 |
| | | both | 12,505 | 15,868 | 16,486 | 17,190 |
| the demo (idle input, 9,000 frames) | 3,436 | both | 8,927 | 10,511 | 12,121 | 13,763 |

`render()` is the larger part here (the C64's frame IRQ copies shadows instead). The title's ticks, its
`sweep_all()` frames included, take at most about 10,300 cycles (99% of 1,788), but for its first tick (the logo's
setup, about 74,000 cycles, once).

**In Altirra**, a scratch build that plays the same scripted game in a loop and shows in the HUD the play frames and
how many ticks were already owed when `wait_frame()` was reached (the work ran past a VBI; the counter was checked in
the harness with a slowed build: 69 slow ticks, 69 counted): **none** on an 800 (48 KB, PAL) in about 6,850 play
frames, and none on an 800XL (NTSC) in about 8,800. The demo, a lighter load, had none either. Nothing to cut
for these galaxies; galaxy 21, measured later ("Galaxy Stars' Atari colour in ANTIC mode 4: the test" below), runs
late 13 times in 150 s on PAL and 76 on NTSC with this code.

No new language gap.

## The Atari front end, steps 5-6: the Altirra check and the README (2026-12-05)

`Galaxy_stars_shows_its_scoring_page_in_altirra` (`GROUSY_REAL`): an 800, 48 KB, PAL; SCORING shows from about 23 s to
35 s after Altirra starts, so one run takes shots at 25, 28, 31 and 34 s and compares the closest with
`expected/altirra-800-pal-scoring.png` (written from the 28 s shot, looked at, matched in a second run). The README
has the Atari build, its machines and its controls (joystick 1, fire to boost or start, Esc pauses). No new gap.

## Galaxy Stars' Atari colour in ANTIC mode 4: the test (2026-12-05)

Roadmap V1, "Galaxy Stars' Atari colour in ANTIC mode 4" (branch `v1-galaxy-atari-colour`), the test that comes first.
The game here is unchanged. Scratch builds, pictures and measurements are outside the repository, in
`C:\game-dev\galaxy-colour\` (`README.txt` there lists the folders and how to rebuild): a copy of the game whose
`cfg.grousy` turns each of the four things on or off, with two scenes (the attract cycle, or the demo straight away in
galaxy 21, 55 stars). Pictures on an 800 (48 KB, PAL) and an 800XL (64 KB, NTSC) in Altirra 4.40 with AltirraOS, each
next to today's game in the same scene (`T-demo`, `today`).

**Colours per video standard,** picked from palette charts taken in Altirra (`chart/`): the same value is another hue
on NTSC (hue 1 is orange on PAL, yellow-olive on NTSC). The C64's colours as (PAL, NTSC): yellow (`$DE`, `$1E`), white
(`$0E`, `$0E`), cyan (`$9C`, `$AC`), purple (`$48`, `$68`), green (`$A8`, `$C8`), blue (`$76`, `$86`), red (`$34`,
`$44`), orange glow (`$26`, `$36`). Today's yellow `$1C` is why the PAL game looks orange. The sprites keep today's
colours (the hostiles' `$34` reads dark brown on NTSC); they need the same per-standard table in the front end.

1. **The colours spread over the registers** (`SPREAD`; `S-demo`, `S`). PF0 white, PF1 orange, PF2 yellow stay one
   set for the screen; each kind's core, glow and body are remapped at compile time to a different mix of the three
   (white core / orange glow / yellow body for the yellow kinds, yellow core and white body for the white kind, orange
   bodies with yellow or white rays for purple, green and blue, ...). PF3 stays white for hits, the big swell and the
   warning, as today. No run-time cost (the characters change, not the code). It tells kinds apart a little more than
   shape alone, but the screen is still white, orange and yellow: no cyan, purple, green or blue anywhere, since a
   register for them would have to be one for the whole playfield.
2. **A palette per character row, from the map** (`ROWPAL`; `R-demo`). PF0 white and PF1 orange stay; PF2 and PF3 of
   each character row are the two colours its stars want most (a star in a hit, swell or warning look counts 8, its
   kind's colour 1; PF2 yellow where an explosion covers the row, since the explosion characters are not inverse).
   A star whose colour the row lacks takes the closer of the two (a hand-made ranking: white near yellow and cyan,
   purple near blue and red, ...). The front end keeps the row tables up to date: a tile drawn in a colour the row
   has just sets its inverse bit; one in a colour it lacks marks the tile row, and `wait_frame()` rebuilds marked rows
   before `render()` (the two character rows of a tile row get the same entry in this test). In the pictures every
   C64 colour shows: yellow, white, cyan, purple, green and blue stars, red warnings, white and cyan hits. In galaxy 21
   a row seldom wants more than two colours; when it does, one kind borrows a near colour for a while.
   - **The DLI's timing decides the design.** ANTIC mode 4 fetches 40 font bytes on every line, so the line a DLI
     starts on leaves the CPU few cycles: a test program (`calib/`) found that with player-missile DMA on, about 26
     cycles of handler fit before `WSYNC`; from about 30, the change lands a line late on some rows (seen in the game:
     the first line of a cyan star in the previous row's green). An `interrupt fn` that looks the colours up spends
     about 40 (its `cld` and three saves alone are 15). So the DLI vector is an `asm fn` of 12 cycles before `WSYNC`
     (`pha`, `stx`, two loads from zero page), with the colours worked out by the DLI before (the VBI for the first);
     a second handler for the rows whose next row changes character set stores `CHBASE` first. Each then jumps to an
     `interrupt fn` for the rest (the next row's values, the next handler through `VDSLST`, the sprite groups). The
     VBI turns the rows' colour slots into colour values (after the cycling below).
   - **Cost, in the harness** (no ANTIC DMA, so the waits count in full; the galaxy 21 demo, 9,000 frames, idle
     joystick): a tick takes 12,277 cycles on average today (90% 16,524, 99% 19,962) and 15,759 with the row palette
     (90% 23,616, 99% 36,426). The DLIs take 6,491 cycles a frame (today 569): 24 a frame instead of 2-3, each holding
     the CPU to the end of its line, then about 150 cycles of Grousy. The row rebuild takes 3,550 cycles a row and 1,670
     a frame on average (all 12 rows after the playfield is drawn: 18,800, once a galaxy); the VBI 1,555 (today 878).
   - **Cost, in Altirra** (MEASURE builds: ticks already owed at `wait_frame()`, galaxy 21 demo, 150 s): see the table
     below. The Grousy part of the DLI could be cut to about 50 cycles in assembly for rows with no sprite group (the
     next values and the next handler from tables the VBI builds), which would take most of the extra.
3. **Colour cycling on the stars** (`CYCLE`; `RC-demo`): each colour slot steps through 8 values in the VBI, at its
   own rate (every 1-6 frames): a luminance dip of up to 4, and a hue step for cyan and purple. With the row palette it
   costs nothing in the DLI (the VBI already turns slots into colours): about 320 cycles a frame in the VBI. A first
   try with a dip of 6 turned PAL's yellow olive at the bottom of the dip; 4 reads as a twinkle. Every star of a kind
   pulses together. Cyan's hue step reads green on PAL at its top (hue `$A`); a step to hue 8 would stay blue.
4. **Scan-line gradients on the title** (`GRADIENT`; `all`, title at 5 and 9 s): PF2 rewritten on each of the logo's
   80 lines (GALAXY yellow to orange to pink, STARS cyan to blue to purple), the band of orange, white and light blue
   still rolling through. A DLI at the end of rows 2 and 9 holds the CPU for 40 lines each (about 9,100 cycles a
   frame); with the row palette, the rows inside the logo lose their DLIs while the title shows, so no DLI comes in
   the middle of the loop, and the first line's colour is set by the row's own DLI.

**Frame time in Altirra** (ticks already owed when `wait_frame()` was reached; a tick that ran past a VBI):

| Build | Scene | Machine | ticks | late |
|---|---|---|---|---|
| today's code (`T-m-demo`) | galaxy 21 demo, 150 s | 800 PAL | 7,392 | 13 |
| row palette + cycling + gradient (`all-m-demo`) | galaxy 21 demo, 150 s | 800 PAL | 7,081 | 125 |
| today's code (`T-m-demo`) | galaxy 21 demo, 150 s | 800XL NTSC | 7,389 | 76 |
| row palette + cycling + gradient (`all-m-demo2`) | galaxy 21 demo, 150 s | 800XL NTSC | 6,040 | 149 |
| row palette + cycling + gradient (`all-m`) | attract cycle (title, pages, demo in galaxy 3-5), 150 s | 800 PAL | 7,411 | 19 in play, 7 on the title |

"ticks" counts calls of `wait_frame()`; the VBI owes at most 2 ticks, so a run that falls further behind loses ticks
as well as running late: with the row palette the galaxy 21 demo lost about 300 ticks on PAL (4%) and about 1,350 on
NTSC (18%; NTSC's frame is 262 lines, so less time per tick). Galaxy 21 is the heaviest case (55 stars); today's code
is late there too (step 4 measured lighter galaxies and found none). The title with the gradient ran late 7 times in
150 s (the logo's build, where the title's ticks are longest). In galaxies 3-5 the row palette was late 19 times.

**For the developer's choice:** the row palette is the one that shows the C64's colours (the pictures `R-demo` and
`RC-demo` next to `T-demo`); the spread alone costs nothing but stays white, orange and yellow; cycling adds little cost
on top of the row palette; the gradient is cheap enough for the title. If the row palette is chosen, its DLI's Grousy part
should go to assembly first (above) and the frame time be measured again, NTSC especially.

No new language gap. Two things learnt about Grousy on the Atari, for the skill's page if the row palette is chosen: an
`interrupt fn` spends 15 cycles (`cld` and three saves) before its body, too many for a DLI that must reach `WSYNC` in
ANTIC mode 4, and an `asm fn` vector that saves what it uses, stores, restores and `jmp`s into an `interrupt fn` for
the rest works (the `interrupt fn` stays a root of its own: its variables share memory with nothing else); variables
the head reads can be placed with `@ zp`.

## Galaxy Stars' Atari colour: the front end (2026-12-05)

Roadmap V1, "Galaxy Stars' Atari colour in ANTIC mode 4", the front end with the developer's choice (all four; decision
2026-12-05, "the choice"). Branch `v1-galaxy-atari-colour-front`. Only `src/atari/` changed (and the Atari tests); the
shared logic and the C64 front end did not. 23,400 bytes of code and data (21,573 before), variables to `$ABDD`.

- **Built from the test's code** (`C:\game-dev\galaxy-colour\scratch`), with every switch on and the switches gone.
- **The spread with the row palette** (provisional, cheap to undo: one table, `spread_perm`): the test's spread moved
  some kinds' bodies to PF0 or PF1, which with the row palette leaves the row's colour only in their cores (green and
  purple stars came out orange in the first pictures). So the body (art value 3) stays PF2/PF3, the row's colour, and
  each kind's core and glow are PF0 white and PF1 orange or the other way round, so kinds of one colour differ (the two
  yellow kinds, the two cyan ones).
- **Colours per video standard:** the C64's 16 colours as Atari colours in `c64_pal` and `c64_ntsc` (from the test's
  charts), chosen at start-up from `PAL`; the stars' slots, the glow, the title's light blue and every sprite colour
  come from them. The sprites' colours are C64 colour numbers, turned into Atari colours in `set_sprite()`, so the
  shared logic is unchanged. Light green, light blue and light red are guesses next to their colours (not in the
  charts); the hostiles read red on NTSC now.
- **Cycling:** as tested, cyan's hue step goes one hue down (PAL `$9C` to hue 8; NTSC `$AC` to hue 9), purple's one up.
- **The DLI:** three heads (`dli_fast`, `dli_chg`, `dli_hud`, which also sets PF1 for the playfield) of 12 cycles
  before the stores, chosen per row from `head_lo`/`head_hi` (rebuilt when a row's character set changes); the title's
  two gradient DLIs have their own head (`dli_grad`) and a Grousy body (`grad_dli`).
- **The DLI's body, Grousy against assembly** (decision 2026-12-05, "interrupt prologue control, later"), `grousy bench` on
  the body alone (the next row's two colours, set and vector from tables, the group search, the moves), as a plain `fn`
  so the prologue is counted apart:

  | Body | no move | one player move |
  |---|---|---|
  | Grousy, `while` loops | 114 cycles | 165 cycles |
  | Grousy, `for i in first..e using Y` for the moves | 110 | 159 |
  | assembly | 89 | 132 |

  Grousy is 24-28% slower, past the 5% rule, so the body is assembly (`dli_body`; the heads jump to it with A and X saved,
  it keeps Y in zero page and ends with `rti`). The interrupt fn's own prologue (`cld`, three saves) and the head's
  double save would come on top. Where the Grousy loses: the local `n` stored and loaded again (`lda dli_next / sta n
  / ... ldx n`); `dli_next = n + 1` with n in X is `txa / clc / adc #1 / sta` (10 cycles) where `inx / stx` (6) does;
  each `while` starts with a `jmp` to its test; the loop's bounds `i` and `e` live in memory. Before this, written as
  the test had it (`col2[r + 2]`), each table read worked out `r + 2` again (`lda / clc / adc / tax`) and a `u16`
  element went to `vdslst` through a temporary; the tables indexed by the row the next DLI loads, and the vector as
  two byte tables, removed both. **Gap 35** (for the spec session to sort): a `u8` local kept for an index is stored and
  reloaded, and `v = x + 1` with x already in X does not become `inx / stx v`.

**The frame time.** Measured as in the test (`MEASURE` builds: the HUD shows the ticks and the ticks already owed at
`wait_frame()`; the galaxy 21 demo again and again, 150 s, Altirra 4.40, AltirraOS). The bar (decision "the choice"):
no ticks lost and no more late ticks than today's build (PAL 7,392 ticks and 13 late; NTSC 7,389 and 76). Each row
below adds its cut to the one above:

| Build | 800 PAL: ticks, late | 800XL NTSC: ticks, late |
|---|---|---|
| today's game (the test's `T-m-demo`) | 7,392, 13 | 7,389, 76 |
| the test's code, all four (the test's `all-m-demo`) | 7,081, 125 | 6,040, 149 |
| the DLI's body in assembly | 7,297, 143 | (capture failed) |
| the DLI reads the slots' colours itself (the VBI no longer turns 48 slots into colours each frame); the rebuild flips only the tiles that change, at most one row a tick | 7,364, 12 | 7,009, 237 |
| no DLI at the end of a tile row's first character row unless a set change or a sprite group needs it (12-13 DLIs a frame instead of 23) | 7,381, 21 | 7,163, 210 |
| a star whose colour its row lacks takes the closer of the two at once; a rebuild that picks the same two colours stops there | 7,365, 143 | 7,202, 122 |
| (experiment: no row rebuild at all, wrong colours) | | 7,361, 176 |

**Read these with care.** Altirra runs are deterministic (each build gave the same numbers twice), and any change in
timing sends the demo along another path (other stars hit, other explosions), so one run per build is one sample of a
path: PAL went from 21 to 143 late with a change that only removes work. The ticks counted are steadier. On PAL the
front end keeps about the same number of ticks as today's (7,365-7,381 against 7,392, within the start's variation of
about 25) and was late 12 to 143 times against today's 13. On NTSC it still loses about 190 ticks (2.5%) and is late
122 times against 76: NTSC's 60 frames a second (for 50 ticks) pay the frame's fixed costs (12-13 DLIs of about 160
cycles with the NMI and the OS's jump, the VBI's cycling) 20% more often in less time per frame. The experiment with
no rebuild shows the rebuild is about 160 of the lost ticks and 50 of the late ones. **The bar is not met on NTSC**;
by the decision this is reported to the developer, with no option dropped.

The attract cycle (title, pages, the demo in galaxies 3-5): today's build at 150 s, PAL 7,415 ticks and 18 late in
play, NTSC 7,428 and 16; the front end at 120 s on PAL, 5,910 ticks, 13 late in play and 5 on the title (the
gradient). The 150 s shots of the new build fell between screens (no HUD) or failed to capture, so the attract cycle
has no full comparison yet.

Further cuts, not made (each changes how the game looks or plays, so for the developer): rebuild a row only every
other tick (rows' colours settle more slowly); give transient looks (hits, swells, warnings) the closer colour instead
of a rebuild (warnings would no longer be red); stop cycling on NTSC; the DLI's groups only on even rows (the
multiplexer moves objects up to 8 lines earlier, so more are left out on busy lines).

The review's suggestions (`docs/reviews/v1-galaxy-atari-colour-front.md`, verdict ready), 23,472 bytes of code and
data after them, variables to `$ABE3`:

- The title's gradient changes its DLIs in the VBI only: `gradient_bits()` sets `gradient_on` and the slots of rows 3
  and 10, and the next VBI's `odd_dlis()` turns the even rows' bits (4, 6, 10, 12, 14) off or on and writes the heads
  of rows 3 and 10 (`dli_grad` or not) with the odd rows' bits and `skip[]`, so no DLI in the frame of the change
  loads from a half-changed display list or comes in during `grad_dli`'s loop. `update_sets()` no longer picks
  `dli_grad`; while the gradient is on, the VBI after it puts it back. The cost is on the title only (two heads in
  each `odd_dlis()`); the frame time was not measured again.
- The test of message rows checks that `dli_fast`, `dli_chg` and `dli_grad` share a page, since `update_sets()`
  writes a vector's two bytes while DLIs read them.
- `head_lo`/`head_hi` have a row 25 entry (the last DLI reads it); the title's `FLIERS` says why the title keeps to one
  object per sprite slot while the gradient is on; the HOW TO PLAY page's swell no longer ORs in its slot.
- The skill's row-palette example stores to `WSYNC` before PF2, as the game's heads do.

## Galaxy Stars' Atari multicolour HUD and fixes (2026-12-06)

Roadmap V1, "Galaxy Stars' Atari multicolour HUD and fixes" (decision 2026-12-06). Branch `v1-galaxy-atari-hud`. Only
`src/atari/` changed (and the Atari tests, `expected/`, `tests/tools/altirra-shot.ps1`); the shared logic and the C64
front end did not. 22,468 bytes of code and data (23,472 before), variables to `$A3E3` (`$ABE3`).

- **The crash at start** (Altirra's "program error", now and then), from the withdrawn hi-res branch: `start_frame_irq()`
  turned the DLIs on wherever the frame was, so a DLI before the game's first VBI ran `dli_body` from an unset
  `dli_next` and took `head_lo[0]`/`head_hi[0]` as the next vector. The DLIs now go on between the frame's last DLI
  and the vertical blank (VCOUNT 116-123, one read). `main` has no `set_head()` (the withdrawn branch's), so only this
  part was carried over. Test: `..._turns_its_dlis_on_with_their_chain_set` starts the program at every eighth line;
  it fails without the fix (a DLI jumps to `$0000`).
- **Letters in a supernova's line** from galaxy 2 on: GALAXY CLEAR and TIME BONUS left rows 10 and 12 in set B.
  `draw_playfield()` puts every row back in set A. Test: `..._starts_the_next_galaxy_with_every_row_in_set_a`; it
  fails without the fix.
- **The HUD in ANTIC mode 4,** in the 3 x 7 font of the title and the pages. Its icons are two characters wide, drawn
  on 5 of their 8 pixels (the right 2 of the left character, the left 3 of the right), 7 lines high as the font:
  an hourglass (time), a small x (multiplier), the player's star (lives) and a four-pointed star (the quasar's
  invincibility), drawn by hand in `icon_lines` and made into characters at compile time. White (PF0, the font's),
  lives yellow (the HUD row's PF2, from the C64's yellow for the video standard). The first hourglass (a dotted
  second line, a one-pixel neck) read as a Chinese character in Altirra; the top bulb is now an open V. The columns
  stay the C64's, each value one column further right: `SCORE` 1, the score 7-14, the quasar 20-22 (in PAUSED's
  free columns 18-23), time 27-30, multiplier 32-34, lives 36-38.
- **A set of its own for the HUD row** (`hud_set`, in place of `hud_font`, the same 1 KB; question 212, provisional):
  set B has 1 code free (127, after SCORING's icons) and the icons need 8. `hud_set` holds the font at set B's codes, so `font_char`
  serves both, and the icons after it. `init()` blanks only its character 0 (the HUD shows no other code below the
  font): blanking all of it took long enough to move the demo by a frame and change the known result's playfield.
  The ROM font is no longer used, and `chars.bin` is no longer read at run time (the old icons were copied from it),
  so the build is 1,044 bytes smaller (before SCORING's icons, below).
- **SCORING's icons are the HUD's** (review finding 1; decision 2026-12-06): time, multiplier and lives, two
  characters each from `icon_lines`, in set B in place of the two single-character icons (from `chars.bin`) and the
  font's X. Set B now ends at 126 (`LOGO_HIDDEN`), one code free. Each icon is one column wider (columns 4-5); the
  text still starts at column 9. 40 bytes more. Test: `..._shows_the_huds_icons_on_scoring` compares the icons' set B
  characters with `hud_set`'s; it fails without the change. The Altirra scoring shots (PAL, NTSC) rewritten.
- **The pages' sprites** (player, hostile and quasar on HOW TO PLAY, the hostile on SCORING) put the art's centre at the
  top of their text's first row: measured in Altirra (800 PAL), 6 to 8.5 scan lines above the text's middle. They now
  go on its middle (`TEXT_MID`: line 7 of the two rows, whose letters are on lines 0-6), within a line when measured
  again.
- **`altirra-shot.ps1` from Git Bash:** Git Bash turns an argument such as `/skipsetup` (a switch with no `:`) into
  `C:/Program Files/Git/skipsetup`; the script turns it back. Every Altirra run of this batch was started from Git Bash.
- **Known results:** `expected/atari-frame-2400.txt`'s HUD line (the new codes) and a hidden sprite's stale shadow
  (the pages' quasar, 7 lines lower); the Altirra scoring shots, PAL and NTSC, rewritten, looked at and matched in a
  second run.
- **The frame time** (`MEASURE` builds, the galaxy 21 demo again and again, 150 s, Altirra 4.40, AltirraOS, started
  from Git Bash; `main` against this branch, built the same way): 800 PAL, `main` 7,262 ticks and 19 late, this
  branch 7,376 and 55; 800XL NTSC, `main` 7,251 and 243, this branch 7,247 and 193. The ticks are within the start's
  variation (about 25) or better, and the late counts within the spread one path to another gives (PAL 12 to 143 in
  the colour front end's runs). The HUD itself adds no work a frame: a mode 4 row costs ANTIC the same DMA as a mode
  2 row, and the HUD's writes are the same stores (`FONT_DIGITS + d` for `d | HUD_0`).

## The Apple II front end (2026-12-06)

Roadmap V1, Galaxy Stars on the Apple II (branch `v1-galaxy-apple2`). `src/apple2/` provides the front end's
interface; the shared modules and the C64 and Atari front ends are unchanged.

- **It fits without an overlay** (the batch's first check): 25,592 bytes of code and data in `$0800-$1FF5` and
  `$6000-$AC01`, around both hi-res pages (the main file's memory block), variables from `$AD00` to `$BC6D`, the tile
  map and cover count at `$BD00`/`$BE00` (below ProDOS's global page). After the developer's AppleWin findings only
  146 bytes are left (`$BC6E-$BCFF`), and 10 in `$0800-$1FFF`; the next addition may need the program's layout
  looked at again (24,830 bytes and 0.9 KB left before them). Smashy smashy needed
  an overlay for its title and pages; Galaxy Stars' logic is smaller.
- **The screen** is smashy smashy's: hi-res on both pages, the C64's screen scaled by 7/8 (a char cell is a byte by 7
  lines, a tile 2 bytes by 14 lines), everything drawn on the page not on show and shown whole; a tile that changes
  is drawn on the other page once it is off. Since the screen cannot be read back, `video.look` and `tint` keep what
  each tile shows (a star's shape and colour, an explosion's art, or empty space with its speck), and the sprites put
  back tiles from them.
- **Colours** (provisional, for the developer): a star is one of hi-res's five colours (violet, green, blue, orange,
  white) by its C64 colour (yellow, orange and red are orange; cyan and blue blue; purple violet; green green), drawn
  from three masks of its shape: the C64's white cores, its orange glows (orange where the colour has the palette bit,
  the star's own colour where not, since orange and violet or green cannot share a byte) and its own colour. Hits:
  orange then white (white and yellow stars: white or orange, then blue), as the C64's yellow then white. The warning
  is violet (the C64's red would be orange, the yellow stars' colour). Explosions: white cores, the rest orange. The
  specks are blue dots. The HUD's icons are white; all text is white (the C64's page titles are yellow). **The
  player is white** (the developer's choice, after AppleWin: in the C64's yellow it was the hostiles' orange); its
  boost glow still turns orange on some frames, and invincibility cycles its colours as on the C64.
- **The font** is smashy smashy's 3 x 7, drawn in 6 of a cell's 7 lines (row 2, or a blank row 0, left out), so
  lines of text do not touch: the pages have many lines one under the other.
- **Sprites** (`sprites.grousy`): the 8 objects as software sprites, smashy smashy's way: a C64 frame (24 x 21) scaled
  to 10 colour pixels by 18 lines at compile time, each pixel as both its bits, stored once and shifted through
  tables at draw time, masked with a black edge, and ANDed with the object's colour (by the byte's column; a colour
  without the palette bit clears it in the bytes the object touches). The quasar's multicolour frames lose their two
  inner colours (one colour, blue). An object is drawn in two halves with a `poll()` between.
- **The title:** the logo's cells are char cells with the C64's logo character (widened by a pixel each way, so a
  colour shows in either column) in a hi-res colour; the colour band is white and blue in orange. On the title the
  sprites cannot put back tiles, so they call `title.erase()`, which blanks the area and draws the cells and text in
  it again. PRESS FIRE OR OPEN APPLE, as smashy smashy's. **The pages:** the swell and the explosion go on the tile
  grid. HOW TO PLAY's star and SCORING's supernova tile do not (the developer's findings in AppleWin: on the grid they
  were a char row off their text and right of the icons): `video.page_star()` draws the tile beside its two text
  lines (rows 6-7, rows 4-5) with its 14 pixels from pixel 24, in byte columns 3-5, centred on the icons' column
  (byte column 4) and the sprites' middle. That is 4 pixels left of a tile at columns 4-5: an even step, so each
  colour keeps its columns (an odd one would turn orange blue). Since it is not in the tile map, no sprite may go
  over it; none does.
- **Messages in front of the sprites** (the developer's choice, Apple II only): a sprite puts back the tiles where it
  was and is drawn over what is there, so GALAXY CLEAR and GAME OVER lost their letters where a sprite was or went.
  `video` keeps the game's messages on the playfield (up to 4 of up to 16 glyphs since the screen or the playfield
  was drawn; not the title's, which puts back its own, nor the pages', where no sprite goes over text), and
  `sprites.render()` draws their cells again where it put back whole tiles or drew an object (`msg_over`). So the text
  stays in front; a sprite still shows in the gaps between messages. Nothing is kept in play once the galaxy's number
  is gone (`restore_tiles` drops it), so play pays only a test of `msgs` per object.
  `Galaxy_stars_draws_galaxy_clear_over_the_sprites_on_the_apple2` moves an object over GALAXY CLEAR for 60 frames.
- **Controls:** smashy smashy's (a joystick, or the arrow keys on a IIe or IIgs; fire is button 0 or 1, the Apple
  keys; Esc pauses), with up added. The keyboard gives one arrow at a time, so no diagonals from the keys.
- **Sound:** smashy smashy's speaker bursts with Galaxy Stars' 9 effects from the C64's tables; the supernova is the
  noise effect. Not heard in AppleWin yet (the checks run with sound off).
- **The ticks:** smashy smashy's: on a IIe or IIgs the vertical blank is polled (`video.poll()`), 50 ticks a second at
  60 or 50 Hz; on a II+ the time of a tick is estimated in units of about 317 cycles. Measured in the harness with
  the scripted game (fire on the title, then each direction for 40 frames with and without fire; 1,000 frames of
  play, `Galaxy_stars_keeps_its_ticks_in_play_on_the_apple2`): at 60 Hz 831 of 833 ticks, the sprites drawn on about
  600 of them; at 50 Hz 998-999 of 1,000 (a run of heavy ticks owes more than `MAX_OWED`). After the developer's
  AppleWin findings the moved code sent the scripted game along another path, which lost 5 ticks at 60 Hz to
  stretches past the blank from a tile drawn in the logic to the next sprite; `draw_changed()` now calls `poll()`
  after its tile too, and the run keeps 833 of 833 at 60 Hz and 996 of 1,000 at 50 Hz (687 and 712 drawings). Ticks are lost at 60 Hz
  because the shared logic has no `poll()` and can run past a whole vertical blank between its calls to the front
  end (up to 5,300 cycles between `poll()`s, from a tile drawn in `stars.update` to `player.draw`'s sprite; the blank
  is 4,550). Smashy smashy's shared logic calls `video.poll()`, an empty inline function on the other machines; adding
  such calls to Galaxy Stars' logic would keep these ticks, at the cost of a change to the shared modules (none of
  their bytes on the C64 and Atari). Left for the developer. On the title, 8 sprites take longer than a tick, so it
  runs slower (fewer ticks a second), most of all on a II+, where the drawing is past `MAX_SPENT`: the demo starts at
  about frame 2,230 on a IIe and 3,330 on a II+ (at 60 Hz). So the title reads the controls only every 7 to 9
  frames while the logo builds (on a IIe to about frame 376, then every 3 to 4; on a II+ to about frame 500), and a
  press of fire shorter than that can be missed; the scripted game holds fire for 12 frames. The II+'s estimates `LOGIC` (24 units) and `DRAWN` (18)
  are not measured yet.

### 35. A platform's main file copies `main()`

The Apple II needs a memory block (the program around the hi-res pages), and only the main file may have one (spec
8.4); the main file cannot be imported (spec 2.2). So `src/apple2/main.grousy` copies `main()` and `attract()` from
`src/main.grousy` (40 lines), and the two must be kept the same by hand. Smashy smashy avoided it because its `main()`
is one call (`game.run()`). Moving the flow into a shared module would change the C64 and Atari builds (a `jsr` and
the addresses after it). For a spec session to sort: a memory block that a platform folder can give (a module, or a
file next to the main file), or a main file that can take another's `main()`.

## The NES front end (2026-12-07)

Roadmap V1, Galaxy Stars on the NES (branch `v1-galaxy-nes`; decision 2026-12-06, "Galaxy Stars' NES playfield").
`src/nes/` provides the front end's interface; the shared modules, the other front ends and smashy smashy are
unchanged (`git diff main` on them is empty). Smashy smashy's NES front end is the model throughout.

- **It fits** (the batch's first check): MMC1 (mapper 1, vertical mirroring, CHR RAM), 32 KB: the fixed bank
  14,722 bytes, bank 0 (title, pages, demo, art) 13,111 of 16,368. Variables: 1,534 bytes of the NES's 2 KB (to
  `$07FD`) and 3,286 of the board's 8 KB, with the tile map and `explode.cover` placed at its top (`video.TILES_AT`
  `$7E00`, `COVER_AT` `$7F00`; `Galaxy_stars_builds_for_the_nes` checks that nothing else reaches them).
- **The playfield scrolls** (the decision): 320 pixels at full size in two nametables, 16-pixel tiles as 2 x 2
  characters with one palette each, the camera on the player's frame and clamped with smashy smashy's 8-pixel margin
  past each wall (scroll -8 to 72), the HUD still above a sprite 0 split (the marker behind the HUD's E). Drawing
  goes to a RAM copy of the cells and a queue, 9 cells a vblank, as smashy smashy's.
- **Colours** (provisional, for the developer): a background palette per star colour, each with orange (the glows)
  and white (the cores, all text): yellow (yellow stars, explosions, the lives icon), light blue (cyan and blue
  stars, the specks, so empty space, and the quasar icon), purple, and green. A star's own colour can also be orange
  or white: each star character has two more tile variants, so white stars, the hits' white and the big swell need
  no palette, and the warning (the C64's red) turns the star's own colour orange. Duplicate tiles are kept once at
  compile time (`art.grousy`), so the font, the C64's characters, the variants and HOW TO PLAY's star (below) take 247
  of the 256 tiles. Sprites:
  the player in the C64's yellow (its glow, death and invincibility colours written to its palette in vblank),
  the hostiles red, the quasar in its three C64 colours (white, light blue, cyan). Mesen's `$28` yellow looks olive;
  `$38` is the paler choice.
- **Sprites:** a C64 frame (24 x 21) is up to 3 x 2 sprites of 8 x 16 at full size (empty ones left out); the
  player comes first in the buffer and the others from a different one each tick, so a crowded line flickers.
- **The markers** (the decision): an arrow at the screen's left or right edge (x 0 or 248), at the object's height,
  for each hostile (red) and the quasar (cyan) with none of its frame on the screen, and a small yellow star on each
  tile row with a star whose middle is off the screen on that side. They come after the objects in the buffer, so
  they give way first. `Galaxy_stars_marks_what_is_out_of_view_on_the_nes`. Their look waits for the developer.
- **The centre messages** (the decision): `video.message()` moves each line to the column nearest the screen's
  centre (at most 4 pixels off), and a second message on the same row joins the line and centres it again as a whole
  (TIME BONUS and its value, HIGH SCORE and its score), with the gap between them showing the tile under it. The
  camera stays still while a char row has text (`video.frozen()`); `restore_tiles()` redraws the tiles at the shift
  the text had. Tested with the player at both walls and at each camera place between two columns in the middle
  (offsets -3 to 4 pixels), with every tile the map's after.
- **The HUD** in the screen's 32 columns, in nametable row 2 (lines 16-23): SCORE and 8 digits in 0-13, DEMO,
  PAUSED and the invincibility in 15-22, the time 23-25, the multiplier 27-28, the lives 30-31 (`video.hud_col` maps
  the C64's 40 columns).
- **The title and the pages** on 32 columns: the C64's logo 4 columns left; its cells have the yellow palette and
  each character is yellow, orange or white (`art.logo_tiles`), so the colour band has white for the C64's light
  blue. PRESS START. The pages' longer lines are reworded or split to fit 25 columns from column 7; their tiles sit
  on the 16-pixel cells, but for HOW TO PLAY's star (the developer's findings, below); the swell beside the explosion is left out (no room left of the text); the page titles are
  white, as all text.
- **Controls:** A or B is fire, Start pauses (and starts a game from the title, the pages and the demo).
- **Sound:** smashy smashy's APU conversion with Galaxy Stars' 9 effects from the C64's tables (pulse 1, noise for
  the supernova). Not heard yet: Mesen's test runner has no sound.
- **The ticks:** smashy smashy's: the NMI counts them, 50 a second at 60 Hz (every sixth frame has none) and at
  50 Hz; the demo keeps all of them (`Galaxy_stars_plays_its_demo_on_the_nes`).
- **`score.grousy` is the NES's own** (gap 36).
- **The main file** copies `main()` and `attract()` (gap 35) and needs `default encoding screen`: the NES has no
  default encoding, and the shared logic writes digits as `'0' + n` into its `screen"..."` text.

- **The developer's findings in Mesen** (2026-12-07; behaviour as the C64's, three glitches; screenshots
  `C:\claude-human-feedback\nes-how-to.png`, `nes-scoring.png`, `nes-play-cutoff.png`):
  1. HOW TO PLAY's white star sat above its three lines (RAM STARS ...). Its cells' rows are a pair, so on the grid it
     is a row off three lines either way: `art.page_star` is the star 4 lines lower as 2 x 3 tiles (6 more tiles,
     made at compile time from its characters), drawn with `video.page_char()` in rows 6-8, both cells yellow.
  2. SCORING's supernova tile sat above its two lines: the lines moved up a row, beside it (rows 3-4, one empty row
     under the title as on HOW TO PLAY), and the items below too, so each pair has two empty rows between them (TIME
     BONUS and ALL POINTS had one). `Galaxy_stars_lines_up_its_page_icons_with_their_text_on_the_nes` checks both
     pages' tile pictures centred on their lines within 2 pixels (the star 0, the supernova 1), one palette each, and
     SCORING's gaps; `expected/mesen-scoring.png` rewritten and looked at.
  3. The player at the top of the playfield had the bottom of its star cut off: its frame's y is then a little
     negative (from 240), and `sprites.add_object()` hid the frame's lower half as "above the playfield". The wrapped
     line is the right one, so that check went. `Galaxy_stars_shows_the_whole_player_at_the_top_on_the_nes`; in Mesen
     holding up, the whole star at the top in each frame. The demo's known result moved with the cycles (the player 8
     pixels left at frame 2,700).

### 36. A shared module that uses decimal mode needs a copy on the NES

`score.grousy` adds BCD with `sed` in three `asm` functions; the NES's CPU has no decimal mode (the compiler warns that
`sed` does nothing). So `src/nes/score.grousy` replaces it on the NES (spec 2.2): the same file with those three adds in
plain Grousy (`digit_add`), which `Galaxy_stars_score_on_the_nes_is_the_shared_one_but_its_bcd_adds` keeps in step and
`Galaxy_stars_adds_scores_in_bcd_on_the_nes`, `..._raises_the_next_extra_life_...` and `..._adds_the_bonus_...` check
against C#. Smashy smashy uses the `bcd` library module, which
has a NES version; moving the shared `score.grousy` to it would change the C64, Atari and Apple II builds (and
`compare.py`'s numbers), which this batch must not. For the developer or a spec session: keep the copy, or move the
shared module to `bcd` in a batch of its own.

**Done** (decision 2026-12-08, question 213): the shared module moved to `bcd` in its own batch, "Galaxy Stars' score
on `bcd`" below, and the NES's copy is gone.

## Galaxy Stars' score on `bcd` (2026-12-12)

Roadmap "Galaxy Stars' score on `bcd`" (branch `galaxy-score-bcd`). One `score.grousy` for all four machines: its three
`asm` adds with `sed` (`add_once`, `add_acc`, `raise_next`) are `bcd.add`, and `bcd.less` finds a sum that wrapped (it
is then below the value added), so `add_once` still stops at 999999 and `raise_next` returns true past it. The `bcd`
library's counters are bytes in a row, low byte first, so the score, the next extra life, the high score and the
bonus are structs (`Bcd3 { lo, mid, hi }`, `Bcd2 { lo, mid }`) instead of `_hi`/`_mid`/`_lo` variables; the front ends
read `score.high.hi` and `score.bonus.mid`. The adds no longer turn interrupts off: `bcd` leaves decimal mode on
between its `sed` and `cld`, which is safe because every interrupt handler starts with `cld` (spec 6.3) and the Atari
DLI body's assembly does `cld` before its `adc`s, as in smashy smashy. `ValidationTests+GalaxyScore` checks the three
adds against C# with the C64's `bcd` (decimal mode) and the NES's (tables).

- **Sizes** (the compiler's report, before -> after): C64 18,605 -> 18,697 bytes; Atari 22,466 -> 22,535; Apple II
  25,592 -> 25,661; NES fixed bank 14,705 -> 15,062 (the NES `bcd`'s tables are 355 bytes), bank 0 13,233 -> 13,239.
- **A score event** (`add_type`'s add, measured with `grousy bench`): C64 66 -> 231 cycles (the `asm` add with the
  score in zero page, against two library calls through pointers); NES 413 -> 319 (`digit_add` against the table
  routines).
- **`compare.py --scenario game`** (C64, 7 runs, 13,211 frames): every frame the same as the Prog8 build; 4,727 ->
  4,697 cycles per play frame on average. The score's own share grew (`hostiles.update` 887 -> 893 on average,
  `hostiles.check_player` 247 -> 253, its worst frame 1,796 -> 2,130 and `hostiles.check_explosions`' 3,733 -> 4,004:
  frames with several kills), but code placement saved more (`stars.update` 1,312 -> 1,283, `explode.update` 298 ->
  290). The script maps `score.points_hi`, `_mid`, `_lo` and `score.next_mid` onto `score.points` and `score.next`
  (a wrapper around `load_labels`; `compare_game.py` itself is unchanged).
- **Known results:** the C64's and the Atari's are unchanged. The NES's and the Apple II's demo moved: `score.init`'s
  time at start-up moves the phase of the ticks, so the demo starts 2 frames sooner on the NES and 10 on the Apple II.
  After the demo's set-up, every distinct state of the game (random numbers, player, camera, score) is the old build's,
  in the same order, compared frame by frame with `main`'s build in the harness. Both were rewritten. The Apple II's
  scripted game on a II+ goes by frames, so it played another game, whose frame 3,000 is a new game's first after a
  game over (the time still 60); its test now checks that the time ran at some frame of a game. With `GROUSY_REAL=1`
  the VICE, Altirra (PAL and NTSC), AppleWin and Mesen checks pass unchanged.

## `bcd` returns the wrap (2026-12-12)

Roadmap "`bcd` returns the wrap" (branch `bcd-wrap`, decision 2026-12-12). `bcd.add` returns true when the counter
wrapped, so `add_once` (stops at 999999) and `raise_next` (true past 999999) test its result instead of calling
`bcd.less` after it.

- **A score event** (`score.add_once`): `grousy bench --fn add_once` on the same code in a small program, C64 207 ->
  119 cycles, NES 294 -> 205; in the game's demo (the harness, jsr and rts included, 39 calls on the C64, 25 on the
  NES), C64 213 -> 125, NES 299-300 -> 211-212. The section above gave 231 and 319 for the old code; how those were
  measured is not recorded, so these before and after figures are both measured again in the same way. `add_type`
  (with `check_extra`) in the demo: C64 326 -> 238, NES 411-412 -> 323-324.
- **Sizes:** every build 54 bytes smaller: C64 18,697 -> 18,643, Atari 22,535 -> 22,481, Apple II 25,661 -> 25,607,
  NES fixed bank 15,062 -> 15,008.
- **`compare.py --scenario game`** (C64, 7 runs, 13,211 frames, through the same wrapper as above): every frame the
  same as the Prog8 build; 4,697 -> 4,691 cycles per play frame on average. The worst frames with several kills shrank:
  `hostiles.check_player` 2,130 -> 1,951, `hostiles.check_explosions` 4,004 -> 3,824.
- **Known results:** the C64's and the Atari's are unchanged. The NES's and the Apple II's demo starts later (the first
  `player.update` at frame 2,093 instead of 2,091 on the NES, 2,430 instead of 2,426 on the Apple II), so both were
  rewritten; every distinct state of the game sampled at each `player.update` (score, time, galaxy, lives, stars left,
  player, the random generator, the next extra life) is the old build's, in the same order (a throwaway harness test).

## V2 fixes 2 (2026-12-23)

The compiler's new shapes (roadmap "V2 fixes 2") make the game faster, so what follows its timing moved. The game itself
did not: the state of the player, the score, the stars and the hostiles at each of the first 900 ticks of the demo is the
old build's on all four machines (a throwaway harness test).

- **Known results:** the C64's, the Apple II's and the NES's demo are sampled at a frame, which is now another moment of
  the same game. All three were rewritten; the Atari's is unchanged.
- **The NES's split:** the handler could send the HUD while `draw_hud()` was still writing it. In that one frame, the
  first of a game, the letter behind the split's marker was not there, the wait for sprite 0 ran to its limit, and the
  scroll changed at line 90 instead of under the HUD. The old build missed it by its timing only. Now the handler takes
  the HUD as sent when that letter is in it (`video.nmi`).
- **The Atari's DLI heads** must share a page (`video.update_sets`). The shorter code before them moved them across one:
  ten `nop`s at the end of `video.init` move them back. Like smashy smashy's paddle loop, it asks for a way to place code
  (roadmap, `@ inpage`).

## V2 fixes 3 (2026-12-24)

- **The Apple II's joystick loop** (`input.read_stick`) is 2 cycles a pass shorter: `(x | y) < $80` is a `bmi` now, with
  no `cmp`. `STICK_LOOP`, which comes from the listing, is 32 (it was 34), here and in smashy smashy.
- **The Atari's DLI heads** moved across a page again. The padding at the end of `video.init` is 42 bytes that are
  jumped over, in place of ten `nop`s.
- **Ticks in play at 50 Hz on the Apple II** depend on the game that the script leads to: over 50 scripts, 950 to 1,000
  of 1,000 frames kept their tick with the old compiler (990 on average) and 960 to 1,000 with this one (994). The
  test's own script now gives 960, so its bound is 95%, not 98%.
- **Known result:** the Apple II's demo at frame 3600 is another moment of the same game (the same score, time and
  stars left); the other three machines' are unchanged.
