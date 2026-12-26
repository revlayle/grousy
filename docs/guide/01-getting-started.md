# 1. Getting started

[Guide index](README.md)

## 1.1 Installing and compiling

**From a release.** Download the zip for your machine from the repository's [Releases](https://github.com/revlayle/grousy/releases) page. Unzip it in any folder. Run `grousy` from that folder, or add the folder to your `PATH`. The download needs no .NET. It is one self-contained file with four folders beside it: `lib/` (the standard library), `platforms/` (the machines), `labels/` (the label formats) and `plugins/`. Keep these folders next to `grousy`.

| Machine | Download |
|---|---|
| Windows (x64) | `grousy-<version>-win-x64.zip` |
| Linux (x64) | `grousy-<version>-linux-x64.zip` |
| macOS (Apple silicon) | `grousy-<version>-osx-arm64.zip` |
| macOS (Intel) | `grousy-<version>-osx-x64.zip` |

On macOS the files are not signed, so macOS stops the first run. To let it run, clear the quarantine flag in the unzipped folder with `xattr -d com.apple.quarantine grousy`. You can also run it once and allow it in System Settings, Privacy & Security. `grousy --version` prints the version.

```
grousy --target c64 hello.grousy
grousy --target c64 game.grousy -o out/game.prg
```

**From source.** You need the .NET 10 SDK and a clone of the repository. Build once, then compile a program:

```
dotnet build
dotnet run --project src/Grousy.Cli -- --target c64 examples/c64/hello.grousy
dotnet run --project src/Grousy.Cli -- --target c64 game.grousy -o out/game.prg
```

In this guide, `grousy` is the downloaded compiler. In the repository, it is short for `dotnet run --project src/Grousy.Cli --`.

To make a download of your own, publish the compiler for a machine as one trimmed, self-contained file. The release workflow does the same:

```
dotnet publish src/Grousy.Cli -c Release -r win-x64 -p:DebugType=none -o dist/win-x64
dotnet publish src/Grousy.Cli -c Release -r linux-x64 -p:DebugType=none -o dist/linux-x64
dotnet publish src/Grousy.Cli -c Release -r osx-arm64 -p:DebugType=none -o dist/osx-arm64
```

Each folder holds `grousy.exe` (Windows) or `grousy` (Linux, macOS), about 15 MB, and the four folders. Copy them together. Each system can build the files for all the others. On Linux and macOS, run `chmod +x grousy` after you copy it from another system. `dist/` is not part of the repository.

## 1.2 Targets and project files

