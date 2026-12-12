# Follow-up review: NES `bcd` performance (`nes-bcd`)

Branch `nes-bcd` at `b447aaa`, against `main` at `695e8f4`. The first review (`docs/reviews/nes-bcd.md`) said ready, with one suggestion. This review checks that suggestion.

Verdict: ready

Since the first review the branch has a merge of `main`, which brought in only the first review's file, and `b447aaa`, which changes only `docs/status.md`. No code, library, test or skill file has changed since `164d70d` (`git diff 164d70d b447aaa -- src tests .claude` is empty). `dotnet test` on the branch: 12,448 passed, 19 skipped, 0 failed, plus 51 CPU tests.

## Earlier review

- **Finding 1 (suggestion): fixed.** Question 229(a) now names the three things in guide 5.5 that no longer hold. Each is accurate against `docs/guide/05-library.md` on the branch:
  - line 61, "in binary with a correction for each digit". The NES `bcd` now goes through the `BIN` and `DEC` tables.
  - line 77, "an add is a few hundred cycles". A 3-byte add is now 175-179.
  - the tables' 355 bytes of ROM, which the guide does not give.

  The status's "Current" section records the fix, and its next step is `/merge nes-bcd`.

## Findings

None.

## Done when

The same as in the first review. No code changed, so the checks there still hold:

- [x] Every `bcd` routine on the NES is faster than before (see the table in `nes-bcd.md`).
- [x] The results are unchanged on every input the tests cover, on all four targets.
- [x] The other machines' `bcd` and the benchmarks are unchanged.
- [x] There are tests over every pair (read as every packed decimal pair, question 229(b)) and against C# and the C64's decimal mode.
- [ ] The NES column of guide 5.5 is measured again. The figures are measured and given in question 229(a), together with the sentences that need to change. Updating the guide is the spec session's work.
