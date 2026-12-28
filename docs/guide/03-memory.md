# 3. Memory

[Guide index](README.md) · previous: [2. The language](02-language.md) · next: [4. Compile-time code](04-compile-time.md)

## 3.1 The memory map

Each target has a default memory map:

| Target | Code starts at | Variables up to | Free zero page |
|---|---|---|---|
| `c64` | `$0801` (BASIC line) | `$9FFF` | `$02-$8F`, `$FB-$FE` |
| `atari` | `$2000` | `$BC1F`, below the OS's screen | `$80-$FF` |
| `apple2` | `$2000` | `$BEFF`, below ProDOS's global page | `$50-$FF`, then `$00-$1F` |
| `nes` | `$8000` (NROM) or `$C000` (the fixed bank of UxROM and MMC1), in ROM | `$0200-$07FF` (RAM), on MMC1 also `$6000-$7FFF` | `$00-$FF` |

Code, `data` and variables follow each other from the code start. The compiler selects which variables go in zero page, and it puts the most-used variables there first. Functions that never run at the same time share the memory of their variables ([10.11](10-behavior.md#1011-functions-that-never-run-together-share-memory)). The Apple II's default program area includes hi-res page 1. A program that draws hi-res graphics moves itself out of the way ([Apple II](08-apple2.md)).

## 3.2 A build's memory map

The `memory` field of a build in the project file ([1.2](01-getting-started.md#12-targets-and-project-files)) changes the map. The map belongs to the build, not to the source. Thus two builds of one main file can have different maps. A program for several machines needs a separate main file for a machine only where that machine puts modules in overlays or banks ([2.11](02-language.md#211-modules)).

```jsonc
"sprites": { "target": "c64", "main": "sprites.grousy",
             "memory": { "reserved": [ "$2000..=$2FFF" ],                 // VIC graphics: the compiler places nothing here
                         "regions":  { "buffers": "$C000..=$CFFF" } } }    // used only on request
```
```
data ball: [u8; 63] @ $2000 = [ ... ]   // loaded with the program, at that address
var map: [u8; 4096] @ buffers
```

A range is a string, `"start..=end"`, which includes both ends. Its ends are constant expressions, which the compiler reads as if they were at the top level of the build's main file. They can use literals, the main file's constants, and the constants of modules that the main file imports (`"player_api.CODE_FIRST - 2..=player_api.CODE_LAST"`, [3.3](#33-binaries-without-main)). The compiler reports an error in a range at its location in `grousy.json`.

A `reserved` range is also the simple way to keep memory for your own use. Name its start one time in the main file, use the name in the range, and point into it:

```jsonc
"memory": { "reserved": [ "MAP..=MAP + $07FF" ] }      // 2 KB, never touched by the compiler or startup
```
```
const MAP: u16 = $4000

var p: ptr u8 = (MAP + 256) as ptr u8
p[44] = 1                           // byte 300 of the map: sta (p),y
```

The startup code does not clear the range. Each field of `memory` is a kind of memory, and all fields are optional. The kinds without a name hold a list of ranges. The kinds that `@ name` points at hold an object that maps each name to its range:

| Field | Holds | Meaning |
|---|---|---|
| `program` | ranges | Code, `data` and variables. Replaces the platform's areas. Code and `data` fill the areas in the order of the list |
| `zeropage` | ranges | Zero-page bytes that the compiler can use. Replaces the platform's |
| `reserved` | ranges | The compiler puts nothing here, except what you put there with `@` |
| `regions` | names | Used only when you ask: `var map: [u8; 2048] @ buffers`, or at an offset, `@ buffers + $100` |
| `volatile` | ranges | Memory that changes without the program, in addition to the platform's I/O areas |
| `overlays` | names | Overlay areas ([3.5](#35-overlays)) |
| `banks` | names | Bank areas, for a cartridge with ROM banks ([C64](06-c64.md#613-the-magicdesk-board), [Atari](07-atari.md#710-the-atarimax-board), [NES](09-nes.md#95-rom-banks)) |
| `chr` | names | NES only: the tile ROM ([NES](09-nes.md)) |

Ranges cannot overlap. The exception is a `volatile` range inside a different kind. The name of a region, overlay, bank or tile area cannot also be a name in the main file, so `@ name` has one meaning.

The compiler never splits a function across areas. It always keeps `data` that has a placement (an address, a region, an offset), even when no code names it. The reason is that hardware can read it there (sprites, tiles, vectors).

## 3.3 Binaries without `main`

A main file with `export` and no `main` builds a **binary** for another program to call, such as a music player. The binary starts with a jump table: `setup`, then the exports in order. The compiler also writes `name_api.grousy` for the host to import. Binaries are for targets that load files from disk or tape. Thus the NES has no binaries: a NES program is one cartridge image that starts in `main` ([9.1](09-nes.md#91-the-target)).

Usually the binary and its host are two builds of one project. The binary comes first, because the host imports what the binary's build writes:

```jsonc
"target": "c64",
"builds": {
  "player": { "main": "player.grousy",
              "memory": { "program": [ "$C000..=$CFFF" ], "zeropage": [ "$FB..=$FE" ] } },
  "host":   { "main": "player_host.grousy",
              "memory": { "reserved": [ "player_api.CODE_FIRST - 2..=player_api.CODE_LAST",
                                        "player_api.ZP_FIRST..=player_api.ZP_LAST" ] } }
}
```

`player.grousy`:

```
export init, play

var frame: u8

fn init() { frame = 0 }
fn play() { frame += 1 }
```

The compiler writes `build/player/player.prg` (it loads at `$C000` and has no BASIC line). It writes `player_api.grousy` next to `player.grousy`, because the interface module is source that the host imports:

```
const CODE_FIRST = $C000      // the program file: code, data and the gaps between
const CODE_LAST = $C016
const ZP_FIRST = $FB      // zero page used by the binary
const ZP_LAST = $FB

fn setup() @ $C000 keeps X, Y
fn init() @ $C003 keeps X, Y
fn play() @ $C006 keeps A, X, Y
```

The host's build reserves the binary's memory with the constants of the interface module, as above, and the host calls the binary. Here the host also holds the binary inside its own file. The path of `include_bytes` is relative to the source, so it names the folder of the binary's build:

```
import player_api

// The .prg's two load-address bytes land just below the code.
data player @ player_api.CODE_FIRST - 2 = include_bytes("build/player/player.prg")

fn main() {
    player_api.setup()                   // once, before any other entry
    player_api.init()
    while true { player_api.play() }
}
```

Two builds cannot write the same interface module. To build one binary for two targets, give it a main file for each target.

An export table is part of the program file, as `data` at a fixed address is. Thus the file includes everything between the code and the table. For example, `export add @ $C000` in a program that starts at `$0801` writes a 47 KB `.prg`. Put the table next to the code, or in its own small `program` area.

**When the host calls fixed addresses.** The first entry of the table is always `setup`, which takes 3 bytes. Some hosts have no `setup` call, and expect the first export at a given address, such as `$1000`. Then start the program area 3 bytes lower:

```jsonc
"player": { "main": "player.grousy", "memory": { "program": [ "$0FFD..=$1FFF" ] } }
```

With `export init, play`, `init` is at `$1000` and `play` is at `$1003`. If the host never calls `setup`, the globals are not zeroed, and variables do not get their initial values. Thus `init` must set each variable itself.

The entries of a binary share their memory. Thus the host must not call one entry from an interrupt while a different entry runs ([10.10](10-behavior.md#1010-binaries-plug-ins-and-exports)).

## 3.4 Plug-ins

Some games load levels that are built separately, possibly later or by a different person. Such a game describes the levels in an **interface module** that you write by hand. The module has routines at fixed addresses, `volatile` fixed variables for data that every level supplies, and constants for the slot. The game imports the module and calls the routines. Each level is a binary with `export level_api`. The compiler checks the level against the module. The level must have a function for each routine, with the same registers, return and `keeps`, and a `data` for each `volatile` variable.

The interface has these rules:

- It must declare `setup` at its first address. The level's startup code goes there.
- Its routines must be at least 3 bytes apart.
- It cannot have fixed inputs.

A level implements one interface. A game can import as many interfaces as it has slots.

The interface, `level_api.grousy`:

```
struct LevelHeader {
    border: u8          // the border color while the level runs
    goal: u8            // how many updates the level takes
}

const SLOT_FIRST = $6000
const SLOT_LAST = $6FFF
const ZP_FIRST = $FB    // zero page a level may use: the game leaves it alone
const ZP_LAST = $FE
const HEADER = $6009

fn setup() @ $6000                              // first, after loading
fn enter() @ $6003                              // the level starts
fn update() -> bool using carry @ $6006         // one step; true when the level is finished

volatile var header: LevelHeader @ HEADER       // every level's data at a fixed address
```

The game and each level are builds of one project. The game comes first, because its build writes `game_api.grousy`, which the levels import:

```jsonc
"target": "c64",
"builds": {
  "game":   { "main": "game.grousy",
              "memory": { "program": [ "$0801..=$5FFF" ],
                          "reserved": [ "level_api.SLOT_FIRST..=level_api.SLOT_LAST" ] } },
  "forest": { "main": "forest.grousy",
              "memory": { "program": [ "level_api.SLOT_FIRST..=level_api.SLOT_LAST" ],
                          "zeropage": [ "level_api.ZP_FIRST..=level_api.ZP_LAST" ] } }
}
```

A level, `forest.grousy`. Its functions can be in any order, because each one goes where `level_api` puts it.

```
import game_api
import level_api

export level_api

data header: level_api.LevelHeader @ level_api.HEADER = level_api.LevelHeader { border = 5, goal = 3 }
data NAME = "FOREST "
var steps: u8

fn enter() {
    for i in 0..len(NAME) { game_api.show(NAME[i]) }
}

fn update() -> bool using carry {
    steps += 1
    game_api.add_score(10)
    return steps == header.goal
}
```

The other direction: `export add_score, show @ $0900` in a program with `main` puts a jump table at `$0900` and writes `game_api.grousy`. Plug-ins import this module to call the game. The game's build reserves the slot. The game gives two services to its levels, and plays each level that it loads:

```
import c64
import level_api

export add_score, show @ $0900

var score: u16

fn add_score(points: u8 using A) { score += points as u16 }
fn show(ch: u8 using A) { c64.chrout(ch) }

fn play(name: ptr u8, n: u8) {
    if c64.load(name, n, 8) { ... }          // load the level into the slot
    level_api.setup()
    c64.vic.border = level_api.header.border
    level_api.enter()
    while !level_api.update() { }
}
```

The game's build writes `game_api.grousy`. This is why the game's build comes before the builds of the levels:

```
fn add_score(points: u8 using A) @ $0900 keeps X, Y
fn show(ch: u8 using A) @ $0903 keeps X, Y
```

The full example, with a second level and the commands for a disk image, is in `examples/c64/plugins/`.

## 3.5 Overlays

An overlay is a module that the program loads from disk into a shared area when it needs it, such as one level of a game. Overlays in the same area replace each other. The build declares the area, and the main file puts modules in it with `@`:

```jsonc
"levels": { "target": "c64", "main": "levels.grousy",
            "memory": { "program": [ "$0801..=$5FFF" ], "overlays": { "levels": "$6000..=$7FFF" } } }
```
```
import level1 @ levels
import level2 @ levels
```

- **One build.** The compiler compiles the whole program together, but each overlay module goes into its own file (`level1.prg`, `level1.xex`, `level1.bin`). The file is beside the program, in the build's folder, and loads at the start of its area. The report shows each area and how full it is.
- **Variables come with the file.** The compiler stores an overlay's global variables in its file, with their initial values. Thus every load resets them. They are never in zero page. An overlay that needs a zero-page pointer uses a local variable.
- **Loading** is a library call that returns `true` if loading failed:
  - C64: `c64.load(name, len, device)`, with a PETSCII name (`"LEVEL1"`).
  - Atari: `io.load_xex(name, len)`, with a name that includes its device (`"D1:LEVEL1.XEX"`).
  - Apple II: `io.load_bin(name, len)`, with a ProDOS path (`"LEVEL1.BIN"`). It loads the file at the address in its aux type. Call `io.set_prefix()` first in `main`, so that a name without a folder finds a file next to the program ([Apple II](08-apple2.md)).
  - On a cartridge, ROM banks replace overlays ([C64](06-c64.md#613-the-magicdesk-board), [Atari](07-atari.md#710-the-atarimax-board), [NES](09-nes.md#95-rom-banks)).
- **Calls:** resident code calls into an overlay with a plain `jsr`. An overlay can call resident code and overlays in other areas. Two overlays of the same area cannot call each other or use each other's variables, because they are never loaded together. This is a compile error.
- You must make sure that the correct overlay is loaded before you call it ([10.9](10-behavior.md#109-overlays-and-banks)).
- A fixed-address variable over an overlay's file is an error unless it is `volatile`. A `volatile` variable reads the overlay that is loaded at that time. Use it for memory that an overlay loads on purpose, for example a level header.

**Several modules in one overlay.** A module that only one level uses, such as its music, can be in that level's file. Write the name of the overlay's module after `@`, not the name of the area:

```
import level1 @ levels
import song1 @ level1              // in level1.prg, with level1
import level2 @ levels
```

- The two modules are one overlay. The program loads them together, and they can call each other and use each other's variables. Each load also sets the variables of `song1` again.
- The report lists the modules of each file: `level1.prg (level1, song1): 8 of 8192 bytes ($6000-$6007)`.
- Without `@`, `song1` stays in resident memory for the full program. The report names such a module: `Used only by the overlay 'level1', but resident: song1`, with its bytes. This is information, not a warning.
- A module that two overlays use stays resident, or goes in an overlay of a different area.
- Write `implements` ([3.6](#36-overlay-interfaces)) only on the import of the overlay's own module.
- An area cannot have the name of something in the main file, or of a module that it imports. This is an error, because the name after `@` must have one meaning.

`level1.grousy`, an overlay module (`level2.grousy` is the same with `'B'` on the bottom half):

```
import mem

var lives: u8 = 3                  // set again by every load of the file

fn draw() {
    lives += 1
    mem.fill($0400 as ptr u8, screen'A', 480)
}
```

The main program, `levels.grousy`, built with the map above:

```
import c64
import level1 @ levels
import level2 @ levels

data NAME1 = "LEVEL1"
data NAME2 = "LEVEL2"

fn load(name: ptr u8, n: u8) {
    if c64.load(name, n, 8) {
        c64.vic.border = c64.RED        // loading failed
        while true { }
    }
}

fn main() {
    load(addr(NAME1), len(NAME1))
    level1.draw()
    load(addr(NAME2), len(NAME2))
    level2.draw()
}
```

The compiler writes `levels.prg`, `level1.prg` and `level2.prg` in `build/levels/`. To run the program in VICE, put them on a disk image with VICE's `c1541`:

```
c1541 -format levels,01 d64 levels.d64 -write build/levels/levels.prg levels -write build/levels/level1.prg level1 -write build/levels/level2.prg level2
x64sc -autostart levels.d64
```

This is `examples/c64/levels.grousy`, a little shorter. `examples/atari/files.grousy` and `examples/apple2/files.grousy` load an overlay on those machines.

## 3.6 Overlay interfaces

Sometimes several overlays have the same function, such as levels. Then resident code can call the overlay that is loaded, without knowing which one it is. Write an interface module with routines at fixed addresses, as for plug-ins ([3.4](#34-plug-ins)). Then add `implements` to the import of each overlay:

```
import level_api                              // fn init(n: u8 using A) @ $6000, fn update() @ $6003, ...
import level1 @ levels implements level_api
import level2 @ levels implements level_api

level_api.update()                            // jsr $6003: the loaded level's update
```

- At the address of each routine, the compiler puts a `jmp` to the module's function of the same name. It checks the module as it checks a plug-in. The module must have a function for each routine, with the same registers, return and `keeps`, and a `data` for each `volatile` variable.
- The main file must import the interface module itself.
- A call through the interface counts as a call to the function of every level. Thus their memory is shared with other code as usual.
- Inside a level, use the level's own `data` name (`header`), not the interface's name (`level_api.header`). The compiler tells you this.
- `implements` works in the same way for ROM banks, with each implementing module in its own bank.
- `examples/c64/stages.grousy` loads two stages, one after the other, and calls them through `stage_api`. `grousy run` can run it ([11.11](11-fast.md#1111-measuring)).
