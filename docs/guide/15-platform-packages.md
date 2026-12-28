# 15. Platform packages

[Guide index](README.md) · previous: [14. A game for several machines](14-several-machines.md)

A target is a **platform package**: a folder that tells the compiler everything about one machine. The four built-in targets (the C64, the Atari, the Apple II and the NES) are packages too. The compiler loads them in the same way as a package from another developer. It has no list of machines of its own. Thus you can add a 6502 machine to Grousy without a change to the compiler.

This chapter is for the author of a package. It describes every part of a package:

- the description file and the library,
- the startup code, the cartridge boards and the platform variants,
- the model that `grousy run` uses,
- the label files and the C# plug-in.

The chapter ends with a walk through the NES package, the steps to write a new package, and a walk through a sample package for the VIC-20. To only use a package that another developer wrote, read [15.2](#152-installing-and-using-a-package).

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
| Startup files | Grousy or `asm` source that prepares the hardware at start | When the machine needs preparation before `main`: a cartridge, or a file that moves itself |
| Boards | Cartridge boards, as objects in `platform.json` | When programs can be cartridges |
| Variants | Alternative facts in `platform.json` (a memory expansion, PAL or NTSC) | When one machine comes in more than one form |
| Run model | The `run` section of `platform.json` | For `grousy run` |
| Label formats | Small JSON files in `labels/` | When the machine's emulator reads a format that is not built in |
| Plug-in | A .NET DLL | Only for what data cannot describe ([15.11](#1511-plug-ins)) |

**Data first.** The VIC-20 uses a `.prg` file and the KERNAL's routines. Thus a package for it can be JSON and Grousy source only. The built-in writers and the core library of ROM routines already do the rest. A plug-in is the last step, not the first.

## 15.2 Installing and using a package

The compiler finds packages in three places:

| Place | Where | Notes |
|---|---|---|
| Built-in | `platforms/` next to the compiler | Ships with Grousy. You cannot uninstall these packages, and no other package can use their names |
| Installed | `platforms/` in your user data folder | `%LOCALAPPDATA%\Grousy` on Windows, `~/Library/Application Support/Grousy` on macOS, `$XDG_DATA_HOME/grousy` or `~/.local/share/grousy` on Linux. The variable `GROUSY_HOME` names a different folder |
| Project | The folders that a project file's `platforms` lists | Only for that project's builds. A project package replaces an installed package of the same name |

**Install a package** from a folder or a `.zip` file. In a `.zip` file, `platform.json` is at the top or in the one folder that the file holds:

```
grousy platform install vic20/
grousy platform install vic20-1.2.0.zip
grousy platform list
grousy platform verify
grousy platform uninstall vic20
```

`install` checks the package before it copies anything:

- `platform.json` reads with no errors, and its interface version is one that the compiler supports.
- Each library module checks as `import m` in a program for the package. Startup and per-bank files are not checked in this step.
- Each value that a variant or a board option gives to a module parameter fits the parameter's type.
- The platform that the package `extends` is present ([15.3](#153-platformjson-the-top-fields)).
- If the package has a plug-in, the compiler loads it.
- The core plug-in or this plug-in provides each writer, ROM routine, device model and bank model that `platform.json` names, with its settings.
- The DLL uses only the parts of .NET that the release keeps ([15.11](#1511-plug-ins)).

A package with a DLL installs with a notice. The notice says that the DLL runs inside the compiler when you build or run a program. A new package replaces an installed package of the same name, and the command prints both versions. `install` reads only local files. It does not download anything.

`grousy platform list` shows each platform's name, title, version and place (built-in, installed or project). It also shows which packages have a DLL. If the `platform.json` of an installed package has an error, the list shows `installed, broken` and the error. `--json` gives the same data as JSON.

`grousy platform verify` does the checks of `install` again on each installed package. Use it after you install a new version of Grousy. To check one package, give its name: `grousy platform verify vic20`. The command shows `ok` or the first error for each package. If a package fails, the exit code is 1. `--json` gives the same data as JSON.

**To change a built-in platform**, make a package with a different name, for example `c64-improved`. The package can extend `c64` to use its library ([15.3](#153-platformjson-the-top-fields)). `install` refuses a package that has a built-in platform's name.

**Use a package in a project** without installing it:

```json
{
  "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/project-1.json",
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

**Keep the package's folder out of the main file's folder.** In the example, `vic20/` is in `vendor/`, not beside `main.grousy`. A folder `vic20/` beside the main file is also the program's own platform folder for the target `vic20` ([2.11](02-language.md#211-modules)). Then the compiler can take a module from it as a part of the program, not of the package.

**To run one of several builds**, give its name after the project file:

```
grousy run grousy.json expanded
```

Without a name, `grousy run` runs the project's `default` build, or the only build.

**The language server** reads the installed packages when it starts, and again when they change. It checks a `.grousy` file in a folder with a `platform.json` as a module of that package. Thus you get errors and hover while you write a package's library.

**Platform folders in a program** work for every package. In a program for the target `vic20`, `import video` finds `vic20/video.grousy` before `video.grousy` ([2.11](02-language.md#211-modules)).

## 15.3 `platform.json`: the top fields

`platform.json` is JSON with comments (`//` and `/* */`). The JSON schema `schema/platform-1.json` gives every field. Point `$schema` at it to get completion and checks in your editor. The compiler reads only the version number at the end of `$schema`. It never fetches the address.

**Numbers are strings.** Every address, byte and register value is a string that holds one Grousy number literal. The literal is decimal, `$` hex or `0b` binary, with `_` separators (`"$0801"`, `"2049"`, `"0b0000_1000"`). A range is two literals with `..=` between them (`"$0801..=$9FFF"`). The range includes both ends. Counts and true/false values are plain JSON (`"columns": 40`, `"joinRom": true`). The built-in packages use `$` hex.

The C64's top fields:

```json
{
  "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/platform-1.json",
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
| `file` | No | The program file's writer and extension. Without it, every build names a board, and each board names its writer (the NES) |
| `plain` | No | The writer and extension of overlays and binaries without `main`, when they are not `file`'s. The Apple II writes programs as `prodos` system files and overlays as `raw` `.bin` files |
| `labels` | Yes | The default label format: the one that the machine's main emulator loads ([15.10](#1510-label-formats)) |
| `startup` | No | The platform's startup file, in the package's folder ([15.6](#156-startup-files)) |
| `boards` | No | The cartridge boards ([15.7](#157-boards)) |
| `variants` | No | The platform variants ([15.8](#158-platform-variants)) |
| `extends` | No | A platform whose library this package extends (below) |
| `plugin` | No | The package's plug-in: the file name of a DLL in the package's folder ([15.11](#1511-plug-ins)) |
| `run` | No | The model that `grousy run` uses ([15.9](#159-the-run-section)) |

The built-in writers are:

- `prg`: a 2-byte load address, then every byte from the lowest address to the highest,
- `crt`: a C64 cartridge image,
- `xex`: Atari load segments and a run address,
- `car`: an Atari cartridge image,
- `prodos`: a ProDOS 8 system file,
- `ines`: a NES cartridge image,
- `raw`: the bytes alone.

**`extends`** shares a library, not a description. A package that extends `c64` finds its modules in its own folder first, then in the C64 package's folder. Its `platform.json` is complete in itself: no field comes from the parent. Use it for a machine that runs another machine's code, with a different map or file. A package can extend a package that extends a third package. `install` needs the parent installed. `uninstall` does not remove a package that an installed package extends.

**The code starts directly after the header**, at `load` plus the number of bytes in `header`. The compiler does not read or change the header's bytes. The C64's BASIC line has 12 bytes, so the code starts at `$080D`, and the line must hold that address (`SYS 2061`). If you change `load`, change the header too. A variant that moves `load` gives its own `header` ([15.8](#158-platform-variants)).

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
| `rom` | ROM when the machine starts. `grousy run` finds no program code here. A `jsr` into it must reach a ROM routine ([15.9](#159-the-run-section)), or the run stops |
| `ram` | RAM for variables when the code is in ROM, in place of `program` (the NES: `"$0200..=$07FF"`) |

A build's map ([3.2](03-memory.md#32-a-builds-memory-map)) replaces the platform's kinds that it gives. A build cannot give `rom` or `ram`: they are the platform's.

**Give only memory that is really free.** The OS and the ROM routines that programs call use some bytes. Do not put these bytes in `zeropage` or `program`. If the program reads such a byte, put it in `volatile`. The comments in the built-in packages say why each range is there. Do the same in your package.

## 15.5 The library

Each `.grousy` file in the package's folder is a module that a program for the platform can import. The rules are those of any module ([2.11](02-language.md#211-modules)):

- **A module of the package replaces a portable module** of the same name in `lib/`. The NES package has its own `bcd`, since the NES's CPU has no decimal mode.
- **Every public name has a `///` comment.** The compiler's tests check this rule for the built-in packages. The language server shows the comment in hover. Say what a value means, with its units or range. For an `asm fn`, also say what it changes that its signature does not show: memory, the decimal flag, interrupts, zero page.
- **A board's module** (`"module": "uxrom"`): only a program whose build names that board can import it.
- **Module parameters** are how a build's choices reach the library. A module declares them in its header, with defaults:

  ```
  module vic20(LINE_CYCLES: u8 = 71, NTSC: bool = false)
  ```

  A platform variant ([15.8](#158-platform-variants)) or a board option ([15.7](#157-boards)) can set them. A program reads them as constants (`vic20.LINE_CYCLES`). The compiler compiles only one branch of an `if` on a parameter.

## 15.6 Startup files

A program starts in two parts:

1. **The machine's part** is the startup file: the steps that put the hardware in a known state. It is Grousy or `asm` source in the package, and the listing shows it with its source lines.
2. **The program's part** is the compiler's: it zeroes the globals, copies initial values, calls `main`, and loops forever when `main` returns. This part depends on the program's variables, so no file in a package can hold it.

A platform's `header` (the C64's BASIC line) is part of the file format, not of the start.

**The file that a build uses** is the first that exists of:

1. the build's own `startup` in `grousy.json` (below),
2. the board's `startup` ([15.7](#157-boards)),
3. the platform's `startup`.

With none, the program starts in the compiler's part. The C64 and the Atari have no startup file. The system loads the program and jumps to it, and nothing else is necessary. A binary without `main` gets no startup file.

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
| `build.move_areas` | The compiler's routine that moves the program's areas to their places. The Apple II's startup calls it first, with `jsr` |
| `build.moves` | The address of a list: what the startup file copies to RAM. Only on a board with `program` ([15.7](#157-boards)) |

An unknown `build` name is an error that lists the valid names. The list is part of the published interface ([15.12](#1512-versions)). A program cannot use these names.

**Vectors and headers in ROM are `data`.** On a cartridge, the CPU's vectors at `$FFFA` to `$FFFF` are in the image. Thus the compiler places them at compile time. Each side writes the vectors it owns:

- The startup file sets reset: `data reset_vector: u16 @ $FFFC = addr(reset)`.
- The program sets NMI and IRQ, with `data` at `$FFFA` and `$FFFE` ([9.3](09-nes.md#93-interrupt-vectors)).
- The compiler fills only a vector that no `data` sets, with the function of the startup file that the board names (`"vectors": { "default": "ignore" }`).
- A vector that the board lists in `required` is never filled. If no `data` sets it, the build fails with a message that names the board, the vector and its address. The NES's boards require `reset`.
- `data` from the startup file and from the program on the same vector is the usual overlap error. No rule says which one wins.

A cartridge header (the C64's `CBM80`, the Atari's at `$BFFA`) is also `data` in the startup file, with `addr()` of the file's functions. The compiler does not check for it: without the header, the image builds, and the machine does not start it.

A program file on the C64, the Atari and the Apple II is loaded from a disk or a tape, and has no vectors of its own. The ROM of these machines jumps through vectors in RAM. A program sets these vectors in code at run time. This is also true for the `standard` cartridges of the C64 and the Atari, because the machine's own ROM stays in place.

**A build's own startup.** A build in `grousy.json` can name its own startup file, relative to the project file's folder:

```json
"builds": {
  "nes": { "target": "nes", "cartridge": { "board": "nrom", "options": [ "vertical" ] }, "startup": "src/nes-startup.grousy" }
}
```

It replaces the board's or the platform's file and follows the same rules. The compiler checks only these rules: a `reset`, valid `build` names, and the vectors. It does not check that the file sets the hardware up correctly. That is the file's responsibility. Start from the package's file and change it. If your copy has a `module` header, put the new file's name in it. There are no partial overrides, such as "replace only step 3". If several startup files share steps, put the steps in library `asm fn`s and call them from each file.

**A per-bank file** is for a board with an unknown state at power-on. On such a board, any bank can be visible when the CPU reads the reset vector. MMC1 is one: every bank must end with the same reset stub and vectors. The board's `eachBank` names the file and the bytes at the end of each bank ([15.7](#157-boards)).

The compiler assembles the file once, for its place at the end of the fixed bank (bank 0 on a board with `program`). Then it copies the bytes to the same place in every other bank. The file can name only its own labels and `build.start`. Any other name is an error, because its value can be different in another bank. MMC1's per-bank file:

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
| `rom` | Yes, or `program` | The ROM that the resident program fills, in the order the compiler fills it. On a board with banks, this is the fixed area |
| `program` | In place of `rom` | For a board with no fixed bank: the RAM that the resident program runs in, with its variables. It needs one bank window and a `startup` (below) |
| `joinRom` | No | `true`: if a program does not fit the `rom` areas in order, the compiler joins adjacent areas and lays it out again. Then a function or a table can cross from one area into the next (below) |
| `banks` | No | The bank windows, the most banks an image can have, the fixed one included, and the fewest (below) |
| `ram` | No | A second range of RAM, for the variables that do not fit in the first. It is RAM on the board (the NES), or more of the machine's RAM (`ultimax`). The startup code clears the variables in it |
| `variables` | On a platform with a `program` area | The machine's RAM that is free for variables with the cartridge in (below) |
| `zeropage` | No | The zero page that programs can use with the cartridge in. It replaces the platform's (below) |
| `module` | No | The package's library module that selects banks. Only a program for this board can import it |
| `options` | No | The choices a build makes for this board, in groups (below) |
| `required` | No | The option groups that a build must choose from: they have no default |
| `startup` | No | The board's startup file. It replaces the platform's |
| `eachBank` | No | Only for a board with one bank window. `last`: the bytes at the end of every bank for the per-bank file and the vectors. `first`: on a board with `program`, the bytes at the start of every bank, in place of `last`. `file`: the per-bank file ([15.6](#156-startup-files)) |
| `vectors` | No | `default` (always given): a function of the startup or per-bank file. A vector that no `data` sets points to it. `required`: the vectors that `data` must set (`reset`, `nmi`, `irq`) |
| `file` | No | The board's program file: `writer` and `extension` when they are not the platform's, and `settings` for the writer (the iNES mapper number) |
| `run` | No | The bank register that `grousy run` models, and `start`, memory at the start (below) |
| `rules` | No | What a program for this board cannot do (below) |

**`joinRom`** is for NROM. It gives `"$C000..=$FFFF", "$8000..=$BFFF"` with `joinRom`. A program of up to 16 KB fills `$C000` and up, and makes a 16 KB image. A larger program makes a 32 KB image.

**`variables`** is for a machine that also runs program files, such as the C64 and the Atari. Its `program` area is not correct for a cartridge, because the ROM covers a part of it. `variables` is one range, or a list with one range for each size of the image. The Atari's OS moves its screen below the cartridge, so the Atari's board gives two:

```json
"rom": [ "$A000..=$BFFF", "$8000..=$9FFF" ],
"variables": [ "$0700..=$9C1F", "$0700..=$7C1F" ]
```

**`zeropage`** is for a board that changes how much zero page is free. The C64's `ultimax` board has no KERNAL, so a program can use all of zero page after the CPU port. Its RAM is in two pieces around the screen, so it gives both `variables` and `ram`:

```json
"zeropage": [ "$02..=$FF" ],
"variables": "$0800..=$0FFF",
"ram": "$0200..=$03FF"
```

On a board with `variables`, the startup code copies `data` with an address in RAM to that address. A cartridge does not contain the platform's `header`.

**A program that is too large** gets an error that says what the board holds. The compiler gets the size from `rom`, and it names the package's boards that have banks.

**Banks.** `banks` is one window or a list of windows. A window is a range of addresses where one bank at a time is visible. The size of the window is the size of a bank in it. The main file puts a module in a bank with `import m @ area[n]`. This works as for overlays ([3.5](03-memory.md#35-overlays), [9.5](09-nes.md#95-rom-banks)).

`max` is the most banks an image can have. `min` is the fewest, for a cartridge of one size (AtariMax: 128). The compiler lays out the banks that the program uses. Then it asks the file writer how many banks the file holds (iNES: a power of two). Windows can have different sizes, but they cannot overlap:

```json
"banks": [
  { "area": "$8000..=$9FFF", "max": 64 },
  { "area": "$A000..=$BFFF", "max": 64 }
]
```

All windows show the same ROM. Bank n of a window starts at n times the window's size in the ROM. Thus two modules in different windows cannot use banks that share a part of the ROM. The compiler gives an error for this.

**`program`** is for a board with no bank that is always visible. The resident program then cannot run from ROM. The startup file copies it to RAM. The C64's `magicdesk` board:

```json
"magicdesk": {
  "title": "Magic Desk: up to 128 banks of 8 KB, the program in RAM",
  "program": [ "$0801..=$7FFF" ],
  "banks": { "area": "$8000..=$9FFF", "max": 128 },
  "module": "magicdesk",
  "startup": "magicdesk_startup.grousy",
  "eachBank": { "first": 9 },
  "file": { "writer": "crt", "extension": ".crt", "settings": { "type": 19, "exrom": 0, "game": 1 } },
  "run": { "write": "$DE00..=$DE00", "mask": "$7F" },
  "rules": { "needsMain": true }
}
```

(The package's file also has `forbid` rules.)

- Bank 0 holds the startup file, then the first part of the resident program. The rest is in the banks after the highest bank that a module uses. Modules go in banks 1 and up.
- The startup file copies the program by the list at `build.moves`, then ends with `jmp build.setup`. The compiler gives only the list, because only the package knows how its board selects a bank.
- Each entry of the list is 7 bytes: the bank, the address in the bank, the address in RAM, and the number of bytes. The last three are words, low byte first. A `$FF` in place of a bank ends the list.
- The code that copies must run from RAM, because its own bank goes away. The two built-in boards put it at `$0100`. Start from `platforms/c64/magicdesk_startup.grousy`.
- `build.moves` is a list. `build.move_areas` is a routine, and it is for the Apple II.
- The bytes of `eachBank` come from bank 0, and the compiler copies them to every other bank. `magicdesk` has no per-bank file: its startup file has the header as `data`, in the first 9 bytes. `atarimax` has `"last": 16` and a per-bank file.

The unit that a file format counts in (iNES: PRG ROM in 16 KB, CHR ROM in 8 KB) is the writer's rule, not a bank size.

**Options** work like platform variants ([15.8](#158-platform-variants)). Each group is an object from an option's name to the option. A build names at most one option of each group. Option names are unique in a board. An option can give:

- `settings`: numbers for the file writer, which it gets in `FileImage.Settings` ([15.11](#1511-plug-ins)). The `ines` writer reads `mapper` and `mirroring`.
- `parameters`: module parameters of the package's modules and startup files. MMC1's startup reads `MIRRORING`.

A group that `required` lists has no default. If a build names no option of the group, the build fails, and the message lists the choices. A build can leave out a group that `required` does not list: then none of its options applies.

**The bank register in `grousy run`.** A board's `run` is one of three forms:

| Form | Example | What it models |
|---|---|---|
| Write | `{ "write": "$8000..=$FFFF", "mask": "$0F" }` | A write to the range selects the bank written, ANDed with the mask (UxROM's latch) |
| Access | `{ "access": "$D500..=$D57F" }` | A read or write at the range's first address plus n selects bank n |
| A model | `"nes.mmc1"` | A model from a plug-in: the plug-in's name, a dot, the model's name ([15.11](#1511-plug-ins)) |

Both data forms start with bank 0. A bank number past the image's last bank wraps to the start. The data forms do not model bus conflicts: UxROM's latch also sees the ROM's byte at the address written. Thus the library's `select` must prevent conflicts itself. `uxrom.select` writes the bank number over a byte in ROM that holds the same number. A board with a bank register in `run` must have `banks`.

**`start` in a board's `run`** gives memory when the machine starts with this board in it. It has the form of the platform's `start` ([15.9](#159-the-run-section)), and the emulator writes it after the platform's. It can be a list, with one object for each size of the image, as `variables`.

**Rules** are data with a reason, and the compiler writes the message from the reason:

- `needsMain`: `true` when a program for the board must have `main`. A cartridge has nothing to load a binary from.
- `selectOnlyInMain`: a reason string. No interrupt handler can reach the board module's `select`. The message is "... , and" followed by the reason.
- `forbid`: map kinds (`"kind": "chr"`) or library modules (`"import": "..."`) that a build for the board cannot use. In the message, `reason` comes after "The board 'name'". `fix` is a sentence that starts with one of these verbs:

  Add, Assign, Call, Change, Check, Choose, Compare, Convert, Create, Declare, Define, Export, Fill, Free, Give, Import, Install, Join, Keep, Leave, Make, Mark, Match, Measure, Move, Name, Pass, Place, Prefer, Put, Read, Remove, Rename, Replace, Report, Return, Select, Separate, Set, Split, Start, Store, Take, Use, Write.

**A platform with no `file`** requires a board for every build, and every board must name its writer. This is how the NES works.

## 15.8 Platform variants

Some machines come in more than one form. Examples are the VIC-20 with or without a memory expansion, and a machine for PAL or NTSC television. A **platform variant** gives the facts that change.

A *CPU variant* (`nmos6502`, `ricoh2a03`) is a different thing. The platform gives it, and no build chooses it.

Variants come in **groups**, one group for each way in which the machine can differ. A build chooses at most one variant of each group. Of the built-in packages, only the Apple II has variants. Its group `reset` sets what the Reset key does, through a parameter of the startup file:

```jsonc
"variants": {
  "reset": {
    "reset_quits": { "title": "Reset closes the files and quits" },
    "reset_restarts": { "title": "Reset starts the machine again", "parameters": { "startup": { "QUITS": false } } }
  }
}
```

The startup file declares the parameter with the default variant's value: `module startup(QUITS: bool = true)`.

As a second example, a C64 package with PAL and NTSC timing could give:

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

- **A group's first variant is the default variant.** It is the description as written, and it gives only a `title`. A build that names no variant of a group gets the default variant.
- **Give each variant a `title`.** The title says what the variant is.
- **A variant replaces fields of the description.** Each field replaces the whole field, but `memory` and `run` change member by member. A variant that gives `"memory": { "program": [ ... ] }` keeps the description's `zeropage`, `volatile` and `rom`. A variant cannot change `$schema`, `name`, `version`, `variants` or `extends`.
- **A variant that moves `load` gives its own `header`.** The bytes of the header hold the start address ([15.3](#153-platformjson-the-top-fields)). The compiler does not find a header with the wrong address: the build succeeds, but the program does not start on the machine.
- **A variant can start from a different variant of its group.** The field `base` names that variant. The new variant gets the changes of its base, and gives only the fields that differ. It does not get the title. A base can have a base. A base in a different group is an error, and so is a cycle.
- **Two variants of different groups cannot change the same field**, member or parameter. The compiler checks every combination when it reads the package, so this is your error to correct, not the user's.
- **A variant can set module parameters** of the package's modules and startup files. If the package extends a platform, a variant can also set the parameters of that platform's modules. Each value is a whole number, `true` or `false`. A program reads the parameters as constants. A program's own import cannot set a parameter that the build's variant sets. The message names the variant.
- **A build with its own `startup`** ([15.6](#156-startup-files)) gets the value too, if its file declares the parameter. If the file does not declare it, the variant changes nothing there.
- **Variant names are unique in the package**, so a build lists only names: `"variants": [ "8k", "ntsc" ]`.

For example, the VIC-20's 16 KB expansion differs from the 8 KB expansion only in its program memory:

```json
"16k": {
  "title": "16 KB expansion at $2000",
  "base": "8k",
  "memory": { "program": [ "$1201..=$5FFF" ] }
}
```

A build names its variants in `grousy.json` ([1.2](01-getting-started.md#12-targets-and-project-files)). A list at the top is the default for every build. There is no command-line option for variants: use a project file.

**A variant is for facts that do not change after the build.** A program can find some facts at run time, such as an Atari's video standard. For these facts, a run-time check in the library is usually better. Then one image runs on every machine.

## 15.9 The run section

`run` tells `grousy run` ([12](12-run-and-bench.md)) how to model the machine. The built-in emulator runs the CPU exactly. The run section gives everything else: memory at start, the text screen, the ROM's printing, and ROM routines. A package without `run` builds programs, but `grousy run` cannot run them.

| Field | What it gives |
|---|---|
| `start` | Memory when the machine starts, before the program loads |
| `idle` | The input registers and OS variables with nothing pressed. Written after `start`. `--set` changes them ([12.3](12-run-and-bench.md#123-input-and-frames)) |
| `load` | `"image"` (the default): each area of the program at its own address. `"file"`: the whole file at the platform's load address. Use `"file"` for a file that moves its own areas (the Apple II's system file) |
| `screen` | The text screen that `--screen` reads |
| `console` | The text console that the ROM's printing writes to. It needs `screen` |
| `routines` | ROM routines that run in place of the ROM's code |
| `devices` | Chips from a plug-in that act between instructions (the NES's PPU) |
| `help` | Texts for `grousy --help` |

**`start` and `idle`** are objects. Each member goes from an address or a range to a byte, or from an address to a list of bytes:

```json
"start": {
  "$0400..=$07E7": "$20",          // the screen, cleared
  "$0286": "$0E",                  // COLOR: light blue
  "$20": [ "$00", "$28", "$00", "$18" ]   // four bytes from $20
}
```

Set the bytes that the ROM sets before the program runs, if the program can read them. Examples are the screen's contents, the cursor and OS pointers. The run fills all other memory with bytes from a fixed seed ([12.1](12-run-and-bench.md#121-what-the-emulator-is)). This is like a machine after its ROM ran.

**`screen`** gives `columns`, `rows`, and one of:

- `address`: the screen's address (the C64: `"$0400"`),
- `pointer`: the address of two bytes that hold the screen's address when the run ends (the Atari: `"$58"`, SAVMSC).

`rowAddresses` lists each row's address when the rows are not in order in memory (the Apple II). `chars` maps a screen code to the characters of that code and the codes after it. Other codes show as `#`:

```json
"chars": {
  "$00": "@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^< !\"#$%&'()*+,-./0123456789:;<=>?",
  "$80": "@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^< !\"#$%&'()*+,-./0123456789:;<=>?"
}
```

**`console`** describes how the ROM's printing routine writes to the screen. The `print` routine (below) does the same. It masks a code. Then it does a control, or it stores a screen code at the cursor and moves the cursor:

| Field | What it gives |
|---|---|
| `cursor` | The bytes that hold the cursor: `row` and `column`. `columnHigh`: a byte that becomes 0 with the column (the Atari's COLCRS has two bytes). `line`: two bytes that point to the cursor's row (the Apple II's BASL). `row` and `column` are required |
| `window` | The bytes that hold the window that lines wrap and scroll in: `left`, `right` (inclusive) or `width`, `top`, `bottom` (the row below the window). An edge without a byte is the screen's edge |
| `rowsWrap` | `true`: the cursor goes from the top row up to the bottom row, and from the bottom row down to the top (the Atari) |
| `blank` | The screen code that clearing and scrolling write. Required |
| `mask` | The routine ANDs codes from `from` up with the byte at `address` (the Apple II's INVFLG) |
| `color` | Each character also writes the byte at `from` to color memory at `to`, one byte per cell (the C64) |
| `controls` | From a code to what it does: `newLine`, `lineFeed`, `clear`, `home`, `up`, `down`, `left`, `right`, `erase`, `back` |
| `codes` | From a code, or a range of codes, to the screen code that it stores. For a range, this is the first code's screen code. Other codes do nothing |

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

**`devices`** names a device model from the package's plug-in (`"nes.devices"`). Every read and write of the program then goes through the chips. The chips' time passes after each instruction. Use `devices` when a program waits for a chip or a chip interrupts the program. Examples are a video chip's frame flag and a timer. `run.help.devices` gives one sentence on what the devices model. Thus `grousy --help` does not load the plug-in.

**`help`** gives the help's texts: `screen` (where `--screen` reads: `"$0400 on the C64"`), `idle` (what idle input reads), `unmodelled` (the chips that the run does not model: `"VIC-II, SID or CIA"`), `devices`.

## 15.10 Label formats

The compiler writes a label file with every build ([1.3](01-getting-started.md#13-what-the-compiler-writes)). The emulator's debugger then shows the program's names. A label format is a small JSON file. The built-in formats are in `labels/` next to the compiler: `vice`, `mads` (for Altirra), `applewin`, `mesen` and `fceux`. A package can add its own in its own `labels/` folder. The format's name is its file's name without `.json`. `platform.json`'s `labels` names the default format, and `--labels <name>` writes a different one.

VICE's format:

```json
{
  "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/labels-1.json",
  "extension": ".vs",
  "line": "al C:{addr:x4} .{name}"
}
```

| Field | What it gives |
|---|---|
| `extension` | The label file's extension. Required, unless the format gives `files`. The file has the program file's name with this extension |
| `header` | Lines before the labels |
| `line` | One label's line. Required. `{name}` is the label, `{addr}` its address, and `{bank}` its bank. A number is decimal, or hex with a given number of digits: `{addr:X4}` (upper case) or `{addr:x4}` (lower case). `{bank:X}` is hex with as many digits as it needs |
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

The kinds of memory and the banks come from the build's layout. `ram` is the machine's RAM, `work` is a board's RAM, and `prg` and `chr` are the image's ROM. On a machine without cartridges, use `line` with `{addr}`.

Grousy writes label files. It does not start emulators. To start one with the program and its labels, see the `grousy-emulators` skill ([`.claude/skills/grousy-emulators/`](../../.claude/skills/grousy-emulators/SKILL.md)).

## 15.11 Plug-ins

A plug-in is a .NET DLL in the package's folder that `platform.json`'s `plugin` names (`"plugin": "vic20.dll"`). It holds what data cannot describe:

- **file writers**: a file format that is not built in (a tape image, a disk image, a cartridge format),
- **ROM routines**: a routine that keeps state between calls, such as a file protocol,
- **device models**: chips that act between instructions,
- **bank models**: a bank register that is not one of the two data forms.

The compiler loads a plug-in only in a build's output step, in `grousy run` and in the test harness. Checks (`--check`) and the language server never load it. Thus you see an error in a plug-in's name only when you build, run or install.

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

**What .NET a plug-in can use.** The release of the compiler is one trimmed file. It keeps only the parts of .NET that the compiler uses. `install` reads the plug-in's references, but does not run the plug-in. It refuses a DLL that uses other parts. A plug-in can use:

- the assemblies `Grousy.Plugins`, `System.Collections` and `System.Linq`, all of them,
- from `System.Runtime`, the namespaces `System`, `System.Collections`, `System.Collections.Generic`, `System.Text` and `System.Runtime.CompilerServices`,
- the attributes that the C# compiler writes, from `System.Reflection`, `System.Diagnostics`, `System.Diagnostics.CodeAnalysis` and `System.Runtime.Versioning`.

Thus a plug-in has no files, no network and no threads. It gets everything through the interface. The release does not keep `System.Memory`, so use `Array.Copy`, not spans. `install` checks the plug-in's own DLL references in the same way.

The check reads namespaces, not members. The trimmed release keeps only the members of the `System` types that the compiler uses. Thus a plug-in can pass the check, but still need a member that the release does not have. **Test your plug-in with the published compiler**, not only with a build from source.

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
- `HoldsGaps`: `true` when the file holds every byte from the lowest address to the highest, with the gaps (a `.prg`). `false` when it holds only the runs of bytes (a `.xex`). The build's report lists one range or each run.
- `BankCount`: for a cartridge, how many banks the file holds when the program needs `needed`, by the format's rule. The iNES writer gives a power of two. The compiler lays out that many banks, the fixed bank last, and fills the per-bank bytes in every bank. The count is in banks of the board's size. The writer packs them into the format's units.

`FileImage` gives:

| Member | What it is |
|---|---|
| `First` | The image's first address: the lowest address used, or the platform's load address. For a cartridge with banks, the first address of the fixed ROM |
| `Image` | The bytes from `First` on, gaps as zeros. For a cartridge, its ROM with unused bytes as `$FF`: the banks by number, then the fixed ROM. Without banks, the board's ROM areas by address |
| `Segments` | The runs of bytes, each with its address. Empty for a cartridge |
| `Run` | Where the program starts, for a file that names it (a `.xex`). Null for an overlay, a binary, or a file that the system starts at its load address |
| `Settings` | The board's and the build's options' `settings` ([15.7](#157-boards)), by name: the NES's `mapper` and `mirroring` |
| `Parts` | Other areas of the file, by name: the NES's `chr` |

The writer has the size rules of its format. Examples are an iNES image's sizes, or a cartridge that must be 8 KB.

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

- `Registers`: `A`, `X`, `Y` and `SP`, each a `byte`, and the flags `N`, `V`, `D`, `I`, `Z` and `C`, each a `bool`. The routine can read and set them,
- `Memory`: the CPU's 64 KB. `Memory[address]` is a `byte`, and the address is an `int`. An address above `$FFFF` wraps to the start,
- `Console`: the text console of `run.console` (`Print`, `Clear`, `Cursor`, `MoveCursor`, `Columns`, `Rows`),
- `Files`: the build's overlay files, for routines that read a disk,
- `Shared<T>(make)`: one object of a type for the whole run. All routines share it. An example is a file name that one call sets and the next call reads.

C# calculates with `int`, so a result needs a cast: `run.Registers.A = (byte)(run.Memory[0xA2] + 1)`.

A routine takes no cycles in the run, but it takes time on the host. Keep a routine short if programs call it often.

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

`DeviceStart` gives:

- `File`: the program's file,
- `Memory`: the CPU's 64 KB as a `byte[]`, which the chips own for the run,
- `Input`: a function from a frame and a port number (from 1) to the port's state, or null when nothing is pressed,
- `Banks`: the board's bank model, or null,
- `BankWindows`: the board's bank windows, in the order that `banks` gives them. Empty without banks. The chips give them to the bank model in `BankStart`,
- `Characters`: the characters that the program's encoding gives to bytes, for a screen of tile numbers.

The chips load the program from the file into memory themselves.

`IDevices` is the CPU's bus:

| Member | What it does |
|---|---|
| `Read(address)`, `Write(address, value)` | Every read and write of the CPU, with its side effects (a read that clears a status flag) |
| `Attach(cpu)` | Gives the CPU once: its `Cycles`, `Nmi()` to raise an NMI, `Stall(n)` to take cycles (a DMA) |
| `AfterStep()` | After each instruction: the chips' time passes to the CPU's cycle count. Returns `true` when they raised an interrupt |
| `SelectedBank` | The bank of code visible now, for the profile's places. 0 without banks |
| `BankAt(address)` | The bank visible now at an address in a window. The default gives `SelectedBank`, which is correct for a board with one window |
| `Peek(address)` | A byte as the CPU sees it, without side effects |
| `Screen`, `ScreenText()` | The text screen's address and size, and its lines, for `--screen` |

`grousy run` reads the program's variables from `Memory`. Thus keep RAM at its own address, and map a mirror to the first copy. `BrkRunsIrqHandler` is `true` on a machine with no ROM to stop a `brk` (the NES). There, a `brk` runs the program's IRQ handler. If the model cannot run a program, `Start` throws `ProgramNotModelledException(problem, fix)`. `grousy run` reports it. An example is a mapper that the model does not have.

### Bank models

A bank model makes a board's bank register for one run:

```csharp
public interface IBankModel
{
    string Name { get; }
    IBankRegister Start(BankStart start);
}
```

`BankStart` gives:

- `Banks`: the number of banks in the file, the fixed bank included, in banks of the first window's size,
- `Windows`: the board's windows. Each `BankWindow` has `First`, `Last`, `Size` and `Contains(address)`,
- `BanksOf(window)`: the number of banks in the file, in banks of that window's size.

`IBankRegister`:

| Member | What it does |
|---|---|
| `First`, `Last` | The addresses that the register answers at. The chips pass it the CPU's reads and writes in this range |
| `Read(address, cycle)`, `Write(address, value, cycle)` | An access. Return `true` when the banks or a line changed. The chips copy memory only then. `cycle` is the CPU's count at the start of the instruction. MMC1 uses it: of two writes by one instruction, it takes only the first |
| `BankAt(address)` | The bank that the CPU sees at an address in a window. -1 where the register selects none (a fixed bank) |
| `Line(name)` | A signal that the board drives, by a name that the chips' model documents. The NES has `mirroring`, and `ram` (1 when the board's RAM answers). Null when the board does not drive the signal |

When the register reports a change, the chips ask the register's `BankAt` once for each window. Then they copy that window's bank into memory. The NES's chips also ask once for each part of the ROM outside the windows, because MMC1 can switch its fixed bank too. A board that switches a larger block (MMC1's 32 KB mode) answers for each part of the block.

### The version of the interface

`PluginInterface.Version` is 1. A plug-in gives its interface version in `InterfaceVersion`. The compiler refuses a version that it does not support. The version goes up only when a member goes away or changes its meaning. New members have a default, so a version 1 plug-in continues to work.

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

A format version that the compiler does not know is an error that names both versions. The compiler reads a file without `$schema` as the current version.

The package's own `version` is apart from all of these. Change it when you release the package.

## 15.13 What version 1 does not model

Version 1 does not model these items. A later version can add each one as a member with a default, so version 1 packages continue to work:

- **Banks on a second bus**: the NES's CHR banks (CNROM, MMC3). A program can still use CHR RAM.
- **Interrupts from a board or a device**: `ICpu` has `Nmi()` but no IRQ (MMC3's scanline counter).
- **RAM banks**: the 130XE, the X16, the C128, a RAM expansion that switches banks.
- **Bus conflicts** in the data forms of a bank register (above).

## 15.14 A walk through the NES package

The NES uses almost every part of a package, so it shows how they fit. Open `platforms/nes/` next to the compiler as you read.

1. **The top fields.** `cpu` is `ricoh2a03`. There is no `file`. Every NES program is a cartridge, so every build names a board. Each board names the `ines` writer. There is no `encoding`: text on the NES is tile numbers, which each game chooses. `labels` is `mesen`.
2. **The map.** All of zero page is free. `ram` gives `$0200-$07FF` for variables, above the stack. `volatile` holds the PPU, APU and controller registers (`$2000-$401F`). There is no `program`: the code goes in the board's `rom`.
3. **Three boards.**
   - `nrom` has two `rom` areas and `joinRom`. A program of up to 16 KB makes a 16 KB image. A larger program makes a 32 KB image, and a table can cross `$C000`. `nrom` uses the platform's `startup`.
   - `uxrom` has one bank window at `$8000` and a module `uxrom` that selects banks. Its own startup selects bank 0 first. Its `run` is the write form. It forbids `chr`, because it has CHR RAM.
   - `mmc1` adds board RAM and a per-bank file with a reset stub. Its startup sets MMC1's registers from the `MIRRORING` parameter. Its `run` is the model `nes.mmc1` from the plug-in. It has the rule `selectOnlyInMain`.
   - All three require a `mirroring` option, which gives the iNES header's `mirroring` setting, and require the `reset` vector.
4. **The startup files** do the machine's steps: interrupts off, the stack, the PPU off, two waits for vblank, and RAM cleared. They end with `jmp build.setup_values`, because they cleared RAM. Each file sets the reset vector with `data`. Each has the `ignore` function that the boards' `vectors.default` names.
5. **The library.** `nes.grousy` has the PPU's and APU's registers, the frame loop and the controllers. The package's `bcd.grousy` replaces the portable one, which uses decimal mode.
6. **The run section** has no `start`, `screen` or `routines`. The NES has no ROM, and its screen is in PPU memory. `devices` is `nes.devices`, from the plug-in. It models the PPU's memory, the vblank flag and NMI, the controllers, and the boards' bank registers. `help.screen` and `help.devices` describe them.
7. **The plug-in**, `Grousy.Plugins.Nes.dll`, provides two names: the device model `nes.devices` and the bank model `nes.mmc1`. UxROM needs no C#: its latch is the write form.

## 15.15 Writing a new package

A plan for a new machine, in the order that gives a working build soonest:

1. **Collect the facts.** You need the CPU, the file format, the load address, free zero page, RAM, I/O and ROM. You also need the default text encoding, the main emulator and its label format. The machine's memory map and ROM documentation give these facts.
2. **Write `platform.json` with the top fields and `memory`.** Use a built-in writer if one fits. Point `$schema` at `platform-1.json` for the editor's help. Put a comment on every range.
3. **Use it as a project package.** Make a test project with `"platforms": [ "packages/mymachine" ]` and a small program. Do not put the package's folder beside the main file ([15.2](#152-installing-and-using-a-package)). Build it, and load the image and its labels in the emulator.
4. **Add a startup file** only if the machine needs set-up before `main`. Read the listing to check that `reset` is first and ends with `jmp build.setup`.
5. **Write the library.** Start with the registers and a few `asm fn`s that programs need, each with its `///` comment.
6. **Add the run section** for `grousy run`. Give `start` and `idle` from what the ROM sets. Give the `screen` and the `console`. Give `routines` for the ROM calls that programs make. Then run programs that print and read input, and compare the results with the emulator.
7. **Add boards and variants** if the machine has cartridges or comes in more than one form.
8. **Add a plug-in** only for what the data cannot describe. Test it with the published compiler.
9. **Install it** with `grousy platform install` into an empty folder that `GROUSY_HOME` names, and check that `grousy platform list` shows it.

## 15.16 A sample package: the VIC-20

The Grousy repository has a complete package for the Commodore VIC-20 in [`examples/packages/`](../../examples/packages/). Its author used only this chapter. The package has no startup file and no boards, because the VIC-20 loads a `.prg` file and its ROM starts the program. Thus it shows the parts that the NES package does not use.

```
packages/
  vic20/
    platform.json       the description, with two groups of variants
    vic20.grousy        the library
  plugin/
    Vic20Plugin.cs      the plug-in: two ROM routines
    vic20.csproj        builds vic20.dll and puts the package together
  hello/
    grousy.json         a project with two builds
    hello.grousy        the program
```

**Build and run it.** These commands start in `examples/packages/`:

```
dotnet build plugin
grousy hello/grousy.json
grousy run --screen hello/grousy.json expanded
```

The first command builds the DLL. It also copies the DLL and the files of `vic20/` to `build/vic20/`. That folder is the complete package: the project's `platforms` names it, and `grousy platform install build/vic20` installs it. The last command prints:

```
Printed:
  HELLO, VIC-20
  NTSC
```

Below this, it shows the screen: 22 columns and 23 rows, from `$1000`.

1. **The top fields** describe the machine with no expansion, for PAL. The file is a `.prg` that loads at `$1001`. The header is the BASIC line `10 SYS 4109`. It has 12 bytes, so the code starts at `$100D`, which is 4109. The writer, the encoding and the label format are the C64's.
2. **The map.** The program has `$1001-$1DFF`, and the screen follows it. The program uses BASIC's zero page, so it does not return to BASIC. `volatile` holds the bytes that the KERNAL's interrupt changes, and the I/O area.
3. **The `memory` variants** are the expansions: `unexpanded`, `3k`, `8k`, `16k` and `24k`.
   - `3k` and `8k` move `load`, so each gives its own `header` with its own `SYS` address.
   - With 8 KB or more, the VIC-20 moves its screen and its color RAM. Thus `8k` also sets the parameters `SCREEN` and `COLOR`, and replaces the `start`, `screen`, `console` and `help` of `run`.
   - `16k` and `24k` have the `base` `8k`, and give only a title and a longer `program`.
4. **The `video` variants** are `pal` and `ntsc`. `ntsc` sets the parameters `NTSC`, `LINE_CYCLES` and `LINES`. The two groups change different parameters, so a build can use one variant of each: `"variants": [ "8k", "ntsc" ]`.
5. **The library** declares the parameters in its header, with the values of the default variants. `vic20.FRAME_CYCLES` is a constant that it calculates from two of them. The program puts an array on the last row of the screen with `@ vic20.SCREEN + LAST_ROW`. The address is a constant in each build.
6. **The run section** uses the core library for the KERNAL's printing, cursor and file routines. The KERNAL's clock routines, RDTIM and SETTIM, are not in the core library. They come from the plug-in, as `vic20.rdtim` and `vic20.settim`.
7. **The plug-in** has only these two routines. In a run, no interrupt counts the clock. Thus each call of `vic20.rdtim` adds one tick, and a program that waits for the clock continues.

`grousy run` uses what `platform.json` says. It cannot find a wrong fact in it. Thus the package was also checked in VICE, with one build for each video standard. The screenshots are in `hello/expected/`. Do the same for your package.
