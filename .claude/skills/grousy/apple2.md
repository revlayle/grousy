# The Apple II: screens, sprites, timing, controls and sound

What a Grousy program on the Apple II needs beyond the language: the memory it can use, the frame's
cycles, the text, lo-res and hi-res screens, drawing on one page while the other shows, software
sprites, ticks with no frame interrupt, the keyboard and the joystick, the speaker, overlays from a
ProDOS disk, and a whole program at the end. Every example compiles with `--target apple2`.

Where the numbers come from:

- **Per routine:** `grousy bench` and the listing, in the built-in emulator. These are exact for the
  inputs of the example.
- **Per frame:** 65 cycles a line and 262 lines on a 60 Hz machine, checked in AppleWin with the
  program of section 2.
- **Of a whole game:** smashy smashy's Apple II version, in the Grousy repository's
  `examples/smashy-smashy/` (its `gaps.md` has the details). These were measured in the repository's
  test harness, which models the blank, the keyboard and the joystick. They are not from a real
  Apple II.

`grousy run` has no video, speaker or paddles. The keyboard (`$C000`) and the buttons
(`$C061`-`$C063`) read as idle, and the other soft switches are plain RAM with no set value: a loop
that waits for the vertical blank may never end. It has stand-ins for COUT, HOME and the startup
code's ROM calls; `apple2.wait`, `read_key`, `bell` and `put_hex` stop the run. Keep the game's
logic in functions that take their inputs as parameters, and check and measure those in `grousy run`
(section 11). Check the screen in AppleWin, on a IIe and on a II+. The compiler writes a `.system`
file, not a disk: the `grousy-emulators` skill (`../grousy-emulators/applewin.md`) puts it on a ProDOS
boot disk with `apple2-disk.ps1`, and has the commands for both machines, the symbols in AppleWin's
debugger, and a script that saves a screenshot:

```text
pwsh <grousy-emulators>/scripts/apple2-disk.ps1 build/game/game.system game.po
AppleWin-x64.exe -model apple2ee -s7 empty -d1 game.po
AppleWin-x64.exe -model apple2p -s0 languagecard -s7 empty -d1 game.po
```

`<grousy-emulators>` is that skill's folder, beside this one. AppleWin does not
always run at full speed (82% here as a rule, 12 or 13% in some runs), so a script that waits for a
picture takes shots until one matches, not one shot at a set time. Never time a program by the clock
there: count frames or cycles in the program.

## 1. The machine in Grousy

- **Memory.** A system file is loaded at `$2000`, which is hi-res page 1. The default layout runs
  from `$2000` to `$BEFF`, on both hi-res pages. A program that shows hi-res pages needs a build in
  `grousy.json` whose `"memory"` keeps it out of them; the startup code then moves the code into place.

  | Area | Use |
  |---|---|
  | `$0400-$07FF` | text and lo-res page 1 (the holes between the rows belong to slot cards) |
  | `$0800-$1FFF` | 6 KB for the program, if it does not use text page 2 (`$0800-$0BFF`) |
  | `$2000-$3FFF` | hi-res page 1 |
  | `$4000-$5FFF` | hi-res page 2 |
  | `$6000-$BEFF` | about 24 KB for the program |

  With both hi-res pages in use, 30,464 bytes are left for code, data and variables. Measure what
  fits before choosing how to draw (section 6).
- **Zero page** is `$50-$FF`, then `$00-$1F`; the compiler leaves the monitor's and ProDOS's bytes
  alone.
- **Soft switches.** `$C000-$CFFF` is volatile without a keyword. An access changes the display, so
  use `apple2.show_*()` rather than your own writes. The speaker needs a read: `apple2.click()`.
- **Ctrl-Reset** closes the files and quits to ProDOS (`apple2.exit`), whatever the program imports or
  names. A build with `"variants": [ "reset_restarts" ]` in `grousy.json` starts the machine again
  instead, in 33 bytes less (9 when the program calls `apple2.exit` itself): for a program that never
  quits and has no file open when reset is pressed.
- **No interrupts and no timer** without a card. The program counts frames itself (section 7).
- **No sprites, no scrolling.** Everything is drawn by the CPU, so the drawing sets the frame rate.
- **Which machine.** Two ROM bytes tell: `$FBB3` is `$06` on a IIe, IIc or IIgs (`$EA` on a II+), and
  `$FBC0` is then `$00` on a IIc. A II+ shows capitals only: its text must have no lower case.

## 2. The frame's cycles

The video circuits read memory between the CPU's accesses and take no cycles from it, so every
screen mode leaves the CPU the whole frame:

| | Cycles |
|---|---|
| A line | 65 |
| A 60 Hz frame, 262 lines | 17,030 |
| Its picture, 192 lines | 12,480 |
| Its vertical blank, 70 lines | 4,550 |
| A tick, at 50 ticks a second (6 frames for 5 ticks) | 20,436 |

The whole frame is not much for a hi-res screen: `apple2.clear()` takes more than five frames, and
the fast clear of section 5 more than two. So a game redraws only what changed.

This program measures a frame on a IIe or an IIgs (a II+ has no `$C019` bit to read, and the program
would wait forever). It counts a loop's passes while bit 7 of `$C019` is clear, then while it is set:

```grousy
// frame.grousy
import apple2
import text

var rdvbl: u8 @ $C019               // bit 7: 0 in the vertical blank on a IIe, 1 on a IIgs
var digits: [u8; 5]

// Waits for bit 7 of $C019 to go from 1 to 0.
fn edge() {
    while rdvbl < $80 { }
    while rdvbl >= $80 { }
}

// The loop's passes while the bit is 0 (part 0) or 1 (part 1).
fn count(part: u8) -> u16 {
    edge()
    var n: u16 = 0
    if part == 0 {
        while rdvbl < $80 { n += 1 }
    } else {
        while rdvbl < $80 { }
        while rdvbl >= $80 { n += 1 }
    }
    return n
}

fn main() {
    for part in 0..2 {
        var n: u8 = text.dec16(addr(digits), count(part))
        apple2.print(addr(digits), n)
        apple2.put(' ')
    }
}
```

A pass is 17 cycles, and 4 more every 256th, from the listing. On AppleWin's enhanced IIe it prints
`266 733`: a blank of 4,526 cycles and a picture of 12,469, within two passes of the table's 4,550 and
12,480.

## 3. Text

