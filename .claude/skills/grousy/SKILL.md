---
name: grousy
description: Writing, checking and measuring programs in Grousy, a small language that compiles to 6502 machine code for the Commodore 64, the Atari 8-bit, the Apple II and the NES (files ending in .grousy). The syntax and the restrictions a model would not guess (no recursion, no runtime multiply, arrays of at most 256, u8 indexes, `using` registers, roots and shared memory, flags as values), what each construct costs, how to write fast Grousy, common compile errors and their fixes, inline assembly, and the compiler's tools - `grousy --json` for errors, `grousy run` to run a program in the built-in emulator and dump memory or the screen, `grousy bench` to compare the bytes and cycles of two ways of writing the same code. Use when writing or changing .grousy code, when a Grousy program does not compile, or when deciding which way of writing Grousy code is faster.
---

# Grousy

Grousy is a small language for the 6502 that compiles to compact, predictable machine code. The first
targets are the Commodore 64 (`--target c64`), the Atari 8-bit with 48 KB or more (`--target atari`)
the Apple II with 64 KB under ProDOS 8 (`--target apple2`) and the NES (`--target nes`); every command names one, or a project file names it (below). The examples here are for the C64; `atari.md` has the Atari's, `apple2.md` the Apple II's, and `nes.md` the NES's. Other machines come as platform packages (`grousy platform list` shows the installed ones; `packages.md`). You have not seen Grousy code before: it looks a little like Rust and Go,
but do not guess from them. Write what the examples here show, compile often, and read the errors,
which say how to fix the problem.

Every example in this skill compiles (or, where marked, gives the error shown), and every tool
output shown is what the tools print, checked by the compiler's test suite (`SkillTests`).

## Files of this skill

| File | Read it when |
|---|---|
| `SKILL.md` (this file) | always: the tools, a first program, the rules you would not guess |
| `language.md` | writing Grousy: types, declarations, arrays, structs, pointers, control flow, functions, interrupts, modules, `asm`, compile-time tables and generators (`const fn`, `emit`) |
| `costs.md` | the code each construct compiles to, and how to write fast Grousy (measured) |
| `errors.md` | a compile error you do not understand: the common ones, with fixes |
| `codes.md` | a message's `code` from `--json` (`E0549`): every code with its message |
| `raster.md` | raster effects on the C64: the frame's cycles, where in a line a store is safe, bad lines, the interrupt's jitter, and `c64.stable()` for exact timing |
| `sprite.md` | a whole program worked through: a sprite moved by the joystick, checked without a C64; which joystick port to use, and the `joystick` module |
| `c64.md` | a C64 program on a cartridge (`.crt`): the build, and what changes for graphics, variables and the KERNAL; the board without the KERNAL, `ultimax`; the board with banks, `magicdesk` |
| `atari.md` | writing for the Atari 8-bit: the frame's cycles, display lists, DLIs, player-missile graphics, scrolling, the vertical blank, PAL and NTSC, POKEY, a whole program, and a cartridge (`.car`) |
| `apple2.md` | writing for the Apple II: memory around the hi-res pages, the frame's cycles, text, lo-res and hi-res, two pages, software sprites, ticks without an interrupt, the keyboard and the joystick, the speaker, overlays, and a whole program |
| `nes.md` | writing for the NES: the boards and their memory, no decimal mode, the frame's cycles, tiles and palettes, changing the screen in vblank, sprites, scrolling, a score that stays still (sprite 0), 60 and 50 Hz, the pads, the APU, and a whole program |
| `packages.md` | a machine that is not built in: installing and using a platform package, its variants, and writing one (`platform.json`) |

Running a program in a machine's emulator (VICE, Altirra, AppleWin, Mesen), debugging it there with
its labels, and taking a screenshot to check it are the `grousy-emulators` skill
(`../grousy-emulators/SKILL.md`), beside this one.

## 1. The tools

