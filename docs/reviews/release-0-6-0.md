# Review: Release 0.6.0 (`release-0-6-0`)

Branch `release-0-6-0` at `1a299726`, from `main` at `82356af0`. Scope: roadmap "Release 0.6.0"; decision 2026-12-28; `docs/workflow.md`, "Releases".

Verdict: ready

The branch changes the version, the documents and the benchmark snapshot, and nothing in the compiler or the libraries. The version is 0.6.0 in every place. The statements of the release notes that could be tried are true, on a 0.5.0 compiler and on the branch. The tests pass in Debug and in Release, and so does the published build's test. One suggestion.

## Findings

### 1. Suggestion: the README's row about the examples does not name the cartridges

`README.md:103`. The table under "Documentation" lists what `examples/` has ("raster interrupts, ... files, a scrolling NES game with code in two ROM banks"). It does not name the cartridge examples, which are this release's main subject: `examples/c64/cartridge.grousy`, `banks.grousy` and `ultimax.grousy`, and `examples/atari/cartridge.grousy` and `banks.grousy`. Add "cartridges for the C64 and the Atari" to the list.

## What was checked

- **The release notes' "Before you upgrade",** each case built with 0.5.0 and with the branch:
  - A program's own module `joystick`, `magicdesk` (C64) or `atarimax` (Atari): 0.5.0 builds all three, and the branch gives the error that the notes quote.
  - `scroll` with `data` at `$8000`, and with a program that reaches `$8790`: 0.5.0 builds both, and the branch gives an error for both. The first message is the one in the notes. A variable at `$8400` with `@` still builds, as the notes say.
  - `run.startupCallsRom` in a package: "'run' has no field 'startupCallsRom'", and "Unknown target".
- **"Wrong code in 0.5.0":** an NROM build with its own startup file and a variable with `@ align(256)`. In 0.5.0's listing `setup` clears only the 5 bytes after the aligned variable; the branch has the loop `clear_aligned` too.
- **"Galaxy Stars is 6 bytes smaller on each machine":** true for the code and data: 18,324 to 18,318 (C64), 22,032 to 22,026 (Atari), 25,107 to 25,101 (Apple II), 14,666 to 14,660 (NES, where the image keeps its size). Smashy Smashy is the same on all four.
- **The boards' table and the part for package authors,** against the two `platform.json` files, the schema, `PlatformFile.Boards.cs` and guide chapter 15: the sizes, the file types, `variables` where the platform has a `program` area (E1014), and the new fields and writers. No other change to the package format since 0.5.0 is missing from the notes.
- **The notes' `joystick` example** compiles, with a `main` added. The standard cartridge examples of both machines build, and `grousy run` runs them.
- **The links:** the guide's sections 6.11 to 6.13, 7.9, 7.10 and 15.7 exist with the anchors that the notes use, and the release workflow reads the notes from `docs/release-notes/v0.6.0.md`.
- **The README's counts:** 294 decisions, 207 reviews (before this one), 2,167 commits ("about 2,200"), 14,891 compiler tests ("about 14,900").
- **The comparison:** its columns for Grousy add up to the totals, and the README has the same figures. The other compilers were not run again.
- **ste-lint:** 1.71 for the notes and 2.34 for the README, as the commit says.
- **Tests on the branch:** in Debug, 14,858 compiler tests passed, 33 skipped. In Release, in parts, the same 14,858 and 33, and 51 CPU tests. `GROUSY_PUBLISHED`: passed. Not run: `GROUSY_COMPARE`, `GROUSY_REAL` and the other `GROUSY_TARGET`s, since the compiler and the libraries did not change.

There are no provisional choices and no open questions on the branch.

## Outside the branch

- `docs/status.md:148` has a line with only `>>>`, between two of the known limitations. It is on `main` too (line 158 there), and looks like a leftover of a merge. The coding session can remove it.
- For the spec session, as the branch's status says: `docs/guide/README.md` still has "about 2% larger", and the README now has 1.5%.

## Done when

- [x] The tests pass, in Release too.
- [x] `GROUSY_PUBLISHED` included.
- [x] The version is 0.6.0 in every place that `EditorTests` and `ReleaseTests` check: `src/Directory.Build.props`, the plugin, the marketplace (`v0.6.0`), and the VS Code extension with its lock file.
- [x] The release notes have every item that the roadmap lists, under "what is new" and "Before you upgrade".
- [x] The README's latest release, history and "Next", which no longer names the cartridges as future work.
- [x] The benchmark comparison is refreshed (`docs/workflow.md`).
- [ ] For the developer, after the merge: push `main`, wait for its tests, push the tag `v0.6.0`, read and publish the draft release. If the tag comes after 2026-12-28, change the date in the README (three places).
