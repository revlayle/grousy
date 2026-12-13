# Review: the library's doc comments, the rest (`lib-doc-comments`)

Branch `lib-doc-comments` at `b9fe637`, from `main` at `15bbc14`. Roadmap "The library's doc comments, the rest"; decisions 2026-12-12 ("the library's other doc comments", "question 223", "top-level order is free"); spec 2 (doc comments) and 2.2.

Verdict: ready

Top-level order is free: the parser reads the module header first, then imports, the memory block, the `default` lines and declarations in one loop, in any order. Every public library name has a `///` comment, and the library test checks them all. Hover shows the text on all four machines. `dotnet test` on the branch: 12,489 compiler tests passed, 19 skipped, none failed. `BenchmarkTests` and `SkillTests` pass unchanged, and no benchmark baseline is in the diff. I found nothing that must be fixed and have no suggestions.

## What I checked

- **Parser (`Parser.Declarations.cs`, `Parser.cs`):**
  - `ParseDeclaration` now parses `import` and the memory block wherever they stand. A second block is E0622 with the new text, and a block in a module is still E0263 from the checker; I checked both with the CLI. A `module` line after anything else is still E0621.
  - E0620 is no longer made, and no code is reused. `codes.md` drops it and has E0622's new text.
  - `FindImports` collects the top-level `import` lines (at a line start or after `;`, outside braces) before parsing. This lets code above an import parse `name.member` as a qualified name, which `Parser.Expressions.cs:271` needs. "Imported twice" moved to its own set (`_imported`), so collecting the imports early does not make every file's imports look doubled.
  - The module's `//!` comment is taken before the first token that is not an import, a memory block or a `default` line, or at the end of the file if there is none. This matches spec 2's wording.
- **Probes with the branch's CLI (rebuilt; the worktree's CLI build was older than the branch's last commit):**
  - `x = c64.vic.border` and `c64.BLACK` in `main` with `import c64` below: builds.
  - `default target c64` after `main` with `import c64` after it: builds with no `--target`.
  - `fn main() { x = 1 }; import c64` (an import after `;`): parsed as an import.
  - A constant declared after the memory block that uses it: builds. A second block after it: E0622 at its line.
  - `import c64` twice at the end of the file: E0618 at the second.
  - Two `default target` lines, one after `main`: the checker's error, at the second line.
  - A memory block in a module after a function: E0263.
- **Tests:** `ModuleTests` covers imports after functions and constants, `default` lines first with the memory block last (a C64 run, checking the region's address and the value written), a second block after a function, and a module header after a declaration. `DocCommentTests.Module_comments_may_follow_the_default_lines_and_the_memory_block` covers the module comment. The two removed error rows (E0620, and "var before the memory block") are now valid programs, as the decision says.
- **Library comments:** I read the C64, Atari, NES, Apple II, `wide` and `float` diffs. The register descriptions are correct, for example:
  - VIC-II `$D018`: screen in bits 4-7 in 1 KB steps, characters in bits 1-3 in 2 KB steps.
  - CIA `icr`: what a read and a write do. CIA 2 port A: the VIC bank, inverted.
  - SID `$D417`/`$D418`: the bit layouts, and voice 3 off in bit 7.
  - GTIA `sizep`: 0, 1, 3.
  - NES sprite y: the line above the sprite's top.
  - OAM DMA: 513 cycles.

  Groups now have one comment per name (colours, sprite positions, POKEY channels, buttons). Group headings became plain `//` lines, so spec 2's rule that a doc comment documents the declaration directly after it is kept. Trailing comments became `///` lines above their names.
- **`The_library_uses_doc_comments`:** checks public consts, globals (`data` tables included, since `data` is a `VarDecl` with `IsData`), encodings, structs and every field of a public struct, besides the functions and module comments.
- **`LspServerTests.Hover_shows_the_librarys_text_for_constants_variables_and_registers_on_each_machine`:** a constant, a variable and a register field on c64, atari and nes. On the Apple II the "register" is `apple2.kbd`, a variable, because that library has no register structs. That is a fair reading of the "done when" item.
- **Provisional choices:** none new. Question 230 is from `bcd-wrap` and not this branch's.
- **For the spec session (from `docs/status.md`):** guide 2 and guide 5 quote `Vic`, `U32`, `U24` and `F32` on one line, and the library now has one field per line. The meaning is the same, so the guide is still correct as it is.

## Findings

None.

## Done when

- [x] Programs with their top-level items in any order build as before (tests: `ModuleTests`, `DocCommentTests`; probes above).
- [x] The extended test passes on every library module (`The_library_uses_doc_comments`: consts, vars, `data`, encodings, structs, fields).
- [x] Hover shows the text for a constant, a variable and a register field on each of the four machines (`LspServerTests`; the Apple II's register is the variable `apple2.kbd`).
- [x] Benchmarks and `SkillTests` unchanged (both pass; only `codes.md` was rewritten, for E0620 and E0622's text, which was expected).
