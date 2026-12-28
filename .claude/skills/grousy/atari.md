# The Atari 8-bit: screens, interrupts, players and sound

What a Grousy program on the Atari 8-bit needs beyond the language: where the cycles go, display
lists, display-list interrupts (DLIs), player-missile graphics, scrolling, the vertical blank, PAL
and NTSC, POKEY, and a whole program at the end. Every example compiles with `--target atari`.

Where the numbers come from:

- **Per routine:** `grousy bench` and the listing, in the built-in emulator. These are exact.
- **Per frame:** measured in Altirra 4.40 with AltirraOS, on an 800 (PAL, 48 KB) and an 800XL (NTSC,
  64 KB), with the counting loop of section 2. These are about ±20 cycles.
- **Per scan line:** from the Altirra Hardware Reference Manual. Section 2 says which.

`grousy run` has no ANTIC, GTIA, POKEY or PIA: their registers are plain RAM. A loop that waits for
`VCOUNT` never ends, a write to `WSYNC` does not wait, and no DLI or vertical blank comes. Keep the
game's logic in functions that take their inputs as parameters, and check and measure those in
`grousy run` (`sprite.md` shows the pattern; section 10 does it for the Atari). Check the screen in
Altirra:

```text
Altirra64.exe /hardware:800 /memsize:48K /pal /kernel:default /nobasic /run game.xex
Altirra64.exe /hardware:800xl /memsize:64K /ntsc /kernel:default /nobasic /run game.xex
```

The `grousy-emulators` skill (`../grousy-emulators/altirra.md`) has the labels in Altirra's debugger, the
`H:` device, and a script that saves a screenshot after some seconds.

## 1. The machine in Grousy