`apple2.print` and `put` go through COUT, the monitor's routine, which handles the cursor, scrolling
and inverse text. For text that changes every frame, write screen memory. The rows are not in order,
so take each row's address from `apple2.TEXT_ROWS`. Strings are already in screen codes
(`$80` to `$FF`: normal text). `& $3F` makes a capital, a digit or a sign inverse.

```grousy
// score.grousy
import apple2
import text

data LABEL = "SCORE"
var digits: [u8; 5]

// Writes n characters at a row and column, without COUT.
fn put_at(row: u8, col: u8, s: ptr u8, n: u8) {
    var p: ptr u8 = (apple2.TEXT_ROWS[row] + col) as ptr u8
    for i in 0..n {
        p[i] = s[i]
    }
}

fn main() {
    apple2.home()
    put_at(0, 0, addr(LABEL), len(LABEL))
    var n: u8 = text.dec16(addr(digits), 12345)
    put_at(0, 6, addr(digits), n)
}
```

```console
$ grousy bench --target apple2 score.grousy --fn put_at
variant       program  put_at bytes   calls     cycles  per call    zp  other
score.grousy      345          33       2        262       131     7      5
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  score.grousy: digits $2159 [u8; 5], put_at.row $0051 u8, put_at.col $0052 u8, put_at.s $0053 ptr u8, put_at.n $0055 u8, put_at.p $0056 ptr u8
```

