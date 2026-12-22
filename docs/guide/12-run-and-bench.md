# 12. Running and measuring: `grousy run` and `grousy bench`

[Guide index](README.md) · previous: [11. Writing fast Grousy](11-fast.md) · next: [13. Grammar](13-grammar.md)

The compiler has a built-in 6502 emulator. `grousy run` compiles a program and runs it in the emulator. Then it shows what you ask for: memory, the text screen, or where the cycles went. `grousy bench` runs two or more versions of the same work and compares their bytes and cycles. Both take the same `--target` as a build.

`grousy run` also takes a project file and a build name (`grousy run grousy.json nes`). Without a name, it uses the project's `default`. A file that is a build's main file runs as that build, with its map or cartridge ([1.2](01-getting-started.md#12-targets-and-project-files)). `grousy bench` also builds such a file as its build. Both are exact and repeatable: the same program gives the same cycles every time.

The output in this chapter is real. It comes from the programs shown, on the C64 target.

## 12.1 What the emulator is

The emulator is a cycle-exact 6502 (the CPU of the target, `nmos6502` for all four machines). It has plain RAM, and stand-ins for a few ROM routines on each machine. It does not emulate the chips:

- On the C64, there is no VIC-II, SID or CIA.
- On the Atari, there is no ANTIC, GTIA, POKEY or PIA.
- On the Apple II, there is no video or disk.
- On the NES, it keeps PPU memory and sprite memory, but not pixels.

Each machine's chapter lists its stand-ins: [C64](06-c64.md#67-grousy-run-on-the-c64), [Atari](07-atari.md#76-grousy-run-on-the-atari), [Apple II](08-apple2.md#85-grousy-run-on-the-apple-ii), [NES](09-nes.md#97-grousy-run-on-the-nes).

Thus `grousy run` checks a program's logic and measures its code. To check how the program looks and sounds, use the machine's emulator (VICE, Altirra, AppleWin, Mesen, [1.4](01-getting-started.md#14-running-a-program)).

A run does not start from a cleared machine. The emulator fills the memory that the program does not load with bytes from a fixed seed. A, X and Y are not zero, as on a machine after its ROM ran. Thus a program that reads memory that it never wrote goes wrong here as it would on the machine. The text screen starts blank, and input reads as idle (nothing pressed). A stand-in takes no cycles. A call to any other ROM routine stops the run.

## 12.2 `grousy run`

`sum.grousy`:

```grousy
import text

var table: [u8; 8] = [3, 1, 4, 1, 5, 9, 2, 6]
var total: u16

fn add_all() {
    for i in 0..len(table) {
        total += table[i] as u16
    }
}

fn main() {
    add_all()
    text.dec16($0400 as ptr u8, total)
}
```

```
> grousy run --target c64 sum.grousy --dump total --dump table:4 --screen
Main returned: 639 cycles (623 in main)
A=$02 X=$01 Y=$01 SP=$FF PC=$0817
total $0002 u16 = 31 ($001F)
table $08B3 [u8; 8] (4 bytes):
  $08B3  03 01 04 01
Screen ($0400, 40 x 25):
  |31                                      |
  |                                        |
  ...
```

- **The first line** tells how the run ended, and gives its cycles. It gives all the cycles, and the cycles from the call of `main` to its return. The difference is the startup code before `main`.
- **The registers** are as the run left them.
- **Each `--dump`** follows, then the screen.

The run ends in one of these conditions:

- `main` returns.
- The run reaches `--cycles` cycles (20,000,000 by default, about 20 seconds of a real machine).
- The program does something that stops the emulator: a call to a ROM routine with no stand-in, an undocumented opcode, a `brk` (except where a machine's chapter says otherwise), or an `indexed match` value outside its span.

| Option | What it does |
|---|---|
| `--dump <what>` | Show memory after the run. A variable (`total`, `main.count`, a module's `video.frames`), a variable with a byte count (`table:4`), a range (`$C000-$C0FF`) or a start and a count (`$C000:16`). You can give it more than one time. |
| `--screen` | Show the text screen: `$0400` on the C64, `SAVMSC` on the Atari, `$0400` in the Apple II's row order, nametable 0 on the NES (each tile shown as the character that the program's default encoding gives it). |
| `--set <a>=<v>` | Write the byte `v` at address `a` before the run, such as a joystick value: `--set $DC00=$7B`. You can give it more than one time. It takes addresses, not variable names, because the program's startup code sets its own globals after the load and would write over them. |
| `--irq <n>` | Raise an IRQ every `n` cycles, through the vector at `$FFFE` (12.4). |
| `--cycles <n>` | Stop after `n` cycles. |
| `--profile` | Show the cycles of each function and each source line (12.5). |
| `--json` | Print the result as JSON (12.8). |
| `--max-errors <n>`, `--no-warnings`, `--warnings-as-errors` | As for a build. |

The exit code tells how the run went, so a script can test it:

| Code | Meaning |
|---|---|
| 0 | `main` returned, with no error |
| 1 | The program did not compile |
| 2 | `main` did not return: the cycle limit, or a stop |
| 3 | `main` returned, but the index check found an error (12.6) |
| 4 | An internal error in the compiler |

## 12.3 Input and frames

**Input.** Every input reads as idle unless you write it with `--set`. The value stays for the full run, because nothing else writes it. On the C64, joystick 2 is `$DC00`, active low: `$7F` is nothing pressed, `$7B` is left held (bit 2 clear), and `$6F` is fire. Each machine's chapter gives its idle values.

**Frames.** Without the video chip, nothing marks a frame. Thus a loop that waits for a raster line (`while c64.vic.raster != 250 { }`) never ends, because `$D012` is plain RAM here. A game whose frame comes from an interrupt can run in `grousy run` with `--irq`, which does the work of the raster interrupt. `stick.grousy` counts 50 frames and moves `x` left while the joystick is held:

```grousy
import c64

var x: u8 = 100
var frames: u8

interrupt fn frame() {
    c64.vic.irq_status = 1          // acknowledge the raster interrupt
    frames += 1
}

fn main() {
    c64.interrupts_off()
    c64.kernal_off()
    c64.cia_irqs_off()
    c64.set_irq(addr(frame))
    c64.vic.raster = 250
    c64.vic.irq_enable = 1
    c64.interrupts_on()
    while frames < 50 {
        var seen: u8 = frames
        while frames == seen { }    // wait for the next frame
        if c64.cia1.port_a & 4 == 0 {   // joystick 2 left
            x -= 1
        }
    }
}
```

With no interrupt, the run waits for the first frame until the cycle limit:

```
> grousy run --target c64 stick.grousy --dump x --dump frames
Stopped after 20000000 cycles; main had not returned: 20000001 cycles (19999975 in main)
A=$00 X=$93 Y=$08 SP=$FD PC=$0846
x $0004 u8 = 100 ($64)
frames $0005 u8 = 0 ($00)
```

With an IRQ every PAL frame (63 cycles x 312 lines = 19,656 cycles, and on NTSC 65 x 263 = 17,095) and joystick 2 held left:

```
> grousy run --target c64 stick.grousy --irq 19656 --set $DC00=$7B --dump x --dump frames
Main returned: 983306 cycles (983280 in main), 50 interrupts
A=$32 X=$93 Y=$08 SP=$FF PC=$081F
x $0004 u8 = 50 ($32)
frames $0005 u8 = 50 ($32)
```

`--irq` goes through `$FFFE`. Thus, on the C64, it gets to a handler installed with `c64.set_irq` (with the KERNAL switched off). It does not get to a handler installed through `$0314` with `c64.set_kernal_irq`, because in `grousy run` there is no KERNAL ROM to pass the interrupt on. The NES needs no `--irq`. The emulator starts a frame every 29,781 cycles, sets the vblank flag, and raises the NMI when bit 7 of `$2000` is set ([9.7](09-nes.md#97-grousy-run-on-the-nes)).

## 12.4 Interrupts and the cycle count

For a run with interrupts, the first line counts them (`50 interrupts`). The cycles in `main` include the interrupts that came while `main` ran, as the time of a real frame does. To see the handler's own share, use `--profile`. For `stick.grousy`, the function table has `frame  50 calls  1200 cycles` next to `main`, and lists the handler's lines with the others. The emulator checks a handler in the same way as all code, which includes index errors.

## 12.5 `--profile`: where the cycles go

```
> grousy run --target c64 sum.grousy --profile
Main returned: 639 cycles (623 in main)
A=$02 X=$01 Y=$01 SP=$FF PC=$0817
Functions (cycles include the functions they call):
  main                            1 calls        623 cycles
  text.dec16                      1 calls        400 cycles
  add_all                         1 calls        183 cycles
; Per source line: bytes, the cycles of its instructions once each (+: a branch or page crossing adds more), how often its first instruction ran, and the cycles they took in the run.
; file         line bytes  cycles     runs run cycles  addresses                source
  sum.grousy      6     1       6        1          6  $089A                    fn add_all() {
  sum.grousy      7     7      8+        1         57  $0887-$0888 $0895-$0899  for i in 0..len(table) {
  sum.grousy      8    12     19+        8        120  $0889-$0894              total += table[i] as u16
  sum.grousy     12     1       6        1          6  $0830                    fn main() {
  sum.grousy     13     3       6        1          6  $081A-$081C              add_all()
  sum.grousy     14    19      28        1         28  $081D-$082F              text.dec16($0400 as ptr u8, total)
  text.grousy    52     4       5        1          5  $0831-$0834              var n: u8 = 0
  ...
                  -    13      19        1         16  $080D-$0819              (startup)
; total 639 cycles
```

The function table is sorted by cycles. In the line table, `cycles` is the cycles of the line's instructions, each counted one time. This is the same number as in the listing. `run cycles` is what they took in this run: `total += ...` ran 8 times for 120 cycles. The line of a loop's header also holds the loop's own test and step. Thus its runs count how often the program entered the loop, and its cycles include every pass. The table also lists library lines, under their own file. Read it with the listing (`.lst`) to find which lines to work on.

## 12.6 The index check

`grousy run` checks every array index that is a variable, to help you debug. The program itself has no check, and runs the same with or without it ([10.2](10-behavior.md#102-indexes-are-not-checked)). The emulator prints a bad index with its source line, and the run continues. Thus one run shows every bad access:

```grousy
var marks: [u8; 4]
var n: u8 = 5

fn main() {
    for i in 0..n {
        marks[i] = 1
    }
}
```

```
> grousy run --target c64 bad.grousy
Main returned: 143 cycles (87 in main)
A=$01 X=$05 Y=$C3 SP=$FF PC=$081F
Index check (the program has no check; the emulator found these):
  bad.grousy:6: Index 4 is outside 'marks', which has 4 elements
      marks[i] = 1
```

The exit code is 3. The emulator reports each location one time. When the location went wrong more than one time, it adds a count (`... which has 4 elements (3 times)` with `n` = 7). When the compiler can see that an index is wrong, it gives a compile error instead (`for i in 0..=4` here). The emulator does not check pointer accesses (`p[i]`) and `asm` blocks. It also reports an `indexed match` value outside its span, and stops the run, because the jump would go to the bytes that follow the tables.

## 12.7 `grousy bench`

`grousy bench` compiles and runs each variant as `grousy run` does, and prints one line for each variant. A variant is a whole program (a `.grousy` file), or statements given with `--code`, which become the body of `main`. `--decl` adds declarations before `main` for every `--code` variant: imports first, then globals and functions.

```
> grousy bench --target c64 --decl "import mem" --decl "var buf: [u8; 200]" --code "for i in 0..200 { buf[i] = 0 }" --code "mem.fill(addr(buf), 0, 200)" --dump buf:4
variant   program  main bytes   calls     cycles  per call    zp  other
code 1         42          13       1       2807      2807     0    200
code 2         89          22       1       3455      3455     0    200
Memory (zp: zero page bytes, other: the rest; the measured function's variables and the program's globals):
  code 1: buf $082B [u8; 200]
  code 2: buf $085A [u8; 200]
Results:
  code 1: buf:4 = 00 00 00 00
  code 2: buf:4 = 00 00 00 00
```

The columns:

| Column | Meaning |
|---|---|
| `program` | The bytes of the whole program |
| `main bytes` (or `f bytes` with `--fn f`) | The measured function's own bytes |
| `calls` | How many times the program called it |
| `cycles` | Its cycles in the run, which include the functions that it calls |
| `per call` | `cycles` / `calls` |
| `zp`, `other` | Bytes of memory for the measured function's variables and the program's globals: in zero page, and in other memory |

Here the plain loop is smaller and faster than the library's `mem.fill` for 200 bytes. `fill` is for any count up to 65,535, and works one page at a time. It pays for this on a short count.

The output shows `--dump` for each variant, so that you can check that the variants do the same work. A bench with versions that disagree measures nothing. **`--fn f`** measures one function of a whole program instead of `main`, called as the program calls it:

```
> grousy bench --target c64 sum.grousy --fn add_all --dump total
variant   program  add_all bytes   calls     cycles  per call    zp  other
sum.grousy      186          20       1        183       183     2      8
...
Results:
  sum.grousy: total = 31
```

To compare two versions of a function in a real program, make a copy of the program with the other version. Then bench both files with `--fn`. `--cycles`, `--irq`, `--set` and `--json` work as for `grousy run`. The bench does not show warnings, because a snippet frequently leaves a value unused. A variant that does not compile, does not return, or has an index error makes the bench fail, and the bench prints its errors. The exit code is 0 when every variant compiled, returned and passed the index check, and each `--dump` named something. Otherwise it is 1.

## 12.8 JSON output

`--json` prints the result as one JSON object, for scripts and coding agents. For `grousy run`, the object has:

- how the run ended
- the cycles and the registers
- the index errors
- each `--dump`, with its address, type, value and bytes
- the screen and the profile
- the diagnostics of the compile

```
> grousy run --json --target c64 sum.grousy --dump total
{
  "ok": true,
  "returned": true,
  "stop": "main returned",
  "cycles": 639,
  "mainCycles": 623,
  "interrupts": 0,
  "interruptCycles": 0,
  "registers": { "a": 2, "x": 1, "y": 1, "sp": 255, "pc": 2071 },
  "output": "",
  "indexErrors": [],
  "memory": [
    { "what": "total", "address": 2, "size": 2, "type": "u16", "value": 31, "bytes": [31, 0] }
  ],
  "screen": null,
  "functions": null,
  "lines": null,
  "diagnostics": []
}
```

(Here the short arrays are on one line.) `--screen` and `--profile` fill `screen`, `functions` and `lines`. `grousy bench --json` gives the same table as fields, with one object for each variant in `variants` (`programBytes`, `functionBytes`, `calls`, `cycles`, `cyclesPerCall`, `zeroPageBytes`, `otherBytes`, `memory`, `results`, `indexErrors`).

## 12.9 A run as a test

`grousy run` makes a good test for game logic. Put the logic in modules. Write a small `main` that imports them, sets up a known state, runs for a set number of frames, and leaves the result in memory. Then check the result with `--dump` (or the JSON) and the exit code. An example, with a game's own `level` and `player` modules:

```grousy
import level
import player

var steps: u8

fn main() {
    level.load(1)
    player.start()
    while steps < 200 {          // 200 frames of play
        player.update()
        steps += 1
    }
}
```

```
grousy run --target c64 test_jump.grousy --set $DC00=$6F --dump player.y --dump player.state
```

- **Fixed input:** `--set` holds a joystick value for the full run. For input that changes, let the test's `main` write the input variable that the game reads (for example `input.stick = ...` in each frame), not the hardware register.
- **Frames:** call the frame's work directly, as above. Or use `--irq` when the test runs the real loop that an interrupt drives (12.3).
- **Random numbers:** here, a seed read from hardware (the raster line, a timer) is the byte of the seeded memory, which is the same in every run. Set the seed in the test to get a known level.
- **Stop when done:** let `main` return. Then the exit code is 0, and a run that hangs shows as 2.

## 12.10 What `grousy run` does not show

- **Pictures and sound.** The emulator does not emulate a chip. Check sprites, colors, scrolling, display lists, PPU pixels and sound on the machine's emulator.
- **Timing against the video beam.** Code that waits for a raster line, or changes colors in the middle of a line, runs differently or never ends. The cycle counts of the code itself are still exact.
- **Ports that read a different value from the value written.** I/O registers are plain RAM. Thus a value set with `--set` stays only until the program writes that address. On the C64, `$DC00` is both joystick 2 and the keyboard's row select. A program that scans the keyboard writes `$DC00`. Thus the joystick value from `--set $DC00=$7B` is gone after the first scan. A real C64 would read the written value ANDed with the joystick. Check the controls of such a program on the machine's emulator. Alternatively, drive the logic from a test `main` that sets its input variables directly (12.9).
- **ROM routines without a stand-in.** A call to one stops the run, and the emulator gives its address. Each machine's chapter lists the stand-ins.
- **Disk writes.** The program can load its own overlays on the C64, the Atari and the Apple II. A file write stops the run.
