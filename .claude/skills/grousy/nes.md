# The NES: tiles, vblank, sprites, scrolling, controls and sound

What a Grousy program on the NES needs beyond the language: the boards and their memory, the frame's
cycles, tiles and palettes, changing the screen in vblank, sprites, scrolling, a part of the screen
that does not scroll, 60 and 50 Hz, the pads, the APU, and a whole program at the end. Every example
compiles with `--target nes`.

Where the numbers come from:

- **Per routine:** `grousy bench`, `grousy run` and the listing, in the built-in emulator. These are exact
  for the inputs of the example.
- **Per frame:** the PPU's published timing (section 2), checked in Mesen 2.1.1 with the program
  there.
- **Of a whole game:** smashy smashy's NES version, in the Grousy repository's
  `examples/smashy-smashy/` (its `gaps.md` has the details). These were measured in the repository's
  test harness, which models the vblank, the NMI and sprite 0's hit. They are not from a real NES.

`grousy run` has PPU memory, sprite memory, the vblank flag, an NMI every 29,781 cycles and no buttons
pressed. It has no pixels, no sound and no sprite 0 hit, and it does not notice a write to the PPU
outside vblank, which on a NES goes wrong. So check the screen in Mesen, which needs no window for
it. The `grousy-emulators` skill (`../grousy-emulators/mesen.md`) has the labels in Mesen's debugger and
Lua, and `mesen-shot.ps1`, which saves the screen after a number of frames:

```text
pwsh <grousy-emulators>/scripts/mesen-shot.ps1 build/game/game.nes shot.png 60 120
pwsh <grousy-emulators>/scripts/mesen-shot.ps1 "game (E).nes" shot.png 60
```

`<grousy-emulators>` is that skill's folder, beside this one. The first saves the screen after 60 and after 120 frames. Mesen takes a file with `(E)` in its name
for a 50 Hz (PAL) one, so a copy with that name is the 50 Hz check; copy `game.mlb` to `game (E).mlb`
too when the run uses labels, since Mesen looks for them under the image's name. The runs are by frames, not by
the clock, so a program with no input gives the same picture each time. `mesen-shot.ps1` presses no
buttons; a Lua script of your own can, with `emu.setInput` in an `inputPolled` callback.

## 1. The machine in Grousy

- **The board** is the build's `"cartridge"` in `grousy.json` (`SKILL.md` has the syntax). Choose by what the
  game needs:

  | Board | Program | Tiles | RAM for variables, besides zero page |
  |---|---|---|---|
  | `nrom` | 16 or 32 KB | 8 KB of ROM | 1.5 KB |
  | `uxrom` | up to 256 KB in banks | 8 KB of RAM, which the program fills | 1.5 KB |
  | `mmc1` | up to 256 KB in banks | 8 KB of RAM, which the program fills | 1.5 KB and 8 KB |

- **RAM is what runs out first.** The 1.5 KB is `$0200`-`$07FF`, and `nes.oam` takes 256 bytes of it.
  All of zero page is free. A table that does not change is `data`, so it is in ROM.
- **32 KB of program on `mmc1` or `uxrom` with no bank switching:** put some modules in bank 0
  (`import nav @ rom[0]`) and leave the rest in the fixed bank. The startup code selects bank 0, so
  if nothing calls `select`, it stays selected. A module in bank 0 and one in the fixed bank can then
  call each other. Keep the NMI handler, and what it calls, in the fixed bank.
- **Two tables of tiles:** background tiles come from `$0000` or `$1000` of the PPU's
  memory (`nes.BG_TILES_1000`), and so do 8 x 8 sprites (`nes.SPRITE_TILES_1000`).
- **There is no decimal mode.** The CPU ignores `sed`, and the compiler warns about a `sed` in an
  `asm` block. The library's `bcd` has a NES version with the same functions and results, without
  decimal mode, so `bcd`, `wide`'s decimal output and `float.dec` work as on the other machines,
  only slower, and its tables take 355 bytes of ROM. In cycles, NES (C64): a 3-byte `bcd.add`
  176-180 (88), `bcd.inc` 45-130 (79), `wide.dec32` 8757-8958 (6558-6725), `float.dec` below 65536
  up to 9914 (8575). Section 11 keeps
  its score as one digit a byte, which needs neither.
- **There is no encoding of its own.** Declare one, or give the tiles a known encoding's codes. With
  the digits at tiles `$30`-`$39`, what `text.dec8` and `text.dec16` write can be shown as it is, and
  C64 text (`screen"score"`) can be used if the font has the C64's screen codes.

## 2. The frame's cycles

| | 60 Hz (NTSC) | 50 Hz (PAL) |
|---|---|---|
| CPU cycles in a line | 113.67 | 106.56 |
| Lines in a frame | 262 | 312 |
| **CPU cycles in a frame** | **29,781** | **33,248** |
| Lines of vblank | 20 | 70 |
| **CPU cycles in vblank** | **2,273** | **7,459** |

A 50 Hz clone (Dendy) has 312 lines of 113.67 cycles, 35,464 in all, but its NMI comes only 20 lines
before the picture. So write for a vblank of 2,273 cycles.

- **The picture costs the CPU nothing.** The PPU reads its own memory. Only sprite DMA stops the CPU:
  513 or 514 cycles in each vblank.
- **So there is a lot of time for the game, and little for changing the screen.** After the DMA and
  the handler's start and end, about 1,500 cycles of vblank are left for PPU memory.

This program counts a loop's passes in one frame. The handler only does what every game's does. The
digits' tiles are at their codes, so `text.dec16`'s digits can be shown:

