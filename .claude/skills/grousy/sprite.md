# A whole program: a sprite moved by the joystick

A ship sprite that the joystick in port 2 moves around the screen, checked and measured without a
C64. The pattern: keep the logic in a module that takes its inputs as parameters, run it from a
small check program in the emulator, and keep the hardware in the main program.

## 1. The logic, without hardware

The joystick in port 2 is bits 0-4 of `c64.cia1.port_a` (`$DC00`): up, down, left, right, fire. A
bit is 0 while pressed. (The `joystick` module turns them round and finds new presses: section 5.) A sprite's x position has 9 bits (0-511), so `x` is a `u16`; the visible
area is about x 24 to 320 and y 50 to 229.

```grousy
// ship.grousy
const UP: u8 = 1
const DOWN: u8 = 2
const LEFT: u8 = 4
const RIGHT: u8 = 8
const FIRE: u8 = 16

const MIN_X: u16 = 24
const MAX_X: u16 = 320
const MIN_Y: u8 = 50
const MAX_Y: u8 = 229

var x: u16 = 160
var y: u8 = 140
var shots: u8

// One frame of movement from the joystick bits (0 = pressed).
fn move(joy: u8) {
    if joy & LEFT == 0 && x > MIN_X { x -= 1 }
    if joy & RIGHT == 0 && x < MAX_X { x += 1 }
    if joy & UP == 0 && y > MIN_Y { y -= 1 }
    if joy & DOWN == 0 && y < MAX_Y { y += 1 }
    if joy & FIRE == 0 { shots += 1 }
}
```

`ship.grousy` has no `main`: it is a module, imported by the programs below.

## 2. Check it in the emulator

A check program calls `move` with joystick values a C64 would give and leaves the results in
memory. Right for 200 frames must stop at 320 (past 255, so the high byte is used), then up and left
together for 100 frames:

```grousy
// check.grousy
import ship

const NONE: u8 = 0b1111_1111

var after_right: u16
var after_up_left: u8

fn main() {
    for _ in 0..200 { ship.move(NONE ^ ship.RIGHT) }
    after_right = ship.x
    for _ in 0..100 { ship.move(NONE ^ ship.UP ^ ship.LEFT) }
    after_up_left = ship.y
    ship.move(NONE)
}
```

```console
$ grousy run --target c64 check.grousy --dump after_right --dump after_up_left --dump ship.x --dump ship.shots
Main returned: 26402 cycles (26365 in main)
A=$10 X=$5A Y=$C3 SP=$FF PC=$0827
after_right $0006 u16 = 320 ($0140)
after_up_left $0008 u8 = 50 ($32)
ship.x $0002 u16 = 220 ($00DC)
ship.shots $0005 u8 = 0 ($00)
```

The values agree with the rules: x stops at 320, y goes from 140 down 90 to the top limit 50, and x
moves left 100 from 320 to 220. No frame pressed fire.

How long does one call take? `grousy bench` measures one function of a program:

```console
$ grousy bench --target c64 check.grousy --fn ship.move
variant       program  ship.move bytes   calls     cycles  per call    zp  other
check.grousy      170          83     301      20634        68     4      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  check.grousy: after_right $0006 u16, after_up_left $0008 u8, ship.move.joy $000B u8
```

About 70 cycles a frame, of the about 19,700 in a PAL frame: there is no reason to write it in assembly.

## 3. The program

```grousy
// game.grousy
import c64
import ship

var shape: [u8; 63] @ $0340        // sprite block 13, free RAM below the program
var pointer0: u8 @ $07F8           // sprite 0's pointer, after the screen at $0400

data ship_shape: [u8; 63] = [
    $00, $18, $00,
    $00, $3C, $00,
    $00, $7E, $00,
    $00, $FF, $00,
    $01, $FF, $80,
    $03, $FF, $C0,
    $07, $FF, $E0,
    $0F, $FF, $F0,
    $1F, $FF, $F8,
    $3F, $FF, $FC,
    $7F, $FF, $FE,
    $FF, $FF, $FF,
    $FF, $E7, $FF,
    $FF, $C3, $FF,
    $FE, $00, $7F,
    $FC, $00, $3F,
    $F8, $00, $1F,
    $F0, $00, $0F,
    $E0, $00, $07,
    $C0, $00, $03,
    $80, $00, $01
]

// Wait until the beam has passed the bottom of the screen, once per frame.
fn wait_frame() {
    while c64.vic.raster != 250 { }
    while c64.vic.raster == 250 { }
}

fn show() {
    c64.vic.sprite0_x = ship.x.lo
    c64.vic.sprite_x_msb = ship.x.hi       // bit 0 is sprite 0's ninth bit
    c64.vic.sprite0_y = ship.y
    if ship.shots & 4 != 0 { c64.vic.border = c64.RED } else { c64.vic.border = c64.BLACK }
}

fn main() {
    for i in 0..63 { shape[i] = ship_shape[i] }
    pointer0 = $0340 / 64
    c64.vic.sprite_color[0] = c64.YELLOW
    c64.vic.sprite_enable = 1
    show()
    while true {
        wait_frame()
        ship.move(c64.cia1.port_a)
        show()
    }
}
```

