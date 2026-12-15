# Review: The schema's format and hints (`schema-hints`)

Branch `schema-hints` at `9287d0b` (from `main` at `3621ce0`). Roadmap "The schema's format and hints"; decision 2026-12-15, "the schema states the format, platforms give hints"; spec 12.4 (`$schema`).

Verdict: ready

The schema now states only the format: the `target` enum is a string with a name pattern, `nesBuild`, `otherBuild` and the build's `allOf` are gone, `board`, `options` and `variant` are strings, `banks` and `chr` lose `maxProperties`, and the cartridge requires only `board`. The `examples` hints list every built-in target, board and mirroring, and a test ties them to `Platform.All`. Each platform case the roadmap names is accepted by the schema and rejected by the compiler with its code; each format case is rejected by both, or accepted by both. The schema's descriptions match spec 12.4's new text. `dotnet test` on the branch: 12,633 compiler tests passed (19 skipped), CPU tests passed, exit code 0. Nothing in the compiler changed, so code generation, benchmarks and the skill are untouched.

## Findings

1. **Suggestion.** `tests/Grousy.Compiler.Tests/Targets/ProjectSchemaTests.cs`, `Walk`: it skips every key named `description`, `title` or `examples`, wherever the key appears. The schema also has properties named `description` (the top's and the build's one-line description fields, under `properties`), so `Walk` never looks inside those two property schemas. If one of them gained a platform fact (for example `"description": { "enum": ["nes"] }`), `The_schemas_validation_names_no_target_board_or_option` would still pass. Fix: skip an annotation key only when its parent is a schema, not a `properties` object. For example, pass a flag that is true while walking the children of `properties`, `$defs` or `patternProperties`, and walk every key when it is set.

## Provisional choices (question 236)

- (a) The target name pattern `^[a-z][a-z0-9_-]*$`: cheap to change (one pattern and two test cases), and the compiler gives E0794 for any unknown name, so the pattern only decides which names an editor flags early. Not blocking.
- (b) A cartridge requires only `board`: this is what the decision and the roadmap list, and it matches the reader (E0805 for no board; E0727, the NES's mirroring rule, is a platform rule). Not a provisional choice in practice.
- (c) Hints on `$defs/target` and on `options`' `items`: right for editor completion of array elements, and the hint test checks both places. Not blocking.

## Done when

- [x] The schema validates no platform fact: no target, board or option name outside `description`/`title`/`examples` (`The_schemas_validation_names_no_target_board_or_option`, with the blind spot in finding 1); no NES `if`/`then`s; no counts on options, banks or CHR; `variant` is a string.
- [x] Its hints list every built-in target, board and option (`The_schemas_hints_list_every_target_board_and_option`, from `Platform.All`, its boards and `Board.Mirroring`).
- [x] The repository's project files still pass (`The_schema_accepts_the_repositorys_project_files`, `The_repositorys_project_files_use_only_the_schemas_fields`).
- [x] The suite passes.
- [x] Roadmap tests: a format case per rule, where schema and compiler agree (22); each platform case (a cartridge on the C64, none on the NES, an unknown board or option, banks on `nrom`, CHR on `mmc1`, two bank areas, `variant`) accepted by the schema and rejected by the compiler with its code (19); the old boards test replaced by the hints and no-names checks.
- [x] The tests' `JsonSchema` validator treats `examples` as an annotation; the keywords the schema no longer uses are removed, and an unknown keyword still throws.
