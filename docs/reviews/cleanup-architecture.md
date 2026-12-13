# Review: Cleanup: architecture findings (`cleanup-architecture`)

Branch `cleanup-architecture` at `f310670`, from `main` at `73dc659`. Nine commits: the comparison and speed scripts (`0212e8a`, `4752f22`), then one commit for each of the six findings (`eb0a85b` finding 1, `4a1a39e` finding 2, `7784645` finding 4, `768f801` finding 8's first step, `825e6c9` finding 3, `18636a0` finding 12), then the status (`f310670`).

## Verdict

Verdict: ready

- **No behaviour changed.** I ran rule 1's comparison on my own: a baseline from a clean `main` worktree (`73dc659`, with the branch's script and error corpus copied in), then the branch from a clean worktree at `f310670`: **identical, 422 files in 150 builds**. A first run from the coding worktree showed one difference (`player_host` on the C64: E0363 missing). Its cause is the script, not the compiler: see suggestion 1.
- **`grousy run` is unchanged.** Every example on its platform with `--profile --irq 20000 --cycles 3000000`, built from `main` and from the branch: the same output for all 42. The one difference was the library path in the error text, which names the temporary build folder.
- **`dotnet test` on the branch:** 12,497 compiler tests passed, 19 skipped: the same count as `main`. `BenchmarkTests` and `SkillTests` were not changed.
- I read the new step loop line by line against the three loops it replaces (`Runner.Run`, the tests' `Run` and `Library`). The order of the checks is the same in each: halt, until, the cycle limit before the instruction, NMI, chip IRQ, IRQ timer, trap, stand-in or ROM stop, brk, main start, index check, step, `AfterStep`, the limit after the step. The interrupt counts and the profile's cycles are counted as before. An illegal opcode is caught only when `StopOnBadCode` is set, so in the tests it still throws.
- Finding 2 keeps the same results. A fixed-address global in a memory block's volatile range is now marked at placement, not only in `MarkFixedGlobals`. Placement is only for globals (`allowAddress`, E0505), it only ever sets the flag to true, and the only readers of `InVolatileArea` and `IsVolatile` are in the backend and in `Build`, which run after `MarkFixedGlobals`.
- The two provisional choices (`Platform.MachineName`, and question 231's public extras) change only names and access modifiers and are cheap to undo. Neither blocks.

## Findings

### 1. Suggestion: the comparison script copies untracked build files, so its outputs depend on the checkout

`tests/tools/compare-outputs.ps1:28-29` copies `examples/` and `validation/` whole with `Copy-Item -Recurse`, together with any untracked files: `.prg`, `.lst` and other files left by earlier builds. The coding worktree has `examples/c64/player.prg`, built from `player.grousy`, and a clean checkout does not. `player_host.grousy` reads `player.prg` with `include_bytes`. Its `console.txt` therefore differs between the two checkouts. A clean checkout reports two errors, "Cannot find module 'player_api'" and E0363 "Cannot read 'player.prg'". The coding worktree reports only the first. The coding session took its baseline and its later runs in the same worktree, so its comparisons were consistent. But a baseline and a run from different checkouts (a review, or P1 on another machine) give a false difference, and a build file that changes between commits could hide or invent one. Fix: copy only the tracked files, e.g. with `git ls-files examples validation` or `git archive HEAD examples validation`.

### 2. Suggestion: `LanguageServer.send` does not follow the field naming

`src/Grousy.Compiler/Server/LanguageServer.cs:38,43`: turning the primary constructor into an explicit one (so that it can be internal) added a private field `send`, set with `this.send = send`. The class's other fields are `_gate`, `_workspace`, `_pending`, `_reported` and `_timer`. Call the field `_send`.

## Not findings (checked and fine)

- `Platform.IsVolatile` (`Platform.cs:82`) is no longer read in `src/`, only by `NesTests`. The status says so, and rule 2 keeps the test as it is. It can go with P1's split of `Platform`.
- `CheckResult` became a non-positional record so that `Modules` and `Program` could be internal. Nothing in `src/` or the tests deconstructs it.
- The two tests that now take `object` parameters (`DeadLoadTests.Rts_reads_only_the_registers_it_returns`, `MemoryUseTests.Reads_writes_and_where`) keep their cases and assertions. The casts are setup only (rule 2), and the test count is unchanged.
- `Grousy.Cli` builds without `InternalsVisibleTo`, so it uses only the 26 public types.
- `StepLoop.Run` is about 90 lines and `StepLoop.cs` is 191. No new method is over 100 lines.

## Done when

- [x] The six changes are on the branch, each in its own commit (they reach `main` with `/merge`).
- [x] Rule 1's comparison shows identical outputs after every commit. The coding session ran it after each commit. I confirmed the end state from clean checkouts: 422 files identical. See suggestion 1 about the script.
- [x] The test count (12,497 passed, 19 skipped), every assertion, `BenchmarkTests` and `SkillTests` are unchanged.
- [x] Rule 4's figures, before and after the milestone and around finding 3's commit, are in `docs/status.md` and within 5%. The emulator is about 10-12% faster, and the compile time is within 1%. I did not rerun them.
- [x] A review confirms that no behaviour changed: this one, by the comparison above and by `grousy run` on all 42 examples.
- [x] Finding 4's `--json` corpus includes E0363, E0594 and E0596 (`tests/tools/compare-errors/`).
- [x] Finding 12: no type is public beyond the decision's list except question 231's four record member types. That question is in `docs/status.md` and is not blocking.
