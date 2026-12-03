# Follow-up review: V1 batch 7, the hardware programs (`v1-hardware-programs`)

Reviewed at `656af39`. Scope: the fixes for `docs/reviews/v1-hardware-programs.md` (commits `0be8ad4`,
`bf5d90a`, `656af39`). No compiler or library change.

`dotnet test` in `../6502-language-dev`: 12,249 compiler tests pass, 12 skipped (`TERN_COMPARE` and the
`TERN_REAL` checks), two more than at the first review (the new theory's two cases). The `TERN_REAL` checks
were not run; the rewritten `bars/expected/vice.png` was looked at and shows the bars and the balls, the
rightmost ones past the 255 line.

Verdict: ready

Both must-fix findings and the suggestion of the first review are fixed, each guarded by a test that
would fail without the fix. No new findings.

## Earlier must-fix items

### 1. `picture` loses the ProDOS error when the read-back fails: fixed

`validation/apple2/picture/src/main.tern:140-142` now calls `fail(22)` before `io.close()`, so `error`
and row 22 hold the read-back's status. The second `io.close()` after a failed close in `read_back()`
(its last line) finds no file open and does nothing harmful.

`Picture_reports_the_prodos_error_when_the_read_back_fails` (`ValidationTests.Hardware.cs`) runs the
program once to find the read-back's calls, then again with `ProDosFiles.FailAt` failing the last OPEN
(`$46`, no file open; the save's OPEN comes earlier) or the first READ (`$27`, file open; the save only
writes), and checks `error`, `parts` and the text "FAILED: PRODOS ERROR $xx" on row 22. The PRBYTE trap it
adds (`$FDDA`, two hex digits at `BASL + CH`) is test-side and matches the monitor routine's effect on
screen. `ProDosFiles`' change is two properties and one line; a failed call does nothing else, as asked.

### 2. `bars`' sprites never pass x = 255: fixed

`sprite_wave` is `tables.wave(256, 128, 124)` (4 to 252) and x = wave + 44, 48 to 296, inside the
visible 24-343. The sprites are 16 steps apart. `expected/frame-200.txt` has `$C0` at `$D010` (sprites 6
and 7 at `$111` and `$125`), and the test now asserts `msb != 0` before comparing it with `$D010`, so the
check means something. The y wave uses the same table, so y is 161 to 223 (was 160 to 210), still on
screen. The comment at line 64, the README's sprite text and its byte counts are corrected.

## Earlier suggestion

### 3. Test `picture`'s failure path: done

The test above; status records that it failed with `error` 0 before the fix.

## Done when (roadmap V1, batch 7)

- [x] C64: raster interrupts, sprites (now past x = 255 with `$D010`), the SID (`bars`).
- [x] Atari: display list interrupts, player-missile graphics, POKEY (`rainbow`).
- [x] Apple II: hi-res and ProDOS files, a file written and read back, its errors reported right (`picture`).
- [x] NES: scrolling, sprites, the controller, bank switching (`valley`).
- [x] Each in `validation/<platform>/<program>/`, small, with a known result in the test suite's emulator
  checked against C# where it can be, and a `TERN_REAL` screenshot on the platform's emulator.
- [x] The test suite's emulator gets what each one needs, in the test project (`ProDosFiles`, the OS's
  display list in `AtariChips.Os`).
- [x] Gaps in each `gaps.md`, for a spec session.
- [x] No license check needed (written for the suite).
