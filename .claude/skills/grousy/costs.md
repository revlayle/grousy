# What Grousy costs, and how to write it fast

Operators compile to a few fixed instructions; anything that needs a loop is a library call. The
listing (`.lst`) shows every line's instructions with the cycles of each (`2+`: a taken branch or a
page crossing adds a cycle). Sections 2 to 13 are rules measured with `grousy bench`; they describe
this compiler, so measure your own code when it matters.

## 1. Code shapes

```grousy
// shapes.grousy
import math

struct Enemy { x: u8, y: u8, hp: u8 }

var a: [u8; 100]
var enemies: [Enemy; 16]
var x: u8 = 5
var y: u8
var i: u8 = 3
var w: u16
var b: u8 = 7
var p: ptr u8 @ zp
var big: u16

fn below(v: u8) -> bool { return v < 100 }

fn main() {
    x += 1
    w += 1
    w += b as u16
    w += 256
    a[i] = x
    enemies[i].hp -= 1
    p = $C000
    p[i] = x
    if x == 0 { y = 1 }
    if x < b { y = 2 }
    for j in 0..10 using X { a[j] = 0 }
    for _ in 0..10 { y += 1 }
    y = i & 7
    big = math.mul8(x, b)
    if below(y) { y = 0 }
}
```

```console
$ grousy --target c64 shapes.grousy
Wrote shapes.prg
Code and data: $0801-$08D1 (209 bytes)
Variables after the program: 148 bytes, up to $0965
Zero page:
$02  1  math.w0
$03  1  math.w1
$04  1  x
$05  1  y
$06  1  i
$07  2  w
$09  1  b
$0A  2  p
$0C  2  big
$0E  1  below.v
```

The report says where the code and variables went; the variables used most are in zero page.

Memory, increments and adds (`w += 256` is one `inc` of the high byte):

```lst
                                ;   19: x += 1
$0844  E6 04     inc x                 ; 5
                                ;   20: w += 1
$0846  E6 07     inc w                 ; 5
$0848  D0 02     bne main.inc0         ; 2+
$084A  E6 08     inc w+1               ; 5
main.inc0:
                                ;   21: w += b as u16
$084C  A5 09     lda b                 ; 3
$084E  18        clc                   ; 2
$084F  65 07     adc w                 ; 3
$0851  85 07     sta w                 ; 3
$0853  90 02     bcc main.c1           ; 2+
$0855  E6 08     inc w+1               ; 5
main.c1:
                                ;   22: w += 256
$0857  E6 08     inc w+1               ; 5
```

Arrays are indexed with X or Y; an array of structs is one table per field, so a field is one
instruction; a pointer is `(p),y`:

```lst
                                ;   23: a[i] = x
$0859  A5 04     lda x                 ; 3
$085B  A6 06     ldx i                 ; 3
$085D  9D D2 08  sta a,x               ; 5
                                ;   24: enemies[i].hp -= 1
$0860  DE 56 09  dec enemies+32,x      ; 7
                                ;   25: p = $C000
$0863  A9 00     lda #$00              ; 2
$0865  85 0A     sta p                 ; 3
$0867  A9 C0     lda #$C0              ; 2
$0869  85 0B     sta p+1               ; 3
                                ;   26: p[i] = x
$086B  A4 06     ldy i                 ; 3
$086D  A5 04     lda x                 ; 3
$086F  91 0A     sta (p),y             ; 6
```

Compares branch on the flags directly; a `for` loop with a register counter, and a repeat loop that
counts down and keeps `y` in the Y register (its store after the loop is left out, since line 31
overwrites `y`):

```lst
                                ;   27: if x == 0 { y = 1 }
$0871  A5 04     lda x                 ; 3
$0873  D0 04     bne main.endif2       ; 2+
$0875  A9 01     lda #$01              ; 2
$0877  85 05     sta y                 ; 3
main.endif2:
                                ;   28: if x < b { y = 2 }
$0879  A5 04     lda x                 ; 3
$087B  C5 09     cmp b                 ; 3
$087D  B0 04     bcs main.endif3       ; 2+
$087F  A9 02     lda #$02              ; 2
$0881  85 05     sta y                 ; 3
main.endif3:
                                ;   29: for j in 0..10 using X { a[j] = 0 }
$0883  A2 00     ldx #$00              ; 2
$0885  8A        txa                   ; 2
main.for6:
$0886  9D D2 08  sta a,x               ; 5
main.fnext5:
$0889  E8        inx                   ; 2
$088A  E0 0A     cpx #$0A              ; 2
$088C  D0 F8     bne main.for6         ; 2+
main.fend4:
                                ;   30: for _ in 0..10 { y += 1 }
                                ; repeat 10 times
$088E  A4 05     ldy y                 ; 3
main.for9:
$0890  C8        iny                   ; 2
main.fnext8:
$0891  CA        dex                   ; 2
$0892  D0 FC     bne main.for9         ; 2+
main.fend7:
```

A library call loads its register arguments (A last) and is one `jsr`; a plain parameter is stored
straight into the function's memory; a `bool` comes back in the carry, and `return v < 100` is one
subtract:

