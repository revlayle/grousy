# 10. How Grousy programs behave

[Guide index](README.md) · previous: [9. NES](09-nes.md) · next: [11. Writing fast Grousy](11-fast.md)

This is the developer guide. It tells what the machine does with your code in the places where a 6502 programmer can expect something different, or can depend on it. Grousy trusts you and adds no hidden checks. The compiler gives no warnings for these behaviors, because each one is frequently exactly what you want. This chapter tells how each one works, so that none of them is a surprise.

## 10.1 Everything wraps

All arithmetic wraps at the width of its type. There is no error, and no flag that you can test after the operation. This is the 6502's own behavior, and the cheapest.

```
var buf: [u8; 256]
var head: u8 = 255
var w: u16 = $FFFF
var s: i8 = 127

fn main() {
    buf[head + 1] = 7      // head + 1 is a u8: 0, so this is buf[0]
    w += 1                 // 0
    s += 1                 // -128
}
```

- **Index expressions also wrap.** `buf[head + 1]` calculates `head + 1` as a `u8`, so a 256-element ring buffer needs no `& $FF`. The same applies to `a[i - 1]` with `i = 0`: it is `a[255]`.
- **When the optimizer puts an offset into the address.** `a[i + 1]` can be `lda a+1,x`, with no add. But this occurs only where it gives the same result as wrapping:
  - when the bounds of a `for` loop prove that `i + 1` does not go past 255 (`for i in 0..last` with `last: u8` gives `i <= 254`)
  - when a wrapped index would be outside the array anyway

  The proof comes only from the loop header, never from other lines. Thus you can read the cost of an access from its loop. Otherwise the program calculates the index first (`lda i` / `clc` / `adc #1` / `tax`).
- **No promotion.** `u8 + u8` is a `u8` even when the program stores it in a `u16`. `var t: u16 = x + y` adds in 8 bits, then widens. To add in 16 bits, widen one side first: `var t: u16 = (x as u16) + y`.
- **Constants do not wrap** (10.18). `const B: u8 = 200 + 100` is an error, not 44.

## 10.2 Indexes are not checked

An index past the end of an array reads or writes the memory that is there, as in C. The program never checks it, and the optimizer assumes that it does not occur. The optimizer treats `a[i] = v` as a change to `a` only. Thus, after such a write, it does not load again a value of a different variable that it holds in a register.

```
var a: [u8; 4]
var after: u8

fn main() {
    var i: u8 = 4
    a[i] = 1               // writes whatever follows a: perhaps 'after', perhaps not
}
```

- A constant index past the end is a compile error. A `for` loop with constant bounds that goes past the end is also an error (`for i in 0..20 { a[i] }` on a `[u8; 10]`).
- **To get to other memory on purpose, use a pointer.** After a write through a pointer, the optimizer forgets all the values that it holds. Thus it reads no old values.
- **`grousy run` checks every variable index** to help you debug. The program runs the same with or without the check. The run continues after a bad index, so one run shows every bad access:

```
Index check (the program has no check; the emulator found these):
  game.grousy:17: Index 4 is outside 'a', which has 4 elements
      a[i] = 1
```

It does not check pointer accesses and `asm` blocks.

