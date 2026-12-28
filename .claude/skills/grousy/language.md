# The Grousy language in brief

Each example is a whole program that compiles. The full rules are in the Grousy repository's
`docs/spec-v0.md`; `docs/guide.md` is the user guide.

## 1. Source text

- Files are UTF-8, extension `.grousy`. Comments `//` and `/* */`.
- A statement ends at a newline; `;` is optional and separates statements on one line. A newline
  inside `( )` or `[ ]` does not end a statement. A `{` may be on the header's line or the next.
- A line that ends with a binary operator continues: split a long condition after `&&`, not
  before it. A line that starts with one (`&& y < 8`) is an error that says to move the operator up.
  `-` and `+` at the start of a line begin a new value (`-1 =>` in a `match`).
- Literals: `200`, `$C000`, `0b1010_0101`, `'A'` (PETSCII), `"TEXT"`, `true`, `false`. A literal
  takes its type from where it is used; one that does not fit is an error (`300` into a `u8`).
- Strings are PETSCII; `screen"HI"` gives screen codes, `petscii_mixed"Hi"` the lower-case set. No
  terminator unless written: `"HI\0"`.
- A game with its own font declares an encoding at the top level, then uses its name as a prefix:
  `encoding tiles { '0'..='9' = $00, 'A'..='Z' = $0A, ' ' = $24 }`, then `tiles"SCORE"`, `tiles'0' + n`.
  `encoding hud: screen { '♥' = $53 }` starts from another encoding. A module's encoding is
  `font.tiles"HI"`. `default encoding tiles` in the main file applies it to every unprefixed literal
  of the program's own files (library modules keep PETSCII). A character the encoding lacks is an
  error; write it as `\$NN`. See `examples/c64/statusline.grousy`.

## 2. Types and arithmetic

| Type | Size | Notes |
|---|---|---|
| `u8`, `i8` | 1 | the default numeric types |
| `u16`, `i16` | 2 | little endian; `w.lo`, `w.hi` are the bytes |
| `bool` | 1 | 0 or 1 in memory; can live in a flag (section 9) |
| `ptr T` | 2 | an address; `ptr u8`, `ptr Enemy` |
| `[T; N]` | | array, N from 1 to 256 |

- Operators: `+ - & | ^ ~ << >>`, compares `== != < <= > >=`, logical `&& || !` (on `bool`, short
  circuit). Assignments `= += -= &= |= ^= <<= >>=`. No `++`, no `*p`, no `?:`.
- Precedence, tightest first: `as`; unary `- ~ !`; `* / %`; `+ -`; `<< >>`; `&`; `^`; `|`; the
  compares; `&&`; `||`. Unlike C, `flags & 4 != 0` is `(flags & 4) != 0`. As in C, `w << 5 + 3`
  is `w << 8`: write `(w << 5) + 3`. Compares do not chain (`a < b < c` is an error).
- Calls and reads of `volatile` memory in one statement run left to right: in
  `(rand_below(4) + 1) << 2 | rand_below(4)` the left call runs first, in `f(g(), h())` `g` runs
  before `h`, and in `a[f()] = g()` `f` runs first. The exception: a plain variable that a call in
  the same statement changes. In `x = seed + next()` where `next` changes `seed`, the old or the
  new `seed` may be added; write the call into a local first (`var n: u8 = next()`).
- Everything wraps; `u8 + u8` is a `u8`. `u8` mixed with `u16` widens to `u16`.
- `as` converts: `w as u8` (low byte), `b as u16`, `x as i8` (same bits), `p as u16`, `p as ptr Enemy`.
  A pointer becomes a `u16` by itself where a `u16` is expected (`var a: u16 = p`, an argument, a
  return value), but not inside an operator (`w + p` is an error). `as` binds tighter than any operator. There is no `u8 as bool`: write `x != 0`.
- Signed and unsigned operands cannot be mixed: cast one side.
- `>>` on a signed value keeps the sign and rounds down (`-3 >> 1` is `-2`).
- `*`, `/`, `%` only in constant expressions. Shift counts are constants.
- A constant expression (literals and constants, typed or not) is computed exactly and checked only
  where it is used: with `const BOX: u8 = 13`, `const MAX_X: u16 = 320 - BOX` is 307, and
  `CHARSET + FIRST * 8` converts to a pointer. Next to a runtime value, a typed constant helps choose
  the operation's type like a variable of its type (`x + BOX` is a `u8`, `w + BOX` a `u16`), and the
  constant part is computed at that width (`w + BOX * 30` adds 390; `x + BOX * 30` is an error).
  `~$0F` is as wide as what it is used with: `x & ~$0F` is `and #$F0`, `w & ~$0F` keeps `$FFF0`.
  A constant has a type only if its declaration writes one: `const AREA = BOX * 30` is plain 390.

```grousy
// arith.grousy
import math

var row: u8 = 7
var col: u8 = 3
var offset: u16
var product: u16
var q: u8
var r: u8
var low: u8

fn main() {
    var w: u16 = row
    offset = (w << 5) + (w << 3) + col      // row * 40 + col
    product = math.mul8(row, col)            // a library call: its cost is visible
    q = math.div8(200, row)
    r = math.remainder8                      // div8 leaves the remainder here
    low = offset as u8
}
```

```console
$ grousy run --target c64 arith.grousy --dump offset --dump product --dump q --dump r --dump low
Main returned: 585 cycles (533 in main)
A=$1B X=$00 Y=$C3 SP=$FF PC=$0831
offset $0007 u16 = 283 ($011B)
product $0009 u16 = 21 ($0015)
q $000B u8 = 28 ($1C)
r $000C u8 = 4 ($04)
low $000D u8 = 27 ($1B)
```

## 3. Declarations

```grousy
// decl.grousy
const SCREEN = $0400               // a constant: no memory
const WIDTH: u8 = 40

var score: u16                     // placed by the compiler, zeroed at startup
var lives: u8 = 3                  // set at startup
var p: ptr u8 @ zp                 // somewhere in zero page, guaranteed
var border: u8 @ $D020             // a fixed address; I/O is volatile by itself
volatile var flag: u8 @ $C000      // RAM that something else changes
noinit var buffer: [u8; 256]       // not zeroed at startup
data msg = screen"GAME OVER"       // read-only bytes in the program
data table: [u8; 4] = [1, 2, 4, 8]

fn main() {
    var count: u8 = 0              // a local needs an initial value
    p = SCREEN
    for i in 0..len(msg) {
        p[i] = msg[i]
        count += 1
    }
    score = count as u16 + table[3]
    buffer[0] = WIDTH
    border = lives + buffer[0]
}
```

- `@` always means "located at": an address, `zp`, `align(n)`, or a region of the build's `"memory"` map in `grousy.json`.
  `@ buffers + $100` places it at that offset from the region's start (on the NES also in a `chr`
  area); the others in the region are placed in order, and overlapping is an error.