```lst
                                ;   32: big = math.mul8(x, b)
$089A  A6 09     ldx b                 ; 3
$089C  A5 04     lda x                 ; 3
$089E  20 B9 08  jsr math.mul8         ; 6
$08A1  85 0C     sta big               ; 3
$08A3  86 0D     stx big+1             ; 3
                                ;   33: if below(y) { y = 0 }
$08A5  A5 05     lda y                 ; 3
$08A7  85 0E     sta below.v           ; 3
$08A9  20 B3 08  jsr below             ; 6
$08AC  90 04     bcc main.endif10      ; 2+
$08AE  A9 00     lda #$00              ; 2
$08B0  85 05     sta y                 ; 3
main.endif10:
                                ;   18: fn main() {
$08B2  60        rts                   ; 6
                                ;   16: fn below(v: u8) -> bool { return v < 100 }
below:
$08B3  A9 64     lda #$64              ; 2
$08B5  18        clc                   ; 2
$08B6  E5 0E     sbc below.v           ; 3
$08B8  60        rts                   ; 6
```

Other shapes: `-x` is `lda #0 / sec / sbc x`; `x << 2` is `asl` twice, but a byte shifted by 6 or 7
goes round through the carry (`b << 7` is `lda b / lsr / lda #0 / ror`); a 16-bit shift by 8 to 15
moves a byte first (`w = v << 8` is `lda v / sta w+1 / lda #0 / sta w`, `<< 10` adds two `asl`), and
by 7 it is one shift the other way with the bytes moved (`x ^= x << 7` is 17 bytes, 26 cycles), while
a 16-bit shift by 1 to 6 costs an `asl` / `rol` pair per bit, except a widened byte, `(b as u16) << k`,
whose two bytes are each made from `b` (28 cycles or fewer for any k, in zero page); `w & $8000 != 0` is
`lda w+1 / bpl`, and an `&` with a `$00` or `$FF` byte works on the other byte only; a 16-bit compare is two byte
compares; a signed compare of two variables costs a few instructions more than an unsigned one, and of an
`i8` with a constant one `eor #$80` more; `as` between sizes
of the same signedness is free or one `lda #0`. A plain `match` is one `cmp` / `beq` per value, in
source order.

More shapes that you get from the plain form, so there is no need for `asm` or for halves by hand:

- `t = a + (b << 8)`, also with `-`, `|`, `^`, any shift from 8 to 15 and `x & $FF00`: only the high
  bytes are combined.
- `a << k | b >> (16 - k)` (or `8 - k` for bytes) moves bits from one variable to the next through the
  carry: `x = x << 1 | y >> 7` is `lda y / asl / rol x`. With the same variable twice it is a rotate. Write
  it with `|`: with `+` it is two shifts and an add.
- `((a ^ b) & c) ^ b` and other trees of `&`, `|`, `^`, `~` on `u16`s: one byte at a time in A.
- `lo += x`, then `if lo < x { hi += 1 }`, then `hi += y`: one carry chain, a 32-bit add from two `u16`
  halves in 44 cycles.
  The numbers may be array elements or struct fields: `lo += K[i]`, `if lo < K[i] { hi += 1 }`, `hi += H[i]`.
- `w << 1 | b >> 7` with a `u16` and a `u8`: the same way, `lda b / asl / rol w / rol w+1`.
- `a[2] += 1`, `w.hi -= 1` and a field with a known address: one `inc` or `dec`.
- `t[i] += 256`, `o[i].x -= 256` and `o[i].x.hi -= 1` on 16-bit elements and fields: `ldx i / dec hi,x`. With the index in Y (`for i
  in ... using Y`) an add of the high byte alone, since there is no `dec hi,y`.
- `w += v as i16` (or `as u16`) with an `i8` `v`, and `o[i].x += o[i].dx as u16`: no temporary, `lda v / bpl + / dec w+1 / + clc /
  adc w / sta w / bcc + / inc w+1`. It is the way to move something by a signed speed.
- `lx[e] = vx[v]`, then `ly[e] = vy[v]` and more statements with the same two indexes: `ldx v / ldy e` once, and each copy is
  `lda vx,x / sta lx,y`. A call, a pointer, a third index or a change of `v` or `e` between them ends it.
- `SCREEN + 40` with `const SCREEN: ptr u8`, and `addr(x) + 40`: two immediate loads, with no add.
- `for i in 0..200 { a[i] = v }`: `v` is loaded once, before the loop. The loop must do nothing else in A, and
  through a pointer (`p[i] = v`) `v` must be a constant, a local or a parameter, since `p` may point to a global.
- `if v == 5 { } else if v != 0 { }`, or `if n >= 10 { n -= 10 }`: what A and the carry hold is kept past the
  branch, so the value is not loaded or compared again. Volatile memory is read each time.
- `a[i]` then `a[i + 1]` or `a[i + 2]`: `inx` between them.
- `P[i]` with `const P: ptr u8 = $0400` is `lda $0400,x`, as for an array placed there, with no pointer in zero
  page. It is still memory reached through a pointer, so it is volatile: every read and write in the source
  happens.
- `old = x`, `x = old >> 1`, then `if old & 1 != 0 { }`: the shift moved that bit into the carry, so it is
  `lsr x / bcc`, with no `and` and no memory for `old`; `<< 1` with `old & $80` in the same way. Test the value
  from **before** the shift: `x & 1` after `x >>= 1` is the new bit 0, and costs the `and`. An add, a compare or a
  call between the shift and the test loses it.
- `x < 128`, `x >= 128` and `x & $80 != 0`: `lda x / bmi` or `bpl`. `t = x & 1 != 0`: `lda x / and #1 / sta t`.
- `x >>= 1` or `x <<= 1`, then `if x == 0 { }`: the shift's own flags.
- `a + b + 1` and `a - b - 1` with bytes: one add or subtract, with the 1 in the carry. `p += 128`:
  `lda p / eor #$80 / sta p / bmi + / inc p+1`.
