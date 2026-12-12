# 1. Getting started

[Guide index](README.md)

## 1.1 Installing and compiling

**From a release.** Download the zip for your machine from the repository's [Releases](https://github.com/revlayle/grousy/releases) page, unzip it anywhere, and run `grousy` from its folder, or add the folder to your `PATH`. The download needs no .NET: it is one self-contained file, with the standard library in `lib/` beside it. Keep `lib/` next to `grousy`.

| Machine | Download |
|---|---|
| Windows (x64) | `grousy-<version>-win-x64.zip` |
| Linux (x64) | `grousy-<version>-linux-x64.zip` |
| macOS (Apple silicon) | `grousy-<version>-osx-arm64.zip` |
| macOS (Intel) | `grousy-<version>-osx-x64.zip` |

On macOS the files are not signed, so macOS stops the first run: clear the quarantine flag in the unzipped folder with `xattr -d com.apple.quarantine grousy`, or run it once and allow it in System Settings, Privacy & Security. `grousy --version` prints the version.

```
grousy --target c64 hello.grousy
grousy --target c64 game.grousy -o out/game.prg
```

**From source.** With the .NET 10 SDK, in a clone of the repository, build once, then compile a program:

```
dotnet build
dotnet run --project src/Grousy.Cli -- --target c64 examples/c64/hello.grousy
dotnet run --project src/Grousy.Cli -- --target c64 game.grousy -o out/game.prg
```

In this guide, `grousy` is the downloaded compiler, or short for `dotnet run --project src/Grousy.Cli --` in the repository.

To make a download of your own, publish the compiler for a machine as one trimmed, self-contained file, as the release workflow does:

```
dotnet publish src/Grousy.Cli -c Release -r win-x64 -p:DebugType=none -o dist/win-x64
dotnet publish src/Grousy.Cli -c Release -r linux-x64 -p:DebugType=none -o dist/linux-x64
dotnet publish src/Grousy.Cli -c Release -r osx-arm64 -p:DebugType=none -o dist/osx-arm64
```

Each folder holds `grousy.exe` (Windows) or `grousy` (Linux, macOS), about 15 MB, and `lib/`: copy them together. Any of them can be built on any of the systems; on Linux and macOS, `chmod +x grousy` after copying from another system. `dist/` is not part of the repository.

## 1.2 Targets

Every command names the machine it builds for, with `--target`, or the main file names it with a `default target` line at its top level:

```
default target nes
```

A build without `--target` then builds for the NES; `--target c64` still builds the same program for the C64, so the line names a default, not the only machine. Only the main file can have the line, and only one. With neither the line nor `--target`, the build is an error. `grousy bench` always needs `--target`, since its snippets have no main file. The targets:

| Target | Machine | Program file | Labels | Overlays and binaries |
|---|---|---|---|---|
| `c64` | Commodore 64 | `game.prg`, loading at `$0801` with a `SYS` line | `game.vs`: in the VICE monitor, `ll "game.vs"` | `.prg` |
| `atari` | Atari 8-bit with 48 KB or more (400/800, XL, XE) | `game.xex`, starting at `$2000` | `game.lbl`, which Altirra loads by itself with `game.xex` | `.xex` |
| `apple2` | Apple II with 64 KB under ProDOS 8 (II+ with a language card, IIe, IIc, IIgs) | `game.system`, a ProDOS system file at `$2000` | `game.sym`: in AppleWin's debugger, `symuser load "<path>"` | `.bin` (BIN files with the load address as aux type) |
| `nes` | NES | `game.nes`, an iNES cartridge image | `game.mlb`, which Mesen loads by itself | none: ROM banks are in the image ([NES](09-nes.md)) |

The target decides which library modules exist (`import io` is the C64's `io` in a C64 build and the Apple II's in an Apple II build), the default encoding of strings, and the memory map. Each machine has its own page: [C64](06-c64.md), [Atari](07-atari.md), [Apple II](08-apple2.md), [NES](09-nes.md).

## 1.3 What the compiler writes

For `game.grousy` the compiler writes, next to the source (or the `-o` path), the program and label files above, and:

