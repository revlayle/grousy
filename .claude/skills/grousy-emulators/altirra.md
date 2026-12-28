# Altirra: the Atari 8-bit

Altirra is an accurate Atari 8-bit emulator for Windows (`Altirra64.exe`, or `Altirra.exe` for 32-bit
Windows). On macOS and Linux it runs under Wine; the screenshot script needs Windows. Grousy's Atari
build writes `game.xex` (a load segment per area and the run address) and `game.lbl`, labels in MADS's
format, which Altirra reads.

## Starting it with the program and its labels

```text
Altirra64.exe /skipsetup /hardware:800xl /memsize:64K /ntsc /kernel:default /nobasic /run build/game/game.xex
```

`/run` boots the program, and Altirra loads the labels by itself from the file beside it with the same
name and the extension `.lbl`; `.loadsym build/game/game.lbl` in the debugger loads them by hand.
`/skipsetup` skips the first-run questions. Run it from PowerShell or `cmd`: Git Bash rewrites the
switches (Pitfalls, below).

**A cartridge** (`.car`, a build with the board `standard` or `atarimax`) goes in with `/cart build/game/game.car` in place of `/run ...`: `/run` does
not start one. `altirra-shot.ps1` does this for a `.car` by itself.

**Machine models.** Check on both:

| Machine | Switches |
|---|---|
| 800 with 48 KB, PAL | `/hardware:800 /memsize:48K /pal` |
| 800XL with 64 KB, NTSC | `/hardware:800xl /memsize:64K /ntsc` |

- `/nobasic` keeps the XL's built-in BASIC out of `$A000-$BFFF`, where a Grousy program may have code
  and variables (they go up to `$BC1F`).
- `/kernel:default` is AltirraOS, Altirra's own OS, which needs no ROM image. With the real OS's ROM
  images registered in Altirra (System, Firmware), `/kernel:osb` is the 800's OS-B and `/kernel:xl` the
  XL's OS; check on those when they are there, since a program may lean on an OS detail by mistake.

## The debugger: breakpoints and watches by name

`/debug` starts Altirra with its debugger open; `/debugbrkrun` stops it at the program's run address.
Each `/debugcmd:"..."` runs a debugger command at start, in quotes (Altirra reads its raw command line,
so a command with a space splits without them):

```text
Altirra64.exe /skipsetup /hardware:800xl /memsize:64K /ntsc /kernel:default /nobasic /debug /debugcmd:"bp main" /run build/game/game.xex
```

In the debugger's command line (the Console pane):

```text
bp main              stop when main starts
bp ship.move         stop at a module's function (labels are module.name)
ba w score           stop when score is written
wb score             watch score's byte in the Watch pane (ww for a u16)
db score             show memory from score on
u main               disassemble main
g                    run on (F8 is Run/Break)
.help                every command
```

A write breakpoint on a variable also stops while the OS clears memory at boot; run on with `g` until
it stops in the program. Grousy's listing (`game.lst`) gives each source line's address, and Debug,
Open Source File opens it to step through lines.

`.logopen log.txt` in a `/debugcmd` writes everything the debugger prints to a file, so an agent can
read where a breakpoint stopped and the registers there.

## A screenshot, then stop

Altirra has no switch to save a picture and quit, and needs a window. `scripts/altirra-shot.ps1` starts
it, copies the window's picture after the given seconds and closes it (Windows, PowerShell 7):

```text
pwsh <skill>/scripts/altirra-shot.ps1 build/game/game.xex shot.png 8 /skipsetup /hardware:800 /memsize:48K /pal /kernel:default /nobasic
pwsh <skill>/scripts/altirra-shot.ps1 build/game/game.xex shot.png 22,26,30 /skipsetup /hardware:800xl /memsize:64K /ntsc /kernel:default /nobasic
```

`<skill>` is this skill's folder. The seconds count from Altirra's start, which takes a varying time, so
the second form takes a shot at each time (`shot-22.png`, `shot-26.png`, `shot-30.png`) in one run. The
switches after the seconds go to Altirra. The script finds `Altirra64.exe` on `PATH`, or takes
`-Altirra <path>`. It runs Altirra on a copy of its settings with "Pause when inactive" off (otherwise
Altirra stops when another window has the focus and every shot shows the same frame) and the window at
a fixed size, so every shot is 1424 x 694. The window may be behind others: it is copied as drawn.

`-Reset 12` after the switches presses RESET 12 seconds after the start (a list presses it at each time), to check that a program starts
again: put one shot before it and one after.

## Files and overlays

- **The H: device** reads and writes files in a folder of the PC: `/hdpathrw <folder>` mounts it (read
  and write; `/hdpath` reads only). The program names its files `"H:SCORES.DAT"`, `"H:LEVEL1.XEX"`.
  Put the build's overlay files in that folder (the build folder itself works).
- **A disk:** for names like `"D1:LEVEL1.XEX"`, the files go on an Atari DOS disk image (`/disk
  game.atr`), or a folder mounted as a virtual DOS 2 disk (Disk Drives dialog, the drive's menu; read
  only). Atari DOS names are 8 letters and digits with a 3-letter extension, so keep overlay names to 8.

```text
Altirra64.exe /skipsetup /hardware:800 /memsize:48K /pal /kernel:default /nobasic /hdpathrw build/game /run build/game/game.xex
```

## Pitfalls

- **Git Bash** rewrites switches with no `:` (`/skipsetup`, `/nobasic`, `/pal`) into paths, and Altirra
  says it cannot open a path under `Program Files`. Use PowerShell, or `MSYS_NO_PATHCONV=1` before the command.
  `altirra-shot.ps1` turns such paths back.
- **Settings:** Altirra uses the registry, or `Altirra.ini` beside the program (portable mode). Two
  copies starting at once in portable mode can conflict over the `.ini` file; run screenshot checks one
  at a time. `/portablealt:<file>` runs on another `.ini` file, and `/tempprofile` saves no settings.
- **Timing by the clock:** Altirra runs at the real machine's speed, so a busy PC can delay the start;
  count frames in the program, not seconds, for anything that matters.
- `Altirra64.exe /?` shows the switches in a window rather than printing them.