```console
$ grousy --target c64 game.grousy
Wrote game.prg
Code and data: $0801-$090E (270 bytes)
Variables after the program: 0 bytes
Zero page:
$02  2  ship.x
$04  1  ship.y
$05  1  ship.shots
$06  1  ship.move.joy
```

- `shape` and `pointer0` are fixed addresses: the VIC finds sprite data in 64-byte blocks of its
  16 KB bank (block 13 is `$0340`), and the pointers at the end of the screen.
- The shape can stay in the program instead, with no copy: `data ship_shape: [u8; 64] @ align(64) = [...]`
  (64 bytes, so it fills its block) and `pointer0 = (addr(ship_shape) as u16 >> 6) as u8`. `addr()` of a
  `data` table is a pointer, which cannot be shifted ("Only numbers can be shifted"), so it is turned into
  a `u16` first. This is worked out at run time, not folded to a constant: six `lsr`/`ror` pairs on a
  two-byte temporary, 34 bytes and about 80 cycles, fine once at start-up but not in a frame loop. For a
  constant, place the table at a fixed address and shift that: `const SHIP_AT: u16 = $2000`,
  `data ship_shape: [u8; 64] @ SHIP_AT = [...]`, `pointer0 = (SHIP_AT >> 6) as u8` is `lda #$80 / sta`.
  The table must be in the VIC's bank (the first 16 KB, where the program starts) and not at
  `$1000`-`$1FFF`, where the VIC sees the character ROM.
- I/O registers (`c64.vic`, `c64.cia1`) are volatile, so `wait_frame`'s loops read the raster
  register on every pass.
- In `grousy run` this program never leaves `wait_frame` (there is no VIC to move the raster line),
  so check it in VICE: `x64sc -autostart game.prg`, and map a joystick to port 2 in the settings.
  To check what it put in memory without VICE, stop it after some cycles:

```console
$ grousy run --target c64 game.grousy --cycles 20000 --dump pointer0 --dump '$D000:2' --dump '$D015:1'
Stopped after 20000 cycles; main had not returned: 20001 cycles (19979 in main)
A=$18 X=$3F Y=$C3 SP=$FD PC=$08A4
pointer0 $07F8 u8 = 13 ($0D)
$D000 (2 bytes):
  $D000  A0 8C
$D015 (1 byte):
  $D015  01
```

It stopped in `wait_frame` (the raster register is plain RAM there and keeps the start's pseudo-random `$18`, the A shown), after setting the
pointer, the position 160, 140 (`$A0`, `$8C`) and sprite 0 on.

## 4. Writing it faster, if it mattered

`move` is called once a frame, so it does not matter here. In a loop over many objects, apply
`costs.md`: an array of structs for the objects, `inline fn` for a small helper, and `grousy bench`
for each change.

To compare two versions of a module's function, put the other version in a folder of its own with
a copy of the check program: `import` looks in the program's folder first. Here the second version
tests right only when left is not pressed (a joystick cannot press both):

```grousy
// alt/ship.grousy
const UP: u8 = 1
const DOWN: u8 = 2
const LEFT: u8 = 4
const RIGHT: u8 = 8
const FIRE: u8 = 16

const MIN_X: u16 = 24
const MAX_X: u16 = 320
const MIN_Y: u8 = 50
const MAX_Y: u8 = 229

var x: u16 = 160
var y: u8 = 140
var shots: u8

fn move(joy: u8) {
    if joy & LEFT == 0 {
        if x > MIN_X { x -= 1 }
    } else if joy & RIGHT == 0 && x < MAX_X {
        x += 1
    }
    if joy & UP == 0 {
        if y > MIN_Y { y -= 1 }
    } else if joy & DOWN == 0 && y < MAX_Y {
        y += 1
    }
    if joy & FIRE == 0 { shots += 1 }
}
```

```grousy
// alt/check.grousy
import ship

const NONE: u8 = 0b1111_1111

var after_right: u16
var after_up_left: u8

fn main() {
    for _ in 0..200 { ship.move(NONE ^ ship.RIGHT) }
    after_right = ship.x
    for _ in 0..100 { ship.move(NONE ^ ship.UP ^ ship.LEFT) }
    after_up_left = ship.y
    ship.move(NONE)
}
```

`--fn` takes the function's full name, with its module (`--fn move` is an error that suggests
`ship.move`). Two variants with the same file name are shown by their paths:

