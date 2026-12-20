# 15. Platform packages

[Guide index](README.md) · previous: [14. A game for several machines](14-several-machines.md)

A target is a **platform package**: a folder that tells the compiler everything about one machine. The four built-in targets (the C64, the Atari, the Apple II and the NES) are packages too. The compiler loads them in the same way as a package from another developer, and it has no list of machines of its own. Thus you can add a 6502 machine to Grousy without a change to the compiler.

This chapter is for the author of a package. It describes every part of a package: the description file, the library, the startup code, the cartridge boards, the platform variants, the model that `grousy run` uses, the label files and the C# plug-in. It ends with a walk through the NES package and the steps to write a new one. To only use a package that another developer wrote, read [15.2](#152-installing-and-using-a-package).

The parts that a package uses make the **published interface**. It has a version, and this chapter describes version 1 ([15.12](#1512-versions)).

## 15.1 What a package holds

The NES package, `platforms/nes/` next to the compiler, uses almost every part:

```
nes/
  platform.json            the description: the machine's facts, its boards, its run model
  nes.grousy               the library: modules that a program imports
  bcd.grousy                 (a module of the package replaces the portable one of the same name)
  uxrom.grousy             a board's module: it selects banks
  mmc1.grousy
  startup.grousy           startup files: the machine's part of the start
  uxrom_startup.grousy
  mmc1_startup.grousy
  mmc1_stub.grousy         a per-bank file: bytes at the end of every bank
  Grousy.Plugins.Nes.dll   the plug-in: C# for what data cannot describe (the PPU, MMC1)
```

A package can also have a `labels/` folder with its own label formats ([15.10](#1510-label-formats)).

Most packages need only some of these parts:

| Part | What it is | Needed |
|---|---|---|
| `platform.json` | The machine's facts as data | Always |
| Library modules | Grousy source that programs import | Usually. A package with no modules is valid |
| Startup files | Grousy or `asm` source that sets up the hardware at start | When the machine needs set-up before the program runs (a cartridge, a system file that moves itself) |
| Boards | Cartridge boards, as objects in `platform.json` | When programs can be cartridges |
| Variants | Alternative facts in `platform.json` (a memory expansion, PAL or NTSC) | When one machine comes in more than one form |
| Run model | The `run` section of `platform.json` | For `grousy run` |
| Label formats | Small JSON files in `labels/` | When the machine's emulator reads a format that is not built in |
| Plug-in | A .NET DLL | Only for what data cannot describe: a new file format, a ROM routine that keeps state, chips that act between instructions, a bank register that is not one of the two data forms |

**Data first.** A package for a machine like the VIC-20, which uses a `.prg` file and the KERNAL's routines, can be JSON and Grousy source only. The built-in writers and the core library of ROM routines already cover it. A plug-in is the last step, not the first.

## 15.2 Installing and using a package

The compiler finds packages in three places:

| Place | Where | Notes |
|---|---|---|
| Built-in | `platforms/` next to the compiler | Ships with Grousy. You cannot uninstall these, and their names are reserved |
| Installed | `platforms/` in your user data folder | `%LOCALAPPDATA%\Grousy` on Windows, `~/Library/Application Support/Grousy` on macOS, `$XDG_DATA_HOME/grousy` or `~/.local/share/grousy` on Linux. The variable `GROUSY_HOME` names a different folder |
| Project | The folders that a project file's `platforms` lists | Only for that project's builds. A project package replaces an installed package of the same name |

**Install a package** from a folder or a `.zip` file:

```
grousy platform install vic20/
grousy platform install vic20-1.2.0.zip
grousy platform list
grousy platform uninstall vic20
```

`install` checks the package before it copies anything:

- `platform.json` reads with no errors, and its interface version is one that the compiler supports.
- Each library module checks as `import m` in a program for the package. Startup and per-bank files are not checked in this step.
- The platform that the package `extends` is installed ([15.3](#153-platformjson-the-top-fields)).
- If the package has a plug-in, the compiler loads it. Each writer, ROM routine, device model and bank model that `platform.json` names, with its settings, must come from the core plug-in or from this plug-in. The DLL can use only the parts of .NET that the release keeps ([15.11](#1511-plug-ins)).

A package with a DLL installs with a notice: the DLL runs inside the compiler when you build or run a program for that platform. If a package of the same name is installed, the new package replaces it and the command prints both versions. `install` reads only local files. It does not download anything.

`grousy platform list` shows each platform's name, title, version, place (built-in, installed or project) and whether it has a DLL. `--json` gives the same data as JSON.

**Use a package in a project** without installing it:

```json
{
  "$schema": "https://grousy.dev/schema/project-1.json",
  "platforms": [ "vendor/vic20" ],
  "target": "vic20",
  "main": "main.grousy",
  "builds": {
    "unexpanded": { },
    "expanded": { "variants": [ "8k" ] }
  }
}
```

The path is relative to the project file's folder. Use this to ship a package with a game, or to test a package while you write it. A project package cannot have a built-in platform's name.

**The language server** reads the installed packages when it starts, and again when they change. A `.grousy` file in a folder that has a `platform.json` is checked as a module of that package, against the package's own files. Thus you get errors and hover while you write a package's library.

**Platform folders in a program** work for every package. In a program for the target `vic20`, `import video` finds `vic20/video.grousy` before `video.grousy` ([2.11](02-language.md#211-modules)).

## 15.3 `platform.json`: the top fields

`platform.json` is JSON with comments (`//` and `/* */`). The JSON schema `schema/platform-1.json` gives every field. Point `$schema` at it to get completion and checks in your editor. The compiler reads only the version number at the end of `$schema`. It never fetches the address.

**Numbers are strings.** Every address, byte and register value is a string that holds one Grousy number literal: decimal, `$` hex or `0b` binary, with `_` separators (`"$0801"`, `"2049"`, `"0b0000_1000"`). A range is two literals joined by `..=` (`"$0801..=$9FFF"`), and both ends are included. Counts and true/false values are plain JSON (`"columns": 40`, `"joinRom": true`). The built-in packages use `$` hex.

The C64's top fields:

```json
{
  "$schema": "https://grousy.dev/schema/platform-1.json",
  "name": "c64",
  "version": "1.0.0",
  "title": "C64",
  "description": "Commodore 64",
  "cpu": "nmos6502",
  "load": "$0801",
  "header": { "name": "BASIC line", "bytes": [ "$0B", "$08", "$0A", "$00", "$9E", "$32", "$30", "$36", "$31", "$00", "$00", "$00" ] },
  "memory": { ... },
  "encoding": "petscii",
  "file": { "writer": "prg", "extension": ".prg" },
  "labels": "vice",
  "run": { ... }
}
```

| Field | Required | What it gives |
|---|---|---|
| `$schema` | No | The schema's address. Its name ends in the interface version (`platform-1.json`) |
| `name` | Yes | The name that `--target` and a build's `"target"` use. Lowercase letters, digits, `_` and `-`, starting with a letter. A package installs into a folder with this name |
| `version` | No | The package's own version (`"1.2.0"`), apart from the interface version. `install` and `list` show it |
| `title` | Yes | The machine's name in messages: `"C64"`, `"Apple II"` |
| `description` | Yes | One line for the help of `--target` |
| `cpu` | Yes | The CPU variant (spec 12.1): `nmos6502`, or `ricoh2a03` for the NES's CPU, which has no decimal mode |
| `load` | Yes | Where the program file loads. The header, then the code, start here |
| `header` | No | Bytes at the load address before the code, such as the C64's BASIC line `10 SYS 2061`. `name` is what messages call it |
| `memory` | Yes | The memory map ([15.4](#154-the-memory-map)) |
| `encoding` | No | The encoding of text without a prefix (spec 2.1). Without it, each program declares its own (the NES) |
| `file` | No | The program file's writer and extension. Without it, the platform has no program file of its own: every build names a board, and each board names its writer (the NES) |
| `plain` | No | The writer and extension of overlays and binaries without `main`, when they are not `file`'s. The Apple II writes programs as `prodos` system files and overlays as `raw` `.bin` files |
| `labels` | Yes | The default label format: the one that the machine's main emulator loads ([15.10](#1510-label-formats)) |
| `startup` | No | The platform's startup file, in the package's folder ([15.6](#156-startup-files)) |
| `boards` | No | The cartridge boards ([15.7](#157-boards)) |
| `variants` | No | The platform variants ([15.8](#158-platform-variants)) |
| `extends` | No | A platform whose library this package extends (below) |
| `plugin` | No | The package's plug-in: the file name of a DLL in the package's folder ([15.11](#1511-plug-ins)) |
| `run` | No | The model that `grousy run` uses ([15.9](#159-the-run-section)) |

The built-in writers are `prg` (a 2-byte load address, then every byte from the lowest address to the highest), `xex` (Atari load segments and a run address), `prodos` (a ProDOS 8 system file), `ines` (a NES cartridge image) and `raw` (the bytes alone).

**`extends`** shares a library, not a description. A package that extends `c64` finds its modules in its own folder first, then in the C64 package's folder. Its `platform.json` is complete in itself: no field comes from the parent. Use it for a machine that runs another machine's code, with a different map or file. A package can extend a package that extends a third one. `install` needs the parent installed, and `uninstall` refuses to remove a package that an installed package extends.

**Errors** in `platform.json` come with their line and column, in the same format as a program's errors. An unknown field is an error, with its place in the message.

## 15.4 The memory map

`memory` gives each kind of memory its ranges. The compiler places the program from this map, as it does for a build's map ([3.2](03-memory.md#32-a-builds-memory-map)).

```json
"memory": {
  "program": [ "$0801..=$9FFF" ],
  "zeropage": [ "$02..=$8F", "$FB..=$FE" ],
  "volatile": [ "$00..=$01", "$A0..=$A2", "$D000..=$DFFF" ],
  "rom": [ "$A000..=$BFFF", "$D000..=$FFFF" ]
}
```

| Kind | What it is |
|---|---|
| `program` | One range from the load address: the code, the data and the variables |
| `zeropage` | The zero page that programs can use, in the order the compiler fills it. The Apple II gives `"$50..=$FF", "$00..=$1F"`, so variables fill from `$50` |
| `volatile` | Memory that changes when the program does not write it: I/O registers, and bytes that the system's interrupt changes (a frame clock, a key buffer). The compiler never removes or reorders an access to it (spec 4) |
| `rom` | ROM when the machine starts. `grousy run` finds no program code here, so a `jsr` into it must reach a ROM routine ([15.9](#159-the-run-section)) or the run stops |
| `ram` | RAM for variables when the code is in ROM, in place of `program` (the NES: `"$0200..=$07FF"`) |

A build's map ([3.2](03-memory.md#32-a-builds-memory-map)) replaces the platform's kinds that it gives. A build cannot give `rom` or `ram`: they are the platform's.

**Give only memory that is really free.** If the OS or a ROM routine that programs call uses a byte, leave it out of `zeropage` and `program`, or put it in `volatile` if the program reads it. The comments in the built-in packages say why each range is there. Do the same in yours.

## 15.5 The library

Each `.grousy` file in the package's folder is a module that a program for the platform can import. The rules are those of any module ([2.11](02-language.md#211-modules)):

- **A module of the package replaces a portable module** of the same name in `lib/`. The NES package has its own `bcd`, since the NES's CPU has no decimal mode.
- **Every public name has a `///` comment.** The compiler's tests check this for the built-in packages, and the language server shows the comment in hover. Say what a value means, with its units or range. For an `asm fn`, also say what it changes that its signature does not show: memory, the decimal flag, interrupts, zero page.
- **A board's module** (`"module": "uxrom"`) can be imported only by a program whose build names that board.
- **Module parameters** are how a build's choices reach the library. A module declares them in its header, with defaults:

  ```
  module vic20(LINE_CYCLES: u8 = 71, NTSC: bool = false)
  ```

  A platform variant ([15.8](#158-platform-variants)) or a board option ([15.7](#157-boards)) can set them. A program reads them as constants (`vic20.LINE_CYCLES`), and an `if` on one compiles only the branch that is taken.

## 15.6 Startup files

A program starts in two parts:

1. **The machine's part** is the startup file: the steps that put the hardware in a known state. It is Grousy or `asm` source in the package, and the listing shows it with its source lines.
2. **The program's part** is the compiler's: it zeroes the globals, copies initial values, calls `main`, and loops forever when `main` returns. This part depends on the program's variables, so no file in a package can hold it.

A platform's `header` (the C64's BASIC line) is part of the file format, not of the start.

**The file that a build uses** is the first that exists of:

1. the build's own `startup` in `grousy.json` (below),
2. the board's `startup` ([15.7](#157-boards)),
3. the platform's `startup`.

With none, the program starts in the compiler's part. The C64 and the Atari have no startup file: the system loads the program and jumps to it, and nothing else is necessary. A binary without `main` gets no startup file.

**The entry.** A startup file has an `asm fn reset()`. The compiler places it first, at the start of the program. It does the machine's steps in its own order, then ends with one of two jumps:

- `jmp build.setup`: the compiler's part.
- `jmp build.setup_values`: the same, without zeroing the globals. Use it when the startup has already cleared all of RAM.

The compiler does not change the file's instructions. The NES's startup for NROM:

```
//! The NES's startup file (spec 12.2, "Startup files"), for NROM.

/// Where the NES starts: interrupts off, the APU's frame IRQ, the stack, the PPU's NMI and rendering and
/// the DMC's IRQ off; then two waits for vblank, with all of RAM cleared between them.
asm fn reset() {
    sei
    cld
    ldx #$40
    stx $4017                       // the APU's frame counter: no IRQ
    ldx #$FF
    txs
    inx
    stx $2000                       // PPUCTRL: no NMI
    stx $2001                       // PPUMASK: rendering off
    stx $4010                       // the DMC: no IRQ
    bit $2002
.vblank1:
    bit $2002
    bpl .vblank1
    txa
.clear_ram:
    sta $00,x
    sta $0100,x
    // ... $0200-$0700
    inx
    bne .clear_ram
.vblank2:
    bit $2002
    bpl .vblank2
    jmp build.setup_values
}

/// The reset vector: the NES starts in reset.
data reset_vector: u16 @ $FFFC = addr(reset)

/// Where an interrupt vector the program does not set points (the board's "vectors"): it returns at once.
asm fn ignore() {
    rti
}
```

A startup file is a module like any other. It can import the package's library (the Apple II's startup imports `apple2` and uses `apple2.exit`), declare constants and `data`, and have module parameters. Its module name comes from its file name, and no program can import it.

**The `build` names** are facts that only the layout knows. You can use them only as `asm` operands in startup and per-bank files. The compiler resolves them as it resolves labels:

| Name | What it is |
|---|---|
| `build.start` | The address of `reset` |
| `build.setup` | The compiler's part: zero the globals, copy initial values, call `main`, halt |
| `build.setup_values` | The same, without zeroing the globals |
| `build.bank_count` | The number of banks the program uses, the fixed bank included |
| `build.move_areas` | The compiler's routine that moves the program's areas to their places (the Apple II's system file loads at `$2000`, so its startup calls this first, with `jsr`) |

An unknown `build` name is an error that lists the valid names. The list is part of the published interface ([15.12](#1512-versions)). A program cannot use these names.

**Vectors and headers in ROM are `data`.** On a cartridge, the CPU's vectors at `$FFFA`-`$FFFF` are in the image, so the compiler places them at compile time. Each side writes the vectors it owns:

- The startup file sets reset: `data reset_vector: u16 @ $FFFC = addr(reset)`.
- The program sets NMI and IRQ, with `data` at `$FFFA` and `$FFFE` ([9.3](09-nes.md#93-interrupt-vectors)).
- The compiler fills only a vector that no `data` sets, with the function of the startup file that the board names (`"vectors": { "default": "ignore" }`).
- A vector that the board lists in `required` is never filled. If no `data` sets it, the build fails with a message that names the board, the vector and its address. The NES's boards require `reset`.
- `data` from the startup file and from the program on the same vector is the usual overlap error. No rule says which one wins.

A cartridge header (the C64's `CBM80`, the Atari's at `$BFFA`) is also `data` in the startup file, with `addr()` of the file's functions.

On machines that load programs from a disk or a tape (the C64, the Atari, the Apple II), the ROM jumps through vectors in RAM. A program sets those in code at run time, and this section does not apply to them.

**A build's own startup.** A build in `grousy.json` can name its own startup file, relative to the project file's folder:

```json
"builds": {
  "nes": { "target": "nes", "cartridge": { "board": "nrom", "options": [ "vertical" ] }, "startup": "src/nes-startup.grousy" }
}
```

It replaces the board's or the platform's file and follows the same rules. The compiler checks only these rules: a `reset`, valid `build` names, and the vectors. It does not check that the file sets the hardware up correctly. That is the file's responsibility. Start from the package's file and change it. There are no partial overrides, such as "replace only step 3". If several startup files share steps, put the steps in library `asm fn`s and call them from each file.

**A per-bank file** is for boards whose state at power-on is not known, so that any bank can be visible when the CPU reads the reset vector. MMC1 is one: every bank must end with the same reset stub and vectors. The board's `eachBank` names the file and the bytes it takes at the end of each bank ([15.7](#157-boards)). The compiler assembles the file once, for its place at the end of the fixed bank, then copies its bytes to the same place in every other bank. The file can name only its own labels and `build.start`. Any other name is an error, since its value could be different in another bank. MMC1's per-bank file:

```
/// Where reset points in every bank: resets MMC1's shift register, which also fixes the last bank at
/// $C000, then jumps to the startup there.
asm fn reset_stub() {
    sei
    ldx #$FF
    stx $8000
    jmp build.start
}

/// The reset vector, in every bank: the stub.
data reset_vector: u16 @ $FFFC = addr(reset_stub)

/// Where an interrupt vector the program does not set points, in every bank: it returns at once.
asm fn ignore() {
    rti
}
```

## 15.7 Boards

A board is a cartridge's hardware: its ROM areas, its bank register, its RAM, the file format of its image. Each board is an object in `boards`, from its name to its fields. The first board is the default. A build names a board in its `cartridge` ([1.2](01-getting-started.md#12-targets-and-project-files)):

```json
"cartridge": { "board": "mmc1", "options": [ "vertical" ] }
```

The NES's MMC1 board:

```json
"mmc1": {
  "title": "MMC1: up to 16 banks of 16 KB, 8 KB of PRG RAM, CHR RAM",
  "rom": [ "$C000..=$FFFF" ],
  "banks": { "area": "$8000..=$BFFF", "max": 16 },
  "ram": "$6000..=$7FFF",
  "module": "mmc1",
  "options": {
    "mirroring": {
      "vertical": { "settings": { "mirroring": 1 }, "parameters": { "mmc1_startup": { "MIRRORING": 2 } } },
      "horizontal": { "settings": { "mirroring": 0 }, "parameters": { "mmc1_startup": { "MIRRORING": 3 } } }
    }
  },
  "required": [ "mirroring" ],
  "startup": "mmc1_startup.grousy",
  "eachBank": { "last": 16, "file": "mmc1_stub.grousy" },
  "vectors": { "default": "ignore", "required": [ "reset" ] },
  "file": { "writer": "ines", "extension": ".nes", "settings": { "mapper": 1 } },
  "run": "nes.mmc1",
  "rules": {
    "needsMain": true,
    "selectOnlyInMain": "an interrupt between the five writes of a bank switch in main would break the switch",
    "forbid": [
      { "kind": "chr", "reason": "has CHR RAM, empty at power-on, not CHR ROM", "fix": "Remove the range, make the tiles ordinary data and copy them to the PPU with nes.ppu_copy" }
    ]
  }
}
```

| Field | Required | What it gives |
|---|---|---|
| `title` | No | What the board is, in the help and in messages |
| `rom` | Yes | The ROM that the resident program fills, in the order the compiler fills it. On a board with banks, this is the fixed area |
| `joinRom` | No | `true`: a program that does not fit the `rom` areas one after the other is laid out again with adjacent areas joined, so a function or a table can cross from one area into the next. NROM gives `"$C000..=$FFFF", "$8000..=$BFFF"` with `joinRom`, so a program of up to 16 KB fills `$C000` up and makes a 16 KB image |
| `banks` | No | The bank windows, and the most banks an image can have, the fixed one included (below) |
| `ram` | No | RAM on the board, for the variables that do not fit in the machine's RAM. The startup file clears it |
| `module` | No | The package's library module that selects banks. Only a program for this board can import it |
| `options` | No | The choices a build makes for this board, in groups (below) |
| `required` | No | The option groups that a build must choose from: they have no default |
| `startup` | No | The board's startup file. It replaces the platform's |
| `eachBank` | No | `last`: the number of bytes at the end of every bank for the per-bank file and the vectors. `file`: the per-bank file ([15.6](#156-startup-files)) |
| `vectors` | No | `default`: the function of the startup or per-bank file that a vector no `data` sets points to. `required`: the vectors that some `data` must set (`reset`, `nmi`, `irq`) |
| `file` | No | The board's program file: `writer` and `extension` when they are not the platform's, and `settings` for the writer (the iNES mapper number) |
| `run` | No | The bank register that `grousy run` models (below) |
| `rules` | No | What a program for this board cannot do (below) |

**Banks.** `banks` is one window or a list of windows. A window is a range of addresses where one bank at a time is visible, and its size is the size of a bank in it. A module goes into a bank with `import m @ area[n]` in the main file, as for overlays ([3.5](03-memory.md#35-overlays), [9.5](09-nes.md#95-rom-banks)). `max` is the most banks an image can have. The compiler lays out the banks that the program uses, then asks the file writer how many banks the file holds (iNES: a power of two). Windows can have different sizes:

```json
"banks": [
  { "area": "$8000..=$9FFF", "max": 64 },
  { "area": "$A000..=$BFFF", "max": 64 }
]
```

The unit that a file format counts in (iNES: PRG ROM in 16 KB, CHR ROM in 8 KB) is the writer's rule, not a bank size.

**Options** work like platform variants ([15.8](#158-platform-variants)). Each group is an object from an option's name to the option. A build names at most one option of each group. Option names are unique in a board. An option can give:

- `settings`: numbers for the file writer, which it gets in `FileImage.Settings` ([15.11](#1511-plug-ins)). The `ines` writer reads `mapper` and `mirroring`.
- `parameters`: module parameters of the package's modules and startup files. MMC1's startup reads `MIRRORING`.

A group that `required` lists has no default: a build that names no option of it is an error, and the message lists the choices. A build can leave out a group that `required` does not list: then none of its options applies.

**The bank register in `grousy run`.** A board's `run` is one of three forms:

| Form | Example | What it models |
|---|---|---|
| Write | `{ "write": "$8000..=$FFFF", "mask": "$0F" }` | A write to the range selects the bank written, ANDed with the mask (UxROM's latch) |
| Access | `{ "access": "$D500..=$D57F" }` | A read or write at the range's first address plus n selects bank n |
| A model | `"nes.mmc1"` | A model from a plug-in: the plug-in's name, a dot, the model's name ([15.11](#1511-plug-ins)) |

Both data forms start with bank 0 and wrap a bank number at the image's bank count. They do not model bus conflicts (UxROM's latch also sees the ROM's byte at the address written). Thus the library's `select` must avoid conflicts itself, as `uxrom.select` does: it writes the bank number over a byte in ROM that holds the same number. A board with `run` must have `banks`.

**Rules** are data with a reason, and the compiler writes the message from the reason:

- `needsMain`: `true` when a program for the board must have `main`. A cartridge has nothing to load a binary from.
- `selectOnlyInMain`: a reason string. No interrupt handler can reach the board module's `select`. The message is "... , and" followed by the reason.
- `forbid`: a list of map kinds (`"kind": "chr"`) or library modules (`"import": "..."`) that a build for the board cannot use. `reason` follows "The board 'name'" in the message. `fix` is a sentence that starts with a verb (Use, Remove, Write, ...).

**A platform with no `file`** requires a board for every build, and every board must name its writer. This is how the NES works.

## 15.8 Platform variants

Some machines come in more than one form: the VIC-20 with or without a memory expansion, a machine for PAL or NTSC television. A **platform variant** gives the facts that change. (A *CPU variant*, `nmos6502` or `ricoh2a03`, is a different thing: the platform gives it, and no build chooses it.)

Variants come in **groups**, one group for each way in which the machine can differ. A build chooses at most one variant of each group. The built-in packages have no variants yet. As an example, a C64 package with PAL and NTSC timing could give:

```json
"variants": {
  "video": {
    "pal": { "title": "PAL" },
    "ntsc": { "title": "NTSC", "parameters": { "c64": { "LINE_CYCLES": 65 } } }
  }
}
```

and its library module would declare `module c64(LINE_CYCLES: u8 = 63)`.

The rules:

- **A group's first variant is the base.** It is the description as written, and it gives only a `title`. A build that names no variant of a group gets the base.
- **A variant replaces fields of the description.** A field replaces the whole field, except `memory` and `run`, which a variant replaces member by member: a variant that gives `"memory": { "program": [ ... ] }` keeps the description's `zeropage`, `volatile` and `rom`. A variant cannot change `$schema`, `name`, `version`, `variants` or `extends`.
- **Two variants of different groups cannot change the same field**, member or parameter. The compiler checks every combination when it reads the package, so this is your error to correct, not the user's.
- **A variant can set module parameters** of the package's modules, from a module to its parameters, each a whole number or `true` or `false`. A program reads them as constants. A program's own import cannot set a parameter that the build's variant sets: the message names the variant.
- **Variant names are unique in the package**, so a build lists only names: `"variants": [ "8k", "ntsc" ]`.

A build names its variants in `grousy.json`, per build or at the top as the default for every build ([1.2](01-getting-started.md#12-targets-and-project-files)). There is no command-line option for variants: use a project file.

**A variant is for facts fixed when the program is built.** If the program can find something out at run time (an Atari's video standard from GTIA), a run-time check in the library is usually better: one image then runs on every machine.

## 15.9 The run section

`run` tells `grousy run` ([12](12-run-and-bench.md)) how to model the machine. The built-in emulator runs the CPU exactly. The run section gives everything else: memory at start, the text screen, the ROM's printing, and ROM routines. A package without `run` builds programs, but `grousy run` cannot run them.

| Field | What it gives |
|---|---|
| `start` | Memory when the machine starts, before the program loads |
| `idle` | The input registers and OS variables with nothing pressed. Written after `start`. `--set` changes them ([12.3](12-run-and-bench.md#123-input-and-frames)) |
| `load` | `"image"` (the default): each area of the program at its own address. `"file"`: the whole file at the platform's load address, for a file that moves its own areas (the Apple II's system file) |
| `startupCallsRom` | `true` when the startup file calls ROM routines, so that the compiler's tests keep the routines even when a test leaves them out (the Apple II) |
| `screen` | The text screen that `--screen` reads |
| `console` | The text console that the ROM's printing writes to |
| `routines` | ROM routines that run in place of the ROM's code |
| `devices` | Chips from a plug-in that act between instructions (the NES's PPU) |
| `help` | Texts for `grousy run --help` |

**`start` and `idle`** are objects from an address or a range to a byte, or from an address to a list of bytes written from there:

```json
"start": {
  "$0400..=$07E7": "$20",          // the screen, cleared
  "$0286": "$0E",                  // COLOR: light blue
  "$20": [ "$00", "$28", "$00", "$18" ]   // four bytes from $20
}
```

Set what the ROM sets before the program runs, if the program can read it: the screen's contents, the cursor, OS pointers. The run fills the memory that `start` and the program do not give with bytes from a fixed seed, as on a machine after its ROM ran ([12.1](12-run-and-bench.md#121-what-the-emulator-is)).

**`screen`** gives `columns`, `rows`, and one of:

- `address`: the screen's address (the C64: `"$0400"`),
- `pointer`: the address of two bytes that hold the screen's address when the run ends (the Atari: `"$58"`, SAVMSC).

`rowAddresses` lists each row's address when the rows do not follow each other in memory (the Apple II). `chars` maps a screen code to the characters of that code and the codes after it. Codes that it does not give show as `#`:

```json
"chars": {
  "$00": "@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^< !\"#$%&'()*+,-./0123456789:;<=>?",
  "$80": "@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^< !\"#$%&'()*+,-./0123456789:;<=>?"
}
```

**`console`** describes how the ROM's printing routine writes to the screen, so that the `print` routine (below) can do the same. The routine masks a code, then either does a control or stores a screen code at the cursor and moves the cursor:

| Field | What it gives |
|---|---|
| `cursor` | The bytes that hold the cursor: `row`, `column`. `columnHigh`: a byte set to 0 with the column (the Atari's COLCRS has two bytes). `line`: two bytes that point to the cursor's row, which characters go through (the Apple II's BASL) |
| `window` | The bytes that hold the window that lines wrap and scroll in: `left`, `right` (inclusive) or `width`, `top`, `bottom` (the row below the window). An edge without a byte is the screen's edge |
| `rowsWrap` | `true`: up from the top row goes to the bottom row, and down from the bottom row goes to the top (the Atari) |
| `blank` | The screen code that clearing and scrolling write. Required |
| `mask` | Codes from `from` on are ANDed with the byte at `address` (the Apple II's INVFLG) |
| `color` | Each character also writes the byte at `from` to color memory at `to`, one byte per cell (the C64's COLOR into color RAM) |
| `controls` | From a code to what it does: `newLine`, `lineFeed`, `clear`, `home`, `up`, `down`, `left`, `right`, `erase`, `back` |
| `codes` | From a code, or a range of codes, to the screen code that it stores (for a range, the first code's). Codes that neither `controls` nor `codes` give do nothing |

**`routines`** maps an address where the machine's ROM has a routine to a routine that runs there instead. When the CPU reaches the address, `grousy run` runs the routine, takes no cycles, and returns as an `rts` would. The order is the order the help lists them in. The C64's:

```json
"routines": {
  "$FFD2": { "routine": "print", "name": "CHROUT", "set": { "C": 0 } },
  "$FFE4": { "routine": "return", "name": "GETIN", "set": { "A": "$00", "Z": 1, "N": 0, "C": 0 } },
  "$FFD5": { "routine": "cbm.load", "name": "LOAD", "note": "for the program's own overlay files (\"LEVEL1\" is level1.prg)" }
}
```

`name` is the ROM's name for the routine, for the help and messages. `note` is what the help says after it. The other fields are the routine's settings. The core library of routines, which every package can name:

| Routine | Settings | What it does |
|---|---|---|
| `print` | `set` | Prints A to the console and to the run's output, then sets the given registers and flags |
| `return` | `set`, `write` | Writes the given memory, sets the given registers and flags, and returns. For routines whose result does not matter to a test (GETIN with no key, the ROM's set-up calls) |
| `stop` | `message` (required) | Stops the run with the message |
| `clear` | none | Clears the console's window and puts the cursor at its top left |
| `cbm.plot` | none | The KERNAL's PLOT: reads or sets the cursor |
| `cbm.setnam`, `cbm.setlfs`, `cbm.load` | none | The KERNAL's file name, file number and LOAD, reading the build's overlay files as the disk |
| `atari.cio` | none | CIO: put bytes on IOCB 0 (the screen editor), and the build's overlay files on IOCBs 1-7 |
| `atari.setvbv` | none | SETVBV: sets a frame-interrupt vector or timer |
| `prodos.mli` | none | The ProDOS MLI: QUIT, CLOSE, GET_PREFIX, SET_PREFIX, and reading the build's overlay files |

In `set`, registers `A`, `X` and `Y` take byte strings, and the flags `N`, `V`, `D`, `I`, `Z` and `C` take the numbers 0 or 1. A routine that prints (`print`, `clear`, `atari.cio`) needs a `console`.

A machine of the same family can name the family's routines from JSON alone. The VIC-20, the PET and the Plus/4 use the KERNAL's calls, so they need no C#. A routine that the core library does not have comes from the package's plug-in, named with the plug-in's name first (`oric.cload`).

A `jsr` to a ROM address with no routine stops the run, with a message that names the address. That is correct for a routine that a test does not need: add routines only for what programs call.

**`devices`** names a device model from the package's plug-in (`"nes.devices"`). With it, every read and write of the program goes through the chips, and the chips' time passes after each instruction. Use it when the machine has chips that a program waits for or that interrupt it: a video chip's frame flag, a timer. `run.help.devices` gives one sentence on what the devices model, so that `grousy run --help` does not need to load the plug-in.

**`help`** gives the help's texts: `screen` (where `--screen` reads: `"$0400 on the C64"`), `idle` (what idle input reads), `unmodelled` (the chips that the run does not model: `"VIC-II, SID or CIA"`), `devices`.

## 15.10 Label formats

The compiler writes a label file with every build, so the program's names show in the emulator's debugger ([1.3](01-getting-started.md#13-what-the-compiler-writes)). A label format is a small JSON file. The built-in formats are in `labels/` next to the compiler: `vice`, `mads` (for Altirra), `applewin`, `mesen` and `fceux`. A package can add its own in its own `labels/` folder. The format's name is its file's name without `.json`. `platform.json`'s `labels` names the default format, and `--labels <name>` writes a different one.

VICE's format:

```json
{
  "$schema": "https://grousy.dev/schema/labels-1.json",
  "extension": ".vs",
  "line": "al C:{addr:x4} .{name}"
}
```

| Field | What it gives |
|---|---|
| `extension` | The label file's extension. The file has the program file's name with this extension |
| `header` | Lines before the labels |
| `line` | One label's line. `{name}` is the label, `{addr}` its address. A number can give its digits as `{addr:X4}` (upper case) or `{addr:x4}` (lower case), or as `{bank:X}` (as many digits as it needs) |
| `places` | For an emulator that names a byte by its place in the image, not its address. From a kind of memory (`ram`, `prg`, `chr`, `work`) to the prefix that `{place}` writes. `{offset}` is the label's offset in that memory. A label in a kind that `places` does not list is left out |
| `files` | For an emulator that reads one file for each kind of memory or each bank. From a kind of memory to a file name, with `{image}` (the program file's name) and `{bank}`. Replaces `extension` |
| `replace` | Characters that the emulator's names cannot hold, and what to write in their place (`{ ".": "_" }`) |

The NES's Mesen format uses `places`, and FCEUX's uses `files`:

```json
{ "extension": ".mlb", "line": "{place}:{offset:X4}:{name}",
  "places": { "ram": "NesInternalRam", "prg": "NesPrgRom", "chr": "NesChrRom", "work": "NesWorkRam" },
  "replace": { ".": "_" } }

{ "files": { "ram": "{image}.ram.nl", "work": "{image}.ram.nl", "prg": "{image}.{bank:X}.nl" },
  "line": "${addr:X4}#{name}#" }
```

The kinds of memory and the banks are those of the build's layout: `ram` is the machine's RAM, `work` a board's RAM, `prg` and `chr` the image's ROM. On a machine without cartridges, use `line` with `{addr}`.

Grousy writes label files. It does not start emulators. To start one with the program and its labels, see the `grousy-emulators` skill ([`.claude/skills/grousy-emulators/`](../../.claude/skills/grousy-emulators/SKILL.md)).

## 15.11 Plug-ins

A plug-in is a .NET DLL in the package's folder that `platform.json`'s `plugin` names (`"plugin": "vic20.dll"`). It holds what data cannot describe:

- **file writers**: a file format that is not built in (a tape image, a disk image, a cartridge format),
- **ROM routines**: a routine that keeps state between calls, such as a file protocol,
- **device models**: chips that act between instructions,
- **bank models**: a bank register that is not one of the two data forms.

The compiler loads a plug-in only in a build's output step, in `grousy run` and in the test harness. Checks (`--check`) and the language server never load it. Thus an error in a name that only the plug-in provides shows when you build or run, or when you install the package.

### The project

A plug-in references only the interface assembly, `Grousy.Plugins` (its source is `src/Grousy.Plugins/` in the Grousy repository). Do not copy the interface assembly into the package: the compiler gives its own.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\Grousy.Plugins\Grousy.Plugins.csproj" Private="false" />
  </ItemGroup>
</Project>
```

The DLL has one public class that implements `IPlugin` and has a public constructor without parameters:

```csharp
using Grousy.Plugins;

public sealed class Vic20Plugin : IPlugin
{
    public string Name => "vic20";
    public int InterfaceVersion => PluginInterface.Version;
    public IReadOnlyList<IFileWriter> Writers { get; } = [new TapWriter()];
    public IReadOnlyList<IRomRoutine> Routines => [];
    // IReadOnlyList<IDeviceModel> Devices and IReadOnlyList<IBankModel> BankModels default to none.
}
```

**Names.** `Name` is lowercase letters, digits and `-`. Every writer, routine, device model and bank model that the plug-in provides has the plug-in's name first and a dot: `vic20.tap`, `nes.devices`, `nes.mmc1`. Thus two plug-ins cannot provide the same name. Only the core plug-in, which ships with the compiler, has names without a prefix (`prg`, `print`).

**What .NET a plug-in can use.** The release of the compiler is one trimmed file, which keeps only the parts of .NET that the compiler uses. `install` reads the plug-in's references, without running it, and refuses a DLL that uses other parts. A plug-in can use:

- the assemblies `Grousy.Plugins`, `System.Collections` and `System.Linq`, all of them,
- from `System.Runtime`, the namespaces `System`, `System.Collections`, `System.Collections.Generic`, `System.Text` and `System.Runtime.CompilerServices`,
- the attributes that the C# compiler writes, from `System.Reflection`, `System.Diagnostics`, `System.Diagnostics.CodeAnalysis` and `System.Runtime.Versioning`.

Thus no files, no network and no threads: a plug-in gets everything it needs through the interface. `System.Memory` is not kept: use `Array.Copy`, not spans. DLLs beside the plug-in that it references are checked in the same way.

The check reads namespaces, not members. The trimmed release keeps only the members of the `System` types that the compiler uses, so a plug-in can pass the check and still need a member that the release does not have. **Test your plug-in with the published compiler**, not only with a build of the compiler from source.

### File writers

```csharp
public interface IFileWriter
{
    string Name { get; }
    bool HoldsGaps { get; }
    byte[] Write(FileImage image);
    int BankCount(int needed) => needed;
}
```

- `Write` gets what the compiler laid out and returns the whole file, as it goes to disk.
- `HoldsGaps`: `true` when the file holds every byte from the lowest address to the highest, gaps included (a `.prg`). `false` when it holds only the runs of bytes (a `.xex`). The build's report lists one range or each run.
- `BankCount`: for a cartridge, how many banks the file holds when the program needs `needed`, by the format's rule. The iNES writer gives a power of two. The compiler lays out that many banks, the fixed bank last, and fills the per-bank bytes in every bank. The count is in banks of the board's size; the writer packs them into the format's units.

`FileImage` gives:

| Member | What it is |
|---|---|
| `First` | The image's first address: the lowest address used, or the platform's load address |
| `Image` | The bytes from `First` on, gaps as zeros. For a cartridge, its ROM in the order the board lays it out |
| `Segments` | The runs of bytes, each with its address |
| `Run` | Where the program starts, for a file that names it (a `.xex`). Null for an overlay, a binary, or a file that the system starts at its load address |
| `Settings` | The board's and the build's options' `settings` ([15.7](#157-boards)), by name: the NES's `mapper` and `mirroring` |
| `Parts` | Other areas of the file, by name: the NES's `chr` |

Size rules that depend on the format (an iNES image's sizes, a cartridge that must be 8 KB) are the writer's.

### ROM routines

```csharp
public interface IRomRoutine
{
    string Name { get; }
    IReadOnlyList<string> Settings { get; }   // any of "set", "write", "message"
    IReadOnlyList<string> Required { get; }
    bool Prints { get; }
    RoutineCall Bind(RoutineSettings settings);
}

public delegate string? RoutineCall(IRun run);
```

`Bind` gets the settings that `platform.json` gives at one address and returns what runs each time the CPU reaches it. The call returns null to go back to the program, or a message that stops the run. `IRun` gives:

- `Registers`: A, X, Y, SP and the flags, which the routine can read and set,
- `Memory`: the CPU's 64 KB,
- `Console`: the text console of `run.console` (`Print`, `Clear`, `Cursor`, `MoveCursor`, `Columns`, `Rows`),
- `Files`: the build's overlay files, for routines that read a disk,
- `Shared<T>(make)`: one object of a type for the whole run, shared by the routines (a file name that one call sets and the next reads).

A routine that is called often is part of a test's speed, so keep it short. A routine takes no cycles in the run.

### Devices

A device model makes the chips for one run:

```csharp
public interface IDeviceModel
{
    string Name { get; }
    bool BrkRunsIrqHandler { get; }
    IDevices Start(DeviceStart start);
}
```

`DeviceStart` gives the program's `File`, the CPU's 64 KB as `Memory` (a `byte[]`, which the chips own for the run), `Input` (a function from a frame and a port number to the port's state), `Banks` (the board's bank model, or null) and `Characters` (the characters that the program's encoding gives to bytes, for a screen of tile numbers). The chips load the program from the file into memory themselves.

`IDevices` is the CPU's bus:

| Member | What it does |
|---|---|
| `Read(address)`, `Write(address, value)` | Every read and write of the CPU, with its side effects (a read that clears a status flag) |
| `Attach(cpu)` | Gives the CPU once: its `Cycles`, `Nmi()` to raise an NMI, `Stall(n)` to take cycles (a DMA) |
| `AfterStep()` | After each instruction: the chips' time passes to the CPU's cycle count. Returns `true` when they raised an interrupt |
| `SelectedBank` | The bank of code visible now, for the profile's places. 0 without banks |
| `Peek(address)` | A byte as the CPU sees it, without side effects |
| `Screen`, `ScreenText()` | The text screen's address and size, and its lines, for `--screen` |

The program's variables are read from `Memory`, so RAM that the program sees belongs at its own address (a mirror maps to the first copy). `BrkRunsIrqHandler`: `true` on a machine with no ROM to stop a `brk`, so a `brk` runs the program's IRQ handler (the NES). For a program that the model cannot run (a mapper that it does not have), `Start` throws `ProgramNotModelledException(problem, fix)`, and `grousy run` reports it.

### Bank models

A bank model makes a board's bank register for one run:

```csharp
public interface IBankModel
{
    string Name { get; }
    IBankRegister Start(BankStart start);
}
```

`BankStart` gives the number of banks in the file and the board's windows. `IBankRegister`:

| Member | What it does |
|---|---|
| `First`, `Last` | The addresses that the register answers at. The chips pass it the CPU's reads and writes in this range |
| `Read(address, cycle)`, `Write(address, value, cycle)` | An access. Return `true` when the banks or a line changed, so the chips copy memory only then. `cycle` is the CPU's count at the start of the instruction (MMC1 takes only the first of two writes by one instruction) |
| `BankAt(address)` | The bank that the CPU sees at an address in a window. -1 where the register selects none (a fixed bank) |
| `Line(name)` | A signal that the board drives, by a name that the chips' model documents (the NES: `mirroring`, and `ram`, 1 when the board's RAM answers). Null when the board does not drive it |

The bus asks `BankAt` once for each window when the register says that something changed, and copies that window's bank into memory. A board that switches a larger block (MMC1's 32 KB mode) answers for each window in the block.

### The version of the interface

`PluginInterface.Version` is 1. A plug-in gives the version it was built against in `InterfaceVersion`, and the compiler refuses a version that it does not support. The version goes up only when a member is removed or changes its meaning. Members added later have a default, so a version 1 plug-in keeps working.

## 15.12 Versions

A package meets the compiler at these published points. Each has its own version:

| What | Version 1 | Where the version is |
|---|---|---|
| `platform.json`'s format | `platform-1.json` | The end of `$schema` |
| A label format's file | `labels-1.json` | The end of `$schema` |
| A project file (for project packages) | `project-1.json` | The end of `$schema` |
| The plug-in interface | 1 | `IPlugin.InterfaceVersion` |
| The `build` names | `start`, `setup`, `setup_values`, `bank_count`, `move_areas` | With the interface |
| The core routines and writers | [15.9](#159-the-run-section), [15.3](#153-platformjson-the-top-fields) | With the interface |

A format version that the compiler does not know is an error that names both versions. A file without `$schema` is read as the current version.

The package's own `version` is apart from all of these. Change it when you release the package.

## 15.13 What version 1 does not model

These are not in version 1. Each can be added later as a member with a default, so version 1 packages keep working:

- **Banks on a second bus**: the NES's CHR banks (CNROM, MMC3). A program can still use CHR RAM.
- **Interrupts from a board or a device**: `ICpu` has `Nmi()` but no IRQ (MMC3's scanline counter).
- **RAM banks**: the 130XE, the X16, the C128, a RAM expansion that switches banks.
- **Bus conflicts** in the data forms of a bank register (above).
- **Banks outside a cartridge**: the core machine, without `run.devices`, does not use a board's `run`. No C64 or Atari board has banks yet.

## 15.14 A walk through the NES package

The NES uses almost every part of a package, so it shows how they fit. Open `platforms/nes/` next to the compiler as you read.

1. **The top fields.** `cpu` is `ricoh2a03`. There is no `file`: every NES program is a cartridge, so every build names a board, and each board names the `ines` writer. There is no `encoding`: text on the NES is tile numbers, which each game chooses. `labels` is `mesen`.
2. **The map.** All of zero page is free. `ram` gives `$0200-$07FF` for variables, above the stack. `volatile` covers the PPU, APU and controller registers, `$2000-$401F`. There is no `program`: the code goes in the board's `rom`.
3. **Three boards.**
   - `nrom` has two `rom` areas and `joinRom`, so a program of up to 16 KB makes a 16 KB image, and a larger one makes a 32 KB image in which a table can cross `$C000`. It uses the platform's `startup`.
   - `uxrom` has one bank window at `$8000`, a module `uxrom` that selects banks, its own startup (which selects bank 0 first), and the write form of `run`. It forbids `chr`, since it has CHR RAM.
   - `mmc1` adds board RAM, a startup that sets MMC1's registers from the `MIRRORING` parameter, a per-bank file with a reset stub, the model `nes.mmc1` from the plug-in, and `selectOnlyInMain`.
   - All three require a `mirroring` option, which gives the iNES header's `mirroring` setting, and require the `reset` vector.
4. **The startup files** do the machine's steps (interrupts off, the stack, the PPU off, two waits for vblank, RAM cleared) and end with `jmp build.setup_values`, since they cleared RAM. Each sets the reset vector with `data` and has the `ignore` function that the boards' `vectors.default` names.
5. **The library.** `nes.grousy` has the PPU's and APU's registers, the frame loop and the controllers. The package's `bcd.grousy` replaces the portable one, which uses decimal mode.
6. **The run section** has no `start`, `screen` or `routines`: the NES has no ROM, and its screen is in PPU memory. `devices` is `nes.devices`, from the plug-in, which models the PPU's memory, the vblank flag and NMI, the controllers, and the boards' bank registers. `help.screen` and `help.devices` describe them.
7. **The plug-in**, `Grousy.Plugins.Nes.dll`, provides two names: the device model `nes.devices` and the bank model `nes.mmc1`. UxROM needs no C#: its latch is the write form.

## 15.15 Writing a new package

A plan for a new machine, in the order that gives a working build soonest:

1. **Collect the facts.** The CPU, the file format and its load address, free zero page, RAM, I/O areas, ROM areas, the default text encoding, the main emulator and its label format. The machine's memory map and its ROM's documentation give them.
2. **Write `platform.json` with the top fields and `memory`.** Use a built-in writer if one fits. Point `$schema` at `platform-1.json` for the editor's help. Put a comment on every range.
3. **Use it as a project package.** Make a test project with `"platforms": [ "mymachine" ]` and a small program. Build it, and load the image and its labels in the emulator.
4. **Add a startup file** only if the machine needs set-up before `main`. Read the listing to check that `reset` is first and ends with `jmp build.setup`.
5. **Write the library.** Start with the registers and a few `asm fn`s that programs need, each with its `///` comment.
6. **Add the run section** for `grousy run`: `start` and `idle` from what the ROM sets, the `screen`, the `console`, and `routines` for the ROM calls that programs make. Run programs that print and read input, and compare with the emulator.
7. **Add boards and variants** if the machine has cartridges or comes in more than one form.
8. **Add a plug-in** only for what the data cannot describe. Test it with the published compiler.
9. **Install it** with `grousy platform install` into an empty folder that `GROUSY_HOME` names, and check that `grousy platform list` shows it.

**The sample package.** As a check of this chapter, the Grousy project writes a package for the Commodore VIC-20 from this chapter alone. It has the VIC-20's memory expansions and PAL or NTSC as two groups of variants, builds for two variants that differ in their map and in a parameter the program reads, and a plug-in that runs in the published compiler. When it is complete, this section will walk through it.
