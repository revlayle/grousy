---
name: grousy-emulators
description: Running a Grousy program in a real machine's emulator - VICE for the Commodore 64, Altirra for the Atari 8-bit, AppleWin for the Apple II, Mesen for the NES - to see it, to debug it with the labels the compiler writes (breakpoints and watches by name), or to take a screenshot and stop, so an agent can check the picture. Which files a build writes and where, the command to start each emulator with the image and its labels, the machine models to check on (PAL and NTSC, 800 and 800XL, IIe and II+), what each machine needs beyond the image (a ProDOS boot disk, a C64 disk with overlays, the Atari's H: device), scripts for screenshots, and the pitfalls. Use when a Grousy program has to be checked or debugged on an emulated C64, Atari, Apple II or NES, beyond what `grousy run` shows.
---

# Grousy programs in emulators

`grousy run` (the `grousy` skill) runs a program in the compiler's own 6502 with plain RAM for the
chips: no picture, no sound, no raster or display list timing. To see a program, time it on the
machine, or debug what only the machine does, run it in that machine's emulator. This skill says how,
for the four machines Grousy targets, and how an agent can check the result with a screenshot.

Grousy starts no emulator itself. It writes the image and a label file for the emulator; you start the
emulator with them, as below.

## Which page

| Machine | Emulator | Page | The build writes |
|---|---|---|---|
| Commodore 64 (`--target c64`) | VICE (`x64sc`) | `vice.md` | `game.prg`, or `game.crt` for a cartridge; labels `game.vs` |
| Atari 8-bit (`--target atari`) | Altirra | `altirra.md` | `game.xex`, or `game.car` for a cartridge; labels `game.lbl` |
| Apple II (`--target apple2`) | AppleWin | `applewin.md` | `game.system` (a ProDOS system file, not a disk), labels `game.sym` |
| NES (`--target nes`) | Mesen 2 | `mesen.md` | `game.nes` (iNES), labels `game.mlb` |

Overlays and other files the build writes (`level1.prg`, `level1.xex`, `level1.bin`) go beside the image;
each page says how the machine finds them.

## Where the files are

- A build of a project file (`grousy grousy.json`, or `grousy game.grousy` when a `grousy.json` names
  `game.grousy` as a build's main file) writes into `build/<build name>/` beside `grousy.json`, each file
  named after the build's `"output"` (or the main file): build `c64` with `"output": "game"` writes
  `build/c64/game.prg` and `build/c64/game.vs`.
- A file compiled with no project (`grousy --target c64 game.grousy`) writes them next to the source.
- `grousy --json` lists the files it wrote under `files`, and the memory report gives each overlay's
  address range.

The commands in these pages use `build/game/game.*`; put your build's folder and name there.

## Finding the emulator

The pages name each emulator's program (`x64sc`, `Altirra64.exe`, `AppleWin-x64.exe`, `Mesen`). Look for
it on `PATH` first (`Get-Command x64sc` in PowerShell, `command -v x64sc` in a POSIX shell). If it is not
there, ask the user where it is installed; do not guess an install folder, and do not install an
emulator without asking.

## The scripts

The emulators that need a window (Altirra, AppleWin) cannot be stopped from their command line with a
picture saved, and AppleWin boots only a disk image. The scripts in `scripts/`, beside this file, do
that work. They need PowerShell 7 (`pwsh`, on Windows, macOS and Linux) and find the emulator on
`PATH`, or take its path as a parameter.

| Script | What it does | Runs on |
|---|---|---|
| `scripts/altirra-shot.ps1` | runs a `.xex` or a `.car` in Altirra, saves the window's picture after some seconds, closes it | Windows |
| `scripts/apple2-disk.ps1` | puts a `.system` file (and overlays) on a ProDOS boot disk, with CiderPress II's `cp2` | where `cp2` runs |
| `scripts/applewin-shot.ps1` | boots a disk in AppleWin, saves the window's picture after some seconds, closes it | Windows |
| `scripts/mesen-shot.ps1` | runs a `.nes` in Mesen with no window, saves the screen after some frames | Windows, macOS, Linux |

VICE needs no script: `x64sc` saves a screenshot and stops by itself (`vice.md`). Give the scripts'
paths in full (this skill's folder, then `scripts/`), and the files' paths from the folder you run in.

## Checking with a screenshot

An agent cannot watch an emulator, so the check is a picture taken at a set time, then read:

- Pick a time when the screen stands still (a title page, a result that stays), well after the
  program gets there. VICE (by cycles) and Mesen (by frames) give the same picture every run, with no
  input. Altirra and AppleWin run by the clock, and their start takes a varying time: take several
  shots in one run (`22,26,30`) and use the one that shows what you wait for.
- Read the PNG (an agent can look at an image). To compare with an earlier shot, compare the pixels and
  allow a small difference (Grousy's own tests allow 1%), since sprites and timers may move a little.
- A shot only shows what is on the screen. For values, also run the logic in `grousy run` with
  `--dump`, or read memory through the labels in the emulator's debugger or script.

## Pitfalls on every machine

- **From Git Bash on Windows,** an argument that starts with `/` (Altirra's `/skipsetup`, `/nobasic`) is
  rewritten into a path under Git's folder, and the emulator says it cannot open it. Run the commands in
  PowerShell, or put `MSYS_NO_PATHCONV=1` in front of them. `altirra-shot.ps1` turns such paths back.
- **Settings files.** Altirra and AppleWin keep their settings in the registry, or in an `.ini` file
  beside the program (portable mode). The scripts run each emulator on a copy of its settings, so a
  run never changes the user's; when you start one by hand, the settings it saves at exit are the user's.
- **One window emulator at a time** for screenshots: a second run can share the settings file, and a
  busy machine slows the clock-driven emulators so the picture comes later.
