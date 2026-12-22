# Review: Benchmark comparison as a dated snapshot

Branch `benchmark-snapshot` at `8965b20e`, against `main` at `963ab5d5`. Reviewed 2026-12-22.

Verdict: ready

The report has everything the roadmap and the decision of 2026-12-17 ask for, it can be reproduced, and the `jmp ($10FF)` test passes. Only tests, the report and the status files changed; the compiler did not.

## Findings

None.

## What was checked

- **Tests:** `dotnet test` on the branch: 13,052 compiler tests passed and 20 skipped, 51 CPU tests passed, none failed.
- **The report, generated again** in a temporary worktree with `GROUSY_COMPARE=1`, `ComparisonTests` only: the one difference from the committed `comparison.md` is the Grousy commit (`8965b20e` for `0f599c5a`), as expected, since the report was committed after the commit it names. No number differs. `VariantTests` and `LibraryGapTests`, which `GROUSY_COMPARE=1` also turns on, were not run with it; `docs/status.md` says why their reports were left as they were.
- **Versions:** each one in the table is what the tool prints when run by hand (64tass 1.60.3243, Prog8 12.0-SNAPSHOT `0cd8c4f8`, cc65 2.19 `52727a5`, clang 24.0.0git `a40207a371b6`).
- **Uncommitted changes:** with a line added to `src/Grousy.Compiler/Platform.cs`, the report says "commit 8965b20e with uncommitted changes". A changed `comparison.md` does not count, as intended.
- **A version that cannot be read** (`CL65=whoami`) fails the run with a message that names the tool and its output, and leaves the old report in place.
- **Options:** the commands and the report use the same arrays. Prog8's two source options are text in the report, and all nine `.p8` files have them. `mos-c64-clang` is `mos-clang --config mos-c64.cfg`, which is what the test runs; the report leaves out only `-w` (no warnings) and output paths.
- **The facts in "What these numbers are":** the assembly's date is that of `1cd7ba28` (2026-11-02), and M17 and M18 are the analysis and its fixes in the roadmap archive.
- **The README's figure:** 963 against 947 bytes and 341,619 against 324,419 cycles are still about 2% and 5%.
- **`jmp ($10FF)`:** no warning, `6C FF 10`. The new test also passes with `GROUSY_TARGET` set to `atari`, `apple2` and `nes`.
- **Provisional choices:** the branch marks none. Question 251 is removed from `docs/status.md`, as it is settled.

## Notes

- The other compilers are the versions installed on this machine; the branch did not look for newer ones, and says so. The milestone does not ask for it: updating them is a step before each minor release (`docs/workflow.md`, "Releases").
- Outside the branch, for a later milestone: `AsmTests.Jump_vectors_never_start_at_the_end_of_a_page` fails with `GROUSY_TARGET=atari`, on `main` too ("Zero page is full: '@ zp' variables need 142 bytes, 128 are free"). Its `zp1` of 142 bytes does not fit the Atari, so the test needs a smaller array there or the `c64` trait. The default suite does not show it. The rest of the suite was not run on the other targets.

## Done when

- [x] `GROUSY_COMPARE=1 dotnet test` writes the report with the header (date, each tool's version and options, the Grousy commit), the neutral line, and the section "What these numbers are" before "How the numbers are taken"
- [x] The refreshed `comparison.md` is committed
- [x] The `jmp ($10FF)` test passes
