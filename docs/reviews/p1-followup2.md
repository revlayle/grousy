# Review: P1 follow-up 2, a title for every variant, parameter values checked

Branch `p1-followup2` at `d8a7f90d`, from `main` at `0c391cbd`, reviewed 2026-12-21. Scope: roadmap "P1 follow-up 2"; decisions 2026-12-21, questions 249 (a) and (d); spec 12.4 (`variants`), 13 ("Platform packages").

Verdict: ready

Both items are built as decided, with tests for each case the roadmap names, and hand checks agree with the tests. There are no findings.

What was run on the branch, on Windows:

- `dotnet test`: 12,972 compiler tests passed, 20 skipped; 51 CPU tests passed. `BenchmarkTests` and `SkillTests` are among them.
- By hand, with `grousy.exe` built from the branch and a temporary `GROUSY_HOME`: the cases below.
- Not run: the suite with `GROUSY_TARGET` set, `compare-outputs.ps1`, `GROUSY_PUBLISHED` and `GROUSY_REAL`. No code generation changed.

`dotnet test` does not rebuild `src/Grousy.Cli`: the `grousy.exe` in its `bin` was older than the branch, and accepted every bad package until `dotnet build src/Grousy.Cli`. Build it before a check by hand.

## Findings

None.

## Checked by hand

A package `kid` that extends a package `par`, with a board and two groups of variants:

- 300 for a `u8` from a board's option, -5 for a `u8` from a variant that is another's `base`, and a default variant with no title: `install` gives one E0946 for each value and one E0945, each at its place, with exit code 1. The value that a second variant takes from its `base` is reported once.
- 256 for a `u8` of the parent's module from an option, and 128 for an `i8` of it from a variant: `install` reports both. 255 and -128 install.
- The same package changed after its install: `verify` says `failed` with the first error, `--json` has `"ok": false`, exit code 1. A build for it stops with E0946.
- The sample package's two `hello` builds still build, 170 bytes each. Its `platform.json` is not in the diff.

`grousy platform list` shows a package with a wrong value for a parent's module as `installed`, not `broken`, since it reads only the package's own `platform.json`. E0898 and E0899 for a parent's module already behave so, and spec 13 gives this check to `verify`.

## Code read

- `WrongValue` covers the five types a module parameter can have (`Checker.Declarations.cs`, E0318 for any other), with the ranges of `GrousyType`, so it accepts what the compile accepts.
- An own module's values and a parent's are checked in one place each, for variants and board options alike (`Parameters`, `CheckParentParameters`).
- E0940, for a build's own startup file, still has its case: the value fits the package's file and not the build's.

## Provisional choices (question 250)

The check runs whenever `platform.json` is read, so one wrong value stops every build for the package. This is not blocking: it is cheap to undo, and it is how E0899 already works for the parameter's name. The spec session can settle it at any time.

## Done when

- [x] **`title` is required in every variant:** E0945 at the variant, for the default variant, another one, and one with a `base` that has a title; `required` in `schema/platform-1.json`, and the test checks that the schema refuses each.
- [x] **A parameter's value is checked against its type at install and `verify`:** 300 for a `u8` from a variant and from a board's option, a parent's module, a number for a `bool`, and the limit values accepted, for all five types.
- [x] **Test packages whose variants lacked a title have one.**
- [x] **The sample package and its builds' outputs do not change:** the package is not in the diff. The coding session compared the outputs (395 files identical); this review did not repeat that.