- Code starts at `$2000`, variables go up to `$BC1F` (below the OS's screen), and zero page is
  `$80-$FF`.
- The chips are structs in `import atari`. You write to `atari.gtia`, `atari.pokey`, `atari.antic`
  and `atari.pia`. You read from `atari.gtia_in`, `atari.pokey_in`, `atari.antic` and `atari.pia`
  (some addresses mean one thing when written and another when read).
- The OS's vertical blank copies its shadow registers to the chips every frame. Write the shadows
  (`atari.sdmctl`, `atari.sdlst`, `atari.color`, `atari.pcolr`, `atari.gprior`, `atari.chbas`), not
  the chips, unless you write the chip from a DLI or the OS's frame work is turned off (section 7).
- These have no shadow, so write the chip: `atari.antic.pmbase`, `atari.gtia.gractl`,
  `atari.gtia.hposp`, `atari.gtia.sizep`, `atari.antic.hscrol`, `atari.antic.vscrol` and all of
  POKEY.
- A screen, a character set or player-missile memory is a `noinit var` with `@ align(n)`: the
  compiler places it, and the report shows the padding the alignment cost.

## 2. The frame's cycles

A scan line is 114 CPU cycles. A PAL frame has 312 lines (35,568 cycles), an NTSC frame 262
(29,868). ANTIC takes cycles from the CPU for memory refresh (9 a line), the display list, the
screen's bytes and the players. What the program has left with a full screen of each ANTIC mode
(24 blank lines, then rows down to line 223, mode 3's 19 rows to line 213; `sdmctl = $22`,
normal width), measured in Altirra with the OS's deferred VBI installed (`set_vbi`):

| Mode | What it shows (OS mode) | Bytes a row | Lines a row | Rows | PAL | NTSC |
|---|---|---|---|---|---|---|
| none | DMA off (`sdmctl = 0`) | | | | 31,740 | 26,670 |
| 2 | 40 × 24 text, 2 colors (0) | 40 | 8 | 24 | 23,270 | 18,210 |
| 3 | 40 columns of text with descenders | 40 | 10 | 19 | 23,510 | 18,450 |
| 4 | 40 × 24 characters, 4 colors (12 on the XL) | 40 | 8 | 24 | 23,270 | 18,210 |
| 5 | mode 4 at double height (13 on the XL) | 40 | 16 | 12 | 23,660 | 18,600 |
| 6 | 20 × 24 text, 5 colors (1) | 20 | 8 | 24 | 27,400 | 22,320 |
| 7 | mode 6 at double height (2) | 20 | 16 | 12 | 27,640 | 22,580 |
| 8 | 40 × 24 pixels, 4 colors (3) | 10 | 8 | 24 | 31,470 | 26,400 |
| 9 | 80 × 48 pixels, 2 colors (4) | 10 | 4 | 48 | 31,210 | 26,130 |
| A | 80 × 48 pixels, 4 colors (5) | 20 | 4 | 48 | 30,720 | 25,650 |
| B | 160 × 96 pixels, 2 colors (6) | 20 | 2 | 96 | 29,720 | 24,650 |
| C | 160 × 192 pixels, 2 colors (14 on the XL) | 20 | 1 | 192 | 27,710 | 22,640 |
| D | 160 × 96 pixels, 4 colors (7) | 40 | 2 | 96 | 27,800 | 22,730 |
| E | 160 × 192 pixels, 4 colors (15 on the XL) | 40 | 1 | 192 | 23,870 | 18,800 |
| F | 320 × 192 pixels, 1 color in 2 shades (8) | 40 | 1 | 192 | 23,870 | 18,800 |

Mode 4 with other widths, with players, and without the OS's frame work:

| Screen (24 rows of mode 4) | `sdmctl` | PAL | NTSC |
|---|---|---|---|
| narrow (32 columns) | `$21` | 24,970 | 19,910 |
| wide (48 columns) | `$23` | 21,740 | 16,660 |
| normal, players and missiles, single line | `$3E` | 22,070 | 17,000 |
| normal, players and missiles, double line | `$2E` | 22,080 | 17,000 |
| as `$3E`, with only an immediate VBI (no OS frame work) | `$3E` | 22,970 | 17,730 |

What the tables show:

- **Character modes (2 to 7) fetch on every line:** the character codes on a row's first line, and
  a font byte for each column on every line. A 40-column character screen costs about 8,500 cycles
  a frame, whatever the row's height; a 20-column one (modes 6 and 7) about half.
- **Bitmap modes (8 to F) fetch a row's bytes once,** on its first line, and repeat them on the
  row's other lines. So the cost follows the screen's bytes: mode D (3,840 bytes) leaves about 4,000
  cycles more than mode E (7,680 bytes), and a mode E or F screen costs a little less than a mode 4
  one. Mode D is the cheap 4-color game screen when the game does not use character tiles.
- A narrow playfield saves about a fifth of the fetches (1,700 cycles with mode 4); a wide one costs
  about a fifth more.
- Players and missiles cost about 1,200 cycles a frame (5 a line), in double-line resolution too:
  double-line saves memory (1 KB, not 2 KB), not time.
- The OS's frame work costs about 900 cycles a frame on PAL and 730 on NTSC (AltirraOS: the 800's
  and the XL's own OS ROMs were not measured).
- An NTSC frame leaves about 5,000 cycles fewer than a PAL one.

DLIs, the program's own VBI and the time an interrupt takes to start come off these figures.

Per scan line (Altirra Hardware Reference Manual): on a mode 4 line the CPU keeps about 60 cycles;
on a row's first line, which also fetches the character codes, it keeps fewer than 10 with players
and scrolling on. A store to `WSYNC` holds the CPU until about cycle 105 of 114, in the horizontal
blank.

To measure your own screen, count a loop's passes for one frame. This is the program that measured
the tables, with mode 4's list; the per-mode table used one list per mode in the same way. Each
pass is 17 cycles, and 4 more every 256th, from the listing:

```grousy
// frame.grousy
import atari
import text

noinit var screen: [u8; 960] @ align(4096)
noinit var pm: [u8; 2048] @ align(2048)
data list4: [u8; _] @ align(1024) = [
    atari.DL_BLANK8, atari.DL_BLANK8, atari.DL_BLANK8,
    4 | atari.DL_LMS, addr(screen).lo, addr(screen).hi,
    4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4,
    atari.DL_JVB, addr(list4).lo, addr(list4).hi
]

var frames: u8
var result: [u16; 3]
var digits: [u8; 5]

interrupt fn tick() {
    frames += 1
}

// The loop's passes in one whole frame, the third after the call.
fn count() -> u16 {
    var f: u8 = frames + 3
    while frames != f { }
    f += 1
    var n: u16 = 0
    while frames != f {
        n += 1
    }
    return n
}

fn main() {
    var own: u16 = atari.sdlst
    atari.set_vbi(addr(tick))
    atari.sdmctl = 0
    result[0] = count()             // no DMA
    atari.set_display_list(addr(list4))
    atari.sdmctl = $22
    result[1] = count()             // mode 4, normal width
    atari.antic.pmbase = addr(pm).hi
    atari.gtia.gractl = 3
    atari.sdmctl = $3E
    result[2] = count()             // with players and missiles
    atari.gtia.gractl = 0
    atari.sdmctl = $22
    atari.set_display_list(own)
    for i in 0..len(result) {
        var n: u8 = text.dec16(addr(digits), result[i])
        atari.print(addr(digits), n)
        atari.put(' ')
    }
}
```

It prints `1867 1369 1298` on PAL: 1,867 × 17 is the 31,740 of the table.

## 3. Display lists

ANTIC draws the screen from a display list, which it reads every frame. Each byte is an instruction:

- blank lines (`DL_BLANK1` to `DL_BLANK8`);
- a row of a mode, which may add `DL_LMS` (the screen address follows), `DL_DLI` (a DLI at the row's
  last line) and `DL_HSCROLL` / `DL_VSCROLL`;
- a jump: `DL_JMP`, which shows as one blank line, or `DL_JVB`, which also waits for the next frame.

The usual screen starts with 24 blank lines (3 × `DL_BLANK8`), the top of the picture on most TVs,
then 24 rows of 8 lines, 192 lines in all. A game's list with a text row for the score and 24 rows
of mode 4 (4-color characters, 40 × 24):

```grousy
// dlist.grousy
import atari

noinit var hud: [u8; 40]
noinit var screen: [u8; 960] @ align(4096)    // inside one 4 KB block

// The score row has a DLI at its end, where the game's colors start.
data list: [u8; _] @ align(1024) = [
    atari.DL_BLANK8, atari.DL_BLANK8, atari.DL_BLANK8,
    atari.MODE_TEXT | atari.DL_LMS | atari.DL_DLI, addr(hud).lo, addr(hud).hi,
    4 | atari.DL_LMS, addr(screen).lo, addr(screen).hi,
    4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4,
    atari.DL_JVB, addr(list).lo, addr(list).hi
]

fn main() {
    atari.set_display_list(addr(list))
}
```

- **Two boundaries.** ANTIC's screen address counter wraps at a 4 KB boundary, so a screen that
  crosses one needs a second `DL_LMS` where it does. Its display-list counter wraps at 1 KB, so a list
  that crosses one needs a `DL_JMP`. `@ align` keeps each inside one block.
- **What alignment costs.** `@ align(4096)` can leave up to 4 KB unused. The compile report shows
  it ("Aligned screen: ..., 3037 bytes of padding before it"). Put other variables of the right size
  there, or choose a smaller screen.
- **Changing the list.** Change it with `atari.set_display_list`. It turns the display off for the
  change, so the OS never copies half an address.

For a whole screen of one mode, `atari.display_list(mode, rows, screen, at, dli)` builds the list
at compile time (`rows.grousy` below uses it). It stops the compile when the screen or the list
crosses its boundary, with "atari.display_list: the screen crosses a 4 KB boundary (called from
game.grousy:5). Move it, or split it with a second LMS".

**A list of several modes** is `data` from a `struct` of its parts, with the addresses in `u16` fields: the
compiler fills them in, and a part has a name, so code can change it (`addr(list.field.at)` in a list that is a
`var`):

