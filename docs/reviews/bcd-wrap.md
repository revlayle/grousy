# Review: `bcd` returns the wrap (`bcd-wrap`)

Branch `bcd-wrap` at `d1c66ba`, from `main` at `3cf1f08`. Roadmap "`bcd` returns the wrap", decision 2026-12-12, spec 10.1.

Verdict: ready

The six functions return `-> bool using carry`, true when the counter wrapped, in both library versions. I traced every exit path by hand and each returns the right value. Tests on every target check the result against C# after every existing call and at the wrap points for 1-4 bytes. Galaxy Stars uses the result, and its score event fell from 213 to 125 cycles on the C64. `dotnet test` on the branch: 12,482 passed, 19 skipped, none failed. I found nothing that must be fixed and have no suggestions.

## What I checked

- **The C64/Atari/Apple II version (`src/lib/bcd.grousy`):** `add`, `add_byte` and `inc` end with the carry of their last `adc`, and only `sta`, `iny`, `dex`, `bne` and `cld` follow it, none of which changes C. `add_byte`'s early `beq .done` for one byte keeps the first `adc`'s carry. `sub`, `sub_byte` and `dec` invert C after `cld` with `rol a` / `eor #1` / `lsr a`: 4 bytes, 6 cycles, and A is free there. In decimal mode the carry is valid on the NMOS 6502 and on the 65C02 alike.
- **The NES version (`src/lib/nes/bcd.grousy`):**
  - `add`: the carry is the last `cmp #100`.
  - `sub`: the loop's C is "no borrow" (set on the `bcs .digits` path, cleared by `clc` after `adc #100`), inverted as on the C64.
  - `add_byte`: `bcc .done` returns false. `beq .done` after `dec wn` comes with C set, from `cmp #100` or from `cpx #99` / `bcs .loop`, so it returns true. Falling out of `cpx #99` returns false.
  - `sub_byte`: `.none: clc; rts` (both the early exit and the stop after a `cpx #0` that does not borrow) and `.wrapped: sec`.
  - `inc`: `cpx #99` with `bcc .done` returns false; running off the top byte returns C set.
  - `dec`: `cpx #0` always sets C, so `bne .none` → `clc`, and running off the top byte → `rts` with C set.
  - Every early exit returns false, as the roadmap asks.
- **Code shape:** `if bcd.add(...) { w = 1 }` and `if bcd.sub(...)` compile to `jsr bcd.add` / `bcc endif`, with no extra instructions (C64 listing).
- **Galaxy Stars' known results:** the C64 and Atari files are unchanged. The NES and Apple II files were rewritten because the demo starts 2 (NES) and 4 (Apple II) frames later. I checked the NES claim with a throwaway harness test (not committed, in temporary worktrees I have removed). It ran `main`'s and the branch's builds for 2,800 frames with no input and recorded each distinct state at every entry to `player.update`: score, time, galaxy, lives, stars left, camera, and sprite 0's x, y and frame. The branch's 589 states equal the first 589 of `main`'s 591, in order. The two extra states are `main`'s, because it starts 2 frames earlier. The rewritten NES file's differences match this: the camera is 80 → 78, and sprite 0 is at an earlier position in the same game state. I did not trace the Apple II. Its rewritten file differs only in the sprites, with the same score, time, galaxy, lives and stars left, and the coding session reports the same per-update check for it.
- **Provisional choice, question 230** (smashy smashy's `add_points` left comparing after the add, because `if bcd.add_byte(...)` moves the Apple II's `read_stick` loop across a page): not blocking, and cheap to undo, since leaving the code as it is keeps today's behavior. The fragility belongs to the game's timing loop, not to this milestone. The roadmap asked only that smashy smashy's score be "looked at", which it was.
- **Measurements:** the six functions' cycles on both columns are in `docs/status.md` for the spec session (C64 `sub` 88 → 94, `sub_byte` 82 → 88, `dec` 79 → 85; the adds unchanged). `BcdTests.Cycle_counts` pins them. The 1-2 cycle moves on unchanged NES code are attributed to page crossings in the test build, which is plausible since the code did not change.
- **Skill:** `language.md` says what the six functions return. The NES figures in `costs.md` and `nes.md` match `Cycle_counts`.

## Findings

None.

## Done when

- [x] The six functions return the wrap on all four machines (tests): `Changing_functions_return_whether_the_counter_wrapped`, a C# check of the carry added to every existing `BcdTests` call, and `A_program_tests_whether_an_add_wrapped`, all on every target.
- [x] Galaxy Stars' known results unchanged: C64 and Atari byte for byte; NES and Apple II rewritten only because of when the demo starts, with the same game per update (NES checked above).
- [x] The score event's new cycles in its README and `gaps.md`: C64 213 → 125 and NES 299-300 → 211-212 in the demo, `grousy bench` 207 → 119 and 294 → 205. The roadmap's "231 and 319" could not be reproduced, so the coding session measured before and after again the same way, which is the right comparison. `compare.py`: every frame the same, 4,697 → 4,691 cycles per play frame.
- [x] Benchmarks and `SkillTests`: neither moved (no benchmark uses `bcd`), so nothing to rewrite.