- `var now: u8 = clock`, `while clock == now { }` with a `volatile` `clock`: `now` stays in A.
- `return flag` with the result in the carry: `lda flag / cmp #1 / rts`.
- `for i in 0..32 step 4`: the counter is in a register, with four `inx` and `cpx #32`. Up to a step of 4; a larger one is an
  add. Bounds that are not constant cost more: the counter stays in memory unless you write `using X`.
- `list[i].f` then `list[i].g` with a `linear` array, `a[i << 2]` twice: the place is worked out once for as long as neither
  `i` nor its register changes, also past a branch. A call, or a write through a pointer when `i` is a global, ends it. The same
  for a sum, `b = y + 8` then `c = y + 8`, while A has it.
- `(a << 1) | (b >> 1) | (c << 2)`: one temporary for any number of parts.
- `if a >= 4 { a += 4 }`: `adc #3`, since the carry is known. `if a == b { } else if a > b { } else { }`: one compare.
- `x += 2` is two `inc`s, and an add where `x` is loaded next.
- A `main` that ends in `while true` with no `break` and no `return` follows the startup code: no `jsr`, and no loop after it.
- `if c || (DEBUG && d) { }` with `const DEBUG: bool = false`: the same as `if c { }`.
- A call as the last statement, and `return f(x)`, is `jmp f`, and nothing at all when `f` is placed right after.

Library routines, roughly, in cycles per call (measure your own case with `grousy bench`):

| Routine | Cycles |
|---|---|
| `math.mul8` | 150-185 |
| `math.mul8_fast` | about 70 (adds 1 KB of tables) |
| `math.div8` | 190-245 |
| `math.mul16` | up to about 850 |
| `math.div16` | 700-1050 |
| `text.dec8` / `text.dec16` | up to about 260 / 1450 |
| `text.hex8` | about 57 |
| `mem.copy` / `mem.fill` | 16-19 / 11-14 per byte |
| `random.next8` | about 57 |
| `random.at` | 132, always, and about 20 for the arguments (77 bytes) |
| `joystick.read1` / `read2` (C64) | 66 / 56 (43 / 35 bytes) |
| `joystick.clear1` / `clear2` (C64) | 44 / 34 (27 / 19 bytes) |
| `bcd.add` / `bcd.inc`, 3 bytes | 88 / 79 (NES: 175-179 / 45-132) |
| `wide.dec32` | about 6600 (NES: about 8900) |
| `float.add` / `float.sub` | 110-960 |
| `float.mul` / `float.div` | up to about 2500 / 4400 |
| `float.dec` | 1250-8600 below 65536 (NES: up to about 9900) |

## 2. Arrays before pointers

An array element is `lda a,x`; a pointer access is `lda (p),y` with the pointer set up first. When
the data fits in 256 elements, use an array, and for records an array of structs.

```grousy
// arrays.grousy
struct Enemy { x: u8, y: u8, hp: u8 }
var enemies: [Enemy; 32]
var last: u8

fn advance() {
    for i in 0..32 { enemies[i].x += enemies[i].y }
}

fn main() {
    for i in 0..32 { enemies[i].y = i }
    advance()
    last = enemies[31].x
}
```

```grousy
// pointers.grousy
struct Enemy { x: u8, y: u8, hp: u8 }
linear var enemies: [Enemy; 32]
var last: u8

fn advance() {
    var e: ptr Enemy = addr(enemies)
    for _ in 0..32 {
        e.x += e.y
        e = e + sizeof(Enemy)
    }
}

fn main() {
    var e: ptr Enemy = addr(enemies)
    for i in 0..32 {
        e.y = i
        e = e + sizeof(Enemy)
    }
    advance()
    last = enemies[31].x
}
```

```console
$ grousy bench --target c64 arrays.grousy pointers.grousy --fn advance --dump last
variant          program  advance bytes   calls     cycles  per call    zp  other
arrays.grousy         71          18       1        711       711     1     96
pointers.grousy      108          35       1       1297      1297     3     96
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  arrays.grousy: last $0002 u8, enemies $0900 [Enemy; 32]
  pointers.grousy: last $0002 u8, enemies $086D [Enemy; 32], advance.e $0005 ptr Enemy
Results:
  arrays.grousy: last = 31
  pointers.grousy: last = 31
```

Pointers are for blocks longer than 256 bytes and data whose address is known only at runtime.

## 3. Through a pointer: index with Y, step by pages

Keep the pointer still while Y walks a page, then step it by 256 (`p += 256` is `inc p+1`). Stepping
the pointer for every byte costs far more:

```grousy
// pages.grousy
var r: bool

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

fn main() {
    r = same($C000, $C000, 2)     // a block against itself: every byte is compared
}
```

```grousy
// bytes.grousy
var r: bool

fn same(a: ptr u8, b: ptr u8, count: u16) -> bool {
    while count != 0 {
        if a[0] != b[0] { return false }
        a += 1
        b += 1
        count -= 1
    }
    return true
}

fn main() {
    r = same($C000, $C000, 512)     // a block against itself: every byte is compared
}
```

```console
$ grousy bench --target c64 pages.grousy bytes.grousy --fn same --dump r
variant       program  same bytes   calls     cycles  per call    zp  other
pages.grousy       82          34       1       9281      9281     7      0
bytes.grousy       97          47       1      27703     27703     7      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  pages.grousy: r $0002 bool, same.a $0003 ptr u8, same.b $0005 ptr u8, same.pages $0007 u8, same._loop0 $0008 u8
  bytes.grousy: r $0002 bool, same.a $0003 ptr u8, same.b $0005 ptr u8, same.count $0007 u16
Results:
  pages.grousy: r = 1
  bytes.grousy: r = 1
```