- **In an `inline fn`, a pointer to a known variable follows the rule for arrays.** When the argument is `addr(x)`, the copy uses `x` directly, with no pointer ([11.5](11-fast.md#115-small-functions-in-a-hot-loop-inline-fn)). Thus the optimizer assumes that `p[i]` stays inside `x`. If a helper goes past the end of its variable on purpose, do not make it `inline`.

## 10.3 Flags after an `asm` block

A function with an empty body that returns `bool using carry` (or `zero`, `negative`, `overflow`) reads the flag that the code before it left. The `cpu` module has one such function for each flag. This is defined only directly after an `asm` block. After compiled Grousy code, the flags are unspecified, because the compiler can change the order of the instructions that you expect, or remove them.

```
import cpu

var count: u8

fn main() {
    asm {
        lda count
        cmp #10              // carry set when count >= 10
    }
    while !cpu.carry() {
        count += 1
        asm {
            lda count
            cmp #10
        }
    }
}
```

- `if cpu.carry()` directly after the block is a single `bcc`.
- In `while cpu.carry()`, the first test reads the flag of the block before the loop. Each later test reads the flag of the block that ends the body. If the body does not end with an `asm` block, the later tests are unspecified.
- `var done: bool = cpu.carry()` stores the flag as a value.

## 10.4 Loops with a step

- **A step of 0 never ends the loop.** A `for` loop can take a `u8` variable as its step. If the value is 0 at runtime, the counter never moves.
- **A loop with a step stops when the step carries past the end of the type**, not only at the bound. `for t in 0..=255 step 16` runs for 0, 16, ..., 240 (16 times). Then 240 + 16 carries past 255, and the loop ends. It does not wrap to 0 and run for ever.
- **The step gives the direction, never the bounds.** `for i in n..=0` counts up. Thus it runs one time when `n` is 0, and does not run otherwise.

## 10.5 Signed shifts and division round differently

`>>` on a signed value rounds down, toward minus infinity: `-3 >> 1` is `-2`, and `-1 >> 1` is `-1`. Division of negative constants, and `math.divs8` at runtime, round toward zero. `%` takes the sign of the left operand. Thus `-7 / 2` is -3 and `-7 % 2` is -1, but `-7 >> 1` is -4. For negative numbers, `>> 1` is not "divide by 2".

## 10.6 Promises the compiler trusts

- **`keeps` on a routine at a fixed address** (`fn chrout(ch: u8 using A) @ $FFD2 keeps X, Y`) tells which registers the routine does not change. The compiler cannot see the routine's code. Thus it trusts the promise, and keeps values in those registers across the call. Get the registers from the routine's documentation, because a wrong `keeps` breaks the caller. The same applies to `keeps` on an `asm fn`. On a `fn` or `inline fn`, the compiler checks `keeps` against the body, so it is not a promise there ([2.7](02-language.md#27-functions)).
- **`changes` on a routine at a fixed address** tells which memory the routine writes ([2.7](02-language.md#27-functions)). Without it, the compiler assumes that the routine writes to none of the program's memory. If a ROM routine has work bytes and you do not list them, a variable there can change at each call.
- **`saves` on an `interrupt fn`** tells which registers the handler saves ([2.9](02-language.md#29-interrupts)). If the handler changes a register that is not in the list, the interrupted code continues with the wrong value. This occurs only sometimes, there is no message, and the fault shows far from the handler. A register can change without a line of yours that shows it:
  - A function that the handler calls changes it.
  - The compiler chose it for its own code, such as a loop counter or an index. A different version of the compiler can choose a different register.
  - The handler saves X and Y through A. Thus `saves X` alone gives A back changed. Write `saves A, X`.

  Look at the handler's listing after each change to the handler, or to a function that it calls. If the cycles are not important, do not write `saves`: the compiler then finds the registers itself.
- **`excludes` on an `interrupt fn`** tells that two handlers never overlap ([2.9](02-language.md#29-interrupts)). If one of them does interrupt the other, each writes over the other's memory, with no message. An `sei` does not stop an NMI. Thus an NMI handler can interrupt an IRQ handler. On the Atari, a display list interrupt can interrupt the vertical blank handler. A handler with `cli` in it lets a different IRQ in.
- **`-> never` on a routine at a fixed address or an `asm fn`** tells that the routine does not return. The compiler does not check it. A call is a `jmp`, which does not change the stack. Some routines pull values that the start of an interrupt pushed, such as `c64.kernal_irq_end()` and `atari.vbi_end()`. Call such a routine only from the handler itself. In a function that the handler calls, a return address is still on the stack, and the routine pulls the wrong bytes. A routine that sets the stack itself, such as `c64.warm_start()`, has no such limit. The `///` comment of each library routine tells where you can call it.
- **A function that the program gets to only through `addr()`** has no known root. The compiler cannot see when it runs. Its frame shares memory with no other frame, and the globals that it shares with other code are volatile. You must make sure that main and a handler do not both call it (10.8).
- **An address passed as a handler is a plain `u16`.** `c64.set_irq(addr(plain_fn))` compiles, but a plain `fn` ends with `rts`, not `rti`. Install only `interrupt fn`s and `asm fn`s. The exceptions are `c64.set_kernal_irq_fast` ([6.4](06-c64.md#64-interrupts)), and `atari.set_vbi_fast` and `atari.set_vbi_immediate_fast` ([7.4](07-atari.md#74-interrupts)). Their handler is a plain `fn` that ends with a `-> never` call. (On the NES, the compiler checks vectors: [9.3](09-nes.md#93-interrupt-vectors).)

## 10.7 Decimal mode in handlers

The interrupted code can be in decimal mode (the `bcd` library, or an `asm` block with `sed`). A handler starts with `cld` only when decimal mode can have an effect on it. That is, when its code or asm blocks have `adc` or `sbc`, or when it calls anything (`jsr`).

An asm `jmp` out of a handler does not count as a call:

```
interrupt fn irq() {
    asm {
        inc $D019            // acknowledge
        jmp $EA31            // on to the KERNAL's handler: no cld is added
    }
}
```

If main was in decimal mode, the code at the `jmp` destination runs in decimal mode. If that code adds or subtracts, put `cld` in the asm block before the `jmp`. The same block must also restore the registers itself, because the compiler cannot follow the jump.

A call to a `-> never` routine in an `interrupt fn` is also such a `jmp`. It does not count as a call here, and the handler does not restore the registers before it.

## 10.8 A function called from main and a handler

The compiler allows it, but the function has one set of variables. An interrupt that occurs while main is inside the function writes over its parameters, locals and temporaries. Then main's call continues with the handler's values. The report lists each such function with its roots. [2.9](02-language.md#29-interrupts) gives four ways to make it safe.

**Loop counters are in memory unless you say otherwise.** The optimizer can possibly keep a counter in a register. But only `using X` or `using Y` makes sure of it, and a function shared with a handler can depend only on that:

```
var bar: [u8; 40]

fn clear_bar() {                       // no memory of its own: safe from both roots
    for i in 0..40 using X { bar[i] = 0 }
}
```

A pointer parameter is not safe in this way, even with `using AY`. To read through it, the function copies it to zero page, which is memory of its own.

A module's `private` variable used from two roots is an error, because the roots would write over the library's work bytes (`random`, `float`). There are two exceptions: a module whose own `interrupt fn` shares the variable on purpose, and two handlers of which one `excludes` the other ([2.9](02-language.md#29-interrupts)).

## 10.9 Overlays and banks

- **A call into an overlay that is not loaded runs the bytes that are in the area.** The compiler cannot know which file is loaded, and a check on every call would make every call cost more. Load first, then call.
- **The compiler also does not check which ROM bank is selected.** For example, `level1.start()` with bank 1 selected jumps into the bytes of bank 1 at the address of `level1.start`. Select the bank before you call into it. Use a named constant on the import and in the board's `select`, so that the two always agree.
- **A plain `fn` that is an interrupt handler must not be in a bank.** `c64.set_kernal_irq_fast` and `atari.set_vbi_fast` take the address of such a function, and the compiler does not check where it is. An interrupt can come while a different bank is selected.
- **An Atari variable under the AtariMax banks does not keep its value.** With the board `atarimax`, a store to `$A000-$BFFF` is lost while the cartridge is on ([7.10](07-atari.md#710-the-atarimax-board)).
- **On MMC1, a handler must not select a bank.** An interrupt in the middle of `main`'s switch would break the switch. A handler that gets to `mmc1.select` is an error, but the compiler cannot see where a call through an address goes. If a handler jumps through a variable (`jmp (v)` in assembly), make sure that no function it can get to selects a bank. A table of functions that only `main` calls can select banks.
- **When the program loads an overlay, the overlay's variables go back** to their initial values, because they are in its file. Keep all data that must stay in resident memory.
- **An overlay's zero-page bytes at a fixed address** (`var p: ptr u8 @ $FB`) are not in its file. They hold the values from before the load, and the overlay sets them itself.
- **Remove an interrupt handler installed from an overlay** before a different overlay replaces it. If you do not, the interrupt jumps into the bytes of the new overlay.
- **A `volatile` fixed-address variable over an overlay** reads the overlay that is loaded at that address. Addresses inside an overlay's file move when its code or data change. Thus use such a variable only for data that the overlays put there on purpose, such as a level header at the start of the area.

## 10.10 Binaries, plug-ins and exports

- **The entries of a binary are one root.** `init` and `play` of a music player can share private state. Thus the host must not call one entry from an interrupt while a different entry runs.
- **The compiler checks a plug-in's memory only against its own memory map** (its build's `"memory"`), not against the game's or a different slot's. Keep each slot, and the zero page of each slot, separate in the interface modules, and reserve them in the game.
- **A game's export table has gaps of zeros** when its routines are not packed. A call into a gap stops at a `brk`.
- **Code outside the game calls the game's exported functions**, so the compiler cannot see when they run (an unknown root, as for `addr()`). The program always reads from memory the globals that these functions share with the rest of the game. A plug-in must not call them from an interrupt while the game is in one of them.

## 10.11 Functions that never run together share memory

Every variable has a fixed address. Functions that can never be active at the same time share the same bytes. Such functions do not call each other, directly or through other functions. Thus, when a function starts, its locals hold old values from a different function. This is why a local needs an initial value. A local array or struct has no initial value, so set it before you read it. The report's frame map and the listing show which functions share memory.

## 10.12 Evaluation order

In one statement, function calls and reads of `volatile` memory occur from left to right:

- In `(rand() + 1) << 2 | rand()`, the left `rand()` runs first.
- In `f(g(), h())`, `g` runs before `h`.
- In `a[f()] = g()`, the call in the index runs first.

**Reads through a pointer can occur in a different order.** This applies to a pointer whose address is not a constant. The compiler can read `p[i]` before or after the other reads in the same expression. For example, `b + (p[i] as u8)` (`p` is a `ptr u16`) can read `p[i]` first, also when `b` is `volatile`. It reads each value once, the low byte first. This is important only when a read changes something, as with some hardware registers. If you need the order, use two statements:

```
var first = b
sum = first + (p[i] as u8)
```

You can also use a constant pointer or a `volatile` variable for each of the reads.

One more case is not defined: a variable that a call in the same statement changes. In `x = seed + next()`, where `next` changes `seed`, the program can add either value of `seed`. Put the call or the variable in a local first:

```
var n = next()
x = seed + n
```

## 10.13 A fixed address is ordinary memory unless it is I/O

Outside the platform's I/O areas, `var reg: u8 @ $C000` is ordinary memory. The optimizer can keep it in a register. It can also remove a read whose value is not used, or a read that repeats. Each machine's chapter lists its volatile areas. Use `volatile` for hardware that the platform does not list, or for RAM that something else changes (a different program, a DMA, a card):

```
volatile var mailbox: u8 @ $C000   // RAM a loaded binary writes: every read and write happens
```

An operation that reads a volatile 16-bit value reads both bytes once, the low byte first. This is also true when the result needs only one byte: `w >> 8` and `w << 8` read both. Some hardware needs this, because a read of the low byte holds the high byte. To read only one byte, name it: `w.lo`, `w.hi`, or `w as u8` for the low byte.

A global that main and an interrupt handler both use is automatically volatile. Thus a main loop that waits for a flag that the handler sets reads the flag on every pass.

**The compiler does not check that there is memory at the address.** With an `ultimax` cartridge in, the C64 has no memory at `$1000-$7FFF` and `$A000-$CFFF`. A variable that you put there with `@` builds, but it does not keep its value ([6.12](06-c64.md#612-the-ultimax-board)).

## 10.14 `indexed match` does not check its value

`indexed match` is a jump table over the span from its lowest pattern to its highest. A value outside that span jumps through the bytes that follow the tables. `_` catches only the values inside the span that no pattern lists. Mask the value into the span (`indexed match op & 15` with patterns 0 to 15), or list every value that can occur. A plain `match` skips values that it does not list. `grousy run` reports a value outside the span and stops the run.

## 10.15 When `main` returns

The program stops in an endless loop (`jmp` to itself), and interrupt handlers continue to run. The program does not return to BASIC or DOS, because it used their zero page. `atari.exit()` and `apple2.exit()` leave on purpose.

On the C64, `c64.warm_start()` returns to BASIC from all places in main's code. BASIC needs its zero page, and the compiler puts variables there. Thus do one of these two things:

- Save the zero page that the program uses, and restore it before the call.
- Keep the program out of BASIC's zero page, with `"zeropage": [ "$FB..=$FE" ]` in the build's `"memory"` ([3](03-memory.md)).

Handlers that stay installed continue to run.

## 10.16 Alignment leaves padding

`@ align(n)` can leave up to `n - 1` unused bytes before the declaration. The report shows the padding:

```
Aligned nes.oam: $0200 (@ align(256)), 0 bytes of padding before it
```

In `data`, or in an overlay, the padding is part of the file. The compiler puts aligned `noinit` variables at the start of the variables' block, so the variables leave no gaps between them. The padding comes one time, before the block, and is less than the largest alignment.

## 10.17 Fields left out of a struct literal are 0

`Line { row = 3 }` sets `col` and `text` to 0. A missing field is not an error, because a table of records usually sets only the fields that are different.

## 10.18 Compile-time `int` never wraps

The same expression can give different results in a `const fn` and in a function. In a `const fn`, `200 + 100` is 300, and an `int` outside the 64-bit range is an error. In runtime code on `u8`s, it is 44. Write `& $FF` in the `const fn` where you want the 8-bit result.

## 10.19 Division by zero in the library

`math.div8`, `div16`, `divs8` and the divisions of `wide` do not trap on a zero divisor. The result is unspecified. `float.div` gives the largest value with the sign of the dividend, and sets `float.overflow`.

## 10.20 `sed` does nothing on the NES

The NES's CPU is a 6502 without decimal mode. `sed` sets the flag, but `adc` and `sbc` still add in binary. Code for the other machines that adds BCD with `sed` gives wrong digits on the NES, with no error. The compiler warns about a `sed` in an `asm` block (or in a generator's `emit`) in a NES build. Use the `bcd` library, which has a NES version with the same results ([5.5](05-library.md#55-bcd)). Alternatively, keep a NES copy of the module that adds in binary ([2.11](02-language.md#211-modules)).

## 10.21 Grousy's operators are binary, also after `sed`

Do not use `+`, `-` or other Grousy operators while decimal mode is on. The compiler makes binary arithmetic, and some of its code does not use `adc` or `sbc`. Thus some results are decimal and some are binary, with no error or warning:

```
var x: u8 = $09
var w: u16 = $0999

fn wrong() {
    asm { sed }
    x += 1                   // $0A, not $10: the code is inc
    w += 1                   // $099A, not $1000
    asm { cld }
}
```

Indexes and pointers can also be wrong, because the compiler calculates addresses with `adc`.

There are two correct ways to do decimal arithmetic:

- **Use the `bcd` library** ([5.5](05-library.md#55-bcd)). It has counters of any length, gives the same results on all four machines, and always leaves decimal mode off.
- **Write your own routine in assembly.** Do the full calculation in one `asm` block, from `sed` to `cld`:

```
var score: u16 = $0999       // 4 digits

fn add_points(points: u8) {
    asm {
        sed
        clc
        lda score
        adc points
        sta score
        lda score+1
        adc #0
        sta score+1
        cld                  // before the next Grousy statement
    }
}
```

`add_points($01)` changes `score` to `$1000`. This routine does not work on the NES, which has no decimal mode (10.20).

If other code calls your binary or plug-in ([10.10](#1010-binaries-plug-ins-and-exports)), that code must turn decimal mode off before each call.
