# Review: V1 batch 7, a program per machine that uses its hardware (`v1-hardware-programs`)

Reviewed at `75184b4` (from `main` at `4295222`). Scope: roadmap V1, the batch 7 item (decision
2026-12-02). The branch adds four programs (`validation/c64/bars`, `validation/atari/rainbow`,
`validation/apple2/picture`, `validation/nes/valley`), their tests (`Programs/ValidationTests.Hardware.cs`),
a ProDOS MLI with files in memory for the tests (`Harness/ProDosFiles.cs`), and the screen editor's display
list in `AtariChips.Os`. No compiler or library change.

`dotnet test` in `../6502-language-dev`: 12,247 compiler tests pass, 12 skipped (`TERN_COMPARE` and the
`TERN_REAL` checks). The `TERN_REAL` checks were not run in this review; the four expected screenshots
were looked at and show what each README describes.

Verdict: not ready

Two must-fix findings, both in the programs, both cheap: `picture` reports the wrong ProDOS error when the
read-back fails (always `$00`), and `bars` never moves a sprite past x = 255, so its `$D010` code, its
README's claim and the test's `$D010` check are empty. Everything else holds: each machine's program
uses the hardware the roadmap names, the known results are checked against C# where they can be worked
out, the harness changes are correct and small, and the gaps are written up for the spec session.

## Findings

### 1. Must fix: `picture` loses the ProDOS error when the read-back fails

`validation/apple2/picture/src/main.tern:140-142`:

```
if read_back() {
    io.close()
    fail(22)
```

`fail()` (line 99-100) reads `io.status()`, but `io.close()` has run first and set the status again.
`io.close()` sets `err` to `ST_OK` when no file is open (`src/lib/apple2/io.tern:116-120`) and to the
CLOSE call's result otherwise, which succeeds. So every failure of `read_back()` shows
"FAILED: PRODOS ERROR $00" and leaves `error` at 0:

- `PICTURE` missing (OPEN gives `$46`): no file open, `close()` sets `ST_OK`, the screen says `$00`.
- A short file (READ returns fewer than 1,024 bytes, `io.read` sets `ST_EOF`, `$4C`): CLOSE succeeds,
  the screen says `$00`.
- An I/O error on READ (`$27`): the same.

This is the batch's example of file handling for a user, and the library's own `load()` keeps the
first error for this reason (`close_after_error`). Fix: call `fail(22)` before `io.close()`, or keep
`io.status()` before closing, as `close_after_error` does. The test does not reach this path (see 3).

### 2. Must fix: `bars`' sprites never pass x = 255, so `$D010` is never set

`validation/c64/bars/src/main.tern:20, 64, 69`: `sprite_wave` is `tables.wave(256, 100, 100)`, 0 to 200,
and `x = sprite_wave[...] + 24 + 24` is 48 to 248. `x.hi` is never non-zero, so `msb` is always 0:
`expected/frame-200.txt` has `$00` at `$D010` (the VIC dump's 17th byte), and the test's `$D010`
check (`ValidationTests.Hardware.cs:50-58`) compares 0 with 0 for every frame. The README (line 13,
"x goes past 255, so bit 8 is set in `$D010`") and `docs/status.md` ("x past 255 with `$D010`") say
otherwise. Sprites over the 255 line are the part of C64 sprite handling a program gets wrong most
often (spec's `c64.vic.sprite_x_msb`), so it is worth exercising, not only describing.

Fix: widen the wave so x crosses 255 (e.g. `wave(256, 148, 124)` with x = wave + 24 gives 48 to 296,
inside the visible 24-343), so some sprites have bit 8 set at frame 199 and in the still picture; then
check that the test's `msb` is non-zero at frame 200 (an `Assert.NotEqual(0, msb)` makes the check
meaningful), rewrite `expected/` and the VICE shot. Also fix the comment at line 64 ("x from 24 to
224 + 24"; it is 48 to 248 now, and the sprites are 8 steps of 256 apart, not "a quarter of a turn / 8").
If x should stay below 256, remove the `$D010` code and correct the README and status instead; the
first is the better test of the hardware.

### 3. Suggestion: test `picture`'s failure path

`ProDosFiles` makes every call succeed, so nothing runs `fail()`. A switch on `ProDosFiles` that fails
one call (e.g. a READ with `$27`, or no file on OPEN) and a test that checks `error` and text row 22
("FAILED: PRODOS ERROR $27") would have found finding 1 and would keep it fixed.

## Notes (no change asked)

- `AtariChips.Os` now writes the screen editor's list at `$BC20` after the program is loaded. The Atari
  platform's RAM ends at `$BC1F` (`Platform.cs:155`), so no program's image is overwritten; the other
  Atari results are unchanged (the suite passes).
- `ProDosFiles`' parameter offsets match the MLI's (CREATE, OPEN, READ/WRITE, GET/SET_FILE_INFO,
  SET_EOF, GET_EOF), and a READ that hits the end returns the bytes with no error and `$4C` only when
  nothing was read, as ProDOS does.
- `rainbow`'s and `valley`'s variables shared with their handlers have no `volatile`; spec 5's rule
  (a variable shared with an `interrupt fn` of its own module is volatile) covers them. `rainbow`'s
  `gaps.md` item 2 calls `phase` volatile, which is right by that rule.
- `valley` writes `camera` (a `u16`) in two steps in `move()` (the subtraction, then the clamp) while the
  NMI handler reads it; the main loop does this right after `wait_frame()`, well before the next NMI,
  so no torn value is seen.
- Question 210 (holding still for the screenshots) is reasonable as built and does not block.
- The gaps (two code shapes in `picture`, two in `valley`, a skill note in `bars`) are for the spec
  session, as the roadmap says.

## Done when (roadmap V1, batch 7)

- [x] C64: raster interrupts, sprites, the SID (`bars`). Sprites past x = 255 are claimed but not done
  (finding 2).
- [x] Atari: display list interrupts, player-missile graphics, POKEY (`rainbow`).
- [x] Apple II: hi-res and ProDOS files, a file written and read back (`picture`); its error report is
  wrong (finding 1).
- [x] NES: scrolling, sprites, the controller, bank switching (`valley`).
- [x] Each in `validation/<platform>/<program>/`, small, with a known result in the test suite's emulator
  checked against C# where it can be, and a `TERN_REAL` screenshot on the platform's emulator.
- [x] The test suite's emulator gets what each one needs, in the test project (`ProDosFiles`, the OS's
  display list in `AtariChips.Os`).
- [x] Gaps in each `gaps.md`, for a spec session.
- [x] No license check needed (written for the suite).
