# Grousy user guide

<img src="../logo.svg" alt="Grousy logo: a bird made of five purple triangles" width="120">

A guide to the Grousy language and compiler, for the four built-in machines: the Commodore 64, the Atari 8-bit, the Apple II and the NES. Other machines come as platform packages ([15](15-platform-packages.md)). The full rules are in [`docs/spec-v0.md`](../spec-v0.md). This guide shows how to use them. Every example here compiles with the current compiler.

## What Grousy is

Grousy is a small language for the 6502 that compiles to compact, predictable machine code. On nine small benchmark tasks, Grousy's code is about 2% larger and 5% slower than assembly written for the comparison. Claude wrote that assembly, and the optimizer was tuned against these same nine programs. Thus the figure shows how near Grousy gets to a known target, not how it compares with the code of an experienced assembly programmer. Grousy makes it cheap to write in assembly the routines that need it. It builds programs for the Commodore 64, the Atari 8-bit computers, the Apple II and the NES.

A few rules give the shape of everything else:

- **Cost is visible.** An operator always compiles to a few fixed instructions. All operations that need a loop (multiply, divide, block copy, variable shift) are library function calls, so you see the cost in the source.
- **No recursion, no stack frames.** Every variable has a fixed address. Functions that can never run at the same time share memory. Thus the total RAM use is the deepest call path, as with a stack, but with fast absolute addressing.
- **Predictable output.** Each construct has a documented code shape (spec section 11), and the compiler writes a listing with the bytes and cycles of every line.
- **Assembly mixes in cheaply.** The compiler parses inline assembly, which can name Grousy variables, fields and functions.
- **Grousy trusts you.** It adds no hidden checks. Arithmetic wraps, the program does not check indexes, and a flag that an `asm` block left can be a value. [10. How Grousy programs behave](10-behavior.md) explains each of these with an example.

## Pages

Read chapters 1 to 3 in order, then the chapter for your machine. Read the others when you need them. Chapter 14 is for a game that runs on more than one machine. Chapter 15 is for the author of a new target.

| Chapter | What it covers |
|---|---|
| [1. Getting started](01-getting-started.md) | Building, the targets and project files, the files the compiler writes, running a program, errors and warnings, the editor |
| [2. The language](02-language.md) | Types, operators, declarations, arrays, structs and their layouts, pointers, control flow, functions, flags, interrupts, inline assembly, modules, encodings |
| [3. Memory](03-memory.md) | The memory map, a build's memory map, binaries without `main`, plug-ins, overlays and interfaces |
| [4. Compile-time code](04-compile-time.md) | `const fn` for tables, and generators that write assembly |
| [5. Standard library](05-library.md) | The platform-independent modules: `math`, `mem`, `text`, `wide`, `bcd`, `float`, `random`, `cpu` |
| [6. Commodore 64](06-c64.md) | The C64 target, its library (`c64`, `io`, `sprites`, `scroll`, `joystick`), examples, and raster timing with `c64.stable()` |
| [7. Atari 8-bit](07-atari.md) | The Atari target, its library (`atari`, `io`), display lists and interrupts, frame time, techniques for games |
| [8. Apple II](08-apple2.md) | The Apple II target under ProDOS, its library (`apple2`, `io`), disks, techniques for games (ticks without an interrupt, sprites, controls, sound) |
| [9. NES](09-nes.md) | Cartridges, boards, tiles, interrupt vectors, ROM banks, the `nes` library, techniques for games (vblank, sprite 0, 50 and 60 Hz, sound) |
| [10. How Grousy programs behave](10-behavior.md) | The developer guide: what the machine does with your code, each behavior with an example |
| [11. Writing fast Grousy](11-fast.md) | Measured advice, and measuring with `grousy run` and `grousy bench` |
| [12. Running and measuring](12-run-and-bench.md) | `grousy run` and `grousy bench` in full: options, output, input and frames, profiles, the index check, JSON, runs as tests |
| [13. Grammar](13-grammar.md) | The whole syntax in EBNF, for reference: tokens, keywords, declarations, statements, expressions, assembly |
| [14. A game for several machines](14-several-machines.md) | Shared rules and a front end per machine, the game's speed in ticks, memory on each machine, one known result for all |
| [15. Platform packages](15-platform-packages.md) | For package authors: `platform.json` field by field, the library, startup files, boards, variants, the run model, label formats, plug-ins, versions, the NES package, writing a new package, a sample package for the VIC-20 |

**More detail.** The Grousy skill for coding agents, in [`.claude/skills/grousy/`](../../.claude/skills/grousy/SKILL.md), is also good for people to read. It has:

- what each construct costs (`costs.md`)
- the compile errors and their fixes (`errors.md`)
- a complete program, written and measured step by step (`sprite.md`)
- a page for each machine's hardware, with measured techniques (`raster.md` for the C64, `atari.md`, `apple2.md`, `nes.md`)

## Not supported yet

- `match` on 16-bit values (match on `.lo` / `.hi`)
- arrays of structs inside structs
- a function with a body at a fixed address
- an initial value for a local array (assign its elements, or use `data`)
- the `ascii` encoding (declare your own, [2.12](02-language.md#212-encodings))

Each gives a clear error, not a confusing one.

## Planned

- **Programs from the wild** (V2). Small assembly programs that people wrote for their own reasons, written again in Grousy and compared.
- **More cartridges for the C64 and the Atari.** Plain 8 and 16 KB cartridges work now ([C64](06-c64.md#611-cartridges), [Atari](07-atari.md#79-cartridges)). So does a C64 board without the KERNAL ([`ultimax`](06-c64.md#612-the-ultimax-board)). Boards with banks come next (`magicdesk` on the C64, `atarimax` on the Atari).
- **The 65C02 CPU and the Commander X16** (M29), then **the Commodore 128 in native mode** (M30). C64 programs already run in its C64 mode. These platforms, and all later ones, will be packages that you install. The four platforms of today stay built in.
- Not scheduled yet:
  - calls through function variables (`var handler: fn() targets [idle, walk]`)
  - import paths with subfolders and aliases
  - the rest of MMC1 (CHR banks, mirroring that changes at runtime, saves)
  - raw NES binaries (to include in a different program's ROM, or for music files)
  - EasyFlash, and saves to flash cartridges
  - RAM banks for the C64 and the Atari
  - a generator that also returns a value (such as the cycles of the code that it emitted)
- Far in the future, after the compiler is complete: a standalone assembler taken from Grousy, with its generators, memory map and listing.
