# Review: `ultimax`, a C64 cartridge without the KERNAL

Branch `ultimax` at `0d35dfb1`, from `main` at `e72f95d6`. First review of this branch.

Verdict: ready

The board does what the roadmap and the settled points of 2026-12-27 say, at 8 and 16 KB, and every "done when" item is met. There is no must-fix item. The four suggestions are two error messages, a report line and the example's picture.

What was run, on the branch:

- `dotnet test` in Debug: 14,766 compiler tests passed, 26 skipped, none failed; 51 CPU tests passed.
- Release: the ultimax, `addr()`, scroll, cartridge, platform file, skill and benchmark tests, 298 passed, 2 skipped.
- `GROUSY_REAL`, the C64's cartridge tests in VICE: all 14 passed. They include the example at both sizes, and sprites over a scrolling map against the same program as a `.prg`.
- About a dozen small programs on the board, with their listings.

Not run: the whole suite in Release and with `GROUSY_TARGET` set, and the emulator checks of the other machines. `docs/status.md` reports them.

## Findings

### 1. Suggestion: E1013 gives a vector's fix for a variable that only covers a vector

`src/Grousy.Compiler/Output/CartridgeBuild.cs:135` takes any overlap with a vector's two bytes as "this is the vector". A buffer or a screen that reaches the end of the ROM is told to write a handler:

```
var buf: [u8; 200] @ $FF38
fn main() { buf[1] = 3 }
```

"'buf' at $FF38-$FFFF is in the cartridge's ROM ($E000-$FFFF), which a program cannot change. Write data nmi_vector: u16 @ $FFFA = addr(nmi), with your interrupt fn, and do not change it at run time". The right fix is "Move it to RAM". The vector's fix should apply only when the variable lies wholly inside the vector's two bytes. Add this program to `A_variable_in_the_rom_is_an_error`.

### 2. Suggestion: `addr()` of a library function escapes the way to the program's code

`Checker.cs:45` (`PathFromOwnCode`) follows calls only, so a function whose address is taken is not on any way. Two results:

- `w = addr(c64.chrout)` builds with no message, and a jump through `w` goes into the cartridge's ROM. A direct `c64.chrout(65)` is E1024.
- `w = addr(c64.kernal_off)` is E1013, but at `platforms/c64/c64.grousy:272:18`, in the library, with no name of the program's own. That is what item (d) of question 268 set out to avoid.

Both are rare. If the checker records which functions a function takes the address of, the search can follow those too. If that is more than it is worth, add the first case to the known limitations.

### 3. Suggestion: the report calls the second piece of RAM the cartridge's

`CartridgeBuild.cs:395` prints "Cartridge: ultimax, 8 KB of ROM at $E000-$FFFF, 512 bytes of RAM at $0200-$03FF". On the NES that part names RAM on the board. Here it is the C64's own, and it reads as if the program had 512 bytes in all. Either leave it out when the range is in the machine's RAM, or name both pieces.

### 4. Suggestion: the example's ground line has a step in it

`examples/c64/ultimax.grousy:95` (`split`) writes the background as soon as the handler starts, which is in the visible part of the line. In `expected/ultimax-vice.png` the edge between sky and ground is lower on the left half than on the right, with a stray pixel where they meet, near the yellow ball. This is the example that people copy a raster split from. The skill's `raster.md` says where in a line a store is safe: wait for the end of the line before the store, then take the screenshot again.

## Checked, with no finding

- **`addr()` as a number:** right values and shapes for a field, a record of a `linear` array, a constant index, an offset that wraps below 0 and above `$FFFF`, and in `data`. The optimizer used the variable's name to see that its address is known elsewhere; that is safe to lose here, since it never removes stores to a variable at a fixed address. A store before a read through the pointer stays.
- **RAM in two pieces:** 1,990 bytes in `$0800-$0FFF` and 470 in `$0200-$03FF` in one program, cleared and used correctly.
- **`c64.irq_vector` at `$0314`** is now in the RAM for variables. When variables reach it, `set_kernal_irq` is the overlap error, so it does not overwrite one silently.
- **The vectors:** `data` over the reset vector, and a plain `fn` as the IRQ handler, are errors that say what to do. `kernal_irq_end` and `kernal_irq_next` are E1024.
- **The file:** the header's lines, and a packet for each 8 KB, as VICE wants them. `standard`'s image keeps its header and its one packet.
- **The startup file** sets the CPU port, the CIAs, the VIC-II and the SID before it shows the screen, and leaves interrupts off.
- **Simplicity:** the changes to the compiler are small and general; only comments in it name the board or the C64.

## Provisional choices (question 268)

None blocks, and each is cheap to change. (a) matters most to users: a variable at `$1000-$7FFF` or `$A000-$CFFF` builds, works in `grousy run`, and is lost on the machine. The same holds for one at `$8000-$9FFF` with an 8 KB image (`var v: u8 @ $8000` builds). The question and the skill name only the first two ranges, so add the third when the spec session settles it.

## Done when

- [x] `addr()` of a fixed variable is a known number, with the tests that the roadmap lists. The Apple II's new known result for Galaxy Stars comes from the timing alone (checked by the coding session).
- [x] `scroll` declares its screens: E1013 for the default ones on `standard`, a `.prg` no larger, and an error for a `.prg` that reaches them.
- [x] The two pieces of RAM were tested first, on a machine that also runs program files.
- [x] An example with a character set and sprites left in ROM, and a raster interrupt, runs in VICE at 8 and 16 KB.
- [x] `sprites.raster()` and `scroll.top()` run there from the program's own handler.
- [x] Each error has a test: E1013 (by every way to a vector), E1024, E1025, and E0893 for `io`.
- [x] A variable that the compiler places in the platform's volatile areas is not volatile.
- [ ] The guide's part: for the spec session after the merge, as planned.