## 4. Store a result before testing it

After `enemies[i].x = x`, A still holds `x`, so the tests after it need no load. Testing first and
storing afterwards loads it again.

```grousy
// first.grousy
struct Enemy { x: u8, dx: i8 }
var enemies: [Enemy; 16]

fn move() {
    for i in 0..16 {
        var x: u8 = enemies[i].x + (enemies[i].dx as u8)
        enemies[i].x = x                 // store first
        if x < 8 || x > 200 { enemies[i].dx = -enemies[i].dx }
    }
}

fn main() {
    for i in 0..16 { enemies[i].x = i << 4; enemies[i].dx = 3 }
    for _ in 0..50 { move() }
}
```

```grousy
// later.grousy
struct Enemy { x: u8, dx: i8 }
var enemies: [Enemy; 16]

fn move() {
    for i in 0..16 {
        var x: u8 = enemies[i].x + (enemies[i].dx as u8)
        if x < 8 || x > 200 { enemies[i].dx = -enemies[i].dx }
        enemies[i].x = x                 // store last
    }
}

fn main() {
    for i in 0..16 { enemies[i].x = i << 4; enemies[i].dx = 3 }
    for _ in 0..50 { move() }
}
```

```console
$ grousy bench --target c64 first.grousy later.grousy --fn move --dump 'enemies:32'
variant       program  move bytes   calls     cycles  per call    zp  other
first.grousy       96          35      50      27508       550     1     32
later.grousy      100          39      50      32308       646     1     32
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  first.grousy: enemies $0900 [Enemy; 16], move.x $0003 u8
  later.grousy: enemies $0900 [Enemy; 16], move.x $0003 u8
Results:
  first.grousy: enemies:32 = 00 A6 B6 C6 BE B0 9C 8E 80 6C 5E 50 3C D0 E0 F0 03 03 03 03 FD FD FD FD FD FD FD FD FD 03 03 03
  later.grousy: enemies:32 = 00 A6 B6 C6 BE B0 9C 8E 80 6C 5E 50 3C D0 E0 F0 03 03 03 03 FD FD FD FD FD FD FD FD FD 03 03 03
```

## 5. Leave a loop with `break` or `return`, not a flag

A flag costs a store where it is set and a load and test on every pass; `while true` with `break` has
neither. `break` and `return` also work from inside a `match` arm.

```grousy
// flag.grousy
var codes: [u8; 64]
var steps: u8

fn run() {
    var pc: u8 = 0
    var running: bool = true
    while running {
        match codes[pc] {
            0 => steps += 1
            1 => steps += 2
            _ => running = false
        }
        pc += 1
    }
}

fn main() {
    codes[60] = 9
    run()
}
```

```grousy
// break.grousy
var codes: [u8; 64]
var steps: u8

fn run() {
    var pc: u8 = 0
    while true {
        match codes[pc] {
            0 => steps += 1
            1 => steps += 2
            _ => break
        }
        pc += 1
    }
}

fn main() {
    codes[60] = 9
    run()
}
```

```console
$ grousy bench --target c64 flag.grousy break.grousy --fn run --dump steps
variant       program   run bytes   calls     cycles  per call    zp  other
flag.grousy        81          43       1       1431      1431     3     64
break.grousy       67          29       1       1405      1405     2     64
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  flag.grousy: steps $0002 u8, codes $0900 [u8; 64], run.pc $0003 u8, run.running $0004 bool
  break.grousy: steps $0002 u8, codes $0900 [u8; 64], run.pc $0003 u8
Results:
  flag.grousy: steps = 60
  break.grousy: steps = 60
```

## 6. Small functions in a hot loop: `inline fn`

A call costs `jsr` / `rts` (12 cycles) and a store per argument. An `inline fn` puts the body in the
caller, where the argument often is already in a register, and a `bool` result becomes the caller's
branch. Every call site gets a copy, so a large function called from many places makes the program
bigger. In a copy, a constant argument is that constant (and `addr(x)` that address) when the body never assigns
the parameter: it takes no memory, sums with it are worked out at compile time, and an `if` or `match` arm that
it rules out is left out. So one `inline fn` with a `bool` or a size as a parameter costs no more than a function
written for each value. An argument that is a variable of the parameter's type is that variable, with no store,
while nothing in the body can change it: it is copied when the body assigns it, when it is a global that a function called
in the body assigns, when its address is taken and the body writes through a pointer or calls a function, and when it is
`volatile`. Any other expression (`v + 1`) is copied once. `(p + 32)[i]` with `p` given `addr(x)` is `x+32,y`, and
`(addr(x) + 32)[i]` is the same outside an `inline fn`.

```grousy
// call.grousy
var values: [u8; 200]
var count: u8

fn big(v: u8) -> bool { return v >= 128 }

fn main() {
    for i in 0..200 { values[i] = i + i }
    for i in 0..200 {
        if big(values[i]) { count += 1 }
    }
}
```

```grousy
// inline.grousy
var values: [u8; 200]
var count: u8

inline fn big(v: u8) -> bool { return v >= 128 }

fn main() {
    for i in 0..200 { values[i] = i + i }
    for i in 0..200 {
        if big(values[i]) { count += 1 }
    }
}
```

