# Follow-up review: The schema's format and hints (`schema-hints`)

Branch `schema-hints` at `333837b`. Scope: the one suggestion of `docs/reviews/schema-hints.md` (`ProjectSchemaTests.Walk` skipped every key named like an annotation), done in `333837b` (status item 5). The earlier review's verdict was ready, with no must-fix items.

Verdict: ready

Suggestion 1 is fixed. `Walk` now takes a `names` flag that is true while walking the children of `properties`, `$defs` and `patternProperties`; there every key is walked, and elsewhere `description`, `title` and `examples` are still skipped as annotations. The flag expression `!names && key is "properties" or "$defs" or "patternProperties"` parses as `!names && (key is ...)`, so a field that is itself named `properties` is walked as a schema again, as it should be. Arrays reset the flag to false, which is right for `allOf` and `items` schemas. The new test `The_search_for_names_looks_inside_fields_named_like_annotations` plants `enum: ["nes"]` in the `description` field's schema and a `title` field with `const: "c64"`, and expects both paths; `Schema()` parses the file on each call, so the mutation does not reach the other tests. `dotnet test` on the branch: 12,634 compiler tests passed (19 skipped), CPU tests passed, exit code 0. Only the test file and `docs/status.md` changed.

## Findings

None.

## Earlier review

- Suggestion 1 (`Walk` never looks inside fields named `description`, `title` or `examples`): fixed, with a test that fails on the old `Walk`.

## Done when

- [x] The schema validates no platform fact (`The_schemas_validation_names_no_target_board_or_option`, now without the blind spot).
- [x] Its hints list every built-in target, board and option.
- [x] The repository's project files still pass.
- [x] The suite passes.
- [x] Roadmap tests: format cases, platform cases, hints and no-names checks.
- [x] The tests' `JsonSchema` validator treats `examples` as an annotation; an unknown keyword still throws.
