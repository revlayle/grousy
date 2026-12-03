# CRC-16

One of V1's programs written for the test suite (roadmap V1, batch 6), built for all four machines. Written
for this repository from the `tern` skill; no license check is needed. MIT-licensed, as the repository.

CRC-16/CCITT-FALSE (polynomial `$1021`, starting value `$FFFF`, not reflected) of the 9 bytes
"123456789" (its check value is `$29B1`) and of the 256 bytes 0-255, each worked out two ways: a bit
at a time (`bits()`) and a byte at a time (`table()`) with a table of 256 entries made at compile time
by a `const fn`. The bytes "123456789" are a list of numbers, not text, so every machine checks the
same bytes (the Apple II's text has the high bit set). The screen shows the four CRCs and whether the
two ways agree.

## Files

- `src/crc.tern`: the logic, the same on every machine.
- `src/program.tern`: runs the logic and shows its result through `show`, the same on every machine.
- `src/main.tern`: the main file for the C64, the Atari and the Apple II (the default memory layout).
- `src/c64/show.tern`, `src/atari/show.tern`, `src/apple2/show.tern`, `src/nes/show.tern`: each machine's front
  end: clear the screen, write text and numbers at a row and column, show the result. The text is in each
  machine's default encoding; the C64's and the Atari's `put()` turn it into screen codes.
- `src/nes/main.tern`: the NES's main file: the board (NROM, the font in CHR ROM) and the font's encoding, which
  gives each character its tile (the C64's screen codes, the codes the `text` module writes digits with on the NES).
- `expected/`: the screenshots on each machine's emulator (`TERN_REAL=1`).
- `gaps.md`: where the compiler, the language or the skill fell short.

The front ends are the same in all five programs of the batch, since a module cannot be imported from another
program's folder.

## Building and running

```
tern --target c64 src/main.tern            # main.prg: x64sc -autostart src/main.prg
tern --target atari src/main.tern          # main.xex: Altirra64 /hardware:800 /memsize:48K src/main.xex
tern --target apple2 src/main.tern         # main.system: on a ProDOS disk (tests/tools/apple2-disk.ps1)
tern --target nes src/nes/main.tern        # main.nes: Mesen src/nes/main.nes
tern run --target c64 src/main.tern --screen
```

When `main` returns, the program stops in an endless loop with the result on the screen.

## Known result

Memory after `main` returns, in the test suite's emulator (`ValidationTests.Suite.cs`), the same on all four
machines: the four CRCs: `$29B1` for "123456789" both ways, and what C# gives for the bytes 0-255. With `TERN_REAL=1` a screenshot on each machine's emulator is compared with the one in
`expected/` (VICE; Altirra, an 800 with 48 KB, PAL; AppleWin, an enhanced IIe; Mesen).

## Bytes and cycles of the logic

The code of `crc.tern`, from the `.lines` table (the same on every machine), and the cycles of `crc.run()`
in `tern run --profile`, which include the library calls; the whole run to the end of `main` for comparison.
Data: `TABLE` (512 bytes, made at compile time) and `CHECK` (9); variables: `bytes` 256, the four results 8. The cycles differ between the machines only where a table crosses a page and in the library
routines. Measured on 2026-12-02 with the batch's first commit, and again after V1 fixes 3 (the numbers below; `gaps.md` has those before).

| Machine | Code bytes | Cycles of the logic | Cycles to the end of `main` |
|---|---|---|---|
| C64 | 255 | 100,606 | 136,273 |
| Atari | 255 | 100,522 | 108,171 |
| Apple II | 255 | 100,534 | 106,325 |
| NES | 255 | 100,936 | 179,263 |

Of `crc.run()`'s cycles, `crc.bits` takes 77,598 on every machine for its 265 bytes (about 293 a
byte) and `crc.table` 19,761-20,201 (about 75 a byte).
