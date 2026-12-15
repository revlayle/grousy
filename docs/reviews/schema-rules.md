# Review: The schema's conditional rules (`schema-rules`)

Branch `schema-rules` (`3b37d64`, `60e52b4`, `cd25991`), from `main` at `0ad37ac`. Decision 2026-12-15, "the schema states the format's rules" (question 234 (f)); spec 12.4.

Verdict: ready

`schema/project-1.json` now states the two conditional rules the roadmap names: a build's `target` and `main` are required unless the top gives them, and a NES build (its own target or the top's) requires `cartridge`. It also adds the reader's other rules that a schema can state: `builds` not empty, `variant` always wrong, the cartridge's board and one mirroring, the board's areas, and no cartridge, bank or CHR areas off the NES. `ProjectSchemaTests` checks 36 projects against both the schema and the compiler (a read and a compile of every build), ties the schema's board lists to `Platform`, and validates the repository's 16 project files. The test validator (`Harness/JsonSchema.cs`) throws on any keyword it does not know, so the schema cannot quietly use one the tests skip. The tests found that the compiler accepted a lone `\r` in a description, and the branch fixed that in the compiler (E0807). `dotnet test` on the branch: 12,627 compiler tests passed (19 skipped) and 51 CPU tests. `BenchmarkTests` and `SkillTests` are unchanged.

There is no must-fix item. The one suggestion is a case where the schema and the compiler still disagree. It is the same kind of case as the `\r` fix: the compiler is looser than the schema, not stricter.

## Findings

### 1. Suggestion: .NET's `$` lets a build name and a `$schema` address end in a line break

`src/Grousy.Compiler/Projects/Project.cs:128-132`. `BuildName()` is `^[A-Za-z0-9_-]+$` and `SchemaVersion()` is `project-(\d+)\.json$`. Without `RegexOptions.Multiline`, .NET's `$` also matches just before a final `\n`. The test validator works around this for the schema (`JsonSchema.Ecma`), but the compiler's own patterns do not. So:

- `{ "builds": { "a\n": { "target": "c64", "main": "main.grousy" } } }` gets no E0792. The build compiles, and then the write fails with a raw OS message: `Cannot write build\a⏎\main.prg: The filename, directory name, or volume label syntax is incorrect.` (checked with the branch's CLI on Windows). The schema rejects the name (`propertyNames`).
- `"$schema": "https://grousy.dev/schema/project-1.json\n"` passes the compiler's E0788 check, but the schema's `pattern` rejects it.

Fix: write `\z` instead of `$` in both patterns, or use `RegexOptions.ECMAScript`. Add the two cases to `ProjectSchemaTests.Rules` (E0792; E0788). Neither case is likely in a real file. The decision and this milestone's tests want the schema and the compiler to agree, though, and the build name today gives a confusing error instead of E0792.

## Provisional choices (question 235)

- (a) A cartridge on the C64 or Atari is rejected by the schema, as the compiler does (E0563): cheap to undo, since only `otherBuild` changes when those cartridges arrive.
- (b) The board lists are written into the schema: `The_schemas_boards_and_options_are_the_platforms` fails as soon as `Platform` changes, so P1 cannot drift from the schema without the tests catching it. Cheap to undo.
- (c) The schema states the rules on a board's areas, which the compiler checks at the compile: this follows from the decision ("every rule JSON Schema can express"). Not costly.
- (d) `variant` is `"not": {}`: one line. Not costly.
- (e) E0807 rejects a lone `\r`: the message is unchanged and the case is rare. Not costly.

None is costly to undo, so none becomes blocking.

## Checks made

- Read the whole schema diff against the reader (`Project.cs`, `MemoryMap.cs`, `MemoryLayout.BuildCartridge`), listing the reader's error codes one by one. The ones the schema does not state are those it cannot state: E0787, E0799, E0825, range contents (E0574, E0578, E0774-E0776), E0268, E0824. Duplicate options (`["vertical", "vertical"]`) are rejected by both (E0566, `maxItems`).
- Conditional logic: a build's own target overrides the top's in both directions (top `c64` with a build `nes` without a cartridge: E0798 and schema rejects; top `nes` with a build `c64`: no cartridge needed, and the schema's root rule applies only to builds without their own `target`). An unknown top target falls under `otherBuild` but is rejected anyway by the `target` enum.
- Validator: `additionalProperties` reads only its sibling `properties`, `if` without `else` is handled, `not` and `if` evaluate in a fresh error list, and `$ref` reads only `#/$defs/`. `TypeOf` counts `1.0` as `number`, not `integer` (JSON Schema counts it as an integer), but the schema uses no `integer` type.
- Spec 12.4 and the guide name only `$schema`; no prose describes the schema's old missing rules, so no document is out of date.

## Done when

- [x] The schema states with `if`/`then` that a build's `target` and `main` are required unless the top gives them (root `allOf`, tested: E0796 and E0797 cases, accepted and rejected).
- [x] A `cartridge` is required on a build whose target, its own or the top's, is `nes` (`nesBuild`, in both the build's and the root's `allOf`; tested with three accepted and three rejected cases).
- [x] The other rules the schema could state are listed and added (status, step 1-2), and the ones it cannot state are listed and left to the compiler.
- [x] `ProjectSchemaTests` checks, for each conditional rule, a project the schema accepts and one it rejects, and that the compiler agrees on each.
- [x] The schema rejects each case the compiler rejects for these rules, and accepts the repository's project files (16).
- [x] The suite passes.
