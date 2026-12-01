# Review: V1, Apple II controls and 50 Hz, the first review's suggestion

Branch `v1-apple2-controls` at `023f151`, with `main` at `289dab8` merged in. This review covers the changes since
`355f1da`, the commit of the first review (`docs/reviews/v1-apple2-controls.md`: ready, no must-fix items, one
suggestion). I did not review the rest of the branch again.

## Verdict

Verdict: ready

The suggestion is done, and there are no new findings. Only comments, `gaps.md` and `docs/status.md` changed, apart
from what the merge brought in.

What I ran, in the coding worktree except where noted:

- **`dotnet test`:** 12,034 compiler tests passed and 6 were skipped; 50 CPU tests passed. These are the counts that
  the status gives. I did not run the tests with `TERN_TARGET` set to another platform, or any emulator check. No
  code changed, and the first review ran both.
- **The builds:** I extracted smashy smashy at `355f1da` and at `023f151` into temporary folders (since removed), and
  built both for the C64, the Atari and the Apple II with the branch's compiler. The `.prg`, `.xex` and `.system`
  files and `attract.bin` are byte for byte the same, at 21,006, 22,095, 22,263 and 2,038 bytes. So are the Apple
  II's and the Atari's listings and `.lines` files, the Apple II's `.sym` file, and the C64's `.vs` labels. The
  Atari's build overwrote the C64's listing and `.lines` file, so I did not compare those two.

## Findings

None.

## What I checked

- **The suggestion:** the comments in `input.tern`, `title.tern` and `video.tern` no longer say "provisional". Each
  gives the decision's date, 2026-11-30, which matches `docs/decisions.md` for the controls and for questions 194
  and 197. Every changed line in those files is a comment. The long comment in `video.tern` was wrapped again
  without changing its words, and no line in the Apple II front end's `.tern` files is over 120 characters now.
- **`gaps.md`:** the workaround for question 197 also said "provisional", which the first review missed. It now says
  "kept", as in the decision. A search found no "provisional" left in `examples/`, the skill or the README in the
  repository's root.
- **The merge (`67d55ab`):** it brings in the Atari treasure colours decision, its roadmap item and the first review.
  `decisions.md`, `roadmap.md` and `docs/reviews/` are the same as on `main` at `289dab8`.
- **Earlier must-fix items:** there were none.
- **Provisional choices:** the branch has no new ones. Question 204 is still open and does not block, since it is
  only about the guide's text.
- **The status** describes these changes correctly. It says that it did not compare the C64's and the Atari's
  listings. I compared the Atari's, and nobody has compared the C64's.

## Done when

The only changes since the first review are to comments and documents, so its checklist still holds. I did not
check these items again, except that the suite, with its known results, passed and the builds are the same.

- [x] Fire is the buttons only, with its tests.
- [x] The 50 Hz change is built, with its tests.
- [x] The known results pass.
- [x] The AppleWin checks are done, as far as window messages allow.
- [x] The help page, the README and the skill match.
- [x] Gaps 6 and 7 are in `costs.md` and marked sorted in `gaps.md`.

## For the developer

These are still not done, as the first review said: Alt+Esc and play on a real keyboard, the joystick in AppleWin,
the sound, and any real machine. A 50 Hz II+ was not run. The IIgs was only simulated, and an accelerated IIe could
be taken for 50 Hz. None of this needs to hold up the merge.
