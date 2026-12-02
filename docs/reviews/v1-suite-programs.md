# Review: V1 batch 6, programs written for the suite

Branch `v1-suite-programs` (`8dd5b41`), from `main` at `9780911`. Reviewed 2026-12-02.

Verdict: not ready

The batch is close. The five programs (sieve, sort, CRC-16, Life, maze) are written cleanly, share their logic across
the four machines, and give the result C# gives on each machine. The READMEs' numbers check out, and the screenshots
are right. One thing keeps the verdict at not ready: the new `TERN_REAL` theory adds five VICE runs, and VICE
crashes in about a third of its runs on this machine whatever the program is. As a result the theory almost never
passes in a single run, and `docs/status.md` describes the crash as a one-off. The fix is small (finding 1).

No compiler or library file changed: the diff is `validation/all/`, `ValidationTests.Suite.cs`, a
`TheoryWhen` attribute and `docs/status.md`.

`dotnet test` on the branch (in `../6502-language-dev`, at `8dd5b41`): 12,155 compiler tests passed, 8 skipped
(`TERN_COMPARE` and the seven `TERN_REAL` checks); 3 m 36 s.

`TERN_REAL=1`, the theory `Suite_program_shows_its_result_on_the_emulator`:

- First run, all 20 cases: 18 passed. Maze and Life on the C64 failed with "VICE wrote no screenshot".
- Second run, the five C64 cases only: maze and Life passed this time. CRC-16 and the sieve failed with the same
  message.

Every case has passed in at least one run, and the AppleWin, Altirra and Mesen cases passed every time.

## Findings

### 1. must fix: the VICE checks fail in most `TERN_REAL` runs; `RunVice` gives up on VICE's first crash

`tests/Tern.Compiler.Tests/Programs/ValidationTests.cs:431` (`RunVice`), used by `ValidationTests.Suite.cs:217`.

I ran VICE by hand with `RunVice`'s exact switches:

- On `maze.prg`, 6 runs: two crashed with a segmentation fault (exit 139) and wrote no screenshot. The other four
  wrote one, with exit codes 1 and 127.
- On `examples/c64/border.prg`, 6 runs: one wrote no screenshot.

So the crash is VICE's own and has nothing to do with the program. With roughly a 30% failure rate per VICE run, the
theory's five C64 cases all pass in about one run in six. With the batch's other `TERN_REAL` VICE checks (Galaxy
Stars, smashy smashy), a whole `TERN_REAL=1` run almost never comes back green. My two runs failed 2 of 5 C64 cases
each time.

`docs/status.md` says the opposite: "Once, VICE stopped at its cycle limit without writing the screenshot … it then
worked every time".

Fix:

- When VICE exits without writing the screenshot, `RunVice` runs it again, up to 3 tries. The run is deterministic
  (`-default`, a fixed cycle limit), so a retry cannot hide a wrong result: the comparison with the expected PNG
  still decides.
- `docs/status.md` describes the crash as it is: VICE fails in about a third of its runs here, on any program.

### 2. suggestion: the sieve's gap 1 is likely "the compiler breaks the spec", not a code shape

`validation/all/sieve/gaps.md`, gap 1.

`composite[(m >> 3) as u8] |= BIT[m.lo & 7]` computes the shift of `m` twice: listing lines `$0A3C-$0A52` and
`$0A5A-$0A70`. Spec 5 (Evaluation order) says: "In a compound assignment the index is evaluated once … the same as
`var i: u8 = pick()` then `counts[i] += 1` and with the same code" (decision 2026-11-22, question 185).

The gap's own numbers show the code is not the same: 68 bytes and 126 cycles, against 36 and 65 with the local. The
result is still right because the index has no side effect, but the spec promises the same code. The gap should cite
that sentence so the spec session can sort it as a compiler bug rather than an optional code shape.

### 3. suggestion: `ExpectAppleWinScreenshot` repeats smashy smashy's AppleWin check

`tests/Tern.Compiler.Tests/Programs/ValidationTests.Suite.cs:239-267`.

This method has the same loop as `Smashy_smashy_shows_its_scoring_page_in_applewin`
(`ValidationTests.Apple2.cs:866-891`): the update branch, the shot every 3 s, `Compare`, the stop file and the
messages. Only these differ:

- the update time (30 s and 31 s)
- the number of shots (40 and 100)
- the closing message

Smashy's test can call the new method if the method takes those three as arguments. That would remove about 25
lines.

## Provisional choices

- **Question 209 (Life after 64 generations, not a number of frames).** Not blocking. Memory at the end of `main`
  is the same on every machine whatever its speed, which suits a check across machines. Changing it later is cheap:
  a front end that waits for a frame, and a frame count in the test. It need not block.

## Checks made

- **Logic against the C# models.** I read each module against its test's C# model:
  - sieve: the bit of `p * p` is `(p * p) >> 1`, the step is `p`, and `largest` is `16i + 2b + 1`
  - sort: `i` wraps to end the pass, and `j >= gap` keeps `j - gap` from wrapping
  - CRC: the table is made by a `const fn` with the same polynomial
  - Life: rows wrap with `& 15`, columns with `& 31`
  - maze: the neighbours in the same order, the choice as a repeated subtraction, the dead ends as three walls

  Globals that are added to from 0 (`sum_before`, `moves`, `dead_ends`, `generation`) rely on spec 4's "zeroed at
  startup".
- **Front ends.** The five copies of each front end are identical. Each machine's text conversion matches its
  library's digit codes:
  - C64: screen codes
  - Atari: ATASCII, turned into ANTIC codes by `put`
  - Apple II: `apple2` codes
  - NES: the shared `text_digits` screen codes, which the font's tiles follow
- **README numbers.** For the sieve, `tern run --profile` gives `sieve.run` 437,663 cycles on the C64 and 441,195
  on the NES, and the run 497,692 and 547,390 cycles: the same as the README.
- **Screenshots.** I looked at Life (VICE), the maze (Altirra), the sieve (Mesen) and the sort (AppleWin), and at a
  VICE shot of the maze from my own runs. Each shows the right result: the sieve 564 primes, largest 4093; the sort
  in order with the sums equal; the maze 17 dead ends, deepest 114 on both machines.

## Done when (roadmap V1, batch 6)

- [x] A sieve, a sort, a CRC-16, Life and a maze in `validation/all/<program>/`, built for all four platforms.
- [x] Shared logic in modules, and a small front end per machine in spec 2.2's platform folders that shows the result
  on the text screen. The logic is the same on every machine.
- [x] Known result: memory after the program ends, checked against C#, the same on all four machines (20 cases).
  Life is checked after 64 generations rather than after a number of frames: question 209, not blocking.
- [ ] A screenshot on each emulator with `TERN_REAL=1`. Every case matched in at least one run, but the VICE cases
  fail in most runs (finding 1).
- [x] Bytes and cycles of the logic per machine in each `README`.
- [x] Written from the `tern` skill with no compiler change. The gaps are in each program's `gaps.md`.
- [x] No license check needed (new programs). Each `README` says so.
