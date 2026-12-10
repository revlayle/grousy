# Follow-up review: M28a, messages in parts, doc comments and `default target`

Branch `m28a-messages` at `9952454`. This review covers the four commits since the first review (`b79ca88`). Reviewed 2026-12-10.

Verdict: ready

The first review's must-fix item is fixed, and so are both of its suggestions. `dotnet test` passes on the branch: 12,389 compiler tests passed, 19 skipped, and the 51 CPU tests passed (exit code 0). The fixes change only the test scan, `codes.md`, the tag ranges, the ranges of nodes that span lines, and status.md. No message text, benchmark or skill example changed. One new suggestion is below.

## Findings

### 1. Suggestion: an error at a node that spans lines also covers a comment at the end of its first line

`SourceTexts.LineEnd` (`src/Grousy.Compiler/Syntax/SourceTexts.cs:36`) runs to the end of the line and drops only the spaces at the end. A `//` comment that ends the line is included. Failing case:

```
var r: u8
fn helper(x: u8) -> u8 { // note
    x = 1
}
fn main() {
    r = helper(1)
}
```

`grousy --check --json` gives E0165 with `column 1, endColumn 33`. That range covers `// note`, where the expected end is column 25, after `{`. In an editor (M28b), the squiggle runs under the comment. Stop the range before a `//` that is outside a string, or put a declaration's errors on its name (question 220 already names that option for M28b). Not blocking.

## Earlier reviews

`docs/reviews/m28a.md` (not ready):

- **1, must fix (`E0707` and `E0324` missing from `codes.md`): fixed** (`976b1e9`). The scan now reads `Message.OfAssert(text, code)` calls, and `codes.md` has `E0324 | {the assert's text} (assert at {})` and `E0707 | {the assert's text}`. The new `The_scan_finds_every_code_in_the_source` test checks that every `"[EW]\d{4}"` literal in the compiler's source is one the scan finds. That test closes the gap for any future helper. `Each_code_names_one_kind_of_message` now reaches `SharedCodes["E0707"]`. Status.md says 768 codes and notes that `E0103` is not used. Checked by hand: the earlier failing case (`assert N < 2, "N is too big"`) gives `E0707`, and that code is in the list.
- **2, suggestion (a tag's warning covers only the `@`): fixed** (`010793f`). `DocTag.End` runs to the end of the tag's name, or to the end of the parameter that an `@param` names. `A_tags_warning_covers_the_tag` covers all six warnings, including an indented tag and an `@param` with two spaces before its name.
- **3, suggestion (a node over lines covers only its first word): fixed** (`05dc546`). The range now runs to the end of the node's first line, without the spaces at the end of the line. A `DiagnosticTests` case covers it, and status.md item 4 and question 220 describe what was built. The one remaining gap is finding 1 above.

## Provisional choices (status.md questions 218-222)

These are unchanged since the first review, and none is blocking. 218: the codes are listed in the skill's `codes.md`, which is now complete. 219 and 222 are cheap to change. 220's description now matches the code. 221 (`default target` in the examples) waits for the developer, as the roadmap allows.

## Done-when checklist

- [x] Every message has its parts and a code.
- [x] Every error and warning test passes unchanged.
- [x] `--json` gives the range and the code, with tests (`DiagnosticTests`), and the codes are in the guide's source list (`codes.md`, now complete; where the guide shows it is question 218).
- [x] Doc comments are kept and their tags checked, with a test for each warning.
- [x] The library uses them.
- [x] `--check` gives a build's errors and warnings and writes no files, with tests.
- [x] `default target` builds with and without `--target`. The examples wait for the developer to agree (question 221), as the roadmap allows.
- [x] Benchmarks are unchanged, and in `SkillTests` only the new `--json` fields changed.
