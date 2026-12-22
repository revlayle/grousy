# 9. NES

[Guide index](README.md) · previous: [8. Apple II](08-apple2.md) · next: [10. How Grousy programs behave](10-behavior.md)

## 9.1 The target

`--target nes` writes a `.nes` file, an iNES cartridge image that emulators and flash cartridges read. Every NES program is a cartridge. Thus its build in the project file ([1.2](01-getting-started.md#12-targets-and-project-files)) names the board (the cartridge's wiring) and its mirroring, `vertical` or `horizontal`. On `nrom` and `uxrom`, the wiring sets the mirroring. On `mmc1`, the startup code sets it. For example: `"cartridge": { "board": "nrom", "options": [ "vertical" ] }`. A board or option that the NES does not have is an error, which lists the boards or options that it has.

| Board | Program ROM | Tiles | Banks |
|---|---|---|---|
| `nrom` (mapper 0) | 16 or 32 KB at `$8000`. The program decides the size | 8 KB of ROM, a `chr` area | none |
| `uxrom` (mapper 2) | 16 KB banks at `$8000-$BFFF`. The last bank is fixed at `$C000-$FFFF` | 8 KB of RAM, which the program loads | up to 16 ([9.5](#95-rom-banks)) |
| `mmc1` (mapper 1) | As `uxrom`, plus 8 KB of RAM at `$6000-$7FFF` for variables | 8 KB of RAM, which the program loads | up to 16 ([9.5](#95-rom-banks)) |

- Memory: code and `data` in ROM, and variables in RAM at `$0200-$07FF`. All of zero page, `$00-$FF`, is free, because there is no OS. 2 KB of RAM is not much, so frame sharing and zero page are most important. The initial value of a global is in ROM, and the startup code copies it to RAM. When the variables do not fit, use `mmc1` ([9.5](#95-rom-banks)).
- The startup code (the reset vector) does these steps:
  1. It turns interrupts and rendering off.
  2. On `uxrom`, it selects bank 0. On `mmc1`, it sets the board up first (bank 0, the mirroring, the RAM on), and also clears the board's RAM.
  3. It waits two frames for the PPU while it clears RAM.
  4. It copies initial values and calls `main`.

  When `main` returns, the program stops in an endless loop, and the NMI handler continues to run.
- The PPU, APU and controller registers at `$2000-$401F` are volatile without a keyword.
- The NES has no character set, so there is no default encoding. A program declares an encoding for its tiles ([2.12](02-language.md#212-encodings)).
- The CPU has no decimal mode. `sed` does nothing, and the compiler warns about it in an `asm` block. The library's `bcd` has a NES version with the same results. Thus scores, and the decimal output of `wide` and `float`, work as on the other machines, but more slowly ([5.5](05-library.md#55-bcd)).
- `program` in the build's `memory` is an error, because the board gives the code areas. `reserved` and `regions` make ROM and RAM smaller, as on the other machines ([3.2](03-memory.md#32-a-builds-memory-map)).
- A NES program needs a `main`. It is one cartridge image that starts at reset, so it cannot be a binary for a different program to load ([3.3](03-memory.md#33-binaries-without-main)). To share code between Grousy programs, import a module.
- To run the program in Mesen, use `Mesen build/nes/game.nes` ([1.4](01-getting-started.md#14-running-a-program)). The `.mlb` file next to it gives the program's labels to Mesen.

## 9.2 A first program

The build, in `grousy.json`, names the board and the tile ROM. The tile ROM is a `chr` area in the PPU's addresses:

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

Most NES games have this structure: game logic in `main`, and PPU work in the NMI handler. `nes.vblank()` is a part ([2.9](02-language.md#29-interrupts)) of your handler. It sends the sprite buffer `nes.oam` to the PPU and counts the frame. `nes.wait_frame()` waits for that count to change. `nes.scroll` comes last in vblank, because a write to the PPU address changes the scroll position.

**Writing PPU memory** (palettes, nametables, CHR RAM). When the NMI is on, it is not sufficient to turn rendering off. `nes.ppu_address` makes two writes, and `ppu_copy`, `ppu_fill` and `set_palette` each start with it. If the NMI comes between the two writes, the handler's `nes.scroll` resets the PPU's address latch. The address is then not set, and the data goes to the wrong location. This is rare, so it is difficult to find. Use one of these methods:

| When | How |
|---|---|
| At startup | Write before you turn the NMI on, as the program above does. Rendering is already off |
| Later, from `main` | Turn rendering off. Then turn the NMI off until the writes are complete. Alternatively, leave the NMI on, call `nes.wait_frame()` directly before you set the first address, and set all other addresses long before the next NMI |
| With rendering on | Write from the NMI handler, after `nes.vblank()` and before `nes.scroll()`. The writes must be short enough to finish in vblank. `main` is too late: `wait_frame()` returns after the handler set the scroll position, and the writes from `main` would change it |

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

The fill takes about 12,200 cycles, and an NMI comes every 29,781 cycles. Thus the second address is set long before the next NMI.

- **A handler that sets the PPU address or uses `ppu.value`** can also break the data from `main`, not only its address. Turn the NMI off for both.
- **While the NMI is off**, `nes.frames` does not count, so `nes.wait_frame()` never returns.
- **When you turn the NMI on again:** the program cannot read `ppu.ctrl`. Thus write all its bits (`nes.NMI_ON | nametable`), not only `NMI_ON`. If the vblank flag is still set, the NMI comes immediately.
- **Before you turn rendering on again** with the NMI on, call `nes.wait_frame()`. This makes sure that the handler set the scroll position again.

## 9.3 Interrupt vectors

The 6502 gets the addresses of its handlers from `$FFFA` (NMI), `$FFFC` (reset) and `$FFFE` (IRQ). On the NES these are bytes of the cartridge. Thus the program sets them with `data` when the compiler makes the image:

```
data nmi_vector: u16 @ $FFFA = addr(frame)
```

- Each vector must be the address of an `interrupt fn` or `asm fn`. A plain `fn` ends with `rts`, so it is an error. A vector that the program does not set points to an `rti`. On `uxrom` and `mmc1`, the vectors that you set are in the fixed bank.
- The reset vector belongs to the startup file. `data` at `$FFFC` in your program is an error, because the program starts in `main` after the startup code. To change the startup code, give the build a startup file of its own ([15.6](15-platform-packages.md#156-startup-files)).
- A vector cannot point into a bank area, because an interrupt can come while any bank is selected. Keep the handler in the fixed bank, and call bank code from it through an interface ([9.5](#95-rom-banks)).
- For a handler that changes at runtime, use a fixed handler that jumps through a variable.

## 9.4 Tiles

On `nrom`, a `chr` line declares the tile ROM, with a name that you choose. `data` placed there goes into the tile ROM. `@ art` puts data in order from the start. `@ art + $1000` puts it at an offset, which is also the PPU address when the area starts at `$0000`. Any initializer works: `include_bytes`, or a table from a `const fn`. A tile is 16 bytes (bitplane 0, then bitplane 1). The CPU cannot read the tile ROM. Thus code can use only `addr(font)`, its PPU address, and `len(font)`. `font[i]` is an error.

On `uxrom` and `mmc1`, the tiles are in CHR RAM, which is empty at power-on. They are ordinary `data` in a bank. The program copies them to the PPU with `nes.ppu_copy(addr(tiles), $0000, len(tiles))`. A `chr` area is an error on these boards.

## 9.5 ROM banks

Banks work as overlays do ([3.5](03-memory.md#35-overlays)), but the board switches a bank in instead of loading a file. The import of a module puts it in a bank. A call into a bank is a plain `jsr`, and the program selects the bank first. The build declares the bank area, and the main file puts modules in its banks on their imports. From `examples/nes/`:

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

- Code in the fixed bank is always visible. This is the main file, the library, and modules imported without `@`. Modules in the same bank can call each other and use each other's `data`. Calls and data uses between two banks of one area are errors, because the two banks are never visible together. The bank is only on the import, not on single functions. To put a binary file in a bank, use a module that holds its `data` line.
- A bank's global variables are in RAM. The startup code sets their initial values.
- The number of banks in the image is enough for the highest bank number used, plus the fixed bank, rounded up to a power of two (up to 16). Use a named constant both on the import and in the board's `select`, so that the two always agree.
- `uxrom.select(n)` writes through a table in the fixed bank, because the board sees the ROM's byte and the CPU's byte (a bus conflict). `mmc1.select(n)` is five writes, 28 cycles, and the `rts`.
- `implements` ([3.6](03-memory.md#36-overlay-interfaces)) also works for banks, with each implementing module in its own bank. An NMI handler can then call the bank that is selected:

```
import level1 @ levels[0] implements level_api
import level2 @ levels[1] implements level_api

interrupt fn frame() {
    nes.vblank()
    level_api.on_frame()         // jsr $8000: the selected bank's version
}
```

The compiler does not check which bank is selected ([10.9](10-behavior.md#109-overlays-and-banks)).

**MMC1** is for a game whose variables do not fit in the NES's 2 KB, such as a game with a large map. It has the same banks as `uxrom`. The build names `"board": "mmc1"` with `vertical` or `horizontal`, and the program imports `mmc1` instead of `uxrom`:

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

- **Variables use two memories**, which cost the same cycles. The compiler puts them in this way:
  1. If everything outside zero page fits in `$0200-$07FF`, it goes there.
  2. If not, all the functions' locals go there together. If they do not fit, they all go in `$6000-$7FFF`.
  3. Then each global, in order, goes in `$0200-$07FF` if it still fits, and in `$6000-$7FFF` if not.

  The compiler never splits a variable. "Fits" includes alignment, and the page placement that stops indexed reads from crossing a page. If the variables do not fit in this way, or a fixed-address variable is in the way, the compiler tries again without the page placement. To choose the location of a variable yourself, use an address or a region ([3.2](03-memory.md#32-a-builds-memory-map)). The report shows how much of each memory is in use. There is no battery, so nothing is saved.
- **The last 16 bytes of every bank belong to the board.** MMC1 can start with any bank at `$C000`. Thus every bank ends with a short reset routine and the vectors. A module can use `$8000-$BFEF`, 16,368 bytes of its bank. The bank area is still `$8000..=$BFFF`, and the report shows the space that a module has. In the fixed bank, `data` can set the NMI and IRQ vectors there. `data` on the reset routine is an error.
- **Select banks only in `main`.** An interrupt that selects a bank between the five writes would break the switch. Thus an interrupt handler that gets to `mmc1.select` is an error. The error names the calls (`frame -> tick -> mmc1.select`). The compiler does not check calls through an address ([10.9](10-behavior.md#109-overlays-and-banks)).
- Not built: CHR banks, mirroring that changes at runtime, and saves.

## 9.6 The `nes` library

| Name | Purpose |
|---|---|
| `ppu`, `apu` | The registers as structs: `nes.ppu.ctrl`, `mask`, `status`, `scroll`, `address`, and `value` for PPUDATA |
| `NMI_ON`, `SHOW_BG`, `VBLANK`, ... | The registers' bits |
| `oam: [Sprite; 64]`, `hide_sprites()` | The sprite buffer (`y`, `tile`, `attributes`, `x`), page-aligned for DMA. A `y` of 239 or more hides a sprite |
| `vblank()`, `wait_frame()`, `frames` | The frame loop |
| `ppu_address`, `ppu_copy`, `ppu_fill`, `set_palette`, `scroll`, `render_on`, `render_off` | PPU memory and the display |
| `pad(n)`, `BTN_A` ... `BTN_RIGHT` | The buttons of pad 1 or 2 |

`uxrom` (`import uxrom`) and `mmc1` (`import mmc1`) each have `select(n)` for their board. An import of the other board's module is an error. Not built yet: sound and text helpers.

## 9.7 `grousy run` on the NES

The built-in emulator models PPU memory and sprite memory, not pixels. Writes through `$2006`/`$2007` go to a 16 KB PPU memory, and DMA goes to the 256-byte OAM. The emulator also does these things:

- `$2002` reports vblank from the start of each frame until a read or the end of vblank.
- An NMI comes in every frame when bit 7 of `$2000` is set. If the program sets the bit during vblank, the NMI comes immediately.
- A `brk` runs your IRQ handler, if you set one.
- Writes to the UxROM latch switch the bank at `$8000`.
- For MMC1, it models the shift register, the bank modes of the program ROM, the mirroring and the board's RAM, but not CHR banks.

The controllers read as no buttons. `--screen` shows nametable 0, with each tile as the character that the program's default encoding gives it. Check graphics in Mesen.

## 9.8 Examples

In `examples/nes/`:

- `hello.grousy`: a font in CHR ROM and a line of text, on NROM.
- `scroll.grousy` with `art.grousy` and `motion.grousy`: a scrolling background and sprites that bounce, on UxROM with code in two banks.
- `caves.grousy` with `cavemap.grousy`, `cavegen.grousy` and `cavedraw.grousy`: random caves that scroll, on MMC1 with code in two banks and 3,840 bytes of maps in the board's RAM.

[`examples/smashy-smashy/`](../../examples/smashy-smashy/README.md) is a complete game, with a front end for each machine ([14](14-several-machines.md)). On the NES, it scrolls a playfield wider than the screen under a score line that does not move, on MMC1.

## 9.9 Techniques for games

This section gives a short summary of what the NES version of smashy smashy needed. The skill's NES page, [`nes.md`](../../.claude/skills/grousy/nes.md), gives each topic in full, with compiled examples and measurements.

**The frame's cycles.**

| | 60 Hz (NTSC) | 50 Hz (PAL) |
|---|---|---|
| A frame | 29,781 cycles | 33,248 cycles |
| Its vertical blank | 2,273 cycles | 7,459 cycles |

The picture costs the CPU nothing. Only the sprite DMA stops it (513 cycles in each vblank). Thus there is much time for the game, and little time to change the screen. After the DMA and the start of the handler, about 1,500 cycles of a 60 Hz vblank remain for PPU memory. Write for that number, because on a 50 Hz clone the NMI comes only 20 lines before the picture.

**Changing the screen.** Keep a queue of changes in RAM (tiles, a row of the score, the palette). Let the NMI handler send as many as fit, after `nes.vblank()` and before `nes.scroll()`. Thus the game logic in `main` never touches the PPU while rendering is on ([9.2](#92-a-first-program)). When the copy of a row must fit, unroll it with a generator ([4.3](04-compile-time.md#43-generators)).

**A score that does not move over a scrolling playfield: sprite 0.** The boards have no line interrupt. But the PPU sets `nes.SPRITE0_HIT` in `ppu.status` when it first draws a pixel of sprite 0 over a background pixel, if neither pixel has color 0. Put sprite 0 behind the background (`nes.BEHIND_BG`), on a pixel of the last row of the score. The handler does these steps:

1. It sets scroll 0.
2. It waits until the flag is clear. The flag stays set until the end of vblank.
3. It waits until the flag is set.
4. It waits until the end of the line.
5. It sets the scroll of the playfield.

Stop both waits after a set number of passes. If you do not, a frame with no hit never ends. A frame has no hit when rendering is off, when the score is not drawn yet, or in `grousy run`, which has no hits. The wait costs time in every frame. In smashy smashy, it is about 5,000 cycles from the NMI at 60 Hz, and 10,000 at 50 Hz. Only `x` can change in this way.

**60 and 50 Hz.** To find which one the machine is, time a frame at the start: count the passes of a loop between two changes of `nes.frames`. Use a handler that does not wait for sprite 0, because that wait is longer at 50 Hz. For the same speed on both, count the game's ticks in the handler, and leave out one frame in six at 60 Hz. Count the ticks owed, not a flag, so that a long tick borrows from the next ([14.3](14-several-machines.md#143-the-games-speed)).

**Sound.** There is no sound library yet. The APU's registers are `nes.apu`. Turn the channels on with `nes.apu.status = $0F`. For a pulse channel, register 0 is the duty cycle in bits 6-7, plus `$30`, plus the volume (0-15). Registers 2 and 3 are the 11-bit timer, `1789773 / (16 * Hz) - 1` at 60 Hz (about a semitone lower at 50 Hz). Write register 3 only to start a note, because each write restarts the wave and makes a click. Step the sound one time each tick from the handler, from tables made at compile time.

**Random numbers.** There is no random register. Count the frames, or the passes of a wait, until the player pushes a button, and seed `random` with the count.