```grousy
// digits.grousy
// The digits as tiles $30 to $39, in color 3. Each tile is 8 bytes of the pixels' low bits, then 8 of
// their high bits.
data ROWS: [u8; _] = [
    $0E, $11, $11, $11, $11, $11, $0E, 0,    $04, $0C, $04, $04, $04, $04, $0E, 0,
    $0E, $11, $01, $02, $04, $08, $1F, 0,    $1F, $02, $04, $02, $01, $11, $0E, 0,
    $02, $06, $0A, $12, $1F, $02, $02, 0,    $1F, $10, $1E, $01, $01, $11, $0E, 0,
    $06, $08, $10, $1E, $11, $11, $0E, 0,    $1F, $01, $02, $04, $08, $08, $08, 0,
    $0E, $11, $11, $0E, $11, $11, $0E, 0,    $0E, $11, $11, $0F, $01, $02, $0C, 0,
]
data tiles: [u8; 160] @ art + $300 = [ROWS[i / 16 * 8 + i % 8] << 2 for i in 0..160]

data PALETTE: [u8; 32] = [
    $0F, $00, $16, $30,  $0F, $00, $12, $30,  $0F, $1A, $2C, $30,  $0F, $14, $28, $30,
    $0F, $36, $22, $30,  $0F, $36, $16, $30,  $0F, $36, $28, $30,  $0F, $27, $30, $30,
]
```

```grousy
// frame.grousy
import nes
import text
import digits

var passes: u16
var shown: [u8; 5]

interrupt fn frame() {
    nes.vblank()
    nes.scroll(0, 0)
}
data nmi_vector: u16 @ $FFFA = addr(frame)

// The loop's passes in one frame: 17 cycles each, and 4 more every 256th.
fn count() -> u16 {
    nes.wait_frame()
    var f: u8 = nes.frames
    var n: u16 = 0
    while nes.frames == f {
        n += 1
    }
    return n
}

fn main() {
    nes.hide_sprites()
    nes.set_palette(addr(digits.PALETTE))
    nes.ppu.ctrl = nes.NMI_ON
    passes = count()
    nes.ppu.ctrl = 0                // the NMI off while the PPU's address is set
    var n: u8 = text.dec16(addr(shown), passes)
    nes.ppu_fill($2000, 0, 1024)
    nes.ppu_copy(addr(shown), $2000 + 10 * 32 + 13, n)
    nes.ppu.ctrl = nes.NMI_ON
    nes.wait_frame()                // the handler sets the scroll again
    nes.render_on()
}
```

```json
// grousy.json
{ "builds": { "frame": { "target": "nes", "main": "frame.grousy", "memory": { "chr": { "art": "$0000..=$1FFF" } }, "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

```console
$ grousy run --target nes frame.grousy --dump passes
Main returned: 149541 cycles (89958 in main), 3 interrupts
A=$1E X=$00 Y=$04 SP=$FF PC=$C042
passes $0001 u16 = 1713 ($06B1)
```

Mesen shows 1712 at 60 Hz, as `grousy run` gives, and 1916 at 50 Hz. The difference is what tells the two machines apart
(section 8).

## 3. Tiles and palettes

- **A tile** is 8 x 8 pixels in 4 colors (0 to 3) and 16 bytes. Convert art at compile time: a
  `const fn` can read a `data` table or an `include_bytes` file, as `digits.grousy` does for its 10
  tiles. Its values must fit in the table's type, so add `& $FF` when a shift can go past 8 bits.
- **Color 0 is the same everywhere:** the background's color, `$3F00`. In a sprite it is transparent.
  **Color 0 of a sprite palette and of the background palette with the same number are one byte** of the PPU's memory
  (`$3F10` and `$3F00`, `$3F14` and `$3F04`, ...), so a write to `$3F10` sets the screen's color. `set_palette` writes all 32
  bytes in order: the sprite palettes' color 0 come last and win, so give them the background's values.
- **A background palette covers 16 x 16 pixels:** 2 x 2 tiles, aligned. There are four of them, with
  three colors each. The attribute bytes pick it, at `$23C0` for the nametable at `$2000`: each one has
  four squares, with their bits in the order of `quarter` below. So cells of 16 x 16 pixels, aligned to
  an even row and column, can each have their own palette. Choose the layout with this in mind: with a
  row of text above the map, start the map at an even row.
- **Text in every palette:** give all four background palettes the same third color (white, above),
  and draw the font in color 3. Text is then white in every square, whatever it is next to.
- **A short flash or highlight** can be other tiles rather than another palette: a second set of
  digits in color 2, or a tile drawn in color 3. That changes no attribute.
- **Moving colors are cheap:** when all that moves is the color, draw the tiles once and change only
  the palette. 16 bytes are a whole set of background colors. 4 palettes of 3 colors give at
  most 12 bands a color each. Each palette that is also used for text gives up one: smashy smashy's
  title has 10 bands, with the text's white in two palettes.
- **Keep text and the score off the screen's edges:** a television may hide the first and last 8 lines
  and some pixels at the sides.

This sets a cell's palette in a RAM copy of the attributes, since a byte has four cells' bits. The map
here is 16 cells wide and starts at the nametable's top:

```grousy
// palettes.grousy
var attributes: [u8; 64]
data quarter: [u8; 4] = [$03, $0C, $30, $C0]    // top left, top right, bottom left, bottom right
data fill: [u8; 4] = [$00, $55, $AA, $FF]       // palette 0 to 3 in all four