`grousy` is the compiler. In the Grousy repository it is `dotnet run --project src/Grousy.Cli --`; after
`dotnet build`, `src/Grousy.Cli/bin/Debug/net10.0/grousy` starts faster. In a release download, this
skill is in `skills/grousy/`: `grousy` is two folders above it, with `lib/` beside it. Elsewhere, ask the
user where the compiler is. The standard library is in `lib/` next to it.

| Command | What it does |
|---|---|
| `grousy --target c64 game.grousy` | compile: writes `game.prg`, `game.lst` (listing: every source line with its addresses, bytes and cycles), `game.vs` (VICE labels), `game.lines` (bytes and cycles per source line) and prints the memory report; a file with no project writes them next to it, a project's build into `build/<build name>/` beside `grousy.json` |
| `grousy grousy.json [build...]` | build the builds of a project file (all, or those named, or with `--target` those for that machine); `grousy game.grousy` builds the build of the nearest `grousy.json` whose main file it is, and `grousy run`, `--check` and `grousy bench` use it too. A build is `"name": { "target": "c64", "main": "game.grousy" }`, with `"memory"`, `"cartridge"` (the NES's board, or `{ "board": "standard" }` for a cartridge of the C64, `c64.md`, or the Atari, `atari.md`), `"variants"` (a package's forms of the machine, `packages.md`) and `"output"` (the files' name) when needed; `"target"`, `"main"`, `"output"` and `"warnings"` at the top of the file are defaults for every build, so `{ "main": "src/main.grousy", "output": "game", "builds": { "c64": { "target": "c64" }, "atari": { "target": "atari" } } }` writes `build/c64/game.prg` and `build/atari/game.xex` |
| `grousy --json --target c64 game.grousy` | the same, with the result and every error and warning as JSON: `file`, `line`, `column`, `severity`, `message`, `suggestion` |
| `grousy --check --target c64 game.grousy` | check only: the errors and warnings of the checks (names, types, constants, calls), with `--json` too, and no files written; faster than a build, but errors only a build finds (memory full, an overlay too big) are not reported |
| `grousy run --target c64 game.grousy` | compile and run in the built-in emulator until `main` returns; `--dump name` shows a variable, `--screen` the screen as text, `--profile` the cycles of each function and source line; `--set '$DC00=$7B'` writes a byte before the run |
| `grousy bench --target c64 a.grousy b.grousy` | run each version and compare bytes and cycles; `--fn f` measures one function (a module's function with its module: `--fn ship.move`); `--code '...'` measures statements as the body of `main`, after `--decl '...'` lines |

Work in this loop: write a small piece, compile, `grousy run` it with `--dump` to check the values,
and `grousy bench` two versions when speed matters. Quote `--code`, `--decl`, `--dump` and `--set` arguments
with single quotes: `$C000` in double quotes is a shell variable.

The emulator is a 6502 with plain RAM: there is no VIC-II, SID or CIA, so a hardware register reads
back what was last written and a wait for a raster line never ends. Input starts idle (the joystick
and keyboard read `$FF` at `$DC00` and `$DC01`, nothing pressed); `--set '$DC00=$FB'` holds the
joystick left. CHROUT, GETIN and PLOT work (printing goes to the screen at `$0400`),
and `c64.load` loads the program's own overlay files ("LEVEL1" is `level1.prg`); any other KERNAL call stops the run. Keep game logic in functions that take their inputs as
parameters, so that it can be run and measured (`sprite.md` shows how). Check the finished program
in VICE: `x64sc -autostart game.prg -moncommands game.vs` (`../grousy-emulators/vice.md`).

For the Atari, `grousy --target atari game.grousy` writes `game.xex` (a load segment per area and the
run address) and `game.lbl` (labels for Altirra, which loads them with `game.xex`) instead of `.prg`
and `.vs`. Its `grousy run` has plain RAM for ANTIC, GTIA, POKEY and PIA, and stand-ins for CIO's put
bytes on IOCB 0 (the screen editor, which is what `atari.put` and `atari.print` use), for reading the
build's own overlay files on IOCBs 1-7 (`io.load_xex` of `"D1:LEVEL1.XEX"` reads `level1.xex`; a name
Atari DOS cannot store, such as an overlay `level_1` or one over 8 characters, fails with `$A5`, so
keep Atari overlay names to 8 letters and digits; any other name fails with `$AA`; opening a file for writing stops the run) and for SETVBV; `--screen`
shows the text screen at SAVMSC (`$BC40`, 40 x 24, left margin 2). Display lists, DLIs and files
show in Altirra: `Altirra64.exe /hardware:800xl /kernel:default /memsize:64K /nobasic /run game.xex`,
with `/hdpathrw <folder>` for the `H:` device on a folder (`../grousy-emulators/altirra.md`). `atari.md` covers the hardware.

For the Apple II, `grousy --target apple2 game.grousy` writes `game.system` (a ProDOS system file: one
block that ProDOS loads and starts at `$2000`) and `game.sym` (AppleWin symbols). Literals without a
prefix are `apple2` codes: ASCII with the high bit set (`'A'` is `$C1`, `'\n'` is `$8D`), which COUT
prints and text screen memory shows as normal text; `$00`-`$3F` in screen memory are inverse. The default layout
puts the program at `$2000`, on hi-res page 1, so a program that draws hi-res graphics needs a
build in `grousy.json` whose `"memory"` keeps it off the pages it draws on (`"program": [ "$0800..=$1FFF",
"$6000..=$BEFF" ]`, see `apple2.md`); the startup code copies each area from the file to its place, and the
report says which. The file stays at `$2000` after that, so clear page 1 before drawing on it. Zero
page is `$50-$FF`, then `$00-$1F`. `grousy run` has stand-ins for COUT (`apple2.put` and
`apple2.print`), HOME, the MLI's CLOSE and QUIT (`apple2.exit()` ends the run), and for reading the
build's own overlay files (`io.load_bin` of `"LEVEL1.BIN"` reads `level1.bin`; a name ProDOS cannot
store fails with `$40`, a missing one with `$46`); an MLI call that writes (`io.save`) stops the run.
`--screen` shows text page 1 at `$0400` in the Apple II's row order. Hi-res, sound and files show in
AppleWin: put the file on a ProDOS boot disk with the `grousy-emulators` skill's `apple2-disk.ps1`
(a build's files are in `build/<build name>/`; overlays after it as `level1.bin@$6000`, the overlay area's first address, so the disk
gives each its load address as aux type) and boot it; in its debugger, `symuser load "..\path\game.sym"` (in quotes, relative to AppleWin's folder) loads
the labels (`../grousy-emulators/applewin.md`).
`apple2.md` covers the hardware.

For the NES, `grousy --target nes game.grousy` writes `build/game/game.nes` (an iNES cartridge image) and
`build/game/game.mlb` (Mesen labels, which Mesen loads with the image), in the folder of its build `game`. Every NES program is a cartridge, so its
build in `grousy.json` names the board and its mirroring: `"cartridge": { "board": "nrom", "options": [ "vertical" ] }`
(16 or 32 KB, chosen by the program's size; tiles in CHR ROM, declared in the build's map as
`"memory": { "chr": { "tiles": "$0000..=$1FFF" } }` and filled with `data font: [u8; _] @ tiles = ...` or
`@ tiles + $1000`; code may use only `addr(font)`, a PPU address, and `len(font)`), or the board `uxrom` with
`"banks": { "levels": "$8000..=$BFFF" }` (16 KB banks; `import level1 @ levels[0]` puts a module's code and data
in bank 0, modules with the same number share a bank, and `uxrom.select(n)` from `import uxrom`
shows bank n; the resident program is in the fixed bank at `$C000`, tiles are ordinary `data` that
`nes.ppu_copy` copies to CHR RAM). When the variables do not fit in the NES's RAM, use
the board `mmc1`: UxROM's layout, where a module may use 16,368 bytes of a bank, plus 8 KB of
RAM at `$6000-$7FFF`. The compiler fills `$0200-$07FF` first, then that RAM; each variable goes
whole in one of them, and all locals go together in one. Its `mmc1.select(n)` (`import mmc1`) is a
compile error where an interrupt handler reaches it: select banks in `main` only. Calls and data uses between two banks are errors; a bank
module's variables are in RAM, usable from anywhere. Code is in ROM and variables in `$0200-$07FF`, on `mmc1` also in `$6000-$7FFF`
(all of zero page is free); a variable's initial value is copied from ROM at startup. The NES has no
default encoding: text needs an `encoding` of the game's tiles and `default encoding` (or a prefix).
The program sets the NMI vector itself: `data nmi_vector: u16 @ $FFFA = addr(frame)`, with
`frame` an `interrupt fn` that calls `nes.vblank()` first (sprite DMA, frame count); `main` loops on
`nes.wait_frame()`. Turning rendering off is not enough for `main` to write PPU memory while that
handler runs: an NMI between the two writes of `nes.ppu_address` (`nes.ppu_copy`, `nes.ppu_fill` and
`nes.set_palette` start with it) breaks the address, since `nes.scroll` reads `$2002`. Write with the
NMI off, or call `nes.wait_frame()` (with the NMI on) just before and set every address well before
the next NMI, as `caves.grousy` does. If the handler sets the PPU address itself, keep the NMI off for
all of `main`'s `nes.ppu.value` reads and writes. `grousy run` models PPU memory and sprite memory (not pixels), the vblank flag
(cleared by a read of `$2002` or at the end of vblank, as on the NES), the NMI each frame, the UxROM
latch, MMC1's banks, mirroring and RAM, `brk` into the program's IRQ handler, and no buttons on the pads; `--screen` shows nametable
0, each tile as the character the program's default encoding gives it. Graphics show in Mesen, which
can save a screenshot after a number of frames with no window (`../grousy-emulators/mesen.md`). See `examples/nes/hello.grousy`, `examples/nes/scroll.grousy` (UxROM)
and `examples/nes/caves.grousy` (MMC1). `nes.md` covers the hardware.

The program never checks an array index, but `grousy run` does: an index outside its array, and an
`indexed match` value outside its patterns (which also stops the run), are printed with the source
line, and the exit code is 3 (2 when an `indexed match` value stopped the run). `grousy bench` prints
them too, and a variant with any fails. Pointer accesses and `asm` are not checked.

```grousy
// bad.grousy
var hits: [u8; 8]
var last: u8 = 9

fn main() {
    for i in 0..last {
        hits[i] = 1
    }
}
```

```console
$ grousy run --target c64 bad.grousy
Main returned: 227 cycles (131 in main)
...
Index check (the program has no check; the emulator found these):
  bad.grousy:7: Index 8 is outside 'hits', which has 8 elements
      hits[i] = 1
```

## 2. A first program

```grousy
// count.grousy
import c64
import text

data title = screen"SUM OF 1..100:"

var total: u16

fn main() {
    for i in 1..=100 {
        total += i as u16
    }
    text.put(c64.SCREEN, addr(title), len(title))
    text.dec16(c64.SCREEN + 15, total)
}
```

```console
$ grousy run --target c64 count.grousy --dump total --screen
Main returned: 3083 cycles (3067 in main)
A=$04 X=$00 Y=$03 SP=$FF PC=$0817
total $0002 u16 = 5050 ($13BA)
Screen ($0400, 40 x 25):
  |SUM OF 1..100: 5050                     |
...
```

- `import` loads a library module; its names are always used with the module name (`c64.SCREEN`).
  It also loads your own `name.grousy` from the importing file's folder. A program for several machines
  keeps each machine's modules in a subfolder named after the target (`c64/video.grousy`,
  `nes/video.grousy`): `import video` finds the target's one first, and files in `nes/` import as if
  they were in the folder above.
