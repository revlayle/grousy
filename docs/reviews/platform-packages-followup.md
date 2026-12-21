# Follow-up review: P1, platform packages

Branch `platform-packages` at `86149270`, reviewed 2026-12-20. It checks the nine must-fix findings of `platform-packages.md` and the changes made for them (`6ec3d905..86149270`).

Verdict: not ready

All nine findings are fixed as they were written, each with a test. One must-fix remains, in the code that the fixes for findings 4 and 5 changed: a package with a read-only file, which every `git clone` has on Windows, cannot be replaced or uninstalled cleanly. The replacement reports a failure after it has succeeded, and the uninstall is an internal error that leaves half a package.

What was run on the branch:

- `dotnet test`: 12,915 compiler tests passed, 20 skipped; 51 CPU tests passed.
- `GROUSY_TARGET=atari`, `apple2`, `nes` and `vic20` with `--filter "Platform!=c64"`: 12,342 passed on each, 16 skipped.
- `GROUSY_PUBLISHED=1`, `PublishedBuildTests`: passed.
- `compare-outputs.ps1`, the branch against `6ec3d905` (before the fixes): 395 files identical.
- Not run: `GROUSY_REAL` (no output of an example changed).

The cases below were run with the branch's Debug `grousy.exe` and a temporary `GROUSY_HOME`, on Windows.

## Findings

### 1. must fix: a package with a read-only or open file is not replaced or uninstalled cleanly

`Tools/Cli.Platforms.cs:184` (`Replace`'s `finally`) and `:199` (`Uninstall`). `Directory.Delete` fails on a read-only file on Windows, and `File.Copy` keeps the attribute, so the installed copy is read-only too. Git makes its object files read-only, so a package installed from a cloned repository always has some (install copies `.git` with the rest).

With `git clone <package> clone` and `grousy platform install clone`:

- **Installing it again** (an update) prints "Cannot install 'clone': access is denied", with exit code 1. The new package is installed all the same: the swap was done, and only the deletion of the old copy failed. A folder `install-22db0703` stays in `GROUSY_HOME`, and each update adds one.
- **`grousy platform uninstall vic20`** gives "Internal error (UnauthorizedAccessException)", exit code 4. `platform.json` is gone and `platforms/vic20/.git` stays, so `list` no longer shows the package, and by the code a second `uninstall` finds no such platform.

An open file does the same to `uninstall`: with the package's DLL open in another program (an editor's language server or a running `grousy` may hold it), "Internal error (IOException)", and only the DLL is left in the folder.

Fix:

- Delete with the read-only attribute cleared, in both places.
- `Uninstall` moves the folder out of `platforms/` first, as `Replace` does, so that it is removed whole or not at all, and a file problem is an error like E0937, not an internal one.
- After the swap, install has succeeded: a failure to delete the old copy is not a failure of the install. Leaving the folder is acceptable, with a line that names it.

Tests: install, install again and uninstall a package with a read-only file, checking the exit codes and that nothing is left in `GROUSY_HOME`; uninstall with a file of the package open, checking that the package is still whole (the open file part is for Windows, as the test of a failed copy already is).

### 2. suggestion: an error in a build's own startup points only at the compiler's `platform.json`

A build's own startup for `mmc1` that declares `MIRRORING: bool` gives `...\platforms\nes\platform.json:68:106: error: Expected bool, found a number. Write true or false, ...`. The user cannot change that file, and the message does not name the startup file or the parameter. Before the fix of finding 6 this could only be a package author's mistake. `Checker.Declarations.cs:245`: for the build's own file, give the position of its parameter, and say that the board's option gives it a number.

### 3. suggestion: errors in `platform.json` that speak of the project file

`Projects/JsonTree.cs:59` and `:81`. An empty `platform.json` gives "The project file is empty. Write an object with 'builds'", and one that is not JSON "The project file is not valid JSON". `grousy platform list` now shows these texts for a broken package. Name the file read instead, and drop the 'builds' advice for a package.

