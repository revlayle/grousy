# Second follow-up review: V2 fixes 4a (`v2-fixes-4a`)

Branch `v2-fixes-4a` at `0eeb3dc1`, from `main` at `bc792749`. Scope: the three suggestions of `v2-fixes-4a-followup.md` and what changed since that review (`6ced2f73..0eeb3dc1`: `0828a103`, `233bd421`, `b0fb934c` and a status commit). The rest of the milestone was reviewed in the two reviews before.

Verdict: ready

All three suggestions are done, and no wrong code was found. One small new suggestion.

`dotnet test` on the branch: 14,047 compiler tests passed, 20 skipped, none failed. The `GROUSY_REAL` checks and the runs with `GROUSY_TARGET` were not repeated.

## The earlier findings

### `v2-fixes-4a.md` 1. A range after `changes` can stop a valid program from building (must fix): **fixed**

As the first follow-up found. The new parameter of `Allocator.FillZeroPage` (`largerFirst`) is used only to choose the message, so the placing did not change.

### `v2-fixes-4a.md` 2. A mistake in `startupUses` is not reported (suggestion): **done**

E0992, E0993 and E0994, each at its place in `platform.json`. Checked besides the tests, in a project with a copy of the sample package: a struct's name, an empty name, `"vic20."`, `"build"`, two mistakes in one list (both reported), and a module with a syntax error (reported in the module). What is left is finding 1 below.

### `v2-fixes-4a.md` 3. `_ = e` can take memory (suggestion): **done**

`GenRead` reads only the parts that have an effect. Listings read for 23 more statements: fields of split `volatile` tables of structs, indexes that are volatile reads or calls, pointers to `u8` and `u16`, `.lo` and `.hi` of places and of sums, `inline`, `asm` and nested calls, `!`, `&&` and `||` inside other operators, and a `using X` loop. Each volatile byte was read once, in source order, with nothing of the operators left.

A comparison on the left of `&&` or `||` still takes temporaries when it needs them (`_ = (g(2) + 1) == g(3) || port == 4`: 4 bytes). That is right, since its value decides whether the right side runs, and `docs/status.md` says so.

### `v2-fixes-4a-followup.md` 4. E0003 does not say that another order can fit (suggestion): **done**

Checked with 350 random programs for the C64, with one or two `changes` ranges, 2 to 4 global arrays and up to two functions with `@ zp` arrays: 234 built, 107 got the plain advice, and 9 got "Declare the larger ones first". All 9 built when that advice was followed.

## New findings

### 1. Suggestion: a module name in the wrong case passes on Windows

`src/Grousy.Compiler/Projects/PlatformFile.cs`, `CheckStartupUses` (`Find`) and `WrongUse`.

The module's file is looked for with `File.Exists`, which ignores case on Windows. `"startupUses": { "QUITS": [ "Vic20" ] }` and `[ "Mem.fill" ]` are accepted there, and the parameter then stays false in every program, since `ProgramUses` compares the names exactly: the silent mistake that the check is for. On Linux the same file is an error (E0993). An `import` in the wrong case is already an error on Windows ("The module file is named mem.grousy; write 'import mem'"), so the same comparison with the file's real name is enough, with a row in `A_mistake_in_what_the_startup_file_is_told_is_an_error`.

It does not block: only a package's author can meet it, and the built-in Apple II package is right.

## Provisional choices

- **Questions 257, 258 and 259:** not blocking, as in the reviews before. This round makes 257 no more costly to change: the check is one method, and still only the Apple II's package uses the field.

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
| Examples and validation programs give their known results | yes in the emulator; with `GROUSY_REAL=1` by `docs/status.md`, before the first review, not repeated here. The rounds since changed no program image, by its account |
| Baseline and skill outputs rewritten with the changes that move them | yes: the baseline did not move, and `SkillTests` passes |
