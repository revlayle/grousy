# Follow-up review: Cartridges 2, the fixes of the first review's suggestions

Branch `cartridges-2` at `8863b1f3`, against the first review's `e08ef9b2` (`docs/reviews/cartridges-2.md`: ready, three suggestions). The compiler's changes are in one commit, `855daf6e`.

Verdict: ready

The three suggestions are fixed, with tests, and the first review had no must-fix items. One small suggestion is new, about the text of E1042.

## What was run

- `dotnet test` on the branch: 14,855 compiler tests passed, 33 skipped (the opt-in checks); 51 CPU tests passed.
- Programs of my own on `magicdesk`, with the branch's compiler: 127 modules in 127 banks with a program of two banks; the same with two modules in one bank; one module in bank 127. Also a variable at `$8001` on `standard`.
- Not run: `GROUSY_REAL`, the Release build, `GROUSY_PUBLISHED`, `GROUSY_TARGET` and `GROUSY_BOARD`. The fixes change two error checks and no generated code or image; the first review ran the VICE and Altirra checks.

## The first review's suggestions

1. **E1038 without a bank number: fixed.** A program that lower bank numbers cannot help is E1042; E1038 stays where they can. The count is right with no module, with modules that leave banks empty, and when the program fits in bank 0 (`RamCartridgeBuild.File`). Four cases test it, with the whole message.
2. **E0108 for a variable under a bank: fixed.** It is left out for every board with `variables`, so the size of the module no longer matters. This hides no real overlay, since a cartridge build refuses `"overlays"`. `standard` still gives E1013 for `$8001`.
3. **The two tests: fixed.** `The_compiler_places_no_variable_under_the_bank_area` fills the RAM and checks each address, then expects E1037. The vector test has the `data` table and the variable's initial value, on both boards.

## Findings

1. **Suggestion: E1042 says "at least" for a number that is not the least.** `src/Grousy.Compiler/Output/RamCartridgeBuild.cs:122`: `fewest` counts one bank for each bank that has a module now, but modules can share a bank. Failing case: on `magicdesk`, modules `m1` to `m127` of 2 bytes each in banks 1 to 127, and a program of 10,000 bytes. The error is "The program needs at least 129 banks, and the board 'magicdesk' has at most 128. Make the program smaller". With `m127` moved to bank 1 and nothing made smaller, the program builds in 128 banks. When more than one bank has a module, the fix could be "Make the program smaller, or put modules together in one bank", and the text "needs {n} banks" without "at least". It is rare: a built-in board needs modules in nearly all of its banks. `docs/status.md`, "The review's suggestions", item 1, says "wherever its modules are", which has the same mistake.

## Provisional choices (question 269)

As in the first review: none blocks, and the fixes add none.

## Done when

The first review's checklist stands; the fixes touch none of its items but the errors:

- [x] Both boards, their modules, startup files and images
- [x] Variables under the bank area allowed, now by one rule for every board with banks in a machine with RAM
- [x] Errors, each with a test, E1042 included; it is in the skill's `codes.md`
- [x] Benchmarks and `SkillTests` pass
- [x] Both examples in VICE and Altirra (the first review's run)