// Gives the 16 x 16 pixel cell in column col (0-15) and row (0-14) a palette.
fn set(col: u8, row: u8, palette: u8) {
    var i: u8 = ((row >> 1) << 3) + (col >> 1)
    var bits: u8 = quarter[((row & 1) << 1) | (col & 1)]
    attributes[i] = (attributes[i] & ~bits) | (fill[palette] & bits)
}
```

```grousy
// check_palettes.grousy
import palettes

fn main() {
    palettes.set(0, 0, 1)
    palettes.set(1, 0, 2)
    palettes.set(0, 1, 3)
    palettes.set(1, 0, 1)           // only its own bits change
    palettes.set(15, 14, 2)
}
```

```json
// grousy.json
{ "builds": { "check_palettes": { "target": "nes", "main": "check_palettes.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

```console
$ grousy run --target nes check_palettes.grousy --dump palettes.attributes
Main returned: 60128 cycles (545 in main)
A=$08 X=$3F Y=$C3 SP=$FF PC=$C042
palettes.attributes $0200 [u8; 64] (64 bytes):
  $0200  35 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
  $0210  00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
  $0220  00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
  $0230  00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 08
```

## 4. Changing the screen in vblank

A handler's own cost comes first: any call (`jsr`) counts as changing A, X and Y, so the handler saves all three and starts
with a `cld`, and `keeps` on the function does not help. `nes.vblank()` is an `inline fn`, so a handler with that alone takes 30
cycles beside the DMA. For your own functions, use `inline fn`, or `saves` with its risk (`language.md` section 11).

With rendering on, write `$2006` and `$2007` **only in vblank, from the NMI handler**, after
`nes.vblank()` and before the scroll. `main` prepares what to send, and the handler sends it.

- **Know how long it takes.** A byte sent by unrolled code takes 8 cycles (`lda`, `sta $2007`). In a
  loop it takes about twice as long:

```grousy
// loop.grousy
import nes

var line: [u8; 32]

fn send() {
    for i in 0..32 { nes.ppu.value = line[i] }
}

fn main() { send() }
```

```json
// grousy.json
{ "builds": { "loop": { "target": "nes", "main": "loop.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

```grousy
// unrolled.grousy

var line: [u8; 32]

const fn copy(src: label, n: int) {
    for i in 0..n {
        emit {
            lda src + i
            sta $2007
        }
    }
}

asm fn send() {
    copy(addr(line), 32)
}

fn main() { send() }
```

```json
// grousy.json
{ "target": "nes",
  "builds": {
    "loop":     { "main": "loop.grousy",     "cartridge": { "board": "nrom", "options": [ "vertical" ] } },
    "unrolled": { "main": "unrolled.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

```console
$ grousy bench --target nes loop.grousy unrolled.grousy --fn send
variant          program  send bytes   calls     cycles  per call    zp  other
loop.grousy        16384          14       1        487       487     0     32
unrolled.grousy    16384         193       1        262       262     0     32
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  loop.grousy: line $0200 [u8; 32]
  unrolled.grousy: line $0200 [u8; 32]
```

- **Limit what one vblank sends,** and count the cycles from the listing for the worst frame: the DMA,
  the HUD and the most tiles together. What is left over waits for the next vblank.
- **Queue places, not bytes.** Keep the map's tiles in RAM, and queue the number of each cell that
  changed, unless it is in the queue already. If the queue has room for every cell, it cannot overflow,
  and drawing never waits. The order of drawing does not matter either, since the handler sends what
  the copy has at the time. It sends a cell again if the cell changes after that.
- **Change the copy first, then queue the cell.** The handler can come between any two instructions of
  `main`. Then it may send a half-changed cell, but the cell is queued again afterwards.
- **Put each cell's PPU address in two tables,** low and high bytes. With one table for each of a
  cell's four tiles, the whole send is `lda table,x` and `sta`, and needs no pointer.

```grousy
// cells.grousy
// A map of 16 x 14 cells, each 2 x 2 tiles, from row 2 of the nametable at $2000.
import nes

const CELLS: u8 = 16 * 14
const PER_FRAME: u8 = 10

const fn place(i: int) -> int {
    return $2000 + (2 + i / 16 * 2) * 32 + i % 16 * 2
}
data place_lo: [u8; CELLS] = [place(i) & $FF for i in 0..CELLS]
data place_hi: [u8; CELLS] = [place(i) >> 8 for i in 0..CELLS]

var first: [u8; CELLS]              // each cell's first tile; the other three follow it
var waiting: [bool; CELLS]          // in the queue
var queue: [u8; 256]                // its indexes wrap
var head: u8
var tail: u8

// Draws cell i with the four tiles from t.
fn draw(i: u8, t: u8) {
    first[i] = t                    // before the cell is queued
    if !waiting[i] {
        waiting[i] = true
        queue[head] = i
        head += 1
    }
}

// The part of the NMI handler that sends the next cells. The two rows' addresses differ in bit 5.
interrupt fn send() {
    var n: u8 = PER_FRAME
    asm {
        bit $2002                   // the next write to $2006 is the high byte
    }
    while tail != head && n != 0 {
        var i: u8 = queue[tail]
        waiting[i] = false
        var t: u8 = first[i]
        nes.ppu.address = place_hi[i]
        nes.ppu.address = place_lo[i]
        nes.ppu.value = t
        nes.ppu.value = t + 1
        nes.ppu.address = place_hi[i]
        nes.ppu.address = place_lo[i] | 32
        nes.ppu.value = t + 2
        nes.ppu.value = t + 3
        tail += 1
        n -= 1
    }
}
```

```grousy
// check_cells.grousy
import nes
import cells

var waiting_1: u8
var waiting_2: u8

interrupt fn frame() {
    nes.vblank()
    cells.send()
    nes.scroll(0, 0)
}
data nmi_vector: u16 @ $FFFA = addr(frame)

fn main() {
    for i in 0..12 { cells.draw(i, 4) }
    cells.draw(3, 8)                // already in the queue: it is sent once, with the new tiles
    nes.ppu.ctrl = nes.NMI_ON
    nes.wait_frame()
    waiting_1 = cells.head - cells.tail
    nes.wait_frame()
    waiting_2 = cells.head - cells.tail
}
```

```json
// grousy.json
{ "builds": { "check_cells": { "target": "nes", "main": "check_cells.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

```console
$ grousy run --target nes check_cells.grousy --dump waiting_1 --dump waiting_2 --profile
Main returned: 120036 cycles (60453 in main), 2 interrupts
A=$00 X=$03 Y=$C3 SP=$FF PC=$C042
waiting_1 $0003 u8 = 2 ($02)
waiting_2 $0004 u8 = 0 ($00)
Functions (cycles include the functions they call):
  main                            1 calls      60453 cycles
  nes.wait_frame                  2 calls      59499 cycles
  frame                           2 calls       2685 cycles
  cells.send                      2 calls       1461 cycles
  cells.draw                     13 calls        564 cycles
  nes.scroll                      2 calls         48 cycles
; Per source line: bytes, the cycles of its instructions once each (+: a branch or page crossing adds more), how often its first instruction ran, and the cycles they took in the run.
...
```

The 12 cells take two vblanks, 10 and then 2. `cells.send` took 1,483 cycles in both together, so a
cell is about 120. With the DMA, 10 cells fit in a vblank.

Smashy smashy also sends each cell's attribute byte and four separate tiles. A cell then takes about
140 cycles, and it sends 9 a frame (fewer with the HUD or the palette). The last write came 1,953
cycles into vblank in its longest frame.

**A whole new screen** takes far longer than one vblank. Turn rendering **and the NMI** off, write it
all, turn the NMI on, and let the handler turn rendering on in the next vblank. Or draw it through the
queue with rendering on, and it appears over several frames (27 for smashy smashy's level of 240
cells).

## 5. Sprites

- **`nes.oam`** has 64 sprites, and `nes.vblank()` sends them all. `y` is the line **above** the
  sprite, so a sprite cannot start on line 0. Call `nes.hide_sprites()` once at the start: the
  startup code clears RAM, and a sprite with `y = 0` **is shown**, at the top left.
- **Build the buffer from the game's own positions once a frame,** and hide only the sprites used the
  last time and not now. Hiding all 64 each time costs more.
- **The handler can come while `main` builds the buffer.** Set a flag around the building, and let the
  handler leave out `nes.vblank()` while it is set (then also do not change the scroll that goes with
  the sprites). The PPU shows the old sprites for one more frame. But `nes.frames` then does not
  count either, so count the game's ticks in a variable of your own (section 8).
- **A part of the buffer for each object** is `addr(nes.oam[n].y)`, a constant address, given to an `inline fn`: it
  costs what the stores in place cost, with no pointer. Here an object of two sprites starts at sprite 9:

```grousy
// parts.grousy
import nes

const SHIP = 9                      // the ship's sprites are 9 and 10

inline fn place(at: ptr u8, x: u8, y: u8) {
    at[0] = y - 1                   // y, tile, attributes, x; then the next sprite
    at[3] = x
    at[4] = y - 1
    at[7] = x + 8
}

fn main() { place(addr(nes.oam[SHIP].y), 100, 60) }
```

```json
// grousy.json
{ "builds": { "parts": { "target": "nes", "main": "parts.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

- **8 x 16 sprites** (`nes.SPRITES_8X16`) need half as many sprites for a 16 x 16 object. Each is a pair
  of tiles, one above the other. Bit 0 of the sprite's tile number is the table (1 for `$1000`), so pair
  `n` of the table at `$1000` is `(n << 1) | 1`. `SPRITE_TILES_1000` does nothing in this mode.
- **8 sprites on a line.** The PPU leaves out the others, and the first in the buffer are the ones
  drawn. If the order never changes, the same object always disappears. Put the player first, and start
  the others from a different one each frame: on a crowded line they flicker, but none stays hidden.
  Objects that overlap also change places, so use this where the flicker matters less than a hidden
  enemy.
- **The edges.** `x` is one byte. Work out the position on the screen as a `u16` and leave out a sprite
  whose high byte is not 0. At the left edge a sprite then disappears all at once. (The right edge
  cuts sprites off.)

```grousy
// objects.grousy
import nes

const COUNT: u8 = 6                 // object 0 is the player

var x: [u16; COUNT]                 // in the level
var y: [u8; COUNT]                  // the first line
var pair: [u8; COUNT]               // the left half's pair of tiles; the right half's is the next
var palette: [u8; COUNT]
var building: bool                  // for the NMI handler: do not send the buffer now
var next: u8
var used: u8
var turn: u8 = 1                    // the object after the player

fn add(sx: u8, line: u8, p: u8, attributes: u8) {
    nes.oam[next].y = line - 1
    nes.oam[next].tile = (p << 1) | 1
    nes.oam[next].attributes = attributes
    nes.oam[next].x = sx
    next += 1
}

fn add_object(n: u8, camera: u16) {
    var sx: u16 = x[n] - camera
    if sx.hi == 0 { add(sx.lo, y[n], pair[n], palette[n]) }
    sx += 8
    if sx.hi == 0 { add(sx.lo, y[n], pair[n] + 1, palette[n]) }
}

// Makes the buffer, for a screen whose left edge is at camera.
fn build(camera: u16) {
    building = true
    next = 0
    add_object(0, camera)
    var n: u8 = turn
    for _ in 1..COUNT {
        add_object(n, camera)
        n += 1
        if n == COUNT { n = 1 }
    }
    turn += 1
    if turn == COUNT { turn = 1 }
    n = next
    while n < used {
        nes.oam[n].y = $FF
        n += 1
    }
    used = next
    building = false
}
```

```grousy
// check_objects.grousy
import nes
import objects

fn main() {
    nes.hide_sprites()
    for i in 0..objects.COUNT {
        objects.x[i] = (i as u16) << 6      // 0, 64, 128, ...
        objects.y[i] = 100
        objects.pair[i] = i << 1
        objects.palette[i] = i & 3
    }
    objects.build(60)                       // object 0 is off the left edge
    objects.build(60)
}
```

```json
// grousy.json
{ "builds": { "check_objects": { "target": "nes", "main": "check_objects.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

```console
$ grousy run --target nes check_objects.grousy --dump objects.used --dump 'nes.oam:16' --profile
Main returned: 63884 cycles (4296 in main)
A=$00 X=$1C Y=$C3 SP=$FF PC=$C046
objects.used $0002 u8 = 8 ($08)
nes.oam $0200 [nes.Sprite; 64] (16 bytes):
  $0200  63 09 02 44 63 0B 02 4C 63 0D 03 84 63 0F 03 8C
Functions (cycles include the functions they call):
  main                            1 calls       4296 cycles
  objects.build                   2 calls       2822 cycles
  objects.add_object             12 calls       2188 cycles
  objects.add                    16 calls       1056 cycles
  nes.hide_sprites                1 calls       1033 cycles
...
```

Seen from 60, object 0 is off the left edge (-60) and object 5 off the right one (260). Objects 1 to 4
are 8 sprites. In the second build object 2 comes first (x `$44` and `$4C`), and then 3 (`$84` and
`$8C`). The player would come before them. A build here takes about 1,700 cycles.

## 6. Scrolling

- **Two nametables side by side** (`vertical` mirroring) are 512 pixels that wrap. The scroll's `x` is
  one byte, and bit 0 of `nes.ppu.ctrl` (`nes.NAMETABLE_2400`) is its ninth. Write both every frame,
  in the handler, last in vblank.
- **A level up to 512 pixels wide** needs no drawing while it scrolls: draw it in both nametables once.
  Anything wider needs new columns of tiles as it scrolls. `examples/nes/scroll.grousy` and
  `caves.grousy` scroll over two nametables.
- **The camera** follows the player and stops at the level's ends:

```grousy
// camera.grousy
const WIDTH: u16 = 320              // the level's
const CAMERA_MAX: u16 = WIDTH - 256

var camera: u16
var scroll_x: u8                    // for the handler
var nametable: u8

fn follow(player_x: u16) {
    camera = 0
    if player_x > 120 {             // a 16-pixel player in the middle of the screen
        camera = player_x - 120
        if camera > CAMERA_MAX { camera = CAMERA_MAX }
    }
    scroll_x = camera.lo
    nametable = camera.hi & 1       // NAMETABLE_2400 is 1
}
```

```grousy
// check_camera.grousy
import camera

data places: [u16; 5] = [0, 120, 121, 184, 304]
var seen: [u8; 5]

fn main() {
    for i in 0..5 {
        camera.follow(places[i])
        seen[i] = camera.camera.lo
    }
}
```

```json
// grousy.json
{ "builds": { "check_camera": { "target": "nes", "main": "check_camera.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

```console
$ grousy run --target nes check_camera.grousy --dump seen
Main returned: 60121 cycles (538 in main)
A=$05 X=$04 Y=$C3 SP=$FF PC=$C042
seen $0200 [u8; 5] (5 bytes):
  $0200  00 00 01 40 40
```

- **Past the level's ends:** a few empty pixels there keep a player at the wall away from the screen's
  edge, which a television may hide. With a scroll of -8, for example, the left edge shows the second
  nametable's last column: `scroll_x` is 248, and `nametable` is 1.
- **A vertical shake** of the whole screen is the scroll's `y`: `240 - 2` moves the picture down 2 lines,
  and the top shows the nametable's last rows. Do not use 240 to 255, which show attribute bytes as
  tiles. Move the sprites by the same 2 lines, also sprite 0.

## 7. A part that does not scroll: sprite 0

For a score above a level that scrolls, the handler sets scroll 0 in vblank, waits until the PPU has
drawn the score, and sets the level's scroll. `nrom`, `uxrom` and `mmc1` have no interrupt for a line,
but the PPU sets a flag in `$2002` (`nes.SPRITE0_HIT`) when it first draws a pixel of **sprite 0** over
a pixel of the background, neither of color 0.

- **Where to put sprite 0.** It needs a background pixel that is always there: part of a letter or a
  line in the score's last row. With `nes.BEHIND_BG` and the same pixels as that part, it cannot be
  seen. Leave a row of empty tiles under the score, so that a scroll set a little late is not seen.
- **The flag stays set until the end of vblank.** In the handler, wait first until it is clear, then
  until it is set.
- **End both waits by themselves after some passes.** If rendering is off or the score is not drawn
  yet, there is no hit, and without a limit the handler never ends. Start waiting only once the score
  has been sent. `grousy run` has no hit, so without the limit this program would not run there.
- **Wait to the end of the line** before setting the scroll. The fine part of `x` changes at once, so
  the rest of the score's line would move.
- **Only `x` can be changed this way.** The scroll's `y`, written outside vblank with `$2005`, counts
  only from the next frame.
- **It costs time in every frame:** from the NMI to the hit. In smashy smashy, with the score on lines
  16 to 22, the handler takes about 5,000 cycles at 60 Hz. At 50 Hz it is about 10,000, since vblank
  is longer. Do other work in the handler first, such as the sound, so that less of that time is only
  waiting.

This program has a line of blocks that stays still, above stripes that scroll:

```grousy
// split.grousy
import nes

// Tile 0 is empty, 1 a block, 2 a stripe of 2 pixels; sprite tile 3 is the block's last row.
data tiles: [u8; 64] @ art = [
    0, 0, 0, 0, 0, 0, 0, 0,                         0, 0, 0, 0, 0, 0, 0, 0,
    $7E, $7E, $7E, $7E, $7E, $7E, $7E, 0,           0, 0, 0, 0, 0, 0, 0, 0,
    $C0, $C0, $C0, $C0, $C0, $C0, $C0, $C0,         0, 0, 0, 0, 0, 0, 0, 0,
    0, 0, 0, 0, 0, 0, $7E, 0,                       0, 0, 0, 0, 0, 0, 0, 0,
]
data PALETTE: [u8; 32] = [
    $0F, $30, $30, $30,  $0F, $30, $30, $30,  $0F, $30, $30, $30,  $0F, $30, $30, $30,
    $0F, $16, $16, $16,  $0F, $16, $16, $16,  $0F, $16, $16, $16,  $0F, $16, $16, $16,
]

const TRIES: u16 = 500
var scroll_x: u8
var missed: u8                      // frames in which a wait ended by itself

fn wait_hit() {
    var tries: u16 = TRIES
    while nes.ppu.status & nes.SPRITE0_HIT != 0 {
        tries -= 1
        if tries == 0 {
            missed += 1
            return
        }
    }
    tries = TRIES
    while nes.ppu.status & nes.SPRITE0_HIT == 0 {
        tries -= 1
        if tries == 0 {
            missed += 1
            return
        }
    }
    asm {
        ldx #24                     // about 120 cycles: to the end of the line
    .delay:
        dex
        bne .delay
    }
}

interrupt fn frame() {
    nes.vblank()
    nes.scroll(0, 0)
    wait_hit()
    nes.scroll(scroll_x, 0)
}
data nmi_vector: u16 @ $FFFA = addr(frame)

fn main() {
    nes.hide_sprites()
    nes.set_palette(addr(PALETTE))
    nes.ppu_fill($2000, 0, 2048)            // both nametables and their attributes
    nes.ppu_fill($2000 + 2 * 32, 1, 32)     // row 2: the part that stays still
    nes.ppu_fill($2000 + 4 * 32, 2, 26 * 32)
    nes.ppu_fill($2400 + 4 * 32, 2, 26 * 32)
    nes.oam[0].y = 2 * 8 - 1                // behind a block of row 2, and only its last row of pixels
    nes.oam[0].tile = 3
    nes.oam[0].attributes = nes.BEHIND_BG
    nes.oam[0].x = 40
    nes.ppu.ctrl = nes.NMI_ON
    nes.wait_frame()
    nes.render_on()
    while true {
        nes.wait_frame()
        scroll_x += 1
    }
}
```

```json
// grousy.json
{ "builds": { "split": { "target": "nes", "main": "split.grousy", "memory": { "chr": { "art": "$0000..=$1FFF" } }, "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

In Mesen the blocks stay still and the stripes move, at 60 and at 50 Hz, and no red pixel of the
sprite is seen.

## 8. 60 and 50 Hz

- **Tell them apart by timing a frame,** as `frame.grousy` does. The limit goes between the two counts
  for your own loop and handler. **Time it with a handler that does not wait for sprite 0:** that wait
  is longer at 50 Hz. Smashy smashy first timed a frame with the wait in it, and took a 50 Hz machine
  for a 60 Hz one. The loop's cycles also depend on whether its branch crosses a page, so check the
  limit again when the code around it changes.
- **For the same speed on both,** count the game's ticks in the handler, not the frames. A game made
  for 50 ticks a second leaves out one frame in six at 60 Hz. That also slightly changes how smoothly
  things move there. Give such a game's sound its steps by the tick too.
- **Count the ticks owed, not a flag,** so that a long tick takes its time from the next one. Limit the
  count (2, say), so that a long load is not followed by a burst of ticks.

```grousy
// pace.grousy
var ntsc: bool                      // set by the program
var skip: u8
var ticks: u8
volatile var owed: u8

// The part of the handler that counts ticks, 50 a second.
interrupt fn count() {
    if ntsc {
        skip += 1
        if skip == 6 {
            skip = 0
            return                  // no tick this frame
        }
    }
    ticks += 1
    if owed < 2 { owed += 1 }
}

fn wait_tick() {
    while owed == 0 { }
    owed -= 1
}
```

```grousy
// check_pace.grousy
import nes
import pace

interrupt fn frame() {
    nes.vblank()
    nes.scroll(0, 0)
    pace.count()
}
data nmi_vector: u16 @ $FFFA = addr(frame)

fn main() {
    pace.ntsc = true
    nes.ppu.ctrl = nes.NMI_ON
    for _ in 0..50 { pace.wait_tick() }
}
```

```json
// grousy.json
{ "builds": { "check_pace": { "target": "nes", "main": "check_pace.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

```console
$ grousy run --target nes check_pace.grousy --dump pace.ticks --dump nes.frames
Main returned: 1817330 cycles (1757747 in main), 59 interrupts
A=$01 X=$00 Y=$C3 SP=$FF PC=$C042
pace.ticks $0003 u8 = 50 ($32)
nes.frames $0000 u8 = 59 ($3B)
```

`owed -= 1` in `main` and `owed += 1` in the handler are safe together here: each is one `dec` or
`inc`, so the handler cannot come in the middle of one. Check that in the listing, as the compiler does
not promise it.

## 9. The pads and random numbers

- **`nes.pad(1)`** reads all 8 buttons, as bits. Read each pad once a tick and keep the result, so that
  all the game's code sees the same buttons. What was pressed this tick is `now & ~before`.
- **Read the pads in `main` or in the handler, not in both.** A read in the handler would break one
  that it interrupts.
- **The conventions:** A jumps or fires, B is the second action, and Start starts the game and pauses.
  A press of Start that begins a game must not pause it too. Testing for a new press, not a held
  button, takes care of that.
- **Random numbers need a seed from the player,** since the NES starts the same way each time and has
  no timer to read. Count reads of the pad, and also the passes of the loop that waits for the next
  tick, reading the pad in each pass, until a button that starts the game goes down. The second count
  has the time of the press inside the tick. Smashy smashy does this: 8 presses in one wait gave 8
  different seeds.

## 10. Sound

The APU's registers are `nes.apu`. Turn its channels on first: `nes.apu.status = $0F`.

| Channel | Registers | Use |
|---|---|---|
| Pulse 1 and 2 | `pulse1`, `pulse2` | tones, with 4 duty cycles (12.5%, 25%, 50%, 75%) and a volume |
| Triangle | `triangle` | bass; it has no volume |
| Noise | `noise` | hits and explosions: 16 pitches and a volume |

- **A volume you set yourself:** `$30` plus the volume (0-15) in register 0, with the duty cycle in bits
  6-7. The `$30` is a constant volume, and no length counter to stop the note. To fade a note, write
  a lower volume each tick.
- **The pitch** is an 11-bit timer, in registers 2 (low) and 3 (high). For a pulse channel it is
  `1789773 / (16 * Hz) - 1` at 60 Hz. At 50 Hz the CPU's clock is 1,662,607 Hz, so the same timer is
  7% lower, about a semitone. Work out a table of timers at compile time.
- **Write register 3 only when it changes** or to start a note: each write starts the wave again,
  which clicks. But write it once at the start, since it also loads the length counter, and the
  channel is silent until then.
- **Turn the sweep off** with `$08` in register 1. With 0, the sweep unit silences low notes.
- **Step the sound once a tick in the handler,** after its work in vblank. `main` only leaves a request
  in a byte, so it never writes the APU while the handler does.

```grousy
// sound.grousy
import nes

const CPU = 1789773                 // cycles a second at 60 Hz

// A jump: 180 Hz up to 320 Hz in 10 ticks.
const TICKS: u8 = 10
const fn timer(i: int) -> int {
    var hz = 180.0 + 140.0 * i / (TICKS - 1)
    return round(CPU / (16 * hz) - 1)
}
data timers: [u16; TICKS] = [timer(i) for i in 0..TICKS]

var request: bool
var at: u8 = TICKS                  // the next tick of the sound; TICKS when it is over
var high: u8                        // the last write to register 3

fn init() {
    nes.apu.frame_counter = $40     // no interrupts from it
    nes.apu.status = $0F
    nes.apu.pulse1[0] = $30         // volume 0
    nes.apu.pulse1[1] = $08         // no sweep
}

// The part of the handler that plays the sound, once a tick.
interrupt fn step() {
    if request {
        request = false
        at = 0
        high = $FF                  // a new note: register 3 is written
    }
    if at == TICKS {
        nes.apu.pulse1[0] = $30
        return
    }
    var t: u16 = timers[at]
    at += 1
    nes.apu.pulse1[2] = t.lo
    if t.hi != high {
        high = t.hi
        nes.apu.pulse1[3] = high
    }
    nes.apu.pulse1[0] = $B0 | 10    // 50%, volume 10
}
```

```grousy
// check_sound.grousy
import nes
import sound

interrupt fn frame() {
    nes.vblank()
    nes.scroll(0, 0)
    sound.step()
}
data nmi_vector: u16 @ $FFFA = addr(frame)

fn main() {
    sound.init()
    nes.ppu.ctrl = nes.NMI_ON
    sound.request = true
    for _ in 0..5 { nes.wait_frame() }
}
```

```json
// grousy.json
{ "builds": { "check_sound": { "target": "nes", "main": "check_sound.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

```console
$ grousy run --target nes check_sound.grousy --dump sound.at --dump sound.timers
Main returned: 209173 cycles (149585 in main), 5 interrupts
A=$04 X=$00 Y=$C3 SP=$FF PC=$C046
sound.at $0002 u8 = 5 ($05)
sound.timers $C0ED [u16; 10] (20 bytes):
  $C0ED  6C 3B 11 ED CD B1 98 82 6E 5D 02 02 02 01 01 01
  $C0FD  01 01 01 01
```

Nobody has listened to this example. Smashy smashy's sound works the same way. Its developer played
it in Mesen and, asked about the sound, found no problem.

## 11. A whole program: a ship moved by the pad

The pattern of `sprite.md`, on the NES: the logic in a module, checked in `grousy run`, then the program
with the hardware. The score is kept as one digit a byte, which needs no decimal mode, and each
digit is its own tile number (`digits.grousy`).

```grousy
// ship.grousy
import nes

const MIN_X: u8 = 8
const MAX_X: u8 = 240
const MIN_Y: u8 = 32                // under the score
const MAX_Y: u8 = 216

var x: u8 = 124
var y: u8 = 120
var score: [u8; 4] = [$30, $30, $30, $30]   // the digits' tiles, the highest first
var scored: bool                            // the score changed: the handler sends it
var before: u8

fn add_point() {
    for i in 3..=0 step -1 {
        score[i] += 1
        if score[i] != $3A { break }
        score[i] = $30              // carry into the next digit
    }
    scored = true
}

// One frame of movement from the pad's buttons. A new press of A is a point.
fn move(now: u8) {
    if now & nes.BTN_LEFT != 0 && x > MIN_X { x -= 1 }
    if now & nes.BTN_RIGHT != 0 && x < MAX_X { x += 1 }
    if now & nes.BTN_UP != 0 && y > MIN_Y { y -= 1 }
    if now & nes.BTN_DOWN != 0 && y < MAX_Y { y += 1 }
    if now & ~before & nes.BTN_A != 0 { add_point() }
    before = now
}
```

```grousy
// check.grousy
import nes
import ship

var after_right: u8
var after_up_left: u8

fn main() {
    for _ in 0..150 { ship.move(nes.BTN_RIGHT) }
    after_right = ship.x
    for _ in 0..100 { ship.move(nes.BTN_UP | nes.BTN_LEFT) }
    after_up_left = ship.y
    for _ in 0..100 {
        ship.move(nes.BTN_A)
        ship.move(nes.BTN_A)        // still held: no point
        ship.move(0)
    }
}
```

```json
// grousy.json
{ "builds": { "check": { "target": "nes", "main": "check.grousy", "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

```console
$ grousy run --target nes check.grousy --dump after_right --dump after_up_left --dump ship.x --dump ship.score
Main returned: 106145 cycles (46493 in main)
A=$00 X=$01 Y=$C3 SP=$FF PC=$C055
after_right $0004 u8 = 240 ($F0)
after_up_left $0005 u8 = 32 ($20)
ship.x $0000 u8 = 140 ($8C)
ship.score $0200 [u8; 4] (4 bytes):
  $0200  30 31 30 30
```

x stops at 240, y stops at 32, and x moves left 100 from 240 to 140. The 100 presses of A are 100
points: the score's tiles are those of 0100.

```grousy
// game.grousy
import nes
import digits
import ship

// Sprite tile 1: the ship, in color 1.
data ship_tile: [u8; 16] @ art + $10 = [$18, $3C, $7E, $FF, $7E, $3C, $18, 0,  0, 0, 0, 0, 0, 0, 0, 0]

const SCORE_AT = $2000 + 2 * 32 + 14

interrupt fn frame() {
    nes.vblank()
    if ship.scored {
        ship.scored = false
        asm {
            bit $2002               // the next write to $2006 is the high byte
        }
        nes.ppu.address = SCORE_AT >> 8
        nes.ppu.address = SCORE_AT & $FF
        for i in 0..len(ship.score) {
            nes.ppu.value = ship.score[i]
        }
    }
    nes.scroll(0, 0)
}
data nmi_vector: u16 @ $FFFA = addr(frame)

fn main() {
    nes.set_palette(addr(digits.PALETTE))
    nes.ppu_fill($2000, 0, 1024)            // the tiles and the attributes
    nes.hide_sprites()
    nes.oam[0].tile = 1
    nes.oam[0].attributes = 0
    ship.scored = true                      // the first frame shows the score
    nes.ppu.ctrl = nes.NMI_ON
    nes.wait_frame()
    nes.render_on()
    while true {
        nes.wait_frame()
        ship.move(nes.pad(1))
        nes.oam[0].x = ship.x
        nes.oam[0].y = ship.y - 1
    }
}
```

```json
// grousy.json
{ "builds": { "game": { "target": "nes", "main": "game.grousy", "memory": { "chr": { "art": "$0000..=$1FFF" } }, "cartridge": { "board": "nrom", "options": [ "vertical" ] } } } }
```

```console
$ grousy --target nes game.grousy
Wrote build/game/game.nes
Code and data: $C000-$C1F7, $FFFA-$FFFF (510 bytes)
Cartridge: nrom (mapper 0), vertical mirroring, 16 KB of PRG ROM at $C000-$FFFF, 8 KB of CHR ROM; the startup code copies 4 bytes of initial values to RAM
Variables in RAM: 260 bytes, up to $0303, from $0200, placed so that indexed reads do not cross a page: ship.score $0300
Aligned nes.oam: $0200 (@ align(256)), 0 bytes of padding before it
Program areas:
  $C000-$FFF9: 504 of 16378 bytes used
  $8000-$BFFF: 0 of 16384 bytes used
Chr area art $0000-$1FFF: 176 of 8192 bytes used
Loops whose branch back crosses a page (a cycle more on each pass):
  ship.add_point, ship.grousy:16: $C105 to $C0F5
Zero page:
$00  1  nes.frames
$01  1  ship.x
$02  1  ship.y
$03  1  ship.scored
$04  1  ship.before
$05  1  nes.pad.buttons
$05  2  nes.ppu_fill.dest
$05  2  nes.set_palette.p
$05  1  nes.wait_frame.f
$05  1  ship.move.now
$07  1  nes.ppu_fill.value
$08  2  nes.ppu_fill.n
$0A  1  nes.scroll.x
$0B  1  nes.scroll.y
```

- In Mesen the score is at the top and the ship in the middle of the screen.
- The handler can send the score while `main` adds a point. It may then show a half-changed number for
  a frame, but `scored` is set after the last digit, so the right one follows.
- For a larger game, add the queue of section 4, the objects of section 5, the camera of section 6
  and the split of section 7, one at a time, and check each in Mesen.
