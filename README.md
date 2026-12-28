# Grousy

[![Release](https://github.com/revlayle/grousy/actions/workflows/release.yml/badge.svg)](https://github.com/revlayle/grousy/actions/workflows/release.yml)

*A small language for 6502 machines.*

<img src="docs/logo.svg" alt="Grousy logo: a bird made of five purple triangles" width="120">

Grousy is a small, readable programming language for 6502 processors. It compiles to compact, predictable machine code. Its aim is code near what an assembly programmer writes by hand, and it makes it easy to use assembly where a routine needs it. The compiler is written in C#, and has its own assembler and cycle-exact 6502 emulator. It builds programs for the Commodore 64, the Atari 8-bit computers, the Apple II and the NES. One developer built it, with Claude as a coding agent ([How Grousy was made](#how-grousy-was-made)).

```
import c64
import text

data title = screen"HELLO, GROUSY"

fn main() {
    c64.vic.border = c64.BLACK
    c64.vic.background = c64.BLUE
    text.put(c64.SCREEN + 12 * 40 + 14, addr(title), len(title))
    while true { }
}
```

The listing shows every line with its bytes and cycles:

```
                                ;    7: c64.vic.border = c64.BLACK
$0814  A9 00     lda #$00              ; 2
$0816  8D 20 D0  sta c64.vic+32        ; 4
```

## Why Grousy

- **Cost is visible.** Operators compile to a short, fixed instruction sequence. All operations that need a loop (multiply, divide, block copies) are library calls. Thus you decide each time whether to spend those cycles.
- **No stack frames.** There is no recursion, so every variable has a fixed address. Functions that never run at the same time share memory. The compiler gives zero page to the variables that the program uses most.
- **Made for the 6502.** Grousy has:
  - 8-bit types by default
  - arrays of 16-bit values and structs, kept as separate byte tables for `abs,X` indexing
  - bools in CPU flags
  - register parameters
  - loops that count down when they can
- **Assembly mixes in cheaply.** The compiler parses inline `asm` blocks and `asm fn`. They can name Grousy variables and struct fields, and the compiler never changes them. Compile-time functions make tables and can generate assembly.
- **Control of the full machine.** Grousy has:
  - interrupt handlers that save only the registers that they use
  - a memory map for the layout
  - binaries without `main` (a music player at `$C000` with a generated interface module)
  - overlays that load from disk
  - plug-ins
  - cartridges for the C64, the Atari and the NES, with ROM banks

On nine small benchmark tasks, Grousy's code is about 1.5% larger and 5% slower than assembly written for the comparison. Claude wrote that assembly, and the compiler's optimizer was tuned against these same nine programs. Thus the figure shows how near Grousy gets to a known target, not how it compares with the code of an experienced assembly programmer. Milestone V2 measures Grousy against assembly that people wrote ([roadmap](docs/roadmap.md)).

| | Grousy | Assembly |
|---|--:|--:|
| Bytes | 961 | 947 |
| Cycles | 341,119 | 324,419 |

## Getting started

The [releases](https://github.com/revlayle/grousy/releases) have a download for Windows, Linux and macOS that needs no .NET. To use it:

1. Unzip the download.
2. Keep `lib/`, `platforms/`, `labels/` and `plugins/` next to `grousy`.
3. Run `grousy` from its folder. For example, with the [examples](examples/) from the repository: `grousy --target c64 examples/c64/hello.grousy`.

On macOS, the binaries are not signed. Run `xattr -d com.apple.quarantine grousy` in the folder, or allow it in System Settings, Privacy & Security.

Each download also holds the Grousy skill in `skills/grousy/`. The skill teaches coding agents the language, what each construct costs, and the compiler's tools. Its bytes and cycles are those of the compiler next to it. A second skill, in `skills/grousy-emulators/`, runs a program in VICE, Altirra, AppleWin or Mesen with its labels, and takes screenshots to check it. For Claude Code, copy the folders into `~/.claude/skills/` (or into a project's `.claude/skills/`). Any agent that reads skill folders (a folder with `SKILL.md`) can use them. Claude Code can also install it as a plugin, which follows the latest release, not `main`: `/plugin marketplace add revlayle/grousy`, then `/plugin install grousy@grousy`.

Each release also has `grousy-<version>.vsix`, the VS Code extension. It gives coloring. From the language server (`grousy lsp`), it also gives errors as you type, hover, go to definition, signature help and the outline. To install it, run **Extensions: Install from VSIX...** in VS Code and pick the file. You can also run `code --install-extension grousy-<version>.vsix`. The extension runs the `grousy` on the `PATH`, or the compiler that the setting `grousy.path` names. The status bar shows the machine for which the server checks the file. Click it to choose a different machine. The extension is not on the Visual Studio Marketplace yet. See [editors/vscode](editors/vscode/README.md).

To build from source, you need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet build
dotnet test
dotnet run --project src/Grousy.Cli -- --target c64 examples/c64/hello.grousy
```

The compiler writes these files, and prints a memory report:

- `hello.prg`. Load and run it on a C64 or in [VICE](https://vice-emu.sourceforge.io/).
- `hello.lst`, a listing.
- `hello.vs`, a VICE label file.

The other targets are `--target atari` (a `.xex` for Altirra), `--target apple2` (a ProDOS `.system` file for AppleWin) and `--target nes` (a `.nes` cartridge image for Mesen).

```
x64sc -autostart examples/c64/hello.prg
```

## Documentation

| File | Contents |
|---|---|
| [`docs/guide/`](docs/guide/README.md) | User guide in chapters: the language, the compiler, each machine, how programs behave, how to write fast Grousy |
| [`docs/spec-v0.md`](docs/spec-v0.md) | The language specification |
| [`docs/decisions.md`](docs/decisions.md) | Design decisions and their reasons |
| [`docs/roadmap.md`](docs/roadmap.md) | Planned milestones |
| [`docs/roadmap-archive.md`](docs/roadmap-archive.md) | Finished milestones |
| [`tests/benchmarks/comparison.md`](tests/benchmarks/comparison.md) | The benchmark tasks in Grousy, assembly and other compilers: a dated snapshot |
| [`examples/`](examples) | Example programs for each machine: raster interrupts, a sprite multiplexer with eight-way scrolling, overlays, cartridges for the C64 and the Atari, display-list interrupts, hi-res graphics, files, a scrolling NES game with code in two ROM banks |

## Standard library

These modules work on every machine: `math`, `mem`, `text`, `wide` (24/32-bit numbers), `bcd` (scores), `float`, `random` and `cpu`. Each machine also has its own modules:

| Machine | Modules |
|---|---|
| C64 | `c64` (KERNAL calls, VIC/SID/CIA register structs, interrupt setup), `io` (files), `sprites` (a multiplexer for up to 64 sprites), `scroll` (eight-way smooth scrolling), `joystick`, `magicdesk` (cartridge banks) |
| Atari | `atari` (chip and OS registers, display lists, interrupts), `io`, `atarimax` (cartridge banks) |
| Apple II | `apple2` (text, hi-res graphics, ProDOS calls), `io` |
| NES | `nes` (PPU, sprites, the frame loop, controllers), `uxrom` |

The library is plain Grousy and assembly in `lib/` and `platforms/`, so you can read it and change it.

## Status

The latest release is `v0.6.0` (2026-12-28). It adds cartridges for the C64 and the Atari, with ROM banks, a joystick module for the C64, and random numbers by position. Grousy has four built-in platforms, project files, and a language server with a VS Code extension (milestones M1-M28c and P1). With platform packages, other developers can add 6502 targets. Next (`docs/roadmap.md`): a fast disk loader for the C64, and small programs compared with open-licensed assembly. After that, the 65C02 and the Commander X16, then the Commodore 128 in native mode.

## How Grousy was made

Grousy started on 2026-11-01 with a question. How near can a readable language get to hand-written 6502 assembly, if its design starts from the processor and not from C? The first commit holds the first draft of the specification and the 6502 CPU library. The first working compiler followed on the same day. The four platforms of the first release were complete two weeks later, in about 800 commits. The developer directed Claude as a coding agent for this work. The first release, `v0.1.0`, came out on 2026-12-08. `v0.3.0` came out two days later, `v0.3.5` on 2026-12-12, `v0.4.0` and `v0.4.1` on 2026-12-22, `v0.4.5` on 2026-12-24, `v0.5.0` on 2026-12-26, and `v0.6.0` on 2026-12-28. That is about 2,200 commits in total.

**Agentic development.** Grousy was built with Claude, Anthropic's AI model, in [Claude Code](https://claude.com/claude-code). The developer:

- set the goals and the design rules
- made every language decision
- chose what to build next
- tested the results on real emulators

Claude wrote the draft text of the specification, and wrote the compiler, the tests, the library and the documentation. It also reviewed each milestone. The work runs in four kinds of sessions. Each session starts with no memory of the others (`docs/workflow.md`):

- A **spec session** discusses the design with the developer. Each question that it settles goes into the specification, and into `docs/decisions.md` with its date and reason. There are 294 dated entries so far.
- A **coding session** builds one milestone on its own branch. Its end-to-end tests compile a program, run it in the built-in emulator and check memory. It sends questions that it cannot settle to the spec session through `docs/status.md`, with the choice that it made in the meantime.
- A **review session** checks the branch against the specification and the roadmap. It writes its findings to `docs/reviews/` (208 reviews). The milestone merges after all findings get a fix, suggestions included.
- A **merge session** checks that the latest review says ready, and that the full suite passes on the branch and again after the merge. Then it merges.

Since 2026-11-29, `tools/cycle.ps1` runs the coding and review sessions in a loop with no person at the keyboard. Each step is a new session. The loop continues until the branch is ready to merge or a question needs the developer.

The files are the project's memory. A new session reads the spec, the decisions, the roadmap and the status, so no information is lost between sessions.

**The road to the first release:**

- **The core language** (M1-M6): expressions and control flow, pointers and data, inline assembly and KERNAL calls, modules and the first standard library, structs, `match`, interrupts.
- **Measurements against assembly** (M7-M9): an optimizer, then the same nine tasks in Grousy, assembly written for the comparison, Prog8 and C, all run and checked in the emulator. In the first README (2026-11-03), Grousy's code was about 30% larger and 54% slower than the assembly.
- **The full machine** (M10-M16): a cross-platform library, a C64 sprite multiplexer and scroller, the memory layout and binaries without `main`, overlays, disk I/O.
- **Closing the gap** (M17-M18): an analysis of every difference from the assembly versions. It sorted each difference into one of three groups: what the optimizer could fix, what needed a different code shape, and what needed assembly. The fixes brought Grousy to within a few percent of the assembly.
- **Tools for coding agents** (M19-M20): JSON diagnostics, `grousy run` and `grousy bench` to run and measure code in the emulator, a skill that teaches Grousy to Claude, and index checks in test runs.
- **A real game** (from M20): the developer designed Galaxy Stars, a C64 game, and had it built in Prog8 in the same way ([its story](https://github.com/revlayle/galaxy-stars)). It was then ported to Grousy. The port found gaps that the roadmap's examples did not find. A spec session settled each gap, and a follow-up milestone built it.
- **More language** (M21-M24): plug-ins against a fixed interface, compile-time functions and assembly generators, several errors for each compile, warnings, overlay interfaces, encodings that the program declares, and floats as a library.
- **New platforms** (M25-M27): the Atari 8-bit, the Apple II under ProDOS, and the NES with ROM banks. Each was checked in Altirra, AppleWin and Mesen, and in the built-in emulator. Two games kept the platforms honest: Smashy Smashy, a platformer written in Grousy for all four machines (`examples/smashy-smashy/`), and Galaxy Stars on each machine.
- **The release** (2026-12-08): Tern became Grousy. GitHub Actions builds downloads for Windows, Linux and macOS that need no .NET (`v0.1.0`).

**After the first release:**

- **The skill in the download** (`v0.2.0`, 2026-12-09): the Grousy skill for coding agents in each zip, and faster tests in the release workflow.
- **Editor support** (M28a-M28b, `v0.3.0`): error codes and the range of each message, doc comments, `default target`, and `grousy --check`. Then `grousy lsp`, a language server that checks as you type, with hover, go to definition, signature help and the outline, and a VS Code extension.
- **Completion and a documented library** (M28c, `v0.3.5`, 2026-12-12):
  - completion in the editor
  - a doc comment on every public name in the standard library, with `@param` and `@returns` on every function
  - top-level items in any order
  - `bcd` functions that return whether the counter wrapped
  - table-based `bcd` on the NES
- **Platform packages and project files** (P1, `v0.4.0`, 2026-12-22):
  - project files (`grousy.json`) that list the builds of a program
  - the four machines as packages, and `grousy platform` to install others
  - an example package for the VIC-20
  - `.byte` and `.word` lines in `asm`
  - a skill that runs programs in emulators
  - a stage for each message in `--json`
- **Shorter and faster code** (`v0.4.5`, 2026-12-24):
  - new code shapes for 16-bit values, carries, calls and loops
  - `-> never` for routines that do not return
  - fast interrupt handlers for the C64's KERNAL and the Atari's vertical blank, with no assembly
- **Gaps found by whole programs** (`v0.5.0`, 2026-12-26):
  - `saves` and `excludes` for interrupt handlers, and `changes` for ROM routines
  - files that fill structs, and several modules in one overlay
  - a choice of what the Apple II's Reset key does
  - smaller code for loops, records and `inline fn`s
- **Cartridges** (`v0.6.0`, 2026-12-28):
  - three boards for the C64 and two for the Atari, up to 1 MB with ROM banks
  - `joystick` for the C64, and `random.at` for levels that a program makes while it scrolls

Today the compiler has about 14,900 end-to-end tests, and the CPU has 51, which include Klaus Dormann's 6502 functional test.

## Project layout

```
src/Grousy.Cpu/        instruction set table, encoder, cycle-exact 6502 emulator
src/Grousy.Compiler/   lexer, parser, checker, compile-time interpreter, code generator, optimizer, assembler
src/Grousy.Cli/        the `grousy` command-line tool, and `grousy lsp`, the language server
editors/vscode/      the VS Code extension
lib/                 standard library (.grousy)
platforms/           the built-in platform packages, each a folder with its modules
labels/              the built-in label file formats (VICE, MADS for Altirra, AppleWin, Mesen)
tests/               CPU tests, end-to-end compiler tests run in the emulator, benchmarks
examples/            example programs, in examples/<platform>/
```

## License

The compiler, its tools and the Grousy skill are under the [MIT license](LICENSE). The standard library (`lib/`), the platform packages (`platforms/`) and the examples (`examples/`) are under [MIT No Attribution](lib/LICENSE) (MIT-0). The compiler puts library code into every program that you build. MIT-0 asks for no notice, so a program built with Grousy has no license conditions.

## Third-party files

`tests/Grousy.Cpu.Tests/TestData/6502_functional_test.bin` comes from [Klaus Dormann's 6502 functional tests](https://github.com/Klaus2m5/6502_65C02_functional_tests), under the GPL-3.0 license. It is test data that the CPU tests run. The compiler does not contain it.