```console
$ grousy bench --target c64 check.grousy --fn move
variant       program  move bytes   calls     cycles  per call    zp  other
check.grousy  error: There is no function 'move' in the program. Use 'ship.move': a module's function is named with its module
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
$ grousy bench --target c64 check.grousy alt/check.grousy --fn ship.move --dump after_right --dump after_up_left --dump ship.x
variant           program  ship.move bytes   calls     cycles  per call    zp  other
check.grousy          170          83     301      20634        68     4      0
alt/check.grousy      174          87     301      19604        65     4      0
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  check.grousy: after_right $0006 u16, after_up_left $0008 u8, ship.move.joy $000B u8
  alt/check.grousy: after_right $0006 u16, after_up_left $0008 u8, ship.move.joy $000B u8
Results:
  check.grousy: after_right = 320, after_up_left = 50, ship.x = 220
  alt/check.grousy: after_right = 320, after_up_left = 50, ship.x = 220
```

The results agree, and the second version is a little faster and a little larger.

## 5. The `joystick` module, and which port

`move` above needs only what is down now. A menu, a jump or a single shot needs what was just pressed.
`joystick` keeps both: call `read2` once a frame, from one place, and use `joystick.two`:

```grousy
// jump.grousy
import joystick

var x: u8 = 100
var jumps: u8
var landed: u8

fn frame() {
    joystick.read2()
    if joystick.two.held & joystick.LEFT != 0 { x -= 1 }          // every frame while down
    if joystick.two.pressed & joystick.FIRE != 0 { jumps += 1 }   // once for each press
    if joystick.two.released & joystick.FIRE != 0 { landed += 1 }
}

fn main() {
    for _ in 0..10 { frame() }
}
```

```console
$ grousy run --target c64 jump.grousy --set '$DC00=$EB' --dump x --dump jumps --dump landed
Main returned: 1138 cycles (1084 in main)
A=$00 X=$00 Y=$C3 SP=$FF PC=$0825
x $0002 u8 = 90 ($5A)
jumps $0003 u8 = 1 ($01)
landed $0004 u8 = 0 ($00)
```

`--set '$DC00=$EB'` holds left and fire for the whole run: ten moves, and one press.

- **A bit is 1 for down,** the other way round from the port. `held`, `pressed` and `released` are one byte each.
- **`clear2` when a menu closes:** the fire button that chose the entry is still down, and after `clear2` it is no
  new press in the game. Its release still shows.
- **A game for one player uses port 2.** Port 1 shares its lines with the keyboard: a joystick there types
  characters, and a key that is held while joystick 2 is moved can show as joystick 1. `read1` keeps a key alone from
  showing as a move, except for one read when the KERNAL's interrupt comes at the wrong moment.
- **`read1` and `clear1` write to `c64.cia1.port_a`** and leave `$7F` there. A program that scans the keyboard itself
  writes its column again after them. Its scan leaves columns 0-4 high for `read2`, and does not run in a handler
  that can interrupt a read (or the other way round).
- **Read in main or in a handler, not in both.** When the handler reads, main can use `joystick.two`, but then a
  press lasts only until the handler's next read, so main must look in every frame.
- **Costs:** `costs.md`, section 1. A program has the code and the variable only of the port it uses.
- In `grousy run`, `read1` takes `--set '$DC01=...'`. It also writes over what `--set` put in `$DC00`, since the
  ports are plain memory there, so check one port at a time.
