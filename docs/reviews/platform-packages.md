# Review: P1, platform packages

Branch `platform-packages` at `286aa891` (53 commits from `main`), reviewed 2026-12-20.

Verdict: not ready

The four built-in platforms work as packages. The branch is not ready because parts of the published interface fail for a package that is not one of the four: a bank-switched board works only with the `ines` writer (its banks are dropped with no error otherwise), a package whose every program is a cartridge cannot be installed (the roadmap asks for this case, with a test), `--target` does not find a project's own package or a build with variants, and `grousy platform install` can delete the package it installs.

What was run on the branch:

- `dotnet test`: 12,888 compiler tests passed, 20 skipped; 51 CPU tests passed.
- `GROUSY_TARGET=atari`, `apple2`, `nes` and `vic20` with `--filter "Platform!=c64"`: 12,315 passed on each, 16 skipped.
- `GROUSY_PUBLISHED=1`, `PublishedBuildTests`: passed.
- `compare-outputs.ps1` on `main` and on the branch: no C64 or Atari program file or listing differs. NES and Apple II programs differ, as the roadmap's stated exceptions expect. I did not check the size of each difference.
- Not run: `GROUSY_REAL` (the status reports 49 of 49), and FCEUX's label files in FCEUX.

The failing cases below were run with the branch's Debug `grousy.exe` and a temporary `GROUSY_HOME`, except where a finding says it was read in the code.

## Findings

### 1. must fix: a board's banks, vectors, per-bank file and settings work only with the `ines` writer

`Output/OutputFormat.cs:43` (`Begin`) picks the cartridge build by the writer's name, `"ines"`. A board with any other writer, a plug-in's included, gets the plain `OutputBuild`, which knows nothing of the board:

- **The banks are dropped with no error.** A package with `"rom": ["$A000..=$BFFF"]`, `"banks": { "area": "$8000..=$9FFF", "max": 8 }` and the writer `raw`, and a program with `import l1 @ lv[0]` and `import l2 @ lv[1]`: the build succeeds, the report lists both banks, and the file is 20 bytes, the resident program alone.
- **`vectors.required` is not checked.** The same board requires `reset`, no `data` sets it, and there is no E0925. Decision 2026-12-20 (question 245) makes this "one general check" in the compiler; it is in `InesBuild.CheckVectors`. `vectors.default` is not filled either.
- **`eachBank` is an internal error.** The NES's package with `raw` as the boards' writer, built for `mmc1`: "Internal error (InvalidOperationException): Label mmc1_stub.reset_stub is not defined".
- **The writer gets no settings** (read in the code): `OutputFormat.FileOf` makes a `FileImage` without `Settings`, so the board's and its options' settings do not arrive.

`FileImage`'s doc comment, the guide (15.7, 15.11: "file writers: ... a cartridge format") and decision 241 (e) say a writer gets the ROM in the board's order, with its settings. Cartridges 1 and 2 (`.crt`, `.car`) need it.

