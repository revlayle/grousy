# 9. NES

[Guide index](README.md) · previous: [8. Apple II](08-apple2.md) · next: [10. How Grousy programs behave](10-behavior.md)

## 9.1 The target

`--target nes` writes a `.nes` file, an iNES cartridge image that emulators and flash cartridges read. Every NES program is a cartridge, so its build in the project file ([1.2](01-getting-started.md#12-targets-and-project-files)) names the board (the cartridge's wiring) and its mirroring, `vertical` or `horizontal` (fixed by the wiring on `nrom` and `uxrom`, set by the startup code on `mmc1`): `"cartridge": { "board": "nrom", "options": [ "vertical" ] }`. A board or option the NES does not have is an error that lists those it has.

| Board | Program ROM | Tiles | Banks |
|---|---|---|---|
| `nrom` (mapper 0) | 16 or 32 KB at `$8000`, the size following from the program | 8 KB of ROM, a `chr` area | none |
| `uxrom` (mapper 2) | 16 KB banks at `$8000-$BFFF`; the last bank fixed at `$C000-$FFFF` | 8 KB of RAM, loaded by the program | up to 16 ([9.5](#95-rom-banks)) |
| `mmc1` (mapper 1) | as `uxrom`, plus 8 KB of RAM at `$6000-$7FFF` for variables | 8 KB of RAM, loaded by the program | up to 16 ([9.5](#95-rom-banks)) |

- Memory: code and `data` in ROM; variables in RAM at `$0200-$07FF`; all of zero page `$00-$FF` is free, since there is no OS. 2 KB of RAM is little, so frame sharing and zero page matter most. A global's initial value is kept in ROM and copied to RAM at startup. When the variables do not fit, use `mmc1` ([9.5](#95-rom-banks)).
- The startup code (the reset vector) turns interrupts and rendering off, selects bank 0 on `uxrom`, waits two frames for the PPU while it clears RAM, copies initial values and calls `main`. On `mmc1` it first sets the board up (bank 0, the mirroring, the RAM on), and it clears the board's RAM too. When `main` returns, the program stops in an endless loop and the NMI handler keeps running.
- The PPU, APU and controller registers at `$2000-$401F` are volatile with no keyword.
- The NES has no character set, so there is no default encoding: a program declares one for its tiles ([2.12](02-language.md#212-encodings)).
- The CPU has no decimal mode: `sed` does nothing, and the compiler warns about one in an `asm` block. The library's `bcd` has a NES version with the same results, so scores and `wide`'s and `float`'s decimal output work as elsewhere, more slowly ([5.5](05-library.md#55-bcd)).
- `program` in the build's `memory` is an error, since the board gives the code areas; `reserved` and `regions` narrow ROM and RAM as elsewhere ([3.2](03-memory.md#32-a-builds-memory-map)).
- A NES program needs a `main`: it is one cartridge image that starts at reset, so it cannot be a binary for another program to load ([3.3](03-memory.md#33-binaries-without-main)). To share code between Grousy programs, import a module.
- Run it in Mesen: `Mesen game.nes`. The `.mlb` file next to it gives Mesen the program's labels.

## 9.2 A first program

The build, in `grousy.json`, names the board and the tile ROM, a `chr` area in the PPU's addresses:

```jsonc
"hello": { "target": "nes", "main": "hello.grousy",
           "cartridge": { "board": "nrom", "options": [ "vertical" ] },
           "memory": { "chr": { "art": "$0000..=$1FFF" } } }
```

`hello.grousy`:

```
import nes

encoding tiles {
    '0'..='9' = $00
    'A'..='Z' = $0A
    ' '       = $24
}
default encoding tiles

data font @ art = include_bytes("font.chr")
data TITLE = "HELLO"
data PALETTE: [u8; 32] = [$0F, $30, $10, $00, $0F, $30, $10, $00, $0F, $30, $10, $00, $0F, $30, $10, $00,
                          $0F, $16, $27, $18, $0F, $16, $27, $18, $0F, $16, $27, $18, $0F, $16, $27, $18]

var x: u8 = 120

interrupt fn frame() {
    nes.vblank()                       // sprites by DMA, count the frame
    nes.scroll(0, 0)                   // last in vblank
}
data nmi_vector: u16 @ $FFFA = addr(frame)

fn main() {
    nes.set_palette(addr(PALETTE))     // rendering is off after the startup code
    nes.ppu_fill($2000, ' ', 960)
    nes.ppu_copy(addr(TITLE), $2000 + 12 * 32 + 13, len(TITLE))
    nes.hide_sprites()
    nes.oam[0].y = 100
    nes.oam[0].tile = 'A'
    nes.render_on()
    nes.ppu.ctrl = nes.NMI_ON
    while true {
        nes.wait_frame()
        var b = nes.pad(1)
        if b & nes.BTN_LEFT != 0 { x -= 1 }
        if b & nes.BTN_RIGHT != 0 { x += 1 }
        nes.oam[0].x = x
    }
}
```

This is how most NES games are built: game logic in `main`, PPU work in the NMI handler. `nes.vblank()` is a part ([2.9](02-language.md#29-interrupts)) of your handler that sends the sprite buffer `nes.oam` to the PPU and counts the frame, and `nes.wait_frame()` waits for that count to change. `nes.scroll` comes last in vblank, since writing the PPU address changes the scroll position.

**Writing PPU memory** (palettes, nametables, CHR RAM). Turning rendering off is not enough once the NMI is on. `nes.ppu_address` makes two writes, and `ppu_copy`, `ppu_fill` and `set_palette` each start with it. If the NMI comes between the two, the handler's `nes.scroll` resets the PPU's address latch. The address is then not set, and the data goes to the wrong place. This is rare, so it is hard to find. Write in one of these ways:

| When | How |
|---|---|
| At startup | Before turning the NMI on, as the program above does. Rendering is already off |
| Later, from `main` | Turn rendering off. Then either turn the NMI off until the writes are done, or leave it on, call `nes.wait_frame()` just before setting the first address, and set any others well before the next NMI |
| With rendering on | From the NMI handler, after `nes.vblank()` and before `nes.scroll()`, short enough to finish in vblank. `main` is too late: `wait_frame()` returns after the handler has set the scroll position, and `main`'s writes would change it |

For example, this function draws a new screen with the NMI on:

```
fn redraw() {
    nes.render_off()
    nes.wait_frame()                   // returns just after the handler, far from the next NMI
    nes.ppu_fill($2000, ' ', 960)      // sets its address at once
    nes.ppu_copy(addr(TITLE), $2000 + 12 * 32 + 13, len(TITLE))
    nes.wait_frame()                   // the handler sets the scroll position again
    nes.render_on()
}
```

The fill takes about 12,400 cycles, so the second address is set well before the next NMI: one comes every 29,781 cycles.

- **A handler that sets the PPU address or uses `ppu.value`** can also break `main`'s data, not only its address. Turn the NMI off for both.
- **While the NMI is off**, `nes.frames` does not count, so `nes.wait_frame()` never returns.
- **Turning the NMI back on:** `ppu.ctrl` cannot be read, so write all its bits (`nes.NMI_ON | nametable`), not only `NMI_ON`. If the vblank flag is still set, the NMI comes at once.
- **Before turning rendering back on**, with the NMI on, call `nes.wait_frame()`, so that the handler has set the scroll position again.

## 9.3 Interrupt vectors

The 6502 takes its handlers' addresses from `$FFFA` (NMI), `$FFFC` (reset) and `$FFFE` (IRQ). On the NES these are bytes of the cartridge, so the program sets them when the image is built, with `data`:

```
data nmi_vector: u16 @ $FFFA = addr(frame)
```

- Each must be the address of an `interrupt fn` or `asm fn`; a plain `fn` ends with `rts` and is an error. A vector the program does not set points to an `rti`. On `uxrom` and `mmc1` the vectors you set are in the fixed bank.
- Reset is the compiler's: `data` at `$FFFC` is an error, since the program starts in `main` after the startup code.
- A vector may not point into a bank area: an interrupt can come with any bank selected. Keep the handler in the fixed bank, and call bank code from it through an interface ([9.5](#95-rom-banks)).
- A handler that changes at run time is a fixed handler that jumps through a variable.

## 9.4 Tiles

On `nrom` a `chr` line declares the tile ROM, with a name of your choice, and `data` placed there goes into it: `@ art` in order from the start, `@ art + $1000` at an offset, which is also the PPU address when the area starts at `$0000`. Any initializer works, `include_bytes` or a table from a `const fn`; a tile is 16 bytes (bitplane 0, then bitplane 1). The CPU cannot read it, so code may use only `addr(font)`, its PPU address, and `len(font)`; `font[i]` is an error.

On `uxrom` and `mmc1` the tiles are in CHR RAM, empty at power-on: they are ordinary `data` in a bank, which the program copies to the PPU with `nes.ppu_copy(addr(tiles), $0000, len(tiles))`. A `chr` area is an error there.

## 9.5 ROM banks

Banks work like overlays ([3.5](03-memory.md#35-overlays)), except that the board switches a bank in instead of loading a file. Modules are placed in a bank on their import, a call into a bank is a plain `jsr`, and the program selects the bank first. The build declares the bank area, and the main file places modules in its banks on their imports. From `examples/nes/`:

```jsonc
"scroll": { "target": "nes", "main": "scroll.grousy",
            "cartridge": { "board": "uxrom", "options": [ "vertical" ] },
            "memory": { "banks": { "world": "$8000..=$BFFF" } } }
```
```
import nes
import uxrom
import art @ world[ART]          // bank 0: the graphics and the code that loads them
import motion @ world[MOTION]    // bank 1: the sprites' motion

const ART = 0
const MOTION = 1

fn main() {
    uxrom.select(ART)
    art.load()                   // jsr into bank 0
    uxrom.select(MOTION)
    ...
    motion.update()
}
```

- Code in the fixed bank (the main file, the library, modules imported without `@`) is always visible. Modules in the same bank may call each other and use each other's `data`; calls and data uses between two banks of one area are errors, since they are never visible together. The bank is on the import only, not on single functions; a binary file goes in a bank through a module that holds its `data` line.
- A bank's global variables are in RAM, with initial values set at startup.
- The image has as many banks as the highest number used needs, with the fixed bank, rounded up to a power of two (up to 16). A named constant used both on the import and in the board's `select` keeps the two in step.
- `uxrom.select(n)` writes through a table in the fixed bank, since the board sees the ROM's byte as well as the CPU's (a bus conflict). `mmc1.select(n)` is five writes, 28 cycles and the `rts`.
- `implements` ([3.6](03-memory.md#36-overlay-interfaces)) works for banks too, with each implementing module in its own bank. An NMI handler can then call whichever bank is selected:

```
import level1 @ levels[0] implements level_api
import level2 @ levels[1] implements level_api

interrupt fn frame() {
    nes.vblank()
    level_api.on_frame()         // jsr $8000: the selected bank's version
}
```

Which bank is selected is not checked ([10.9](10-behavior.md#109-overlays-and-banks)).

**MMC1** is for a game whose variables do not fit in the NES's 2 KB, such as one with a large map. It has the same banks as `uxrom`; the build names `"board": "mmc1"` with `vertical` or `horizontal`, and the program imports `mmc1` in place of `uxrom`:

```jsonc
"caves": { "target": "nes", "main": "caves.grousy",
           "cartridge": { "board": "mmc1", "options": [ "vertical" ] },
           "memory": { "banks": { "world": "$8000..=$BFFF" } } }
```
```
import nes
import mmc1
import art @ world[ART]

const ART = 0

var cave: [u8; 1920]             // does not fit in $0200-$07FF, so it goes to $6000

fn main() {
    mmc1.select(ART)
    art.load()
    ...
}
```

- **Variables use two memories**, which cost the same cycles. If everything outside zero page fits in `$0200-$07FF`, it goes there. If not, all the functions' locals go there together (or all in `$6000-$7FFF`, if they do not fit). Then each global, in order, goes in `$0200-$07FF` if it still fits, and in `$6000-$7FFF` if not. No variable is split. "Fits" counts alignment and the page placement that stops indexed reads from crossing a page. If the variables do not fit that way, or a fixed-address variable is in the way, the compiler tries again without the page placement. To choose a variable's place yourself, use an address or a region ([3.2](03-memory.md#32-a-builds-memory-map)). The report shows how much of each memory is used. There is no battery, so nothing is saved.
- **The last 16 bytes of every bank are the compiler's**: MMC1 may start with any bank at `$C000`, so every bank ends with a short reset routine and the vectors. A module can use `$8000-$BFEF`, 16,368 bytes of its bank. The bank area is still `$8000..=$BFFF`, and the report shows the room a module has. In the fixed bank, `data` may set the NMI and IRQ vectors there; on the reset routine it is an error.
- **Select banks in `main` only.** An interrupt that selects a bank between the five writes would break the switch, so an interrupt handler that reaches `mmc1.select` is an error. It names the calls (`frame -> tick -> mmc1.select`). Calls through an address are not checked ([10.9](10-behavior.md#109-overlays-and-banks)).
- Not built: CHR banks, mirroring changed at run time, and saves.

## 9.6 The `nes` library

| Name | Purpose |
|---|---|
| `ppu`, `apu` | The registers as structs: `nes.ppu.ctrl`, `mask`, `status`, `scroll`, `address`, and `value` for PPUDATA |
| `NMI_ON`, `SHOW_BG`, `VBLANK`, ... | The registers' bits |
| `oam: [Sprite; 64]`, `hide_sprites()` | The sprite buffer (`y`, `tile`, `attributes`, `x`; a `y` of 239 or more hides a sprite), page-aligned for DMA |
| `vblank()`, `wait_frame()`, `frames` | The frame loop |
| `ppu_address`, `ppu_copy`, `ppu_fill`, `set_palette`, `scroll`, `render_on`, `render_off` | PPU memory and the display |
| `pad(n)`, `BTN_A` ... `BTN_RIGHT` | The buttons of pad 1 or 2 |

`uxrom` (`import uxrom`) and `mmc1` (`import mmc1`) each have `select(n)` for their board; importing the other board's module is an error. Not built yet: sound and text helpers.

## 9.7 `grousy run` on the NES

The built-in emulator models PPU memory and sprite memory, not pixels: writes through `$2006`/`$2007` go to a 16 KB PPU memory, and DMA to the 256-byte OAM. `$2002` reports vblank from the start of each frame until a read or the end of vblank, an NMI comes every frame when bit 7 of `$2000` is set (at once if it is set during vblank), a `brk` runs your IRQ handler if you set one, and writes to the UxROM latch switch the bank at `$8000`. For MMC1 it models the shift register, the program ROM's bank modes, the mirroring and the board's RAM, but not CHR banks. The controllers read as no buttons. `--screen` shows nametable 0, each tile as the character the program's default encoding gives it. Graphics are checked in Mesen.

## 9.8 Examples

In `examples/nes/`: `hello.grousy` (a font in CHR ROM and a line of text, on NROM), `scroll.grousy` with `art.grousy` and `motion.grousy` (a scrolling background and bouncing sprites, on UxROM with code in two banks), `caves.grousy` with `cavemap.grousy`, `cavegen.grousy` and `cavedraw.grousy` (random caves that scroll, on MMC1 with code in two banks and 3,840 bytes of maps in the board's RAM). [`examples/smashy-smashy/`](../../examples/smashy-smashy/README.md) is a complete game, with a front end for each machine ([14](14-several-machines.md)); on the NES it scrolls a playfield wider than the screen under a still score line, on MMC1.

## 9.9 Techniques for games

What smashy smashy's NES version needed, in short; the skill's NES page, [`nes.md`](../../.claude/skills/grousy/nes.md), has each in full, with compiled examples and measurements.

**The frame's cycles.**

| | 60 Hz (NTSC) | 50 Hz (PAL) |
|---|---|---|
| A frame | 29,781 cycles | 33,248 cycles |
| Its vertical blank | 2,273 cycles | 7,459 cycles |

The picture costs the CPU nothing; only the sprite DMA stops it (513 cycles in each vblank). So there is plenty of time for the game, and little for changing the screen: after the DMA and the handler's start, about 1,500 cycles of a 60 Hz vblank are left for PPU memory. Write for that, since a 50 Hz clone's NMI comes only 20 lines before the picture.

**Changing the screen.** Keep a queue of changes in RAM (tiles, a row of the score, the palette), and let the NMI handler send as many as fit, after `nes.vblank()` and before `nes.scroll()`: the game logic in `main` never touches the PPU while rendering is on ([9.2](#92-a-first-program)). Unroll the copy of a row with a generator ([4.3](04-compile-time.md#43-generators)) when it must fit.

**A still score over a scrolling playfield: sprite 0.** The boards have no line interrupt, but the PPU sets `nes.SPRITE0_HIT` in `ppu.status` when it first draws a pixel of sprite 0 over a background pixel, neither of colour 0. Put sprite 0, behind the background (`nes.BEHIND_BG`), on a pixel of the score's last row. The handler sets scroll 0, waits until the flag is clear (it stays set until the end of vblank), then until it is set, then to the end of the line, and sets the playfield's scroll. End both waits after a set number of passes, or a frame with no hit (rendering off, the score not drawn yet, or `grousy run`, which has none) never ends. The wait costs time in every frame: about 5,000 cycles from the NMI at 60 Hz in smashy smashy, 10,000 at 50 Hz. Only `x` can change this way.

**60 and 50 Hz.** Tell them apart by timing a frame at the start (count a loop's passes between two `nes.frames`), with a handler that does not wait for sprite 0, whose wait is longer at 50 Hz. For the same speed on both, count the game's ticks in the handler, leaving out one frame in six at 60 Hz, and count the ticks owed, not a flag, so a long tick borrows from the next ([14.3](14-several-machines.md#143-the-games-speed)).

**Sound.** There is no sound library yet; the APU's registers are `nes.apu`. Turn the channels on with `nes.apu.status = $0F`. For a pulse channel, register 0 is the duty cycle in bits 6-7 plus `$30` plus the volume (0-15), and registers 2 and 3 are the 11-bit timer, `1789773 / (16 * Hz) - 1` at 60 Hz (about a semitone lower at 50 Hz). Write register 3 only to start a note, since each write restarts the wave and clicks. Step the sound once a tick from the handler, from tables made at compile time.

**Random numbers.** There is no random register: count the frames, or the passes of a wait, until the player presses a button, and seed `random` with the count.
