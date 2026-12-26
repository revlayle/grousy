# 8. Apple II

[Guide index](README.md) · previous: [7. Atari 8-bit](07-atari.md) · next: [9. NES](09-nes.md)

## 8.1 The target

`--target apple2` builds for every Apple II with 64 KB under ProDOS 8: a II+ with a language card, the IIe, the IIc and the IIgs. The program is a ProDOS system file (`.system`), which ProDOS loads and starts at `$2000`.

- Memory: code from `$2000`, variables up to `$BEFF` (page `$BF` belongs to ProDOS). Zero page `$50-$FF`, then `$00-$1F`. The program does not touch the bytes that the monitor, COUT and ProDOS use.
- The startup code does these steps:
  1. It sets 40-column text on page 1 with the ROM's input and output hooks, and turns 80-column firmware off.
  2. It sets what the Reset key does (below).
  3. It zeroes globals, copies initial values and calls `main`.

  When `main` returns, the program stops in an endless loop. `apple2.exit()` closes all files and quits to ProDOS. A program that uses files calls `io.set_prefix()` first ([8.4](#84-files-io)).
- **The Reset key** closes all files and quits to ProDOS. If your program never quits and has no file open when the user can press reset, its build can choose a restart instead:
  ```jsonc
  "game": { "target": "apple2", "main": "game.grousy", "variants": [ "reset_restarts" ] }
  ```
  Reset then starts the machine again, and ProDOS boots from the disk. The program is 33 bytes smaller, or 9 bytes smaller if it calls `apple2.exit` itself. Do not use this variant in a program that writes files: a reset while a file is open can lose data. `reset_quits` is the name of the default ([15.8](15-platform-packages.md#158-platform-variants)).
- The soft switches and I/O at `$C000-$CFFF` are volatile without a keyword. The Apple II has no interrupt source of its own.
- Strings are in the `apple2` encoding: ASCII with bit 7 set. COUT prints it, and screen memory shows it as normal text. A II+ shows lower case as other characters.
- The compiler makes no disks. `pwsh <skill>/scripts/apple2-disk.ps1 build/apple2/game.system game.po` puts the program on a copy of the ProDOS 2.4.3 boot disk as its first system file. Thus ProDOS starts it at boot. `<skill>` is the folder of the `grousy-emulators` skill ([1.4](01-getting-started.md#14-running-a-program)). Overlays follow, with their load address (`'build/apple2/level1.bin@$6000'`). Boot the disk in AppleWin. Check on an enhanced IIe (`-model apple2ee`) and on a II+ with a language card (`-model apple2p -s0 languagecard`). The `.sym` file loads the labels in AppleWin's debugger.

## 8.2 Text

```
import apple2
import text
import math

data HELLO = "HELLO FROM GROUSY!\n"
data SQUARES = "SQUARES: "
data INVERSE = "INVERSE"

var digits: [u8; 5]

fn main() {
    apple2.print(addr(HELLO), len(HELLO))
    apple2.print(addr(SQUARES), len(SQUARES))
    for i in 1..=8 {
        // text writes digits in apple2 codes, $B0-$B9, which COUT prints.
        var n: u8 = text.dec8(addr(digits), math.mul8(i, i) as u8)
        apple2.print(addr(digits), n)
        apple2.put(' ')
    }
    apple2.cursor(4, 0)
    apple2.inverse()
    apple2.print(addr(INVERSE), len(INVERSE))
    apple2.normal()
    apple2.put('\n')
}
```

`apple2.put` is COUT itself, a routine at a fixed address (`jsr $FDED`). `inverse()`, `flashing()` and `normal()` set how COUT shows the text that follows. The rows of the text screen are not in order in memory. `apple2.TEXT_ROWS` gives the address of each row.

## 8.3 Hi-res graphics, keyboard and sound

The hi-res pages are `$2000-$3FFF` and `$4000-$5FFF`, and the default program area starts on page 1. Thus the build of a program that draws must move the program out of the way, in the project file ([3.2](03-memory.md#32-a-builds-memory-map)):

```jsonc
"hires": { "target": "apple2", "main": "hires.grousy",
           "memory": { "program": [ "$6000..=$BEFF" ] } }      // above both hi-res pages
```

The startup code moves the program's areas into position before anything else runs. Thus the file has no padding over the hi-res page. Then:

- `apple2.show_hires()`, `show_graphics()` and `show_full()` switch the display.
- `apple2.clear()` clears the page that `apple2.draw_page` names (`$20` or `$40`).
- `apple2.plot(x, y)` sets a pixel (x 0-279, y 0-191).
- `apple2.key()` returns the waiting key with bit 7 set, and removes it. If no key waits, it returns 0. `apple2.read_key()` waits for a key.
- `apple2.forget_key()` removes a waiting key without a read. `apple2.KEY_LEFT`, `KEY_RIGHT`, `KEY_UP` and `KEY_DOWN` are the codes of the arrow keys, as `key()` returns them.
- `apple2.clear_lores()` clears the lo-res screen. `clear_lores_mixed()` does not clear the 4 rows of text under it.
- `apple2.tone(half, count)` plays a square wave on the speaker.

`examples/apple2/hires.grousy` draws on hi-res page 1, with four rows of text under it (`show_mixed()`).

The module also has the monitor's routines (`home`, `put_hex`, `bell`, `wait`) and `apple2.mli(command, parameters)`. This is a call to ProDOS that returns its error code.

## 8.4 Files: `io`

Where the machine allows it, the Apple II's `io` has the same functions as the Atari's. It works through the ProDOS MLI. Only one file is open at a time, because ProDOS needs a 1 KB buffer for each file. `io` declares this buffer page-aligned. Names are ProDOS paths in the `apple2` encoding. They can be partial (`"SCORES"`, in the prefix's folder) or full (`"/GAMES/SCORES"`).

Call `io.set_prefix()` first in `main`. Some launchers start a program with an empty prefix. Then `set_prefix()` makes the program's own folder the prefix, so partial names find files next to the program. It does not change a prefix that is already set. It writes the input buffer at `$0200`.

| Function | Purpose |
|---|---|
| `open(name, n, mode)`, `close()`, `read(dst, n)`, `write(src, n)` | A file, opened `io.READ` or `io.WRITE`. `io.WRITE` creates the file, or replaces the old one |
| `load(name, n, dst, max)`, `save(name, n, src, count)` | A whole file. `save` writes a BIN file with `src` as its aux type, as BSAVE does |
| `load_bin(name, n)` | Load a BIN file at the address in its aux type: the loader for overlays ([3.5](03-memory.md#35-overlays)) |
| `status()` | The MLI's error code for the last call, 0 for success. `ST_OK`, `ST_EOF`, `ST_NOT_FOUND` |

Results that are `bool` are true on failure. When a program uses a function that opens a file (`open`, `load`, `save` or `load_bin`), `io` reserves its 1 KB buffer for the full run. The import alone does not reserve it. If this is too much, make the OPEN, READ and CLOSE calls yourself with `apple2.mli`. Use a page-aligned buffer in memory that is free during the load. `examples/smashy-smashy/src/apple2/title.grousy` does this with the end of hi-res page 2. Such a loader is different from `load_bin`: it does not check the file's type, it loads to a fixed address, and it does not see when a file is too short.

The compiler writes overlays as `.bin` files. The disk script stores them with their load address as aux type, which is ProDOS's own convention. `examples/apple2/files.grousy` saves a file, loads it again and loads an overlay.

## 8.5 `grousy run` on the Apple II

The built-in emulator has stand-ins for COUT, HOME, the routines that the startup code calls, and the MLI's CLOSE, QUIT, GET_PREFIX and SET_PREFIX. It reads the build's own overlay files by their names in capitals (`"LEVEL1.BIN"`). A write stops the run. A call to a different ROM routine (`read_key`, `bell`, `wait`, `put_hex`) also stops the run. `--screen` shows the text screen, in the Apple II's row order. The keyboard `$C000` and the buttons `$C061`-`$C063` read below `$80` (no key, no button). `--set $C000=$C1` gives a pressed `A`. Check graphics in AppleWin.

## 8.6 Examples

In `examples/apple2/`: `hello.grousy` (text, inverse and numbers), `hires.grousy` (hi-res graphics), `files.grousy` with `greet.grousy` (files and an overlay). [`examples/smashy-smashy/`](../../examples/smashy-smashy/README.md) is a complete game, with a front end for each machine ([14](14-several-machines.md)). Its Apple II version draws software sprites on two hi-res pages, and loads its title from disk as an overlay.

Not built yet: interrupt helpers (an interrupt needs a card), and a wait for the vertical blank, which is different on each model (8.7 shows how a program does it).

## 8.7 Techniques for games

The Apple II has no sprites, no scrolling, no frame interrupt and no timer. The CPU draws everything and keeps time itself. This section gives a short summary of what the Apple II version of smashy smashy needed. The skill's Apple II page, [`apple2.md`](../../.claude/skills/grousy/apple2.md), gives each topic in full, with compiled examples and measurements.

**The frame's cycles.** The video reads memory between the CPU's accesses. Thus every mode leaves the full frame to the CPU: 17,030 cycles at 60 Hz (262 lines of 65). Of these, 4,550 are the vertical blank. This is not much for hi-res: `apple2.clear()` takes more than five frames. Draw again only what changed. Draw on the hidden page (`apple2.draw_page = $40`), then show it (`show_page2()`), so that the player never sees a half-drawn screen.

**Memory.** With both hi-res pages in use, the program has `$0800-$1FFF` and `$6000-$BEFF`, 30,464 bytes. Measure what fits before you choose how to draw. Pre-shifted sprite images are fast, but large.

**Software sprites.** An object's x is a byte column and a shift of 0 to 6 pixels (divide by 7 with a table). An image shifted by up to 6 pixels needs one more byte on each line. The fast method is to shift the image 7 ways at compile time with a `const fn` ([4.1](04-compile-time.md#41-const-fn)). To shift while you draw saves memory, but costs cycles. A table of row addresses (`apple2.HIRES_ROWS`) replaces the multiply.

**Ticks without an interrupt.** On a IIe and a IIgs, bit 7 of `$C019` goes from 1 to 0 one time in each frame. Count that change in a `poll()` function that the program calls frequently: in waits, between objects, and between the steps of long work. The program misses a frame when nothing reads the bit for a full blank (4,550 cycles). This is the usual bug. Smashy smashy ran at 44 ticks a second, not 50, until its shared logic also called `poll()`.

```
var rdvbl: u8 @ $C019               // bit 7 goes from 1 to 0 once a frame (IIe, IIgs)
var was: u8
var sixth: u8
var owed: u8

fn poll() {
    var now: u8 = rdvbl & $80
    if now == was { return }
    was = now
    if now != 0 { return }
    sixth += 1
    if sixth == 6 {                 // 60 frames a second, 50 ticks: leave every sixth out
        sixth = 0
        return
    }
    if owed < 3 { owed += 1 }       // a long tick borrows from the next ones
}

fn wait_tick() {
    poll()
    while owed == 0 { poll() }
    owed -= 1
}
```

- **Skip the drawing, never the logic.** When the next tick is already owed, do not draw. But do this at most two times in sequence, so that the screen always moves.
- **A 50 Hz IIe** has a tick in every frame. To find out, time one frame at the start (with `apple2.wait`). The faster CPU of a IIgs can look like 50 Hz, so identify the IIgs first. Call the ROM routine at `$FE1F` with the carry set. Only on a IIgs does it clear the carry.
- **A II+** does not have this bit. A IIc shows it only when its interrupts are on. On these machines, wait for a set time instead. Estimate the time from the work done in the tick.
- `$FBB3` is `$06` on a IIe, IIc or IIgs (`$EA` on a II+). If it is `$06`, `$FBC0` is `$00` on a IIc.

**Keyboard, buttons and joystick.** `apple2.key()` sees presses, not holds. On a IIe, bit 7 of `$C010` tells whether a key is down now. The keyboard gives only the last key. Thus the player cannot hold the space bar as a fire button together with an arrow. Use the Apple keys, Open Apple and Solid Apple. They are joystick buttons 0 and 1 (`$C061`, `$C062`, bit 7), and the program reads them separately from the keyboard. In AppleWin they are Left Alt and Right Alt. The joystick is two timers that a read of `$C070` starts. Time both axes in one loop, with a limit, because the timers never stop when there is no joystick. A II+ does not show a held key and has no up or down arrow. Thus a game that needs holds needs a joystick on a II+.

**Sound.** The speaker moves one time for each read of `$C030` (`apple2.click()`). Thus every sound is a timed loop, and the CPU does nothing else while the sound plays. `apple2.tone(half, count)` plays `count` clicks, `5 * half + 11` cycles apart. Keep effects short, and divide them across ticks.

**Random numbers.** There is no timer or random register. Count the passes of the waits until the player presses fire, and seed `random` with the count.