- `data` is read-only bytes in the program; `screen"..."` gives screen codes, for writing straight to
  screen memory. `addr(x)` is a pointer to `x`, `len(x)` its length.
- Globals without an initial value are zeroed at startup, except those at a fixed address
  (`var map: [u8; 256] @ $C000`), which hold what the memory held.
- `i as u16` widens: `total += i` with `i: u8` and `total: u16` also works (widening is automatic),
  but there is no automatic narrowing.

An error gives the file, line and column, what is wrong and how to fix it. One compile reports
every error it finds, sorted by file (the main file first), line and column, then their number,
so fix them all before compiling again (`--max-errors n` reports the first `n`). A name whose
declaration has an error adds no errors where it is used. Recursion, and the errors found when the program is
laid out (zero page full, an overlap), come one at a time, once there are no others. With `--json` each error is an entry in
`diagnostics`, the fix is a separate `suggestion`, and for an error inside a `const fn` or
generated code, `calledFrom` is the line that called it (`null` otherwise); `endLine` and `endColumn`
end the range the error covers (the column after its last character), and `code` names the kind of
message (`E0549`), the same for every error of that kind. `stage` is the part of the build that found it:
`syntax`, `check`, `compile-time`, `layout` (no free register, or it does not fit in memory), `platform` (a rule
of the machine or the board) or `write` (a rule of the program file). `--check` does not find `layout` and
`write` messages, nor some of the `platform` ones (a wrong vector on a cartridge), so build before you call a program done.
Two stages are not about the program: `command` (such as a wrong option or a missing file) and `project`
(a mistake in `grousy.json` or `platform.json`):

