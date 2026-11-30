# Review: MMC1 follow-up and overlay import warning

Branch `mmc1-followup` at `32913cc`, from `main` at `6dccf37` (the whole branch, 4 commits). This is its first
review. Roadmap "MMC1 follow-up and overlay import warning"; spec 8.5, 12.2, 12.3, 13; decisions 2026-11-30
(questions 198 and 201, and NES programs without `main`). `docs/reviews/mmc1-followup.md` is the second review of
the earlier `mmc1` branch, so this file has another name.

## Verdict

Verdict: ready

All three parts match the roadmap, and each has its tests. There are no must-fix items and two small suggestions,
both about style or a comment. Neither changes what the compiler does.

What I ran:

- **`dotnet test`** (the coding worktree): 12,021 compiler tests passed and 6 were skipped. I only read the end of
  the output, so I did not see the CPU tests' result in this run. They passed (50) in each of the runs below.
- **With `TERN_TARGET` nes, atari and apple2, without the C64 tests:** 11,438 compiler tests passed and 4 were
  skipped on each.
- **Scratch programs with the branch's CLI**, rebuilt first because the one there was older than the branch:
  - **`export` without `main`, on `nrom`:** I tried `export f`, `export f @ $E000` with a `var main`, and
    `export f, f` with a `const main`. Each gives only the new error, at line 4, column 8. In the first, `f` also
    takes a parameter in memory; in the third, `f` is an interrupt handler. For the first two, `main`'s compiler
    gives its old errors about binaries. `--json` on the first gives the fix as the suggestion.
  - **Vectors, on `mmc1`:** with an ordinary NMI vector first and `select` in a one-entry array at `$FFFE`, the
    error is at the array's `data` line. A handler that calls `mmc1.select` still gets it at its own declaration.
- **Smashy smashy's Apple II build**, `main`'s source and compiler (in a temporary worktree, now removed) against
  the branch's: `main.system` (22,346 bytes), `attract.bin` and `main.sym` are identical. `main.lst` and
  `main.lines` differ in 3 and 2 lines, and the differences I saw were `main.tern`'s line numbers (my output left
  out the last line of `main.lst`'s). With the new source, `main`'s compiler gives the unused-import warning and
  the branch's gives none.

Not run: the status's comparison of 128 builds, the new tests against the old compiler, and any machine emulator
(VICE, Altirra, AppleWin or Mesen).

## Findings

### 1. Suggestion: a missing space

`src/Tern.Compiler/Semantics/Checker.Warnings.cs:74` has `import.Area is not null ||!module.Imports...`. Write
`|| !module`. It is the only `||!` or `&&!` in `src`.

### 2. Suggestion: the comment on `NoMainOnCartridge` promises too much

`src/Tern.Compiler/Semantics/Checker.cs:313` says "Following the fix leads to no other error about the export
line." It can lead to one, as in this program:

```
memory {
    cartridge nrom vertical
}
export f
var n: u8
fn f(x: u8) { n = x }
```

After adding `main` and giving the table the address `$E000`, the next error is at the same place on the export
line (4:8): "'f' takes 'x' in memory, which a plug-in cannot set. Pass it in a register (x: u8 using A)". An
address outside ROM also gives an error, as the status says. Those errors are correct, and the behavior should
stay: the roadmap only rules out the error for `export` without an address. Only the comment needs to change. It
could say that the fix does not lead to the errors for an `export` without an address, or for exporting a module,
in a program with `main`.

## What I checked in the code

- **`Checker.CheckBankSelection`:** `vectors.First(...)` needs a vector that names `select`. A handler comes from
  a vector or is an `interrupt fn`, and the library's `select` is not one, so if the handler is `select`, a vector
  names it. A program cannot replace the library's `mmc1`: importing its own `mmc1.tern` is an error. A main file
  may be named `mmc1.tern`, so I tried that too, with its own `interrupt fn select`. With only its address taken,
  and also with a vector that names it, the program builds with both compilers.
- **`Checker.FindEntry`:** the new check comes before the two errors whose fixes suggest a binary, so neither
  appears on the NES without `main`. It needs `CartridgeRequired`, which only the NES sets, so the other targets
  do not reach it and their "no `main`" text is the same. A `main` with an error of its own is not reported as
  missing. `NoMainOnCartridge` looks for a module itself instead of calling `ExportedModule`, which is right:
  `ExportedModule` would give its own error for a line that names a module and something else.
- **The import warning:** a bank import always has an area, so `Area` covers what `Bank` did. Only the import that
  places the module is left out, and a test checks that another module's unused import of it is still warned.
- **Tests on the NES:** with `TERN_TARGET=nes`, `BinaryTests.Reports_errors` uses the C64. Its errors are about
  binaries, which the NES no longer has, and `NesTests` covers the NES's error on all three boards.
- **The skill:** both changed sentences match what is built.

## Provisional choices

- **202 (a), not blocking:** the new error's fix depends on the `export` line. This follows the roadmap, since its
  text would be wrong for `export level_api` and has an unneeded part for a table with an address. It is cheap to
  undo (one message), so it is not a must-fix.
- **202 (b) and 203** propose text for messages that the branch keeps as they were. They are for the spec session
  and do not block the merge. 203's message does read oddly ("'mmc1.select' reaches 'mmc1.select'"), but the
  milestone only asked to move it.

## "Done when"

- [x] **A vector that names `mmc1.select`:** the error is at its `data` line, in the main file or a module. The
  tests check the position and the message. Other handlers keep the error at their declaration.
- [x] **`export` without `main` on the NES:** an error on all three boards, tested with `export level_api` too. The
  tests follow a fix for each kind of line, and the programs build.
- [x] **Neither `main` nor `export` on the NES:** the message suggests only `main` (tested on all three boards).
- [x] **`export f, g @ $E000` with `main`:** builds on all three boards, and a test calls the table.
- [x] **The warning's exception:** tested for an overlay that only another module uses, one that nothing uses, and
  one with `implements`. An ordinary unused import is still warned.
- [x] **Smashy smashy:** `_ATTRACT` is gone, the `.system` file, `attract.bin` and labels are the same, and
  `gaps.md` (gap 8) says it is fixed. The skill did not recommend the workaround.
- [x] **The other targets' binaries and all other messages are unchanged:** from reading the changes and from the
  tests. The code for binaries is the same on the other targets. I did not repeat the status's build comparison.
- [x] **The benchmarks are unchanged:** `BenchmarkTests` passes, and the branch does not change its baseline.

For the spec session after the merge: spec 8.5, 12.2 (`mmc1.select`), 12.3 and 13 still describe parts of this
milestone as not built yet.
