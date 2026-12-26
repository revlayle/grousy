# Review: Joystick, and random numbers by position (`joystick-random-at`)

Branch `joystick-random-at` at `dbbecd84`, from `main` at `9e6d9730`. First review.

Verdict: ready

`joystick` and `random.at` do what spec 10.1 and the decisions of 2026-12-26 say, the tests cover what the roadmap entry lists, and the skill has both with their costs and the advice on ports. No findings.

`dotnet test` on the branch (Debug): 14,641 compiler tests passed, 20 skipped, none failed; 51 CPU tests passed. `RandomTests` and `RandomAtTests` with `GROUSY_TARGET` set to `atari`, `apple2` and `nes`: 18 passed on each.

Not repeated: the checks in VICE, for which this review relies on `docs/status.md`, and the comparison with the rejected formulas. The Release run and the `GROUSY_REAL` checks were not run; the compiler did not change.

## Findings

None.

## Checked, with no finding

- **`random.at`'s assembly,** read step by step: `eor` keeps the carry that `asl` shifted out, step 10 leaves out only a store that no later step reads, and the result is in A and X as a `u16`.
- **`random.at` against a separate copy of the formula in Python:** the four known values of the tests, and a program with the same arguments in a loop, repeated calls, a call as either argument of another, and `row << 3 | i`. All agree, so the compiler does not take the parameters' memory as unchanged after a call.
- **How unrelated neighbours look,** with a script written for this review: 20 seeds, 2,048 positions, 22 distances (each single bit, and 3, 5, 7, 24, 40 and -1) in `n` and in the seed. The worst bit is 4.0 standard deviations from half, about what chance gives for 14,080 measurements. Over all 65,536 positions a seed gives about 41,000 different values, as a random function does.
- **`joystick` in the listing:** each function reads its port once. `read1` and `clear1` write `$FF`, read port B in the next instruction, then write `$7F`; `read2` and `clear2` write no port. `held` is set last, after both fields that need the old value.
- **On another platform** `import joystick` gives an error that says it is the C64's module.
- **The skill:** the costs agree with the tests that measure them. What it says about port 1, a program's own keyboard scan, and reading in main or in a handler agrees with spec 10.1 and 8.1.

## Provisional choices (question 265)

None becomes blocking.

- (a) The parameter's name `series`: calls do not name it, so it can change at any time.
- (b) `random.at(0, 0)` is 0. This is part of the formula, which cannot change after the release. It is one value of 65,536 that a level could have anyway, and the skill says it.
- (c) Whether the spec gives the formula changes no code.

## Done when

- [x] `joystick`: `read1`, `read2`, `clear1`, `clear2`, `one` and `two` with `held`, `pressed` and `released`
- [x] `random.at(seed, n)`, with the formulas compared and the reason in `docs/status.md`
- [x] Tests of `joystick`: each bit of each port over several reads; `clear` with a button down; port 1 with each of the 64 keys down; port A after `read1`, also while joystick 2 is moved; nothing of the port that a program does not use
- [x] Tests of `random.at`: the edge values for both parameters; both orders, with `next8` between; neighbours and spread; on every platform
- [x] The tests pass
- [x] The costs are in the skill and in `docs/status.md`
- [x] `joystick` checked in VICE on both ports, with keys held (by the coding session, not repeated here)

After the merge, for the spec session: the guide's part, and the release notes' line about a program's own module named `joystick`.
