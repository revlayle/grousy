# Third follow-up review: V2 fixes 4a (`v2-fixes-4a`)

Branch `v2-fixes-4a` at `222f6ed3`, from `main` at `bc792749`. Scope: the one suggestion of `v2-fixes-4a-followup2.md` and what changed since that review (`0eeb3dc1..222f6ed3`: `dd46d28f` and a status commit). The rest of the milestone was reviewed in the three reviews before.

Verdict: ready

The suggestion is done, and there are no new findings.

`dotnet test` on the branch: 14,049 compiler tests passed, 20 skipped, none failed; all CPU tests passed. The `GROUSY_REAL` checks and the runs with `GROUSY_TARGET` were not repeated.

## The earlier findings

### `v2-fixes-4a-followup2.md` 1. A module name in the wrong case passes on Windows (suggestion): **fixed**

`CheckStartupUses` now compares a module's name with the real names of the files in the folders where an import looks. Checked besides the tests, on Windows, in a project with a copy of the built-in Apple II package:

- The package's own list (`apple2.exit`, `apple2.mli`, `io`) still builds.
- `Apple2.exit`, `IO` and `MATH` are E0993. `mem.fill`, `Text_Digits` and `IO` in one list give two errors, each at its own place.
- `apple2.Exit` and `math.MUL8` are E0994.
- `sub/mem`, `../myapple/io`, `*` and an empty name are E0993.

The change is only in this check, so no generated code can change. Both new test rows are in `A_mistake_in_what_the_startup_file_is_told_is_an_error`, which checks at install and in a project.

### The findings before that

All fixed, as the second follow-up found; nothing since touches them.

## New findings

None.

## Provisional choices

- **Questions 257, 258 and 259:** not blocking, as in the reviews before. This round does not touch them, except that 257's field is checked more strictly.

## Done when

| Item | Met |
|---|---|
| `[u8; _]` with `include_bytes`, and both messages | yes |
| No "imported but not used" for a module with placed `data` | yes |
| The cast in the message for a negative constant | yes |
| `inline interrupt fn` and `interrupt inline fn` | yes |
| `saves` | yes |
| `addr()` of an element with a constant index | yes |
| `changes` | yes |
| `_ = e` | yes |
| A `const fn` reads a field of a table of structs | yes |
| Packages: `nes`, `apple2` | yes |
| The skill, and Mesen's page | yes |
| Each item has its tests, seen failing first where the old compiler can show it | yes; this round's too, by `docs/status.md` |
| Examples and validation programs give their known results | yes in the emulator; with `GROUSY_REAL=1` by `docs/status.md`, before the first review, not repeated here |
| Baseline and skill outputs rewritten with the changes that move them | yes: the baseline did not move, and `SkillTests` passes |
