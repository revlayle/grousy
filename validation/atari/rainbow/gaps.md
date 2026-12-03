# Rainbow: gaps

Found while writing the program from the `tern` skill (V1 batch 7). To be sorted by a spec session.

1. **The test harness: the OS's display list.** `AtariChips` reads the display list from `SDLST` at
   line 8 of every frame, and `AtariChips.Os` left `SDLST` as the memory's start values. Until the
   program set its own list (in its first frame), the chips read a list made of those values, with
   display-list interrupts on many lines; with the program's DLIs on, the first frames ran the rainbow
   handler several times each and `main` missed two frames. The real OS starts with the screen
   editor's list, which has none. Fixed in the test project: `AtariChips.Os` now writes that list
   (`$BC20`, as on a 48 KB machine) and points `SDLST` at it. The other Atari validation results
   are unchanged. Not a compiler gap.
2. **No code shape worth a fix.** The DLI's loop is the shape of the skill's `rows.tern` (the colour
   loaded before `WSYNC`, one store after it). `var shift: u8 = phase` copies `phase` into the
   handler's frame once, which is right: `phase` is volatile (the vertical blank changes it).
3. **Not a gap: the band's last line.** The store of black after the last `WSYNC` lands at the start
   of the line after the band, so a few colour clocks at the band's lower corners keep its last colour.
   An effect of the timing, as on the machine.

## V1 fixes 4

Gap 3 (decision 2026-12-02): the band ends cleanly with black written as its last colour, a program
change. The DLI's loop colours 63 lines and the store of black after the last `WSYNC` makes the band's
64th line black, so the corners of the line after it keep black, not the band's last colour. The
rainbow now ends on line 103 (`VCOUNT` 51); the bytes are unchanged. The Altirra screenshot
(`expected/altirra-800-pal.png`) is not rewritten yet: in the unattended session that made the change,
Altirra's window could not be captured (every shot was black, also of the unchanged program).
