# Review: P1 follow-up, second review (the first review's suggestions)

Branch `p1-followup` at `1fc88366`, reviewed 2026-12-21. The first review (`p1-followup.md`, at `2c338752`) found the branch ready with three suggestions. This one covers what came after it: `936e87a5` (the code) and `1fc88366` (the status). The rest of the branch is unchanged since that review and was not reviewed again.

Verdict: ready

All three suggestions are fixed, each with a test, and the fixes were checked by hand. One small suggestion is left.

What was run on the branch, on Windows:

- `dotnet test`: 12,955 compiler tests passed, 20 skipped; 51 CPU tests passed. `BenchmarkTests` and `SkillTests` are among them.
- By hand, with the Debug `grousy.exe`, a temporary `GROUSY_HOME` and made-up packages: the cases under "The earlier review's suggestions", and those under "What was checked".
- Not run: the suite with `GROUSY_TARGET` set, `compare-outputs.ps1`, `GROUSY_PUBLISHED` and `GROUSY_REAL`. No code generation or shipped file layout changed after the first review.

## Findings

### 1. suggestion: a project with two packages whose parents are missing shows only the first

`Projects/Project.cs:208` takes the first package with a `ParentError` and adds that error alone.

Case: `"platforms": ["q/a1", "q/b1"]`, where `a1` extends `gone1` and `b1` extends `gone2`, neither of them there, and a build for `c64`. The project gives E0910 for `a1` and "1 error"; `b1`'s appears only when `a1` is put right, or when a build names `b1`. This is what finding 3 of the first review was about, one level up, and it is older than the branch.

Taking the first was needed when each package of a cycle gave its own error. `ParentError` now gives the same error for each package that leads to the same fault, and `ErrorList.Add` keeps it once, so the line can go into the `foreach` below it: `if ((platforms.ParentError(package, inProject: true) ?? platforms.ParentParameterError(package)) is { } wrong) errors.Add(wrong);`

## The earlier review's suggestions

- [x] **1, a missing grandparent.** With `kid` extending `mid` extending `base1`, and `base1`'s folder deleted: `verify` (with a name, without, and with `--json`), `install` and a `--target kid` build all give E0907 at `mid`'s `extends`, with exit code 1. A project gives E0910 at the same place.
- [x] **2, a package's module that no build uses.** `grousy lsp` on `q/kid/km.grousy`, which imports `base1`'s module: no errors. After `base1` is taken out of `platforms`, the module's error appears; after it is put back, the error goes.
- [x] **3, every error of a package in a project.** Two unknown modules in a variant's `parameters` give two E0898 in the build, after another package's E0910.

## What was checked

- **Cycles:** a project with a cycle of two packages and a third that leads to it, with builds for a package in the cycle and for the one outside it, gives one E0908, at the cycle's first package.
- **A grandparent whose `platform.json` does not read:** `verify` gives that file's error for each package that needs it.
- **`ErrorList.Add`** taking all the errors that an error carries: every caller gets it, the same message at the same place is still kept once, and no test's output changed.
- **Simplicity:** `ParentError` replaces two methods and a switch in `Cli.Platforms.cs`. No method over 100 lines is new.

## Provisional choices (question 249)

(a) to (d) are as the first review left them. The new (e), a build for a package with a parent missing is an error even when the program uses none of the parent's modules, is right as built: the parent's modules are part of what the package offers, and dropping parameters without a message was the fault being fixed. None blocks.

## Done when

- [x] **A test package that extends the sample package sets a parameter of `vic20` from a variant, and a program reads it.**
- [x] **E0898 still has its test for an unknown module.**
- [x] **The sample package uses `base` with the same outputs** (compared in the first review; the package is unchanged since).
- [x] **`platform verify` has its tests**, now with a missing grandparent.

After the merge, the spec session updates guide 15.8 (`base`, "the default variant") and the guide's `platform` commands.
