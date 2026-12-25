# Fourth follow-up review: V2 fixes 4b (`v2-fixes-4b`)

Branch `v2-fixes-4b` at `1442eecc`. Scope: `990cfb10`, the fix of the two suggestions of `v2-fixes-4b-followup3.md` (a subtract as `x + ~v + 1`, and the grouping of a sum, both in decimal mode). Nothing else in the branch's code has changed since that review.

Verdict: ready

Both suggestions are fixed, with tests, and the fix is right. No findings.

`dotnet test` on the branch: 14,304 compiler tests passed, 20 skipped, none failed; 51 CPU tests passed. Also run, in a temporary worktree:

- 3,300 random programs written for this review, with 79,200 statements in decimal mode, compared with a C# model of the decimal `adc` and `sbc` (not with plain code, which makes the same choices): no difference. The expressions have `+`, `-`, `&`, `|`, `^`, `<<`, `>>`, constants, array elements and a `volatile`. They are assigned, used in `+=` and `-=` (of a variable and of an element), compared, negated, and given to a parameter in A, an `inline fn` and a called function.
- The same programs on the code before the fix: 1,116 of 2,400 statements differ, so they do find this kind of fault. The branch's 9 new tests fail there too, as `docs/status.md` says.

The `GROUSY_REAL` checks and the runs with `GROUSY_TARGET` were not repeated.

## Checked, with no finding

- **`GenBinaryA`:** with the `eor` form left out, `x - v` goes to the code below it, which was there already: v is worked out first and goes in a temporary, so the order of calls and volatile reads is the one of the `eor` form. A parameter in A is read from its place in memory.
- **`-v`** where v needs code, and **the high byte of `w - ((h as u16) << 8)`:** `sbc` of a temporary, released after its use. The review before did not name these two; both are the same fault.
- **`WithoutOne`:** null where `MayBeDecimal`. Its three uses agree: `GenBinaryA`, `CarryClearAfter` (which has the same condition before it), and so `JoinParts`, which is never given a sum's 1 there. This fault, found by the coding session, showed with decimal digits only.
- **Programs without a `sed` of their own:** each change is behind `MayBeDecimal`, so their code is the same; no baseline moved.
- **Method lengths:** `GenA` is 119 lines, with its reason in `docs/status.md`.

## The earlier reviews' items

- **First review, finding 1; follow-up, finding 1 (must fix):** fixed, as the earlier reviews found.
- **Second follow-up, finding 1 (suggestion):** fixed, as the third follow-up found.
- **Third follow-up, findings 1 and 2 (suggestions): fixed.** Each program in them has a test against constants.
- **First review, finding 2 (suggestion):** with the spec session as question 261 (c). Not counted here.

## Provisional choices

- **Question 262** has a new part: 16-bit sums in decimal mode (`w += b as u16` steps the high byte with `inc`, and constants are added together as binary ones). That is so on `main` too, and follows the shapes of spec 11. It is cheap to change later. Not blocking.
- **Questions 260 and 261:** unchanged, not blocking.

## Done when

- [x] V2's programs measured again first (as `docs/status.md` reports).
- [x] Each shape of the list is in the listing tests.
- [x] Each shape gives the results of plain code, and in decimal mode those of the decimal `adc` and `sbc` for 8-bit sums (16-bit sums and indexes: question 262).
- [x] The conditions of "used where it is" have tests that fail without them.
- [x] The benchmark baseline and the skill's outputs are rewritten; this fix moved neither.
- [x] Functions of `examples/` and `validation/` that got longer have their reason in `docs/status.md`.
- [x] The validation programs give their known results in `dotnet test`. With `GROUSY_REAL=1`: as `docs/status.md` reports from before the decimal mode fixes, not repeated here. Those fixes change only programs with a `sed` of their own.
