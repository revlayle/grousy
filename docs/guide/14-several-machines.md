# 14. A game for several machines

[Guide index](README.md) · previous: [13. Grammar](13-grammar.md)

One Grousy program can build for the C64, the Atari, the Apple II and the NES: the game's rules are written once, and each machine gets its own code for what it does differently, the screen, the sound and the controls. This chapter shows how, with a small game built for two machines, and what [`examples/smashy-smashy/`](../../examples/smashy-smashy/README.md), a platformer on all four, learned doing it.

## 14.1 The layout

```
game/
  grousy.json         the project: a build for each machine
  main.grousy         the main file, for every machine
  game.grousy         the game's rules: shared, names no machine's addresses
  c64/   video.grousy  input.grousy
  nes/   video.grousy  input.grousy
```

- **Shared modules** hold the game: its states, the player, the enemies, the score. They import the front end by plain names (`import video`), and each build finds the target's file: `c64/video.grousy` in a C64 build, `nes/video.grousy` in a NES build ([2.11](02-language.md#211-modules)).
- **Each machine's folder** has the same modules with the same names, constants and functions, each written for its machine.
- **A build for each machine** in `grousy.json` ([1.2](01-getting-started.md#12-targets-and-project-files)): its target, and its memory map or cartridge where it needs one (the NES always, for its board; the Apple II for its hi-res pages). The map is the build's, so the machines share `main.grousy`, which just calls the shared game. Only a machine whose main file places modules in overlays or banks needs its own, in its folder (smashy smashy's `apple2/main.grousy` and `nes/main.grousy`).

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
  "$schema": "https://grousy.dev/schema/project-1.json",
  "description": "The game, for the C64 and the NES",
  "default": "c64",
  "builds": {
    "c64": { "target": "c64", "main": "main.grousy", "output": "game-c64" },
    "nes": { "target": "nes", "main": "main.grousy", "output": "game-nes",
             "cartridge": { "board": "nrom", "options": [ "vertical" ] } }
  }
}
```

`grousy game/grousy.json` builds both, each under its heading; `grousy game/grousy.json nes` builds one.

## 14.2 What each machine provides

The front end's modules are the interface between the rules and the machine. Keep it small and the same everywhere: the same constant names (so `input.LEFT` means "left" on every machine, whatever bit the hardware uses), the same functions with the same parameters.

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

- **A function one machine does not need** is still there, empty, and `inline` so it costs nothing: smashy smashy's `video.center_line()` places messages on the NES's scrolling playfield and is `inline fn center_line(n: u8) { }` on the others.
- **Build every target after a change.** A function missing from one machine's module shows only in that machine's build.
- **Machines differ in more than hardware.** Text is in each machine's encoding; the NES has none, so its build declares one ([2.12](02-language.md#212-encodings)). The library's numbers are written in each machine's codes ([5.3](05-library.md#53-mem-and-text)). `bcd` works everywhere, more slowly on the NES ([5.5](05-library.md#55-bcd)).

## 14.3 The game's speed

The rules run in **ticks**, a fixed number a second; the machines' frames are not the same. Smashy smashy runs 50 ticks a second everywhere, the speed of a PAL C64:

| Machine | Where a tick comes from |
|---|---|
| C64 (PAL) | A raster interrupt once a frame: 50 a second |
| Atari | The VBI, once a frame; on NTSC (60 Hz) every sixth frame has no tick |
| Apple II | No interrupt: the program watches the vertical blank on a IIe or IIgs, and estimates the time on a II+ ([8.7](08-apple2.md#87-techniques-for-games)) |
| NES | The NMI, once a frame; at 60 Hz every sixth frame has no tick |

The handler counts the **ticks owed**, and the game runs one whenever one is owed. A tick that takes longer than a frame borrows from the next instead of being lost, so the game keeps its speed, and the limit (2 here) keeps a long pause, such as making a level, from being followed by a burst of ticks. `nes/video.grousy`:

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

`owed` is used by main and by the handler, so it is volatile by itself ([10.13](10-behavior.md#1013-a-fixed-address-is-ordinary-memory-unless-it-is-io)): the wait reads it on every pass.

- **Tell 50 Hz from 60 Hz at the start.** The Atari has a register for it (`atari.gtia_in.pal`); the NES and the Apple II time a frame ([9.9](09-nes.md#99-techniques-for-games), [8.7](08-apple2.md#87-techniques-for-games)).
- **Skip the drawing, never the rules.** Where drawing is slow (the Apple II), a tick that is already late runs the rules and leaves the screen until the next, at most a few times in a row.
- **Sound steps by the tick too**, so effects have the same length on every machine.

## 14.4 Memory on each machine

What a game has, and what usually runs short:

| Machine | Room for the program | What is tight |
|---|---|---|
| C64 | `$0801-$9FFF`, about 38 KB, and more with the BASIC ROM off | The VIC-II sees one 16 KB bank: screens, characters and sprites must share it |
| Atari | `$2000-$BC1F`, about 39 KB with BASIC off | The display list may not cross a 1 KB boundary, nor a screen a 4 KB one ([7.3](07-atari.md#73-display-lists)) |
| Apple II | `$0800-$1FFF` and `$6000-$BEFF` with both hi-res pages shown, 30,464 bytes | Everything: pre-shifted sprites are large ([8.7](08-apple2.md#87-techniques-for-games)) |
| NES | 32 KB of ROM on `nrom`, up to 256 KB in banks; 2 KB of RAM | RAM: on `mmc1`, 8 KB more ([9.5](09-nes.md#95-rom-banks)) |

The report after each build gives the free room on each machine; build all of them whenever the shared code grows. Code that only some machines need (a title screen loaded from disk on the Apple II, a bank on the NES) goes in that machine's own main file, as an overlay or a bank.

## 14.5 One known result for every machine

Write the rules so that the same inputs give the same state on every machine, and check it:

- **A test `main` in `grousy run`** ([12.9](12-run-and-bench.md#129-a-run-as-a-test)): import the shared modules, set a seed, run the rules for a number of ticks with set input, and dump the state. The rules name no hardware, so the same test builds for every target, and the dumps must match.
- **Count in ticks, not frames or cycles.** A state after 2,000 ticks does not depend on how fast each machine is; smashy smashy's NES and Apple II builds reach the same state after 2,000 ticks.
- **Random numbers from a set seed** give the same levels everywhere: `random` is the same code on every machine. Seed from the player's timing only in the real game ([8.7](08-apple2.md#87-techniques-for-games), [9.9](09-nes.md#99-techniques-for-games)).
- **Then look at it on each machine's emulator** ([1.4](01-getting-started.md#14-running-a-program)): the pictures, the sound and the speed are what `grousy run` does not show ([12.10](12-run-and-bench.md#1210-what-grousy-run-does-not-show)).

## 14.6 What to read next

- Each machine's chapter: [C64](06-c64.md), [Atari](07-atari.md#78-techniques-for-games), [Apple II](08-apple2.md#87-techniques-for-games), [NES](09-nes.md#99-techniques-for-games).
- The skill's machine pages ([`.claude/skills/grousy/`](../../.claude/skills/grousy/SKILL.md)) have each machine's techniques in full, with a whole small program at the end of each.
- [`examples/smashy-smashy/`](../../examples/smashy-smashy/README.md): its README describes each front end, and its `gaps.md` the measurements behind its choices.
