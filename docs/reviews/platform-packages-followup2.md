# Second follow-up review: P1, platform packages

Branch `platform-packages` at `2d9ad3e7`, reviewed 2026-12-20. It checks the must-fix finding of `platform-packages-followup.md` and the change made for it (`86149270..2d9ad3e7`: `Tools/Cli.Platforms.cs`, its tests, `codes.md` and the status).

Verdict: ready

The must-fix finding is fixed, with tests for each part of it. What is left is four suggestions: none of them damages a package or gives a wrong program.

What was run on the branch, on Windows:

- `dotnet test`: 12,919 compiler tests passed, 20 skipped; 51 CPU tests passed.
- `GROUSY_PUBLISHED=1`, `PublishedBuildTests`: passed.
- Not run: the suite with `GROUSY_TARGET` set, `compare-outputs.ps1` and `GROUSY_REAL`. The change is only in the `grousy platform` command, so no compiled output can differ from the last review's, where the first two passed.

The cases below were run by hand with the branch's Debug `grousy.exe` and a temporary `GROUSY_HOME`.

## Findings

### 1. suggestion: installing a package depends on the folder the command runs in

`Tools/Cli.Platforms.cs:135` (`LibraryErrors`). The check compiles `import <module>` as a program with no file name, so the current folder counts as the program's folder. A `.grousy` file there with the name of one of the package's modules makes a correct package fail. In the folder of the sample package, with the same package as a zip:

```
> grousy platform install ../p.zip
:1:8: error: 'vic20' is both a library module (...\Temp\grousy-install-689eccb1\vic20.grousy) and your file ...\clone\vic20.grousy. Rename your file, e.g. to my_vic20.grousy, and import it by its new name
The package vic20 has errors in its modules, so it was not installed. ...
```

The exit code is 1. A package's author who zips the package and installs it from the source folder gets this, and the advice (rename the module) is wrong. The same happens in any folder with a `vic20.grousy`, and when a copy is installed from inside the installed folder. `grousy platform install .` works, and so does the same command from another folder. The earlier reviews missed this; it is older than their fixes.

It is a suggestion because nothing is changed or lost, and it only refuses: a package that imports a module it lacks is still refused when the current folder has that module.

Fix: check the modules with the package's own folder as the program's folder. Test: install a package while the current folder holds a different file with a module's name (or, without changing the test process's folder, through the published or built `grousy`).

### 2. suggestion: `DeleteOld` does not clear the read-only attribute of the folder itself

`Tools/Cli.Platforms.cs:196`. The loop clears the attribute of what is in the folder, not of the folder. With `attrib +r` on `platforms/vic20`, `uninstall` succeeds and leaves an empty `uninstall-ffa39564`, with the line that names it. Install never makes such a folder, so only a package folder marked by hand or by another program has it. Clear the folder's own attribute as well.

### 3. suggestion: an error in a build's own startup points only at the compiler's `platform.json`

Finding 2 of the last review, still open. `Checker.Declarations.cs:245`: for a build's own startup file, give the position of its parameter, and say that the board's option gives it a number.

### 4. suggestion: errors in `platform.json` that speak of the project file

Finding 3 of the last review, still open. `Projects/JsonTree.cs:59` and `:81`: name the file that was read, and leave out the advice about 'builds' for a package.

## For the spec session

Findings 4 and 5 of the last review stay with question 248, as the status says: `--target` with a project's package for a file that is no build's main file (`bench` accepts it, a build and `run` do not), and a board's option for a parameter of a parent package's startup file, with (g). They are not counted as suggestions here, because the coding session cannot settle them.

## The earlier must-fix finding

- [x] **A package with a read-only or open file.**
  - A real `git clone` of the sample package installs, installs again and uninstalls: exit code 0 each time, and nothing is left in `GROUSY_HOME`.
  - A package in use (the current folder of another process) is E0939 on `uninstall`, exit code 1, and stays whole. The test does the same with an open file, for install (E0937) too.
  - A folder that cannot be deleted after the work is done is named in a line, exit code 0. The tests do this with a loaded DLL, for install and uninstall.
  - A package folder that is a junction: `install` and `uninstall` remove the link and leave its target's files alone. (`install` leaves its work folder there, and names it.)
- [x] **The first review's nine findings** were checked in the last review. The change since touches only the code of findings 4 and 5: installing from the package's own folder works, and the tests for a failed copy and for broken packages pass.

## Provisional choices

No new ones. Those of questions 247 and 248 stand as the last review gives them: none blocks, and (e) and (f) of 248 should be settled before the first release.

## Done when

- [x] **The four platforms load as packages through the published interface, with no platform-specific C# left except the plug-in tier** (the last review names the two small parts that are accepted).
- [x] **The suite passes on all four platforms, and `grousy run` gives the same results** (the other targets: the last review's run).
- [x] **The four label formats load as data; FCEUX's `.nl` works through `--labels`.**
- [x] **A build's own startup file works through `grousy.json`.**
- [x] **The benchmarks are unchanged, and `SkillTests` pass.** `codes.md` has E0939.
- [x] **The sample package** passes the portable suite, and its plug-in runs in the trimmed published compiler.
- [x] **The guide documents the interface, its version, and what version 1 does not model.** The walk through the sample package is the spec session's, after this branch.
- [x] **`src/` holds no Grousy source, and the language server checks a package folder's modules against its own files.**
- [x] **Installing packages** (P1's scope).
- [x] **Bank windows and required vectors**, on any writer.