```console
$ grousy bench --target c64 call.grousy inline.grousy --dump count
variant        program  main bytes   calls     cycles  per call    zp  other
call.grousy         80          42       1      13099     13099     2    200
inline.grousy       72          39       1       9499      9499     3    200
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  call.grousy: count $0002 u8, values $0900 [u8; 200], main.i $0003 u8
  inline.grousy: count $0002 u8, values $0900 [u8; 200], main.i $0003 u8, main.big.v $0005 u8
Results:
  call.grousy: count = 72
  inline.grousy: count = 72
```

## 7. `using` on a parameter only where the body needs that register

A plain parameter is memory, and the caller stores the argument straight into it. `using` pays when
the body needs the value in that register anyway, as an index or once in A:

```console
$ grousy bench --target c64 --decl 'var t: [u8; 200]' --decl 'fn bump(i: u8) { t[i] += 1 }' --decl 'fn bumpx(i: u8 using X) { t[i] += 1 }' --code 'for i in 0..200 { bump(i) }' --code 'for i in 0..200 { bumpx(i) }' --dump 't:4'
variant   program  main bytes   calls     cycles  per call    zp  other
code 1         53          18       1       7610      7610     1    200
code 2         50          17       1       6810      6810     1    200
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  code 1: t $0836 [u8; 200], main.i $0002 u8
  code 2: t $0833 [u8; 200], main.i $0002 u8
Results:
  code 1: t:4 = 01 01 01 01
  code 2: t:4 = 01 01 01 01
```

The parameter stays in X or Y through the body, as a `for` counter `using X` does, when the body never assigns
it, does not need the register for something else (`p[i]` needs Y), and calls only functions that keep the
register. So write `keeps X` on what it calls:

```grousy
// step.grousy
var from: [u8; 8]
var left: [u8; 8]
var n: u8

fn next_byte() -> u8 keeps X {
    n += 7
    return n
}

fn step(i: u8 using X) {
    from[i] = next_byte()       // jsr next_byte / sta from,x
    left[i] -= 1                // dec left,x
}

fn main() {
    for i in 0..8 { step(i) }
}
```

`step` is 10 bytes and takes 40 cycles with its call. Without `keeps X` on `next_byte` it stores `i` on entry
and loads it again after the call: 14 bytes, 46 cycles, and a byte of memory.

When the body compares or combines two parameters, one has to go to memory anyway, and plain
parameters are as fast or faster:

```console
$ grousy bench --target c64 --decl 'var n: u8' --decl 'fn bigger(a: u8, b: u8) -> bool { return a > b }' --decl 'fn bigger_r(a: u8 using A, b: u8 using X) -> bool { return a > b }' --code 'for i in 0..200 { if bigger(i, 100) { n += 1 } }' --code 'for i in 0..200 { if bigger_r(i, 100) { n += 1 } }' --dump n
variant   program  main bytes   calls     cycles  per call    zp  other
code 1         55          26       1       9206      9206     2      0
code 2         54          22       1       9206      9206     2      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  code 1: n $0002 u8, main.i $0003 u8
  code 2: n $0002 u8, main.i $0003 u8
Results:
  code 1: n = 99
  code 2: n = 99
```

## 8. Multiplying by a constant

`*` takes only constants. At runtime write shifts and adds, computing in `u8` while the value fits
and widening after; or use a `data` table, which is fastest at two bytes per entry:

```console
$ grousy bench --target c64 --decl 'import math' --decl 'var offset: u16' --decl 'data rows: [u16; 25] = [0, 40, 80, 120, 160, 200, 240, 280, 320, 360, 400, 440, 480, 520, 560, 600, 640, 680, 720, 760, 800, 840, 880, 920, 960]' --code 'for row in 0..25 { var w: u16 = (row << 2) + row; offset += w << 3 }' --code 'for row in 0..25 { var w: u16 = row; offset += (w << 5) + (w << 3) }' --code 'for row in 0..25 { offset += math.mul8(row, 40) }' --code 'for row in 0..25 { offset += rows[row] }' --dump offset
variant   program  main bytes   calls     cycles  per call    zp  other
code 1        118          43       1       1707      1707     4      0
code 2        152          77       1       3582      3582     4      0
code 3        135          31       1       4860      4860     3      0
code 4         98          23       1        732       732     2      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  code 1: offset $0002 u16, main.w $0004 u16
  code 2: offset $0002 u16, main.w $0004 u16
  code 3: offset $0004 u16, main.row $0006 u8
  code 4: offset $0002 u16
Results:
  code 1: offset = 12000
  code 2: offset = 12000
  code 3: offset = 12000
  code 4: offset = 12000
```

`(row << 2) + row` is computed in 8 bits, so it needs `row <= 51`.

## 9. `match` or `indexed match`

A plain `match` tests its values in source order, so put the most common first. `indexed match`
costs the same for every value (subtract the lowest value, then a table jump through `rts`). With
values spread evenly, `indexed match` is faster at 16 values (the first comparison below), and the
plain `match` at 8 (the second); with fewer values the plain `match` wins by more.

```grousy
// chain.grousy
var ops: [u8; 64]
var acc: u8

fn run() {
    for i in 0..64 {
        match ops[i] {
            0 => acc += 1
            1 => acc += 2
            2 => acc += 3
            3 => acc += 4
            4 => acc ^= 5
            5 => acc ^= 6
            6 => acc ^= 7
            7 => acc ^= 8
            8 => acc += 9
            9 => acc += 10
            10 => acc += 11
            11 => acc += 12
            12 => acc ^= 13
            13 => acc ^= 14
            14 => acc ^= 15
            15 => acc ^= 16
        }
    }
}

fn main() {
    for i in 0..64 { ops[i] = i & 15 }
    run()
}
```