```grousy
// modes.grousy
import atari

struct Row { op: u8, at: u16 }      // an instruction with DL_LMS (or a jump), and the address that follows it
struct List {
    blank: [u8; 3]
    title: Row                      // a row of tall text, 20 columns
    gap: u8
    field: Row                      // 80 rows of mode D: 160 pixels across, 2 lines each
    more: [u8; 79]
    status: Row                     // a row of 40 columns
    jump: Row
}

const MODE_D = $0D

noinit var picture: [u8; 3200] @ align(4096)
noinit var title: [u8; 20]
noinit var status: [u8; 40]

data list: List @ align(1024) = List {
    blank = [atari.DL_BLANK8, atari.DL_BLANK8, atari.DL_BLANK8],
    title = Row { op = atari.MODE_TEXT_TALL | atari.DL_LMS, at = addr(title) },
    gap = atari.DL_BLANK8,
    field = Row { op = MODE_D | atari.DL_LMS, at = addr(picture) },
    more = [MODE_D for _ in 0..79],
    status = Row { op = atari.MODE_TEXT | atari.DL_LMS, at = addr(status) },
    jump = Row { op = atari.DL_JVB, at = addr(list) }
}

data NAME: [u8; 20] = atari_screen"   THE LONG NIGHT   "

fn main() {
    for i in 0..len(NAME) { title[i] = NAME[i] }
    atari.set_display_list(addr(list))
}
```

`atari_screen"..."` gives the codes that screen memory holds; a plain string is ATASCII, which only the OS's
printing understands. For numbers in your own screen, import `text_digits(SCREEN_CODES = true)` in the main file:
then `text`, `wide`, `bcd` and `float` write `atari_screen` codes in the whole program (and `atari.print` no longer
shows them as digits).

## 4. Display-list interrupts

A row with `DL_DLI` interrupts the CPU at the start of its last line. The handler is an
`interrupt fn`, installed with `atari.set_dli(addr(dli))`.

- **`WSYNC` first.** Store to `atari.antic.wsync`, then change colors or positions. The CPU waits
  until the horizontal blank (about cycle 105), so the change shows from the next row's first line,
  not halfway across a line.
- **Values before `WSYNC`.** After `WSYNC` the next row's first line begins, and on a character row
  that line leaves the CPU fewer than 10 cycles. Load the values before the store, and store the
  value itself to `WSYNC` (any value works), so it is already in A.
- **The work after `WSYNC` runs on the next row's first line,** the line that leaves the CPU the
  fewest cycles. Keep it to a few stores, or set the DLI a row earlier.

One color per row: the handler counts rows, and the VBI starts the count again.

```grousy
// rows.grousy
import atari

data list: [u8; _] @ $3C00 = atari.display_list(atari.MODE_TEXT, 24, $4000, $3C00, (1 << 23) - 1)
data ROW_COLOR: [u8; 24] = [((i & 15) << 4) | 4 for i in 0..24]

var row: u8

interrupt fn dli() {
    var c: u8 = ROW_COLOR[row]
    row += 1
    atari.antic.wsync = c           // any value works; storing c leaves it in A
    atari.gtia.colpf[2] = c         // 4 cycles after WSYNC lets go
}

interrupt fn frame() {
    row = 0
}

fn main() {
    atari.set_vbi(addr(frame))
    atari.set_display_list(addr(list))
    atari.set_dli(addr(dli))
    while true { }
}
```

```json
// grousy.json
{ "builds": { "rows": { "target": "atari", "main": "rows.grousy", "memory": { "reserved": [ "$4000..=$43BF" ] } } } }  // the screen
```

The handler, from the listing: the load and the count before `WSYNC`, one store after it. With the
saves of A and X and the `rti`, it takes 44 cycles, besides the wait; the NMI itself and the OS's
jump through `VDSLST` add about 18.

```lst
                                ;   10: var c: u8 = ROW_COLOR[row]
$2065  A6 82     ldx row               ; 3
$2067  BD 85 20  lda ROW_COLOR,x       ; 4+
                                ;   11: row += 1
$206A  E6 82     inc row               ; 5
                                ;   12: atari.antic.wsync = c           // any value works; storing c leaves it in A
$206C  8D 0A D4  sta atari.antic+10    ; 4
                                ;   13: atari.gtia.colpf[2] = c         // 4 cycles after WSYNC lets go
$206F  8D 18 D0  sta atari.gtia+24     ; 4
```

**Chained handlers.** When the rows need different work, a handler per row is faster than one
handler that tests `VCOUNT` or a counter. Each handler installs the next one through
`atari.vdslst` (a `u16`), and the VBI installs the first one again. `atari.vdslst = addr(ground)`
stores two bytes (12 cycles). When both handlers are in one page, `atari.vdslst.lo = addr(ground).lo`
stores one (6 cycles); check the page in the listing, and again whenever the code before them
changes.

```grousy
// chain.grousy
import atari

data list: [u8; _] @ $3C00 = atari.display_list(atari.MODE_TEXT, 24, $4000, $3C00, (1 << 0) | (1 << 11))

const SKY: u8 = $94
const GROUND: u8 = $C4

// After row 0: the sky's color, then the next DLI (after row 11) goes to ground().
interrupt fn sky() {
    atari.antic.wsync = SKY
    atari.gtia.colpf[2] = SKY
    atari.vdslst = addr(ground)
}

interrupt fn ground() {
    atari.antic.wsync = GROUND
    atari.gtia.colpf[2] = GROUND
}

interrupt fn frame() {
    atari.vdslst = addr(sky)
}

fn main() {
    atari.set_vbi(addr(frame))
    atari.set_display_list(addr(list))
    atari.set_dli(addr(sky))
    while true { }
}
```

```json
// grousy.json
{ "builds": { "chain": { "target": "atari", "main": "chain.grousy", "memory": { "reserved": [ "$4000..=$43BF" ] } } } }
```

