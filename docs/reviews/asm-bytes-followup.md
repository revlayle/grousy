# Follow-up review: Bytes in `asm`

Branch `asm-bytes` at `d3450b9e`, from `main` at `0272b7a0` with `main` at `f6263a9e` merged in, reviewed 2026-12-21. Scope: the changes since the first review (`asm-bytes.md`, at `d60a364f`), which are one commit of tests and `docs/status.md`. The branch's source was read again too.

Verdict: ready

The first review's one suggestion is fixed, and nothing outside the tests and `docs/status.md` changed. No new findings.

What was run on the branch, on Windows:

- `dotnet test`: 13,035 compiler tests passed, 20 skipped; 51 CPU tests passed.
- `GROUSY_TARGET` set to `atari`, `apple2` and `nes`, `AsmBytesTests`, `StartupFileTests` and `Apple2LibraryTests` without the C64's own: 114 passed on each.
- By hand, with `grousy.exe` built from the branch: the cases below.
- Not run: the rest of the suite on the other targets, `compare-outputs.ps1`, `GROUSY_REAL`, `GROUSY_PUBLISHED`, and AppleWin, which the first review ran on the same source.

## The first review's finding

1. **Suggestion, an address outside memory on a bytes line: fixed.** `AsmBytesTests.An_address_outside_memory_is_an_error` has E0711 for a sum above and below memory and E0133 for `.word` and `.byte`. The coding session reports that the four cases fail with the two checks taken out; this review did not repeat that, but the code has no other check that would give these errors.

   The first review also asked for a test with `.byte (v+65000).lo`, without saying what it should give. The branch keeps it accepted. That is right: spec 9 says a `.byte` operand is what an immediate operand is, and `lda #(v+65000).lo` is accepted. `Lo_and_hi_take_a_byte_of_a_sum_past_memory_as_an_immediate_does` checks that both give the same bytes.

## Findings

None.

## Checked by hand

With `v` at `$C000`:

- `.word v+16383, v-49152` gives `FF FF 00 00`, the two ends of memory; `.word 1, 2, 3, 4, v+16384` (`$10000`) is E0711, so a line's last operand is checked as well.
- `.word .t-60000`, a local label below 0: E0711. `.word g+60000`, a function's address with an offset that stays in memory: accepted.
- A generator that emits `.word v+n`: 65000 gives E0711 and 70000 gives E0133, each at the `emit` line and with the generator's call named.
- `lda v+65000` gives the same E0711 as before the check was shared.

## Provisional choices (question 251)

Unchanged since the first review: none is blocking, and each is cheap to undo.

## Done when

- [x] **Errors, each with a test.**
- [x] **Tests** the roadmap lists.
- [x] **On every platform:** see above for what this review ran.
- [x] **The Apple II:** `apple2.exit` has inline bytes, and `apple2.mli` is left out unless called.
- [x] **AppleWin:** quit and reset, checked in the first review; the source is the same.
- [ ] **After the merge, for the spec session:** bytes lines in the guide's assembly chapter and in the grammar (chapter 13).
