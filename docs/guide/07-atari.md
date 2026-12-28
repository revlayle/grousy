# 7. Atari 8-bit

[Guide index](README.md) · previous: [6. Commodore 64](06-c64.md) · next: [8. Apple II](08-apple2.md)

## 7.1 The target

`--target atari` builds for every Atari 8-bit with 48 KB or more: the 800, a 400 expanded to 48 KB, and every XL and XE, with the 800's OS or the XL/XE OS. The program is a `.xex` of load segments, one for each used area, with a run address. DOS, or Altirra, loads and starts it.

- Memory: code from `$2000`, above DOS. Variables up to `$BC1F`, below the screen that the OS sets up. Zero page `$80-$FF`. A 64 KB XL/XE gives no more space, because its extra 16 KB is under the OS ROM, which Grousy programs keep.
- The startup code zeroes globals, copies initial values and calls `main`. When `main` returns, the program stops in an endless loop. `atari.exit()` returns to DOS.
- These are volatile without a keyword: the OS's frame clock, attract mode, page 2 (vectors, shadow registers, controllers) and the chips at `$D000-$D7FF`.
- Strings are ATASCII. `atari_screen"..."` gives the codes that screen memory takes.
- The library calls only the OS's documented entry points and never writes PORTB, so it works on every model. For a machine with 16 KB, give the build a smaller program area: `"memory": { "program": [ "$2000..=$3BFF" ] }` ([3.2](03-memory.md#32-a-builds-memory-map)).
- To run the program in Altirra, use `Altirra64 build/atari/game.xex` ([1.4](01-getting-started.md#14-running-a-program)). The `.lbl` file next to it gives the program's labels to Altirra's debugger. Check on an 800 with 48 KB and on an 800XL (`/hardware:800 /memsize:48K`, `/hardware:800xl /memsize:64K`).

## 7.2 Text

```
import atari
import text
import math

data HELLO = "Hello from Grousy!\n"
data SQUARES = "Squares: "

var digits: [u8; 5]

fn main() {
    atari.print(addr(HELLO), len(HELLO))
    atari.print(addr(SQUARES), len(SQUARES))
    for i in 1..=8 {
        // text writes digits as $30-$39, which are also their ATASCII codes.
        var n: u8 = text.dec8(addr(digits), math.mul8(i, i) as u8)
        atari.print(addr(digits), n)
        atari.put(' ')
    }
    atari.put('\n')
}
```

`atari.put`, `atari.print` and `atari.cursor` go through the OS's screen editor. Thus `'\n'` ends a line and `$7D` clears the screen. The `text` library writes numbers in ATASCII, so `atari.print` shows them. Screen memory itself takes `atari_screen` codes.

## 7.3 Display lists

ANTIC draws the screen from a display list, a table that it reads in every frame. The `atari` module makes a full-screen list at compile time with a `const fn`, so the list is ordinary `data`:

```
import atari

const SCREEN = $4000                // 40 x 24 characters
const LIST = $3C00

// 24 rows of text from SCREEN, a DLI at the end of rows 0 to 22.
data list: [u8; _] @ LIST = atari.display_list(atari.MODE_TEXT, 24, SCREEN, LIST, (1 << 23) - 1)

fn main() {
    atari.savmsc = SCREEN           // the screen editor writes to this screen
    atari.set_display_list(addr(list))
}
```

The build keeps the compiler off the screen, with the main file's constant in its range: `"memory": { "reserved": [ "SCREEN..=SCREEN + 959" ] }` ([3.2](03-memory.md#32-a-builds-memory-map)).

The list cannot cross a 1 KB boundary, and the screen cannot cross a 4 KB boundary. `display_list` gives a compile error when they do. The `DL_` and `MODE_` constants are for lists that you write by hand. In such a list, a `DL_JMP` shows as one blank line, and moves all the rows below it down by one line. A list with several modes can be `data` made from a `struct` of its parts. The skill's Atari page, [`atari.md`](../../.claude/skills/grousy/atari.md), has an example. The OS copies its shadow registers (`atari.color`, `atari.sdmctl`, `atari.chbas`, ...) to the chips in every frame. Thus most programs write the shadow registers, not the chips.

**Numbers on your own screen.** Screen memory holds screen codes (`atari_screen"..."`), but the library writes numbers in ATASCII. A program that writes numbers directly to its screen asks for screen codes in its main file:

```
import text_digits(SCREEN_CODES = true)
import text
```

Then `text`, `wide`, `bcd` and `float` write screen codes in the full program. `atari.print` needs ATASCII, so it does not show these numbers correctly.

## 7.4 Interrupts

The OS takes every interrupt and calls the program's handlers through vectors. A handler is an ordinary `interrupt fn`.

- `atari.set_dli(addr(dli))` installs a display-list interrupt and turns DLIs on. The DLI runs at the end of each row whose display-list byte has `DL_DLI` set.
- `atari.set_vbi(addr(frame))` installs a handler that runs one time in each frame, after the OS's frame work (shadow registers, clock, controllers). A stub undoes the OS's register pushes, so the handler is a plain `interrupt fn` (about 20 cycles a frame).
- `atari.set_vbi_immediate(addr(frame))` runs first in the vertical blank. The OS's frame work then does not run.
- `atari.set_vbi_fast(addr(frame))` and `atari.set_vbi_immediate_fast(addr(frame))` install a handler with no stub (see below).
- `atari.wait_frame()` waits for the next frame.

**A vertical blank handler with no stub.** The OS saves A, X and Y before it calls a VBI handler. Thus the two `_fast` functions take a plain `fn`, not an `interrupt fn`. The handler itself tells how it ends:

```grousy
import atari

var frames: u16

fn blank() {                            // a plain fn, not an interrupt fn
    frames += 1
    atari.color[4] = frames.lo
    atari.vbi_next()                    // continue with the OS's frame work
}

fn main() {
    atari.set_vbi_immediate_fast(addr(blank))
    while true { }
}
```

- `atari.vbi_end()` ends the vertical blank.
- `atari.vbi_next()` continues with the OS's frame work. Use it only in a handler that `set_vbi_immediate_fast` installed. Such a handler runs first, and the clock, the shadow registers and the controllers continue to work.
- Make these two calls only from the handler itself, not from a function that the handler calls ([10.6](10-behavior.md#106-promises-the-compiler-trusts)).
- A plain `fn` has no `cld`. If main can be in decimal mode, start a handler that adds or subtracts with `asm { cld }`.

`examples/atari/vbi.grousy` counts frames in such a handler, and shows its count next to the OS's clock.

`examples/atari/dli.grousy` gives each row of text its own background color. A DLI sets the color of the next row, and a VBI starts the colors again in each frame.

**Frame time.** ANTIC's DMA takes its cycles from the CPU. A full-width character mode with player-missile graphics on every line leaves about 22,070 of a PAL frame's 35,568 cycles. It leaves about 17,000 of an NTSC frame's 29,868 cycles. These values were measured in Altirra with AltirraOS, with the OS's frame work and no display-list interrupts. Your own interrupts take more. The skill's Atari page, [`atari.md`](../../.claude/skills/grousy/atari.md), has the measured cost of every ANTIC mode.

Sometimes a game's frame takes too long. The game must not lose a tick when this occurs. Count ticks in the VBI, and run one tick each time that one is owed. Thus a long frame borrows time from the next frame:

```grousy
var owed: u8

interrupt fn frame() {
    if owed < 2 {
        owed += 1
    }
}

fn wait_tick() {
    while owed == 0 { }
    owed -= 1
}
```

A game timed for PAL keeps its speed on NTSC when the VBI adds no tick every sixth frame. The OS's frame work costs about 900 cycles on PAL and 730 on NTSC (measured with AltirraOS, and Atari's own ROMs can be different). A handler installed with `set_vbi_immediate` replaces this work. It copies only the shadow registers that the program uses, and reads the joystick itself (`atari.pia.porta`, `atari.gtia_in.trig`).

## 7.5 Files: `io`

The Atari's `io` works through CIO, on one file at a time (IOCB 1). Names are ATASCII and include their device, `"D1:SCORES.DAT"`:

| Function | Purpose |
|---|---|
| `open(name, n, mode)`, `close()`, `read(dst, n)`, `write(src, n)` | A file, opened `io.READ` or `io.WRITE`. Counts are `u16` |
| `load(name, n, dst, max)`, `save(name, n, src, count)` | A whole file |
| `load_xex(name, n)` | Load the segments of an executable, but do not run it: the loader for overlays ([3.5](03-memory.md#35-overlays)) |
| `status()` | CIO's code for the last call. Below 128 is success. `ST_OK`, `ST_EOF`, `ST_NOT_FOUND` |

Results that are `bool` are true on failure. The last bytes of a write get to the disk at `close`, so a full disk shows there. `examples/atari/files.grousy` saves a file, loads it again and loads an overlay.

## 7.6 `grousy run` on the Atari

The built-in emulator has no ANTIC, GTIA, POKEY or PIA. These have stand-ins:

- CIO's screen output. The screen is the OS's 40 x 24 text screen, with a left margin of 2.
- `SETVBV`.
- CIO's reads of the build's own overlay files, with names in capitals after the device (`"D1:LEVEL1.XEX"`).

When the program opens a file for writing, the run stops. `--screen` shows the text screen. Input reads as idle: `CH` (`$2FC`) is `$FF` (no key), `STICK0`-`3` are `$0F` (centered), `STRIG0`-`3` are 1 (not pressed) and `CONSOL` reads 7 (no console key). `--set` gives other values. Check display lists and interrupts in Altirra.

## 7.7 Examples

In `examples/atari/`: `hello.grousy` (text and numbers), `dli.grousy` (a display list and display-list interrupts), `vbi.grousy` (a vertical blank handler with no stub), `files.grousy` with `greet.grousy` (files and an overlay), `cartridge.grousy` (a cartridge image, [7.9](#79-cartridges)), `banks.grousy` (a cartridge with ROM banks, [7.10](#710-the-atarimax-board)). [`examples/smashy-smashy/`](../../examples/smashy-smashy/README.md) is a complete game, with a front end for each machine ([14](14-several-machines.md)).

Not built yet: the 130XE's extra memory banks.

## 7.8 Techniques for games

This section gives, in Grousy, what Atari programmers found over the years. The cycle facts come from the playermissile.com tutorials, De Re Atari and the Altirra Hardware Reference Manual. Costs marked as measured come from Grousy's listings.

**The frame's cycles.** A scan line is 114 cycles. A PAL frame has 312 lines (35,568 cycles), and an NTSC frame has 262 (29,868). ANTIC takes its share before the program gets any:

- 9 cycles a line for memory refresh
- 1 for each display-list instruction (3 with `DL_LMS`)
- 5 a line for player-missile graphics
- the screen's own bytes

A character mode (`MODE_TEXT`, mode 4) gets its 40 character codes on the first line of a row, and 40 font bytes on every line. Thus a 40-column text screen of 24 rows takes about 8,600 cycles a frame. A narrow playfield (32 columns, `sdmctl` bits 0-1 = 1) takes a fifth less, and a wide one (48) takes a fifth more. On a mode 4 line, the CPU keeps about 60 cycles. On the first line of a row, with scrolling and players on, it keeps fewer than 10. Section 7.4 gives what remains of a full frame, and how a game sets its pace when a frame takes too long.

**DLIs.**

- A DLI runs at the end of the last line of its row. The first line of the next row is the busiest. Thus a DLI does its stores directly after `WSYNC`, and does the rest of its work later. `WSYNC` releases the CPU near cycle 105 of 114, in the horizontal blank, where color and position changes do not show.
- Calculate the values before the `WSYNC` store. Store the value itself to `WSYNC` (any value works), so that it is already in A:

  ```grousy
  interrupt fn dli() {
      var c: u8 = row_color[row]
      row += 1
      atari.antic.wsync = c           // any value works; storing c leaves it in A
      atari.gtia.colpf[2] = c         // sta COLPF2, 4 cycles after WSYNC lets go
  }
  ```

- **Chain handlers.** Do not test `VCOUNT`. Each DLI sets `atari.vdslst` to the handler of the next row, and the VBI sets it back to the first. For handlers in one page, change only the low byte (6 cycles less).
- Keep the VBI short. A long VBI delays the first DLI.
- A DLI can also change `chbase`, so each band of rows has its own 128 characters. This gives more tiles, or more software sprites in a character mode, than one set allows.

**Player-missile graphics.**

- Memory: single-line resolution takes 2 KB on a 2 KB boundary (`noinit var pm: [u8; 2048] @ align(2048)`, with missiles at `+$300` and players 0-3 at `+$400` to `+$700`). Double-line resolution takes 1 KB on a 1 KB boundary (missiles at `+$180`, players at `+$200` to `+$380`). Double-line saves memory, not time, because both take the same DMA. `atari.antic.pmbase = addr(pm).hi` has no shadow register. Then set `atari.sdmctl = $3E` (single line, or `$2E` for double) and `atari.gtia.gractl = 3`.
- Horizontal moves are free (`hposp`). A vertical move writes the player's bytes again. Put blank rows above and below each frame of the image, as many as the largest move between two draws. Then a move writes over the old image, and no clear is necessary. When a move is larger, clear only the rows between the old and the new position, not the full image.
- **Compiled sprites:** a frame as code, made by a generator ([4.3](04-compile-time.md#43-generators)). Each row is an immediate, and rows with the same value share one load. The padded 11-row ship below takes about 98 cycles, compared with 186 for a copy loop (measured). Its blank rows clear the old image while it draws. The cost is memory: about 4 bytes of code for each row.

  ```grousy
  var dst: ptr u8 @ zp                // a player's memory at the sprite's top line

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

  asm fn draw_ship() {
      compiled_sprite([0, 0, $18, $3C, $7E, $FF, $7E, $3C, $18, 0, 0], addr(dst))
  }
  ```

- **More objects than players:** a DLI moves a player (`hposp`, `colpm`) after its last line, so the player shows again lower on the screen. The VBI or the main loop does the work. It sorts the objects by their top row, and gives each object a player that no other object in its rows has. Then it makes the tables for the DLIs. Each DLI only copies its entries. General-purpose multiplexers flicker when more than four objects share a line. A multiplexer without flicker uses the game's own limits: how many objects can share a row, and which objects never move vertically. The object that the player controls keeps its own player, and the multiplexer never leaves it out.
- The four missiles side by side make a fifth player. `atari.gprior` bit 4 (`$10`) gives them `color[3]`. Set their `hposm` values 2 apart. `gprior` bit 5 (`$20`) gives a third color where players 0 and 1 (or 2 and 3) overlap.
- Read the collision registers (`gtia_in.ppf`, `ppl`, ...) one time each frame, and clear them with `atari.gtia.hitclr`. When the program uses players again lower on the screen, the registers do not tell which object hit. Thus games compare positions instead.

**Scrolling.** A coarse scroll changes the screen addresses in the display list (a `DL_LMS` on every row). It never copies the screen, and costs 2 bytes a row. A fine scroll sets `atari.antic.hscrol` (0-15 color clocks) or `vscrol` (lines) on rows marked `DL_HSCROLL` / `DL_VSCROLL`. A row with horizontal scrolling gets the bytes of the next wider playfield. Thus its screen rows must be wider, and its DMA increases.

**The vertical blank.** `set_vbi` runs after the OS's frame work: shadow registers, the clock, controllers and attract mode. This work takes about 900 cycles a frame on PAL and 730 on NTSC with AltirraOS. The OS skips it while time-critical I/O runs. A game that needs those cycles uses `set_vbi_immediate`, or `set_vbi_immediate_fast` with `vbi_end()`. It copies only the shadow registers that it uses. It reads the joystick from `atari.pia.porta` (player 0 in bits 0-3) and `atari.gtia_in.trig[0]`. Keys still get to `ch`, because an IRQ sets it. But the OS's frame work also counts down the key debounce. Without it, the OS ignores a second press of the same key until the player presses a different key, and keys do not repeat. Set `atari.atract = 0` one time each frame to stop the colors from cycling under the OS's VBI.

**PAL and NTSC.** On a PAL machine, `atari.gtia_in.pal & $0E == 0`. The colors are a little different on the two systems (PAL's reds are nearer to magenta). A game timed in frames runs 20% faster on NTSC unless it skips a tick every sixth frame (7.4).

**Sound and random numbers.** The VBI sets POKEY's four channels (`atari.pokey.audf1`, `audc1`, ...) from effect tables. `audctl` joins two channels for finer pitch. `atari.pokey_in.random` gives a random byte at no cost. Its value moves by one bit in each cycle. Thus two reads that are less than 8 cycles apart have bits in common. When a program needs two independent bytes, put at least 8 cycles of other work between the reads. A game that must repeat a run (a test, a replay) keeps its own generator, and seeds it from `random`.

## 7.9 Cartridges

A build that names the board `standard` writes a cartridge image, `.car`, in place of the `.xex`. The program starts when the Atari is switched on, on every model:

```json
{
  "builds": {
    "cart": { "target": "atari", "main": "cart.grousy", "cartridge": { "board": "standard" } }
  }
}
```

`grousy grousy.json cart` writes `build/cart/cart.car`. To run it in Altirra, use `/cart` before the file's name: `Altirra64 /cart build/cart/cart.car`.

**The size** follows from the program. If the code and `data` fit in 8 KB, the ROM is `$A000-$BFFF`. If they do not, it is 16 KB at `$8000-$BFFF`. A larger program is an error: use the board `atarimax` ([7.10](#710-the-atarimax-board)). In a 16 KB image, the startup code uses the byte at `$9FFC`. That byte divides the ROM, so one table or function can have at most 8,189 bytes.

**Memory:**

- Variables are in RAM from `$0700`, because no DOS is below them. They end below the OS's screen: at `$9C1F` with 8 KB, and at `$7C1F` with 16 KB.
- A variable at an address in the ROM is an error. So is a `"program"` range in the build's memory map.
- `data` at an address in `$8000-$9FFF` counts as ROM, and makes the image 16 KB.

**Graphics** can stay in ROM, because ANTIC and GTIA read it. Display lists, character sets and player-missile pictures that do not change can be `data`, with `@ align(n)` or an address in the ROM. The startup code copies `data` with an address in RAM to that address.

**There is no DOS.** The cartridge starts no disk, so `import io` is an error, and so are overlays. `atari.exit()` goes to the memo pad on a 400 or 800, and to the self-test on an XL or XE.

**The RESET key** starts the program again from the startup code, and the variables get their first values.

**A startup file of your own** ([15.6](15-platform-packages.md#156-startup-files)) must contain the cartridge's header at `$BFFA`. Without it, the image builds with no error, but the Atari does not start it. Start from the package's file, `platforms/atari/standard_startup.grousy`.

`examples/atari/cartridge.grousy` is a full example, with its display list and its character set in ROM.

## 7.10 The `atarimax` board

The board `atarimax` is for a program that is too large for `standard`. It is the 1 MB AtariMax flash cartridge, of the type that starts in bank 0. It has 128 banks of 8 KB, and the CPU sees one bank at a time, at `$A000-$BFFF`.

No bank is always visible. Thus the startup code in bank 0 copies the main program to RAM, and the program runs there. Modules that you put in banks stay in ROM. They are for large tables, levels, and code that the program does not always need.

```json
{
  "builds": {
    "world": { "target": "atari", "main": "world.grousy", "cartridge": { "board": "atarimax" },
               "memory": { "banks": { "levels": "$A000..=$BFFF" } } }
  }
}
```

A module in a bank is an ordinary module, `forest.grousy`:

```
data ROWS: [u8; 4] = [3, 5, 8, 13]      // in the bank, with the code
var visits: u8                          // in RAM, as every variable is

fn count(row: u8) -> u8 {
    visits += 1
    return ROWS[row]
}
```

`desert.grousy` is the same, with other numbers in `ROWS`. The main file puts each module in a bank on its import:

```
import atarimax
import forest @ levels[FOREST]
import desert @ levels[DESERT]

const FOREST = 1
const DESERT = 2

var trees: u8
var dunes: u8

fn main() {
    atarimax.select(FOREST)
    trees = forest.count(2)
    atarimax.select(DESERT)          // the CPU does not see forest now
    dunes = desert.count(2)
}
```

`grousy grousy.json world` writes `build/world/world.car`. To run it in Altirra, use `Altirra64 /cart build/world/world.car`.

- **Select the bank before you call into it.** The compiler does not check which bank is visible ([10.9](10-behavior.md#109-overlays-and-banks)). Use a named constant on the import and in `select`, so that the two always agree.
- **Calls and data uses between two banks are errors,** because the two banks are never visible together. Code in RAM is always visible, so put shared code in the main file, or import its module without `@`.
- **`implements` ([3.6](03-memory.md#36-overlay-interfaces)) gives the modules of several banks the same addresses.** The program then calls the module in the selected bank. `examples/atari/banks.grousy` does this.
- **`atarimax.select(n)`** is one access, so an interrupt cannot divide it. It changes no register. A number above 127 switches the cartridge off.

**Memory:**

- The main program and all variables are in `$0700-$9C1F`, also the variables of modules in banks.
- Bank 0 is for the startup code and the first part of the main program. You cannot put a module there.
- Each other bank holds 8,176 bytes, at `$A000-$BFEF`. The last 16 bytes are the same in every bank. They hold the cartridge's header and the code for the RESET key.
- The rest of the main program is in the banks after the highest bank that a module uses.
- The image is always 1 MB.

The copy at the start takes about 16 cycles for each byte. The copy code runs at `$0100`, so nothing that the image holds can have an address below `$0200`.

**Graphics.** ANTIC and GTIA see the bank that is selected. A display list or a character set in a bank shows only while the program keeps that bank selected. Keep it in RAM if the program selects a different bank while the picture is on the screen.

**An interrupt handler cannot be in a bank,** because an interrupt can come while any bank is selected. If you use the address of an `interrupt fn` that is in a bank, you get an error.

> **The compiler does not check a plain `fn`.** `atari.set_vbi_fast` takes the address of a plain `fn`. If that function is in a bank, the interrupt jumps into the bank that is selected. Keep such a function in the main program.

A handler that selects a bank must select the program's bank again before it returns. Keep the number in a variable, and write the variable before each `select` in main.

> **Do not put a variable at an address in `$A000-$BFFF`.** The variable builds with no error, but it does not keep its value. While the cartridge is on, a store there is lost, and a read gets the bank.

The RAM is there only while the cartridge is off. An access to `$D580` switches the cartridge off, and `atarimax.select(n)` switches it on again. On an XL or XE, BASIC's ROM can then be at these addresses, until you switch it off too (bit 1 of `$D301`). The library has no function for this. It works in Altirra, but we did not try it on a real Atari.

**The RESET key** starts the program again from the startup code, whichever bank is selected. The variables get their first values. There is no DOS, so `import io` and overlays are errors, as on `standard`.

`grousy run` shows the bank that the program selects.
