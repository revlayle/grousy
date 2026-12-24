# Review: Release 0.4.5, follow-up (`release-0-4-5`)

Branch `release-0-4-5` at `e8641a08`, with `main` merged at `9c5c7bc7`. Scope: the fixes of the first review (`release-0-4-5.md`), which are the one commit `e8641a08`. The rest of the branch is as that review read it.

Verdict: ready

The must-fix is fixed, and wider than the review asked: it covers calls of functions that read the destination too. Nothing new was found.

## Findings

None.

## The first review's findings

1. **Must fix, a 16-bit result stored before a pointer that points at it is read: fixed.** `ReadsVar` (`CodeGen.cs`) counts a read through a pointer when the destination's address is taken or fixed, and a call when the called function, or one it calls, names the destination, or when a pointer can reach it. `PointerToDestinationTests` has the review's forms on a global, a local, a struct's field and a fixed address, ten forms with a function, and two listings of code that must stay the same.
2. **Suggestion, `w >>= 8` without a test: done.** `X >>= n` and `X <<= n`, `u16` and `i16`, are in `VolatileByteShiftTests` with the order of their reads.
3. **Suggestion, the order of two reads through run-time pointers: done.** It is a known limitation and question 256, which does not block.

## What was checked

- **Tests on the branch:** 13,580 compiler tests passed (20 skipped). With `GROUSY_TARGET=atari`, without the C64 and validation tests: 12,686 passed. Not run in this review: the Apple II and the NES as `GROUSY_TARGET`, and `GROUSY_REAL`.
- **Random statements against C#** (not in the repository): 46,800 on the branch, none wrong. The same generator with 15,600 statements finds 77 wrong in 0.4.1 and 119 in the compiler before the fix, so it does find the fault. The statements are `=`, `+=`, `-=`, `|=` and `^=` of `u16` expressions up to three operators deep. They read the destination by name, through `ptr u16`, `ptr u8`, a pointer to a struct and a constant pointer, and in plain, nested, `inline` and `asm` functions. The 13 kinds of destination are a global, a fixed address, a struct's field, elements of split and `linear` arrays and of an array of structs (constant and variable index), and memory behind a pointer.
- **By hand:** an `asm fn` that reads the destination with `lda t,x` or through a `jsr` to another function, and five `i16` forms. All right.
- **The cost of the fix:** only a destination that a pointer can reach gets other code. `t = (f() as u16) << 1`, with `t` at a fixed address or with its address taken, shifts in memory and not in A even when `f` does not read `t`: 1 or 2 bytes more. This is the safe choice, since the compiler does not follow what `f` reads through pointers. The benchmarks do not move.
- **Release notes and README:** the new paragraph on the error in 0.4.1 is right; its example gives 0 there.

## Done when

- [x] The tests pass
- [x] The validation programs give their known results
- [x] The version is 0.4.5 in every place that `EditorTests` and `ReleaseTests` check
- [x] The volatile shift, the `_fast` functions, the overlap error and the label format's error (first review)
- [x] Fit to release: the first review's finding 1

After the merge: the guide (chapters 3, 5 and 10) by the spec session, then the developer's tag. The README and the release notes give 2026-12-24 as the date.
