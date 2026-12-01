# Review: NES messages

Branch `nes-messages` at `6bdbfb6`, from `main` at `86cb1fb`. This is the first review of the milestone, which is in
the roadmap under "NES messages". It builds the decisions of 2026-12-01 (questions 202 and 203; spec 12.2 and 12.3).

## Verdict

Verdict: ready

Each message has the text and position that the roadmap gives, in the cases it lists. The other messages I compared
are unchanged, and so are the builds. There are no findings.

What I ran (the branch's tests and compiler from the coding worktree; `main`'s compiler from a temporary worktree,
since removed):

- **`dotnet test`:** 12,057 compiler tests passed and 6 were skipped. The 50 CPU tests passed. These are the counts
  that the status gives.
- **Other targets:** the compiler tests without the C64 ones, with `TERN_TARGET` set. On nes, atari and apple2,
  11,474 passed and 4 were skipped on each, as the status says. I stopped the first apple2 run before it gave a
  result, since I had rebuilt the compiler while it ran. The result is from a second run.
- **`export` messages, `main`'s compiler against the branch's:** 12 kinds of `export` line in a program with `main`,
  on the C64, plus four without `main` on the C64 and on the NES's `nrom` board. The NES cases with `main` were run
  on all three boards, with the branch's compiler only: `export f`, `export level_api`, `export f @ $E000` and
  `export level_api, f @ $E000`. A first NES comparison of the 12 lines named a board that does not exist. It gave
  that error as well as the `export` error, so I do not count it as a check of any board.
- **Vector messages, both compilers:** five programs on the `mmc1` board.
- **Builds, both compilers:** the `.tern` files in `examples/` and `tests/benchmarks/` with a `main` or an `export`
  line at the start of a line, for the target their path names, or for the C64 when it names none. I built them
  twice, since the plug-ins need the `game_api.tern` that `game.tern` writes. Of the 128 tries in both passes, 126
  built. The other two are the plug-ins in the first pass, which fail with both compilers. All files written are the
  same. The printed output differs only in the compiler's library folder, in those two errors.

I did not compare the builds in `validation/`, or run anything in VICE, Altirra, AppleWin or Mesen.

## Findings

None.

## What I checked

- **Functions without an address on the NES:** the new text, at the first name, on all three boards. It does not
  suggest removing `main`. The address it suggests works: `export f @ $E000` builds on all three boards. Taking the
  line out builds too (`NesTests` follows both fixes). On the C64, the message is unchanged for `export f`, for a
  name that is not declared, for `export main` and for `export f, f`.
- **A module without an address:** the module error now comes first. On the C64, `export level_api` ends with
  ", or remove 'main'". A line that also names a function does not, in either order or with the names on two
  `export` lines. On the NES, `export level_api` never has that ending. `PluginTests` checks the texts on the C64, the
  Atari and the Apple II, and follows "remove 'main'" on the C64 to a binary that builds.
- **A line with an address** keeps its errors on the C64: `export level_api @ $E000` has the same text as before, and
  so does a module and a function in either order ("Declare a routine for 'f' in level_api instead"). The roadmap
  asks for this. `export f @ $0900` still builds on the C64.
- **`export` without `main`:** unchanged on the C64 and on the NES's `nrom` board. `NoMainOnCartridge` now uses
  `ModuleOnExportLine`, which does the same lookup as its own copy did.
- **A vector that names `mmc1.select`:** the new text, at the `data` line, with the name declared there. This also
  holds for an array of two vectors, whether one or both entries name `select`. `NesMmc1Tests` checks a vector in a
  module, which is shown without the module's name. An `asm fn` that jumps to `select` keeps the handler message and
  its position. If the program also has a vector that names `select`, the first error is still the same as before.
- **Suggestions:** the tests check the whole text that `--json` gives as the fix, for each new text.
  `FixSentenceTests` still reads both branches of the new `?:` messages, since they are inside `new CompileError(...)`.
- **Simplicity:** there is one lookup of the module and one place for the module error. `CartridgeRequired` is true
  only for the NES. No method grew past the length guideline, and there are no new dependencies.
- **The skill, the guide and the README:** a search for the old texts found none. The skill and guide mention the
  error for handlers that reach `mmc1.select`, and that has not changed.
- **`docs/status.md`:** the settled questions 124, 125, 174, 175, 177, 178, 190, 191 and 202-204 are no longer listed
  as open. I checked the new notes on
  124, 125, 174, 175, 177, 178, 190 and 191 against the decisions, but not the commit named for 175. Question 176 says that it waits for M28, and R1's bus log
  reading is marked as accepted. The pointer to questions 32-37 and 183 is replaced, and the note on reserved words
  is kept. The build still gives the compiler warning CS8602, which the status
  places on a line that this branch does not change.
- **Provisional choices:** question 205 is the only new one. `export level_api, level_api` does not offer removing
  `main`. I checked that without `main` the line is still an error on the C64 ("Remove the second 'level_api'"), so
  the choice follows the decision's reason. It is one condition and one test row, so it is cheap to undo and stays
  non-blocking.
- **Earlier reviews:** none for this branch.

## Done when

- [x] Each message is built with its tests: exact texts and positions, the NES `export` cases on all three boards,
  and the module cases on the C64 too. `export f @ $E000` in a program with `main` builds on all three boards.
- [x] All other messages are unchanged. I compared the ones listed above, and the suite's other message tests pass
  without edits. I did not compare every message in the compiler.
- [x] The benchmarks and the example builds are unchanged. `BenchmarkTests` passes with the same baseline, and the
  example builds are the same files.
- [x] The cleanup in `docs/status.md` is done.

## For the spec session

- Question 205 is open and does not block the merge.
- After the merge, spec 12.2 and 12.3 should no longer say that these messages are not built yet.
