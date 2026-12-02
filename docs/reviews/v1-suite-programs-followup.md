# Follow-up review: V1 batch 6, programs written for the suite

Branch `v1-suite-programs` (`af82de3`), against the first review (`docs/reviews/v1-suite-programs.md`, at `8dd5b41`).
Reviewed 2026-12-02.

Verdict: ready

The one must-fix (VICE crashes, `RunVice` gave up after one run) is fixed, and the theory and the other VICE checks
now pass run after run. Both suggestions are done. The fix commits change only test helpers, one `gaps.md` and
`docs/status.md`; no compiler, library or program source changed since the first review.

`dotnet test` on the branch (in `../6502-language-dev`, at `af82de3`): 12,155 compiler tests passed, 8 skipped
(`TERN_COMPARE` and the seven `TERN_REAL` checks); 5 m 51 s.

With `TERN_REAL=1`, the suite theory (20 cases), Galaxy Stars and smashy smashy's VICE check (27 tests): three runs
in a row, all 27 passed each time (3 m 10 s, 3 m 55 s, 4 m 4 s). Smashy smashy's AppleWin check, which now calls
`ExpectAppleWinScreenshot`, passed (SCORING matched at 156 s, 0.00% of the pixels different).

## Earlier must-fix items

1. **Fixed** (`92a8c6e`): `RunVice` (`tests/Tern.Compiler.Tests/Programs/ValidationTests.cs:432`) runs VICE up to
   3 times while no screenshot exists, and the failure message lists the exit codes. Each caller writes the shot into
   a new temporary folder, so a stale file from an earlier run cannot skip VICE. The timeout still fails at once,
   which is right: a hang is not the crash being retried. `docs/status.md` now describes the crash as it is.

## Earlier suggestions

2. **Done** (`4b6a553`): sieve gap 1 quotes spec 5's compound-assignment sentence and calls the gap likely the
   compiler breaking the spec.
3. **Done** (`6a8fa65`): `ExpectAppleWinScreenshot` takes the update time, the number of shots and a hint; smashy
   smashy's check calls it, 25 lines fewer. Behaviour is the same, except the passing line now says "matched at"
   rather than "SCORING matched at", which does not matter.

## Findings

None.

## Provisional choices

- **Question 209 (Life after 64 generations).** Unchanged; not blocking, as the first review said.

## Done when (roadmap V1, batch 6)

- [x] A sieve, a sort, a CRC-16, Life and a maze in `validation/all/<program>/`, built for all four platforms.
- [x] Shared logic in modules, and a small front end per machine that shows the result on the text screen.
- [x] Known result: memory after the program ends, checked against C#, the same on all four machines (20 cases).
  Life is checked after 64 generations: question 209, not blocking.
- [x] A screenshot on each emulator with `TERN_REAL=1`: 20 of 20 in three runs in a row.
- [x] Bytes and cycles of the logic per machine in each `README`.
- [x] Written from the `tern` skill with no compiler change. The gaps are in each program's `gaps.md`.
- [x] No license check needed (new programs). Each `README` says so.