```grousy error
// broken.grousy
var total: u16
var small: u8

fn main() {
    small = total
    total = true
}
```

```text
broken.grousy:6:13: error: Expected u8, found u16. Convert with 'as u8'
broken.grousy:7:13: error: Expected u16, found bool. Write 1 for true, 0 for false
2 errors
```

```console
$ grousy --target c64 --json broken.grousy
{
  "ok": false,
  "files": [],
  "report": [],
  "diagnostics": [
    {
      "file": "broken.grousy",
      "line": 6,
      "column": 13,
      "severity": "error",
      "message": "Expected u8, found u16.",
      "suggestion": "Convert with 'as u8'",
      "calledFrom": null,
      "endLine": 6,
      "endColumn": 18,
      "code": "E0549",
      "stage": "check"
    },
    {
      "file": "broken.grousy",
      "line": 7,
      "column": 13,
      "severity": "error",
      "message": "Expected u16, found bool.",
      "suggestion": "Write 1 for true, 0 for false",
      "calledFrom": null,
      "endLine": 7,
      "endColumn": 17,
      "code": "E0551",
      "stage": "check"
    }
  ]
}
```

Warnings are for code that does nothing; they never stop the build:

```grousy warning
// tidy.grousy
import text

var score: u8

fn old_draw() { }

fn main() {
    var temp: u8 = 0
    for i in 0..3 { score += 1 }
    return
    score = 0
}
```

