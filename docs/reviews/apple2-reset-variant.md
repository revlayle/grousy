# Review: The Apple II's reset as a variant (`apple2-reset-variant`)

Branch `apple2-reset-variant` at `39113927`, from `main` at `0622de51`. First review.

Verdict: ready

The variant does what decision 2026-12-24 (question 257) and spec 12.2 and 12.4 say, `startupUses` is gone without leftovers, and every item of the roadmap entry is there. One suggestion, about a sentence in the skill.

`dotnet test` on the branch (Debug): 14,615 compiler tests passed, 20 skipped, none failed; 51 CPU tests passed. With `GROUSY_TARGET=apple2`, without the C64, validation, skill and optimizer-time tests: 13,603 passed, 3 skipped, none failed.

Not repeated: the Release run, the `GROUSY_REAL` checks, and the reset by hand in AppleWin. For that last one this review relies on `docs/status.md`.

## Findings

### 1. Suggestion: the skill's sentence about shifting through tables no longer agrees with its table

`.claude/skills/grousy/apple2.md:601`. The branch corrects the table of sprite methods: pre-shifted with masks is 1,180 cycles, not 1,327 (the bench output above it has 1,180). The sentence below still says "Shifting through tables costs about 5% more time than pre-shifted masks here", which was 1,395 against 1,327. It is now 1,392 against 1,180, about 18%. An agent that chooses a method by this sentence sees a cost less than a third of the real one. Write "about 18% more time".

## Checked, with no finding

- **The startup code,** read in the listings of `fn main() { }`: the default ends with the vector set to `apple2.exit` and the power-up byte as its high byte EOR `$A5`; `reset_restarts` ends with `lda $03F3` / `sta $03F4`, which is never valid. Both as 12.2 says.
- **Bytes,** built from project files: `fn main() { }` is 80, and 47 with `reset_restarts`; a program that calls `apple2.exit` is 85, and 76. These are the 33 and 9 bytes that the commit and the skill give.
- **A wrong variant name** in a project: "The Apple II has no variant 'reset_restart'. Use one of: reset_quits, reset_restarts", at its place.
- **The removal:** nothing in `src`, `schema`, `platforms`, `lib`, `editors`, `tools` or the skill names `startupUses`, `ProgramUses` or E0992 to E0994 any more, except the test that the field is unknown (E0827). The helpers it used still have other uses. `Checker._modules` had no other use and went with it.
- **The projects in `examples/apple2`** build with the default.
- **`TestTarget.Program`** now compares platforms by name, which it needs since a build with a variant has its own `Platform` object.

## Provisional choices (question 264)

None is costly to undo, so none becomes blocking.

- (a) A build's own startup file that declares `QUITS` gets the variant's value. This is question 248 (a)'s rule, and a test covers both cases. Spec 12.4's "no effect in a build that has its own `startup`" needs the spec session's few words.
- (b) 33 bytes, not about 25: a fact, confirmed above.
- (c) Galaxy Stars names `reset_restarts`: one line in its project file.

## Done when

- [x] The startup code and what reset does with each variant, with `io` and with neither `io` nor `apple2.exit` (`Reset_quits_or_restarts_as_the_builds_variant_says`, `The_startup_code_of_each_reset_variant`).
- [x] `apple2.exit` named in code that is not compiled changes nothing.
- [x] `reset_restarts` in a program that calls `apple2.exit`.
- [x] Both variants in one build is an error (E0902).
- [x] A build with its own `startup`.
- [x] A variant's `parameters` reach the startup file: in the compiler, at install, in a project, for the package's own file and a parent's; the schema's text says so.
- [x] `startupUses` is removed, with its errors and tests.
- [x] The skill: Ctrl-Reset, `codes.md`, decimal arithmetic (question 262). See finding 1 for a sentence beside these.
- [x] Known results that moved are rewritten, with the bytes in the commit message. The benchmarks did not move.
- [x] Reset checked in AppleWin with both variants, on a IIe and a II+, by the coding session (not repeated here).
