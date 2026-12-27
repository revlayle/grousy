# Follow-up review: `ultimax`, a C64 cartridge without the KERNAL

Branch `ultimax` at `86fdae35`. The first review (`ultimax.md`, of `0d35dfb1`) had no must-fix item and four suggestions. This one covers the fixes since then: `74814e68` and `3f296df1`.

Verdict: ready

All four suggestions are fixed, each with a test or a new expected picture. The fixes bring no new problem that I found, so there are no findings.

What was run, on the branch:

- `dotnet test` in Debug: 14,770 compiler tests passed, 26 skipped, none failed; 51 CPU tests passed.
- Release: the ultimax, cartridge, `addr()`, scroll, platform file, skill and benchmark tests, 332 passed, 6 skipped (the emulator checks).
- `GROUSY_REAL`: the C64's cartridge checks in VICE, all 14 passed.
- Eight small programs on the board, and the example's listing.
- The example in VICE by hand: two PAL frames and one NTSC frame. Three more starts gave no screenshot; one of them was a crash of VICE, which `docs/status.md` lists as a known limitation.

Not run: the whole suite in Release, `GROUSY_TARGET`, and the other machines' emulator checks. The fixes touch only cartridge errors, a report line and the example.

## The first review's suggestions

1. **E1013's fix for a buffer over a vector: fixed.** The vector's fix is given only when the variable lies inside the vector's two bytes. A 200-byte buffer at `$FF38` and a 6-byte array over all three vectors are told to move to RAM; one byte at `$FFFB` and two at `$FFFE` still get the vector's fix.
2. **`addr()` of a library function: fixed.** `PathFromOwnCode` follows addresses as well as calls. `addr(c64.chrout)`, `#c64.chrout.lo` in `asm`, a table, and a table reached through another table are E1024. The errors are at the program's own function. `addr()` in a branch that a constant removes is still allowed.
3. **The report: fixed.** The line ends after the ROM when the board's `ram` is the machine's own. The NES's RAM on the board stays.
4. **The example's ground: fixed.** By the listing, the store to the background ends about 62 to 69 cycles after the start of line 212, which is in the border on both PAL (63 cycles a line) and NTSC (65). Line 212 is not one where the VIC-II reads text, and the balls end on line 211. No line has two colors in the three frames taken by hand, the NTSC one included, which the tests do not cover.

## Checked, with no finding

- `data` at a fixed address that names a KERNAL routine, and that no function uses, builds. Nothing jumps through it. As a CPU vector it is an error of its own, since the routine is not an `interrupt fn`.
- E1024's new text matches `codes.md`.
- The branch merges into `main` without a conflict.

## Provisional choices (question 268)

Unchanged since the first review. None blocks.

## Done when

- [x] An example with a character set and sprites left in ROM, and a raster interrupt, runs in VICE at 8 and 16 KB.
- [x] `sprites.raster()` and `scroll.top()` run there from the program's own handler.
- [x] Each error has a test, the new cases of E1013 and E1024 included.
- [x] The two small items (`addr()` of a fixed variable, `scroll`'s screens), as checked in the first review; their tests pass.
- [ ] The guide's part: for the spec session after the merge, as planned.