Fix: choose the cartridge build because the program has a board, not by the writer's name, and lay out the board's ROM, banks, tail and vectors from the board's data. What is the NES's alone (CHR's 8 KB, the mirroring in the report, the RAM mirrors in label places) stays behind the board's data or the writer. Test with a plug-in's writer (the test plug-in) on a board with banks, `eachBank`, a required vector and settings. The outputs of the NES must not change.

### 2. must fix: a package whose every program is a cartridge cannot be installed

`Tools/Cli.Platforms.cs`, `LibraryErrors`. It checks each module as `import m` with no build. A copy of the NES's package named `nes2` fails to install with "A NES program is a cartridge image, so its build in grousy.json names the board" for each module, "'mmc1' selects banks on the board 'mmc1', but the build names no board", and "'uxrom.BANKS' is data, which is read-only".

Roadmap P1 and decision 238 (f) require this case, with a test. There is no test. Fix: check each module in a build for a board: the board whose `module` it is, else the first board, with the first option of each required group (`Workspace.BuildFileBuild` already makes such a build for startup files). Test: install a renamed copy of the NES's package.

### 3. must fix: `--target` misses project packages and builds with variants

`Tools/Cli.Projects.cs:78` and `:137`, `Tools/Cli.Commands.cs:202` (`BenchBuild`). Two causes:

- **The name is looked up among the installed platforms**, not the project's. With `examples/packages/hello` (its package in `"platforms"`, not installed), `grousy grousy.json --target vic20` and `grousy --target vic20 hello.grousy` give "Unknown target 'vic20'". With the package installed as well, the project's own object is another one: "The project has no build for the vic20. Use one of: unexpanded (vic20), expanded (vic20)".
- **`b.Platform == target` compares objects**, and `WithVariants` makes a new one. With the package installed and no `platforms`, `grousy grousy.json --target vic20` builds only `unexpanded` and leaves out `expanded`, with exit code 0. `grousy --target vic20 hello.grousy` builds `unexpanded`, where spec 12.4 asks for the error that lists the builds.

Fix: look the name up in the project's catalog (`Project.Platforms`) and compare names. Tests: both commands and `bench`, with a project package, and with two builds of different variants.

### 4. must fix: installing a package from its installed folder deletes it

`Tools/Cli.Platforms.cs`, `Install`. It deletes the destination, then copies from the source. `grousy platform install <GROUSY_HOME>/platforms/vic20` prints "Replaced vic20 1.0.0 with 1.0.0", exits with 0, and leaves an empty folder. The user's only copy can be lost, for example after editing the installed package and "installing" it again.

Fix: copy to a new folder beside the destination, then swap the two, so that a copy that fails also keeps the old package; or refuse a source that is the destination or inside it. Add a test.

### 5. must fix: one broken installed package blocks every command, its own removal included

`Tools/Cli.cs` (`Run`) and `Cli.Platforms.cs` (`Install`, `Uninstall`, `List`) call `PlatformCatalog.Installed`, which throws at the first error in any installed package. With an unknown `cpu` in the installed `vic20/platform.json`:

- `grousy --target c64 a.grousy` fails with the VIC-20's error;
- `grousy platform list`, `grousy platform uninstall vic20` and `grousy platform install <a good vic20>` fail with it too, so only deleting the folder by hand helps.

A later compiler that reads another interface version would do this to every user with an old package. Fix: `uninstall` and `install` work over a broken package (by its folder's name), `list` shows it as broken, and a build stops only when its target, or a package that target extends, is broken. Add a test for each.

### 6. must fix: a build's own startup does not get the board's options

`Semantics/Checker.Declarations.cs`, `VariantSetting`. Options reach a module only when it is in the package's folder. Copy the NES's `mmc1_startup.grousy` beside a project, name it in the build's `startup`, and build with `mmc1` and `horizontal`: `MIRRORING` keeps its default 2, so the program sets MMC1 to vertical (`lda #$0E`, where the package's file gives `#$0F`), while the iNES header says horizontal. There is no error or warning.

Spec 12.2 says that a board's options reach the startup file as module parameters, and that a build's own startup has the same rules. The guide tells the author to start from the package's file. Fix: the parameters an option gives to the board's startup file also go to the build's own startup file, where it declares them. Test it with `mmc1` and `horizontal`. How the file is matched (its role or its name) is a small choice: record it as provisional.

### 7. must fix: device and bank models may have names without the plug-in's prefix

`Plugins/PluginLoader.cs`, `Problem` (read in the code). It checks the names of writers and routines only. The guide (15.11) and the interface's comments ask for the prefix on all four kinds, so that two plug-ins cannot provide one name. Fix: add `Devices` and `BankModels`, and a case for each in `PackagePluginTests`.

### 8. must fix: internal errors on bad input

- `"rom": []` in a board: the package installs, and a build for the board stops with "Internal error (ArgumentOutOfRangeException)", since `Board.CodeAreas[0]` is read. Fix: an error when the package is read (E0883 covers a missing `rom`).
- `grousy platform install bad.zip`, a file that is not a zip: "Internal error (DirectoryNotFoundException)", since the `finally` deletes a folder that was never made and hides the real exception. Fix: an error that says the file is not a zip.

A test for each.

### 9. must fix: E0908 has no test

`PlatformCatalog.ExtendsItself`, used by install and by a project's `platforms`. Two project packages that extend each other give the right message (checked by hand), but no test covers the cycle. CLAUDE.md asks for a test for each new error.

### 10. suggestion: `--labels` accepts a format the machine cannot fill

`--target c64 --labels mesen` writes an empty `a.mlb`, and `--labels fceux` writes no label file, both with exit code 0 and no message. A format with `places` or `files` needs a build that gives label places. An error (E0861's kind) that names the usable formats would help.

### 11. suggestion: a variant cannot set a parameter of a parent package's module

A package that extends `vic20` and gives `"parameters": { "vic20": { "NTSC": true } }` gets E0898, "The package has no module 'vic20'". The guide says "the package's modules", so this is as documented, but a package that extends another is a likely place for it. A question for the spec session; it does not block.

### 12. suggestion: comments that no longer match

- `OutputFormat.cs:41`: "still C# here (P1 item 12 moves them into the packages)". Item 12 is done. Finding 1 changes this code.
- `GrousyCompiler.cs:407-413`: the summary names a `prelude` parameter that is gone, and `ramCleared` has two `<param>` lines.
- `Cli.cs`, `OptionHelp`: two `<summary>` blocks.
- `PlatformFile.cs:333`: E0918 for a package's missing startup file; the code is E0922.

## Provisional choices

Question 247 (a)-(d) is cheap to undo, since no package outside this repository exists, and none is marked blocking. (a), bank n of every window at n times the window's size, should be settled before Cartridges 2, where a board with a ROM chip per window needs another rule. (f), the repeated `run` members in the `8k`, `16k` and `24k` variants, is for the developer's verdict on variants. Install skipping startup and per-bank files was accepted with question 244 (g).

## Done when

- [ ] **The four platforms load as packages through the published interface only, with no platform-specific C# left in the compiler except the plug-in tier.** They load as packages, and their devices, writers and ROM routines are plug-ins. `InesBuild` and `ProDosSystemBuild` are still chosen by the writer's name (finding 1). `build.move_areas` is the compiler's by decision 241 (d).
- [x] **The suite passes on all four platforms, and `grousy run` gives the same results.**
- [x] **The four label formats load as data; FCEUX's `.nl` works through `--labels`.** Tested in the suite; the check in FCEUX is the status's, not repeated here.
- [ ] **A build's own startup file works through `grousy.json`.** It does, except for a board's options (finding 6).
- [x] **The benchmarks are unchanged, and `SkillTests` pass.** The Apple II, NES and overlay examples in the skill were rewritten for the stated exceptions.
- [x] **The sample package passes the portable suite, its plug-in runs in the trimmed published compiler, and two builds differ in their map and a parameter.** That it was written from the guide alone is the status's statement.
- [x] **The guide documents the interface, its version, and what version 1 does not model** (chapter 15). The walk through the sample package is the spec session's, after this branch.
- [x] **`src/` holds no Grousy source, and the language server checks a package folder's modules against its own files.**
- [ ] **Installing packages** (P1's scope): findings 2, 4, 5 and 8.
- [x] **Bank windows and required vectors:** two windows of different sizes, and the board's message, on the `ines` writer. For other writers see finding 1.

For the spec session: `CLAUDE.md` still names `src/lib/` (the layout and the doc comment rule).