That is 131 cycles a call for 5 characters, 26 each with the call, and less each in a longer text.
`apple2.print` took about 127 cycles a character (39 characters on one row, timed in AppleWin with
section 2's loop on an enhanced IIe). At the end of the bottom row, COUT also scrolls the whole
screen.

- Never fill text page 1 as one block of 1,024 bytes: the 8 bytes after every third row (the
  screen holes) belong to slot cards, such as the disk controller's. Go row by row.
- `apple2.home()` fills the window with spaces, which are `$A0`: in lo-res, a black block over a gray one.

## 4. Lo-res and mixed screens

Lo-res shows text page 1 as blocks: 40 across and 48 down in 16 colors, or 40 x 40 with four rows of
text under them (`show_mixed`). A byte is two blocks, one above the other. It is the cheap color
screen: its code is small, a whole screen is under 1 KB, and any block can have any color.

```grousy
// lores.grousy
import apple2

// Sets a block: x 0-39, y 0-39 (0-47 without the text), color 0-15. The upper block of a byte is its
// low 4 bits.
fn block(x: u8, y: u8, color: u8) {
    var p: ptr u8 = (apple2.TEXT_ROWS[y >> 1] + x) as ptr u8
    if y & 1 == 0 {
        p[0] = p[0] & $F0 | color
    } else {
        p[0] = p[0] & $0F | color << 4
    }
}

fn main() {
    apple2.home()
    for row in 0..20 {              // rows 20 to 23 stay text
        var p: ptr u8 = apple2.TEXT_ROWS[row] as ptr u8
        for x in 0..40 {
            p[x] = 0                // two black blocks
        }
    }
    apple2.show_lores()
    apple2.show_mixed()
    apple2.show_page1()
    apple2.show_graphics()
    for i in 0..40 {
        block(i, i, i & 15)
    }
}
```

```console
$ grousy bench --target apple2 lores.grousy --fn block
variant       program  block bytes   calls     cycles  per call    zp  other
lores.grousy      262          62      40       3004        75     5      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  lores.grousy: block.x $0054 u8, block.y $0055 u8, block.color $0056 u8, block.p $0057 ptr u8
```

A title screen in lo-res with mixed text needs neither hi-res page. smashy smashy's title does this,
with its code in an overlay in hi-res page 2's memory (section 10).

## 5. Hi-res

**Pixels.** A page is 280 x 192 pixels, 40 bytes a line, 7 pixels a byte. Bit 0 is the **leftmost**
pixel, so a shift left in the byte moves the picture right. Bit 7 is not a pixel: it picks the byte's
colors.

| Pixels on | Bit 7 clear | Bit 7 set |
|---|---|---|
| an even column (0, 2, ...) alone | violet | blue |
| an odd column alone | green | orange |
| two or more side by side | white | white |
| none | black | black |

- **A color needs every second pixel,** so there are 140 color pixels across. Move a colored object 2
  pixels at a time: 1 pixel swaps its colors (blue and orange, or violet and green).
- **A byte has 7 pixels,** an odd number, so the same byte one column to the right also swaps its
  colors. Draw colored tiles 2 bytes wide, at even byte columns only.
- **Bit 7 is shared by a byte's 7 pixels.** Where a blue or orange object is drawn over a byte with
  violet or green pixels, one of them changes color. Keep one palette for most of the screen.

**Lines.** Line `y` starts at `1024 * (y % 8) + 128 * (y / 8 % 8) + 40 * (y / 64)` from the page's
start: the lines are not in order, and there is no multiply at runtime. Use a table. A `data` table of
`ptr u8` is stored as two byte tables, and the page not on show is page 1's address plus 0 or `$2000`:

```grousy
// tile.grousy

const fn line(y: int) -> int {
    return $2000 + 1024 * (y % 8) + 128 * (y / 8 % 8) + 40 * (y / 64)
}
data LINES: [ptr u8; 192] = [line(y) for y in 0..192]   // on page 1; page 2 is $2000 more

var back: u16 = $2000               // what to add for the page not on show: 0 or $2000

// 2 bytes by 14 lines: a white frame, 14 pixels wide.
data BOX: [u8; 28] = [$FF, $FF, $83, $E0, $83, $E0, $83, $E0, $83, $E0, $83, $E0, $83, $E0,
                      $83, $E0, $83, $E0, $83, $E0, $83, $E0, $83, $E0, $83, $E0, $FF, $FF]

// Draws a 2-byte tile at byte column col (0-38, even to keep its colors) from line y.
fn draw_tile(col: u8, y: u8, g: ptr u8) {
    var base: u16 = back + col
    var i: u8 = 0
    for l in y..y + 14 {
        var p: ptr u8 = LINES[l] + base
        p[0] = g[i]
        p[1] = g[i + 1]
        i += 2
    }
}

fn main() {
    for c in 0..10 {
        draw_tile(c << 1, 28, addr(BOX))
    }
}
```

```json
// grousy.json
{ "builds": { "tile": { "target": "apple2", "main": "tile.grousy", "memory": { "program": [ "$0800..=$1FFF", "$6000..=$BEFF" ] } } } }
```

```console
$ grousy bench --target apple2 tile.grousy --fn draw_tile
variant      program  draw_tile bytes   calls     cycles  per call    zp  other
tile.grousy      649          75      10      11530      1153    11      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  tile.grousy: back $0050 u16, draw_tile.col $0053 u8, draw_tile.y $0054 u8, draw_tile.g $0055 ptr u8, draw_tile.base $0057 u16, draw_tile.i $0059 u8, draw_tile.p $005A ptr u8
```

`LINES[l] + base` is worth copying: it is shorter and faster than building the address from a table
of low bytes and one of high bytes (2,565 cycles against 2,863 for a sprite's 14 lines, in smashy
smashy). `apple2.HIRES_ROWS` has each line's offset from the page's start, for a program that does
not need its own table. `apple2.plot(x, y)` is for a few pixels; its cost is in the bench below. For
anything that moves, draw bytes.

**Two pages.** Draw on the page that is not on show, then show it, so nothing is seen half drawn:

```grousy
// flip.grousy
import apple2

var back: u16 = $2000               // page 1 is on show: draw on page 2

// Shows the page just drawn; the other one is drawn on next.
fn flip() {
    if back == 0 {
        apple2.show_page1()
    } else {
        apple2.show_page2()
    }
    back.hi ^= $20
}

fn main() {
    apple2.draw_page = $20
    apple2.clear()
    apple2.draw_page = $40
    apple2.clear()
    apple2.show_hires()
    apple2.show_full()
    apple2.show_page1()
    apple2.show_graphics()          // last: the old contents are never seen
    var x: u16 = 0
    while x < 280 {
        apple2.draw_page = $20 + back.hi
        apple2.plot(x, 100)
        flip()
        apple2.draw_page = $20 + back.hi
        apple2.plot(x, 100)         // the page now off screen needs the pixel too
        x += 1
    }
}
```

```json
// grousy.json
{ "builds": { "flip": { "target": "apple2", "main": "flip.grousy", "memory": { "program": [ "$0800..=$1FFF", "$6000..=$BEFF" ] } } } }
```

```console
$ grousy bench --target apple2 flip.grousy --fn flip
variant      program  flip bytes   calls     cycles  per call    zp  other
flip.grousy     1236          23     280       8400        30     2      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  flip.grousy: back $0051 u16
$ grousy bench --target apple2 flip.grousy --fn apple2.plot
variant      program  apple2.plot bytes   calls     cycles  per call    zp  other
flip.grousy     1236          61     560      46880        83    11      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  flip.grousy: back $0051 u16, apple2.plot.x $0055 u16, apple2.plot.y $0057 u8, apple2.plot.i $0058 u8, apple2.plot.column $0059 u8, apple2.plot.at $005A u16, apple2.plot.p $005C ptr u8
```

- **What stays must be drawn on both pages.** For a tile that changes, draw it on the page not on
  show now, note it in a short list, and draw the list on the other page right after the flip.
- **Remember what is drawn on each page.** Each page is two drawings old when it is drawn on again,
  so keep every object's last place once per page, not once.
- A flip does not wait for the blank. If it comes while the picture is being drawn, that one frame
  shows the old page above and the new one below. Flip in the blank if it shows.

**Whole screens.** No line crosses a 256-byte page, so `lda line,x` is always 4 cycles (`sta line,x`
is always 5). A generator (a `const fn` with `emit`) writes one instruction for each line, with the
line's address in it. A clear, and a band of 16 lines moved 7 pixels to the left:

```grousy
// clear.grousy
import apple2

const fn line(y: int) -> int {
    return $2000 + 1024 * (y % 8) + 128 * (y / 8 % 8) + 40 * (y / 64)
}

// A store for each line; X is the column.
const fn clear_lines(first: int, last: int) {
    for y in first..=last {
        emit { sta line(y),x }
    }
}

// Clears page 1 to black, a column at a time.
asm fn clear_fast() {
    lda #0
    ldx #39
.column:
    clear_lines(0, 191)
    dex
    bmi .done
    jmp .column
.done:
}

const fn move_lines(first: int, last: int) {
    for y in first..=last {
        emit {
            lda line(y) + 1,x
            sta line(y),x
        }
    }
}

// Moves lines 64 to 79 one byte to the left. The last column is then drawn again.
asm fn scroll_band() {
    ldx #0
.column:
    move_lines(64, 79)
    inx
    cpx #39
    bne .column
}

fn main() {
    apple2.clear()
    clear_fast()
    scroll_band()
}
```

```json
// grousy.json
{ "builds": { "clear": { "target": "apple2", "main": "clear.grousy", "memory": { "program": [ "$6000..=$BEFF" ] } } } }
```

```console
$ grousy bench --target apple2 clear.grousy --fn apple2.clear
variant       program  apple2.clear bytes   calls     cycles  per call    zp  other
clear.grousy      847          24       1      90422     90422     2      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  clear.grousy: apple2.clear.p $0051 ptr u8
$ grousy bench --target apple2 clear.grousy --fn clear_fast
variant       program  clear_fast bytes   calls     cycles  per call    zp  other
clear.grousy      847         587       1      38688     38688     0      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  clear.grousy: none
$ grousy bench --target apple2 clear.grousy --fn scroll_band
variant       program  scroll_band bytes   calls     cycles  per call    zp  other
clear.grousy      847         104       1       5896      5896     0      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  clear.grousy: none
```

The fast clear takes less than half of `apple2.clear()`'s time, for about 600 bytes. The band moves
by one byte, which swaps its colors (violet and green, blue and orange: 7 pixels is an odd number),
so it suits a white picture. Move a colored one by 2 bytes at a time. Scrolling costs about 9 cycles
a byte: 160 lines would take more than three frames, so full-screen smooth scrolling is out of reach. Design for still screens, or scroll a small band. A shake needs a trick too: in smashy
smashy the actors jitter up and down instead, and the speaker thumps.

## 6. Software sprites

An object's x is a byte column and a shift of 0 to 6 pixels. Divide by 7 with a table (there is no
divide operator at runtime). An image shifted by up to 6 pixels needs one more byte a line than the
image itself. Three ways to draw the same 14 x 8 image at any of the 7 shifts, 3 bytes a line:

