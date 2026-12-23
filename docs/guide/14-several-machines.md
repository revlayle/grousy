# 14. A game for several machines

[Guide index](README.md) · previous: [13. Grammar](13-grammar.md)

One Grousy program can build for the C64, the Atari, the Apple II and the NES. You write the game's rules one time. Each machine gets its own code for what it does differently: the screen, the sound and the controls. This chapter shows how, with a small game built for two machines. It also gives what [`examples/smashy-smashy/`](../../examples/smashy-smashy/README.md), a platformer on all four machines, found during this work.

## 14.1 The layout

```
game/
  grousy.json         the project: a build for each machine
  main.grousy         the main file, for every machine
  game.grousy         the game's rules: shared, names no machine's addresses
  c64/   video.grousy  input.grousy
  nes/   video.grousy  input.grousy
```

- **Shared modules** hold the game: its states, the player, the enemies, the score. They import the front end by plain names (`import video`). Each build finds the target's file: `c64/video.grousy` in a C64 build, and `nes/video.grousy` in a NES build ([2.11](02-language.md#211-modules)).
- **Each machine's folder** has the same modules with the same names, constants and functions, each written for its machine.
- **A build for each machine** in `grousy.json` ([1.2](01-getting-started.md#12-targets-and-project-files)). The build gives its target, and its memory map or cartridge where it needs one. The NES always needs one, for its board. The Apple II needs one for its hi-res pages. The map belongs to the build. Thus the machines share `main.grousy`, which only calls the shared game. Only a machine whose main file puts modules in overlays or banks needs its own main file, in its folder (smashy smashy's `apple2/main.grousy` and `nes/main.grousy`).

`main.grousy`:

```
import game

fn main() {
    game.run()
}
```

`game.grousy`, the shared rules:

```
// The game's logic: no machine's addresses, only the front end's modules.
import video
import input

var x: u8 = 120

fn run() {
    video.init()
    while true {
        video.wait_tick()
        input.read()
        if input.held & input.LEFT != 0 { x -= 1 }
        if input.held & input.RIGHT != 0 { x += 1 }
        video.draw_player(x)
    }
}
```

`grousy.json`:

```jsonc
{
  "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/project-1.json",
  "description": "The game, for the C64 and the NES",
  "default": "c64",
  "builds": {
    "c64": { "target": "c64", "main": "main.grousy", "output": "game-c64" },
    "nes": { "target": "nes", "main": "main.grousy", "output": "game-nes",
             "cartridge": { "board": "nrom", "options": [ "vertical" ] } }
  }
}
```

`grousy game/grousy.json` builds both, each under its heading. `grousy game/grousy.json nes` builds one.

## 14.2 What each machine provides

The front end's modules are the interface between the rules and the machine. Keep it small and the same on all machines. Use the same constant names, so that `input.LEFT` means "left" on every machine, whatever bit the hardware uses. Use the same functions with the same parameters.

`c64/input.grousy` and `nes/input.grousy` read different hardware into the same bits:

```
import c64

const LEFT: u8 = 1
const RIGHT: u8 = 2
const FIRE: u8 = 4

var held: u8

fn read() {
    var port: u8 = c64.cia1.port_a          // joystick 2, 0 = pressed
    held = 0
    if port & 4 == 0 { held |= LEFT }
    if port & 8 == 0 { held |= RIGHT }
    if port & 16 == 0 { held |= FIRE }
}
```

```
import nes

const LEFT: u8 = 1
const RIGHT: u8 = 2
const FIRE: u8 = 4

var held: u8

fn read() {
    var b: u8 = nes.pad(1)
    held = 0
    if b & nes.BTN_LEFT != 0 { held |= LEFT }
    if b & nes.BTN_RIGHT != 0 { held |= RIGHT }
    if b & (nes.BTN_A | nes.BTN_B) != 0 { held |= FIRE }
}
```

- **A function that one machine does not need** is still there, empty, and `inline`, so that it costs nothing. For example, smashy smashy's `video.center_line()` puts messages on the NES's scrolling playfield. On the other machines it is `inline fn center_line(n: u8) { }`.
- **Build every target after a change.** A function that is missing from one machine's module shows only in that machine's build.
- **Machines are different in more than hardware.** Text is in each machine's encoding. The NES has no encoding, so its build declares one ([2.12](02-language.md#212-encodings)). The library writes numbers in each machine's codes ([5.3](05-library.md#53-mem-and-text)). `bcd` works on all machines, but more slowly on the NES ([5.5](05-library.md#55-bcd)).

## 14.3 The game's speed

The rules run in **ticks**, a fixed number each second. The frames of the machines are not the same. Smashy smashy runs 50 ticks a second on all machines, the speed of a PAL C64:

| Machine | Where a tick comes from |
|---|---|
| C64 (PAL) | A raster interrupt one time each frame: 50 a second |
| Atari | The VBI, one time each frame. On NTSC (60 Hz), every sixth frame has no tick |
| Apple II | No interrupt. The program watches the vertical blank on a IIe or IIgs, and estimates the time on a II+ ([8.7](08-apple2.md#87-techniques-for-games)) |
| NES | The NMI, one time each frame. At 60 Hz, every sixth frame has no tick |

The handler counts the **ticks owed**, and the game runs one tick each time that one is owed. A tick that takes longer than a frame borrows from the next tick, and is not lost. Thus the game keeps its speed. The limit (2 here) stops a burst of ticks after a long pause, such as when the game makes a level. `nes/video.grousy`:

```
import nes

var ntsc: bool = true                       // a 60 Hz NES; time a frame at the start to tell
var sixth: u8
var owed: u8

interrupt fn nmi() {
    nes.vblank()
    nes.scroll(0, 0)
    if ntsc {
        sixth += 1
        if sixth == 6 {                     // 60 frames, 50 ticks: leave every sixth out
            sixth = 0
            return
        }
    }
    if owed < 2 { owed += 1 }
}
data nmi_vector: u16 @ $FFFA = addr(nmi)

fn init() {
    nes.hide_sprites()
    nes.oam[0].y = 150
    nes.render_on()
    nes.ppu.ctrl = nes.NMI_ON
}

fn wait_tick() {
    while owed == 0 { }
    owed -= 1
}

fn draw_player(x: u8) {
    nes.oam[0].x = x
}
```

`c64/video.grousy` is the same with a raster interrupt (and no skipped frame on a PAL C64):

```
import c64

var owed: u8

interrupt fn frame() {
    c64.vic.irq_status = 1
    if owed < 2 { owed += 1 }               // a PAL C64: one tick a frame, 50 a second
}

fn init() {
    c64.kernal_off()
    c64.vic.sprite_enable = 1
    c64.vic.sprite0_y = 150
    c64.vic.control1 = $1B
    c64.vic.raster = 250
    c64.vic.irq_enable = 1
    c64.set_irq(addr(frame))
    c64.interrupts_on()
}

fn wait_tick() {
    while owed == 0 { }
    owed -= 1
}

fn draw_player(x: u8) {
    c64.vic.sprite0_x = x
}
```

Main and the handler both use `owed`, so it is automatically volatile ([10.13](10-behavior.md#1013-a-fixed-address-is-ordinary-memory-unless-it-is-io)). The wait reads it on every pass.

- **Find whether the machine is 50 Hz or 60 Hz at the start.** The Atari has a register for this (`atari.gtia_in.pal`). The NES and the Apple II time a frame ([9.9](09-nes.md#99-techniques-for-games), [8.7](08-apple2.md#87-techniques-for-games)).
- **Skip the drawing, never the rules.** Where drawing is slow (the Apple II), a tick that is already late runs the rules, and does not draw the screen until the next tick. Do this at most a few times in sequence.
- **Sound also steps by the tick**, so effects have the same length on every machine.

## 14.4 Memory on each machine

What a game has, and what is usually not sufficient:

| Machine | Room for the program | What is tight |
|---|---|---|
| C64 | `$0801-$9FFF`, about 38 KB, and more with the BASIC ROM off | The VIC-II sees one 16 KB bank. Screens, characters and sprites must share it |
| Atari | `$2000-$BC1F`, about 39 KB with BASIC off | The display list cannot cross a 1 KB boundary, and a screen cannot cross a 4 KB boundary ([7.3](07-atari.md#73-display-lists)) |
| Apple II | `$0800-$1FFF` and `$6000-$BEFF` with both hi-res pages shown, 30,464 bytes | Everything. Pre-shifted sprites are large ([8.7](08-apple2.md#87-techniques-for-games)) |
| NES | 32 KB of ROM on `nrom`, up to 256 KB in banks. 2 KB of RAM | RAM. On `mmc1`, 8 KB more ([9.5](09-nes.md#95-rom-banks)) |

The report after each build gives the free space on each machine. Build all of them each time that the shared code grows. Code that only some machines need goes in that machine's own main file, as an overlay or a bank. Examples are a title screen loaded from disk on the Apple II, and a bank on the NES.

## 14.5 One known result for every machine

Write the rules so that the same inputs give the same state on every machine, and check this:

- **A test `main` in `grousy run`** ([12.9](12-run-and-bench.md#129-a-run-as-a-test)). Import the shared modules, set a seed, run the rules for a number of ticks with set input, and dump the state. The rules name no hardware, so the same test builds for every target, and the dumps must agree.
- **Count in ticks, not frames or cycles.** A state after 2,000 ticks does not depend on the speed of each machine. Smashy smashy's NES and Apple II builds get to the same state after 2,000 ticks.
- **Random numbers from a set seed** give the same levels on all machines, because `random` is the same code on every machine. Seed from the player's timing only in the real game ([8.7](08-apple2.md#87-techniques-for-games), [9.9](09-nes.md#99-techniques-for-games)).
- **Then look at the game on each machine's emulator** ([1.4](01-getting-started.md#14-running-a-program)). `grousy run` does not show the pictures, the sound and the speed ([12.10](12-run-and-bench.md#1210-what-grousy-run-does-not-show)).

## 14.6 What to read next

- Each machine's chapter: [C64](06-c64.md), [Atari](07-atari.md#78-techniques-for-games), [Apple II](08-apple2.md#87-techniques-for-games), [NES](09-nes.md#99-techniques-for-games).
- The skill's machine pages ([`.claude/skills/grousy/`](../../.claude/skills/grousy/SKILL.md)) give each machine's techniques in full, with a complete small program at the end of each page.
- [`examples/smashy-smashy/`](../../examples/smashy-smashy/README.md). Its README describes each front end, and its `gaps.md` gives the measurements behind its choices.