| File | Contents |
|---|---|
| `game.lst` | Listing: every source line with its addresses, bytes and cycle counts |
| `game.lines` | The bytes, cycles and addresses of each source line, for tools |
| `game_api.grousy` | Only for a binary without `main`, or a program with an export table ([Memory](03-memory.md#33-binaries-without-main)): the module others import |
| `level1.prg`, ... | One file per overlay module ([Overlays](03-memory.md#35-overlays)), named after the module, with the target's extension |

It also prints a report: where code and variables went, the zero-page map, and the functions whose memory is reachable from two roots (main and an interrupt handler).

The listing is the best way to learn what Grousy generates. From the first C64 example:

```
                                ;    7: c64.vic.border = c64.BLACK
$0814  A9 00     lda #$00              ; 2
$0816  8D 20 D0  sta c64.vic+32        ; 4
```

## 1.4 Running a program

```
x64sc -autostart game.prg                                 # C64: VICE
Altirra64 game.xex                                         # Atari: Altirra
pwsh tests/tools/apple2-disk.ps1 game.system game.po       # Apple II: a ProDOS disk, then boot game.po in AppleWin
Mesen game.nes                                             # NES: Mesen
```

The compiler makes no disk images: `apple2-disk.ps1` copies the ProDOS boot disk and puts the program on it as the first system file, and any `.bin` overlays after it with their load address (`level1.bin@$6000`).

`grousy run --target c64 game.grousy` runs a program in the compiler's built-in emulator, with stand-ins for a few ROM routines on each machine, and `grousy bench` compares two ways of writing the same code ([12. Running and measuring](12-run-and-bench.md)).

## 1.5 Errors and warnings

Errors look like `game.grousy:12:5: error: ...` and say how to fix the problem. One compile reports every error it finds, in file and line order (`--max-errors 5` stops after five); errors of the later stages, such as memory placement, come only once the others are fixed. `grousy --json --target c64 game.grousy` gives the same result as JSON, for editors and coding agents: each diagnostic has its file, line, column, message, the fix as `suggestion`, `calledFrom` for an error inside compile-time code, the end of its range as `endLine` and `endColumn`, and its `code`, a stable name for the kind of message (`E0042` for an error, `W0003` for a warning). Every code, with its message and fix, is listed in the skill's [`codes.md`](../../.claude/skills/grousy/codes.md).

The compiler also warns about code that does nothing: an unused local, an unused private or main-file declaration, an unused import, a statement that is never reached (`game.grousy:9:9: warning: 'temp' is never used. ...`, at the name of `    var temp: u8`), and a `sed` in a NES build, whose CPU has no decimal mode. Code that runs is never warned about, however unusual. Warnings do not stop the build. To keep something unused on purpose, start its name with `_` (`fn _debug_dump()`); for a loop counter you do not read, write `for _ in ...`, which is never slower than a named counter. `--no-warnings` turns them off, `--warnings-as-errors` makes them errors (for CI); both work with `grousy run` too, and `--json` reports them with `"severity": "warning"`. Doc comments are checked too ([2.1](02-language.md#21-source-text)): an unknown tag, or an `@param` naming no parameter, is a warning.

`grousy --check --target c64 game.grousy` only checks the program: names, types, constants and warnings, the stages the editor runs. It writes no files and is faster than a build, so it suits a coding agent or a script that wants to know whether the code is right. It takes `--json`, `--max-errors` and the warning switches, and exits as a build would. It does not place anything in memory, so a program that passes can still fail to build when zero page or memory is full or an overlay is too big.

## 1.6 The editor

Each release has `grousy-<version>.vsix`, an extension for Visual Studio Code. In VS Code, run **Extensions: Install from VSIX...** and pick the file (or `code --install-extension grousy-<version>.vsix`). The extension runs `grousy lsp`, the language server, from `grousy` on the `PATH`, or from the compiler the setting `grousy.path` names. It is not on the Visual Studio Marketplace yet. Any editor that speaks the Language Server Protocol can run `grousy lsp` the same way.

What it gives:

- **Colouring**, doc comments and their tags included.
- **Errors and warnings as you type**, from a check about 300 ms after the last change, with the fix sentence as for the command line (1.5).
- **Hover:** a function's signature, modifiers and doc comment with its `@param` and `@returns`; a variable's type, and its address where the source fixes one (`@ $D020`, `@ zp`); a constant's value, in hex too above 9; a field's type and offset; a struct's size and fields; a module's `//!` text.
- **Go to definition**, across modules and into the standard library; **signature help** in a call, with the current parameter's `@param`; and the **outline** of the file's declarations.
- **Completion:** the names in scope, a module's public names after `module.`, and a struct's fields after `name.` (a variable, a pointer to a struct, or a chain of names such as `player.pos.`). Each item shows its type or signature and the first line of its doc comment. Nothing is offered after other expressions (`enemies[i].`, `f().`), inside `asm`, in comments and strings, or where a new name is written (after `fn`, `var`, `const`, ...). Keywords and built-in names (`addr`, `lo`, ...) are not offered.

**The server checks and never builds.** It runs the stages `grousy --check` runs (1.5): names, types, constants and warnings. Errors that only a build finds (zero page or memory full, an overlay too big) appear when you build with `grousy`, and costs stay in the build's listing (1.3). While the text has an error, hover, definition and completion answer from the last version that checked.

**Which program and which machine.** A module is checked through a main file beside it that imports it (the one opened most recently, else the first by path), so it sees that program's module parameters (`import sprites(COUNT = 40)`); a module no main file imports is checked alone. A file in a platform folder (`nes/`, `c64/`, ...) is always checked for that machine. Any other file is checked for the machine in the status bar's menu, which starts at the main file's `default target` line (1.2), then the setting `grousy.target`, then the C64; the menu's choice belongs to the program, so switching programs shows each one's own. A shared module of a program for several machines shows one machine's errors and values at a time. A file in a folder named `lib` is checked with that folder as the library, for editing the standard library itself.

## 1.7 Where things are

The standard library sits in `lib/` next to the compiler (source in `src/lib/`), with each machine's modules in `lib/c64/`, `lib/atari/`, `lib/apple2/` and `lib/nes/`. Your own modules go next to your main file. Examples are in `examples/c64/`, `examples/atari/`, `examples/apple2/` and `examples/nes/`. [`examples/smashy-smashy/`](../../examples/smashy-smashy/README.md) is a complete game for all four machines, built as [14. A game for several machines](14-several-machines.md) describes.
