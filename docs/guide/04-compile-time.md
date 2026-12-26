# 4. Compile-time code

[Guide index](README.md) · previous: [3. Memory](03-memory.md) · next: [5. Standard library](05-library.md)

## 4.1 `const fn`

A `const fn` is a function that the compiler runs while it compiles. Only its result goes into the program. The function never becomes 6502 code. Use it to make lookup tables. As a *generator*, it also writes assembly whose shape depends on parameters ([4.3](#43-generators)). From `examples/c64/sine.grousy`:

```
import c64

// n values of mid + amplitude * sin(angle), one full turn.
const fn wave(n: int, mid: int, amplitude: real) -> [int; _] {
    return [round(mid + amplitude * sin(i * TAU / n)) for i in 0..n]
}

data xs: [u8; 256] = wave(256, 140, 100.0)       // 40 to 240
data ys: [u8; _] = wave(256, 150, 80.0)          // [u8; _]: the length from the array
data rows: [ptr u8; 25] = [c64.SCREEN + i * 40 for i in 0..25]

fn main() {
    var a: u8 = 0
    while true {
        c64.vic.sprite0_x = xs[a]                // an indexed load from plain bytes
        a += 2
    }
}
```

The program has no sine code, no multiply and no reals. `xs` is 256 bytes in the `.prg`, as if you typed them by hand.

**Types.** Compile-time code has its own types, which do not exist at runtime:

- `int`, a signed 64-bit whole number. It never wraps: a value outside the range is an error. Write `& $FF` where you want 8-bit behavior ([10.18](10-behavior.md#1018-compile-time-int-never-wraps)).
- `real`, a 64-bit double. `1.5`, `0.25` and `2e3` are real literals (`0..25` is still a range). The functions are `sin`, `cos`, `tan`, `atan2`, `sqrt`, `pow`, `exp`, `log`, `log2`, `abs`, `min` and `max`, with angles in radians. The constants are `PI` and `TAU`. Division by zero, and `sqrt` or `log` of a negative number, are errors. Thus no NaN gets into a table.
- `bool`, arrays of these types, and `label` (for generators, below).

A runtime type (`u8`, a pointer, a struct) in a `const fn` is an error. Arguments widen into `int`, so a `const COUNT: u8` goes in as an `int`. The compiler checks a value where it leaves compile time. Each element must fit the type of its table, as a constant must fit ([2.4](02-language.md#24-constants)).

An `int` becomes a `real` where a `real` is expected (`i * 1.5`). But `int / int` stays whole-number division. A `real` never becomes an `int` automatically. Write `round(x)` (halves away from zero), `floor`, `ceil` or `trunc`, so that you choose the rounding in a table. `as` does not round.

**Arrays** have a length that is fixed when they are made. Make an array with a list built with `for`, or with `repeat(value, count)`. `len(t)` gives the length, and `t[i] = v` sets an element. The range of a list has the same forms as a `for` loop (`0..n`, `9..=0 step -1`, `step k`). A list has one `for`, no filter and no nesting. For anything more, write a `const fn` with ordinary loops. A `const fn` returns an array as `[int; _]`. A table takes it with a written length, which the compiler checks, or with `[T; _]`. Lists and `repeat` also work directly in a declaration, as `rows` above shows. A `const fn` can use every statement:

```
// A filled circle of radius r in a 24 x 21 sprite: 3 bytes per row.
const fn disc(r: real) -> [int; _] {
    var t = repeat(0, 63)
    for row in 0..21 {
        for col in 0..24 {
            var dx = col - 11.5
            var dy = row - 10.0
            if dx * dx + dy * dy <= r * r {
                t[row * 3 + col / 8] = t[row * 3 + col / 8] | ($80 >> (col % 8))
            }
        }
    }
    return t
}

data ball: [u8; 63] @ $0C00 = disc(10.5)
```

For floats that the program calculates with at runtime, use the `float` library. `float.of(9.81)` is a `const fn` that gives the four bytes of a constant ([5.6](05-library.md#56-float)).

## 4.2 Where it runs and what it reads

**Where it runs.** Compile-time code runs only in declarations: a `const` (also one inside a function), `data`, and the initial value of a global `var`. It never runs in statements. Thus these are errors in runtime code: a `const fn` call, a list built with `for`, `repeat`, and a real number. The same applies in an `asm` block: `lda #round(1.5)` is an error. Declare a constant and use its name.

**What it reads:** constants, module parameters, `sizeof`, `offset`, and the elements of `data` tables, which include `include_bytes` tables. Thus you can make one table from a different table or from a file. From a table of structs, it reads one field at a time: `waves[i].x`, not the full record. It cannot read a `var`, because only the runtime knows its value. It cannot read `addr()`, because the compiler decides addresses after compile-time code runs. (Generators can still use addresses, below.)

- A `const fn` can be in a module, and programs can share it: `import tables`, then `data sine: [u8; _] = tables.sine(256)`. The Atari library makes display lists in this way: `atari.display_list(...)` ([Atari](07-atari.md#73-display-lists)).
- A `const fn` can call itself, up to 200 calls deep. Runtime code has no recursion only because the 6502 has no space for stack frames. A `const fn` never runs on the 6502.
- Each declaration can take 10,000,000 steps (a statement or one pass of a loop). A loop that never ends is an error that names the function. The compiler does not hang.
- The compiler reports an error inside a `const fn` at its line, with "(called from main.grousy:5)", the declaration that ran it. `grousy --json` gives that location as `calledFrom`.
- `assert condition, "message"` in a `const fn` stops the compile with that message. Use it for arguments that make no sense.
- Structs and strings are not compile-time values. Thus a `const fn` cannot make a table of struct literals.

## 4.3 Generators

A `const fn` with no return value can `emit` instructions. You call it on a line of its own in an `asm` block or `asm fn`, and what it emits goes there. Thus loops, `if`s and parameters decide the shape of the code: unrolled copies, plotters, sprite clearing. A shorter version of `examples/c64/speedcode.grousy`:

```
import c64

var saved: [u8; 8]

// Rows 1 to 8 of colour RAM move one column left; each row's first colour goes to the end.
const fn shift_rows(rows: [int; _], buffer: label) {
    for k in 0..len(rows) {
        emit {
            lda c64.COLOR + rows[k] * 40
            sta buffer + k
        }
    }
    var top = label()
    emit {
        ldx #0
    top:
    }
    for k in 0..len(rows) {
        emit {
            lda c64.COLOR + rows[k] * 40 + 1, x
            sta c64.COLOR + rows[k] * 40, x
        }
    }
    emit {
        inx
        cpx #39
        bne top
    }
    for k in 0..len(rows) {
        emit {
            lda buffer + k
            sta c64.COLOR + rows[k] * 40 + 39
        }
    }
}

asm fn shift_colors() {
    shift_rows([1, 2, 3, 4, 5, 6, 7, 8], addr(saved))
}
```

There is one loop over the columns. Inside it is one `lda` / `sta` pair for each row, with the row addresses as constants. There is no row loop, no pointer and no `(p),y`.

- **Instructions, not text.** The compiler parses an `emit` as it parses an `asm` block, when it reads the `const fn`. Thus it reports a typo even if that `emit` never runs. The operands are compile-time expressions that can use the generator's variables and parameters. Grousy names in an `emit` (variables, `data`, functions, `c64.COLOR`) are bound in the generator's module. An `emit` can also have `.byte` and `.word` lines ([2.10](02-language.md#210-inline-assembly)), for example to write a table after the `rts` of the block.
- **Arguments** are compile-time values. A program variable is not a compile-time value. Name it in the `emit` text, or pass its address.
- **Labels.** A `.label` inside one `emit` is new each time that `emit` runs. Thus a loop can safely emit `.skip:`. A label that fragments share is a `label` value, which comes from one of three places:
  - `label()` makes a new label. `name:` in an `emit` puts it in the code one time (`top` above).
  - `addr(name)` of a global, `data` or function passes an address that the compiler sets (`addr(saved)`).
  - A `.label` of the calling block, written on the call line, lets the generated code jump to it (`cycle_rows(rows, addr(saved), .done)` in the example).

  In an operand, use a label alone, plus or minus an `int`, or as `.lo` / `.hi`. The `const fn` cannot read the number of a label, because the compiler decides it when it places the program.
- **The result is ordinary assembly.** The compiler finds its registers and never changes it. The listing shows the call line, then each generated instruction under its `emit` line, with the mark "(generated by line 38)". The compiler reports an error in the generated code, such as a branch out of range, at the `emit` line with "(generated by the call at main.grousy:38)".
- A generator can call other generators and can be in a module. A `const fn` that returns a value cannot emit, and a generator cannot return a value.
- There are no macros. The compiler never generates Grousy statements, only assembly.

For when to unroll with a generator, and what it costs, see [11.9](11-fast.md#119-unroll-a-per-frame-loop-with-a-generator).
