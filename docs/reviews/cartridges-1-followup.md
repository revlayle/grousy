# Follow-up review: Cartridges 1, standard C64 and Atari cartridges (`cartridges-1`)

Branch `cartridges-1` at `259593a9`. It covers the one commit since the first review (`docs/reviews/cartridges-1.md`, at `f80b20c8`, verdict ready with five suggestions).

Verdict: ready

All five suggestions are fixed, each new error has a test, and the changes add no problem that this review found. There is no must-fix item and no new suggestion.

What was run, all on the branch, in Debug unless it says otherwise:

- `dotnet test`: 14,698 compiler tests passed, 23 skipped, none failed; 51 CPU tests passed.
- `GROUSY_REAL=1`, `ValidationTests+Cartridges`: 10 of 10 passed, in one run (VICE and Altirra).
- `GROUSY_BOARD=standard` with `Platform!=c64`, without the validation, skill and optimizer time tests:
  - `atari`: 13,639 passed, 30 failed.
  - `c64`, also without the benchmarks: 13,623 passed, 9 failed.
  - The counts of failures are those of the first review, in the tests that `docs/status.md` explains. This was "not run again" in the status.
- Release: the cartridge, NES, startup file, skill and benchmark tests, 231 passed.

Not run: the whole suite in Release and on the other targets (`docs/status.md` reports both), `GROUSY_PUBLISHED`, and the other programs' `GROUSY_REAL` checks.

## The first review's findings

1. **Fixed: `sprites.init()` in E1019's fix and in the skill.** The snippet is now a program that `SkillTests` compiles. Taken from the page, built and run in VICE, it shows its 12 sprites.
2. **Fixed: data partly in ROM and partly in RAM** is E1021, and E1022 for a region. Also tried: 20,000 bytes from `$6000`, two bytes at `$BFFF`, with and without a reserved range, and a region `$7000..=$9FFF` on the Atari. Data wholly in RAM (a region, and `$C000` in a reserved range) is still copied, and data in a region wholly in ROM stays there.
3. **Fixed: a range over the startup file's `data`** is E1020, at the range in `grousy.json`. A region over `$9FFC` on the Atari builds with an 8 KB image, and is E1020 when the program makes the image 16 KB.
4. **Fixed: the copied data's section has the data's names**, in the error and the listing.
5. **Fixed: the stale limitation is gone**, and the test's trait is with its other attributes.

## Findings

None.

## Checked, with no finding

- **The new hook, `OutputBuild.Allocated`,** runs before the checks of the plan and again on each new layout, so the startup data of the second ROM area comes back when the image grows. It does nothing on a board without `variables`, so the NES's boards are as before.
- **E1020 on other platforms:** it is given only when a range of the build overlaps the startup file's data; without such a range the error is E0106, as before.
- **The codes** are in the skill's `codes.md` and in `MessageStages`.

## Provisional choices (question 266)

Unchanged since the first review. None becomes blocking. The first review's remark stands: settle (a), the names in `platform.json`, before the next release.

## Done when

Every item of the first review's checklist is still met: the images and both examples on the real machines' emulators, the headers' tests, a test for each error (now with E1020 to E1022), the benchmarks unchanged, and `SkillTests`.

After the merge, for the spec session: the cartridge sections of guide chapters 6 and 7, the new fields in chapter 15, and question 266.