### 4. suggestion: `--target` with a project's package, for a file that is no build's main file

In a folder whose `grousy.json` lists the package `vic20`, not installed, `grousy --target vic20 other.grousy` and `grousy run --target vic20 other.grousy` give "Unknown target 'vic20'", and `grousy bench --target vic20 other.grousy` works. Spec 12.4 says that a project's packages are "used by this project's builds", and that such a file "builds with its platform's map", so the error is defensible, but the two commands should agree. A note for question 248; the message could at least say that the project's builds have the platform.

### 5. suggestion: a board's option cannot set a parameter of a parent package's startup file

The same limit as question 248 (g), for board options. A package that extends `nes`, with a board that uses the parent's `mmc1_startup.grousy`, installs and builds, but its option with `"parameters": { "mmc1_startup": { "MIRRORING": 3 } }` gets E0898, "The package has no module 'mmc1_startup'". So such a board cannot have horizontal mirroring without its own copy of the startup file. The spec session should read (g) with this case in it. It does not block.

## The earlier must-fix findings

- [x] **1. Boards with any writer.** `CartridgeBuild` is chosen because the program has a board. Checked by hand as well: two ROM areas with data at both ends of one, on `raw`; data of a bank module in its own window; data of a bank module outside it (an error); label places; the report. A NES-like copy (`nes2`) gives the same `.nes` files as `nes` on all three boards.
- [x] **2. A package whose every program is a cartridge installs.** A copy of the NES's package installs and runs, and a package that extends it builds with the parent's startup, per-bank file and bank module.
- [x] **3. `--target`** finds a project's package and all variants' builds, for a project, a file, `run` and `bench`.
- [x] **4. Installing from the installed folder** keeps the package; from inside that folder it is an error, and the package stays. What is left is finding 1 above.
- [x] **5. A broken installed package** stops only its own builds; `list`, `install` and `uninstall` work over it, for an empty file and one that is not JSON too.
- [x] **6. A build's own startup gets the board's options.**
- [x] **7. Device and bank models need the prefix.**
- [x] **8. `"rom": []` and a file that is not a zip** are errors (E0934, E0936).
- [x] **9. E0908 has tests**, for a project and for install.

Of the earlier suggestions, 12 (comments) is done, 11 is question 248 (g), and 10 (`--labels` with a format the machine cannot fill) is open.

## Provisional choices

Question 248 (a)-(h): none is costly to undo before the release, and none needs to block. (e), the layout of `FileImage` for a board without banks, is part of the published interface, so it should be settled before the first release and with Cartridges 1, as should (f), a board's variables on a platform that also has program files.

## Done when

- [x] **The four platforms load as packages through the published interface, with no platform-specific C# left except the plug-in tier.** Two small parts remain in the compiler, chosen by the writer's name, and are accepted: `InesBuild` (the RAM's mirrors in label places and words in the report; it changes no byte of the program file), and `ProDosSystemBuild`, for `build.move_areas`, which decision 241 (d) gives to the compiler.
- [x] **The suite passes on all four platforms, and `grousy run` gives the same results.**
- [x] **The four label formats load as data; FCEUX's `.nl` works through `--labels`.** As in the first review; the check in FCEUX is the status's.
- [x] **A build's own startup file works through `grousy.json`**, with the board's options.
- [x] **The benchmarks are unchanged, and `SkillTests` pass.**
- [x] **The sample package** passes the portable suite, and its plug-in runs in the trimmed published compiler.
- [x] **The guide documents the interface, its version, and what version 1 does not model.** The walk through the sample package is the spec session's, after this branch.
- [x] **`src/` holds no Grousy source, and the language server checks a package folder's modules against its own files.**
- [ ] **Installing packages** (P1's scope): finding 1.
- [x] **Bank windows and required vectors**, on any writer.
