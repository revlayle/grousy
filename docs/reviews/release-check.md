# Review: Release check

Branch `release-check` (`abb663a`..`d36a6e2`, from `main` at `26f8963`). Roadmap section "Release check" (decision 2026-12-08).

Verdict: not ready

One stale text the milestone names is still there: smashy smashy's README still calls its Apple II front end "in progress" in the section on the source folders. It is a one-word fix. Everything else is done: `status.md` is up to date, `raster.md` has the right timing, the example build test works as the roadmap describes, the Altirra shot script is fixed, and on the branch the suite passes (12,325 passed and 18 skipped, the 17 `TERN_REAL` checks and `TERN_COMPARE`). No code in `src/` changed, so the benchmarks and `SkillTests` stay as they were.

## Findings

### 1. must fix: smashy smashy's README still says the Apple II version is "in progress"

`examples/smashy-smashy/README.md:96`: `- **`src/apple2/`** (in progress): hi-res graphics, ...`. The branch fixed the first paragraph and the "How to run" entry (line 39), but missed the description of the source folders. The roadmap item says: "Smashy smashy's README calls its Apple II version 'in progress'; it is merged and tested." Fix: remove "(in progress)" from line 96, as the branch did on line 39. (`gaps.md:278`'s "(in progress, 2026-11-23)" is a dated journal heading about the Atari sprites, not the Apple II, and can stay.)

## Checked, no finding

- **`ExampleBuildTests`:** it writes the main file, its overlays and its API module the same way `Cli.Commands.cs:26-42` does (`HaltAddress < 0` chooses the binary extension, overlays go next to the main file, `ApiModuleName.tern`). Builds run in passes until none succeeds, so a plug-in that needs `game_api.tern`, or a host that needs `player.prg`, is built after its dependency. The check that every `.tern` file was read uses `CompileResult.SourceFiles`, which comes from `program.Modules` and so includes platform-folder replacements. No committed `.tern` file starts with "written by the Tern compiler", so leaving generated modules out of the copy drops nothing that is committed. Outputs with no `.tern` file of the same name (`greet.bin`, `greet.xex`) are still copied, but the builds overwrite them and no build reads them. It runs in 4 s on its own and passed.
- **`altirra-shot.ps1`:** the placement bytes are left 186, top 249, right 1626, bottom 1002, not maximized, 96 dpi: a 1440 x 753 window, which gives a 1424 x 694 client area as in the expected shots. The developer's `.ini` is not changed. If the `.ini` has no `"Main window"` line, nothing is replaced and Altirra uses its default, which is acceptable.
- **`raster.md`:** "nearly three lines (182 cycles from the start of the interrupt's line)" matches spec 10.1 ("nearly three raster lines", return on cycle 56 of N + 2: 2 × 63 + 56 = 182) and guide chapter 6, line 192.
- **`status.md`:** questions 176, 208 and 212-214 are removed, and each is settled in `decisions.md` (2026-12-02 for 176 and 208, 2026-12-08 for 212-214). The provisional choice about the generator's `sed` warning, which was removed, was settled on 2026-12-02 (question 208's decision). The current milestone and next step are correct.
- **Smashy's expected Altirra SCORING shot:** it is rewritten for the treasure colours of decision 2026-12-02. This review did not run it in Altirra; the coding session reports that all 17 `TERN_REAL` checks pass.

## Done when

- [x] `docs/status.md` up to date (questions 176, 208 and 212-214 removed; milestone and next step corrected): done.
- [ ] Stale texts fixed: `raster.md` done; smashy smashy's README only partly fixed (finding 1).
- [x] A test that builds every example for its platforms, with overlays, plug-ins and binaries, and modules through their main files: `Programs/ExampleBuildTests.cs`.
- [x] The last check on the branch: the C64 suite passes (verified here); `TERN_TARGET` atari, apple2 and nes, and `TERN_REAL` in VICE, Altirra, AppleWin and Mesen, pass according to `status.md` (not run again here); benchmarks and `SkillTests` unchanged.
- [ ] Merged, with the suite and the `TERN_REAL` checks passing on `main`: after the merge.