```grousy
// table.grousy
var ops: [u8; 64]
var acc: u8

fn run() {
    for i in 0..64 {
        indexed match ops[i] & 15 {
            0 => acc += 1
            1 => acc += 2
            2 => acc += 3
            3 => acc += 4
            4 => acc ^= 5
            5 => acc ^= 6
            6 => acc ^= 7
            7 => acc ^= 8
            8 => acc += 9
            9 => acc += 10
            10 => acc += 11
            11 => acc += 12
            12 => acc ^= 13
            13 => acc ^= 14
            14 => acc ^= 15
            15 => acc ^= 16
        }
    }
}

fn main() {
    for i in 0..64 { ops[i] = i & 15 }
    run()
}
```

```console
$ grousy bench --target c64 chain.grousy table.grousy --fn run --dump acc
variant       program   run bytes   calls     cycles  per call    zp  other
chain.grousy      237         191       1       3586      3586     1     64
table.grousy      245         199       1       3110      3110     1     64
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  chain.grousy: acc $0002 u8, ops $0900 [u8; 64]
  table.grousy: acc $0002 u8, ops $0900 [u8; 64]
Results:
  chain.grousy: acc = 208
  table.grousy: acc = 208
```

The same with 8 values:

```grousy
// chain8.grousy
var ops: [u8; 64]
var acc: u8

fn run() {
    for i in 0..64 {
        match ops[i] {
            0 => acc += 1
            1 => acc += 2
            2 => acc += 3
            3 => acc += 4
            4 => acc ^= 5
            5 => acc ^= 6
            6 => acc ^= 7
            7 => acc ^= 8
        }
    }
}

fn main() {
    for i in 0..64 { ops[i] = i & 7 }
    run()
}
```

```grousy
// table8.grousy
var ops: [u8; 64]
var acc: u8

fn run() {
    for i in 0..64 {
        indexed match ops[i] & 7 {
            0 => acc += 1
            1 => acc += 2
            2 => acc += 3
            3 => acc += 4
            4 => acc ^= 5
            5 => acc ^= 6
            6 => acc ^= 7
            7 => acc ^= 8
        }
    }
}

fn main() {
    for i in 0..64 { ops[i] = i & 7 }
    run()
}
```

```console
$ grousy bench --target c64 chain8.grousy table8.grousy --fn run --dump acc
variant        program   run bytes   calls     cycles  per call    zp  other
chain8.grousy      142          96       1       2431      2431     1     64
table8.grousy      150         104       1       2951      2951     1     64
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  chain8.grousy: acc $0002 u8, ops $0900 [u8; 64]
  table8.grousy: acc $0002 u8, ops $0900 [u8; 64]
Results:
  chain8.grousy: acc = 80
  table8.grousy: acc = 80
```

`indexed match` does not check its value: list every value that can occur, or mask it into the span
as here (`& 15` with patterns 0 to 15). `_` catches only values inside the span that no pattern lists.

## 10. What not to rewrite

The optimizer already does these, so write the plain form:

- A local copy of an element costs no code: `var v: u8 = a[i]`, then `if a[i + 1] < v`, compares
  the element directly (`cmp a,x`). Below, both versions have the same bytes and cycles; the first
  keeps a byte of zero page for `v` (`main.v`), which nothing reads.
- `a[i + 1]` in a `for` loop whose bounds prove the sum does not wrap is `lda a+1,x`, with no add.
- Loop counters, and a global used by one function in its loop, stay in free registers across it.
- The variables used most go in zero page; arrays are placed so their indexed range does not cross
  a page when there is room.
- `return a > b` from a `-> bool` function is a subtract into the carry, with no branch.

```console
$ grousy bench --target c64 --decl 'var a: [u8; 100]' --decl 'var n: u8' --code 'for i in 0..100 { a[i] = i ^ 5 }; for i in 0..99 { var v: u8 = a[i]; if a[i + 1] < v { n += 1 } }' --code 'for i in 0..100 { a[i] = i ^ 5 }; for i in 0..99 { if a[i + 1] < a[i] { n += 1 } }' --dump n
variant   program  main bytes   calls     cycles  per call    zp  other
code 1         67          34       1       3458      3458     2    100
code 2         67          34       1       3458      3458     1    100
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  code 1: n $0002 u8, a $0900 [u8; 100], main.v $0003 u8
  code 2: n $0002 u8, a $0900 [u8; 100]
Results:
  code 1: n = 62
  code 2: n = 62
```

## 11. A 16-bit value or a pointer from two bytes: one half at a time

A shift by 8 and a `|` (or a `+`, when one byte is the whole low half) send each byte straight to its
place, and so do the halves of a local `u16` (`t.lo`, `t.hi`). The halves of a global cost more:

```grousy
// combine.grousy
data lo: [u8; 4] = [1, 2, 3, 4]
data hi: [u8; 4] = [$20, $24, $28, $2C]
var y: u8
var page: u8
var col: u8
var p: ptr u8 @ zp

fn set_row() {
    p = ((hi[y] ^ page) as u16 << 8 | (lo[y] + col) as u16) as ptr u8
}

fn main() {
    y = 2
    page = $60
    col = 5
    set_row()
}
```

```grousy
// halves.grousy
data lo: [u8; 4] = [1, 2, 3, 4]
data hi: [u8; 4] = [$20, $24, $28, $2C]
var y: u8
var page: u8
var col: u8
var p: ptr u8 @ zp

fn set_row() {
    var t: u16 = 0                  // no code for the 0, and no copy of t
    t.lo = lo[y] + col
    t.hi = hi[y] ^ page
    p = t as ptr u8
}

fn main() {
    y = 2
    page = $60
    col = 5
    set_row()
}
```

