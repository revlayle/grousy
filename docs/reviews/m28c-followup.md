# Follow-up review: M28c, completion, the cheap version (`m28c-completion`)

Branch `m28c-completion` at `5d7b89a` (5 commits from `main` at `08d0bf9`, including the merge of `main` at `b223f5e`). Reviewed on 2026-12-12. The first review (`docs/reviews/m28c.md`) was ready with 3 suggestions; this round fixes them.

Verdict: ready

All three suggestions from the first review are fixed, and nothing new needs fixing. `dotnet test` in the coding worktree (`../6502-language-dev`, at `5d7b89a`): 12,444 compiler tests passed, 0 failed, 19 skipped; 51 CPU tests passed. There are no code generation or tool output changes, so benchmarks and `SkillTests` are unchanged.

## Earlier review's findings

1. **An unclosed string still got names: fixed.** `Navigator.Completion.cs` (`InCommentOrString`) now treats an `Error` token whose first character is `"` or `'` as a literal up to and including its end. That matches the lexer: on E0609/E0610 the `Error` token starts at the quote (`e.Pos`) and ends before the newline (`Lexer.cs:321-323`), so the cursor at the end of the unclosed line counts as inside the string, and a cursor on the next line does not. Two cases join the "offers nothing" theory (`"ab` at the end, `"a` inside), and the commit message says both fail without the fix.
2. **Tests for a pointer parameter, a struct `data` and an `asm fn` body: fixed.** `Completion_offers_fields_after_a_pointer_parameter_and_struct_data_and_nothing_in_an_asm_fn` checks `p.` (a `ptr Point` parameter) and `ORIGIN.` (a struct `data`) give `x`, `y`, and that two places inside an `asm fn`'s body give nothing.
3. **The timing in a commit message: fixed.** `5d7b89a`'s message gives the measurements on `hostiles.grousy` (570 lines): 10.5 ms the first time, 2.8 ms median, 3.0 ms after `video.`, 2.9 ms before any check.

## Findings

None.

## Other notes (no action)

- A string that is closed but holds an error, such as an unknown escape (`"a\q b"`, E0612) or a raw byte (E0611), still gets names after the error: the lexer starts that `Error` token at the escape, not at the quote, so the new check does not match. While typing, the string has usually no closing quote yet and the error is E0609, so this is rarer than finding 1 was and not worth a round.
- The notes of the first review still stand (positions from the checked version, names offered where a parameter or field is declared, `emit { }` not treated as `asm`, question 228(b)'s extras cheap to remove).

## Done when

- [x] Tests in C# for each case: names in scope, `module.`, `struct.field` after a simple name, a pointer, a pointer parameter, a struct `data` and a chain; the cases that offer nothing, `enemies[i].` and inside `asm` and an `asm fn` (plus a call, a non-struct field, a comment, a closed and an unclosed string, after `var`). `LspServerTests.Completion.cs`, 16 tests.
- [x] It answers within 100 ms on Galaxy Stars' largest module (`hostiles.grousy`, 570 lines): 2.8-10.5 ms, now in the commit message (`5d7b89a`).
- [ ] The guide's editor section covers it. This is the spec session's part (questions 226 and 228(a)), not the coding session's.
- [x] `dotnet test` passes; benchmarks and `SkillTests` unchanged; no build warnings.
