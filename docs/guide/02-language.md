# 2. The language

[Guide index](README.md) · previous: [1. Getting started](01-getting-started.md) · next: [3. Memory](03-memory.md)

## 2.1 Source text

- Files are UTF-8 with the extension `.grousy`. Comments are `//` and `/* */`.
- Doc comments are `///` lines directly before a declaration: a function, `const`, `var`, `data`, `struct`, a struct field, an `encoding`. `//!` lines before a file's first declaration describe the module. The `module` line and imports do not count as declarations here. The text is Markdown, and the editor shows it when you hover over the name. In a function's comment, `@param name text` describes a parameter and `@returns text` describes the result. Each tag starts a line and continues to the next tag. The compiler warns about these mistakes: a tag that it does not know, an `@param` that names no parameter or names one twice, and `@returns` on a function that returns nothing. A `///` that documents nothing, or that follows code on its line, is a plain comment.

```
//! Text in memory. Texts are a pointer plus a length.

/// Writes a number as decimal digits with leading zeros.
/// The value must fit in that many digits.
/// @param width the number of digits, 1 to 3
fn dec8z(dst: ptr u8, value: u8, width: u8) { ... }
```

- A statement ends at a newline. `;` is optional. A newline inside `( )` or `[ ]` does not end a statement, so argument lists and tables can continue over several lines. A line that ends with a binary operator continues on the next line. Thus, split a long condition after `&&` or `||`, not before.
- Indentation has no meaning. A block's `{` can go on the same line as its header or on the next line, so both brace styles work:

```
fn main() {
    if x == 0 { reset() }
}

fn main()
{
    if x == 0
    {
        reset()
    }
}
```

## 2.2 Types and arithmetic