```grousy
// global.grousy
data lo: [u8; 4] = [1, 2, 3, 4]
data hi: [u8; 4] = [$20, $24, $28, $2C]
var y: u8
var page: u8
var col: u8
var p: ptr u8 @ zp
var t: u16                          // a global is stored too

fn set_row() {
    t.lo = lo[y] + col
    t.hi = hi[y] ^ page
    p = t as ptr u8
}

fn main() {
    y = 2
    page = $60
    col = 5
    set_row()
}
```

```console
$ grousy bench --target c64 combine.grousy halves.grousy global.grousy --fn set_row --dump p
variant         program  set_row bytes   calls     cycles  per call    zp  other
combine.grousy       69          18       1         31        31     5      0
halves.grousy        69          18       1         31        31     7      0
global.grousy        81          26       1         43        43     7      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  combine.grousy: y $0002 u8, page $0003 u8, col $0004 u8, p $0005 ptr u8
  halves.grousy: y $0002 u8, page $0003 u8, col $0004 u8, p $0005 ptr u8, set_row.t $0007 u16
  global.grousy: y $0002 u8, page $0003 u8, col $0004 u8, p $0005 ptr u8, t $0007 u16
Results:
  combine.grousy: p = 18440
  halves.grousy: p = 18440
  global.grousy: p = 18440
```

Write the one that reads best, and keep `t` local. A table of pointers (`data rows: [ptr u8; N]`) and `p = rows[y] + base`, with a `u16`
`base`, is another good way when the addresses can be in a table.

## 12. An index next to `p[k]`: compare with an `inline fn` that takes it `using X`

`d[0]` through a pointer needs Y. With the loop's counter in X, another index in the same statement
needs Y too, so Y is loaded again and again. An `inline fn` with the index `using X` leaves Y for the
pointer, but the counter moves to memory, which costs cycles on every pass. Which is faster depends on
the loop, so **measure both versions with `grousy bench`**. Here the helper is faster: each pass draws
three bytes, and the image is read through a pointer, which needs Y as well.

```grousy
// three.grousy
data opaque: [u8; 128] = [(i * 37 + 11) % 256 for i in 0..128]
data flip: [u8; 128] = [(i * 91 + 7) % 256 for i in 0..128]
data image: [u8; 14] = [i * 9 for i in 0..14]
var screen: [u8; 256]
var d: ptr u8 @ zp

fn draw(l: ptr u8) {
    for i in 0..14 {
        var a: u8 = l[i]
        d[0] = (d[0] | opaque[a]) ^ flip[a]
        var b: u8 = a ^ 5
        d[1] = (d[1] | opaque[b]) ^ flip[b]
        var c: u8 = a >> 1
        d[2] = (d[2] | opaque[c]) ^ flip[c]
        d += 16
    }
}

fn main() {
    d = addr(screen)
    draw(addr(image))
}
```

```grousy
// three_x.grousy
data opaque: [u8; 128] = [(i * 37 + 11) % 256 for i in 0..128]
data flip: [u8; 128] = [(i * 91 + 7) % 256 for i in 0..128]
data image: [u8; 14] = [i * 9 for i in 0..14]
var screen: [u8; 256]
var d: ptr u8 @ zp

inline fn put0(b: u8 using X) { d[0] = (d[0] | opaque[b]) ^ flip[b] }
inline fn put1(b: u8 using X) { d[1] = (d[1] | opaque[b]) ^ flip[b] }
inline fn put2(b: u8 using X) { d[2] = (d[2] | opaque[b]) ^ flip[b] }

fn draw(l: ptr u8) {
    for i in 0..14 {
        var a: u8 = l[i]
        put0(a)
        put1(a ^ 5)
        put2(a >> 1)
        d += 16
    }
}

fn main() {
    d = addr(screen)
    draw(addr(image))
}
```

```console
$ grousy bench --target c64 three.grousy three_x.grousy --fn draw --dump screen:20
variant         program  draw bytes   calls     cycles  per call    zp  other
three.grousy        403          82       1       1775      1775     7    256
three_x.grousy      394          73       1       1664      1664     6    256
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  three.grousy: d $0002 ptr u8, screen $0994 [u8; 256], draw.l $0004 ptr u8, draw.a $0006 u8, draw.b $0007 u8, draw.c $0008 u8
  three_x.grousy: d $0002 ptr u8, screen $098B [u8; 256], draw.l $0004 ptr u8, draw.i $0006 u8, draw.a $0007 u8
Results:
  three.grousy: screen:20 = 0C 0A 0C 00 00 00 00 00 00 00 00 00 00 00 00 00 62 8C EC 00
  three_x.grousy: screen:20 = 0C 0A 0C 00 00 00 00 00 00 00 00 00 00 00 00 00 62 8C EC 00
```

Here it is slower: each pass draws one byte, and its index comes straight from an array, so it can be
loaded into Y when it is needed and is never stored:

```grousy
// one.grousy
data opaque: [u8; 128] = [(i * 37 + 11) % 256 for i in 0..128]
data flip: [u8; 128] = [(i * 91 + 7) % 256 for i in 0..128]
data image: [u8; 14] = [i * 9 for i in 0..14]
var screen: [u8; 256]
var d: ptr u8 @ zp

fn draw() {
    for i in 0..14 {
        var a: u8 = image[i]
        d[0] = (d[0] | opaque[a]) ^ flip[a]
        d += 16
    }
}

fn main() {
    d = addr(screen)
    draw()
}
```

