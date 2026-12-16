# Life

One of V1's programs written for the test suite (roadmap V1, batch 6), built for all four machines. Written
for this repository from the `grousy` skill; no license check is needed. MIT-licensed, as the repository.

Conway's Life on a 32 x 16 grid whose edges wrap around, a byte per cell, from a glider, an
R-pentomino and a blinker. It runs 64 generations, each drawn as it is worked out with the generation
and the number of live cells, then stops. The roadmap says "after a set number of frames"; here it is a
set number of generations, so that the result is the same on every machine whatever its speed. On the
NES rendering is off until the end, so the screen shows only the last generation.

## Files

- `src/life.grousy`: the logic, the same on every machine.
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
grousy --target c64 src/main.grousy            # build/c64/life.prg: x64sc -autostart build/c64/life.prg
grousy --target atari src/main.grousy          # build/atari/life.xex: Altirra64 /hardware:800 /memsize:48K build/atari/life.xex
grousy --target apple2 src/main.grousy         # build/apple2/life.system: on a ProDOS disk (.claude/skills/grousy-emulators/scripts/apple2-disk.ps1)
grousy --target nes src/nes/main.grousy        # build/nes/life.nes: Mesen build/nes/life.nes
grousy run grousy.json --screen                # the default build, c64
```

When `main` returns, the program stops in an endless loop with the result on the screen.

## Known result

Memory after `main` returns, in the test suite's emulator (`ValidationTests.Suite.cs`), the same on all four
machines: `life.cells` (all 512), `life.generation` (64) and `life.population`, against 64 generations in C#. With `GROUSY_REAL=1` a screenshot on each machine's emulator is compared with the one in
`expected/` (VICE; Altirra, an 800 with 48 KB, PAL; AppleWin, an enhanced IIe; Mesen).

## Bytes and cycles of the logic

The code of `life.grousy`, from the `.lines` table (the same on every machine), and the cycles of `life.start()` and the 64 calls of `life.step()` (with `count()` and the copy)
in `grousy run --profile`, which include the library calls; the whole run to the end of `main` for comparison.
Data: the start pattern `START` (26 bytes); variables: `cells` and `next` 1024, the generation and the population 3. The cycles differ between the machines only where a table crosses a page and in the library
routines. Measured on 2026-12-02 with the batch's first commit, and again after V1 fixes 3 (the numbers below; `gaps.md` has those before).

| Machine | Code bytes | Cycles of the logic | Cycles to the end of `main` |
|---|---|---|---|
| C64 | 367 | 6,676,168 | 8,726,333 |
| Atari | 367 | 6,707,257 | 8,831,079 |
| Apple II | 367 | 6,671,948 | 8,531,067 |
| NES | 367 | 6,649,907 | 8,616,550 |