- Two 16-bit variables (`u16`, `i16`, a pointer) at fixed addresses one byte apart are an error. The same address for
  both, or a `u8` on one of the bytes, is fine.
- An operation on a volatile 16-bit variable reads both bytes, low byte first, `w >> 8` and `w << 8` too. For one
  byte write `w.lo`, `w.hi` or `w as u8`.
- `@ align(n)` puts a global `var` or `data` where the compiler would, but at a multiple of `n` (a
  power of two, 2 to 32768): `noinit var chars: [u8; 2048] @ align(2048)`, `@ align(64)` for sprite
  data. No code; up to `n - 1` bytes of padding, which the report shows (`Aligned chars: $3000
  (@ align(2048)), 200 bytes of padding before it`). Not on locals, never in zero page (so not on a
  pointer that is dereferenced); in an overlay the padding is in its file.
- Globals with no initial value are zeroed at startup, so `x = 0` at the start of `main` costs nothing. A
  variable at a fixed address (`@ $C000`) is not: set it yourself.
- A local's memory is shared with functions that never run at the same time, so it holds leftovers on
  entry: scalars need an initial value. Local arrays do not, and hold leftovers.
- A `const` may be declared inside a function too; it is visible to the end of its block. No local or
  constant may reuse a name that is visible there (a parameter, an enclosing local, a top-level name).
- `noinit` skips the zeroing (not on locals, `data` or fixed addresses).
- `data` cannot be written. `include_bytes("ship.bin")` loads a file: `data ship = include_bytes("ship.bin")`.
- `[u8; _]` takes the length from the value, for a global `var` or `data` with a list, a string or a file:
  `data script: [u8; _] = [3, 1, 4]`, `data font: [u8; _] = include_bytes("font.bin")`.
