# 5. Standard library

[Guide index](README.md) · previous: [4. Compile-time code](04-compile-time.md) · next: [6. Commodore 64](06-c64.md)

The standard library is ordinary Grousy and assembly, in `lib/` next to the compiler. You import it in the same way as your own modules. It gets no special treatment, so you can read it, copy it and change it. This chapter tells about the modules that work on every target. Each machine's own modules are in its platform package (`platforms/c64/`) and in its chapter ([C64](06-c64.md), [Atari](07-atari.md), [Apple II](08-apple2.md), [NES](09-nes.md)). Spec section 10.1 gives every signature, with costs.

Two rules apply to the whole library:

- **Strings and blocks are a pointer and a length**: `text.put(dst, addr(s), len(s))`. There are no zero-terminated variants.
- **Larger values go in as pointers, and the result goes into the first operand**, as in assembly. `wide.add32(addr(score), addr(bonus))` is `score += bonus`.

## 5.1 Overview

| Module | What it has |
|---|---|
| `math` | `mul8`, `mul8_fast` (table based), `mul16`, `div8`, `div16` (remainders in `math.remainder8/16`), variable shifts, signed `muls8`/`divs8`, `abs8`/`abs16`, inline `min8`/`max8`/`clamp8` (and signed), `sin8`/`cos8` |
| `mem` | `copy`, `copy_back`, `fill` |
| `text` | `put`, decimal (`dec8`, `dec16`, signed, fixed width with leading zeros), hex, `equal`, `find` |
| `wide` | 24- and 32-bit unsigned numbers (`U24`, `U32`): add, subtract, compare, multiply, divide, decimal and hex output |
| `bcd` | Packed decimal counters of any length, for scores: add, subtract, compare, digits |
| `float` | 4-byte floating point (`F32`): add, subtract, multiply, divide, compare, conversions, rounding, decimal text, and `float.of` for constants |
| `random` | 8- and 16-bit xorshift, `below(n)`, and `at(series, n)`: the random number of a position |
| `cpu` | `carry()`, `zero()`, `negative()`, `overflow()`: the flags that an `asm` block left, at no cost ([2.8](02-language.md#28-flags-as-values)) |

## 5.2 `math`

Multiply, divide and variable shifts are loops, so they are calls, never operators. `mul8_fast` uses 1 KB of quarter-square tables (only when you call it), and is much faster than `mul8`. Division leaves the remainder in `math.remainder8` or `math.remainder16`. The caller must read it directly after the division. Division by zero gives an unspecified result. `min8`, `max8`, `clamp8` and their signed forms are `inline asm fn`s with no `jsr`. `sin8(x)` and `cos8(x)` take 256 steps for each circle and give -127 to 127.

To multiply or divide by a constant, you do not need a call. Write shifts and adds ([11.7](11-fast.md#117-multiplying-by-a-constant)).

## 5.3 `mem` and `text`

`mem.copy` copies forward. It copies overlapping blocks only when the destination is below the source. `mem.copy_back` copies the last byte first. `mem.fill` fills a block. Counts are `u16`.

`text` writes numbers and text into memory:

- `put` copies text (`text.put(c64.SCREEN, addr(title), len(title))`).
- `dec8` and `dec16` write a number without leading zeros, and return its length.
- `dec8z` and `dec16z` write a fixed width with leading zeros.
- `dec8s` and `dec16s` write signed numbers.
- `hex8` and `hex16` write hex digits.

Digits are in the codes that the platform prints: screen codes on the C64 (the same as PETSCII for `0`-`9`), ATASCII on the Atari, and `apple2` codes on the Apple II. On the Atari, a program can ask for screen codes instead ([7.3](07-atari.md#73-display-lists)). Decimal output uses repeated subtraction, not division.

## 5.4 `wide`

`struct U32 { lo: u16, hi: u16 }` and `struct U24 { lo: u16, hi: u8 }` are little endian. Each function exists for both widths (`add24`, `add32`, ...).

```
import wide

var score: wide.U32
var bonus: wide.U32
var digits: [u8; 10]
var n: u8

fn main() {
    wide.set32(addr(score), 60000)
    wide.set32(addr(bonus), 50000)
    wide.add32(addr(score), addr(bonus))          // score = 110000
    n = wide.dec32(addr(digits), addr(score))     // "110000", n = 6
}
```

**Inline forms.** `inc24_fast`, `inc32_fast` and `add32_fast` do the same work as `inc24`, `inc32` and `add32`, but the compiler copies them into the caller. Use them in a hot loop, for a variable whose address is known at compile time: `wide.add32_fast(addr(score), addr(bonus))`. This table gives the cost of one use, with the arguments. The increments have no carry into the second byte:

| Function | The call | `_fast`, in zero page | `_fast`, other memory |
|---|---|---|---|
| `inc24` | 8 bytes, 36 cycles | 17 bytes, 20 cycles | 22 bytes, 22 cycles |
| `inc32` | 8 bytes, 36 cycles | 21 bytes, 20 cycles | 27 bytes, 22 cycles |
| `add32` | 16 bytes, 123 cycles | 26 bytes, 44 cycles | 38 bytes, 56 cycles |

The figures include the `rts` of a function that does only this.

- **The two numbers of `add32_fast` must be different variables.** `wide.add32_fast(addr(a), addr(a))` loses the carry between the two halves. To double a number, use `add32`.
- **With a pointer known only at runtime, the `_fast` functions work, but they save little or nothing.** Use the usual functions there.

Decimal output converts to BCD and costs thousands of cycles. Convert only when the value changes. For a score that the program only shows, use `bcd`.

## 5.5 `bcd`

`bcd` has packed decimal counters of `n` bytes, with two digits in each byte and the low byte first. `bcd.add_byte(addr(points), 3, $25)` adds 25 to a 6-digit counter, and `bcd.digits` writes all its digits. Values wrap at 10^(2n).

`add`, `sub`, `add_byte`, `sub_byte`, `inc` and `dec` return true when the counter wrapped. That is, an add carried out of the top byte, or a subtraction went below 0. Thus a score that stops at its largest value tests the result, and does not compare after the operation: `if bcd.add(addr(points), addr(gain), 3) { ... }`. A caller that does not need the result ignores it.

On the C64, the Atari and the Apple II, the routines use decimal mode and always leave it off. Your own code does not need `sed`. Grousy's operators can give wrong results after it ([10.21](10-behavior.md#1021-grousys-operators-are-binary-also-after-sed)). The NES's CPU has no decimal mode, so the NES has its own `bcd`, which uses tables. It has the same functions and results. One table changes each byte from packed decimal to binary. The routine adds or subtracts in binary, and a second table changes the byte back. The two tables take 355 bytes of ROM. Only a NES program that uses `bcd` pays for them. `wide`'s decimal output and `float.dec` double through `bcd.double_add`, so they also work on all four machines.

Cycles with `jsr`/`rts` for a 3-byte counter, from best to worst over edge values:

| Routine | C64 | NES |
|---|---|---|
| `bcd.add` | 88 | 176-180 |
| `bcd.sub` | 94 | 187-194 |
| `bcd.add_byte` | 76 | 60-146 |
| `bcd.sub_byte` | 88 | 64-149 |
| `bcd.inc` | 79 | 45-130 |
| `bcd.dec` | 85 | 47-127 |
| `bcd.double_add` | 106 | 147-153 |
| `wide.dec24` | 4,275-4,379 | 5,594-5,717 |
| `wide.dec32` | 6,541-6,717 | 8,748-8,947 |
| `float.dec`, values below 65536 | up to 8,574 | up to 9,914 |

On the NES, it is even more important to keep a score in `bcd`. An add to a 3-byte counter takes about twice the C64's cycles, and a conversion takes thousands.

## 5.6 `float`

`struct F32 { bytes: [u8; 4] }` has about 7 significant digits, from about 2.9e-39 to 1.7e38. Its format suits the 6502 (as Microsoft BASIC's format does). There is no NaN or infinity. A result that is too large becomes the largest value and sets `float.overflow`. The flag stays set until the program clears it.

```
import float

var v: float.F32 = float.F32 { bytes = float.of(1.5) }
var g: float.F32 = float.F32 { bytes = float.of(9.81) }
var whole: i16

fn main() {
    float.mul(addr(v), addr(g))                   // v = 14.715
    whole = float.round_i16(addr(v))              // 15
}
```

`float.of` is a `const fn`. It calculates the four bytes of a constant at compile time. `float.dec(dst, p, decimals)` writes a value as text. With all routines in use, the library is about 2,450 bytes. A program pays only for the routines that it calls. The library's work bytes are private. Thus use it from main or from one interrupt handler, not from both. `examples/c64/floats.grousy` shows more.

## 5.7 `random`

`random.seed(v)` sets the state. `next8()` gives 1-255 (period 255). `next16()` gives a 16-bit value (period 65535). `below(n)` gives a value from 0 to `n - 1` (not exactly uniform). The state is private, so main and a handler cannot both use it. A handler that needs random numbers uses its own generator.

`random.at(series, n)` gives the random number of a position. It keeps no state: the same two values always give the same result, in any order of calls. It does not change the sequence of `next8()` and `next16()`. Use it for a level that the program makes while it scrolls. A row is then the same when the player goes back to it.

```
import random

const LEVEL = 7                 // the series: another number gives another level
const COLUMNS = 8
var tiles: [u8; COLUMNS]

fn make_row(row: u16) {
    for i in 0..COLUMNS {
        tiles[i] = random.at(LEVEL, row << 3 | i as u16).lo & 3
    }
}

fn main() {
    make_row(100)
    make_row(99)
    make_row(100)               // the same eight tiles as the first time
}
```

- `series` and `n` can be any `u16`. The result is 0 to 65535, and both of its bytes are good random bytes.
- For several values in a row, put a counter in the low bits of `n`, as the example does.
- `random.at(0, 0)` is 0. All other positions of series 0 are as good as those of any other series.
- A call takes 132 cycles when its parameters are in zero page. The routine is 77 bytes.
- The formula does not change in later versions of Grousy. Thus a level stays the same.
- Main and a handler can both call it only if main turns interrupts off for the call. The two calls use the same memory for the parameters ([10.8](10-behavior.md#108-a-function-called-from-main-and-a-handler)).

## 5.8 `cpu`

`cpu.carry()`, `cpu.zero()`, `cpu.negative()` and `cpu.overflow()` are `inline asm fn`s with empty bodies. `if cpu.carry()` directly after an `asm` block is only `bcc`. They are defined only directly after an `asm` block ([10.3](10-behavior.md#103-flags-after-an-asm-block)).