```grousy
// sprite.grousy

const fn line(y: int) -> int {
    return $2000 + 1024 * (y % 8) + 128 * (y / 8 % 8) + 40 * (y / 64)
}
data LINES: [ptr u8; 192] = [line(y) for y in 0..192]

// 14 pixels by 8 lines, the leftmost pixel in bit 13. Its pixels are in pairs, so it is white.
const HEIGHT = 8
data SHIP: [u16; HEIGHT] = [
    0b00000011000000, 0b00001111110000, 0b00111111111100, 0b11110011001111,
    0b11111111111111, 0b00110011001100, 0b11000000000011, 0b00110000001100,
]

// Line r as the screen has it: bit 0 is the leftmost pixel.
const fn mirrored(r: int) -> int {
    var m = 0
    for x in 0..14 {
        if (SHIP[r] >> (13 - x)) & 1 != 0 {
            m = m | (1 << x)
        }
    }
    return m
}

var dst: ptr u8 @ zp                // this line's first byte
var back: u16                       // 0, or $2000 to draw on page 2

// ---- 1. pre-shifted, XOR: 24 bytes a shift ----
const fn shifted(i: int) -> int {
    return (mirrored(i % 24 / 3) << (i / 24)) >> (7 * (i % 3)) & 127
}
data PRE: [u8; 7 * 24] = [shifted(i) for i in 0..7 * 24]
data PRE_AT: [u8; 7] = [s * 24 for s in 0..7]

fn draw_xor(col: u8, shift: u8, y: u8) {
    var base: u16 = back + col
    var i: u8 = PRE_AT[shift]
    for l in y..y + HEIGHT {
        dst = LINES[l] + base
        dst[0] = dst[0] ^ PRE[i]
        dst[1] = dst[1] ^ PRE[i + 1]
        dst[2] = dst[2] ^ PRE[i + 2]
        i += 3
    }
}

// ---- 2. pre-shifted, with masks: 48 bytes a shift ----
const fn spread(b: int) -> int {
    return (b | b << 1 | b >> 1) & 127
}
data KEEP: [u8; 7 * 24] = [255 - spread(shifted(i)) for i in 0..7 * 24]

fn draw_masked(col: u8, shift: u8, y: u8) {
    var base: u16 = back + col
    var i: u8 = PRE_AT[shift]
    for l in y..y + HEIGHT {
        dst = LINES[l] + base
        dst[0] = dst[0] & KEEP[i] | PRE[i]
        dst[1] = dst[1] & KEEP[i + 1] | PRE[i + 1]
        dst[2] = dst[2] & KEEP[i + 2] | PRE[i + 2]
        i += 3
    }
}

// ---- 3. stored once (16 bytes), shifted and masked through tables that all images share ----
data LEFT: [u8; HEIGHT] = [mirrored(r) & 127 for r in 0..HEIGHT]
data RIGHT: [u8; HEIGHT] = [mirrored(r) >> 7 for r in 0..HEIGHT]
// 128 bytes a shift: what stays in the byte, and what moves into the next one.
data STAYS: [u8; _] = [((i & 127) << (i >> 7)) & 127 for i in 0..7 * 128]
data MOVES: [u8; _] = [(i & 127) >> (7 - (i >> 7)) for i in 0..7 * 128]
// A byte's pixels and their neighbors, and the neighbors alone: (p | OPAQUE[b]) ^ FLIP[b] clears the
// neighbors and sets the pixels.
data OPAQUE: [u8; 128] = [spread(b) for b in 0..128]
data FLIP: [u8; 128] = [spread(b) ^ b for b in 0..128]

// The byte comes in X, which its tables are read with, since dst[k] needs Y.
inline fn put0(b: u8 using X) { dst[0] = (dst[0] | OPAQUE[b]) ^ FLIP[b] }
inline fn put1(b: u8 using X) { dst[1] = (dst[1] | OPAQUE[b]) ^ FLIP[b] }
inline fn put2(b: u8 using X) { dst[2] = (dst[2] | OPAQUE[b]) ^ FLIP[b] }

fn draw_shifted(col: u8, shift: u8, y: u8) {
    var base: u16 = back + col
    var s: u16 = shift as u16 << 7
    var stay: ptr u8 = addr(STAYS) + s
    var move: ptr u8 = addr(MOVES) + s
    var l: u8 = y
    for i in 0..HEIGHT {
        dst = LINES[l] + base
        var a: u8 = LEFT[i]
        var b: u8 = RIGHT[i]
        put0(stay[a])
        put1(move[a] | stay[b])
        put2(move[b])
        l += 1
    }
}

fn main() {
    for s in 0..7 {
        draw_xor(10, s, 50)
        draw_xor(10, s, 50)         // the same again: erased
        draw_masked(20, s, 50)
        draw_shifted(20, s, 100)
    }
}
```

```json
// grousy.json
{ "builds": { "sprite": { "target": "apple2", "main": "sprite.grousy", "memory": { "program": [ "$0800..=$1FFF", "$6000..=$BEFF" ] } } } }
```

```console
$ grousy bench --target apple2 sprite.grousy --fn draw_xor
variant        program  draw_xor bytes   calls     cycles  per call    zp  other
sprite.grousy     3388         104      14      13844       988    10      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  sprite.grousy: dst $0050 ptr u8, back $0052 u16, draw_xor.col $0055 u8, draw_xor.shift $0056 u8, draw_xor.y $0057 u8, draw_xor.base $0058 u16, draw_xor.i $005A u8
$ grousy bench --target apple2 sprite.grousy --fn draw_masked
variant        program  draw_masked bytes   calls     cycles  per call    zp  other
sprite.grousy     3388         121       7       8261      1180    10      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  sprite.grousy: dst $0050 ptr u8, back $0052 u16, draw_masked.col $0055 u8, draw_masked.shift $0056 u8, draw_masked.y $0057 u8, draw_masked.base $0058 u16, draw_masked.i $005A u8
$ grousy bench --target apple2 sprite.grousy --fn draw_shifted
variant        program  draw_shifted bytes   calls     cycles  per call    zp  other
sprite.grousy     3388         150       7       9748      1392    19      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  sprite.grousy: dst $0050 ptr u8, back $0052 u16, draw_shifted.col $0055 u8, draw_shifted.shift $0056 u8, draw_shifted.y $0057 u8, draw_shifted.base $0058 u16, draw_shifted.s $005A u16, draw_shifted.stay $005C ptr u8, draw_shifted.move $005E ptr u8, draw_shifted.l $0060 u8, draw_shifted.i $0061 u8, draw_shifted.a $0062 u8, draw_shifted.b $0063 u8
```

| Method | Cycles | Bytes for each image | Shared tables |
|---|---|---|---|
| pre-shifted, XOR | 988 | 168 | none |
| pre-shifted, with masks | 1,180 | 336 | none |
| stored once, shifted through tables | 1,392 | 16 | 2,048 |

