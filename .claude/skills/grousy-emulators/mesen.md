# Mesen: the NES

Mesen 2 is an accurate NES emulator (among other machines) for Windows, macOS and Linux. Its program
is `Mesen` (`Mesen.exe` on Windows; on macOS inside `Mesen.app/Contents/MacOS/`). It needs no ROM
images. Grousy's NES build writes `game.nes`, an iNES cartridge image, and `game.mlb`, Mesen labels.
Mesen's test runner runs a Lua script with no window, so NES checks work the same on every system.

## Starting it with the program and its labels

```text
Mesen build/game/game.nes
```

Mesen loads `game.mlb` from beside the image when its debugger's option to load label files
automatically is on, as it is by default. Each label is written for the
memory it is in, not the CPU address: code and data by their place in the PRG ROM (so the same label
works in every bank), variables in the NES's RAM or the cartridge's, tiles in CHR ROM. A module's
names have `_` where Grousy writes a dot: `ship.move` is `ship_move`, `nes.scroll` is `nes_scroll`.

**FCEUX instead.** `--labels fceux` writes FCEUX's labels in place of `game.mlb`: `game.nes.0.nl`,
`game.nes.1.nl`, ... (one per 16 KB bank of PRG ROM, the bank in hex; on NROM-256 the half at $8000 is
0, the half at $C000 is 1; on UxROM the fixed bank is the last) and `game.nes.ram.nl` (RAM, the
cartridge's included). FCEUX's debugger loads them from beside the image by itself (Symbolic debug on),
with the dots kept: `ship.move`.

Settings are in `settings.json`, beside the program when Mesen runs in portable mode, otherwise in the
user's folder (`Documents\Mesen2` on Windows, `~/.config/Mesen2` on Linux).

**60 and 50 Hz.** Mesen takes an image with `(E)` in its name as a PAL (50 Hz) one: copy
`game.nes` to `game (E).nes` to check the 50 Hz timing, or choose the region in the settings. Mesen
looks for the labels under the image's own name, so copy `game.mlb` to `game (E).mlb` as well when the
run uses labels (the debugger, or `emu.getLabelAddress` in a script); without it the copy loads none.

## The debugger: breakpoints and watches by name

Debug, Debugger (Ctrl+D) opens it. With the labels loaded, the disassembly shows names, and every field
that takes an address takes a label:

- **Breakpoints:** right-click the Breakpoints list, Add; give the label (`main`, `ship_move`) as the
  address, and choose execute, read or write. F9 toggles one on the selected line.
- **Watches:** in the Watch list, a label is its address and `[label]` the byte there (`[score]`,
  `[score] + [score+1]*256` for a `u16`).
- Grousy's listing (`game.lst`) gives each source line's CPU address.

## Scripts: labels in Lua

A Lua script (Debug, Script Window, or the test runner below) can find a label and read its memory:

```lua
local l = emu.getLabelAddress("score")      -- { address = ..., memType = ... }: the label's place
local value = emu.read(l.address, l.memType)
```

## A screenshot, then stop

```text
Mesen --testRunner build/game/game.nes check.lua
```

The test runner runs the image with no window, at full speed, until the script calls
`emu.stop(code)`; `code` becomes Mesen's exit code. A script that fails never calls it, so run the test
runner with a time limit. `scripts/mesen-shot.ps1` (PowerShell 7) writes such a script, saves the screen
after the given frames and stops:

```text
pwsh <skill>/scripts/mesen-shot.ps1 build/game/game.nes shot.png 60
pwsh <skill>/scripts/mesen-shot.ps1 build/game/game.nes shot.png 60 120 600
pwsh <skill>/scripts/mesen-shot.ps1 "game (E).nes" shot.png 60
```

`<skill>` is this skill's folder. With several frame counts it saves `shot-60.png`, `shot-120.png`, ...;
it stops after 60 seconds if Mesen does not. It finds `Mesen` on `PATH`, or takes `-Mesen <path>`. The
runs are by frames, not by the clock, so a program with no input gives the same picture every time.

A script of your own can do more: press buttons with `emu.setInput` in an `inputPolled` callback, read
memory through labels as above, and stop with a code that says what it found:

```lua
local n = 0
emu.addEventCallback(function()
  n = n + 1
  if n == 600 then
    local l = emu.getLabelAddress("lives")
    emu.stop(emu.read(l.address, l.memType))   -- the exit code is lives
  end
end, emu.eventType.endFrame)
```

## Pitfalls

- **Scripts' file access.** A script saves a screenshot with `io.open`, which Mesen allows only with
  "Allow access to I/O and OS functions" on (Debug, Script Window, Settings; `AllowIoOsAccess` in
  `settings.json`). Without it, `mesen-shot.ps1` stops with no screenshot.
- **Mesen unpacks its native libraries** into `Documents\Mesen2` (on Windows) on every start, even in
  portable mode, where the settings are beside the program. That folder then holds no settings.
- **Writes to the PPU outside vblank** go wrong on a NES and in Mesen, but not in `grousy run`, which
  does not check them: a screen that is right in `grousy run` and garbled in Mesen usually means one.
- **Sprite memory reads 0 in bits 2 to 4 of each sprite's attributes,** as on a NES, which has no such bits. A script
  that compares it with the buffer in RAM (`nes.oam`) finds a difference where the program set them: mask the
  attributes with `$E3` first.
- **A screenshot taken at the end of a frame shows the frame before.** To check a change of the screen, take the shot
  a frame later.
- The test runner shows no window; open the image normally to watch it run.
