# Platform packages

A target is a folder, a **platform package**: `platform.json` (the machine's facts), Grousy modules, and
sometimes a .NET plug-in. The four built-in targets are packages in `platforms/` beside the compiler, and
the best examples to read. Read this page when a program is for a machine that is not built in, or when
you write or change a package. The user guide has every field
(`docs/guide/15-platform-packages.md` in the Grousy repository), and `schema/platform-1.json` checks the
file in an editor. That repository also has a whole package, the Commodore VIC-20's, with a plug-in and a
project that uses it: `examples/packages/`.

## Using a package

- **Installed, for every program:** `grousy platform install <folder or .zip>`, then `--target <name>` or a
  build's `"target"`. `grousy platform list` shows what is there, `grousy platform uninstall <name>` removes
  one, `grousy platform verify` checks them again after the compiler was upgraded. They go in the user's data folder, or in the folder the variable `GROUSY_HOME` names: set it to a
  temporary folder in a test, so that the user's own packages stay as they are.
- **For one project:** `"platforms": [ "vendor/vic20" ]` in `grousy.json`, a path from that file.
- A package with a DLL runs that code inside the compiler: do not install one from a source the user has
  not named.
- **Variants** are the machine's forms (a memory expansion, PAL or NTSC). A build lists them,
  `"variants": [ "8k", "ntsc" ]`, at most one of each group; a group it does not name gets the group's
  first. They are only in project files: no option chooses one.

## The smallest useful package

A program file, a memory map, and a run section, so that `grousy run` prints and shows the screen:

```json
// packages/vic20/platform.json
{
  "name": "vic20", "title": "VIC-20", "description": "Commodore VIC-20",
  "cpu": "nmos6502",
  "load": "$1001",
  "header": { "name": "BASIC line", "bytes": [ "$0B", "$10", "$0A", "$00", "$9E", "$34", "$31", "$30", "$39", "$00", "$00", "$00" ] },
  "memory": {
    "program": [ "$1001..=$1DFF" ],
    "zeropage": [ "$00..=$8F", "$FB..=$FE" ],
    "volatile": [ "$A0..=$A2", "$9000..=$9FFF" ],
    "rom": [ "$8000..=$8FFF", "$C000..=$FFFF" ]
  },
  "encoding": "petscii",
  "file": { "writer": "prg", "extension": ".prg" },
  "labels": "vice",
  "variants": {
    "video": {
      "pal": { "title": "PAL" },
      "ntsc": { "title": "NTSC", "parameters": { "vic20": { "LINE_CYCLES": 65 } } }
    }
  },
  "run": {
    "start": { "$1E00..=$1FF9": "$20", "$D3": "$00", "$D6": "$00" },
    "screen": { "address": "$1E00", "columns": 22, "rows": 23,
                "chars": { "$00": "@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^< !\"#$%&'()*+,-./0123456789:;<=>?" } },
    "console": { "cursor": { "row": "$D6", "column": "$D3" }, "blank": "$20",
                 "controls": { "$0D": "newLine", "$93": "clear" },
                 "codes": { "$20..=$3F": "$20", "$40..=$5F": "$00" } },
    "routines": { "$FFD2": { "routine": "print", "name": "CHROUT", "set": { "C": 0 } } }
  }
}
```

A module beside it. Its header declares the parameters that variants set, with the first variant's values:

```grousy
// packages/vic20/vic20.grousy
//! The VIC-20's KERNAL and its timing.
module vic20(LINE_CYCLES: u8 = 71)

/// Print one PETSCII character at the cursor (CHROUT).
/// @param ch the PETSCII character
fn chrout(ch: u8 using A) @ $FFD2 keeps X, Y
```

A program for it, and its project:

```grousy
// hello/hello.grousy
import vic20
var cycles: u8

fn main() {
    vic20.chrout('H')
    vic20.chrout('I')
    cycles = vic20.LINE_CYCLES
}
```

```json
// hello/grousy.json
{
  "platforms": [ "../packages/vic20" ],
  "target": "vic20",
  "main": "hello.grousy",
  "default": "pal",
  "builds": { "pal": { }, "ntsc": { "variants": [ "ntsc" ] } }
}
```

```console
$ grousy run --dump cycles hello/grousy.json ntsc
Main returned: 40 cycles (27 in main)
A=$41 X=$5A Y=$C3 SP=$FF PC=$1015
Printed:
  HI
cycles $0000 u8 = 65 ($41)
```

## What you would not guess

- **Numbers are strings**, one Grousy literal each (`"$1001"`, `"4097"`); a range is `"first..=last"`, both
  included. Counts and `true`/`false` are plain JSON.
- **`header` holds the start address in its bytes.** The BASIC line above is `10 SYS 4109`: the code starts
  right after the header, at `load` plus its length. A variant that moves `load` needs its own `header`.
- **Give only memory that is free.** Leave out of `zeropage` and `program` what the ROM's interrupt and the
  routines that programs call use; bytes that change by themselves are `volatile`.
- **A module of the package replaces the portable one of its name** (`bcd` in the NES's). Every public name
  has a `///` comment. Keep a program's main file out of the folder that holds the package's folder:
  `vic20/` beside a main file is also that program's own folder for the target `vic20`.
- **A group's first variant is the default** and gives only a `title`. Another one replaces whole fields, but
  `memory` and `run` member by member, so a variant that moves the screen repeats all of `run.screen`,
  `run.start` and, for a console with colors, `run.console`. Two groups cannot change the same member.
  A variant that differs little from another of its group names it, and gives a title and only what differs:
  `"16k": { "title": "16 KB", "base": "8k", "memory": { "program": [ "$1201..=$5FFF" ] } }`.
- **`"extends": "vic20"` shares a library and nothing else**: imports look in the package's folder, then in
  the parent's. The package's variants and board options may set the parent's module parameters too.
- **Every variant has a `title`**, and a value a variant or an option gives a parameter fits its type.
- **A `jsr` to a ROM address that `run.routines` does not list stops the run**, naming the address. Add
  only what programs call. The core routines: `print`, `return`, `stop`, `clear`, `cbm.plot`, `cbm.setnam`,
  `cbm.setlfs`, `cbm.load`, `atari.cio`, `atari.setvbv`, `prodos.mli`; `return` sets registers and memory,
  enough for most.
- **A startup file** (`"startup"`) is only for a machine that needs work before `main`. Its
  `asm fn reset()` comes first in the program and ends with `jmp build.setup`, or `jmp build.setup_values`
  when it cleared all of RAM. A build can name its own with `"startup"`.
- **Boards** (`"boards"`) are cartridges. `banks` is one window or a list; bank n of a window is at n times
  the window's size in the ROM, so two modules in different windows cannot use the same part of it.
  `"vectors": { "default": "ignore", "required": [ "reset" ] }` names the function an unset vector points
  to, and the vectors that some `data` must set. On a platform with a `program` area, a board gives `"variables"`, the
  machine's RAM that is free with the cartridge in (a range, or a list with one for each size of the image); `"ram"` is a second piece, on
  the board or in the machine, and `"zeropage"` a list that replaces the platform's; `data` placed outside
  the ROM is then copied to RAM. The `header` is not in a cartridge: write the cartridge's own as `data` in the startup
  file (`platforms/c64/standard_startup.grousy`). The board's `"run"` may give `"start"`, memory
  as the machine starts with it. A program that is too large is told what the board holds, from its `"rom"`.
- **A board with no fixed bank** gives `"program"`, the RAM that the program runs in, in place of `"rom"`. Its startup file is in bank 0, with the program's bytes
  after it and in the banks above the modules': `reset` copies them to their places by the list `build.moves` (7 bytes a piece: the bank, the address there, the address in RAM, the
  count; `$FF` ends it), from code that it puts in RAM, and goes on in `build.setup`. `"eachBank": { "first": 9 }` copies the first bytes of bank 0 to every
  bank, `"last"` the last ones, and `"min"` in `banks` is for an image of one size (`platforms/c64/magicdesk_startup.grousy`,
  `platforms/atari/atarimax_startup.grousy`).
- **A plug-in is the last step**: a DLL named in `"plugin"`, for a file format, a ROM routine with state, or
  chips. It references only `Grousy.Plugins`, every name it gives starts with its own (`vic20.rdtim`), and it
  can use few parts of .NET (no files, no spans). `grousy platform install` checks that; still run it with
  the released compiler, which lacks members a build from source has.

- **The writers for `"file"`:** `prg`, `crt` (C64), `xex`, `car` (Atari), `prodos`, `ines` and `raw`.

## Checking a package

Work in this order: a project with `"platforms"` and a small program; the listing (`.lst`), for the first
bytes and the startup; `grousy run --screen` on programs that print; the real machine's emulator, once for
each variant, since `grousy run` believes what `platform.json` says; then
`grousy platform install` with `GROUSY_HOME` set to an empty folder, which also checks each module and every
name the description gives.