- **XOR** is the smallest code and erases itself: draw it again at the old place. Over a background
  the colors mix, so it suits a black background. Erase an object with the place and shift it was drawn with.
- **Masks** give the object a black edge one pixel wide to its left and right, which keeps it readable
  over tiles. `spread()` works along a line, so there is no edge above or below, and the edge stops at
  the end of a byte. The last two methods draw exactly the same pixels (checked on all 7 shifts).
- **Shifting through tables** costs about 18% more time than pre-shifted masks here, and 16 bytes an
  image instead of 336. With these sizes it takes less memory from the 7th image on. smashy smashy
  has 31 images of 28 bytes; pre-shifted with masks they did not fit at all.
- **`inline fn ... (b: u8 using X)`** keeps the byte in X for both tables. Written as plain
  statements, the loop counter takes X, and every table read loads Y again (about 240 cycles more for
  smashy smashy's 14-line sprite). Its `draw_lines`, the same method for 14 lines, takes 2,326 cycles in
  Grousy and 2,254 in assembly, so plain Grousy is enough.
- **None of the three changes bit 7.** The image's pixels are in pairs, so they are white in either
  palette. For a blue or orange image, set bit 7 in the bytes that have pixels: in the third method, add
  `$80` to each entry of `OPAQUE` whose byte has pixels, as smashy smashy does; with stored masks,
  add it to those bytes of `PRE`. XOR would flip the bit, not set it.

**Erasing.** Three ways:

| Method | Cost |
|---|---|
| XOR it again | a second draw |
| Save what was under it | a buffer for each object on each page (616 bytes for smashy smashy's 8) |
| Draw the background again from the map | no buffer; a fast path for empty tiles keeps it cheap |

smashy smashy draws the tiles again: 1,417 cycles an object on average, against about 2,800 to draw
one. Erase all the objects first, then draw them all, the player last so it is in front.

**A frame's budget.** smashy smashy redraws 6 actors and up to 2 popups in 22,894 cycles on average
(32,426 at most): more than a tick. Its logic takes about 9,000. So its logic runs 50 times a second
and it draws about every second tick (section 7). Work out your own game's numbers the same way before you choose how many
objects it has.

## 7. Ticks without an interrupt

On a IIe and a IIgs, bit 7 of `$C019` shows the vertical blank: 0 in the blank on a IIe, 1 on a IIgs.
It goes from 1 to 0 once a frame on both, so count that change, whichever end of the blank it is. A
II+ has no such bit, and a IIc shows it only with its interrupts on: there, wait for a set time.

- **Poll often.** A frame can be missed when nothing reads the bit for a whole blank, 4,550 cycles. Call `poll()` in waits, before each object, and between the steps of long work.
  This is the main trap: smashy smashy ran at 44 ticks a second, not 50, until its shared logic
  polled too. Measure the longest time between two polls. The compiler cannot check it, and a gap
  found in one level may be longer in another.
- **Ticks owed.** Count ticks and run one whenever one is owed, at most 3, so a long drawing borrows
  from the next ticks.
- **Skip the drawing, never the logic.** When the next tick is already due, do not draw, but at most
  twice in a row, so that the screen always moves. The game then keeps its speed, whatever is on
  screen.
- **The speed.** Leaving out every sixth frame gives 50 ticks a second on a 60 Hz machine, the speed
  of a PAL C64 or Atari. A 50 Hz machine must not leave any out, or it runs at 41.7.
- **50 Hz on a IIe.** Time one frame at the start, as `init()` below does: 18,787 cycles after a blank
  starts, a 60 Hz frame (17,030) is over and the next blank shows, but a 50 Hz one (20,280) is not.
  A IIgs's faster CPU can look like 50 Hz to a loop that counts cycles, so tell it apart first: the ROM
  routine at `$FE1F`, called with the carry set, clears it on a IIgs only. A IIgs keeps the 60 Hz rule
  here, so a 50 Hz one runs at 41.7. An accelerator card in a IIe can fool the timing too. smashy smashy
  does the same. AppleWin's `-50hz` and `-60hz` gave the right answer on a IIe. A IIgs was only
  simulated in the test harness.

```grousy
// pace.grousy
import apple2

var rdvbl: u8 @ $C019               // bit 7: 0 in the vertical blank on a IIe, 1 on a IIgs
var rom_id: u8 @ $FBB3              // $06: a IIe, IIc or IIgs
var rom_id2: u8 @ $FBC0             // $00: a IIc
fn not_a_gs(true using carry) -> bool using carry @ $FE1F

const MAX_OWED = 3
const MAX_SKIP = 2
// With no bit to read: apple2.wait(DELAY) is 16,682 cycles, for a tick of 20,436 with about 3,800
// of work (section 11's game with its joystick centered). Set it for your program's tick.
// One long wait cannot count a seed's passes: see section 8 before you use one.
const DELAY = 79
const FRAME = 84                    // apple2.wait(84): 18,787 cycles, between a 60 Hz and a 50 Hz frame

var has_vbl: bool
var hz50: bool                      // a 50 Hz IIe: a tick every frame
var was: u8
var sixth: u8
var owed: u8
var skipped: u8

fn init() {
    has_vbl = rom_id == $06 && rom_id2 != $00
    if has_vbl && not_a_gs() {
        while rdvbl < $80 { }       // until a blank starts
        while rdvbl >= $80 { }
        apple2.wait(FRAME)
        hz50 = rdvbl >= $80         // not in the next blank yet
    }
}

// Counts a frame when the bit goes from 1 to 0.
fn poll() {
    if !has_vbl {
        return
    }
    var now: u8 = rdvbl & $80
    if now == was {
        return
    }
    was = now
    if now != 0 {
        return
    }
    if !hz50 {
        sixth += 1
        if sixth == 6 {
            sixth = 0
            return                  // 60 frames, 50 ticks: leave this out for 60 ticks a second
        }
    }
    if owed < MAX_OWED {
        owed += 1
    }
}

fn wait_tick() {
    if !has_vbl {
        apple2.wait(DELAY)
        return
    }
    poll()
    while owed == 0 {
        poll()
    }
    owed -= 1
}

// Whether to draw this tick: not when the next one is already due, but never skipped more than
// MAX_SKIP times in a row.
fn time_to_draw() -> bool {
    poll()
    if owed != 0 && skipped < MAX_SKIP {
        skipped += 1
        return false
    }
    skipped = 0
    return true
}
```

**On a II+, a fixed delay is right only while every tick takes about the same time.** When the work
varies, estimate it: give each part a cost in units (the logic, the joystick, each object drawn), add
them up as the parts run, and wait out the rest of the tick. Four rules from smashy smashy, whose
first version ran at 44 ticks a second on a II+:

1. Count everything, the joystick too. Reading it took about 1,750 cycles a tick, a twelfth of one.
2. Carry the time over to the next tick when a drawing takes longer than one, and let at least a whole
   drawing be carried. With a lower limit the time over it is lost, and the game slows down instead of
   drawing less often.
3. Check that the sum cannot pass 255 if it is a `u8`.
4. Measure the speed with a joystick attached, since a II+ needs one (section 8).

Its estimates keep the game within about 6% of 50 ticks a second in the runs measured (49.0 to 51.3
now, and up to 52.8 in an earlier build, without pauses). Use a unit of a few hundred cycles, with
`apple2.wait` in a loop as the delay.
`apple2.wait(t)` takes `(26 + 27 t + 5 t t) / 2` cycles.

## 8. The keyboard, the buttons and the joystick

- **Keys.** `apple2.key()` takes a waiting key (bit 7 set), or returns 0. It sees presses, not holds.
  On a IIe or later, bit 7 of `$C010` says a key is down now, and `$C000` keeps its code after the
  key was taken. A read of `$C010` takes the waiting key, so read `$C000` first.
- **An action held with a direction: use the Apple keys.** Open Apple and Solid Apple are the
  joystick's buttons 0 and 1 (`$C061`, `$C062`), read apart from the keyboard. They can be held with
  any key, whichever is pressed first, and let go at any time. In AppleWin they are Left Alt and Right
  Alt. Name them on the title or the help page, since a player cannot guess them. A II+ has neither
  key, but it needs a joystick anyway (below), which has the buttons.
- **The space bar cannot be that action,** nor can any other key. The keyboard gives only the last key
  pressed and whether any key is down. So the space bar hides an arrow that is still held, and an
  arrow pressed while the space bar is held hides the space bar, which ends a jump early. When
  either is let go while the other stays down, nothing changes. Code can guess some of this but not
  all of it: smashy smashy tried, its jumps still went wrong, and it took the space bar out.
- **A key pressed twice** has the same problem: with an arrow kept down, a second Esc is not seen as a
  new press, so it does not end a pause until the arrow is let go or another key is pressed. smashy
  smashy accepts this, since a key repeat could otherwise end the pause. AppleWin keeps Alt+Esc from
  Windows, unless it was started with `-no-hook-system-key`.
- **A II+ shows no held key** and has no up or down arrow. A game that needs holds needs a joystick
  there.
- **The joystick** is two timers. A read of `$C070` starts them, and bit 7 of `$C064` (x) and `$C065`
  (y) stays set for about 11 cycles a count (0 to 255, about 128 at the center). Time both axes in
  one loop, and stop at the far limit. Timing them one after the other, as the monitor's PREAD does,
  can cost twice as much, and the second axis must wait until its timer has stopped before a new
  start.
- **With no joystick** the timers never stop, which reads as far right and down. Look once at the
  start: if the stick is not near its center, do not read it again.

```grousy
// controls.grousy
import apple2

const UP: u8 = 1
const DOWN: u8 = 2
const LEFT: u8 = 4
const RIGHT: u8 = 8
const FIRE: u8 = 16

var key_down: u8 @ $C010            // bit 7: a key is down (IIe or later); an access takes the key
var button: [u8; 2] @ $C061         // bit 7: button 0 (Open Apple) or 1 (Solid Apple) is down
var ptrig: u8 @ $C070               // an access starts the timers
var paddle: [u8; 2] @ $C064         // bit 7: the x or the y timer is still running
var rom_id: u8 @ $FBB3

const LOOP = 34                     // cycles a pass of read_stick's loop: check it in your listing
const LOW: u8 = 64 * 11 / LOOP      // passes: left or up below 64, right or down above 192
const HIGH: u8 = 192 * 11 / LOOP

var has_stick: bool
var shows_held: bool

fn init() {
    has_stick = read_stick() == 0
    shows_held = rom_id == $06
}

// The joystick's directions.
fn read_stick() -> u8 {
    var j: u8 = LEFT | UP
    _ = ptrig                       // the read starts the timers
    for n in 0..HIGH {
        var x: u8 = paddle[0]
        var y: u8 = paddle[1]
        if (x | y) < $80 {
            return j
        }
        if n == LOW {
            if x >= $80 { j &= ~LEFT }
            if y >= $80 { j &= ~UP }
        }
    }
    if paddle[0] >= $80 { j |= RIGHT }
    if paddle[1] >= $80 { j |= DOWN }
    return j
}

// What is held now, 1 = pressed. A key pressed and let go between two calls counts once.
fn read() -> u8 {
    var j: u8 = 0
    if has_stick { j = read_stick() }
    if button[0] >= $80 || button[1] >= $80 { j |= FIRE }
    var k: u8 = apple2.kbd          // before key_down, which takes the key
    var down: u8 = key_down
    if k >= $80 || shows_held && down >= $80 {
        match k & $7F {
            $08 => j |= LEFT
            $15 => j |= RIGHT
            $0B => j |= UP
            $0A => j |= DOWN
            _ => { }
        }
    }
    return j
}
```

The compiler keeps no promise about the loop's length, so check it in the listing whenever the code
changes: `LOOP` sets where left and right begin. In
smashy smashy a read took 1,450 to 2,200 cycles in the harness, about 1,750 on average. It takes
longer the further right or down the stick is.

**A random seed.** The Apple II has no timer and no random register. Count the passes of the wait for
the player's press of fire, in a `u16`, and stop when a button goes down. Do not stop at a key if keys
do not start the game: one pressed before fire in the same tick would hide the time of fire's press.
Counting only the ticks gives few seeds (256 with a `u8`), and a count that goes on to the end of the
tick gives every press in one tick the same seed. Count in the waits on every machine, with a vertical
blank or without. `pace.grousy`'s II+ delay is one call, `apple2.wait(DELAY)`, with no passes to count in: presses in one tick would share a seed.
Replace it with a loop of short waits that calls `count_wait()` in each pass, and measure the loop's
length again. In smashy smashy a pass with `apple2.wait(8)` is about 317 cycles. A press in the
tick's work, outside the waits, is still not told apart from others in the same work. A game that
must repeat a run sets its own seed instead.

```grousy
// seed.grousy
import random

var button: [u8; 2] @ $C061
var waited: u16

// Call it in each pass of every wait, on the title too.
inline fn count_wait() {
    if (button[0] | button[1]) < $80 {
        waited += 1
    }
}

fn main() {
    for _ in 0..200 {
        count_wait()
    }
    random.seed(waited)
}
```

## 9. Sound

The speaker has one bit: reading `$C030` moves its cone, so every sound is a timed loop, and **the CPU
does nothing else while it plays**. `apple2.click()` is one move. `apple2.tone(half, count)` makes
`count` clicks, each `5 * half + 11` cycles apart (a `half` of 0 means 256). The note's frequency is
about `1,020,000 / (2 * (5 * half + 11))`.

```grousy
// sound.grousy
import apple2

// A rising effect in 8 ticks of about 1,500 cycles each.
data HALF: [u8; 8] = [148, 120, 98, 80, 66, 54, 44, 36]
data CLICKS: [u8; 8] = [2, 2, 3, 4, 4, 5, 7, 8]

var step: u8 = 255                  // 255: silent

fn zap() {
    step = 0
}

// Once a tick: one short burst, so the game goes on between them.
fn sound_tick() {
    if step < len(HALF) {
        apple2.tone(HALF[step], CLICKS[step])
        step += 1
    }
}

fn main() {
    zap()
    for _ in 0..8 {
        sound_tick()
    }
}
```

```console
$ grousy bench --target apple2 sound.grousy --fn sound_tick
variant       program  sound_tick bytes   calls     cycles  per call    zp  other
sound.grousy      156          23       8      12169      1521     1      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  sound.grousy: step $0050 u8
```

- **Play a burst a tick,** not the whole effect at once, and count its time in the tick's budget and
  in the II+'s estimate. Keep it shorter than the time between two polls (section 7).
- **Choose high notes.** A burst of 1,500 cycles is too short for a low note: smashy smashy plays the
  C64's effects two octaves up.
- **Noise** is clicks with uneven delays, for example from bytes of the ROM. If each burst starts at
  the same byte, they are all the same clicks: keep a position that moves on from burst to burst.
- Only a read moves the speaker reliably, so use the library's routines or `bit $C030` in `asm`. None of these sounds was listened to for this page: listen to yours in AppleWin (without
  `-m`).

## 10. Overlays from the disk

Two hi-res pages use 16 KB, so an Apple II game often runs out of room first. A title, a menu or a
level's data can be an overlay: the compiler writes it as a `.bin` file, and `io.load_bin` loads it
from the program's folder.

```grousy
// level1.grousy
var started: u8

fn start() {
    started += 1
}
```

```grousy
// overlays.grousy
import apple2
import io
import level1 @ levels

data NAME = "LEVEL1.BIN"
data FAILED = "INSERT THE DISK\n"

fn main() {
    io.set_prefix()                     // an empty prefix becomes the program's folder
    while io.load_bin(addr(NAME), len(NAME)) {
        apple2.print(addr(FAILED), len(FAILED))
        var _k: u8 = apple2.read_key()
    }
    level1.start()
}
```

```json
// grousy.json
{ "builds": { "overlays": { "target": "apple2", "main": "overlays.grousy", "memory": { "program": [ "$0800..=$1FFF", "$6000..=$BEFF" ], "overlays": { "levels": "$4000..=$5FFF" } } } } }
```

```console
$ grousy run --target apple2 overlays.grousy --dump level1.started
Main returned: 15496 cycles (2033 in main)
A=$00 X=$00 Y=$0A SP=$FF PC=$086E
level1.started $4004 u8 = 1 ($01)
```

- **On the disk,** the overlay is a BIN file with its load address: `pwsh <grousy-emulators>/scripts/apple2-disk.ps1
  build/game/game.system game.po 'build/game/level1.bin@$4000'` (`apple2-disk.ps1` is in the `grousy-emulators` skill) (in single quotes: `$4000` is a variable in PowerShell).
- **Hi-res page 2 can be the overlay area,** as here, while the program shows page 1, lo-res or text.
  Drawing on page 2 destroys the overlay, so load it again before the next call into it. Its global
  variables are in its file, so each load sets them to their initial values. Keep what must survive in
  another module.
- **`io` needs a 1 KB file buffer** on a page boundary, besides its code. If that is too much, make
  the OPEN, READ and CLOSE calls with `apple2.mli`, as smashy smashy's `title.grousy` does. Its buffer is
  the last 1 KB of page 2, beyond the end of the overlay area. It must stay free until the file is
  closed.
- **Handle a failed load.** The disk may be out of the drive: show a message and try again, as above.

## 11. A whole program: a ship moved by the keys or the joystick

The pattern of `sprite.md`, on the Apple II: the logic in a module, checked in `grousy run`, then the
program with the hardware. It uses `pace.grousy` and `controls.grousy` from sections 7 and 8.

```grousy
// ship.grousy
import controls

const MAX_X: u8 = 132               // in steps of 2 pixels: 0 to 264, the 3 bytes stay on the line
const MAX_Y: u8 = 184

var x: u8 = 66
var y: u8 = 92
var shots: u8

// One tick of movement from the bits of controls.read().
fn move(j: u8) {
    if j & controls.LEFT != 0 && x > 0 { x -= 1 }
    if j & controls.RIGHT != 0 && x < MAX_X { x += 1 }
    if j & controls.UP != 0 && y > 0 { y -= 1 }
    if j & controls.DOWN != 0 && y < MAX_Y { y += 1 }
    if j & controls.FIRE != 0 { shots += 1 }
}
```

```grousy
// check.grousy
import controls
import ship

var after_right: u8
var after_up_left: u8

fn main() {
    for _ in 0..100 { ship.move(controls.RIGHT) }
    after_right = ship.x
    for _ in 0..100 { ship.move(controls.UP | controls.LEFT) }
    after_up_left = ship.y
    ship.move(controls.FIRE)
}
```

```console
$ grousy run --target apple2 check.grousy --dump after_right --dump after_up_left --dump ship.x --dump ship.shots
Main returned: 15907 cycles (15807 in main)
A=$10 X=$5A Y=$FF SP=$FF PC=$2044
after_right $0053 u8 = 132 ($84)
after_up_left $0054 u8 = 0 ($00)
ship.x $0050 u8 = 32 ($20)
ship.shots $0052 u8 = 1 ($01)
```

x stops at 132, y goes from 92 to the top, 0, and x moves left 100, from 132 to 32. The last call
pressed the button.

The program draws the ship with XOR on the page off screen. It remembers the ship's place on each
page and erases it there first:

```grousy
// game.grousy
import apple2
import controls
import pace
import ship

const fn line(y: int) -> int {
    return $2000 + 1024 * (y % 8) + 128 * (y / 8 % 8) + 40 * (y / 64)
}
data LINES: [ptr u8; 192] = [line(y) for y in 0..192]

const HEIGHT = 8
data SHIP: [u16; HEIGHT] = [
    0b00000011000000, 0b00001111110000, 0b00111111111100, 0b11110011001111,
    0b11111111111111, 0b00110011001100, 0b11000000000011, 0b00110000001100,
]
const fn mirrored(r: int) -> int {
    var m = 0
    for x in 0..14 {
        if (SHIP[r] >> (13 - x)) & 1 != 0 {
            m = m | (1 << x)
        }
    }
    return m
}
const fn shifted(i: int) -> int {
    return (mirrored(i % 24 / 3) << (i / 24)) >> (7 * (i % 3)) & 127
}
data PRE: [u8; 7 * 24] = [shifted(i) for i in 0..7 * 24]
// For x in steps of 2 pixels: the byte column, and where its shift starts in PRE.
data COLUMN: [u8; ship.MAX_X + 1] = [2 * x / 7 for x in 0..ship.MAX_X + 1]
data PRE_AT: [u8; ship.MAX_X + 1] = [2 * x % 7 * 24 for x in 0..ship.MAX_X + 1]

var back: u16 = $2000               // $2000: page 2 is off screen; 0: page 1 is
var dst: ptr u8 @ zp
// Where the ship is on each page (0: page 1, 1: page 2).
var drawn: [bool; 2]
var drawn_x: [u8; 2]
var drawn_y: [u8; 2]

// XORs the ship on the page off screen: draws it, or erases it if it is there.
fn draw(x: u8, y: u8) {
    var base: u16 = back + COLUMN[x]
    var i: u8 = PRE_AT[x]
    for l in y..y + HEIGHT {
        dst = LINES[l] + base
        dst[0] = dst[0] ^ PRE[i]
        dst[1] = dst[1] ^ PRE[i + 1]
        dst[2] = dst[2] ^ PRE[i + 2]
        i += 3
    }
}

fn show() {
    var page: u8 = 0
    if back != 0 { page = 1 }
    if drawn[page] { draw(drawn_x[page], drawn_y[page]) }
    draw(ship.x, ship.y)
    drawn[page] = true
    drawn_x[page] = ship.x
    drawn_y[page] = ship.y
    if page == 0 { apple2.show_page1() } else { apple2.show_page2() }
    back.hi ^= $20
}

fn main() {
    pace.init()
    controls.init()
    apple2.draw_page = $20
    apple2.clear()
    apple2.draw_page = $40
    apple2.clear()
    apple2.show_hires()
    apple2.show_full()
    apple2.show_page1()
    apple2.show_graphics()
    while true {
        pace.wait_tick()
        var before: u8 = ship.shots
        ship.move(controls.read())
        if pace.time_to_draw() { show() }
        if ship.shots != before { apple2.tone(40, 4) }
    }
}
```

```json
// grousy.json
{ "builds": { "game": { "target": "apple2", "main": "game.grousy", "memory": { "program": [ "$0800..=$1FFF", "$6000..=$BEFF" ] } } } }
```

```console
$ grousy --target apple2 game.grousy
Wrote build/game/game.system
Code and data: $0800-$0EC0 (1729 bytes)
System file: 1729 bytes, loaded at $2000-$26C0; the startup code copies 1 area into place: $2000 to $0800, 1729 bytes
Variables after the program: 6 bytes, up to $0F05, from $0F00, placed so that indexed reads do not cross a page: drawn $0F00, drawn_x $0F02, drawn_y $0F04
Program areas:
  $0800-$1FFF: 1798 of 6144 bytes used
  $6000-$BEFF: 0 of 24320 bytes used
Loops whose branch back crosses a page (a cycle more on each pass):
  controls.read_stick, controls.grousy:32: $0B13 to $0AE7
Zero page:
$50  1  apple2.draw_page
$51  1  controls.has_stick
$52  1  controls.shows_held
$53  1  pace.has_vbl
$54  1  pace.hz50
$55  1  pace.was
$56  1  pace.sixth
$57  1  pace.owed
$58  1  pace.skipped
$59  1  ship.x
$5A  1  ship.y
$5B  1  ship.shots
$5C  2  back
$5E  2  dst
$60  1  main.before
$61  2  apple2.clear.p
$61  1  apple2.tone.h
$61  1  controls.read.j
$61  1  pace.poll.now
$61  1  ship.move.j
$61  1  show.page
$62  1  controls.read.k
$62  1  draw.x
$63  1  controls.read.down
$63  1  draw.y
$64  1  controls.read_stick.j
$64  2  draw.base
$65  1  controls.read_stick.x
$66  1  controls.read_stick.y
$66  1  draw.i
$67  1  draw._t1
```

- The report names `read_stick`'s loop: here its branch back crosses a page, so a pass takes a cycle more than `LOOP`
  says. Move the function, for instance to another place in its file, or count the cycle in `LOOP`.
- In `grousy run` this program stops at `apple2.wait`, a ROM routine with no stand-in, or waits forever
  for a blank. Run it in AppleWin.
- Use the arrow keys on a IIe, or a joystick on either machine. An Apple key or a joystick button
  clicks the speaker.
- In the test harness, on a IIe, a tick took 20,436 cycles, exactly 50 a second, and every tick was
  drawn. At 50 Hz a tick was a frame, 20,280 cycles. The work of a tick was about 2,300 cycles with
  the keys and 3,800 with a joystick at its center.
- On a II+ the delay decides the speed, about 48 to 54 ticks a second here with `DELAY = 79`,
  since reading the joystick takes a different time at each position:

  | Joystick on a II+ | Cycles a tick | Ticks a second |
  |---|---|---|
  | centered | 20,441 | 50 |
  | left, or up | 20,437, 20,422 | 50 |
  | right, or down, also with another direction | 21,148 to 21,197 | 48 |
  | left and up together: both timers stop early | 19,009 | 54 |
  | not connected, so not read | 18,969 | 54 |

  With the first value tried for `DELAY` (84, from a guess of 1,600 cycles of work), a tick took 22,534 cycles with
  the joystick at its center, 10% too long. Measure the work, with the joystick connected.
- `drawn` is per page. With one place for both pages, the ship would leave copies of itself behind.
