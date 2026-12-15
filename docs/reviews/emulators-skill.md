# Review: The emulators skill

Branch `emulators-skill` (`5a82b0d`, `fb33e3c`), reviewed against the roadmap's "The emulators skill" and decision
2026-12-15, "an emulators skill".

## Verdict

Verdict: ready

The new skill (`.claude/skills/grousy-emulators/`) has `SKILL.md` and a page for each of the four emulators. Each
page covers how to find and start the emulator with the image and labels, the machine models, breakpoints and
watches by name, a screenshot and stop, what the machine needs beyond the image, and its pitfalls. The four
scripts were moved with `git mv`, no longer contain install paths, and find their program on `PATH` or take it as a
parameter. The `GROUSY_REAL` checks now run the scripts from the skill's folder. The `grousy` skill links to the
new pages and no longer names `tests/tools/` or `C:\` paths. `EmulatorSkillTests` checks this. The release
workflow and the plugin carry both skills.

`dotnet test` in `../6502-language-dev` on `fb33e3c` passed: 12,644 passed, 0 failed, 19 skipped (1 m 36 s).
`BenchmarkTests` and `SkillTests` are unchanged.

I checked these by hand from a scratch folder outside the repository (`C:\tmp\revemu`), with only the tools'
folders on `PATH`:

- `apple2-disk.ps1` on `examples/apple2/hello`: it found `cp2` and `ProDOS_2_4_3.po` through `PATH`, and the
  disk holds only `PRODOS` and `HELLO.SYSTEM`.
- `applewin-shot.ps1` with `6,9,12,15 -model apple2p -s0 languagecard`: four shots, and the program's screen is
  shown.
- `vice.md`'s screenshot command (`-silent -sounddev dummy -warp -autostartprgmode 1 ... -exitscreenshot`) on
  `border`: it wrote the shot on the first run, and VICE exited with code 1 as the page warns.
- Mesen's test runner on `caves.nes` and a copy named `caves (E).nes`: the copy's region is `Pal` (1,662,607 Hz),
  as `mesen.md` and `nes.md` say. `emu.getLabelAddress("main")` found `main` in the original and returned nil in
  the copy (suggestion 1).
- `altirra-shot.ps1`'s settings keys are where they sit in a real portable `Altirra.ini`:
  `ShownSetupWizard` under the root key, `Pause when inactive` in `Profiles\00000000`, and `Main window` under
  `Window Placement`.

## Findings

### 1. Suggestion: the 50 Hz copy of a NES image loses its labels

`.claude/skills/grousy-emulators/mesen.md` ("60 and 50 Hz") and `.claude/skills/grousy/nes.md` (line 30) say to
copy `game.nes` to `game (E).nes` for the 50 Hz check. Mesen looks for the label file under the image's own name,
so the copy loads no labels.

Failing case: `caves (E).nes` beside `caves.mlb`, run with `Mesen --testRunner "caves (E).nes"` and a script that
calls `emu.getLabelAddress("main")`. The call returns nil; with `caves.nes` it returns the address. A Lua check or
a debugger session that uses labels on the 50 Hz copy fails or shows bare addresses.

Fix: say to copy `game.mlb` to `game (E).mlb` as well, on both pages, or name the other way (choosing the region
in the settings) for runs that need labels.

### 2. Suggestion: where Mesen unpacks its libraries

`mesen.md` (Pitfalls) says Mesen "unpacks its native libraries into its settings folder on every start". In
portable mode the settings are `settings.json` beside the program, but the libraries still go into
`Documents\Mesen2` (`CLAUDE.md`'s Mesen paragraph says this about this machine). Write that the libraries go into
`Documents\Mesen2` (on Windows) even in portable mode, and that this folder holds no settings.

### Notes (no change asked of the coding session)

- `CLAUDE.md` (lines 59-63 and 95-98) still names `tests/tools/altirra-shot.ps1` and `tests/tools/mesen-shot.ps1`,
  which this branch deletes. The roadmap gives that trim to the spec session after the merge. Until then, a session
  that follows `CLAUDE.md` finds no script. The guide also still names `tests/tools/apple2-disk.ps1`
  (`01-getting-started.md` line 117, and `08-apple2.md` line 13). The proofreading pass covers them, but the trim
  of `CLAUDE.md` could fix them sooner.
- Question 237 (a)-(e): each provisional choice is cheap to undo, and none is costly enough to block. (d), the pages'
  claims for macOS and Linux, is not checked by anyone. The pages say these come from the emulators'
  documentation (the status says so too), which is honest. Check them when a Mac or Linux machine is at hand.
- `ValidationTests.Vice` still names `C:/Vice/bin/x64sc.exe`. That is test code, and question 237 (b) records it.

## Done when

- [x] `.claude/skills/grousy-emulators/` has `SKILL.md` and `vice.md`, `altirra.md`, `applewin.md`, `mesen.md`, with
  the items the roadmap lists: start with image and labels, models, labels in the debugger, screenshot and stop,
  what each machine needs, and pitfalls. On macOS and Linux the pages give notes only (question 237 d).
- [x] Scripts are in the skill's `scripts/`, moved from `tests/tools/`, PowerShell 7, with no install paths
  (found on `PATH` or given). The window captures say they are Windows-only and stop elsewhere.
- [x] The skill names no install path: it says to find the emulator on `PATH` or ask the user. A test checks for
  drive letters and `tests/` paths in both skills.
- [x] The `grousy` skill's `SKILL.md`, `atari.md`, `apple2.md` and `nes.md` (and `raster.md`) link to the new
  skill. The plugin's `skills` path takes both folders, and `release.yml` copies the new one and checks it in the
  try step.
- [x] The tests check that every page and script either skill names exists. The `GROUSY_REAL` checks call the
  scripts from the skill's folder.
- [x] An agent outside the repository can follow each page. The coding session checked this from an unpacked
  release folder for all four machines. I repeated it here for VICE, AppleWin with the disk script, and Mesen.
- [x] `GROUSY_REAL` checks pass: per the status, 235 of 236, and the one failure was VICE's known crash at start,
  which passed when run alone. VICE is not started through a moved script. I did not run these checks again in
  this review.
- [x] `SkillTests` unchanged.
- [x] The suite passes.
