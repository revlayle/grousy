# Second follow-up review: M28a, messages in parts, doc comments and `default target`

Branch `m28a-messages` at `a6b7b78`. This review covers the two commits since the follow-up review (`9952454`): a merge of `main`, which brings in only `docs/reviews/m28a-followup.md`, and `a6b7b78`, the fix for that review's one suggestion. Reviewed 2026-12-10.

Verdict: ready

The follow-up review had no must-fix items, and its one suggestion is fixed. `dotnet test` passes on the branch: 12,394 compiler tests passed, 19 skipped, and the 51 CPU tests passed. The commit changes only `SourceTexts.LineEnd`, two tests and status.md. No message text, code, benchmark or skill example changed.

## Findings

None.

`SourceTexts.LineEnd` (`src/Grousy.Compiler/Syntax/SourceTexts.cs:39`) now scans from the node's start to the line's end. It follows `"` and `'` strings and their `\` escapes, and stops at a `//` or `/*` outside a string. Checked by hand: the follow-up's failing case now gives `endColumn 25`, and so does a line that ends in `{ /* a */ // b`. The scan cannot start inside a string or a comment, because it starts at a node. A `'/'` character literal and a `/` division do not stop it. The tests cover the follow-up's case and a `/* */` case (`A_range_covers_what_is_wrong`), and a comment mark inside a string, an escaped quote and a string that is never closed (`A_line_ends_before_its_comment`). Status.md item 6 and question 220 describe the change.

## Earlier reviews

- `docs/reviews/m28a.md` (not ready): its must-fix item and both suggestions were fixed, as the follow-up review found. Nothing since has changed them.
- `docs/reviews/m28a-followup.md` (ready): **1, suggestion (a range over lines covers a comment at the end of the line): fixed** (`a6b7b78`).

## Provisional choices (status.md questions 218-222)

Unchanged, except that 220 now says a range over lines stops before a comment. None is blocking. 221 (`default target` in the examples) still waits for the developer, as the roadmap allows.

## Done-when checklist

- [x] Every message has its parts and a code.
- [x] Every error and warning test passes unchanged.
- [x] `--json` gives the range and the code, with tests, and the codes are listed in `codes.md` (where the guide shows the list is question 218).
- [x] Doc comments are kept and their tags checked, with a test for each warning.
- [x] The library uses them.
- [x] `--check` gives a build's errors and warnings and writes no files, with tests.
- [x] `default target` builds with and without `--target`. The examples wait for the developer to agree (question 221).
- [x] The benchmarks are unchanged, and `SkillTests` is unchanged since the follow-up review.