Every build is for one machine, its target. `grousy platform list` shows the targets that you have. The four in the table are built in, and you can install packages for others ([15.2](15-platform-packages.md#152-installing-and-using-a-package)). A program in one file names the target on the command line: `grousy --target c64 game.grousy`. Without `--target` (or a project file, below), the build is an error. `grousy bench` always needs `--target`, because its snippets have no main file. The built-in targets:

| Target | Machine | Program file | Labels | Overlays and binaries |
|---|---|---|---|---|
| `c64` | Commodore 64 | `game.prg`, which loads at `$0801` with a `SYS` line | `game.vs`: in the VICE monitor, `ll "game.vs"` | `.prg` |
| `atari` | Atari 8-bit with 48 KB or more (400/800, XL, XE) | `game.xex`, starting at `$2000` | `game.lbl`, which Altirra loads by itself with `game.xex` | `.xex` |
| `apple2` | Apple II with 64 KB under ProDOS 8 (II+ with a language card, IIe, IIc, IIgs) | `game.system`, a ProDOS system file at `$2000` | `game.sym`: in AppleWin's debugger, `symuser load "<path>"` | `.bin` (BIN files with the load address as aux type) |
| `nes` | NES | `game.nes`, an iNES cartridge image | `game.mlb`, which Mesen loads by itself | none: ROM banks are in the image ([NES](09-nes.md)) |

The target decides three things. It decides which library modules exist: `import io` is the C64's `io` in a C64 build and the Apple II's in an Apple II build. It also decides the default encoding of strings, and the memory map. Each machine has its own page: [C64](06-c64.md), [Atari](07-atari.md), [Apple II](08-apple2.md), [NES](09-nes.md).

**A project file**, `grousy.json`, says what to build from a program. It lists the builds. Each build has a target and a main file. Where they differ from the platform's, a build also has a memory map ([3.2](03-memory.md#32-a-builds-memory-map)) or a cartridge ([NES](09-nes.md)). The source says what the program is. The project says what to build from it, so one project holds every machine that the program is for. These programs need a project file: a program that changes the memory map, any NES program, and a program for several machines. A one-file program for the default map needs none.

```jsonc
{
  "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/project-1.json",
  "description": "My game, for the C64 and the NES",
  "main": "main.grousy",             // for every build that does not give its own
  "output": "game",
  "default": "c64",
  "builds": {
    "c64": { "target": "c64" },
    "nes": { "target": "nes", "description": "NROM cartridge",
             "cartridge": { "board": "nrom", "options": [ "vertical" ] } }
  }
}
```

**Each build has its own folder**, `build/<build name>/`, beside the project file. This project writes `build/c64/game.prg` and `build/nes/game.nes`, each with its listing and labels. Thus two builds never write the same file, and the folders of the source hold only source. You can delete `build/` at any time, because the next build makes it again.

**Defaults.** Five fields can be at the top of the file: `target`, `main`, `variants`, `output` and `warnings`. There, each is the default for every build. A build that gives the field overrides the default.

- `grousy grousy.json` builds every build, in the file's order. Each build gets a heading with its name and description (`nes: NROM cartridge`). `grousy grousy.json nes` builds only the builds that you name, and `--target nes` builds those for that machine. The exit code is an error when any build failed.
- `grousy main.grousy` looks for `grousy.json` in the file's folder, then in each folder above. It builds the file as the build whose main file it is. When several builds share the file, as here, `--target` chooses one. Without `--target`, the error lists them. A file that no build names builds alone, with its platform's map and `--target`.
- `grousy run` and `grousy --check` take the project file and at most one build name (`grousy run grousy.json nes`). Without a name they use `default`. They also take a file, as above. `grousy bench` builds a build's main file as that build, so a NES file gets its cartridge.

| Field | Where | Meaning |
|---|---|---|
| `$schema` | top | The published schema, which editors read for completion and checks. The compiler reads only the version at its end, `project-1.json`, and never fetches it. VS Code shows a warning in the status bar until you trust the address: click the warning and choose **Configure Trusted Domains** |
| `description` | top, each build | One line: the project's description, or the build's heading |
| `default` | top | The build to use where a command needs one and you name none (`grousy run`, the editor). Without it, a project with one build uses that build |
| `warnings` | top, each build | `"report"` (the default), `"off"` or `"errors"`. `--no-warnings` and `--warnings-as-errors` override it (1.5) |
| `builds` | top | Each build by its name: letters, digits, `-` and `_` |
| `platforms` | top | Folders of platform packages that this project uses without installing them ([15.2](15-platform-packages.md#152-installing-and-using-a-package)) |
| `target` | top, each build | Required in one of the two places: the platform's name, for example `c64` |
| `main` | top, each build | Required in one of the two places: the main file, relative to the project file's folder |
| `variants` | top, each build | Variants of the machine, for a platform that has them ([15.8](15-platform-packages.md#158-platform-variants)). Of the built-in platforms, only the Apple II has them: `reset_quits` and `reset_restarts` ([8.1](08-apple2.md#81-the-target)) |
| `memory` | each build | The build's memory map ([3.2](03-memory.md#32-a-builds-memory-map)) |
| `cartridge` | each build | The board and its options. Required on the NES ([9.1](09-nes.md#91-the-target)) |
| `startup` | each build | A startup file of your own, in place of the platform's ([15.6](15-platform-packages.md#156-startup-files)) |
| `output` | top, each build | The name of the build's files, without a folder or extension. The default is the main file's name |

The file is JSON. It allows `//` and `/* */` comments, and no comma after the last item. A field that the format does not have is an error that names the field, so the compiler does not ignore a misspelled field. An error in the project file gives its path, line and column, in the same format as the program's errors. `-o` with a project is an error, because the builds name their files with `output`. `--json` gives one object, `{ "ok", "builds": [...], "diagnostics" }`, with a result for each build and the project file's own errors last. The example folders and the games in `examples/` and `validation/` each have a project file.

## 1.3 What the compiler writes

For `game.grousy` the compiler writes the program and label files above, and the files below. Their place depends on the build:

- **A build of a project** writes them to `build/<build name>/`, with the build's `output` name. This is also true for `grousy game.grousy` when the file is the main file of a build.
- **A file with no project** writes them next to the source, or at the `-o` path.

| File | Contents |
|---|---|
| `game.lst` | Listing: every source line with its addresses, bytes and cycle counts |
| `game.lines` | The bytes, cycles and addresses of each source line, for tools |
| `game_api.grousy` | Only for a binary without `main`, or a program with an export table ([Memory](03-memory.md#33-binaries-without-main)): the module that other programs import. It is source, so it is always next to the main file, not in `build/` |
| `level1.prg`, ... | One file for each overlay module ([Overlays](03-memory.md#35-overlays)), with the module's name and the target's extension |

`--labels <format>` writes the labels for a different emulator of the same machine. For example, `--labels fceux` writes FCEUX's files for a NES program ([15.10](15-platform-packages.md#1510-label-formats)).

The compiler also prints a report. The report shows where code and variables went, the zero-page map, the functions whose memory two roots can reach (main and an interrupt handler), and the loops whose branch back crosses a page ([11.10](11-fast.md#1110-what-not-to-rewrite)).

The listing is the best way to learn what Grousy generates. From the C64 program in the repository's [`README.md`](../../README.md):

```
                                ;    7: c64.vic.border = c64.BLACK
$0814  A9 00     lda #$00              ; 2
$0816  8D 20 D0  sta c64.vic+32        ; 4
```

## 1.4 Running a program

These commands use the folders of a project's builds. For a file with no project, give the path next to the source.

```
x64sc -autostart build/c64/game.prg                          # C64: VICE
Altirra64 build/atari/game.xex                               # Atari: Altirra
pwsh <skill>/scripts/apple2-disk.ps1 build/apple2/game.system game.po   # Apple II: then boot game.po in AppleWin
Mesen build/nes/game.nes                                     # NES: Mesen
```

`<skill>` is the folder of the `grousy-emulators` skill: `skills/grousy-emulators/` in the download, [`.claude/skills/grousy-emulators/`](../../.claude/skills/grousy-emulators/SKILL.md) in the repository. The skill has a page for each emulator. Each page gives the options, how to debug with the labels, and how to take a screenshot. People can read it too.

The compiler makes no disk images. `apple2-disk.ps1` copies the ProDOS boot disk and puts the program on it as the first system file. It puts any `.bin` overlays after it, with their load address (`'build/apple2/level1.bin@$6000'`).

`grousy run --target c64 game.grousy` runs a program in the compiler's built-in emulator. The emulator has stand-ins for a few ROM routines on each machine. `grousy bench` compares two ways to write the same code ([12. Running and measuring](12-run-and-bench.md)).

## 1.5 Errors and warnings

Errors look like `game.grousy:12:5: error: ...` and say how to fix the problem. One compile reports every error that it finds, in file and line order. `--max-errors 5` stops after five. Errors of the later stages, such as memory placement, come only after you fix the others.

`grousy --json --target c64 game.grousy` gives the same result as JSON, for editors and coding agents. Each diagnostic has these fields:

- its file, line, column and message
- the fix, as `suggestion`
- `calledFrom`, for an error inside compile-time code
- the end of its range, as `endLine` and `endColumn`
- its `code`, a stable name for the kind of message (`E0042` for an error, `W0003` for a warning)
- its `stage`, the part of the build that found it (`syntax`, `check`, `layout` and others)

The skill's [`codes.md`](../../.claude/skills/grousy/codes.md) lists every code, with its stage, message and fix. It also says what each stage means.

The compiler also warns about code that does nothing:

- an unused local
- an unused private or main-file declaration
- an unused import
- a statement that the program never reaches
- a `sed` in a NES build, because the NES CPU has no decimal mode

For example, `game.grousy:9:9: warning: 'temp' is never used. ...` points at the name in `    var temp: u8`. The compiler never warns about code that runs, however unusual it is. Warnings do not stop the build. To keep something unused on purpose, start its name with `_` (`fn _debug_dump()`). For a loop counter that you do not read, write `for _ in ...`. It is never slower than a named counter. `--no-warnings` turns warnings off, and `--warnings-as-errors` makes them errors (for CI). Both also work with `grousy run`. `--json` reports warnings with `"severity": "warning"`. The compiler also checks doc comments ([2.1](02-language.md#21-source-text)): an unknown tag, or an `@param` that names no parameter, is a warning.

`grousy --check --target c64 game.grousy` only checks the program: names, types, constants and warnings. These are the stages that the editor runs. It writes no files and is faster than a build. Use it in a coding agent or a script that must know whether the code is correct. It takes `--json`, `--max-errors` and the warning switches, and gives the same exit code as a build. It does not put anything in memory. Thus a program that passes the check can still fail to build when zero page or memory is full, or when an overlay is too big.

## 1.6 The editor

Each release has `grousy-<version>.vsix`, an extension for Visual Studio Code. To install it in VS Code, run **Extensions: Install from VSIX...** and pick the file. You can also run `code --install-extension grousy-<version>.vsix`. The extension runs `grousy lsp`, the language server. It uses the `grousy` on the `PATH`, or the compiler that the setting `grousy.path` names. The extension is not on the Visual Studio Marketplace yet. Any editor that speaks the Language Server Protocol can run `grousy lsp` in the same way.

What it gives:

- **Coloring**, which includes doc comments and their tags.
- **Errors and warnings as you type.** The server checks the text about 300 ms after the last change, and gives the fix sentence as the command line does (1.5).
- **Hover:**
  - a function's signature, modifiers, and doc comment with its `@param` and `@returns`
  - a variable's type, and its address where the source sets one (`@ $D020`, `@ zp`)
  - a constant's value, also in hex above 9
  - a field's type and offset
  - a struct's size and fields
  - a module's `//!` text
- **Go to definition**, across modules and into the standard library. **Signature help** in a call, with the current parameter's `@param`. The **outline** of the file's declarations.
- **Completion:** the names in scope, a module's public names after `module.`, and a struct's fields after `name.`. Here `name` is a variable, a pointer to a struct, or a chain of names such as `player.pos.`. Each item shows its type or signature and the first line of its doc comment. The server offers nothing in these places:
  - after other expressions (`enemies[i].`, `f().`)
  - inside `asm`
  - in comments and strings
  - where you write a new name (after `fn`, `var`, `const`, ...)

  It does not offer keywords and built-in names (`addr`, `lo`, ...). After `@`, it offers the build's region, overlay, bank and tile area names.
- **The project file:** hover, go to definition and completion work for the names that a build's map declares. For example, `@ buffers` goes to its range in `grousy.json`. The server watches `grousy.json`. When you save it, the server checks the open files again, and shows the project file's own errors in it.
- **Go to Implementations** works on a name in a module that platform folders replace (`video.draw_player`). It lists the version for each machine. Hover names the other machines that have a version. Go to definition goes to the version of the build that the server checks.

**The server checks and never builds.** It runs the same stages as `grousy --check` (1.5): names, types, constants and warnings. Some errors only a build finds, such as zero page or memory full, or an overlay too big. You see them when you build with `grousy`. Costs stay in the build's listing (1.3). While the text has an error, hover, definition and completion use the last version that passed the check.

**Which program and which machine.** The server checks a file through a build of the nearest project when that build uses the file, as its main file or through its imports. It uses that build's target, map and module parameters (`import sprites(COUNT = 40)`). The status bar's menu lists the project's builds. It starts at the project's `default`, or else at its first build. The choice applies to the whole project. Thus, if you choose `nes` in a shared module, the server checks every file of the project through the `nes` build. The server checks a file in a platform folder (`nes/`, `c64/`, ...) only through builds for that machine.

When no build uses a file, the server checks it through a main file beside it that imports it (the one that you opened most recently, or else the first by path). If there is no such main file, it checks the file alone. The menu then lists the targets, and starts at the setting `grousy.target`, or else at the C64. A shared module of a program for several machines shows the errors and values of one build at a time. The server checks a file in a folder named `lib` with that folder as the library, so that you can edit the standard library itself. It checks a file in a package's folder (a folder with a `platform.json`) as a module of that package.

## 1.7 Where things are

The standard library is in `lib/` next to the compiler. Each machine's modules are in its package: `platforms/c64/`, `platforms/atari/`, `platforms/apple2/` and `platforms/nes/`. In the repository, the two folders are at the top. Put your own modules next to your main file. The examples are in `examples/c64/`, `examples/atari/`, `examples/apple2/` and `examples/nes/`. [`examples/smashy-smashy/`](../../examples/smashy-smashy/README.md) is a complete game for all four machines. It is built as [14. A game for several machines](14-several-machines.md) describes.