```text
tidy.grousy:2:8: warning: 'text' is imported but not used. Remove the import
tidy.grousy:6:4: warning: 'old_draw' is never used. Remove it, or start its name with '_' to keep it
tidy.grousy:9:9: warning: 'temp' is never used. Remove it, or start its name with '_' to keep it
tidy.grousy:10:9: warning: 'i' is never used. Write '_' as the loop variable
tidy.grousy:12:5: warning: This statement is never reached, since the 'return' on line 11 ends the function. Remove it
5 warnings
...
```

- **Unused local**: a local, `const` or `for` variable that is never read. One that is only
  written (`x = 1`, `x += 1`, `buf[i] = 0`) counts as unused.
- **Unused declaration**: a function, global, constant, `data`, struct or `const fn` of the main
  file, or a `private` one of a module, named nowhere in the program (Grousy code or assembly). A
  use inside an unused function counts, so removing one function can bring a warning for what only
  it used. `main`, exports, globals at a fixed address (`@ $D020`, `@ zp`), parameters, fields and
  public module declarations are never warned, nor is anything in the library.
- **Unused import**: a file imports a module and names nothing of it. An import that sets module
  parameters (`import sprites(COUNT = 40)`) is not warned, nor is one that places a module in an
  overlay or a bank (`import level1 @ levels`), even when only other modules use it or nothing does, nor one of a
  module with `data` placed by `@`, which is in the program though nothing names it (tiles in the NES's `chr` area).
- **A register in `saves` that the handler never changes** (`language.md` section 11). The build finds it, so `--check` does
  not show it. There is no warning for the opposite, a register that is changed and not listed.
- **Unreachable statement**: one after `return`, `break`, `continue`, a `while true` with no `break`
  of its own, or an `if`/`else` (a `match` with `_`) none of whose branches finishes. Conditions are
  not evaluated: `if DEBUG { return }` finishes, and so does an `asm` block. One warning per block.

A name starting with `_` (`var _spare: u8`, `fn _dump()`) is kept on purpose and never warned. Warnings
come only when there are no check errors, listed by place with any later error ("1 error, 2
warnings"); `--max-errors` counts errors only. With `--json` a warning has `"severity": "warning"`,
and `ok` stays true. `--no-warnings` turns them off, `--warnings-as-errors` makes each an error that
stops the build. `grousy run` reports them; `grousy bench` does not.

The report printed after a compile also lists the functions with memory reachable from two roots,
with their roots: information, not a warning (see "A function reached from `main` and from an
interrupt handler" in section 3).

Where the cycles go: `--profile` lists each function, and each source line with its bytes, the
cycles of its instructions once each (`+` when a branch or page crossing can add more), how often it
ran and the cycles it took in the run. The same table without the run counts is in `count.lines`.

```console
$ grousy run --target c64 count.grousy --profile
Main returned: 3083 cycles (3067 in main)
A=$04 X=$00 Y=$03 SP=$FF PC=$0817
Functions (cycles include the functions they call):
  main                            1 calls       3067 cycles
  text.dec16                      1 calls        659 cycles
  text.put                        1 calls        278 cycles
; Per source line: bytes, the cycles of its instructions once each (+: a branch or page crossing adds more), how often its first instruction ran, and the cycles they took in the run.
; file          line bytes  cycles     runs run cycles  addresses                source
  count.grousy    10     7      8+        1        701  $081A-$081B $0826-$082A  for i in 1..=100 {
  count.grousy    11    10     17+      100       1376  $081C-$0825              total += i as u16
  count.grousy    13    23      31        1         31  $082B-$0841              text.put(c64.SCREEN, addr(title), len(title))
  count.grousy    14    16      22        1         22  $0842-$0851              text.dec16(c64.SCREEN + 15, total)
  text.grousy     13     1       6        1          6  $08B3                    fn put(dst: ptr u8, src: ptr u8, n: u8) {
...
                   -    13      19        1         16  $080D-$0819              (startup)
; total 3083 cycles
```

## 3. Rules you would not guess

- **No runtime `*`, `/` or `%`.** They work only on constants (`const SIZE = 40 * 25`). At runtime
  write shifts and adds (`(w << 5) + (w << 3)` is `w * 40`), use a table, or call `math.mul8`,
  `math.div8`, `math.mul16`, `math.div16`. Shifts take a constant count. Masking: `x & 7` for "mod 8".
- **No recursion**, ever: a cycle in the call graph is an error. Use an array as an explicit stack.
- **Every variable has a fixed address.** There are no stack frames: functions that never run at the
  same time share memory. So a local (other than an array) needs an initial value, and a function's
  parameters cannot be read from outside it.
- **Arrays have at most 256 elements and `u8` indexes**, compiled to `lda a,x`. Longer byte buffers
  exist but are reached through a pointer. An array of `u16` is stored as two tables (low and high
  bytes); an array of structs as one table per field. The program never checks an index; `grousy run`
  reports one outside its array.
- **All arithmetic wraps, with no promotion:** `u8 + u8` is a `u8`. `u8` with `u16` widens. Narrowing
  is `as` (`big as u8` keeps the low byte). Mixing signed and unsigned is an error: cast one side.
- **No `*p`:** read through a pointer with `p[0]` or `p[i]` (compiled to `lda (p),y`); a pointer to a
  struct reads fields with `p.field`. `p + 1` is the next byte. Any pointer converts to any other with
  `as`.
- **Structs are never copied, passed, returned or compared.** Pass a pointer or an index.
- **`using` puts a value in a register or flag:** `fn plot(x: u8 using X)`, `for i in 0..8 using Y`,
  `-> bool using carry`. A plain parameter is fixed memory the caller stores into.
- **A function reached from `main` and from an interrupt handler** (two roots) compiles, with one
  frame for both: if the interrupt lands while main is inside it, main's call goes on with the
  handler's values. Call it in main with interrupts off, make it an `inline fn`, give it no memory
  of its own, or write a second one for the handler. The report lists such functions under
  "Functions with memory reachable from two roots". A global used by both becomes volatile. A
  module's `private` variable used from both is an error: `math.mul8`'s work bytes and `random`'s
  state are private, so a handler cannot call them while main does.
- **Inside `for ... using X`, only functions that keep X may be called** (`keeps X`); likewise Y.
  A function with a body says so after its return type, `fn hits(o: u8) -> bool keeps Y { ... }`, and
  the compiler checks it (the body indexes with X; `p[i]`, or a call to a function without `keeps Y`,
  is an error there). `keeps X` also lets a caller hold its own parameter `using X` through the call
  (`costs.md`, section 7). On an `asm fn` it is a promise, as on a KERNAL routine. Such a function can take
  the loop variable itself in that register (`fn hits(s: u8 using Y) -> bool keeps Y`, called as
  `hits(s)` in a `using Y` loop): the call loads nothing. Any other argument there is an error.
- **A `bool` can live in a flag.** `-> bool using carry` returns in the carry; an `inline asm fn`
  with a flag result tests a flag its instructions set, with no call. After compiled code the flags
  are unspecified: `cpu.carry()` and friends are only for right after an `asm` block.
- **`match` is a chain of compares; `indexed match` is a jump table that does not check its value.**
  An `indexed match` must list every value that can occur (or mask it: `indexed match op & 3`).
- **Memory is ordinary unless it is volatile.** I/O registers are volatile by themselves; RAM that
  something else changes needs `volatile var`. The optimizer may keep ordinary memory in registers.
- **Only what is reached is compiled.** An `if` on a constant compiles only the branch taken, and an
  unused import costs nothing.
- Statements end at a newline (`;` is optional). Comments are `//` and `/* */`. Inside `asm` blocks
  `;` is an error, not a comment.

## 4. Writing it well

- Read `costs.md` before writing code that runs every frame: arrays before pointers, store a result
  before testing it, leave loops with `break`, `inline fn` for small functions in hot loops, `using`
  only where the body needs the register.
- Look at the listing (`.lst`) or the `.lines` table to see what a line costs; `grousy run --profile`
  shows where the cycles go.
- When a rule in `costs.md` matters for your code, measure it with `grousy bench` on your code: the
  rules describe this compiler, and the optimizer changes.
- Use `asm` only where Grousy cannot say what you need (a flag test, a cycle-exact raster routine, a
  KERNAL call with an unusual interface), or where `grousy bench` shows the Grousy version is too slow.
  `language.md` section 10 has the rules.
- Write `inline` on a function with one caller, or on a very small one: the compiler never does it on its own. It
  saves the `jsr` and `rts`, and often the store and load of the arguments. An `inline fn` given `addr(x)` uses `x`
  itself, with no pointer (`language.md` section 8).
- Copy a computed pointer to a local (`var p: ptr u8 = w as ptr u8`) before a loop. A cast in place,
  `(w as ptr u8)[i]`, copies the address to zero page again on each use.
