# Raster timing on the C64

Raster effects (colour bars, splits, a colour change partway down the screen) are stores to the
VIC-II's registers at the right moment of the beam. Written plainly in an interrupt handler they come
out with ragged edges, because the handler does not start on the same cycle every frame. This page
says why, where in a line a store is safe, and how `c64.stable()` makes the timing exact.

## 1. The frame

A PAL C64 draws 312 lines of 63 cycles: 19,656 cycles a frame, 50 frames a second. The raster
interrupt (`vic.raster` holds the line, `vic.irq_enable = 1` turns it on, and writing 1 to
`vic.irq_status` acknowledges it) comes at the start of its line. Lines 51 to 250 hold the 25 rows
of text, 8 lines each; the borders are above, below and at the sides.

Within a line, counting cycles from 0 at the interrupt's start of the line (the VIC-II's own count
starts at 1, so add one to compare with VIC-II documents):

| Cycles | The beam |
|---|---|
| 0-15 | the left side: off screen, then the left border |
| 16-55 | the text area, 8 pixels a cycle: a store on cycle 16 + k changes the colour from about column k |
| 56-62 | the right border, then off screen |

So a background colour (`vic.background`, `$D021`) written on cycles 0-15 changes the whole text
area of that line, and written on 56-62 the whole of the next line. Anywhere else the change shows
partway along the line. The VIC-II also shows one light grey pixel where a colour register is
written.

## 2. Bad lines

On the first line of each text row the VIC-II reads the row's 40 characters and stops the CPU
to do it: cycles 11 to 53, so the CPU loses 40 to 43 cycles on that line. These are the *bad lines*:
lines 48 to 247 whose low 3 bits equal the vertical scroll (the low 3 bits of `vic.control1`; 3
after the KERNAL's start, so lines 51, 59, 67, ...), with the screen on. A store that should land
on a bad line between cycles 11 and 53 lands on 54 or later instead.

Sprites take cycles too: about 2 cycles a sprite on each line it shows on, near the end of the line
before. Keep sprites off the lines where timing matters, or count them.

## 3. The interrupt's jitter

The CPU takes an interrupt only between instructions, so a handler starts 0 to 7 cycles late,
depending on what main was running (instructions take 2 to 7 cycles), and then the interrupt
itself takes 7 cycles and the handler's prologue (`cld`, saving A, X and Y) 15 more. A store at a
fixed place in the handler therefore lands on a cycle that varies by up to 7 from frame to frame:
8 pixels a cycle, 56 pixels of raggedness. Stores in the border (section 1) hide a few cycles of
it, which is enough for one colour change a line, placed by hand away from bad lines; for more,
make the timing exact.

## 4. `c64.stable()`

`c64.stable()`, called first in the handler, removes the jitter: it returns on cycle 9 of the line
two after the interrupt's line, in every frame, so every store after it lands on a fixed cycle. It
is an `interrupt fn` part (called from a handler, not from `main`), and acknowledges the raster
interrupt itself.

```tern
// bars.tern
import c64

const FIRST = 101               // the interrupt's line: lines 101 and 102 are not bad lines
var color: u8 = c64.RED

interrupt fn bar() {
    c64.stable()                // back on line 103, cycle 9
    c64.vic.background = color  // lda color (3 cycles), sta $D021 (written on its 4th): cycle 15
    color += 1
}

fn main() {
    c64.kernal_off()            // stable() needs the handler installed with set_irq
    c64.vic.control1 = $1B      // screen on, vertical scroll 3, line bit 8 clear
    c64.vic.raster = FIRST
    c64.vic.irq_status = $FF
    c64.vic.irq_enable = 1
    c64.set_irq(addr(bar))
    c64.interrupts_on()
    while true { }
}
```

The colour changes on line 103 exactly at the left edge of the text area, every frame. To change
a colour partway along a line, wait after `stable()` with straight-line code: an `asm` block of
`nop`s (2 cycles each; `bit $00` is 3). Count with the listing (`.lst`), which gives each
instruction's cycles; avoid branches and indexed accesses in timed code, since a taken branch or an
index that crosses a page costs a cycle more and depends on where the code lands.

How it works (the usual two-interrupt method): `stable()` points `$FFFE` at a second stage, sets
the raster interrupt one line later, acknowledges, enables interrupts and waits in `nop`s, so the
second interrupt comes at most one cycle late. The second stage drops its stack bytes, puts back
the handler and the line, and reads `$D012` on the line's last cycle or the next line's first; a
compare that still sees the old line takes one cycle more. It takes about a line and a half, and
its timing does not depend on where it is placed.

Rules:

- Install the handler with `c64.set_irq` after `c64.kernal_off()`; the second stage puts back the
  handler `set_irq` installed.
- Call `stable()` first in the handler. Neither the interrupt's line nor the next may be a bad line
  or have sprites on it; the interrupt's line may not be 255. The store after it lands on line + 2,
  which may be a bad line: then count from cycle 54.
- PAL only: the waits count 63-cycle lines. On an NTSC C64 (65 cycles) the edges are not stable.
- For several bars a frame, reprogram `vic.raster` for the next bar in the handler, as
  `examples/c64/stable.tern` does (24 bars, the interrupts on lines whose low 3 bits are 5, the
  bars starting on lines ending in 7).

## 5. Checking

`tern run` does not model the beam. Check raster code in VICE: a screenshot of a colour change
placed partway along the line (section 1) shows the timing; with `stable()` every change is at the
same x in every frame, and a cycle of jitter would move it 8 pixels.

```
C:\Vice\bin\x64sc.exe -default -warp -autostart bars.prg -limitcycles 8000000 -exitscreenshot shot.png
```
