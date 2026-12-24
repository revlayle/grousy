# Follow-up review: V2 fixes 2 (`v2-fixes-2`)

Branch `v2-fixes-2` at `479b8f1d`, from `main` at `4e4a737b`. Scope: the two must-fix findings of `v2-fixes-2.md` and what changed since that review (`c8aa7e2b..479b8f1d`: `5e26fec4`, `7f2a581b` and the status entry). The rest of the milestone was reviewed there.

Verdict: ready

Both findings are fixed, each with tests, and the fixes change no output of any project in the repository. No new findings.

## The earlier findings

### 1. The carry that a routine takes as a fixed input: **fixed** (`5e26fec4`)

`FlagsLiveAfter` counts a `jsr` or a `jmp` to an address as a read of the carry. This covers every such call: the code generator gives only a routine at a fixed address an `AddrOperand`, and the checker allows fixed inputs only there (E0329, E0330). The other users of `FlagsLiveAfter` (`LoadIndexDirectly`, `TestCarryDirectly`) get the same answer.

- The review's program gives `$0709` at the earlier commit and `$0705` on the branch.
- `KeptPastBranchTests.A_routine_gets_the_carry_it_takes` has the three forms: a `match` arm, a register loop, and a `jmp` to a routine that never returns.

### 2. The report names an outer loop: **fixed** (`7f2a581b`)

A `jmp` back now closes a loop, and only branches are named. The coding session found two more forms with the tests (two loops that start at one address; an outer loop closed by a `jmp` whose `continue` crosses the page) and fixed them too. `LoopPageReportTests` has both tests, with five cases. The method's comment agrees with the code.

## What was checked

- **Tests on the branch:** 13,510 compiler tests passed (20 skipped) and 51 CPU tests. With `GROUSY_TARGET` set to `atari`, `apple2` and `nes`, without the C64 and validation tests: 12,662 passed on each (3 skipped).
- **Random programs that call routines with fixed inputs** (not in the repository): 1,500 programs of compares, steps, `match`, branches and loops, with routines that take the carry set or clear, also with a fixed X or a parameter in Y. Each routine's result depends on the carry it gets. The optimized and the plain code end with the same globals in all of them. The same test at `c8aa7e2b` fails for 175 of its 300 seeds (5 programs each), so it does find this fault.
- **The report's loops** (not in the repository): 6,000 programs, from 8 inner loops (with `break` and `continue` in several places), 5 surroundings, and the padding in front. The report names the inner loop exactly when its branch back crosses a page, and never the outer one. At `c8aa7e2b`, 142 of them are wrong.
- **Every `grousy.json` in `examples/` and `validation/`,** built with the compilers of `c8aa7e2b` and of the branch: the 151 programs and listings are the same, byte for byte. `GROUSY_REAL=1` was therefore not run again; the earlier review's run of these programs still holds.

## Provisional choices (question 255)

Unchanged since the earlier review: none is costly to undo, and none blocks. The guide should say (e), that an index past the variable's end through a known pointer follows the rule for arrays (spec session, after the merge).

## Done when

- [x] Each item has its tests and matches its spec text. The two that were open, A and the carry past a branch and the report's loops across pages, are now done; the others were checked in `v2-fixes-2.md`.
- [x] The benchmark baseline (unchanged: 1,254 bytes, 350,780 cycles) and the skill's outputs go with the changes that move them.
- [x] The validation programs give their known results; with `GROUSY_REAL=1` in the earlier review, and the same bytes now.
- [x] The new example runs in Altirra (from `docs/status.md`).
