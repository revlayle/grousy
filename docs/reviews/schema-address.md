# Review: The schemas' address (`schema-address`)

Branch `schema-address` at `030222ef`, from `main` at `c926823b`. Scope: roadmap "The schemas' address"; decision 2026-12-23, "the schemas' address"; spec 12.4; guide 15.10 and 15.12.

Verdict: ready

Every roadmap item is done and no defect was found. The compiler's only change is the address in E0835's text, so code generation is not affected.

## What was checked

- **The address:** no file outside `docs/` names `grousy.dev/schema`. In the JSON files under `examples/`, `validation/`, `platforms/` and `labels/`, only the `$schema` line changed. On 2026-12-23 jsDelivr answered 200 with `application/json` for `project-1.json` and `platform-1.json`, and 404 for `labels-1.json`, which is not on `main` yet.
- **`schema/labels-1.json`** was compared with `LabelFormat.Read` by reading both: the same fields and types; the same placeholders in `line` and in `files`, with an unclosed `{` accepted as text by both; `extension` needed unless `files` has an entry. The one difference is the version in `$schema` (question 253). `LabelFormatTests` checks 21 formats against both, and the five built-in formats against the schema.
- **The VS Code extension:** built from a clean export of the branch (`npm ci`, `npm run compile`, then `vsce package` with the copied schema deleted first). The `.vsix` holds `extension/schema/project-1.json`, identical to the file in `schema/`, so `vscode:prepublish` makes the copy without help from `compile`. The release job's comparison is the same command.
- **Tests:** `dotnet test` on the branch: 13,073 compiler tests passed, 20 skipped, none failed; the CPU tests passed.
- **Not checked here:** completion inside VS Code. The branch's `docs/status.md` records that check, with the network off and with the domain trusted; this review did not repeat it. The release job's new line has not run on GitHub.

## Findings

None.

## Provisional choices

- **Question 253** (a label format's `$schema` version is not checked by the compiler, though guide 15.12 says an unknown version is an error): correctly not blocking. The gap was there before this branch, and adding the error later is a few lines. It becomes useful only with a `labels-2.json`.

## Done when

- [x] No file outside `docs/` names `grousy.dev/schema` (`No_file_outside_docs_names_the_old_address`, and a search of the whole tree).
- [x] A test fails when a `$schema` address in the repository names a file that `schema/` does not have (`Every_schema_address_names_a_file_in_schema`; `The_check_finds_a_wrong_address` checks the check).
- [x] In VS Code, a `grousy.json` without `$schema` gets completion with the network off, and one with the address gets it after the domain is trusted (the coding session's check; the package's contents confirmed here).

## After the merge

Push `main`, then check that `https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/labels-1.json` answers (up to 12 hours).
