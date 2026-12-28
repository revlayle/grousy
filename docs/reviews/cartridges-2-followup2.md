# Second follow-up review: Cartridges 2, the two fixes after the merge

Branch `cartridges-2` at `52114b09`. `main` already has the branch up to `8863b1f3` (merge `450e0f4b`), so this review covers one commit: the tests on a CRLF checkout, and the text of E1042 (the suggestion of `docs/reviews/cartridges-2-followup.md`).

Verdict: ready

Both fixes are right and have tests. There are no must-fix items and no suggestions.

## What was run

- `dotnet test` in the coding worktree, where `BankedCartridgeTests.cs` has LF line endings: 14,858 compiler tests passed, 33 skipped (the opt-in checks).
- `dotnet test` in a new worktree of the same commit, checked out with CRLF as the main checkout is: 14,858 compiler tests passed, 33 skipped; 51 CPU tests passed.
- Programs of my own on `magicdesk`, with the branch's compiler: 127 modules in banks 1 to 127 with a program of 10,000 and of 2,000 bytes; the first with `m127` moved to bank 1; and the first with modules of 5,000 bytes.
- Not run: `GROUSY_REAL`, the Release build, `GROUSY_PUBLISHED`, `GROUSY_TARGET` and `GROUSY_BOARD`. The commit changes one error's text and tests, and no generated code or image.

## The fixes

1. **The tests on a CRLF checkout: fixed.** Both places now make the line endings `\n` before they look for text with `\n`. The whole suite passes with CRLF, not only this file.
2. **E1042's count and fix: fixed.** The earlier review's failing case now gives "The program needs 129 banks, and the board 'magicdesk' has at most 128. Make the program smaller, or put modules together in one bank". With `m127` in bank 1 it builds, in 128 banks. The second fix is left out with no module or one bank of modules, and where the modules' bytes need too many banks however they are placed. `codes.md` and `docs/status.md` agree with the code.

## Findings

None.

Noted, with no change asked for: the fix compares the modules' total bytes with the banks' room, not whether whole modules fit together. With 127 modules of 5,000 bytes, no two of which fit in one bank, the error still offers to put modules together. An exact answer would have to try the ways to pack them, which is not worth it for an error this rare; "Make the program smaller" still applies.

## Provisional choices (question 269)

The commit adds none; the first review's answer stands: none blocks.

## Done when

The first review's checklist stands (`docs/reviews/cartridges-2.md`). This commit touches two of its items:

- [x] Errors, each with a test: E1042's whole message is checked in six cases, and E1038's in one beside them
- [x] Benchmarks unchanged; `SkillTests` pass with E1042's new text in `codes.md`
