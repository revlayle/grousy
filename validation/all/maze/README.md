# Maze

One of V1's programs written for the test suite (roadmap V1, batch 6), built for all four machines. Written
for this repository from the `grousy` skill; no license check is needed. MIT-licensed, as the repository.

A maze of 15 x 10 cells made by a depth-first search from the top left cell, with an explicit
stack of cells (no recursion) and a 16-bit xorshift generator (seed `$1D2C`): at each step one of the
unvisited neighbours (in the order north, south, west, east) is chosen from the generator's low two
bits, less their count until it is below it. Each cell's walls are 4 bits. The screen shows the maze
as 31 x 21 characters, the number of dead ends and the most cells the stack held.

## Files

- `src/maze.grousy`: the logic, the same on every machine.
- `src/program.grousy`: runs the logic and shows its result through `show`, the same on every machine.
- `src/main.grousy`: the main file for the C64, the Atari and the Apple II (the default memory layout).
- `src/c64/show.grousy`, `src/atari/show.grousy`, `src/apple2/show.grousy`, `src/nes/show.grousy`: each machine's front
  end: clear the screen, write text and numbers at a row and column, show the result. The text is in each
  machine's default encoding; the C64's and the Atari's `put()` turn it into screen codes.
- `src/nes/main.grousy`: the NES's main file: the board (NROM, the font in CHR ROM) and the font's encoding, which
  gives each character its tile (the C64's screen codes, the codes the `text` module writes digits with on the NES).
- `expected/`: the screenshots on each machine's emulator (`GROUSY_REAL=1`).
- `gaps.md`: where the compiler, the language or the skill fell short.

The front ends are the same in all five programs of the batch, since a module cannot be imported from another
program's folder.

## Building and running

```
grousy grousy.json                             # the four builds of grousy.json
grousy --target c64 src/main.grousy            # build/c64/maze.prg: x64sc -autostart build/c64/maze.prg
grousy --target atari src/main.grousy          # build/atari/maze.xex: Altirra64 /hardware:800 /memsize:48K build/atari/maze.xex
grousy --target apple2 src/main.grousy         # build/apple2/maze.system: on a ProDOS disk (.claude/skills/grousy-emulators/scripts/apple2-disk.ps1)
grousy --target nes src/nes/main.grousy        # build/nes/maze.nes: Mesen build/nes/maze.nes
grousy run grousy.json --screen                # the default build, c64
```

When `main` returns, the program stops in an endless loop with the result on the screen.

## Known result

Memory after `main` returns, in the test suite's emulator (`ValidationTests.Suite.cs`), the same on all four
machines: `maze.walls` (all 150 cells), `maze.dead_ends`, `maze.deepest` and an empty stack, against the same search in C#. With `GROUSY_REAL=1` a screenshot on each machine's emulator is compared with the one in
`expected/` (VICE; Altirra, an 800 with 48 KB, PAL; AppleWin, an enhanced IIe; Mesen).

## Bytes and cycles of the logic

The code of `maze.grousy`, from the `.lines` table (the same on every machine), and the cycles of `maze.run()`
in `grousy run --profile`, which include the library calls; the whole run to the end of `main` for comparison.
Data: the column table `COLUMN` (150 bytes, made at compile time); variables: `walls` and `stack` 300, the choices 8, the rest 6. The cycles differ between the machines only where a table crosses a page and in the library
routines. Measured on 2026-12-02 with the batch's first commit, and again after V1 fixes 3 (the numbers below; `gaps.md` has those before).

| Machine | Code bytes | Cycles of the logic | Cycles to the end of `main` |
|---|---|---|---|
| C64 | 380 | 120,420 | 194,842 |
| Atari | 380 | 120,918 | 169,133 |
| Apple II | 380 | 120,934 | 162,579 |
| NES | 380 | 120,750 | 233,740 |
