# VICE: the Commodore 64

VICE's accurate C64 is `x64sc` (`x64sc.exe` on Windows). It runs on Windows, macOS and Linux with the
same switches. Grousy's C64 build writes `game.prg` (a program that loads at `$0801` and starts with
`RUN`) and `game.vs`, VICE monitor labels (`al C:0814 .main`).

## Finding it

- **Windows:** `x64sc.exe` is in the `bin` folder of VICE's download.
- **macOS:** VICE's download (or `brew install --cask vice`) is a set of app bundles; the program is
  inside one. `find /Applications -name x64sc -type f` finds it.
- **Linux:** the distribution's `vice` package puts `x64sc` on `PATH`. Some packages ship without the
  C64's ROMs, for licensing reasons, and VICE stops at start saying it cannot load them; they are in
  VICE's source release (`data/C64`).

## Starting it with the program and its labels

```text
x64sc -autostart build/game/game.prg -moncommands build/game/game.vs
```

`-autostart` loads and runs the program. `-moncommands` runs the label file as monitor commands, so the
monitor knows every global, function and module name (`.main`, `.score`, `.ship.move`, with the dot
VICE puts before a label). Add `-default` to start from VICE's default settings rather than the
user's saved ones.

**Machine models:** `-model c64` is a PAL C64 (50 Hz, 312 lines of 63 cycles), `-model ntsc` an NTSC one
(60 Hz, 263 lines of 65 cycles). Raster code that counts cycles should be checked on both.

**A cartridge** (`.crt`, a build with the board `standard`, `ultimax` or `magicdesk`) goes in with `-cartcrt`, and starts at power on:

```text
x64sc -cartcrt build/game/game.crt -moncommands build/game/game.vs
```

## The monitor: breakpoints and watches by name

Open the monitor with Alt+H (the Activate monitor menu item). With the labels loaded:

```text
break .main          stop when main starts
break .ship.move     stop at a module's function
watch store .score   stop when score is written
m .score             show memory from score on
d .main              disassemble main
x                    leave the monitor and run on
```

A watch on a variable also stops while the KERNAL clears memory at power on; set it once the program
runs (after `break .main` stops there), or leave with `x` until it stops in the program.

The same commands can go in a file after an `ll "build/game/game.vs"` line (load labels), passed with
`-moncommands`, so a run starts with its breakpoints set. Grousy's listing (`game.lst`) gives each
source line's address, for a breakpoint on a line.

## A screenshot, then stop

```text
x64sc -default -silent -sounddev dummy -warp -autostartprgmode 1 -autostart build/game/game.prg -limitcycles 20000000 -exitscreenshot shot.png
```

The run stops after the given number of cycles from power on (20 million is about 20 seconds of C64
time; the KERNAL's start and loading take about 3 million) and saves the screen as `shot.png`. `-warp` runs it as
fast as the PC can, so this takes a few seconds; the picture is the same every run, with no input.
`-autostartprgmode 1` puts the program straight into memory rather than on a virtual disk, and
`-sounddev dummy` needs no sound card. VICE reports the cycle limit as an error at exit; check that the
PNG was written.

For a cartridge, put `-cartcrt build/game/game.crt` in place of `-autostartprgmode 1 -autostart ...`; nothing is loaded, so 2 million
cycles are enough for the first picture.

VICE sometimes crashes at start, on any program, and writes no screenshot: when the file is missing,
run it again, up to three times. The run is the same every time, so a retry cannot hide a wrong result.

## Overlays and files: a disk image

`c64.load("LEVEL1")` loads `level1.prg` from drive 8, so the program and its overlays go on a disk
image, with the program first. VICE's `c1541` (beside `x64sc`) makes one:

```text
c1541 -format game,01 d64 game.d64 -write build/game/game.prg game -write build/game/level1.prg level1 -write build/game/level2.prg level2
x64sc -autostart game.d64 -moncommands build/game/game.vs
```

Autostarting the disk loads and runs its first file. A file the program saves goes onto the disk
image too; `c1541 game.d64 -list` shows what is there, and `-read name` copies a file back out.

## Pitfalls

- A loop that waits for a raster line never ends in `grousy run`, which has no VIC-II; VICE is
  where raster code is checked. With `c64.stable()` every colour change lands at the same x in every
  frame, and a cycle of jitter would move it 8 pixels in a screenshot.
- `-limitcycles` counts from power on, not from the program's start.
- Monitor labels are case-sensitive and start with a dot: `break .main`, not `break main`.