- **Character sets per band.** A DLI may store `atari.antic.chbase` too. Each band of rows then has
  its own 128 characters: more tiles than one set holds, or software sprites drawn in characters.
- **Keep the VBI short.** A long VBI delays the first DLI, and a DLI that comes during the VBI waits
  for it.
- **The OS's DLI vector is shared.** The OS jumps through `VDSLST` with nothing pushed but what the
  CPU pushes. An `interrupt fn` saves what it uses, so it needs nothing more.

**A palette per character row.** ANTIC mode 4 shows 5 colours on a line, but PF0-PF3 can change at
every row: a DLI at the end of each row loads the next row's colours from a table, and the program
rebuilds a row's entry when the cells in it change. The DLI comes at the start of the row's last
line, and mode 4 fetches font bytes on every line, so the CPU gets few cycles there. A store to
`WSYNC` holds the CPU until the end of that line, so the colour stores after it land in the
horizontal blank before the next row; measured in Altirra with player-missile DMA on, the head must
reach its `WSYNC` within about 26 cycles of the handler's start (later, it waits for the end of
the next line, and the next row's first line shows the old colour on some rows). An
`interrupt fn` spends 15 of them on `cld` and its saves before its first statement, so the vector
is an `asm fn` head that stores values the DLI before has looked up, then jumps to an
`interrupt fn` for the rest (the head restores what it saved first).

```grousy
// rowpal.grousy
import atari

const MODE4: u8 = 4
data list: [u8; _] @ $3C00 = atari.display_list(MODE4, 24, $4000, $3C00, (1 << 23) - 1)

var pal2: [u8; 25]                  // each row's PF2; the program changes them when the rows' cells change
var next: u8                        // the row the next DLI's head colours
var nxt2: u8 @ zp                   // its PF2, looked up by the DLI before (the VBI for the first)

// The vector: WSYNC within about 26 cycles of the start, PF2, then the rest in Grousy.
asm fn head() {
    pha
    lda nxt2
    sta atari.antic+10              // WSYNC: wait for the end of the line
    sta atari.gtia+24               // PF2
    pla
    jmp rest
}

interrupt fn rest() {
    next += 1
    nxt2 = pal2[next]
}

interrupt fn frame() {
    atari.gtia.colpf[2] = pal2[0]
    next = 1
    nxt2 = pal2[1]
}

fn main() {
    for r in 0..25 {
        pal2[r] = ((r & 15) << 4) | 8
    }
    atari.set_vbi(addr(frame))
    atari.set_display_list(addr(list))
    atari.set_dli(addr(head))
    while true { }
}
```

```json
// grousy.json
{ "builds": { "rowpal": { "target": "atari", "main": "rowpal.grousy", "memory": { "reserved": [ "$4000..=$43BF" ] } } } }  // the screen: 24 rows of ANTIC mode 4
```