| Type | Size | Notes |
|---|---|---|
| `u8`, `i8` | 1 | The default numeric types |
| `u16`, `i16` | 2 | Little endian. `.lo` and `.hi` give the bytes |
| `bool` | 1 | Can also live in a CPU flag ([2.8](#28-flags-as-values)) |
| `ptr T` | 2 | Pointer to `T` |
| `[T; N]` | | Array, up to 256 elements |

Compile-time code has two more types, `int` and `real`, which never get to the 6502 ([4. Compile-time code](04-compile-time.md)). Larger numbers and floats are library structs: `wide.U32`, `float.F32` ([5. Standard library](05-library.md)).

- All arithmetic **wraps**, and there is no integer promotion: `u8 + u8` is a `u8` ([10.1](10-behavior.md#101-everything-wraps)).
- A `u8` mixed with a `u16` widens to `u16`. To make a value narrower, use `as`: `x = big as u8` keeps the low byte.
- Mixing signed and unsigned is an error. Cast one side.
- A `bool` is not a number. `b as u8` gives 0 or 1, and you write a literal as the number (`1`, not `true`). A number is also not a `bool`. An `if` or `while` condition must be a `bool`, and `u8 as bool` is an error. Write the compare, `if x != 0`. It costs the same as a C-style test (`lda x` / `beq skip`). For signed types, `x > 0` is not the same test, because a negative `x` is not zero.
- Constants have their own rules. They are exact, and they get a type only where you use them ([2.4](#24-constants)).
- `*`, `/` and `%` work only on constants (`const SIZE = 40 * 25`). At runtime, use shifts or the `math` library:

```
import math

var row: u8 = 7
var col: u8 = 3

fn main() {
    var w: u16 = row
    var offset: u16 = (w << 5) + (w << 3) + col   // row * 40 + col, inline shifts
    var product: u16 = math.mul8(row, col)        // a library call: cost is visible
    var q: u8 = math.div8(200, row)
    var r: u8 = math.remainder8                   // division leaves the remainder here
}
```

- Shifts need a constant count. `>>` on a signed value keeps the sign and rounds down (`-3 >> 1` is `-2`).
- Literals: `200`, `$C000`, `0b1010_0101`, `'A'`, `"TEXT"`, `true`. A literal gets its type from where you use it. A literal that does not fit is an error. Real numbers (`1.5`, `2e3`) exist only in compile-time code.
- By default, strings and characters are in the target's encoding: PETSCII on the C64, ATASCII on the Atari, and `apple2` (ASCII with bit 7 set) on the Apple II. The NES has no default, so a NES program declares an encoding ([2.12](#212-encodings)). A prefix selects a different encoding. `screen"HELLO"` gives C64 screen codes, to write directly to screen memory. `petscii_mixed"Hello"` gives the lower-case set, and `atari_screen"HELLO"` gives the Atari's screen codes. Strings have no terminator unless you write one (`"HI\0"`).

**Operator precedence**, tightest first. Operators of one level group from left to right:

| Level | Operators |
|---|---|
| 1 | `a[i]`, `s.x`, `x as T` |
| 2 | unary `-` `+` `~` `!` |
| 3 | `*` `/` `%` (constants only) |
| 4 | `+` `-` |
| 5 | `<<` `>>` |
| 6 | `&` |
| 7 | `^` |
| 8 | `\|` |
| 9 | `==` `!=` `<` `<=` `>` `>=` |
| 10 | `&&` |
| 11 | `\|\|` |

- **Unlike C,** `&`, `^` and `|` bind tighter than the compares. Thus `flags & 4 != 0` means `(flags & 4) != 0`, which is what you want.
- **As in C,** shifts bind looser than `+`: `w << 5 + 3` is `w << 8`. Write `(w << 5) + 3`.
- `as` binds tighter than unary `-`. `-x as i16` is `-(x as i16)`, which is different from `(-x) as i16` when `x` is -128.
- Compares do not chain. `a < b < c` is an error. Write `a < b && b < c`.
- Assignment (`=`, `+=`, `-=`, `&=`, `|=`, `^=`, `<<=`, `>>=`) is a statement, not an expression. There is no `++` or `--`. Write `x += 1`.

## 2.3 Declarations

```
const SCREEN = $0400               // compile-time constant, no memory
var score: u16                     // placed by the compiler, zeroed at startup
var lives: u8 = 3                  // set at startup
var p: ptr u8 @ zp                 // somewhere in zero page, guaranteed
var border: u8 @ $D020             // fixed address; I/O is volatile automatically
volatile var flag: u8 @ $C000      // RAM that something else changes
noinit var buffer: [u8; 256]       // not zeroed at startup
noinit var page: [u8; 256] @ align(256)   // at an address that is a multiple of 256
data msg = screen"GAME OVER"       // read-only bytes in the program
data ship = include_bytes("ship.bin")
data font: [u8; _] = include_bytes("font.bin")   // the length comes from the file
```

- `@` always means "located at": an address, `zp`, `align(n)`, or a named region ([3.2](03-memory.md#32-a-builds-memory-map)).
- `@ align(n)` puts a global `var` or `data` where the compiler would put it, but aligned. `n` is a power of two from 2 to 32768. Use 256 for a page-sized buffer, so that no indexed read crosses a page. Use 64 bytes for C64 sprite data and 2 KB for a character set. Alignment costs no code. The report shows the padding before the item ([10.16](10-behavior.md#1016-alignment-leaves-padding)).
- The startup code sets a global with no initial value to 0. It does not do this for a variable at a fixed address, or for a `noinit` variable. These hold what was in memory before, so set them before you read them.
- Two 16-bit variables (`u16`, `i16` or pointers) at fixed addresses cannot be one byte apart, such as `x: u16 @ $C200` and `y: u16 @ $C201`. This is an error, because code that uses both could give a wrong result. Move one of them. Two overlays of one area can have such a pair, because they are never loaded together. The compiler does not find such an overlap in array elements or struct fields, so do not make one.
- Locals (other than arrays) need an initial value. Their memory is shared with other functions, so it holds old values when the function starts.
- The compiler reads and writes volatile memory exactly as the source says. Volatile memory is I/O, `volatile` variables, all memory shared with an interrupt, and all memory accessed through a pointer. The optimizer can keep ordinary memory in registers ([10.13](10-behavior.md#1013-a-fixed-address-is-ordinary-memory-unless-it-is-io)).

**A file can fill a struct.** `include_bytes` can give the bytes of one struct, or of a `linear` array of structs. Use this for data that a tool makes:

```
struct Head { width: u8, length: u16, song: u8 }
struct Wave { x: u8, y: u8, kind: u8 }

data head: Head = include_bytes("head.bin")              // 4 bytes
linear data waves: [Wave; 2] = include_bytes("waves.bin")   // 2 records of 3 bytes
```

- The file holds the bytes as they are in memory: the fields in order, with the low byte of a 16-bit value first. A gap that `@` makes in the struct is also in the file.
- The size of the file must be exact. If it is not, the error gives both sizes.
- The compiler does not check the values. The byte of a `bool` field must be 0 or 1.
- An array of structs without `linear` is an error, because its memory has one table for each byte ([2.5](#25-arrays-structs-and-pointers)). A global `var` struct and an `indexed var` array can also get their initial values from a file.

## 2.4 Constants

A `const` is a number that the compiler knows. It takes no memory and has no code of its own. Where you use it, the compiler puts the number in, as if you wrote the number there. You can also declare a `const` inside a function. It is visible to the end of its block.

```
const SCREEN = $0400            // no type: a plain number
const BOX: u8 = 13              // a written type: checked to fit in u8
const MAX_X: u16 = 320 - BOX    // 307
const SECS: u8 = 400 / 50       // 8, though 400 does not fit in u8
const AREA = BOX * 30           // 390, a plain number
```

**Between constants, arithmetic is exact.** The compiler calculates literals and constants at compile time as whole numbers of any size, with no wrapping, whatever types the parts have. It checks only the final value, where you use it:

- `const B: u8 = BOX + 250` is an error, because 263 does not fit in `u8`. To keep the low byte on purpose, write `(BOX + 250) as u8`.
- `*`, `/` and `%` are allowed here, because the compiler does the work.
- A constant made from typed constants is a plain number unless you write a type. `AREA` above is 390, not a `u8`.

**A constant gets a runtime type only where code needs one:**

1. **From its destination**: a variable, an argument, an array element, a pointer. The value must fit there: `var s: u16 = AREA`, `p = SCREEN + 40` (a pointer needs no `as`), `var t: i8 = BOX` (13 fits in `i8`).
2. **From the operand next to it**: with `x: u8`, `x + 3` is a `u8` addition. `x + AREA` is an error, because 390 does not fit in `u8`. With `w: u16`, `w + AREA` adds 390.
3. **When nothing gives a type** (`var v = AREA`, a `for` bound): the smallest type that holds it, as for a literal. This is `u8` for 0 to 255, `u16` up to 65535, and `i8` or `i16` for negative values. Thus `var v = AREA` is a `u16`.

**What a written type adds.** The compiler checks `const BOX: u8 = 13` at its declaration, to make sure that the value fits in `u8`. After that, the constant counts as a `u8` in all places where a variable's type has an effect:

- Next to a runtime value, it helps to select the operation's type. With `x: u8` and `const BIG: u16 = 200`, `x + BIG` is a 16-bit addition. `x + 200` is an 8-bit addition.
- Signed and unsigned do not mix. With `const N: i8 = 5`, `x + N` is an error for `x: u8`, as with a variable.
- When nothing gives a type, the constant has its written type. `var v = BOX` is a `u8`, and an `i8` constant as a `for` bound makes an `i8` counter.
- **Declare an address as a pointer when you add a variable to it.** With `const SCREEN: ptr u8 = $0400`, `SCREEN + col` (`col: u8`) is a pointer to that byte of the screen. With `const SCREEN = $0400`, the constant gets the type of `col`, and 1024 does not fit in a `u8`. `SCREEN + 40`, with a constant offset, works in both cases.

A written type never makes a constant smaller. Next to a wider value, the operation is wide, and the compiler calculates the constant at that width.

**`~` and negative values get the width at which you use them.** `~$0F` means "all bits except the low four", as wide as necessary. `x & ~$0F` on a `u8` is `and #$F0`, and `w & ~$0F` on a `u16` clears the low four bits of both bytes. A typed constant does the same. A compound assignment is the same as the operation that it is short for:

```
const M: u8 = $0F
var w: u16 = $1234
var m: u8 = $0F

fn main() {
    w = w & ~M       // $1230: ~M is $FFF0 here, as ~$0F would be
    w &= ~M          // the same: 'w &= e' is 'w = w & e'
    w = w & ~m       // $0030: m is a variable, so ~m is the u8 $F0, widened to $00F0
}
```

The last line is the only place where a constant and a variable of the same type are different. A runtime `~` works on the 8 bits of its operand, and then widens the result. To clear bits of a `u16` with a variable mask, widen the mask first: `w & ~(m as u16)`.

A constant can also hold a real number (`const SCALE = 1.5`, `const K = PI / 128`), with no written type. You can use it only in compile-time code. A constant never holds an array. A table that the program reads is `data`.

## 2.5 Arrays, structs and pointers

**Arrays** take a `u8` index, which compiles to `abs,X` or `abs,Y`. The compiler keeps an array of 16-bit values as two tables, one of low bytes and one of high bytes. Thus `a[i]` stays one `lda a_lo,x` / `lda a_hi,x`. Write `linear var` for the usual interleaved layout when hardware or assembly needs it. The compiler does not check an index ([10.2](10-behavior.md#102-indexes-are-not-checked)).

**Structs** describe a memory layout, and the program always uses them in place. Structs are never copied, passed or compared. Pass a pointer or an index instead.

```
struct Vic {
    sprite0_x: u8 @ $00
    border: u8 @ $20
    background: u8 @ $21
}
var vic: Vic @ $D000               // a struct over hardware registers
vic.border = 0                     // sta $D020

struct Enemy { x: u8, y: u8, hp: u8 }
var enemies: [Enemy; 8]            // stored as one table per field
enemies[i].x = 10                  // lda #10 / ldx i / sta enemies_x,x

var e: ptr Enemy @ zp
e.hp -= 1                          // ldy #2 / lda (e),y / sec / sbc #1 / sta (e),y
```

**Nested structs, padding and array fields.** A field can be another struct, an array, or `_`. A `_` field takes space but has no name. The compiler adds the offsets at compile time, so nesting costs nothing:

```
struct Point { x: u8, y: u8 }
struct Enemy { pos: Point, hp: u8, name: [u8; 4], _: [u8; 1] }   // 8 bytes, padded with _

var boss: Enemy
boss.pos.y = 5                     // sta boss+1
boss.name[j] = 1                   // ldx j / sta boss+3,x
```

A field with `@` gives its own offset. This leaves gaps for unused hardware registers, as in `Vic` above. Fields cannot overlap. A struct can hold a pointer to its own type (`next: ptr Enemy`), but not itself.

**Arrays of structs** have three layouts. Choose one by how the program uses the array:

| Declaration | Layout | `list[i].field` |
|---|---|---|
| `var enemies: [Enemy; 16]` | One table for each byte of the record (the default) | `ldx i` / `lda enemies_pos_x,x`: the fastest. `addr(enemies)` is an error, and an array field takes only a constant index |
| `linear var shots: [Enemy; 16]` | Whole records one after another, so a `ptr Enemy` can step through them | The compiler shifts the index. Thus a variable index needs a record size of 1, 2, 4 or 8 (pad with `_`), and the whole array must be at most 256 bytes |
| `indexed var boxes: [Box; 20]` | As `linear`, with a table of record offsets | `ldx i` / `ldy boxes.offsets,x` / `lda boxes+2,y`, for any record size. The table takes one byte for each element |

Use the default unless hardware, assembly or a pointer needs whole records. A `linear` array of any size still works through a pointer and with constant indexes. When a variable index cannot work, the compiler gives an error that says what to change.

**Struct literals** give the initial bytes of a global struct, a global array of structs, or `data`. Write the struct's name, then `field = value` for each field to set. The other fields are 0. The compiler makes the tables at compile time in the array's layout, so a list of records costs the same as parallel arrays. `[T; _]` gets the length from the list, and `[u8; _]` gets it from a string. For example, `var text: [u8; _] = screen"GALAXY 00\0"` has 10 bytes. In code, assign the fields one at a time.

```
struct Line { row: u8, col: u8, text: ptr u8 }
data TITLE = screen"TITLE"
data lines: [Line; _] = [
    Line { row = 1, col = 14, text = addr(TITLE) },
    Line { row = 3 },                              // col and text are 0
]
```

**Pointers.** `addr(x)` gives a pointer to a variable, array or field. `p[i]` reads through the pointer with `(zp),Y`. There is no `*p`. Write `p[0]`. Pointer arithmetic is in bytes: `p + sizeof(Enemy)` moves one record. `as` converts any pointer to any other pointer type, at no cost. A constant pointer plus a constant is also a constant: `const COLORS: ptr u8 = SCREEN + 800`. A pointer becomes a `u16` automatically where a `u16` is expected: `var a: u16 = addr(map)`, an argument, a `[u16; n]` table. This does not occur inside an operator, so write `p as u16 == w`. A `u16` variable needs `as` to become a pointer (`w as ptr u8`). A number or constant does not. The compiler automatically puts pointers that the program dereferences in zero page.

`addr()` takes each place whose address the compiler knows. This includes an element with a constant index, and a field of such an element in a `linear` or `indexed` array:

```
var buf: [u8; 40]
linear var sprites: [Sprite; 8]

p = addr(buf[4])                   // the same as addr(buf) + 4
q = addr(sprites[2].y)             // one field of one record
```

For an index that the program calculates, write `addr(buf) + i`. An element of a split array has no single address, so `addr()` of it is an error. Split arrays are arrays of 16-bit values, and arrays of structs that are not `linear` or `indexed`.

**A read for its effect.** Some hardware does something when the program reads it, such as an interrupt flag that the read clears. `_ = e` reads the value and does not keep it. It uses no memory:

```
_ = c64.cia1.icr                   // lda $DC0D: acknowledges the timer interrupt
```

`e` must read volatile memory, read through a pointer, or call a function. Anything else is an error, because the statement would do nothing.

## 2.6 Control flow

```
if x < 10 { ... } else if x == 20 { ... } else { ... }

while lives != 0 { ... }
while true { ... }                 // the endless loop; leave with break or return

for i in 0..10 { ... }             // 0 to 9
for i in 9..=0 step -1 { ... }     // 9 down to 0
for i in n..0 step -1 { ... }      // n down to 1
for x in 0..40 step 8 { ... }      // 0, 8, 16, 24, 32
for i in -10..10 { ... }           // a signed counter: i8
for i in 0..len using X { ... }    // the counter lives in X
for _ in 0..10 { ... }             // repeat 10 times

match state {
    0 => idle()
    1, 2 => walk()
    3..=7 => attack()
    _ => {}
}

indexed match op & 3 {             // a jump table: the value is not checked
    0 => push()
    1 => pop()
    2 => add()
    3 => halt()
}
```

- The program calculates the `for` bounds one time, and the body cannot change the loop variable. The compiler selects the loop shape. When it can, it counts down with `dex` / `bne`.
- **A loop counts up unless it has a negative `step`.** The bounds never decide the direction. Thus `for i in 9..=0` is an error ("'9..=0' counts up, so it never runs. Write 'step -1' to count down"). An unsigned `n..0` is also an error, because it also can never run. A loop whose variables decide whether it runs is allowed. `for i in n..=0` runs one time when `n` is 0, and does not run otherwise.
- The counter is a `u8` unless its values need more. `0..256` counts 0 to 255 with a `u8`. The counter is a `u16` for larger values, and an `i8` or `i16` when a bound is negative or signed. A step can be a `u8` variable when the counter is a `u8` that counts up (`for m in (n << 1)..=255 step n`). A step that is 0 at runtime never ends the loop ([10.4](10-behavior.md#104-loops-with-a-step)).
- `match` works on `u8` and `i8`. A plain `match` is a chain of compares, tested in source order. `indexed match` is a jump table over the span from the lowest pattern value to the highest. It does not check a value outside the span. Thus, list every value that can occur, or mask the value (`op & 3`). There is no fall-through. For how to choose, see [11.8](11-fast.md#118-match-or-indexed-match).
- `&&`, `||` and `!` are logical: they work on `bool` and stop early when the result is known. `&`, `|`, `^` and `~` are bitwise. `x += 1` on memory is `inc x`.

## 2.7 Functions

```
fn add(a: u8, b: u8) -> u8 { return a + b }
fn plot(x: u8 using X, y: u8 using Y) { ... }
inline fn acknowledge() { c64.vic.irq_status = 1 }
```

- Parameters without `using` are fixed memory in the function. The caller stores the arguments directly into them, then calls. `using A`, `X` or `Y` passes a parameter in a register. A pair, `AX`, `AY` or `XY`, passes 16 bits.
- Results come back in A (8 bits), A and X (16 bits) or the carry (`bool`). You can write other placements: `-> u8 using Y`, `-> u16 using XY`, `-> bool using zero` or `negative`. `-> bool using overflow` (the V flag) is only for `asm fn`s and routines at a fixed address. The reason is that no instruction sets V by itself.
- `inline fn` copies the body into each caller. The compiler never does this by itself, so write `inline` where you want it. Good candidates are a very small function, and a function with one caller ([11.5](11-fast.md#115-small-functions-in-a-hot-loop-inline-fn)).
- Recursion is a compile error. For a recursive algorithm, use an array as an explicit stack.

**Routines that already exist**, such as ROM calls, have a declaration without a body, at their address. A call is a direct `jsr`:

```
fn chrout(ch: u8 using A) @ $FFD2 keeps X, Y
fn get_cursor(true using carry) -> u16 using XY @ $FFF0   // the carry is a fixed input

chrout('A')                        // lda #$41 / jsr $FFD2
```

`keeps` lists the registers that the routine does not change. The compiler trusts it ([10.6](10-behavior.md#106-promises-the-compiler-trusts)).

**`changes` lists the memory that a routine writes.** Some ROM routines have work bytes that the compiler does not know. Without `changes`, the compiler can put a variable there, and the call destroys its value. `changes` comes last, after `keeps`:

```
fn rnd() -> u8 using A @ $EFAE changes $5E..=$CD     // the Apple II's Applesoft RND
```

- Each entry is an address or a range, with commas between the entries.
- When the program uses the routine, the compiler puts no variable, parameter or temporary at those addresses. This applies to the full program, not only to the time of the call. The report shows the range: `Kept free of variables: $005E-$00CD, which rnd writes to`.
- A variable that you put there yourself with `@` and an address is your choice. The compiler gives no error.

**Routines that never return** have `-> never` in place of a return type. Examples are a return to BASIC or DOS, and the end of a ROM's interrupt code. A call is always a `jmp`:

```
fn warm_start() -> never @ $E37B

if quit { warm_start() }           // jmp $E37B
```

- Nothing after the call runs. A path that ends in the call needs no `return`, and a statement after the call gets a warning.
- `never` is only for a routine at a fixed address and for an `asm fn`. On other functions it is an error, and so is `keeps` next to it.
- The compiler trusts `never`, and does not check the stack ([10.6](10-behavior.md#106-promises-the-compiler-trusts)).
- The library's `c64.warm_start()`, `atari.exit()` and `apple2.exit()` are such routines.

**Function addresses.** `addr(f)` is a function's address, a `u16` constant. Use it to install a handler (`c64.set_irq(addr(raster))`), or for a jump table in `data`. It works for functions whose parameters are all in registers, because a call through the address cannot set memory parameters. It does not work for an `inline fn`. The compiler cannot see calls through an address. Thus the memory of such a function overlaps no other function's memory, and you must make sure that two roots do not call it at the same time ([10.6](10-behavior.md#106-promises-the-compiler-trusts)). Write a call through a variable (`jmp (v)`) in assembly. Calls through function variables in Grousy are planned, but not scheduled.

A loop with its counter in a register (`for ... using Y`) can call only functions that keep that register. A function with a body says so after its return type, and the compiler checks it. The body indexes with the other register. These are errors at the statement: a statement that needs Y (`p[i]`), a call to a function that does not keep Y, and a result in Y.

```
fn hits(o: u8) -> bool using carry keeps Y {
    return xs[o] >= limit            // indexes with X, leaves Y alone
}

for s in 0..SLOTS using Y {
    if hits(slot[s]) { ... }         // allowed: hits keeps Y
}
```

On an `asm fn`, `keeps` is a promise, as on a routine at a fixed address. An `interrupt fn` always restores its registers, so `keeps` on one is an error.

## 2.8 Flags as values

A `bool` can live in a CPU flag. This removes the step "load 0 or 1, then compare":

```
fn below_line(y: u8 using A) -> bool using carry {
    return y >= 200
}

inline asm fn fire_pressed() -> bool using zero {
    lda #$10
    bit $DC00          // joystick 2 fire: bit 4 is 0 while pressed
}

if fire_pressed() { shoot() }      // lda #$10 / bit $DC00 / bne skip
```

An empty body reads the flag that the code before it left, at no cost. This is defined only directly after an `asm` block. The `cpu` module has `carry()`, `zero()`, `negative()` and `overflow()` for this ([10.3](10-behavior.md#103-flags-after-an-asm-block)).

```
asm { jsr read_byte }              // carry set at the end of the file
if cpu.carry() { finish() }        // bcc skip, nothing more
```

## 2.9 Interrupts

`interrupt fn` saves only the registers that it changes, and ends with `rti`. It is its own root: its memory never overlaps the memory of main.

**Functions called from main and from a handler.** The compiler allows this, but the function has one set of variables, not one for each caller. Main can be inside the function when the interrupt occurs. Then the handler's call writes over main's parameters, locals and the compiler's hidden temporaries (a 16-bit sum needs one). When the handler returns, main's call continues with the handler's values. Nothing fails immediately. The bug shows only when the interrupt occurs inside that function, possibly once a minute. Thus, plan for it when you write the code. A function with no memory of its own (such as `acknowledge` above) is always safe. Otherwise, use one of these solutions:

- **Interrupts off around main's calls.** `asm { sei }`, the call, `asm { cli }`. This is simple, but the interrupt waits until `cli`. A raster interrupt that waits in this way shows on the screen.
- **`inline fn`.** Each caller gets its own copy of the code, and its variables go in that caller's frame. Thus main's copy and the handler's copy never touch. This is best for small helpers:
  ```
  inline fn next_x(x: u8) -> u8 {      // one copy in main, one in the handler
      var t = x + 1
      if t >= 160 { t = 0 }
      return t
  }
  ```
- **No memory of its own.** Parameters in registers (`using A`), loop counters with `using X` or `using Y`, and no locals. The handler saves the registers, so it is safe to share the function.
- **A second function for the handler.** Use this for all larger functions. The handler's version is often shorter, because it seldom needs everything that main needs.

The listing's frame map shows the memory that a function has. When one `interrupt fn` calls another, the called function becomes a *part*: it saves nothing and ends with `rts`. The library uses parts to combine its raster and vblank code into one handler that you install.

A handler starts with `cld` only when it can do decimal arithmetic. That is, when its code or asm blocks have `adc` or `sbc`, or when it calls anything (`jsr`). A handler without them does not change decimal mode. This is safe, because nothing in the handler depends on the mode ([10.7](10-behavior.md#107-decimal-mode-in-handlers)).

The way to install a handler depends on the machine: `c64.set_irq` and, with the KERNAL in, `c64.set_kernal_irq` and `c64.set_kernal_irq_fast` ([C64](06-c64.md#64-interrupts)), `atari.set_dli` and `atari.set_vbi` ([Atari](07-atari.md#74-interrupts)), and on the NES, `data` at the vector's address ([NES](09-nes.md#93-interrupt-vectors)). The Apple II has no interrupt source of its own, and its library has no interrupt helpers yet.

**What a call costs a handler.** Each `jsr` counts as a change to A, X and Y. Thus a handler that calls a function saves all three registers and starts with `cld`. `keeps` on the function does not change this. To save A, X and Y takes 22 cycles more in each interrupt than to save only A. There are two ways to prevent this cost: make the function an `inline fn`, or write `saves`.

**`saves` gives the list of registers.** The handler saves and restores exactly these registers:

```
import c64

var seconds: u8

fn tick() { seconds += 1 }             // changes no register

interrupt fn timer() saves A {
    _ = c64.cia1.icr                   // the read acknowledges the interrupt
    tick()
}
```

- `saves none` saves nothing. Use it for a handler that saves the registers itself, with pushes in an `asm` block at its start and pulls in one at its end. Do not use `return` between them.
- **The compiler obeys the list and does not check it.** A register that changes but is not in the list breaks the interrupted code. Read [10.6](10-behavior.md#106-promises-the-compiler-trusts) before you use `saves`.
- The build gives a warning for a register in the list that nothing in the handler changes. It gives no warning for a handler that calls a function.
- A part saves nothing, so `saves` on a part is an error.

**`excludes` names handlers that never run at the same time.** Many games have one handler for the game and a different one for the title page, and install only one at a time. The compiler does not know this. If both handlers call the same music module, the module's `private` variables are used from two roots, which is an error. `excludes` tells the compiler that the two never overlap:

```
interrupt fn game_irq() { _ = c64.cia1.icr; music.play() }
interrupt fn page_irq() excludes game_irq { _ = c64.cia1.icr; music.play() }
```

- One of the two handlers says it, and it applies in both directions. With three handlers, write it for each pair.
- It comes after `saves`. For more than one handler, put commas between the names. A handler of a different module has its module's name: `excludes title.page_irq`.
- The memory of the two handlers can then overlap. This is also a promise that the compiler does not check ([10.6](10-behavior.md#106-promises-the-compiler-trusts)).
- It tells nothing about `main`. The rules for a function that `main` and a handler share do not change.

## 2.10 Inline assembly

```
asm {
    lda score
    clc
    adc #10
    sta score
    bcc .done
    inc score+1
.done:
}

asm fn fill(value: u8 using A, count: u8 using X) {
.loop:
    sta buffer-1,x
    dex
    bne .loop
}
```

- Operands can name Grousy variables, constants, arrays, struct fields (`sta c64.vic.border`) and functions. `#name.lo` and `#name.hi` get the bytes of an address (not `<` and `>`). Through a pointer, `ldy #offset(Enemy.hp)` / `lda (e),y` names the field's offset, so you do not write the number.
- A line can call a generator, a `const fn` that writes instructions in its place ([4.3](04-compile-time.md#43-generators)).
- Labels that start with `.` are local to the block. `;` is not a comment here. Use `//`.
- The compiler finds which registers and variables a block uses, and works around them. It never changes your instructions.
- An `asm fn` (or `inline asm fn`) body can start with `var` lines for its work bytes, with no initial value and no `@`. They are the function's own locals, in its frame. Thus they share memory with functions that never run at the same time. A pointer used as `(p),y` goes in zero page. An `asm { }` statement cannot have `var` lines. Declare the variable before the block.

```
asm fn clear_row(row: ptr u8 using AY) {
    var p: ptr u8
    sta p
    sty p+1
    lda #32
    ldy #39
.loop:
    sta (p),y
    dey
    bpl .loop
}
```

**Bytes between instructions.** `.byte` puts bytes in the block, and `.word` puts 16-bit values, low byte first. Use them for a small table next to its code:

```
asm fn bit_mask(bit: u8 using X) -> u8 {
    lda .masks,x
    rts
.masks:
    .byte 1, 2, 4, 8, 16, 32, 64, 128
}
```

- A `.byte` value is a number, a constant, or one byte of an address (`name.lo`, `name.hi`). A `.word` value is a number, a constant or an address. Do not write `#` before a value. Strings are not permitted.
- The processor must not run into the bytes. Thus the line before them must be a `jmp`, `rts`, `rti` or `jsr`, or more bytes. A jump or a branch to the label of the bytes is an error.
- After a `jsr`, the bytes are arguments for the routine. The routine must read them and return after them. ProDOS on the Apple II takes its arguments in this way, and `apple2.exit` is an example.

**Indirect jumps.** The 6502 reads the wrong high byte for `jmp (vector)` when the address of the vector ends in `$FF`. The compiler gives an error when a named vector is at such an address. It does not check an address that you write as a number, such as `jmp ($10FF)`.

## 2.11 Modules

```
import c64
import text
import sprites(COUNT = 24)         // a module parameter, set by the main file

fn main() {
    text.put(c64.SCREEN, addr(title), len(title))
}
```

- `import name` loads `name.grousy`. It looks in the target's platform package first (`platforms/c64/` in a C64 build), then in the standard library (`lib/`), then in your program's folder. Thus `import io` is the C64's `io` in a C64 build and the Apple II's in an Apple II build. You always use a name with its module name: `text.put`.
- Your own module cannot have the name of a library module. A `random.grousy` or `io.grousy` next to your program is an error when you import it, and the error names both files. Rename your module. (A main file can have any name, because no file imports it.)
- `private` before a declaration hides it from other modules.
- Modules can import each other. You can use declarations in any order, also across modules. For example, `const KINDS: u8 = len(star_char)` works wherever `star_char` is declared. Only a constant that depends on itself is an error.
- You cannot import the main file. Put what other modules need from it in a module that they both import.
- The compiler compiles only what your program gets to. An unused import adds no bytes.
- An `if` on a constant compiles only the branch that the program takes. The compiler leaves out a function that only the other branch calls, with no code and no memory. Thus a module option that is off costs nothing:

```
const DEBUG = false

fn main() {
    if DEBUG { show_timings() }    // no code, and show_timings is not compiled
}
```
- A module can take parameters in a header line, `module sprites(COUNT: u8 = 32, FLICKER: bool = false)`. It can check them at compile time with `assert COUNT >= 8, "message"`.

**Programs for several machines.** Keep the shared modules in one folder. Put each machine's own modules in a subfolder with the target's name (`c64`, `atari`, `apple2`, `nes`, or the name of a package):

```
game/
  main.grousy  game.grousy          // shared: main.grousy is for targets with the default memory layout
  c64/       video.grousy
  apple2/    video.grousy  main.grousy
```

- In a shared file, `import video` finds `c64/video.grousy` in a C64 build and `apple2/video.grousy` in an Apple II build. A file in a platform folder imports as if it were in the folder above. Thus `apple2/main.grousy` can `import game`. The compiler never searches the folder of a different platform. Build every target that you support, because a function missing from one machine's module shows only in that build.
- **Put the program in a shared module, with a small main file.** You cannot import the main file, and only the main file can put modules in overlays or banks. `main.grousy` calls the shared game:

```
import game

fn main() {
    game.run()
}
```

Each machine is a build in the project file ([1.2](01-getting-started.md#12-targets-and-project-files)). The memory map belongs to the build. Thus machines that differ only in their maps share the main file. Here the Apple II build keeps the program off the hi-res pages:

```jsonc
"main": "main.grousy",
"output": "game",
"builds": {
  "c64":    { "target": "c64" },
  "apple2": { "target": "apple2",
              "memory": { "program": [ "$0800..=$1FFF", "$6000..=$BEFF" ] } }
}
```

A machine whose main file puts modules in overlays or banks has its own main file, `apple2/main.grousy` or `nes/main.grousy`. Its build names that file with its own `main`. `grousy grousy.json` builds every machine. `examples/smashy-smashy/` is a complete game built in this way. Its Apple II main file puts a module in an overlay, and its NES main file puts modules in banks. [14. A game for several machines](14-several-machines.md) shows the full method: what to share, what each machine's modules supply, and how to keep the game's speed on every machine.

## 2.12 Encodings

A game with its own character set says which byte each character is, and its text stays readable. The name of the encoding is then a prefix, such as `screen`:

```
encoding hud {
    ' '       = 0
    '0'..='9' = 1               // a range: consecutive bytes from 1, so '0' + digit is the digit
    'S' = 11, 'C' = 12, 'O' = 13, 'R' = 14, 'E' = 15
    '♥'       = 16
}

data LABEL = hud"SCORE"         // 11, 12, 13, 14, 15
screen_row[i] = hud'0' + digit
```

- `encoding hud: screen { '♥' = $53 }` starts from a different encoding, built in or your own, and changes or adds the characters that it lists.
- A character that the encoding does not list is an error. The error suggests `\$NN`, a raw byte. Write a range with `..=`. A range always goes up.
- `default encoding hud` in the main file makes it the encoding of every literal without a prefix, in the main file and in your own modules. Library modules keep the platform's encoding, so a program's default never changes their text.
- To use an encoding from a module, write the module's name: `font.hud"HI"`. Thus a font and its encoding can be in one file (`examples/c64/hudfont.grousy`, used by `statusline.grousy`). `private encoding` keeps an encoding inside its module.
- You cannot use an encoding's name for anything else in the file. This includes a `chr` area.
- The NES has no character set, so a NES program always declares an encoding ([NES](09-nes.md)). An encoding takes no memory and costs nothing at runtime.

The built-in encodings:

| Encoding | Machine | Notes |
|---|---|---|
| `petscii` | C64 | The C64's default. Upper case and graphics. `a`-`z` give the same codes as `A`-`Z` |
| `petscii_mixed` | C64 | The lower/upper-case character set |
| `screen`, `screen_mixed` | C64 | Screen codes, to write directly to screen memory |
| `atascii` | Atari | The Atari's default |
| `atari_screen` | Atari | The Atari's screen (internal) codes |
| `apple2` | Apple II | The Apple II's default: ASCII with bit 7 set, which COUT prints and screen memory shows |

## 2.13 Built-ins

| Built-in | Meaning |
|---|---|
| `addr(x)` | Pointer to a variable, field, array, or element with a constant index. Address of a function |
| `sizeof(T)` | Size of a type in bytes |
| `len(a)` | Length of an array or string, a constant |
| `offset(T.field)` | Offset of a field from the start of a struct, a constant: `offset(Enemy.pos.x)` |
| `include_bytes("file")` | A file's bytes as the initial value of `data`, also of a struct or a `linear` array of structs ([2.3](#23-declarations)). The path is relative to the source |
| `repeat(v, n)` | An array of `n` copies of `v`, only in compile-time code: `data spaces: [u8; 40] = repeat($20, 40)` |

The math functions of compile-time code are in [4.1](04-compile-time.md#41-const-fn).
