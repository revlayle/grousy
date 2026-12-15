# Sieve of Eratosthenes

One of V1's programs written for the test suite (roadmap V1, batch 6), built for all four machines. Written
for this repository from the `grousy` skill; no license check is needed. MIT-licensed, as the repository.

The sieve of Eratosthenes for the numbers below 4096, odd numbers only: a bit per odd number in
`composite` (256 bytes; bit k stands for 2k + 1). `mark()` crosses out the odd multiples of each odd
prime below 64 from its square (the square from `math.mul8`); `collect()` counts the primes (2
included), notes the largest and keeps the first 36. The screen shows the count (564), the largest
(4093) and the first 36 primes.

## Files

- `src/sieve.grousy`: the logic, the same on every machine.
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
grousy --target c64 src/main.grousy            # build/c64/sieve.prg: x64sc -autostart build/c64/sieve.prg
grousy --target atari src/main.grousy          # build/atari/sieve.xex: Altirra64 /hardware:800 /memsize:48K build/atari/sieve.xex
grousy --target apple2 src/main.grousy         # build/apple2/sieve.system: on a ProDOS disk (.claude/skills/grousy-emulators/scripts/apple2-disk.ps1)
grousy --target nes src/nes/main.grousy        # build/nes/sieve.nes: Mesen build/nes/sieve.nes
grousy run grousy.json --screen                # the default build, c64
```

When `main` returns, the program stops in an endless loop with the result on the screen.

## Known result

Memory after `main` returns, in the test suite's emulator (`ValidationTests.Suite.cs`), the same on all four
machines: `sieve.composite` (every bit), `sieve.count`, `sieve.largest` and `sieve.first`, against a sieve in C#. With `GROUSY_REAL=1` a screenshot on each machine's emulator is compared with the one in
`expected/` (VICE; Altirra, an 800 with 48 KB, PAL; AppleWin, an enhanced IIe; Mesen).

## Bytes and cycles of the logic

The code of `sieve.grousy`, from the `.lines` table (the same on every machine), and the cycles of `sieve.run()`
in `grousy run --profile`, which include the library calls; the whole run to the end of `main` for comparison.
Data: the bit table `BIT` (8 bytes); variables: `composite` 256, `first` 72, `count` and `largest` 4. The cycles differ between the machines only where a table crosses a page and in the library
routines. Measured on 2026-12-02 with the batch's first commit, and again after V1 fixes 3 (the numbers below; `gaps.md` has those before).

| Machine | Code bytes | Cycles of the logic | Cycles to the end of `main` |
|---|---|---|---|
| C64 | 225 | 278,527 | 338,556 |
| Atari | 225 | 277,984 | 310,159 |
| Apple II | 225 | 281,486 | 311,504 |
| NES | 225 | 281,486 | 386,182 |
