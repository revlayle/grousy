# Review: decimal arithmetic on the NES

Branch `nes-decimal` at `4961ecf`, from `main` at `7fb4d84`. Roadmap "Decimal arithmetic on the NES"; decision
2026-12-01 (question 206); spec 10.1, 12.1, 13.

## Verdict

Verdict: ready

Every "done when" item is met. The NES's `bcd` gives the C# results, and an independent check of its arithmetic over
every input agrees. The `sed` warning is built with the spec's text, and it has tests. Smashy smashy builds without its
workaround, and its known results pass on all four machines. The cost on the other three machines (question 208) is
measured and reported as the roadmap asks. It is a library detail that can be changed later, so it does not block.

What I ran:

- **`dotnet test`** in the coding worktree: 12,131 compiler tests passed and 7 were skipped. All 50 CPU tests passed.
  The run took 5m30s.
- **`BcdTests`, `WideTests`, `FloatTests` and `WarningTests` with `TERN_TARGET=nes`:** 142 passed. Two failed:
  `FloatTests.Cycle_counts` and `Example_prints_computed_values`. Both carry `[Trait("Platform", "c64")]`, so they are
  expected to fail on another target, as the status says.
- **The Mesen checks** (`TERN_REAL=1`, the tests with "in_mesen" in their name): 3 passed. The status lists the game in
  Mesen as not checked since the change, and these checks cover that.
- **A model of the NES routines** (a Python script, not committed) of `add_step`, `sub_step` and `double_add`'s byte
  step, read from the assembly. It covers every pair of packed bytes 00-99 with the carry or borrow in both states
  (40,000 add and sub cases, 200 doubling cases). Every result and every carry out matched decimal arithmetic.

## Findings

1. **Suggestion: the NES's carry-in path of `add_step`/`sub_step` is tested only through the edge values.**
   `tests/Tern.Compiler.Tests/Builtins/BcdTests.cs:79`. `Add_and_sub_for_every_pair_of_two_digit_numbers` runs with
   `n` = 1, so the carry (or borrow) into `add_step` is always clear (set for `sub`). The other state is reached only
   in the upper bytes of the edge-value test, which has about 27 values a width. That covers few of the cases where a
   carry in pushes a digit from 9 to 10, such as 49 + 50 + 1 or 90 + 9 + 1. The routines are correct (my model above
   covers every case), but a later change to `add_step`'s `$9A` test or its +6 condition could break only that path.
   A cheap test would run every pair as the upper byte of a 2-byte counter whose low byte carries (99 + 01) or borrows
   (00 - 01), checked against C#.
2. **Suggestion: `wide.dec24`/`dec32` are about 70% slower on the C64, Atari and Apple II** (question 208, not
   blocking). `src/lib/wide.tern:307`, `:596`; `src/lib/bcd.tern:122`. `dec24` went from 2535-2639 to 4293-4390
   cycles, `dec32` from 3871-4047 to 6558-6725, and `float.dec` below 65536 from 7618 to 8575. The decision expected
   "a call per doubling step". The cost is mostly the loop over `(p),y` and the pointer and bit stored for each bit,
   which is more than a call. The branch did what the decision says: `double_add` is inline, the figures are in
   `docs/status.md`, and the question went to the spec session. It is cheap to undo, since it is inside the library
   and `double_add`'s signature can stay. So it does not need to be marked Blocking. I am listing it so the spec
   session sees the size. The guide's figures for chapter 5 depend on the answer.

No must-fix items.

Other things I checked and found right:

- **`lib/nes/bcd.tern`:** each function has the same signature as in `lib/bcd.tern` and as listed in spec 10.1.
  `add_byte`, `sub_byte`, `inc` and `dec` stop at the first byte with no carry, and they pass 0 and the carry to the
  next byte correctly (`wb` is cleared, and C stays set or clear between iterations). `add_step` restores the carry
  out with `plp` after the corrections and sets it again after the `+$60`. `double_add` (add 3 when a digit is 5 or
  more, then `rol` through the carry saved with `php`) matches the model. No NES routine uses `sed`, and
  `WarningTests` checks the listing for `$F8`.
- **`wide` and `float`:** `to_digits` sets `wt` to 0 before any early exit, so `float.dec`'s `for _ in 0..wt` does
  not run when there is nothing to convert. `to_bcd24` doubles 4 bytes and `to_bcd32` doubles 5, as the old unrolled
  code did. `start_bcd` clears all 5 bytes of `digits`.
- **The warning** (`Checker.Warnings.cs:85`): the text is exactly spec 13's. It applies to program files and the
  program's own modules, never to library modules, and only where the CPU has no `DecimalMode`. A generator's `sed` is
  warned once, at its `emit` line. The status lists that as provisional, and it is cheap to change. There are tests
  for each kind of place, for no warning on the other three targets, and for the NES library building with no warning.
  The CLI help mentions it.
- **Benchmarks:** no baseline changed.
- **`docs/status.md`:** questions 205 and 206 and the `decimal` workaround are gone from the questions and the
  provisional choices. The library cycle tables have the new figures.
- **Skill:** `nes.md` and `language.md` no longer warn about 206. `nes.md` explains the NES `bcd` and the `sed`
  warning, and `costs.md` gives the NES's cycles.

## Done when

- [x] The decimal routines give the C# results on all four targets. `BcdTests`, `WideTests.Dec_and_hex` and `FloatTests`'
      `dec` tests are theories over the four targets, with edge values that carry through every byte. I also ran them
      with `TERN_TARGET=nes`.
- [x] The warning is built, with its test (`WarningTests`, the three `Sed_*` and NES-library tests).
- [x] The other machines' benchmarks change only by `double_add`'s measured cost. No benchmark changed. The cost to
      `wide`/`float` is measured and given in `docs/status.md` (question 208).
- [x] Smashy smashy builds without its workaround, with its known results unchanged. `decimal.tern` and
      `nes/decimal.tern` are removed, and `ValidationTests` and the Mesen checks pass. The status reports the other
      three machines' files as byte for byte the same.
- [x] The skill no longer warns about 206.
- [x] (Roadmap items) `double_add` is built and measured, and it is inline because the cost was over 1%. The rest of
      `lib/` was searched for decimal mode, and the result is listed. Questions 205 and 206 are cleaned out of the status.
