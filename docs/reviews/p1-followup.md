# Review: P1 follow-up, `base` variants, a parent's module parameters, `platform verify`

Branch `p1-followup` at `2c338752`, from `main` at `bc5ed662`, reviewed 2026-12-21. Roadmap "P1 follow-up"; decisions 2026-12-20 (questions 247 (f) and 248 (g), "platform verify"); spec 12.4 (`variants`) and 13 ("Platform packages").

Verdict: ready

The three items are built as decided, each with tests, and nothing was found that gives a wrong build for a package whose parents are all there. Three suggestions are left; two of them are older than this branch.

What was run on the branch, on Windows:

- `dotnet test`: 12,951 compiler tests passed, 20 skipped; 51 CPU tests passed. `BenchmarkTests` and `SkillTests` are among them.
- `GROUSY_PUBLISHED=1`, `PublishedBuildTests`: passed.
- The sample package with its plug-in: `hello.grousy` in the ten combinations of memory and video, built and run with `main`'s `platform.json` (278 lines) and the branch's (178). Every file in the build folders and every `grousy run --screen` output is the same.
- By hand, with the Debug `grousy.exe`, a temporary `GROUSY_HOME` and made-up packages: a chain of three packages (installed, and in a project), the errors of `base`, `verify` on packages damaged in several ways, and `grousy lsp` on a project's packages.
- Not run: the suite with `GROUSY_TARGET` set, `compare-outputs.ps1` and `GROUSY_REAL`. The coding session reports the first for `vic20`, and the second with 395 files identical.

## Findings

### 1. suggestion: a package whose grandparent is missing passes `verify`, and its parameters are ignored without a message

`PlatformCatalog.cs:39` (`ParentParameterError`) returns null when the chain of parents is not complete, "which is another error (`BrokenParent`)". But `BrokenParent` (`PlatformCatalog.cs:174`) gives false only when the *direct* parent is missing, so neither reports it.

Case: `kid` extends `mid`, `mid` extends `base1`, all installed; `kid`'s variant `y` sets `{ "nope": { "P": 5 } }`, a module that no package has. With `base1` there, `verify kid` gives E0898. After the folder `platforms/base1` is deleted:

- `grousy platform verify kid` prints `kid  1.0.0  ok`, exit code 0
- `grousy platform install` accepts `kid`
- a build of `kid` with the variant `y` succeeds, and the parameter is dropped

It needs a package folder deleted by hand, since `uninstall` refuses while a child is installed, and `verify` without a name does report `mid`. Make `BrokenParent` give false when any package on the way is missing, with a message that names the package that extends the missing one (E0907 and E0910 name the direct parent today).

### 2. suggestion: the editor still reports the parent's modules as missing in a project package's module that no main file imports

`Server/Workspace.cs:315`: `program.Build?.Platforms ?? _platforms`. A module in a project's package that no build's main file imports is checked alone, with no build, so the parent, another of the project's packages, is not in the catalog.

Case: `platforms` names `vendor/kid`, `vendor/mid` and `vendor/base1`; `vendor/kid/km.grousy` has `import bm`, a module of `base1`. When `main.grousy` imports `km`, there is no error. When it does not, opening `km.grousy` shows "Cannot find module 'bm'", though the package is right. The branch fixed the other half (status, item 4); this half is older. For a file with no build, use the catalog of the nearest project (`ProjectNear`) when that project names the package.

### 3. suggestion: a project shows only the first error of a package's `platform.json`

`Projects/Project.cs:213` (new) and `:215` (older) add a `CompileError` that carries others to an `ErrorList`, which keeps only the first.

Case: a variant's `parameters` with `"nope": { "P": 5 }` and `"mm": { "Z": 7, "W": 1 }`. `platform install` gives three errors (E0898 and two E0899); a build of a project that names the package gives the E0898 and "1 error", so the others appear one build at a time. The same happens to a package's other errors, on `main` too. Add each error of `e.All` in both places.

## What was checked

- **`base`:** a chain given in any order in the file; `memory` and `run` member by member, parameters one by one, other fields whole; the default variant as a base; a title that is not taken. E0941 to E0943 are at the `base`, once for each group, also for a variant that only leads to a cycle, a base in another group from both sides, and a group that is not an object. An error that the resolved description makes (a new `load` without a `program` that starts there) is found when the package is read.
- **E0897 on the resolved variants:** two variants that conflict, each with a variant based on it, give one error; a new conflict in the derived variant gives its own.
- **A parent's parameters:** set through two levels of `extends`, and read both by the main file and by a module of the child that imports the parent's; an import that sets one too is E0901; a value too big for its type is an error at its place in `platform.json`. The values are in the listing (`lda #$06`, `lda #$F4`). A parent's startup file gets a board option's parameters (test).
- **`verify`:** a damaged module, a parameter without a default, a missing parent, a description that does not read (test), several names (E0855), an unknown and a built-in name; `--json` and the exit code each time. Install and `verify` share their checks.
- **Code shapes:** no generated code changes.
- **Simplicity:** nothing to remove. No method over 100 lines is new.

## The earlier review's suggestion

- [x] The two compiler warnings of `platform-packages-followup3.md` are gone; the two older ones in the tests remain.

## Provisional choices (question 249)

None is costly to undo, so none blocks.

- (a) A base's `title` is not taken, and (b) the default variant may be a base: fine as built.
- (c) An installed package that has the name of a platform that now ships with Grousy: this review recommends that `verify` and `list` name it as not used. `verify` exists for what a compiler upgrade breaks, and this is one such case.
- (d) A parameter's value against its type is found only in the first build that uses the variant: acceptable. Install and `verify` could check it by also checking the library with each variant, if packages turn out to need it.

## Done when

- [x] **A test package that extends the sample package sets a parameter of `vic20` from a variant, and a program reads it** (`SamplePackageTests.A_package_that_extends_it_sets_its_modules_parameters`, installed and as a project's package).
- [x] **E0898 still has its test for an unknown module**, with and without a parent.
- [x] **The sample package uses `base` with the same outputs.**
- [x] **`platform verify` has its tests:** a package that passes, one whose library no longer checks, an unknown name, `--json`, and each of install's other checks except the plug-in's DLL, which the coding session checked by hand.

After the merge, the spec session updates guide 15.8 (`base`, "the default variant") and the guide's `platform` commands.