```grousy
// one_x.grousy
data opaque: [u8; 128] = [(i * 37 + 11) % 256 for i in 0..128]
data flip: [u8; 128] = [(i * 91 + 7) % 256 for i in 0..128]
data image: [u8; 14] = [i * 9 for i in 0..14]
var screen: [u8; 256]
var d: ptr u8 @ zp

inline fn put(b: u8 using X) { d[0] = (d[0] | opaque[b]) ^ flip[b] }

fn draw() {
    for i in 0..14 {
        put(image[i])
        d += 16
    }
}

fn main() {
    d = addr(screen)
    draw()
}
```

```console
$ grousy bench --target c64 one.grousy one_x.grousy --fn draw --dump screen:20
variant       program  draw bytes   calls     cycles  per call    zp  other
one.grousy        349          36       1        677       677     3    256
one_x.grousy      354          41       1        793       793     3    256
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  one.grousy: d $0002 ptr u8, screen $095E [u8; 256], draw.a $0004 u8
  one_x.grousy: d $0002 ptr u8, screen $0963 [u8; 256], draw.i $0004 u8
Results:
  one.grousy: screen:20 = 0C 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 62 00 00 00
  one_x.grousy: screen:20 = 0C 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 62 00 00 00
```

One helper with the pointer and the offset as parameters, `inline fn put(p: ptr u8, k: u8, b: u8 using X)` called as
`put(d, 1, a ^ 5)`, gives the same code: neither is stored (section 6). smashy smashy's `draw_lines` (`apple2.md`,
section 6) is the three-byte kind: 2,565 cycles without the helpers and 2,326 with them.

## 13. Small choices that add up

- **A sum that does not change in a loop goes in a local before it.** The compiler works it out again on each pass, as the
  source says. Here the local takes 1 byte of memory and the code no byte more, and the program is 22% faster:

```grousy
// within.grousy
var xs: [u8; 100]
var near: u8
var left: u8 = 40
var width: u8 = 20

fn main() {
    for i in 0..100 { xs[i] = i + i }
    for i in 0..100 {
        if xs[i] < left + width { near += 1 }
    }
}
```

```grousy
// before.grousy
var xs: [u8; 100]
var near: u8
var left: u8 = 40
var width: u8 = 20

fn main() {
    for i in 0..100 { xs[i] = i + i }
    var right: u8 = left + width
    for i in 0..100 {
        if xs[i] < right { near += 1 }
    }
}
```

```console
$ grousy bench --target c64 within.grousy before.grousy --dump near
variant        program  main bytes   calls     cycles  per call    zp  other
within.grousy       84          43       1       5044      5044     3    100
before.grousy       84          43       1       3955      3955     4    100
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  within.grousy: near $0002 u8, left $0003 u8, width $0004 u8, xs $0900 [u8; 100]
  before.grousy: near $0002 u8, left $0003 u8, width $0004 u8, xs $0900 [u8; 100], main.right $0005 u8
Results:
  within.grousy: near = 30
  before.grousy: near = 30
```

- **A call in an `interrupt fn` costs the handler more than the call:** any `jsr` counts as changing A, X and Y, so the
  handler saves all three (22 cycles more than A alone) and starts with a `cld`, and `keeps` on the function does not
  help. Make the function an `inline fn`, or list the registers with `saves` (`language.md` section 11, with its risk).
- **`noinit` on an array the program fills itself** (`noinit var buffer: [u8; 1000]`): the startup code does not
  clear it.
- **A register parameter** (`using A`, `X` or `Y`) for a small function that uses its argument at once: no
  store and no load of a parameter's byte (section 7 has the exception).
- **Count down when the order does not matter**: `for i in n..0 step -1 { a[i - 1] = 0 }` ends on the flag the
  decrement sets. Clearing 100 bytes with a variable count takes 1012 cycles that way, and 1314 counting up.
- **Whole pages at fixed addresses with a loop of your own.** `mem.fill` takes any address and count, at 11
  cycles a byte. Four stores in one loop fill the 1,024 bytes of a text screen in 6,409 cycles, against
  11,364:

```grousy
// pages.grousy
const SCREEN: ptr u8 = $0400

fn main() {
    for i in 0..=255 {
        SCREEN[i] = $20
        (SCREEN + 256)[i] = $20
        (SCREEN + 512)[i] = $20
        (SCREEN + 768)[i] = $20
    }
}
```

- **Up to 255 bytes between known addresses with a loop of your own**, in place of `mem.copy` or `text.put`:

```grousy
// copy.grousy
var src: [u8; 200]
var dst: [u8; 200]
var count: u8 = 200

fn main() {
    for i in 0..count { dst[i] = src[i] }
}
```

  It is as short as the call and about 12% faster (200 bytes: 3,412 cycles against 3,850), and the program does
  without the library's routine. `count` is a `u8`.
- **`wide.inc24_fast`, `wide.inc32_fast` and `wide.add32_fast` for a variable's address** (`addr(score)`), in place
  of `inc24`, `inc32` and `add32`: `add32_fast` takes less than half the cycles, for up to 22 bytes more at each
  call. Its two numbers must be different variables; `add32(addr(a), addr(a))` doubles one. Through a pointer known
  only at run time they gain little or nothing.
- **Leave a block early with `while true { ... break }`**, a loop that runs once, in place of a flag or nested
  `if`s. With `break` as its last statement, the loop costs nothing: each `break` in it is one branch.
- **`data` in a module that nothing names is left out** of the program, so a module can hold more tables
  than one program uses. In the main file it is kept.
