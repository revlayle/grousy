# 11. Writing fast Grousy

[Guide index](README.md) · previous: [10. How Grousy programs behave](10-behavior.md) · next: [12. Running and measuring](12-run-and-bench.md)

Each rule here was measured with `grousy bench` ([11.11](#1111-measuring)) on the current compiler. The percentages are the cycles saved in the example or benchmark that the rule names. `tests/benchmarks/variants.md` has the benchmark pairs. The rules describe this compiler, not the language. When the optimizer improves, a rule can stop giving a gain, so measure when speed is important. The rules apply to every target, because all four have the same 6502 instruction set.

## 11.1 Arrays before pointers

An array with a `u8` index is `lda a,x`. A pointer access is `lda (p),y`, and the program must set up the pointer first. When the data fits in 256 elements, use an array. For records, use an array of structs (one table for each field), not a pointer to records:

```
struct Enemy { x: u8, y: u8, hp: u8 }
var enemies: [Enemy; 32]

for i in 0..32 { enemies[i].x += enemies[i].y }   // 45% faster than stepping a ptr Enemy
```

To copy 200 bytes, `dst[i] = src[i]` is 12% faster than `q[i] = p[i]` through pointers. Use pointers for blocks longer than 256 bytes, and for data whose address is known only at runtime.

A constant pointer is as fast as an array. With `const SCREEN: ptr u8 = $0400`, `SCREEN[i] = $20` is `sta $0400,x`, with no pointer in zero page.

## 11.2 Through a pointer, index with Y and step by pages

Keep the pointer fixed while Y goes through a page. Then move the pointer by 256 (`p += 256` is `inc p+1`):

```
fn same(a: ptr u8, b: ptr u8, pages: u8) -> bool {
    for _ in 0..pages {
        for j in 0..=255 using Y {
            if a[j] != b[j] { return false }
        }
        a += 256
        b += 256
    }
    return true
}
```

To move the pointer for every byte costs more. A loop that adds 200 bytes with `p[0]`, then `p += 1`, takes 50% more cycles than with `p[i]` and `using Y`. `same` with two moving pointers and a 16-bit count takes three times the cycles. To go through memory in small records (`p += 4`) instead of pages costs 15% in the `copy` benchmark (`copy.pages`).

## 11.3 Store a result before you test it

After `enemies[i].x = x`, A still holds `x`, so the tests that follow need no load. If you test first and store after the tests, the program loads the value again. To store first saves 17% in the `enemies` benchmark (`enemies.first`).

```
var x: u8 = enemies[i].x + (enemies[i].dx as u8)
enemies[i].x = x                       // store first
if x < 8 || x > 200 { enemies[i].dx = -enemies[i].dx }
```

## 11.4 Leave a loop with `break` or `return`, not a flag

A `running` flag costs a store where the program sets it, and a load and test on every pass. `while true` with `break` or `return` has neither cost. This saves 5% in the `interp` benchmark (`interp.return`). `break` and `return` give the same code, also from inside a `match` arm (`HALT => break`).

## 11.5 Small functions in a hot loop: `inline fn`

A call costs `jsr` / `rts` (12 cycles) and a store for each argument. An `inline fn` puts the body in the caller, where the arguments are frequently already in registers. A `bool` result becomes the caller's branch. To make three small functions inline saves 35% in the `calls` benchmark (`calls.inline`). It also saves bytes, because the program calls each function only one time. Each call site gets its own copy. Thus a large function called from many places makes the program bigger. The compiler never makes a function inline by itself.

An `inline fn` can also take addresses at no cost. When the argument is `addr(x)` or a constant address, the copy uses the variable directly, and there is no pointer in zero page. The body must not assign the pointer parameter:

```
inline fn copy(dst: ptr u8, src: ptr u8, count: u8) {
    for i in 0..count { dst[i] = src[i] }          // lda src,x / sta dst,x
}

copy(addr(shown), addr(score), 200)
```

For 200 bytes, this copy is 18% faster than `mem.copy` and 10 bytes shorter than the call. It works for up to 255 bytes. With an address known only at runtime, the pointer stays. An index past the end of the variable follows the rule for arrays ([10.2](10-behavior.md#102-indexes-are-not-checked)).

Other arguments also cost nothing, if the parameter has no `using` and the body does not assign it, take its address or name it in assembly:

- **A constant** goes directly into the copy, and the copy leaves out a branch that the constant makes impossible. Thus one helper with a `bool` parameter can do two jobs at no cost.
- **A variable of the same type** is used where it is, if nothing in the body can change it. If something can, or if the variable is volatile, the copy gets its own value, as in a call.

## 11.6 `using` on a parameter, only where the body needs that register

A plain parameter is fixed memory in the function, and the caller stores the argument directly into it. `using` gives a gain when the body needs the value in that register anyway: as an index, or used one time in A.

```
var t: [u8; 200]
fn bump(i: u8 using X) { t[i] += 1 }     // inc t,x / rts: 11% faster than a plain i
```

A parameter used one time in A (`n = n ^ v` with `v: u8 using A`) saves 16%. When the body compares or combines two parameters, one of them must go to memory anyway. Then `using` makes nothing faster. `fn bigger(a: u8 using A, b: u8 using X) -> bool { return a > b }` takes the same cycles as with plain parameters.

A parameter `using X` or `using Y` stays in its register for the full body, if nothing in the body needs or changes that register. A call in the body must be to a function that `keeps` it. Otherwise the program stores the parameter at the start.

## 11.7 Multiplying by a constant

`*` takes only constants. At runtime, write shifts and adds, or use a table. Calculate in `u8` while the value fits, then widen:

```
var w: u16 = (row << 2) + row          // row * 5 in 8 bits (row <= 51)
var offset: u16 = w << 3               // * 8 in 16 bits: row * 40
```

For `row * 40` over 25 rows, this is 54% faster than to widen first (`(w << 5) + (w << 3)` with `w = row`). It is 68% faster than `math.mul8(row, 40)`. A `data` table of the 25 results is faster again (`offset = rows[row]`, 63% faster than the shifts above), at two bytes for each entry.

## 11.8 `match` or `indexed match`

A plain `match` tests its values in source order, so put the most frequent value first. `indexed match` costs the same for every value: it subtracts the lowest value, then does the table jump, in about 25 cycles. With values spread evenly, a plain `match` is faster up to about 8 values. With 4 values it is 33% faster than `indexed match`, and with 8 values it is 15% faster. With 16 dense values, `indexed match` is 19% faster and smaller. In the `interp` benchmark (10 opcodes), `indexed match` is 2% faster.

`indexed match` does not check its value ([10.14](10-behavior.md#1014-indexed-match-does-not-check-its-value)). List every value that can occur, or mask the value into the span (`indexed match op & 15` with patterns 0 to 15). `_` catches only the values inside the span that no pattern lists.

## 11.9 Unroll a per-frame loop with a generator

The compiler never unrolls a loop by itself. Sometimes a loop must finish within a frame, and does not. Then a generator ([4.3](04-compile-time.md#43-generators)) can write out the loop. The work stays the same, but the loop counters, the pointer setup and `(p),y` go. `examples/c64/speedcode.grousy` moves 22 rows of color RAM one column left:

| Version | Bytes | Cycles |
|---|--:|--:|
| `_cycle_plain`: loops over rows and columns, through a pointer (kept for comparison. Main does not call it, thus the `_`) | 62 | 29,490 |
| `cycle_unrolled`: a generator, with one `lda` / `sta` pair for each row in one column loop | 422 | 8,697 |

A PAL frame leaves about 19,000 cycles to the CPU. Thus only the unrolled version moves the colors in every frame, for 360 more bytes. Unroll only what must be fast, because the bytes increase with every row. A branch can go back at most 128 bytes. Thus the example emits a column loop for each group of up to 20 rows.

## 11.10 What not to rewrite

The optimizer already does these things, so write the plain form:

- A local copy of an element (`var a: u8 = values[i]`, then `if values[i + 1] < a`) costs nothing. The compare reads the element directly (`cmp values,x`).
- `a[i + 1]` in a `for` loop is `lda a+1,x`, with no add, when the loop bounds prove that the sum does not wrap.
- Loop counters, and globals that one function uses in its loop, stay in free registers across the loop.
- The most-used variables go in zero page. When there is space, the compiler puts arrays where their indexed range does not cross a page.
- `for i in 0..200 { a[i] = v }` loads `v` one time, before the loop. The loop must do no other work in A.
- `a[2] += 1` and `w.hi -= 1` are one `inc` or `dec`, as for a variable.
- `SCREEN + 40` and `addr(x) + 40` are constants. The program does not add.
- `if v == 5 { } else if v != 0 { }` loads `v` one time. `if n >= 10 { n -= 10 }` has no `sec`, because the compare already set the carry.
- `return a > b` from a `-> bool` function is `lda a / clc / sbc b / rts`.
- A call as the last statement of a function is a `jmp`, not `jsr` / `rts`. It saves 1 byte and 9 cycles. When the called function is directly after the caller, there is no `jmp`.
- `old = x`, `x = old >> 1`, then `if old & 1 != 0 { }` tests the bit that the shift moved into the carry: `lsr x / bcc`. Test the value from before the shift. `x & 1` after the shift is the new bit 0, and needs an `and`. An add, a compare or a call between the shift and the test loses the carry.
- `x < 128`, `x >= 128` and `x & $80 != 0` test the sign bit: `lda x / bmi` or `bpl`.
- `a + b + 1` and `a - b - 1` with bytes are one add or subtract, with the 1 in the carry.
- `list[i].x`, then `list[i].y`, calculates the location of the record one time, while `i` and the register do not change.
- `for i in 0..32 step 4` keeps its counter in a register, and ends with one compare.
- `t[i] -= 256` on 16-bit elements is one `dec` of the high byte, when the index is in X.
- `t[i]`, then `t[i + 1]`, uses `inx` or `iny` between the two accesses.
- `x = x << 1 | y >> 7` moves a bit from `y` into `x` through the carry: `lda y / asl a / rol x`. Write it as one expression with `|`. A `u16` can take its bits from a `u8` in the same way: `w = w << 1 | b >> 7`.
- `d = ((a ^ b) & c) ^ b` with `u16`s works on one byte at a time in A, with no temporary.
- `lo += n`, then `if lo < n { hi += 1 }`, tests the carry of the add. When `hi += m` comes next, the three statements are one 32-bit add with no branch. The numbers can also be array elements or struct fields (`lo += K[i]`).

One cost can change when you change other code. A loop whose branch back crosses a page takes one more cycle on each pass. The compiler's report names these loops:

```
Loops whose branch back crosses a page (a cycle more on each pass):
  main, line 214: $08FE to $08F3
```

Look at this list when a change makes a different function slower. The time of the loop can change again when the code before it changes.

The `bubble.direct` form of the `bubble` benchmark (compare the elements, no locals) is not faster than the plain form. The `bubble.minus` form (`i - 1` instead of `i + 1`) is also not faster.

## 11.11 Measuring

`grousy bench` runs two or more versions in the built-in emulator, and prints the bytes and cycles of each. [12. Running and measuring](12-run-and-bench.md) gives every option, explains the output, and tells how to use a run as a test:

```
grousy bench --target c64 --decl "var n: u8" --code "for i in 0..200 { n += i }" --code "for i in 0..200 using X { n += i }" --dump n
grousy bench --target c64 old.grousy new.grousy --dump result        // whole programs; --fn f measures one function
grousy run --target c64 game.grousy --profile                      // the cycles of each function and source line
```

`--dump` shows a value after each run, so that you can check that the versions agree. `--set $DC00=$7B` writes a byte before the run starts, for inputs such as the joystick. It takes only addresses, because the program's startup code sets its own globals after the load, and would write over a variable set by name.

`grousy run` also checks every variable array index ([10.2](10-behavior.md#102-indexes-are-not-checked)). It prints an index outside its array with the source line, and the run continues. Thus one run shows every bad access. It prints an `indexed match` value outside its span and stops the run. The exit code is:

- 0 when `main` returned with no error
- 3 when `main` returned, but the check reported an error
- 2 when `main` did not return (the cycle limit, or a stop after a bad `indexed match` value)

It does not check pointer accesses and `asm`.

The emulator is a 6502 with plain RAM and stand-ins for a few ROM routines on each machine. It does not emulate the chips. For what each target has, see [C64](06-c64.md#67-grousy-run-on-the-c64), [Atari](07-atari.md#76-grousy-run-on-the-atari), [Apple II](08-apple2.md#85-grousy-run-on-the-apple-ii) and [NES](09-nes.md#97-grousy-run-on-the-nes). `--screen` shows the text screen (on the NES, nametable 0).

A run does not start from a cleared machine. The emulator fills memory outside the program with bytes from a fixed seed. A, X, Y and the carry, overflow and negative flags are not zero (decimal mode is off). Thus a program that reads memory that it never wrote, or a register that it never loaded, goes wrong in `grousy run` as it would on the machine. It does not get a lucky 0. The seed is fixed, so every run repeats exactly. The text screen starts blank, and input reads as idle: no key pressed, joysticks centered, buttons up. Each machine's section lists the values. Give input with `--set`. Other I/O registers and OS variables hold the seeded bytes.

## 11.12 Build a 16-bit value or a pointer from two bytes

Write the value as one expression. Shift the high byte by 8, and combine it with the low byte. Each byte goes directly to its location, with no 16-bit temporary:

```
data lo: [u8; 4] = [1, 2, 3, 4]
data hi: [u8; 4] = [$20, $24, $28, $2C]
var y: u8
var page: u8
var col: u8
var p: ptr u8 @ zp

fn set_row() {
    p = ((hi[y] ^ page) as u16 << 8 | (lo[y] + col) as u16) as ptr u8     // 18 bytes, 31 cycles
}
```

You can also set the halves of a local `u16`: `t.lo = lo[y] + col`, `t.hi = hi[y] ^ page`, then `p = t as ptr u8`. This gives the same bytes and cycles. Do not use a global `u16` for `t`. The program must also store it, so it costs 26 bytes and 43 cycles.

The counts include the function's `rts`, with tables that do not cross a page. When the addresses can be in a table of pointers, `p = rows[y] + base` (with a `u16` `base`) costs the same: 18 bytes and 31 cycles.

## 11.13 An index used next to `p[k]`: compare with an `inline fn` with `using X`

`d[0]` through a pointer needs Y. If the loop's counter is in X, a different index in the same statement also needs Y. Thus the program loads Y again and again. An `inline fn` that takes the index `using X` leaves Y for the pointer:

```
inline fn put(b: u8 using X) { d[0] = (d[0] | opaque[b]) ^ flip[b] }
```

The loop's counter then moves to memory, which costs cycles on every pass. Thus the helper can make the loop faster or slower. Each of these loops makes 14 passes. Their source is in section 12 of the skill's [`costs.md`](../../.claude/skills/grousy/costs.md):

| Loop | Without the helper | With it |
|---|---|---|
| One byte for each pass, index directly from an array (`image[i]`) | 677 cycles | 793 |
| Three bytes for each pass, with the image read through a pointer | 1,775 | 1,664 |

In the first loop, the helper is slower. Without it, the program loads the index directly into Y and never stores it. Thus the helper has little to save, and the counter in memory still costs cycles. In the second loop, the helper saves about 8 cycles for each pass. Thus compare the two versions of your loop with `grousy bench`.

## 11.14 A sum that does not change in a loop goes before the loop

The compiler calculates an expression where you write it. If a loop contains a sum whose parts do not change, the program calculates it again on each pass. Put it in a local before the loop:

```
var right = left + width               // one time, not 100 times
for i in 0..100 {
    if xs[i] < right { near += 1 }
}
```

This program has the same number of bytes as with `if xs[i] < left + width`, and is 22% faster. The local takes 1 byte of memory. The compiler does not do this for you, because it would use memory that your source does not show.

## 11.15 Handlers without calls

A call in an `interrupt fn` costs more than the call itself, because the handler then saves A, X and Y. Use an `inline fn` for small work in a handler. If the function is too large for that, and you know which registers it changes, use `saves` ([2.9](02-language.md#29-interrupts)).