The head reaches `WSYNC` 10 cycles after it starts (without it, PF2 would change partway along
the row's last line, which is still being drawn):

```lst
                                ;   13: pha
$20A3  48        pha                   ; 3
                                ;   14: lda nxt2
$20A4  A5 83     lda nxt2              ; 3
                                ;   15: sta atari.antic+10              // WSYNC: wait for the end of the line
$20A6  8D 0A D4  sta atari.antic+10    ; 4
```

The DLI runs 23 times a frame, so its rest counts too. Galaxy Stars' Atari front end
(`validation/all/galaxy-stars`) loads PF2, PF3 and the character set, and looks up the next vector
and the row's player moves from tables: its rest took 114 cycles a row in Grousy and 89 in assembly
(`grousy bench`; 165 and 132 with a player move), so it is assembly, its head saving A and X for it.
Each row's two colours there are the two its stars want most, rebuilt when a star changes, and the
VBI cycles the colours (a table of 8 steps per colour) at no cost to the DLIs.

## 5. Player-missile graphics

The Atari's sprites: 4 players, 8 pixels wide, and 4 missiles, 2 pixels wide, each a column of bytes
as tall as the screen. A horizontal move is one store (`hposp`); a vertical move redraws the column.

```grousy
// players.grousy
import atari
import mem

noinit var pm: [u8; 2048] @ align(2048)    // single line: missiles at +$300, players at +$400 to +$700

fn main() {
    mem.fill(addr(pm), 0, len(pm))
    atari.antic.pmbase = addr(pm).hi        // no shadow register
    atari.pcolr[0] = $1C                    // player 0: yellow (a shadow of colpm)
    atari.gtia.sizep[0] = 0                 // normal width; 1 double, 3 quadruple
    atari.gtia.hposp[0] = 120               // color clocks: 48 is the normal playfield's left edge
    atari.gprior = $01                      // players over the playfield
    atari.sdmctl = $3E                      // normal playfield, players and missiles, single line
    atari.gtia.gractl = 3                   // DMA to the players and missiles
}
```

- **Memory.** Single-line resolution takes 2 KB on a 2 KB boundary. Double line takes 1 KB on a 1 KB
  boundary (`sdmctl = $2E`; missiles at `+$180`, players at `+$200` to `+$380`), with each byte two
  lines tall. Both cost the same DMA (section 2).
- **A player's byte for scan line `y`** is at `addr(pm) + $400 + $100 * n + y`. Lines 32 to 223 are
  the normal 192-line screen.
- **The missiles as a fifth player.** `gprior` bit 4 (`$10`) gives them the color of `color[3]`;
  set their four `hposm` 2 apart.
- **Overlap colors.** `gprior` bit 5 (`$20`) gives a third color where players 0 and 1 (or 2 and 3)
  overlap.
- **Collisions** (`atari.gtia_in.ppf`, `ppl`, `mpf`, `mpl`): read once a frame, cleared with
  `atari.gtia.hitclr = 0`. With players reused down the screen they no longer tell which object hit,
  so compare positions instead.

**Drawing.** Pad the image with blank rows above and below, as many as the most it moves between
two draws: then a draw at the new place also erases the old image, with no clear. A copy loop, and
the same image as a compiled sprite: code made at compile time by a generator, an immediate per
row, rows with the same value sharing one load.

```grousy
// draw.grousy
import atari

noinit var pm: [u8; 2048] @ align(2048)
var dst: ptr u8 @ zp                        // player 0's memory at the image's top line

// 7 rows with 2 blank rows above and below: it may move 2 lines a frame.
data SHIP: [u8; 11] = [0, 0, $18, $3C, $7E, $FF, $7E, $3C, $18, 0, 0]

fn draw_copy() {
    for i in 0..len(SHIP) {
        dst[i] = SHIP[i]
    }
}

const fn compiled_sprite(rows: [int; _], to: label) {
    var done = [false for i in 0..len(rows)]
    for k in 0..len(rows) {
        if !done[k] {
            emit { lda #rows[k] }
            for j in k..len(rows) {
                if rows[j] == rows[k] {
                    done[j] = true
                    emit {
                        ldy #j
                        sta (to), y
                    }
                }
            }
        }
    }
}

asm fn draw_compiled() {
    compiled_sprite([0, 0, $18, $3C, $7E, $FF, $7E, $3C, $18, 0, 0], addr(dst))
}

fn main() {
    for y in 40..140 {
        dst = addr(pm) + $400 + y
        draw_copy()
        draw_compiled()
    }
    atari.antic.pmbase = addr(pm).hi
}
```

```console
$ grousy bench --target atari draw.grousy --fn draw_copy
variant      program  draw_copy bytes   calls     cycles  per call    zp  other
draw.grousy      127          13     100      19400       194     2   2048
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  draw.grousy: dst $0080 ptr u8, pm $2800 [u8; 2048]
$ grousy bench --target atari draw.grousy --fn draw_compiled
variant      program  draw_compiled bytes   calls     cycles  per call    zp  other
draw.grousy      127          55     100      10400       104     2   2048
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  draw.grousy: dst $0080 ptr u8, pm $2800 [u8; 2048]
```

The compiled sprite takes about half the time, and its blank rows cost 8 cycles each (`ldy`,
`sta`, sharing the load of 0). Its cost is memory: about 4 bytes of code per row, per frame of
animation. Use it for the few images drawn every frame.

When an object moves further than its padding, clear only the rows between the old and the new
place, not the whole old image.

**More objects than players.** A DLI can move a player (`hposp`, `colpm`) after its last line, so the
same player shows again lower down.

- The work is done once a frame, in the VBI or the main loop: sort the objects by their top line,
  give each a player that no object in its rows has, and build the DLIs' tables. Each DLI only copies
  its entries.
- A DLI's moves land a few lines after it starts (`WSYNC`, then about 10 cycles a store), so an
  object whose top is in its row's first lines is moved at the end of the row before.
- A general-purpose multiplexer flickers once more than five objects (with the missiles as a fifth
  player) share a line. Design one around the game's own limits: how many objects can share a row,
  and that the player's own object is never the one left out.
- smashy smashy's Atari version, in the Grousy repository's `examples/smashy-smashy/`, does this for
  8 objects on 5 slots in about 6,400 cycles a frame, in plain Grousy: its `atari/sprites.grousy` and
  `atari/video.grousy`.

## 6. Scrolling

- **Coarse scrolling** changes the screen addresses in the display list and never copies the
  screen. Give every row a `DL_LMS`: scrolling is then 2 bytes a row.
- **Fine scrolling** sets `atari.antic.hscrol` (0-15 color clocks) or `atari.antic.vscrol` (0-15
  lines) for the rows marked `DL_HSCROLL` or `DL_VSCROLL`. Scroll finely up to a character, then
  coarsely by one and set the fine scroll back.
- **A horizontally scrolled row fetches a wide playfield's bytes** (48 columns at normal width). Lay
  its screen rows out 48 bytes apart (or wider: a map), and expect the wide screen's DMA (section 2).
- **In a vertically scrolled area,** the first row shows lines `vscrol` to 7 and the row after the
  last scrolled row shows lines 0 to `vscrol`. The area's height stays the same, so a shake of the
  screen is a `vscrol` change.

A list for a map 256 bytes wide, every row with `DL_LMS` and `DL_HSCROLL`, and the coarse scroll:

```grousy
// scroll.grousy
import atari

noinit var map: [u8; 6144] @ align(4096)    // 24 rows of 256 bytes

// A var, not data: the program changes it.
var list: [u8; _] @ align(1024) = [
    atari.DL_BLANK8, atari.DL_BLANK8, atari.DL_BLANK8,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0, 4 | atari.DL_LMS | atari.DL_HSCROLL, 0, 0,
    atari.DL_JVB, addr(list).lo, addr(list).hi
]

// Row r's address is map + 256 * r + column: as the map scrolls, only the low bytes change, and the
// high bytes are set once. Row r's LMS address is at list[4 + 3 * r] (no run-time multiply: the
// index steps by 3).
fn set_rows() {
    var page: u8 = addr(map).hi
    var i: u8 = 5
    for _ in 0..24 {
        list[i] = page
        page += 1
        i += 3
    }
}

fn scroll_to(column: u8) {
    var i: u8 = 4
    for _ in 0..24 {
        list[i] = column
        i += 3
    }
}

var left: u8                        // the map's column at the screen's left edge
// The value written to atari.antic.hscrol (it cannot be read back).
var fine: u8 = 3

// One color clock to the left a frame, from the VBI: the fine scroll counts down, and when it wraps
// the rows move one column (4 color clocks) and the fine scroll starts again at 3.
fn scroll_step() {
    if fine == 0 {
        fine = 3
        left += 1
        scroll_to(left)
    } else {
        fine -= 1
    }
    atari.antic.hscrol = fine
}

fn main() {
    set_rows()
    for c in 0..200 {
        scroll_to(c)
    }
    for _ in 0..200 {
        scroll_step()
    }
    atari.set_display_list(addr(list))
}
```

```console
$ grousy bench --target atari scroll.grousy --fn scroll_to
variant        program  scroll_to bytes   calls     cycles  per call    zp  other
scroll.grousy     1102          19     250     128750       515     4   6222
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  scroll.grousy: left $0080 u8, fine $0081 u8, list $2400 [u8; 78], map $3000 [u8; 6144], scroll_to.column $0084 u8, scroll_to.i $0085 u8
```

The coarse scroll costs about 20 cycles a row. With fine scrolling between, it runs once every 4
frames at 1 color clock a frame (mode 4's characters are 4 color clocks wide):

```console
$ grousy bench --target atari scroll.grousy --fn scroll_step
variant        program  scroll_step bytes   calls     cycles  per call    zp  other
scroll.grousy     1102          28     200      31500       157     2   6222
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  scroll.grousy: left $0080 u8, fine $0081 u8, list $2400 [u8; 78], map $3000 [u8; 6144]
```

`scroll_step` takes 24 cycles on the three frames with no coarse step (from the listing) and 558 on
the fourth, which calls `scroll_to`: 157 a frame on average. Call it from the VBI, so the fine and
the coarse scroll change between the same two frames: changed apart or under the beam, rows show a
column off for a frame.

## 7. The vertical blank

Two vectors, two kinds of handler:

- **The deferred VBI,** `atari.set_vbi(addr(frame))`. It runs after the OS's frame work: the shadows
  copied to the chips, the clock (`rtclok`), the controllers' shadows (`stick`, `strig`), attract
  mode. About 900 cycles a frame (section 2). The OS skips it, and its own work after the clock and
  attract mode, when the interrupt came during time-critical I/O (the OS's `CRITIC`, `$42`, not 0)
  or while the interrupted code had interrupts masked: an IRQ handler, or code between `sei` and
  `cli` (the OS tests the I flag in the pushed P byte).
- **The immediate VBI,** `atari.set_vbi_immediate(addr(frame))`. It runs first, and the OS's frame
  work then does not run at all. The handler copies the shadows it needs itself and reads the
  controllers from the chips: `atari.pia.porta` (stick 0 in bits 0-3, 0 = pressed) and
  `atari.gtia_in.trig[0]`. Keys reach `atari.ch` (the keyboard IRQ sets it), but the OS's frame
  work no longer counts down the key debounce (`KEYDEL`) or the auto-repeat: after the first press,
  pressing the same key again is ignored until another key is pressed, and keys do not repeat. A
  game with only an immediate VBI reads `atari.pokey_in.kbcode` while `atari.pokey_in.skstat` bit 2
  is 0 (a key held), or uses the deferred VBI.

- **With no stub,** `atari.set_vbi_fast(addr(frame))` and `atari.set_vbi_immediate_fast(addr(frame))`. The
  handler is a plain `fn`, not an `interrupt fn`: the OS has saved the registers already, and the handler says
  how it ends. `atari.vbi_end()` ends the blank. `atari.vbi_next()`, only in an immediate handler, goes on to the
  OS's frame work: so an immediate handler can run first and still keep the clock, the shadows and the
  controllers. Both are the handler's own last call, not one in a function it calls. A plain `fn` has no `cld`:
  start it with `asm { cld }` when main uses decimal mode and the handler adds or subtracts.
  `examples/atari/vbi.grousy` does this with no assembly.

```grousy
// immediate.grousy
import atari

var frames: u8
var joy: u8                         // bits 0-3: up, down, left, right; 0 = pressed
var fire: u8                        // 0 = pressed
var background: u8

interrupt fn frame() {
    atari.gtia.colbk = background   // the shadows this program uses, written to the chips
    joy = atari.pia.porta & 15
    fire = atari.gtia_in.trig[0]
    frames += 1
}

fn main() {
    atari.set_vbi_immediate(addr(frame))
    while true {
        var f: u8 = frames
        while frames == f { }
        if fire == 0 {
            background += 1
        }
    }
}
```

With the OS's frame work running, write `atari.atract = 0` once a frame: the OS resets it only
when a key is pressed, so a game played with the joystick has its colors cycling after 32,768
frames: 9.1 minutes on NTSC, 10.9 on PAL (`atract` counts once every 256 frames, and the colors
cycle from 128). An immediate handler alone has no attract mode.

**A frame the OS skips.** A deferred VBI that resets something every frame (`rows.grousy`'s row
counter, `chain.grousy`'s first handler) goes wrong after a skipped frame: the count runs past its
table, or row 0's DLI runs the last handler. Do that reset in an immediate VBI, which always runs,
or bound the counter in the DLI (`if row < len(ROW_COLOR)`).

**Ticks owed.** A game whose frame sometimes runs long should not lose a tick for it. Count ticks in
the VBI, at most 2 owed, and run one whenever one is owed: a long frame borrows from the next.

```grousy
// ticks.grousy
import atari

var owed: u8

interrupt fn frame() {
    if owed < 2 {
        owed += 1
    }
}

fn wait_tick() {
    while owed == 0 { }
    owed -= 1                       // one dec: a VBI cannot come between its read and its write
}

fn main() {
    atari.set_vbi(addr(frame))
    while true {
        wait_tick()
    }
}
```

## 8. PAL and NTSC

- `atari.gtia_in.pal & $0E == 0` on a PAL machine.
- A game timed in frames runs 20% faster on NTSC (60 frames a second against 50). To keep PAL's
  speed, add no tick every sixth frame on NTSC: the game then runs 50 ticks a second on both, and
  each NTSC tick has 6/5 of a frame's cycles.
- NTSC leaves about 5,000 cycles a frame fewer than PAL (section 2), and its last lines come sooner:
  a budget counted in `VCOUNT` lines needs its own limit on each.
- PAL's reds lean to magenta: choose colors on both.

```grousy
// pal.grousy
import atari

var pal: bool
var sixth: u8
var owed: u8

interrupt fn frame() {
    if !pal {
        sixth += 1
        if sixth == 6 {
            sixth = 0
            return                  // NTSC: no tick this frame
        }
    }
    if owed < 2 {
        owed += 1
    }
}

fn main() {
    pal = atari.gtia_in.pal & $0E == 0
    atari.set_vbi(addr(frame))
}
```

## 9. Sound and random numbers

POKEY has four channels. Each has a frequency divider (`audf1`-`audf4`: a higher value is a lower
note) and a control byte (`audc1`-`audc4`): the distortion in bits 5-7 (`$A0` is a pure tone), the
volume in bits 0-3, and bit 4 volume-only mode: the channel then puts out its volume level as it is
and ignores the divider, which is how sampled sound is played (`$10` plus a level, written again for
each sample). `audctl` joins two channels for a 16-bit divider, or switches the clock. A sound
effect is a table stepped once a frame:

```grousy
// sound.grousy
import atari

data ZAP_F: [u8; 8] = [20, 24, 28, 34, 40, 48, 58, 70]
data ZAP_C: [u8; 8] = [$AC, $AB, $AA, $A9, $A8, $A6, $A4, $A2]

var step: u8 = 255                  // 255: silent

fn zap() {
    step = 0
}

fn sound_tick() {
    if step < len(ZAP_F) {
        atari.pokey.audf1 = ZAP_F[step]
        atari.pokey.audc1 = ZAP_C[step]
        step += 1
    } else {
        atari.pokey.audc1 = 0
    }
}

fn main() {
    atari.pokey.audctl = 0
    zap()
    for _ in 0..10 {
        sound_tick()
    }
}
```

```console
$ grousy bench --target atari sound.grousy --fn sound_tick
variant       program  sound_tick bytes   calls     cycles  per call    zp  other
sound.grousy       81          29      10        352        35     1      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  sound.grousy: step $0080 u8
```

`atari.pokey_in.random` gives a random byte at no cost. It moves on by one bit a cycle, so two reads fewer
than 8 cycles apart share bits: `a = random`, `b = random` with `a` in zero page are 7 cycles apart. Do something
else between them. A game that must repeat a
run (a test, a replay, a known result in a test suite) keeps its own generator and seeds it once from
`random`.

## 10. A whole program: a player moved by the joystick

The pattern of `sprite.md`, on the Atari: the logic in a module, checked in `grousy run`, then the
program with the hardware.

The joystick's bits, in `atari.stick[0]` (the OS's shadow) or `atari.pia.porta` (bits 0-3), are up,
down, left, right, 0 while pressed. The button is `atari.strig[0]` (`atari.gtia_in.trig[0]`), 0 while
pressed. A player's x is a color clock (48 to 200 keeps an 8-pixel player on the normal playfield)
and its y a scan line (32 to 216 keeps a 7-line image on the 192-line screen).

```grousy
// ship.grousy
const UP: u8 = 1
const DOWN: u8 = 2
const LEFT: u8 = 4
const RIGHT: u8 = 8

const MIN_X: u8 = 48
const MAX_X: u8 = 200
const MIN_Y: u8 = 32
const MAX_Y: u8 = 216

var x: u8 = 124
var y: u8 = 120
var shots: u8

// One frame of movement from the joystick bits and the button (0 = pressed).
fn move(stick: u8, trig: u8) {
    if stick & LEFT == 0 && x > MIN_X { x -= 1 }
    if stick & RIGHT == 0 && x < MAX_X { x += 1 }
    if stick & UP == 0 && y > MIN_Y { y -= 1 }
    if stick & DOWN == 0 && y < MAX_Y { y += 1 }
    if trig == 0 { shots += 1 }
}
```

```grousy
// check.grousy
import ship

const CENTER: u8 = 15

var after_right: u8
var after_up_left: u8

fn main() {
    for _ in 0..100 { ship.move(CENTER ^ ship.RIGHT, 1) }
    after_right = ship.x
    for _ in 0..100 { ship.move(CENTER ^ ship.UP ^ ship.LEFT, 1) }
    after_up_left = ship.y
    ship.move(CENTER, 0)
}
```

```console
$ grousy run --target atari check.grousy --dump after_right --dump after_up_left --dump ship.x --dump ship.shots
Main returned: 16863 cycles (16834 in main)
A=$00 X=$5A Y=$C3 SP=$FF PC=$2014
after_right $0083 u8 = 200 ($C8)
after_up_left $0084 u8 = 32 ($20)
ship.x $0080 u8 = 100 ($64)
ship.shots $0082 u8 = 1 ($01)
```

x stops at 200, y goes from 120 down 88 to the top limit 32, and x moves left 100 from 200 to 100.
The last call pressed the button.

The program: the image padded by one blank row above and below (it moves at most one line a frame),
drawn after each frame's move.

```grousy
// game.grousy
import atari
import mem
import ship

noinit var pm: [u8; 2048] @ align(2048)
var dst: ptr u8 @ zp

data SHIP: [u8; 9] = [0, $18, $3C, $7E, $FF, $7E, $3C, $18, 0]

fn show() {
    dst = addr(pm) + $400 + ship.y - 1     // player 0, one line above the image
    for i in 0..len(SHIP) {
        dst[i] = SHIP[i]
    }
    atari.gtia.hposp[0] = ship.x
    if ship.shots & 4 != 0 { atari.color[4] = $34 } else { atari.color[4] = 0 }
}

fn main() {
    mem.fill(addr(pm), 0, len(pm))
    atari.antic.pmbase = addr(pm).hi
    atari.pcolr[0] = $1C
    atari.gprior = $01
    atari.sdmctl = $3E
    atari.gtia.gractl = 3
    while true {
        atari.wait_frame()
        ship.move(atari.stick[0], atari.strig[0])
        show()
        atari.atract = 0
    }
}
```

```console
$ grousy --target atari game.grousy
Wrote game.xex
Code and data: $2000-$2108 (265 bytes)
Variables after the program: 2048 bytes, up to $2FFF
Aligned pm: $2800 (@ align(2048)), 1783 bytes of padding before it
Zero page:
$80  1  ship.x
$81  1  ship.y
$82  1  ship.shots
$83  2  dst
$85  1  atari.wait_frame.t
$85  2  mem.fill.dst
$85  1  ship.move.stick
$86  1  ship.move.trig
$87  1  mem.fill.value
$88  2  mem.fill.count
```

- `atari.wait_frame()` waits for the OS's clock to change, so in `grousy run` this program stops
  there: run it in Altirra, with a joystick mapped to the keyboard (Input, Input mappings).
- `atari.color[4]`, the background and border's shadow, flashes red while the button is held
  (`shots & 4`: 4 frames red, 4 not).
- The program writes only the shadows the OS copies (`color`, `pcolr`, `gprior`, `sdmctl`) and the
  chip registers that have none (`pmbase`, `gractl`, `hposp`).

## 11. A cartridge

A build that names the board `standard` is a cartridge image, `.car`, that starts when the machine is switched on:

```grousy
// cart.grousy
import atari

data HELLO = "Hello from ROM\n"
var lives: u8 = 3               // in RAM; its first value comes from ROM

fn main() {
    atari.print(addr(HELLO), len(HELLO))
    lives -= 1
}
```

```json
// grousy.json
{ "builds": { "cart": { "target": "atari", "main": "cart.grousy", "cartridge": { "board": "standard" } } } }
```

```console
$ grousy grousy.json cart
cart:
...
$ grousy run --dump lives grousy.json cart
Main returned: 92 cycles (76 in main)
A=$00 X=$00 Y=$01 SP=$FF PC=$A00B
Printed:
  Hello from ROM

lives $0080 u8 = 2 ($02)
```

Altirra takes it with `/cart` in place of `/run` (`../grousy-emulators/altirra.md`). What changes:

- **The size follows from the program:** 8 KB of ROM at `$A000-$BFFF` when the code and `data` fit, else 16 KB at `$8000-$BFFF`. More is
  an error: use `atarimax` (below). In a 16 KB image the startup code's byte at `$9FFC` splits the ROM, so one
  table is at most 8,189 bytes.
- **Variables are in RAM from `$0700`** (there is no DOS below them) to below the OS's screen, which is below the cartridge: to `$9C1F`
  with 8 KB, `$7C1F` with 16 KB. A variable at an address in the ROM, and a `"program"` range in the build's map, are errors.
- **ANTIC and GTIA read the ROM,** so display lists, character sets and player-missile pictures that do not change stay in `data`, with
  `@ align(n)` or an address in the ROM. `data` with an address in RAM is copied there by the startup code. An address in
  `$8000-$9FFF` counts as ROM, and makes the image 16 KB.
- **No DOS:** no disk is booted, so `import io` is an error, and so are overlays. `atari.exit()` goes to the memo pad (400/800) or the
  self-test (XL/XE).
- **RESET starts the program again,** from the startup code: the variables get their first values.

**The board `atarimax`** is the 1 MB AtariMax flash cartridge, of the kind that starts in bank 0: 128 banks of 8 KB, of which the CPU sees one
at a time, at `$A000-$BFFF`. No bank is always there, so the startup code in bank 0 copies the program itself to RAM, and modules stay in
banks 1 to 127:

```grousy
// forest.grousy
data ROWS: [u8; 4] = [3, 5, 8, 13]      // in the bank, with the code
var visits: u8                          // in RAM, as every variable is
fn count(row: u8) -> u8 {
    visits += 1
    return ROWS[row]
}
```

```grousy
// desert.grousy
data ROWS: [u8; 4] = [1, 1, 2, 6]
fn count(row: u8) -> u8 { return ROWS[row] }
```

```grousy
// world.grousy
import atarimax
import forest @ levels[1]
import desert @ levels[2]

var trees: u8
var dunes: u8

fn main() {
    atarimax.select(1)
    trees = forest.count(2)
    atarimax.select(2)              // forest is out of sight now
    dunes = desert.count(2)
}
```

```json
// grousy.json
{ "builds": { "world": { "target": "atari", "main": "world.grousy", "cartridge": { "board": "atarimax" },
    "memory": { "banks": { "levels": "$A000..=$BFFF" } } } } }
```

```console
$ grousy grousy.json world
world:
...
$ grousy run --dump trees --dump dunes grousy.json world
Main returned: 2220 cycles (79 in main)
A=$02 X=$02 Y=$FF SP=$FF PC=$070B
trees $0081 u8 = 8 ($08)
dunes $0082 u8 = 2 ($02)
```

- **Select the bank before the call.** The compiler does not check which bank is there. `atarimax.select(n)` is one access, so an interrupt cannot
  split it. Calls and data uses between two banks are errors; `implements` gives the modules of several banks one address to call
  (`examples/atari/banks.grousy`).
- **Bank 0 is the startup code's** (E1030), and the rest of the program's bytes are in the banks above the highest module's. The image is always 1 MB.
- **A bank holds 8,176 bytes of modules,** `$A000-$BFEF`: the last 16 bytes of each are the compiler's, since RESET starts the cartridge from the bank that
  is selected. RESET starts the program again, from a new copy.
- **What is not in a bank is in RAM,** code and `data` too, from `$0700` to `$9C1F` with the variables. ANTIC sees the bank that is selected, so a display list or a character set in
  a bank shows only while its bank stays: keep in RAM what is on the screen across a `select`.
- **An interrupt handler is never in a bank** (E1036): an interrupt can come with any bank selected.
- **A variable `@ $A000` is under the banks,** and neither a read nor a store reaches it while the cartridge is on. An access to `$D580` switches the
  cartridge off, and one to `$D500 + n` on again; on an XL or XE, BASIC's ROM may then be there (bit 1 of `$D301`). The library has no function for it.
- No DOS, so no `import io` and no overlays, as on `standard`.
