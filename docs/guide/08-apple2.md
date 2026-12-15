# 8. Apple II

[Guide index](README.md) · previous: [7. Atari 8-bit](07-atari.md) · next: [9. NES](09-nes.md)

## 8.1 The target

`--target apple2` builds for every Apple II with 64 KB under ProDOS 8: a II+ with a language card, the IIe, the IIc and the IIgs. The program is a ProDOS system file (`.system`), which ProDOS loads and starts at `$2000`.

- Memory: code from `$2000`, variables up to `$BEFF` (page `$BF` is ProDOS's); zero page `$50-$FF`, then `$00-$1F`. The bytes the monitor, COUT and ProDOS use are left alone.
- The startup code sets up 40-column text on page 1 with the ROM's input and output hooks (and turns 80-column firmware off), points reset at a routine that closes files and quits, then zeroes globals, copies initial values and calls `main`. When `main` returns, the program stops in an endless loop; `apple2.exit()` closes every file and quits to ProDOS. A program that imports `io` also sets the prefix to its own folder if the launcher left it empty, so partial names find files next to the program.
- The soft switches and I/O at `$C000-$CFFF` are volatile with no keyword. The Apple II has no interrupt source of its own.
- Strings are in the `apple2` encoding: ASCII with bit 7 set, which COUT prints and screen memory shows as normal text. A II+ shows lower case as other characters.
- The compiler makes no disks: `pwsh tests/tools/apple2-disk.ps1 game.system game.po` puts the program on a copy of the ProDOS 2.4.3 boot disk as its first system file, so ProDOS starts it at boot; overlays follow with their load address (`level1.bin@$6000`). Boot the disk in AppleWin; check on an enhanced IIe (`-model apple2ee`) and a II+ with a language card (`-model apple2p -s0 languagecard`). The `.sym` file loads the labels in AppleWin's debugger.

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

`apple2.put` is COUT itself, a routine at a fixed address (`jsr $FDED`). `inverse()`, `flashing()` and `normal()` set how COUT shows what follows. The text screen's rows are not in order in memory; `apple2.TEXT_ROWS` gives each row's address.

## 8.3 Hi-res graphics, keyboard and sound

The hi-res pages are `$2000-$3FFF` and `$4000-$5FFF`, and the default program area starts on page 1, so the build of a program that draws moves it out of the way, in the project file ([3.2](03-memory.md#32-a-builds-memory-map)):

```jsonc
"hires": { "target": "apple2", "main": "hires.grousy",
           "memory": { "program": [ "$6000..=$BEFF" ] } }      // above both hi-res pages
```

The startup code moves the program's areas into place before anything else runs, so the file is not padded over the hi-res page. Then `apple2.show_hires()`, `show_graphics()` and `show_full()` switch the display, `apple2.clear()` clears the page `apple2.draw_page` names (`$20` or `$40`), and `apple2.plot(x, y)` sets a pixel (x 0-279, y 0-191). `apple2.key()` returns the waiting key with bit 7 set, and takes it, or 0; `apple2.read_key()` waits for one. `apple2.tone(half, count)` plays a square wave on the speaker. `examples/apple2/hires.grousy` draws on hi-res page 1, with four rows of text under it (`show_mixed()`).

The module also has the monitor's routines (`home`, `put_hex`, `bell`, `wait`) and `apple2.mli(command, parameters)`, a call to ProDOS that returns its error code.

## 8.4 Files: `io`

The Apple II's `io` has the same functions as the Atari's where the machine allows, through the ProDOS MLI. One file is open at a time, since ProDOS needs a 1 KB buffer for each, which `io` declares page-aligned. Names are ProDOS paths in the `apple2` encoding, partial (`"SCORES"`, next to the program) or full (`"/GAMES/SCORES"`):

| Function | Purpose |
|---|---|
| `open(name, n, mode)`, `close()`, `read(dst, n)`, `write(src, n)` | A file, opened `io.READ` or `io.WRITE` (which creates it, or replaces the old one) |
| `load(name, n, dst, max)`, `save(name, n, src, count)` | A whole file; `save` writes a BIN file with `src` as its aux type, as BSAVE does |
| `load_bin(name, n)` | Load a BIN file at the address in its aux type: the loader for overlays ([3.5](03-memory.md#35-overlays)) |
| `status()` | The MLI's error code for the last call, 0 for success; `ST_OK`, `ST_EOF`, `ST_NOT_FOUND` |

Results that are `bool` are true on failure. A program that uses a function that opens a file (`open`, `load`, `save` or `load_bin`) has `io`'s 1 KB buffer reserved for its whole run; the import alone does not reserve it. If that is too much, make the OPEN, READ and CLOSE calls yourself with `apple2.mli`, with a page-aligned buffer in memory that is free during the load, as `examples/smashy-smashy/src/apple2/title.grousy` does with the end of hi-res page 2. Unlike `load_bin`, that loader does not check the file's type, loads to a fixed address, and does not notice a file that has been cut short.

Overlays are written as `.bin` files, and the disk script stores them with their load address as aux type, ProDOS's own convention. `examples/apple2/files.grousy` saves a file, loads it back and loads an overlay.

## 8.5 `grousy run` on the Apple II

The built-in emulator has stand-ins for COUT, HOME, the routines the startup code calls, and the MLI's CLOSE and QUIT, and reads the build's own overlay files by name in capitals (`"LEVEL1.BIN"`); a write stops the run, and so does a call to another ROM routine (`read_key`, `bell`, `wait`, `put_hex`). `--screen` shows the text screen, in the Apple II's row order. The keyboard `$C000` and the buttons `$C061`-`$C063` read below `$80` (no key, no button); `--set $C000=$C1` gives a pressed `A`. Graphics are checked in AppleWin.

## 8.6 Examples

In `examples/apple2/`: `hello.grousy` (text, inverse and numbers), `hires.grousy` (hi-res graphics), `files.grousy` with `greet.grousy` (files and an overlay). [`examples/smashy-smashy/`](../../examples/smashy-smashy/README.md) is a complete game, with a front end for each machine ([14](14-several-machines.md)); its Apple II version draws software sprites on two hi-res pages and loads its title from disk as an overlay.

Not built yet: interrupt helpers (an interrupt needs a card) and waiting for the vertical blank, which differs between models (8.7 shows how a program does it).

## 8.7 Techniques for games

The Apple II has no sprites, no scrolling, no frame interrupt and no timer: the CPU draws everything and keeps time itself. What smashy smashy's Apple II version needed, in short; the skill's Apple II page, [`apple2.md`](../../.claude/skills/grousy/apple2.md), has each in full, with compiled examples and measurements.

**The frame's cycles.** The video reads memory between the CPU's accesses, so every mode leaves the CPU the whole frame: 17,030 cycles at 60 Hz (262 lines of 65), of which 4,550 are the vertical blank. That is not much for hi-res: `apple2.clear()` takes more than five frames. Redraw only what changed, and draw on the hidden page (`apple2.draw_page = $40`), then show it (`show_page2()`), so nothing is seen half drawn.

**Memory.** With both hi-res pages in use, the program has `$0800-$1FFF` and `$6000-$BEFF`, 30,464 bytes. Measure what fits before choosing how to draw: pre-shifted sprite images are fast and large.

**Software sprites.** An object's x is a byte column and a shift of 0 to 6 pixels (divide by 7 with a table). An image shifted by up to 6 pixels needs one more byte a line. Pre-shifting the image 7 ways at compile time with a `const fn` ([4.1](04-compile-time.md#41-const-fn)) is the fast way; shifting while drawing saves memory and costs cycles. A table of row addresses (`apple2.HIRES_ROWS`) replaces the multiply.

**Ticks without an interrupt.** On a IIe and a IIgs, bit 7 of `$C019` goes from 1 to 0 once a frame. Count that change in a `poll()` called often: in waits, between objects, between the steps of long work. A frame is missed when nothing reads the bit for a whole blank (4,550 cycles), which is the usual bug: smashy smashy ran at 44 ticks a second, not 50, until its shared logic polled too.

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

- **Skip the drawing, never the logic:** when the next tick is already owed, do not draw, but at most twice in a row, so the screen always moves.
- **A 50 Hz IIe** has a tick every frame: time one frame at the start (with `apple2.wait`) to tell. A IIgs's faster CPU can look like 50 Hz, so tell it apart first (the ROM routine at `$FE1F`, called with the carry set, clears the carry on a IIgs only).
- **A II+** has no such bit, and a IIc shows it only with its interrupts on: wait for a set time instead, estimated from the work done in the tick.
- `$FBB3` is `$06` on a IIe, IIc or IIgs (`$EA` on a II+), and `$FBC0` is then `$00` on a IIc.

**Keyboard, buttons and joystick.** `apple2.key()` sees presses, not holds; on a IIe, bit 7 of `$C010` says a key is down now. The keyboard gives only the last key, so the space bar cannot be held with an arrow as a fire button: use the Apple keys, Open Apple and Solid Apple, which are joystick buttons 0 and 1 (`$C061`, `$C062`, bit 7) and are read apart from the keyboard (Left and Right Alt in AppleWin). The joystick is two timers started by a read of `$C070`; time both axes in one loop, with a limit, since with no joystick they never stop. A II+ shows no held key and has no up or down arrow, so a game that needs holds needs a joystick there.

**Sound.** The speaker moves once for each read of `$C030` (`apple2.click()`), so every sound is a timed loop and the CPU does nothing else while it plays: `apple2.tone(half, count)` plays `count` clicks `5 * half + 11` cycles apart. Keep effects short and spread them over ticks.

**Random numbers.** There is no timer or random register: count the passes of the waits until the player presses fire, and seed `random` with the count.