- **A file may fill a struct, or an array of structs with `linear`:** `data head: Head = include_bytes("head.bin")`,
  `linear data waves: [Wave; _] = include_bytes("waves.bin")`. The file is the bytes in memory: the fields at their offsets,
  16-bit values low byte first, a gap from `@` included, and in an array field of 16-bit values all the low bytes, then all the
  high ones. Its size must be exact, and no value is checked (a `bool`'s byte must be 0 or 1). Without `linear` an array of
  structs is one table per byte, so a file of records is an error.
- An initial value may hold addresses, filled in when the program is placed: `addr()` of a global, data,
  a field of a struct global, an element with a constant index or a function, alone, plus or minus a constant, or its `.lo` / `.hi`:
  `data rows: [ptr u8; 2] = [addr(map), addr(map) + 40]`, `data jlo: [u8; 1] = [(addr(f) - 1).lo]`.

## 4. Arrays

- `a[i]` with `i: u8` is `lda a,x` or `lda a,y`. A constant index is a fixed address (`lda a+3`).
- An index wraps: with `head = 255`, `buf[head + 1]` is `buf[0]`. The program never checks it;
  `grousy run` reports an index outside its array (section 1 of `SKILL.md`).
- Arrays of `u16` (and pointers) are stored as two tables, low bytes and high bytes, so `a[i]` is
  `lda a,x` / `lda a+n,x`. `linear var pts: [u16; 32]` stores them interleaved, for hardware or
  assembly that needs it, and costs an `asl` per index.
- A byte array may be longer than 256 (`var map: [u8; 2048]`, or `data` from `include_bytes`), but it
  cannot be indexed: use a pointer, `var p: ptr u8 = addr(map) + 256`, then `p[44]` is byte 300.
- `len(a)` is the length, a constant.

```grousy
// ring.grousy
var buf: [u8; 256]
var head: u8 = 255
var speeds: [u16; 8]
var total: u16

fn main() {
    buf[head + 1] = 42               // wraps to buf[0]
    for i in 0..8 { speeds[i] = (i as u16) << 8 }
    for i in 0..8 { total += speeds[i] }
}
```

```console
$ grousy run --target c64 ring.grousy --dump 'buf:2' --dump total --dump speeds
Main returned: 3217 cycles (472 in main)
A=$1C X=$08 Y=$C3 SP=$FF PC=$082D
buf $0910 [u8; 256] (2 bytes):
  $0910  2A 00
total $0003 u16 = 7168 ($1C00)
speeds $0900 [u16; 8] (16 bytes):
  $0900  00 00 00 00 00 00 00 00 00 01 02 03 04 05 06 07
```

A dump of a `u16` array shows its memory: the 8 low bytes, then the 8 high bytes. Element `i` is
low byte `i` plus 256 times high byte `i`: here `speeds[3]` is `$00` + 256 × `$03` = 768. An
array of structs is dumped the same way, one table per field byte.

## 5. Structs

A struct is a memory layout, always used in place: there is no struct assignment, parameter, return
value or comparison, and a struct literal is only an initial value (below). Use it as a variable, at
a fixed address (hardware registers), as an array of structs (stored as one table per field:
`enemies[i].x` is `lda enemies_x,x`) or through a pointer (`e.hp` is `ldy #2 / lda (e),y`).

```grousy
// structs.grousy
struct Enemy { x: u8, y: u8, hp: u8 }

struct Vic { border: u8 @ $20, background: u8 @ $21 }   // @ is the field's offset
var vic: Vic @ $D000

const COUNT = 8
var enemies: [Enemy; COUNT]
var player: Enemy
var alive: u8

fn hurt(e: ptr Enemy) {
    if e.hp != 0 { e.hp -= 1 }
}

fn main() {
    for i in 0..COUNT {
        enemies[i].x = (i << 4) + 24
        enemies[i].hp = 2
    }
    player.hp = 3
    hurt(addr(player))
    for i in 0..COUNT {
        if enemies[i].hp != 0 { alive += 1 }
    }
    vic.border = player.hp
}
```

```console
$ grousy run --target c64 structs.grousy --dump alive --dump 'player:3'
Main returned: 728 cycles (442 in main)
A=$02 X=$08 Y=$08 SP=$FF PC=$081F
alive $0002 u8 = 8 ($08)
player $0918 Enemy (3 bytes):
  $0918  00 00 02
```

- Fields may be nested structs and arrays: `name: [u8; 8]`, `pos: Point`. Padding fields are named `_`.
- `p[i]` on a struct pointer is not allowed (it would need a multiply); step it with
  `p = p + sizeof(Enemy)`, or use an array of structs.
- `offset(Enemy.hp)` is a field's offset in bytes, a constant like `sizeof`, also nested
  (`offset(Enemy.pos.y)`); in assembly through a pointer: `ldy #offset(Enemy.hp)` / `lda (p),y`.
- `linear var list: [Enemy; 20]` stores whole records (for a pointer to walk); a variable index into
  it needs a struct size of 1, 2, 4 or 8. `indexed var list: [Enemy; 20]` adds an offset table so any
  size works. Plain arrays of structs need neither.

A global struct, a global array of structs, and `data` may start with **struct literals**: the
struct's name, then `field = value` for the fields to set (the others are 0). The bytes are built at
compile time, in the array's layout, so a table of records costs what the parallel arrays would.
Values are anything an initial value allows: constants, `addr()` forms, a list or string (or an
array from a `const fn`, of the field's length) for an array field, a nested literal. In code, or as a local's initial value, a struct literal is an error:
assign the fields one by one.

```grousy
// lines.grousy
struct Line { row: u8, col: u8, text: ptr u8 }

data TITLE = screen"TITLE"
data HELP = screen"HELP"
data lines: [Line; _] = [
    Line { row = 1, col = 14, text = addr(TITLE) },
    Line { row = 3, text = addr(HELP) },          // col is 0
]
var player = Line { row = 12, col = 20 }
var cols: u8

fn main() {
    for i in 0..len(lines) { cols += lines[i].col }
    cols += player.col
}
```

```console
$ grousy run --target c64 lines.grousy --dump cols --dump lines
Main returned: 67 cycles (54 in main)
A=$22 X=$02 Y=$C3 SP=$FF PC=$0815
cols $0002 u8 = 34 ($22)
lines $0837 [Line; 2] (8 bytes):
  $0837  01 03 0E 00 2E 33 08 08
```

The dump shows the tables of the array: the rows (`01 03`), the columns (`0E 00`), then the low and
high bytes of the text pointers.

## 6. Pointers

- `addr(x)` gives a pointer to a variable, an array, a field of a struct variable or an element with a constant
  index: `addr(buf[4])`, and in a `linear` or `indexed` array of structs `addr(list[2])` and `addr(list[2].y)`. It is a
  constant address, at no cost. With an index known only at run time write `addr(buf) + i`. A number converts
  to a pointer without `as`: `var p: ptr u8 = $0400`.
- `p[i]` reads and writes through it (`lda (p),y`); `p[0]` is the pointed-to byte. On a `ptr u16`
  the index counts elements.
- Arithmetic is in bytes: `p + 1`, `p += 256` (`inc p+1`), `p - q` gives a `u16`.
- `.lo` and `.hi` are not allowed on pointers (`p.name` is a struct field): write `(p as u16).hi`.
  On `addr(...)`, alone or plus or minus a constant, they are the address bytes: `addr(map).lo` is
  `lda #<map`, `(addr(map) + 299).hi` is `lda #>(map+299)`.
- Pointer arithmetic puts the pointer first: `p + n`. `n + p` with a runtime `n` is an error.
- A pointer that is dereferenced is placed in zero page automatically.

```grousy
// fill.grousy
fn fill(dst: ptr u8, value: u8, pages: u8) {
    for _ in 0..pages {
        for j in 0..=255 using Y { dst[j] = value }
        dst += 256
    }
}

fn main() {
    fill($C000, $AA, 2)
}
```

```console
$ grousy run --target c64 fill.grousy --dump '$C000:4' --dump '$C1FC:4' --dump '$C200:1'
Main returned: 5703 cycles (5695 in main)
A=$AA X=$02 Y=$00 SP=$FF PC=$0811
$C000 (4 bytes):
  $C000  AA AA AA AA
$C1FC (4 bytes):
  $C1FC  AA AA AA AA
$C200 (1 byte):
  $C200  20
```

## 7. Control flow

```grousy
// flow.grousy
var state: u8 = 3
var hits: u8
var log: [u8; 16]
var n: u8

fn main() {
    if state < 10 { hits = 1 } else if state == 20 { hits = 2 } else { hits = 3 }

    for i in 0..10 { log[i] = i }          // 0 to 9
    for _ in 9..=0 step -1 { n += 1 }      // 9 down to 0: 10 times
    for _ in 0..40 step 8 { n += 1 }       // 0, 8, 16, 24, 32
    for i in 0..8 using X { log[i] += 1 }  // the counter is in X
    for _ in 0..3 { n += 1 }               // no counter needed

    var k: u8 = 0
    while true {                           // the only endless loop; leave with break or return
        k += 1
        if k == 5 { continue }
        if k >= 7 { break }
    }

    match state {
        0 => hits += 10
        1, 2 => hits += 20
        3..=7 => hits += 30
        _ => {}
    }
}
```

```console
$ grousy run --target c64 flow.grousy --dump hits --dump n --dump 'log:10'
Main returned: 741 cycles (557 in main)
A=$1F X=$00 Y=$12 SP=$FF PC=$0825
hits $0003 u8 = 31 ($1F)
n $0004 u8 = 18 ($12)
log $08A5 [u8; 16] (10 bytes):
  $08A5  01 02 03 04 05 06 07 08 08 09
```

- There is no C-style `for (;;)` and no `do`/`until`. `a..b` excludes `b`, `a..=b` includes it.
- `for` bounds are evaluated once, and the counter is read-only in the body. A counter is `u8`
  (`u16` if a bound needs it). It counts up unless a negative `step` is written: `9..=0` and an
  unsigned `n..0` are errors, written `9..=0 step -1`, `n..0 step -1`; an unsigned `n..=0` counts
  up too, so it runs once when `n` is 0 and never otherwise. A negative constant or a
  signed bound makes it `i8` (`i16` if the bounds do not fit): `for i in -10..10`,
  `for i in n..=0 step -1` with `n: i8`. A signed counter takes
  only a constant step, and an unsigned variable bound must be converted (`-5..n as i8`).
- `match` works on `u8` and `i8` (for a `u16`, match `.lo` or `.hi`). Patterns are constants, lists
  `1, 2` and inclusive ranges `3..=7`; `_` is last. One arm per line, no fall-through. A value no
  pattern lists skips the match.
- `indexed match` is a jump table over the span from the lowest to the highest pattern. A value
  outside the span is not checked and jumps to garbage: list every value that can occur, or mask it.
  `grousy run` reports such a value and stops there.

```grousy
// dispatch.grousy
var acc: u8
var ops: [u8; 4] = [0, 1, 1, 3]

fn main() {
    for i in 0..4 {
        indexed match ops[i] & 3 {
            0 => acc = 1
            1 => acc += acc
            2 => acc = 0
            3 => acc += 100
        }
    }
}
```

```console
$ grousy run --target c64 dispatch.grousy --dump acc
Main returned: 206 cycles (193 in main)
A=$68 X=$04 Y=$03 SP=$FF PC=$0815
acc $0002 u8 = 104 ($68)
```

## 8. Functions

```grousy
// calls.grousy
var t: [u8; 200]
var r: u8

fn add(a: u8, b: u8) -> u8 { return a + b }    // plain parameters: memory, the caller stores them
fn bump(i: u8 using X) { t[i] += 1 }            // a register parameter: inc t,x
fn above(y: u8) -> bool { return y >= 200 }     // a bool comes back in the carry
inline fn twice(v: u8) -> u8 { return v << 1 }  // copied into each caller

fn main() {
    r = add(40, 2)
    bump(r)
    if above(r) { r = 0 }
    r = twice(r)
}
```

```console
$ grousy run --target c64 calls.grousy --dump r
Main returned: 2110 cycles (94 in main)
A=$54 X=$2A Y=$C3 SP=$FF PC=$081F
r $0002 u8 = 84 ($54)
```

- Results: 8 bits in A, 16 bits in A (low) and X (high), `bool` in the carry. Other placements:
  `-> u8 using Y`, `-> u16 using XY`, `-> bool using zero`, `using negative`, `using overflow`.
- Parameters `using A`, `X` or `Y`; 16-bit ones `using AX`, `AY` or `XY` (low byte first).
- Recursion is an error. Function addresses: `addr(f)` is a `u16` constant (for vectors and tables).
- `_ = e` reads a value that is not wanted, for hardware that acts on a read: `_ = c64.cia1.icr` is one `lda`, with no
  memory. `e` reads volatile memory, reads through a pointer or calls a function; anything else is an error.
- `inline fn` has no `jsr`/`rts`; its locals go in each caller's frame. A pointer parameter that the body does not
  assign, given `addr(x)` or a constant address (plus or minus a constant), is no pointer at all: `p[i]` is `x` indexed
  directly and `p.lo` is `x`'s own byte. So a small helper that takes addresses costs what the same code in place does.
- `keeps X` after the return type (`fn hits(o: u8) -> bool keeps Y { ... }`) promises the body leaves
  X alone, so a `for ... using X` loop may call it. The compiler checks it on `fn` and `inline fn`
  (the body indexes with the other register; a statement that needs X is an error); on `asm fn` it
  is a promise. Nothing is saved and restored.
- **Routines at a fixed address** (the KERNAL) are declared without a body; a call is one `jsr` (`jmp` in last place).
  Parameters must be registers. A constant in a parameter's place is passed on every call.
  `keeps` lists the registers the routine leaves alone (a promise the compiler trusts):

```grousy
// kernal.grousy
fn chrout(ch: u8 using A) @ $FFD2 keeps X, Y
fn plot(false using carry, row: u8 using X, col: u8 using Y) @ $FFF0

data hello = "HELLO"

fn main() {
    plot(2, 5)
    for i in 0..len(hello) using X { chrout(hello[i]) }
}
```

```console
$ grousy run --target c64 kernal.grousy --screen
Main returned: 112 cycles (104 in main)
A=$4F X=$05 Y=$05 SP=$FF PC=$0811
Printed:
  HELLO
Screen ($0400, 40 x 25):
  |                                        |
  |                                        |
  |     HELLO                              |
...
```

A ROM routine with work bytes of its own lists them last, with `changes`:
`fn rnd() -> u8 using A @ $EFAE changes $5E..=$CD, $FB`. While the program uses the routine, the compiler places no
variable there, for the whole program. Without it the compiler assumes that the routine writes to none of the
program's memory. It is a promise, as `keeps` is.

The `c64` module already declares `c64.chrout`, `c64.print`, `c64.getin`, `c64.cursor`.

- **A routine that never returns** has `-> never` in place of a return type, on a routine at a fixed
  address or an `asm fn` (an error on any other function, and with `keeps`). A call is a `jmp`, nothing after it
  runs (a statement there gets a warning), and the function that calls it needs no `return`. The stack is
  yours to get right: the end of a ROM's interrupt code is called only from the handler itself.
  `atari.exit()`, `apple2.exit()`, `c64.warm_start()` and the `c64.kernal_irq_` routines are such routines.

```grousy
// leave.grousy
var errors: u8 = 1

fn warm_start() -> never @ $E37B        // c64 has it too: back to BASIC
asm fn halt(code: u8 using A) -> never {
.stay:
    sta $D020
    jmp .stay
}

fn check(limit: u8) -> u8 {
    if errors < limit { return errors }
    halt(2)                             // jmp halt: no 'return' is needed after it
}

fn main() {
    if check(3) != 0 { warm_start() }   // jmp $E37B
}
```

- **Back to BASIC** on the C64 is `c64.warm_start()`, from anywhere in main's code. BASIC uses zero page `$02`-`$8F`,
  where the compiler puts variables, so save and restore what the program used there, or keep the program
  out of it (`"zeropage": [ "$FB..=$FE" ]` in the build's `"memory"`). When `main` returns, the program stops in an
  endless loop.

## 9. Flags as values

```grousy
// flags.grousy
import cpu

var count: u8
var value: u8 = $41

inline asm fn ready() -> bool using overflow {
    bit value            // V is bit 6 of value
}

fn is_letter(c: u8) -> bool using carry {
    return c >= 'A' && c <= 'Z'
}

fn main() {
    if ready() { count = 1 }               // one bit and one bvc
    if is_letter(value) { count += 10 }

    asm {
        lda value
        cmp #$40
    }
    if cpu.carry() { count += 100 }   // the carry the asm block just left
}
```

```console
$ grousy run --target c64 flags.grousy --dump count
Main returned: 91 cycles (73 in main)
A=$6F X=$5A Y=$C3 SP=$FF PC=$0819
count $0002 u8 = 111 ($6F)
```

- An `inline asm fn` with a flag result is a test with no call: `if f()` is the instructions and one
  branch.
- `cpu.carry()`, `cpu.zero()`, `cpu.negative()`, `cpu.overflow()` read a flag at no cost, but only as
  `if f()`, `while f()` or `v = f()` (also with `!`) right after an `asm` block. After Grousy code the
  flags are unspecified.

## 10. Inline assembly

```grousy
// asm.grousy
var score: u16 = 250
var buffer: [u8; 16]

asm fn fill(value: u8 using A, count: u8 using X) {
.loop:
    sta buffer-1,x
    dex
    bne .loop
}

inline asm fn min(a: u8 using A, b: u8 using X) -> u8 {
    var tmp: u8          // work variables come first, with no initial value
    stx tmp
    cmp tmp
    bcc .done
    lda tmp
.done:
}

fn main() {
    asm {
        lda score
        clc
        adc #10
        sta score
        bcc .done
        inc score+1
    .done:
    }
    fill(7, 16)
    buffer[0] = min(buffer[1], 3)
}
```

```console
$ grousy run --target c64 asm.grousy --dump score --dump 'buffer:2'
Main returned: 400 cycles (219 in main)
A=$03 X=$03 Y=$C3 SP=$FF PC=$0823
score $0002 u16 = 260 ($0104)
buffer $0850 [u8; 16] (2 bytes):
  $0850  03 07
```

- `asm { }` is a statement; `asm fn` is a whole function in assembly with a typed signature (an
  `rts` is added unless it ends in `rts`, `rti` or `jmp`, or in bytes after one); `inline asm fn` is
  copied in place of the `jsr`, with register parameters only.
- **Decimal arithmetic is `bcd`, or a whole sum in `asm`:** `sed`, every `adc` or `sbc`, and `cld` in one block. Grousy's
  operators are binary, and after `sed` they can give wrong results: some of their code is `adc` or `sbc`, some is
  not (`x += 1` is `inc`, so `$09 + 1` gives `$0A`). The compiler does not warn about it.
- An `asm fn` or `inline asm fn` may start with `var` lines (no initial value, no `@`): its work
  variables. In an `asm fn` they are its locals, in its frame and shared with functions that never
  run at the same time; in an `inline asm fn` they go in each caller's frame. A pointer used as
  `(p),y` is placed in zero page. An `asm { }` statement has none: declare the variable before it.
- Operands may name Grousy variables, constants, arrays, functions and struct fields (`sta c64.vic.border`).
  A name is its address: `score+1` is the high byte. `#name.lo` / `#name.hi` take an address's bytes
  (not `<` / `>`). An immediate is -128 to 255 or a byte of an address.
- Labels starting with `.` are local to the block. One instruction per line. `//` comments; `;` is
  an error. `asl a` (or `asl`) is the accumulator.
- `jsr f` works for a Grousy function whose parameters are all registers.
- `.byte` and `.word` lines place bytes between the instructions, for a table next to its code or for
  arguments that a routine reads after its `jsr` and returns past (ProDOS's MLI: `jsr $BF00`,
  `.byte command`, `.word list`). A `.byte` operand is -128 to 255 or `name.lo` / `name.hi`; a `.word`
  operand is -32768 to 65535 or an address (a name, `name+3`, a `.label`), low byte first. No `#`, no strings.
- The line before a bytes line must be `jsr`, `jmp`, `rts`, `rti` or another bytes line, and nothing may
  jump to a label that bytes follow. So the `.byte $2C` trick to skip an instruction is an error.

```grousy
// bytes.grousy
var bits: u8

asm fn bit_of(n: u8 using X) -> u8 {
    lda .bits,x
    rts
.bits:
    .byte 1, 2, 4, 8, $10, $20, $40, $80
}

fn main() {
    bits = bit_of(3) | bit_of(7)
}
```

```console
$ grousy run --target c64 bytes.grousy --dump bits
Main returned: 64 cycles (51 in main)
A=$88 X=$07 Y=$C3 SP=$FF PC=$0815
bits $0002 u8 = 136 ($88)
```

- The compiler works out which registers and variables a block uses and works around it. It never
  changes your instructions; a branch out of range is an error.

## 11. Interrupts

```grousy
// irq.grousy
import c64

var band: u8

interrupt fn raster() {
    c64.vic.irq_status = 1                 // acknowledge
    band += 1
    c64.vic.border = band & 7
}

fn main() {
    c64.kernal_off()                       // KERNAL out, interrupts held off
    c64.set_irq(addr(raster))
    c64.vic.control1 = c64.vic.control1 & $7F
    c64.vic.raster = 50
    c64.vic.irq_enable = 1
    c64.interrupts_on()
    while band < 3 { }                     // band is volatile: main and the handler use it
}
```

```console
$ grousy run --target c64 irq.grousy --irq 20000 --dump band
Main returned: 60072 cycles (60053 in main), 3 interrupts
A=$03 X=$6C Y=$08 SP=$FF PC=$0819
band $0004 u8 = 3 ($03)
```

- `interrupt fn` saves only the registers it changes and ends with `rti`. It is its own root: its
  memory never overlaps main's.
- **A call makes a handler save A, X and Y,** since any `jsr` counts as changing all three, and `keeps` on the function
  does not change that. It also puts a `cld` at the start. An `inline fn` has no `jsr`, so the handler saves only what the
  copy changes; or write `saves` (below).
- **`saves A, X`** after the `()` saves exactly the registers listed, and `saves none` none:

```grousy
// timer.grousy
import c64

var seconds: u8

fn tick() { seconds += 1 }                 // changes no register

interrupt fn timer() saves A {             // without 'saves': A, X and Y, 22 cycles more
    _ = c64.cia1.icr                       // the read acknowledges the interrupt
    c64.vic.border = 0
    tick()
}

fn main() {
    c64.kernal_off()
    c64.set_irq(addr(timer))
    c64.interrupts_on()
    while seconds < 3 { }
}
```

```console
$ grousy run --target c64 timer.grousy --irq 5000 --dump seconds
Main returned: 15085 cycles (15066 in main), 3 interrupts
A=$03 X=$5A Y=$08 SP=$FF PC=$0819
seconds $0004 u8 = 3 ($03)
```

  **The compiler obeys the list and does not check it.** A register that is changed and not listed comes back changed in the
  code that was interrupted: now and then, with no message, and far from the handler. A register can change unseen in
  three ways: a function that the handler calls changes it; the compiler chose it for its own code (a loop
  counter, an index), and another version may choose another; and X and Y are saved through A, so `saves X`
  alone gives A back changed (write `saves A, X`). So **look at the handler's listing after each change** to the
  handler or to a function it calls, and leave `saves` out where the cycles do not matter.
  The build warns of the opposite, a listed register that nothing changes. A handler that must store to a register of the machine
  at once is `saves none`, with its own pushes in an `asm` block at its start and the pulls in one at its end
  (with no `return` between them). A part has no `saves`.
- **`excludes game_irq`** after the `()` and `saves` says that this handler and the ones named never run at the same time, e.g.
  since only one is installed:

```grousy
// pages.grousy
import c64

var games: u8
var pages: u8
var ticks: u8

fn tick() {                                // both handlers call it: one frame, shared by the two
    var step: [u8; 2]
    step[games & 1] = 1
    ticks += step[games & 1]
}

interrupt fn game_irq() { _ = c64.cia1.icr; tick(); games += 1 }
interrupt fn page_irq() excludes game_irq { _ = c64.cia1.icr; tick(); pages += 1 }

fn main() {
    c64.kernal_off()
    c64.set_irq(addr(game_irq))
    c64.interrupts_on()
    while games < 2 { }
    c64.set_irq(addr(page_irq))
    while pages < 2 { }
}
```

  Both may then use a module with `private` variables, such as a sound player, which is an error for two handlers otherwise
  (E0560), and their frames may share memory. It holds for the pair in both directions, so one of them says it; with three
  handlers each pair needs it, and main is never excluded. A handler of a module is `excludes irq.page`.
  **The compiler does not check it.** If one does interrupt the other, each overwrites the other's memory with no
  message: an NMI interrupts an IRQ's handler whatever the I flag is, on the Atari a display list interrupt can interrupt the
  vertical blank's, and a handler with `cli` lets another IRQ in. A part has no `excludes`; write it on the handler that calls it.
- A function called from main and from a handler has one frame for both: the handler's call
  overwrites the memory of a call in main that it interrupts (turn interrupts off around main's
  call, or use an `inline fn`). A global used by both is volatile.
- An `interrupt fn` called from another one is a *part* (no saving, `rts`): this is how library
  raster code (`sprites.raster()`, `scroll.top()`) goes into your own handler. A part is never `inline`: code to copy
  into a handler is a plain `inline fn`.
- `grousy run --irq n` raises an IRQ every n cycles through `$FFFE`.
- A handler starts with `cld` only when it can do decimal arithmetic: `adc` or `sbc` in its code or
  asm blocks, or any call (`jsr`). Without them it leaves decimal mode alone, which is safe.
- To keep the KERNAL in (needed by `io` and `chrout`), install the handler with
  `c64.set_kernal_irq(addr(raster))` instead of `kernal_off` / `set_irq`: it goes through `$0314`,
  and the same `interrupt fn` works. The KERNAL's keyboard scan stops (`getin` sees no keys), and its
  CIA 1 timer interrupt still reaches the handler: turn it off with `c64.cia_irqs_off()` first.
  `examples/c64/kernal_irq.grousy` reads the drive's status while a raster split runs. `grousy run` has no
  KERNAL, so check such a program in VICE.
- `c64.set_kernal_irq_fast(addr(split))` has no stub in between, up to 36 cycles sooner at the first statement.
  The handler is a plain `fn`, not an `interrupt fn`, and ends by calling `c64.kernal_irq_end()`, or
  `c64.kernal_irq_next()` to go on to the KERNAL's keyboard scan, clock and cursor (once a frame). It may
  install the next handler itself, with a plain store: `c64.irq_vector = addr(next)`. A plain `fn` has no `cld`: start it with `asm { cld }` when main uses decimal
  mode and the handler adds or subtracts. `examples/c64/basic_split.grousy` splits the border with BASIC running.

## 12. Modules

```grousy
// shapes.grousy
const SIZE: u8 = 3
private var calls: u8

fn area(w: u8) -> u8 {
    calls += 1
    return (w << SIZE) - w                 // w * 7
}
```

```grousy
// app.grousy
import shapes

const DEBUG = false
var a: u8

fn main() {
    a = shapes.area(shapes.SIZE)
    if DEBUG { a = 0 }                     // not compiled: DEBUG is false
}
```

```console
$ grousy run --target c64 app.grousy --dump a
Main returned: 61 cycles (45 in main)
A=$15 X=$5A Y=$C3 SP=$FF PC=$0817
a $0003 u8 = 21 ($15)
```

- `import name` looks in the platform library (`platforms/c64/`, `platforms/atari/`, `platforms/apple2/`, `platforms/nes/`), the standard library (`lib/`), then the
  program's folder. Names are used with the module name. `private` hides a declaration. A module of
  your own may not have a library module's name (`io.grousy`, `random.grousy`, on the C64 `joystick.grousy`): rename it.
- Only what is reached is compiled. Module parameters: `import sprites(COUNT = 24)`; a module
  declares them with `module sprites(COUNT: u8 = 32)` and checks them with `assert`.
- A program's builds are in a project file, `grousy.json`, in its folder or above: each a target, a main
  file and a `"memory"` map that reserves ranges (`"reserved": [ "$2000..=$2FFF" ]`), adds regions,
  overlay areas and zero page (`{ "builds": { "c64": { "target": "c64", "main": "main.grousy", "memory": { ... } } } }`);
  `grousy grousy.json` builds them all, and `grousy main.grousy` builds the build whose main file it is. `"target"`,
  `"main"`, `"output"` and `"warnings"` at the top of the file are defaults for every build (`"memory"` and
  `"cartridge"` are per build). Each build writes its files into `build/<build name>/` beside `grousy.json`. There is
  no `memory` block or `default target` line in the source. Any module may place declarations in the main file's regions and
  `chr` areas by name (`noinit var buf: [u8; 16] @ buffers`, `data font @ tiles` in a font module),
  as long as it has no symbol of that name. A main file with `export` lines and no `main` is a binary for another
  program (`name_api.grousy` is written next to the main file, for the host); on the NES it is an error, since a cartridge starts in `main`. See `docs/guide.md` sections 3.11 and 3.12.
- Overlays: `import level1 @ levels` puts a module in an overlay area; it gets its own file
  (`level1.prg`, on the Atari `level1.xex`, on the Apple II `level1.bin`), loaded with `c64.load`, the Atari's `io.load_xex` or the Apple II's `io.load_bin`, and
  modules in one area share memory. With
  `import level1 @ levels implements level_api`, level1's file also has a `jmp` at each routine of
  the interface module `level_api` (routines at fixed addresses inside the area), so resident code
  calls `level_api.update()` and whichever level is loaded answers. Each function must match its
  routine's registers and `keeps`; each `volatile var` of the interface is `data` of the same name,
  type and address in the module. See `examples/c64/stages.grousy`.
- **A module that only an overlay uses stays resident unless you place it too.** `import song1 @ level1` puts it in level1's
  overlay: one file, `level1.prg`, loaded together, so the two may call each other, and each load sets the variables of both
  again. The name after `@` is the overlay's own module, one placed in an area directly; `implements` stays on that module's
  import. The report says which resident modules only one overlay or bank uses, with their bytes:
  `Used only by the overlay 'level1', but resident: song1, 6012 bytes`. Placing them there frees that memory. Two overlays that
  use one module need it resident (or in an overlay of another area). An area may not have the name of a module or of
  anything in the main file.
- Banks (cartridges: the NES's `uxrom` and `mmc1`, the C64's `magicdesk`, the Atari's `atarimax`): `import level1 @ levels[0]` puts a module in bank 0 of the bank area
  `levels` (`"banks": { "levels": "$8000..=$BFFF" }` in a build whose board is `uxrom` or `mmc1`; on
  `magicdesk`, `"$8000..=$9FFF"`, and on `atarimax`, `"$A000..=$BFFF"`, both with modules from bank 1 on: `c64.md`, `atari.md`). It is not loaded: the
  program shows the bank with `uxrom.select(0)` (`mmc1.select(0)`) before calling into it, and the compiler does not
  check that. Modules with the same number share the bank; `implements` works as for overlays. See
  `examples/nes/scroll.grousy` and `examples/nes/caves.grousy`.
- Plug-ins: `export level_api` in a binary takes its entries from a hand-written interface module
  (routines at fixed addresses, with `setup` at the start of the binary's first program area, and
  `volatile var`s the binary defines as `data` at the same address); each function must match its
  routine's registers and `keeps`. A program with `main` can give plug-ins a table of its own:
  `export add_score, show @ $0900` (and `name_api.grousy` for them). See `examples/c64/plugins/`.

## 13. Compile-time code: `const fn` and generators

```grousy
// tables.grousy
const fn sine(n: int, amplitude: int) -> [int; _] {
    var t = repeat(0, n)
    for i in 0..n {
        t[i] = round(128 + amplitude * sin(i * TAU / n))
    }
    return t
}

// Speedcode: one lda / sta pair per row, except the rows in skip.
const fn copy_rows(src: int, dst: int, rows: int, skip: [int; _]) {
    for r in 0..rows {
        var copy = true
        for k in 0..len(skip) {
            if skip[k] == r { copy = false }
        }
        if copy {
            emit {
                lda src + r * 40, x
                sta dst + r * 40, x
            }
        }
    }
}
```

```grousy
// wave.grousy
import tables

data sine: [u8; _] = tables.sine(256, 127)
data rows: [u16; 25] = [$0400 + i * 40 for i in 0..25]
const HALF = round(len(sine) * 0.5)
var out: [u8; 3]

asm fn copy_column() {
    ldx #0
    tables.copy_rows($0400, $C000, 3, [1])
}

fn main() {
    out[0] = sine[64]
    out[1] = rows[2].lo
    out[2] = HALF
    copy_column()
}
```

```console
$ grousy run --target c64 wave.grousy --dump out
Main returned: 89 cycles (48 in main)
A=$20 X=$00 Y=$C3 SP=$FF PC=$081B
out $0970 [u8; 3] (3 bytes):
  $0970  FF 50 80
```

- A `const fn` runs while the program compiles; only its results go into the program. Call it from
  a `const`, a `data` or global initial value, or another `const fn`; in a function body it is an
  error. Its types are `int` (64-bit, never wraps: write `& $FF` for 8-bit), `real` (a double),
  `bool`, `label` and arrays of them (`[int; _]`); `u8` and the other runtime types are errors there.
- A real never becomes an int by itself: `round(x)` (halves away from zero), `floor`, `ceil`,
  `trunc`. Functions: `sin`, `cos`, `tan`, `atan2`, `sqrt`, `pow`, `exp`, `log`, `log2`, `abs`,
  `min`, `max`, and `PI`, `TAU`. `1.5` and `2e3` are reals, only in compile-time code. A `const`
  may hold a real (`const SCALE = 1.5`, no type written), used only in compile-time code.
- Arrays: `repeat(0, n)`, `[expr for i in 0..n]` (one `for`, no filter; also `..=`, `step`),
  `len(t)`. Rust's `[0; n]` is an error. A `const` never holds an array; use `data`.
  A table takes one with its element type and `_` or a checked length: `data t: [u8; _] = f(...)`;
  each element must fit the table's type.
- A `const fn` reads constants, module parameters, `sizeof`, `offset(T.field)` and `data` tables (also `include_bytes`; of a table of
  structs, one field at a time: `levels[i].width`, `levels[i].name[j]`),
  not `var`s; `addr(x)` there is a `label`, whose number it cannot read. A loop that never ends stops after 10,000,000 steps with an error.
- To reject a bad argument, write `assert n <= 64, "rows: n must be 64 or less"` in the `const fn`:
  the compile fails with the message at that line, "(called from main.grousy:5)". A second sentence
  that starts with a verb ("... 64 or less. Use a smaller n") is the fix `grousy --json` suggests. `assert` is a
  top-level declaration or a `const fn` statement; in a runtime function it is an error.
- A generator is a `const fn` with `emit { ... }` and no return value. It is called on a line of
  its own inside `asm { }` or an `asm fn`; each `emit` adds its instructions there. Operands use
  the generator's variables (computed) and the program's variables, data and functions (addresses).
  An emit's `.labels` are its own; for a label shared between emits, `var top = label()`, place it
  with `emit { top: }`, and use it as `bne top`. A `label` argument may also be `addr(buf)` (a
  global, data or function the compiler places) or a `.label` of the calling block
  (`exit_if(0, .done)`). A label plus or minus an int is a label too (`copy(addr(buf) + 1, 3)`); use
  it in operands alone, `+`/`-` an int, or `.lo`/`.hi`, never place it or compare it.
  The listing shows each generated instruction under its `emit` line, marked
  `(generated by line N)` with the call's line.

## 14. Standard library

| Module | What it has |
|---|---|
| `math` | `mul8`, `mul8_fast` (tables), `mul16`, `div8`, `div16` (remainders in `math.remainder8/16`), `shl8`/`shr8`/`shl16`/`shr16` (variable count), `muls8`, `divs8`, `abs8`, `abs16`, inline `min8`/`max8`/`clamp8` and signed `mins8`/`maxs8`/`clamps8`, `sin8`/`cos8` |
| `mem` | `copy(dst, src, count: u16)`, `copy_back`, `fill(dst, value, count: u16)` |
| `text` | `put(dst, src, n)`, `dec8`/`dec16` (return the digit count), signed `dec8s`/`dec16s`, fixed width `dec8z`/`dec16z`, `hex8`/`hex16`, `equal`, `find` |
| `wide` | `U24`, `U32` structs; `add32(addr(a), addr(b))` and the rest take pointers; inline `inc24_fast`, `inc32_fast` and `add32_fast`, for variables (`add32_fast`'s two must be different: double with `add32`) |
| `bcd` | packed decimal counters of 1-4 bytes for scores: `add`, `sub`, `add_byte`, `sub_byte`, `inc`, `dec` (each returns true when the counter wrapped: `if bcd.add(...)`), `less`, `equal`, `is_zero`, `digits`, `text`; on the NES a version without decimal mode, slower (`nes.md`) |
| `float` | `F32`, 4-byte floats (24-bit mantissa, about 7 digits): `add`, `sub`, `mul`, `div` (`float.mul(addr(v), addr(dt))`, result in the first), `neg`, `abs`, `cmp`, `is_zero`, `copy`, `from_u16`/`from_i16`, `to_`/`round_` `u16`/`i16`, `trunc`, `floor`, `dec` (text); `float.overflow`; constants with `float.F32 { bytes = float.of(9.81) }` |
| `random` | `seed`, `next8`, `next16`, `below(n)`; `at(seed, n)`: the `u16` that belongs to position `n`, with no state (below) |
| `cpu` | `carry()`, `zero()`, `negative()`, `overflow()` after an `asm` block |
| `c64` | `SCREEN`, `COLOR`, the 16 colors (`c64.BLACK` ... `c64.LIGHT_GREY`), `chrout`, `print`, `getin`, `cursor`, `load`; registers `vic`, `sid`, `cia1`, `cia2`; `sprite_xy` (the sprite positions as an array: x of sprite n at `2n`, y at `2n + 1`); `kernal_off`, `set_irq`, `set_kernal_irq`, `set_kernal_irq_fast` with `kernal_irq_end`, `kernal_irq_next` and `irq_vector`, `cia_irqs_off`, `set_nmi`, `warm_start`, `interrupts_on`, `interrupts_off` |
| `joystick` (C64) | `read1()`, `read2()` once a frame, then `joystick.one` or `two`: `held`, `pressed`, `released`, with a 1 bit for down (`UP`, `DOWN`, `LEFT`, `RIGHT`, `FIRE`); `clear1()`, `clear2()`. Which port: `sprite.md`, section 5 |
| `atari` (Atari) | `put`, `print`, `cursor` (text through the screen editor, in ATASCII); registers `gtia`/`gtia_in`, `pokey`/`pokey_in`, `pia`, `antic`; shadow registers (`color`, `sdmctl`, `sdlst`, `chbas`, ...), `stick`, `strig`, `ch`, `rtclok`, `savmsc`; `wait_frame`, `exit`; `set_dli`, `set_vbi` (after the OS's frame work), `set_vbi_immediate`, and `set_vbi_fast`, `set_vbi_immediate_fast` with `vbi_end` and `vbi_next`; display lists: `DL_` and `MODE_` constants, the const fn `display_list(mode, rows, screen, at, dli)` for `data list: [u8; _] @ LIST = ...`, `set_display_list` |
| `apple2` (Apple II) | `put` (COUT itself), `print`, `cursor`, `inverse`, `flashing`, `normal`, `home`, `put_hex`, `read_key`, `bell`, `wait`; `TEXT_ROWS`; soft switches (one `sta` each) `show_text`, `show_graphics`, `show_mixed`, `show_full`, `show_page1`, `show_page2`, `show_lores`, `show_hires`; `clear_lores`, `clear_lores_mixed` (the ROM's); hi-res: `draw_page` (`$20` or `$40`), `clear`, `plot(x, y)`, `HIRES_ROWS`; `kbd`, `key()`, `forget_key()`, `KEY_LEFT`, `KEY_RIGHT`, `KEY_UP`, `KEY_DOWN`, `click`, `tone`; `mli(command, parameters)`, `exit` |
| `nes` (NES) | registers `ppu` (`ctrl`, `mask`, `status`, `scroll`, `address`, `value`, ...) with `NMI_ON`, `SHOW_BG`, `NAMETABLE_2400`, ..., `apu`, `oam_dma`; the sprite buffer `oam` (64 `Sprite`s: `y`, `tile`, `attributes`, `x`; `FLIP_X`, `FLIP_Y`, `BEHIND_BG`), `hide_sprites`; `vblank()` for the NMI handler, an `inline fn` (sprite DMA, `frames` += 1) and `wait_frame()`; PPU memory with rendering off or in vblank, with no NMI while an address is set (`SKILL.md`): `ppu_address`, `ppu_copy(src, dest, n)`, `ppu_fill(dest, value, n)`, `set_palette(p)` (32 bytes), `scroll(x, y)` (last in vblank), `render_on`, `render_off`; `pad(1 or 2)`: buttons as bits `BTN_A` ... `BTN_RIGHT` |
| `uxrom` (NES) | `select(n)`: shows bank n at `$8000-$BFFF` on UxROM (writes n over a table holding n, for the board's bus conflicts) |
| `mmc1` (NES) | `select(n)`: shows bank n (0-14) at `$8000-$BFFF` on MMC1, in five writes; a compile error where an interrupt handler reaches it |
| `magicdesk` (C64) | `select(n)`: shows bank n (1-127) at `$8000-$9FFF` on Magic Desk, in one store; `rom_on()`, `rom_off()`: the KERNAL on and off again, to read a bank after `c64.kernal_off()` (`c64.md`) |
| `atarimax` (Atari) | `select(n)`: shows bank n (1-127) at `$A000-$BFFF` on AtariMax, in one access (`atari.md`) |
| `io` (C64) | disk files through the KERNAL: `load`, `save`, `open`, `read`, `write`, `close`, the command channel |
| `io` (Apple II) | files through the ProDOS MLI, one open at a time (a 1 KB buffer `@ align(256)`), ProDOS paths in `apple2` codes, partial (`"SCORES"`, next to the program) or full (`"/GAMES/SCORES"`), at most 64 characters, lowercase allowed: the Atari's `open` (`io.READ`, `io.WRITE`: creates a BIN file or empties it), `read`, `write`, `close`, `load`, `save` (a BIN file with `src` as its aux type), `status()` (the MLI's code: 0 is success; `ST_EOF` `$4C`, `ST_NOT_FOUND` `$46`), and `load_bin(name, n)` for overlay files (a BIN file loads at its aux type; another type or aux type 0 fails with `$4A`); `true` means it failed |
| `io` (Atari) | files through CIO on IOCB 1, one open at a time, names with their device (`"D1:SCORES.DAT"`, `"H:..."`): `open(name, n, io.READ or io.WRITE)`, `read(dst, n: u16)` (returns the count), `write`, `close`, `status()` (CIO's code: below 128 is success, not only `ST_OK`; `ST_EOF`, `ST_NOT_FOUND`), `load(name, n, dst, max)`, `save(name, n, src, count)`, `load_xex(name, n)` for overlay files; `true` means it failed |
| `sprites` (C64) | a sprite multiplexer, 8 to 64 sprites |
| `scroll` (C64) | smooth eight-way character scrolling |

`random.at(seed, n)` gives the same value for the same two numbers in any order of calls, and does not touch the
generators: a level made row by row is the same going back as going forward. For several values in a row, put a counter
in the position: `random.at(SEED, row << 3 | i)` with `row` a `u16`. Neighbouring positions and seeds look unrelated, in both
bytes. `random.at(0, 0)` is 0. The generators (`next8` and the rest) cannot be used from both main and a handler; `at` can,
but main's call must then have interrupts off, as for any function with parameters in memory.

Strings and blocks are passed as a pointer and a length: `text.put(c64.SCREEN, addr(msg), len(msg))`.
Up to 255 bytes at known addresses copy faster in a loop of your own (`costs.md`, section 13).
The digits `text`, `wide`, `bcd` and `float` write are `$30`-`$39` (with `-` `$2D` and `.` `$2E`): C64
screen codes and also ATASCII, so on the Atari print them with `atari.print`; in Atari screen memory
a digit is `$10`-`$19`. `text.hex8`/`hex16` write A-F as C64 screen codes on the C64 and in ATASCII on
the Atari (`$41`-`$46`); `import text_digits(SCREEN_CODES = true)` in the main file makes them all Atari screen
codes. On the Apple II all of them are `apple2` codes (digits `$B0`-`$B9`, `-` `$AD`,
`.` `$AE`, A-F `$C1`-`$C6`), which `apple2.print` prints and text screen memory shows. The codes are
the module `text_digits`, which `platforms/atari/` and `platforms/apple2/` replace.
The library source is readable Grousy in `lib/`; read it for the exact signatures.

