# Shell sort

One of V1's programs written for the test suite (roadmap V1, batch 6), built for all four machines. Written
for this repository from the `grousy` skill; no license check is needed. MIT-licensed, as the repository.

A shell sort of 256 16-bit numbers (Ciura's gaps 132, 57, 23, 10, 4, 1) from a 16-bit xorshift
generator (shifts 7, 9, 8; seed `$ACE1`). `check()` adds the numbers up again and checks the order.
The screen shows the sums before and after, the number of moves, whether the numbers are in order and
the first and last 12 numbers in hex.

## Files

- `src/sort.grousy`: the logic, the same on every machine.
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
grousy --target c64 src/main.grousy            # build/c64/sort.prg: x64sc -autostart build/c64/sort.prg
grousy --target atari src/main.grousy          # build/atari/sort.xex: Altirra64 /hardware:800 /memsize:48K build/atari/sort.xex
grousy --target apple2 src/main.grousy         # build/apple2/sort.system: on a ProDOS disk (.claude/skills/grousy-emulators/scripts/apple2-disk.ps1)
grousy --target nes src/nes/main.grousy        # build/nes/sort.nes: Mesen build/nes/sort.nes
grousy run grousy.json --screen                # the default build, c64
```

When `main` returns, the program stops in an endless loop with the result on the screen.

## Known result

Memory after `main` returns, in the test suite's emulator (`ValidationTests.Suite.cs`), the same on all four
machines: `sort.values` (all 256), the two sums, `sort.moves` and `sort.in_order`, against the same generator and sort in C#. With `GROUSY_REAL=1` a screenshot on each machine's emulator is compared with the one in
`expected/` (VICE; Altirra, an 800 with 48 KB, PAL; AppleWin, an enhanced IIe; Mesen).

## Bytes and cycles of the logic

The code of `sort.grousy`, from the `.lines` table (the same on every machine), and the cycles of `sort.run()`
in `grousy run --profile`, which include the library calls; the whole run to the end of `main` for comparison.
Data: the gaps `GAPS` (6 bytes); variables: `values` 512 (two tables of 256), the sums, the moves and the flag 7. The cycles differ between the machines only where a table crosses a page and in the library
routines. Measured on 2026-12-02 with the batch's first commit, and again after V1 fixes 3 (the numbers below; `gaps.md` has those before).

| Machine | Code bytes | Cycles of the logic | Cycles to the end of `main` |
|---|---|---|---|
| C64 | 258 | 256,486 | 304,606 |
| Atari | 258 | 257,674 | 278,017 |
| Apple II | 258 | 252,958 | 270,630 |
| NES | 258 | 252,704 | 342,458 |
