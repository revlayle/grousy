# Follow-up review: V2 fixes 4a (`v2-fixes-4a`)

Branch `v2-fixes-4a` at `84fcb851`, from `main` at `bc792749`. Scope: the three findings of `v2-fixes-4a.md` and what changed since that review (`ab9a95bf..84fcb851`: the fix `78b1ef63`, a status commit, and a merge of `main` that brought only the review file). The rest of the milestone was reviewed there.

Verdict: ready

The must-fix finding is fixed, and no wrong code was found in the new placing of zero page. Three suggestions: one new, and the two of the first review, which were not done.

`dotnet test` on the branch: 14,016 compiler tests passed, 20 skipped, none failed. The `GROUSY_REAL` checks and the runs with `GROUSY_TARGET` were not repeated.

## The earlier findings

### 1. A range after `changes` can stop a valid program from building (must fix): **fixed**

`Allocator.FillZeroPage` now places the variables both to count what zero page needs and to give the addresses, so the skipped bytes count. When `changes` took bytes out of zero page, a variable that would cross starts in a later range, and a later one that fits takes the bytes left. The programs of the first review are tests now: the Apple II's with `rnd`, pointers for a range at every address of `$02-$8F`, frames with a shared function, and the 40-byte array. The messages for programs that do not fit name the routine.

Checked besides, with a temporary test that is not in the repository: 3,000 random programs for the C64, with one to three `changes` ranges, globals of 1 to 8 bytes and pointers, and up to 8 functions that call each other and keep locals over the calls. The routine's stand-in overwrote every byte that it lists. 2,990 built, and every variable kept its value; the other 10 need more bytes than are free.

### 2. A mistake in `startupUses` is not reported (suggestion): **not done**

As in the first review (`src/Grousy.Compiler/Projects/PlatformFile.cs`). `docs/status.md` says so.

### 3. `_ = e` can take memory (suggestion): **not done**

As in the first review (`src/Grousy.Compiler/Backend/CodeGen.Statements.cs`, `GenRead`). `docs/status.md` says so.

## New findings

### 4. Suggestion: E0003 does not say that another order can fit

`src/Grousy.Compiler/Backend/Allocator.cs:163-166`, `Require`.

Variables are placed in the order they are declared, so a small one can take the only range that holds a large one:

```grousy
fn rom() @ $C000 changes $60
var s: [u8; 40] @ zp
var b: [u8; 90] @ zp
fn main() {
    rom()
    s[1] = 1
    b[1] = 1
}
```

> Zero page is full: '@ zp' variables need 130 bytes, 145 are free. Users: s (40), b (90). Each must lie in one range, and the free ranges are $02-$5F, $61-$8F, $FB-$FE. 'rom' writes to $0060, which is kept free. Remove '@ zp' from some of them

With `b` declared first it builds (`b` at `$02`, `s` at `$61`). The placing in declared order is right, and the program can follow this advice too. But when only skipped bytes are missing, the suggestion can be "Declare the larger ones first, or remove '@ zp' from some of them" (with a verb of `Diagnostic.FixVerbs` first).

## Provisional choices

- **Questions 257 and 258:** not blocking, as in the first review.
- **Question 259** (with `changes` in zero page, no variable crosses any gap, also not one that the platform or the build lists): not blocking. It only makes programs build that were errors, and one argument changes it. One effect to know when it is settled: two ranges of a build that touch (`$02..=$21`, `$22..=$41`) hold a 40-byte array across them in a program without `changes`, but not in one with `changes` elsewhere in zero page, since a range's start then always counts as a gap.

## Done when

| Item | Met |
|---|---|
| `[u8; _]` with `include_bytes`, and both messages | yes |
| No "imported but not used" for a module with placed `data` | yes |
| The cast in the message for a negative constant | yes |
| `inline interrupt fn` and `interrupt inline fn` | yes |
| `saves` | yes |
| `addr()` of an element with a constant index | yes |
| `changes` | yes (finding 4 is about a message) |
| `_ = e` | yes (finding 3) |
| A `const fn` reads a field of a table of structs | yes |
| Packages: `nes`, `apple2` | yes (finding 2) |
| The skill, and Mesen's page | yes |
| Each item has its tests, seen failing first where the old compiler can show it | yes; the fix's 8 tests too, by `docs/status.md` |
| Examples and validation programs give their known results | yes in the emulator; with `GROUSY_REAL=1` by `docs/status.md`, before the fix, which changed no program image by its comparison; not repeated here |
| Baseline and skill outputs rewritten with the changes that move them | yes: the baseline did not move, and `SkillTests` passes |
