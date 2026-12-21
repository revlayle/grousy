# Third follow-up review: P1, platform packages

Branch `platform-packages` at `70d0b0ae`, reviewed 2026-12-20. The last review (`platform-packages-followup2.md`) found the branch ready with four suggestions. This one checks the commit that answers them (`588fce87..70d0b0ae`).

Verdict: ready

All four suggestions are fixed, each with tests, and nothing was found broken by the fixes. One small suggestion is left: two compiler warnings.

What was run on the branch, on Windows:

- `dotnet test`: 12,926 compiler tests passed, 20 skipped; 51 CPU tests passed. `BenchmarkTests` and `SkillTests` are among them.
- `GROUSY_PUBLISHED=1`, `PublishedBuildTests`: passed.
- Not run: the suite with `GROUSY_TARGET` set, `compare-outputs.ps1` and `GROUSY_REAL`. The commit changes the `grousy platform` command and error messages, so a program that compiled before gives the same output.

The cases below were run by hand with the branch's Debug `grousy.exe`, a temporary `GROUSY_HOME`, and the sample package without its plug-in.

## Findings

### 1. suggestion: two compiler warnings that the branch adds

`Projects/Project.cs:139` (CS0219): the local `variants` in `ForSource` is never used; remove it. `Projects/Project.cs:176` (CS9124): `Reader`'s parameter `installed` is captured and also initializes the field `platforms`; keep it in a field of its own, or otherwise make the two uses explicit. The earlier reviews missed both. The build's other two warnings, in the tests, are also on `main`.

## The earlier suggestions

- [x] **1. Installing a package depends on the current folder.** The zip installs from the package's source folder and from a folder that holds a different, broken `vic20.grousy`; `install .` still works. A package module that imports a module the package lacks is still refused, also when the current folder has that module. A package folder with a subfolder `vic20/` that holds a second `vic20.grousy` installs too.
- [x] **2. A package folder that is read-only itself.** After `attrib +r` on the installed folder, install over it and uninstall give exit code 0 and leave nothing in `GROUSY_HOME`.
- [x] **3. An error in a build's own startup.** E0940 at the parameter. Checked for a board option (the tests) and for a variant (by hand): 300 for a `u8` says `HZ: u16`, `true` for a `u8` says `NT: bool`, -5 for a `u8` says `NEG: i8`, and the first case compiles once changed as the message says. `--json` has the code and the suggestion.
- [x] **4. Messages that speak of the project file.** They name `platform.json` or `grousy.json`, and the advice for an empty file fits the file.

With the installed folder as the current folder of the shell, install gives E0937 and keeps the old package, as the last review found for a package in use.

E0771 ("goes on after its object") cannot be reached, as the status says: the JSON reader reports what follows the object as E0772 first. That is older than this branch, and harmless.

## For the spec session

Questions 247 and 248 stand as the earlier reviews give them, with the two points added to 248 (`--target` with a project's package for a file that is no build's main file, and a board's option for a parameter of a parent package's startup file). None blocks; (e) and (f) of 248 should be settled before the first release.

## Provisional choices

No new ones.

## Done when

- [x] **The four platforms load as packages through the published interface, with no platform-specific C# left except the plug-in tier** (the first follow-up names the two small parts that are accepted).
- [x] **The suite passes on all four platforms, and `grousy run` gives the same results** (the other targets: the first follow-up's run).
- [x] **The four label formats load as data; FCEUX's `.nl` works through `--labels`.**
- [x] **A build's own startup file works through `grousy.json`.**
- [x] **The benchmarks are unchanged, and `SkillTests` pass.** `codes.md` has E0940.
- [x] **The sample package** passes the portable suite (an earlier run), and its plug-in runs in the trimmed published compiler.
- [x] **The guide documents the interface, its version, and what version 1 does not model.** The walk through the sample package is the spec session's, after this branch.
- [x] **`src/` holds no Grousy source, and the language server checks a package folder's modules against its own files.**
- [x] **Installing packages** (P1's scope).
- [x] **Bank windows and required vectors**, on any writer.
