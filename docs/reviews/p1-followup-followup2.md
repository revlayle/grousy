# Review: P1 follow-up, third review (the second review's suggestion)

Branch `p1-followup` at `a45bca19`, reviewed 2026-12-21. The second review (`p1-followup-followup.md`, at `1fc88366`) found the branch ready with one suggestion. This one covers what came after it: `ac30a2a5` (the code and its test) and `a45bca19` (the status). The rest of the branch is unchanged since that review and was not reviewed again.

Verdict: ready

The suggestion is fixed, with a test, and the fix was checked by hand. There are no findings.

What was run on the branch, on Windows:

- `dotnet test`: 12,956 compiler tests passed, 20 skipped; 51 CPU tests passed. `BenchmarkTests` and `SkillTests` are among them.
- By hand, with the Debug `grousy.exe` and the branch's compiler, a temporary `GROUSY_HOME` and copies of the sample package: the cases under "The earlier review's suggestion".
- Not run: the suite with `GROUSY_TARGET` set, `compare-outputs.ps1`, `GROUSY_PUBLISHED` and `GROUSY_REAL`. No code generation or shipped file layout changed after the first review.

## Findings

None.

## The earlier review's suggestion

- [x] **A project with several packages whose parents are missing shows each error** (`Projects/Project.cs:207`). Each case has exit code 1:
  - `a1` extends `gone1`, `b1` extends `gone2`, `c1` extends `b1`: two E0910, for a build for `c64` and for `c1`.
  - The same without `b1` in `platforms`: E0910 for `c1` (its parent `b1`) and for `a1`.
  - `a1` with a missing parent beside a package that sets parameters of two modules that no package has: one E0910 and both E0898.
  - Two separate cycles of two packages, and `a1`: one E0908 for each cycle, and the E0910.
  - A project whose only package is in order still builds, with exit code 0.

`ParentParameterError` gives null whenever `ParentError` gives an error, so asking for it only when there is no parent error (`??`) loses no message.

## Provisional choices (question 249)

No new one. (a) to (e) are as the earlier reviews left them, and none blocks.

## Done when

- [x] **A test package that extends the sample package sets a parameter of `vic20` from a variant, and a program reads it.**
- [x] **E0898 still has its test for an unknown module.**
- [x] **The sample package uses `base` with the same outputs** (compared in the first review; the package is unchanged since).
- [x] **`platform verify` has its tests.**

After the merge, the spec session updates guide 15.8 (`base`, "the default variant") and the guide's `platform` commands.
