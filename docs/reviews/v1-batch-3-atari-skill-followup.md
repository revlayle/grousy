# Follow-up review: V1 batch 3, smashy smashy on the Atari: the skill page's review fixes

Branch `v1-smashy-atari` at `2ec44d2`. This review checks the fixes for `v1-batch-3-atari-skill.md`. It covers the
commits since `30515c3`:

- `e82310e`: AUDC's bits, attract mode's time, the DLI wording, a check that each Altirra shot exists
- `62247a6`: DMA per ANTIC mode, 2 to F
- `f1b5347`: when the OS skips the deferred VBI, and how keys behave under the immediate VBI
- `5de6b50`: a fine-scroll example with its cost
- `06160de`: `altirra-shot.ps1` runs Altirra on a copy of its settings, with "Pause when inactive" off
- `2ec44d2`: the status

`3675d70` merges `main` in. The library change is in comments only, so the benchmarks do not move.

## Verdict

Verdict: ready

**Both must-fix items are fixed, and so are all six suggestions. The new numbers are consistent with ANTIC's fetch
rules. The Altirra check found its real cause and passes, under load too.**

- Must fix 1 (DMA per mode): fixed. Section 2 now has one table that covers modes 2 to F on PAL and NTSC.
- Must fix 2 (AUDC bit 4): fixed in the page and in the library's comment.
- `dotnet test` on the branch (the coding worktree): 11,880 passed and 4 skipped, plus 50 CPU tests, in 28 s. These
  are the status's numbers.
- `TERN_REAL=1` and `Smashy_smashy_shows_its_scoring_page_in_altirra`: passed twice, once on its own and once with
  the full suite running beside it. The temporary `.ini` file was removed both times, and `C:\Altirra\Altirra.ini`
  is unchanged.

This branch is still not the Atari batch's final review. The status's next steps remain: the move to
`examples/smashy-smashy/` with its README, and the cross-machine known result, which waits for the Apple II batch.

## Findings

### 1. Suggestion: mode 3's rows do not reach line 223

`.claude/skills/tern/atari.md`, section 2. The table's lead-in says "24 blank lines, then rows down to line 223". For
mode 3 the table gives 19 rows of 10 lines. Those rows end at line 213, not 223.

The figure fits 19 rows:

- 40 × 190 font bytes + 40 × 19 codes = 8,360 fetches.
- The table gives 31,740 − 23,510 = 8,230 cycles.
- 20 rows would mean 8,800 fetches.

So the measurement looks right, but the lead-in does not describe it. One way to fix it is to add "(mode 3: 19 rows,
to line 213)" to the lead-in. Another is to measure 20 rows, which do end at line 223.

### 2. Suggestion: `fine`'s comment reads as an alias

`atari.md` section 6, `scroll.tern`: `var fine: u8 = 3  // atari.antic.hscrol`. `hscrol` has no shadow and cannot be
read back. The comment means that `fine` keeps the value last written to `hscrol`, but it reads as if `fine` were
placed at that register. Say what it does, for example "the value written to `atari.antic.hscrol` (it cannot be read
back)".

## Earlier review's findings, checked

| Finding | State |
|---|---|
| 1, must fix: DMA per mode | **fixed.** My figures from the fetch rules agree with every row to within about 200 cycles. The extra is the display list's own bytes and second LMS. Character modes fetch 1 byte per column on every line, plus the codes once a row: mode 6 is 20 × 192 + 20 × 24 = 4,320 against the table's 4,340, mode 7 is 4,080 against 4,100. Bitmap modes fetch a row once: mode 8 is 240 against 270, A is 960 against 1,020, D is 3,840 against 3,940, E and F are 7,680 against 7,870. The OS mode numbers are right, including the XL's 12-15. The prose is right too: mode D leaves 3,930 cycles more than mode E, and mode E or F costs less than mode 4 |
| 2, must fix: AUDC bit 4 | **fixed.** Distortion is bits 5-7, bit 4 is volume-only mode, `$A0` is a pure tone, and `$10` plus a level plays samples. `atari.tern:50` agrees |
| 3: the deferred VBI is also skipped when the I flag is set | done. Section 7 and `set_vbi`'s comment give both conditions, `CRITIC` and the I flag in the pushed P byte. The new paragraph "A frame the OS skips" names `rows.tern` and `chain.tern` and gives both remedies. The check against AltirraOS's code (`$E71D`) is recorded in the status |
| 4: keys under the immediate VBI | done. The page and `set_vbi_immediate`'s comment now say the same thing. The behavior follows from the keyboard IRQ: a repeated key is ignored while `KEYDEL` is not 0, and only stage 2 counts `KEYDEL` down. So the same key is ignored and a different key is accepted, as written. The fallback is right: `skstat` bit 2 is 0 while a key is held, and the library has `pokey_in.kbcode` and `skstat`. The status says plainly that this was not driven with real key presses |
| 5: attract mode's time | fixed. 128 × 256 = 32,768 frames, which is 9.1 minutes at 59.9 Hz and 10.9 minutes at 50 Hz |
| 6: no fine-scroll example | done. `scroll_step()` decrements `hscrol` and, when it wraps from 0 to 3, moves the rows one column. The net move is 1 color clock to the left a frame, which is correct for ANTIC: a larger `hscrol` shifts the row right. The bench figures agree: 250 calls of `scroll_to` (200 plus 200 / 4), and (3 × 24 + 558) / 4 = 157.5, against 31,500 / 200. `SkillTests` checks both console blocks. The advice to change both in the VBI is right, because `hscrol` has no shadow |
| 7: DLI wording | fixed, as suggested |
| 8: a missing shot's failure | fixed. `RunAltirra` checks each `<name>-<s>.png` and names the missing one |
| found while checking 8: frozen shots | fixed, and the cause is convincing. `Altirra.ini` line 136 is `"Pause when inactive" = 1`, and the script's pattern matches that line exactly. The file is ASCII, so `Set-Content`'s UTF-8 copy is the same bytes. `/portablealt:` keeps the copy per run, and the script deletes it after the run. Passed under load (above). `CLAUDE.md`'s note that several Altirra copies conflict over the `.ini` no longer applies to the script. That file belongs to the spec session, and the status says so |

## Checklist (roadmap V1, the Atari batch)

| Item | State |
|---|---|
| C64 port split with platform folders; C64 known result kept | done (earlier reviews) |
| 7 moving objects on 4 players, measured choice | done: player-missile graphics, 8 objects on 5 slots |
| The shake through `VSCROL` | done |
| POKEY for sound | done: heard by the developer (2026-11-29), now recorded in the status |
| Frame time (questions 190-191) | done |
| Optional follow-ups (chained DLIs, values before `WSYNC`, ...) | not done, recorded as optional (allowed) |
| The map rebuild's budget from `VCOUNT` (question 189) | done |
| Known result in the test suite's emulator | done (`atari-frame-2500.txt`) |
| Altirra screenshot with `TERN_REAL=1` | done: passed twice in this review, once under load |
| Cross-machine known result | not yet: waits for the Apple II batch (status) |
| Skill: Atari pages as full as the C64's: display lists, DMA per mode, DLIs, player-missile graphics, scrolling, POKEY, the VBIs, PAL and NTSC, each measured | done: DMA per mode for modes 2-F, AUDC corrected, fine scrolling with its cost (two small wording suggestions) |
| Report back what is wrong in guide 7.8 | done: question 192 (non-blocking, for the spec session) |
| Gaps logged in `gaps.md` | done |
| Move to `examples/smashy-smashy/` with README | not yet: the status's next step |
