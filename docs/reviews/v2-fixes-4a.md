# Review: V2 fixes 4a (`v2-fixes-4a`)

Branch `v2-fixes-4a` at `ab9a95bf`, from `main` at `bc792749`. Scope: roadmap "V2 fixes 4a: messages, language and packages"; decisions 2026-12-24 ("Fixes first", "`saves` on an `interrupt fn`", "V2 fixes 4 closed"); spec 3.4, 4, 4.1, 5, 6.3, 6.6, 10.1, 12.2 and 13. No earlier review of this branch.

Verdict: not ready

One must-fix item: `changes` can make a valid program fail with "would cross the end of a zero-page range", with most of zero page free. No wrong code was found, and the rest of the list is done.

`dotnet test` on the branch: 14,005 compiler tests passed, 20 skipped, none failed. About 30 small programs were compiled and their listings read. The `GROUSY_REAL` checks and the runs with `GROUSY_TARGET` were not repeated.

## Findings

### 1. **Must fix**: a range after `changes` can stop a valid program from building

`src/Grousy.Compiler/Semantics/MemoryLayout.cs`, `KeepFree`, with `src/Grousy.Compiler/Backend/Allocator.cs:191-249`, `PlaceZeroPage`.

`KeepFree` splits zero page at the range. `PlaceZeroPage` fills the pieces as one run of bytes, so a variable can land across a split. One that the compiler chose for zero page goes to RAM instead, but a pointer has to stay in zero page, and when there is nothing to move out the build stops. It never skips the odd byte at the end of a piece.

With the routine that spec 6.6 uses as its example, for the Apple II:

```grousy
fn rnd() -> u8 using A @ $EFAE changes $5E..=$CD
var flag: u8 @ zp
var p1: ptr u8 = $2000
// p2 to p8 the same
fn main() {
    flag = rnd()
    p1[1] = flag
    // p2 to p8 the same
}
```

> 'p7' (2 bytes) would cross the end of a zero-page range at $CE. Zero-page ranges: $50-$5D, $CE-$FF, $00-$1F. Join the ranges or reorder the variables

It needs 17 bytes and 96 are free. Without `changes` it builds.

On the C64, reordering cannot help, since every variable has two bytes:

```grousy
fn rom() @ $C000 changes $05
var a: ptr u8
var b: ptr u8
var c: ptr u8
fn main() {
    rom()
    a[2] = 1
    b[1] = 2
    c[1] = 2
}
```

> 'b' (2 bytes) would cross the end of a zero-page range at $06. Zero-page ranges: $02-$04, $06-$8F, $FB-$FE. Join the ranges or reorder the variables

Pointer parameters do it too (`fn f(a: ptr u8, b: ptr u8, c: ptr u8)` with the same `rom`: "'f.b' (2 bytes) would cross ..."), and so does `var a: [u8; 40] @ zp` with `changes $20..=$2F`, where `$30-$8F` has room for it.

The limit is older than the branch, for a build that lists its own zero-page ranges, and there the advice can be followed. Here the program did not write the ranges and cannot join them, and spec 6.6 says that the compiler places its variables elsewhere. The message does not name the routine either, as E0003's now does.

Wanted: a variable that would cross goes to the start of the next piece, for globals and for frames, and the bytes skipped count in what zero page needs. Tests: the programs above; a range that leaves one byte before it; a frame shared by two functions; and a program that really does not fit, whose message names the routine that keeps the memory free.

### 2. Suggestion: a mistake in `startupUses` is not reported

`src/Grousy.Compiler/Projects/PlatformFile.cs:338`, `src/Grousy.Compiler/Semantics/Checker.Declarations.cs:303`.

A parameter that the startup file does not have, or a name that no module has (`"apple2.exti"`), is accepted, and the parameter then stays false. For the Apple II, reset would restart the machine in a program with open files, with no message. `docs/status.md` (question 257) says so for the parameter, not for the names. The field is in the published schema, so a package's author can meet this. An error at the entry's place, as for the other fields of `platform.json`, is enough.

### 3. Suggestion: `_ = e` can take memory

`src/Grousy.Compiler/Backend/CodeGen.Statements.cs:70`, `GenRead`.

Spec 5 says that the statement takes no memory. For a 16-bit value worked out from a call, the temporary stays: `_ = g() + 1` with `fn g() -> u16` is `jsr g` / `stx main._t0+1` / `clc` / `adc #$01` / `bcc` / `inc main._t0+1`, with 2 bytes of zero page. Plain reads and calls take none, so it matters little. Either read only the parts that have an effect, or ask the spec session to narrow the sentence.

## Provisional choices

- **Question 257** (`startupUses`): not blocking. One package uses it, so it is cheap to change until a release ships it. See finding 2.
- **Question 258** (a) to (f): not blocking. Each is small, and each agrees with the spec or fills a gap in it.

## Checked, with nothing found

- **`saves`:** the pushes and pulls for each set, the warning for one and for all of the listed registers, none for a handler that leaves through `jmp`, `--warnings-as-errors`, `--json` and `--check`.
- **`changes`:** overlapping ranges, two routines, a block of variables after the program, a binary, an overlay's area (E0986), `chr` data at the same numbers on the NES (rightly no error), and startup, which does not clear the range.
- **`_ = e`:** fields through a pointer, `linear` and split volatile arrays, `&&`, comparisons, shifts and masks: every volatile byte is still read.
- **`addr()` of an element:** the tests' offsets cover each kind of array; also an index past 255 and a negative one.
- **Records in a `const fn`:** split and `linear` tables, nested structs, 16-bit array fields, a field named `lo`, `.hi` of a field, signed and `bool` fields, an index past the end, a `var` table.
- **Packages:** a `const fn` that emits `jmp apple2.exit` and an address in a `data` table both build; the display switches keep X in a `using X` loop.
- **Galaxy Stars' test bound** at 60 Hz went from 6 ticks to 1% (8 of 833 lost). The branch gives the numbers over 50 scripts, 831.3 against 831.5 on average, so it is another game and not slower code.

## Done when

| Item | Met |
|---|---|
| `[u8; _]` with `include_bytes`, and both messages | yes |
| No "imported but not used" for a module with placed `data` | yes |
| The cast in the message for a negative constant | yes |
| `inline interrupt fn` and `interrupt inline fn` | yes |
| `saves` | yes |
| `addr()` of an element with a constant index | yes |
| `changes` | **no**: finding 1 |
| `_ = e` | yes (finding 3) |
| A `const fn` reads a field of a table of structs | yes |
| Packages: `nes`, `apple2` | yes |
| The skill, and Mesen's page | yes |
| Each item has its tests, seen failing first where the old compiler can show it | yes, by `docs/status.md`; finding 1's cases are missing |
| Examples and validation programs give their known results | yes in the emulator; with `GROUSY_REAL=1` by `docs/status.md`, not repeated here |
| Baseline and skill outputs rewritten with the changes that move them | yes: the baseline did not move, and `SkillTests` passes |
