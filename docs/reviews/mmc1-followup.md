# Review: MMC1 follow-up, the first review's two suggestions

Branch `mmc1` at `69f792c`, with `main` at `01dc0d0` merged in. This review covers the changes since `64fc70c`, the
commit of the first review (`docs/reviews/mmc1.md`: ready, no must-fix items, two suggestions). Roadmap "MMC1"; spec
12.2. I did not review the rest of the branch again.

## Verdict

Verdict: ready

Both suggestions are done, and there are no new findings. In the compiler's code only one comment changed, and in
`nes.tern` only comments.

**One "done when" item is still not met: the guide's NES chapter does not cover the board.** It is for the spec
session, as in the first review. It does not stop the merge, but the milestone is not complete without it.

What I ran:

- **`dotnet test`** (the coding worktree): 11,996 compiler tests passed and 6 skipped.
- **With `TERN_TARGET` nes, atari and apple2, without the C64 tests:** 11,415 compiler tests passed and 4 skipped on
  each. The status says atari and apple2 were not run again after the changes; they pass too. The 50 CPU tests
  passed in the nes and atari runs, which I read; I did not read their result in the other two runs.
- **The new example test on the old example:** in a temporary worktree (now removed), I put back `caves.tern` from
  `64fc70c` and ran `NesMmc1Tests`. Only `The_caves_example_sets_its_ppu_addresses_away_from_the_nmi` failed: an
  address was set 2,776 cycles into the frame, and the limit is 2,000. The other 71 tests passed.
- **Mesen 2.1.1**, `caves.nes` built from the branch, for 1,201 frames: right held, A pressed five times, then left
  held. The script noted each entry to `nes.ppu_address`, and compared the map in the board's RAM with both
  nametables (30 rows of 64 cells).

  | | Result, for all six caves |
  |---|---|
  | First address, cycles after the NMI | 687 to 694 |
  | Second address, cycles after the NMI | 17,419 to 17,426 |
  | Cells that differ from the map | 0 (one check per cave; the sixth was after scrolling left) |

  The status measures to the first `$2006` write, 8 cycles after the entry (`bit` and `sty`), so its Mesen times
  (695 to 698, and 17,427 to 17,430) agree with these. I looked at three of the six screenshots (after scrolling
  right, the fifth cave, and after scrolling left) and saw no faults. The script did not compare the attributes.

Not run: the status's scratch program with 262 delays, its comparison of 126 builds (made before these changes), the
reset test in Mesen, the old example's fault in Mesen, a real cartridge, and other emulators.

## Findings

None.

## The first review's findings

The first review had no must-fix items.

### 1. Suggestion, done: the NMI between the two writes of a PPU address

- **The example:** `new_cave()` calls `nes.wait_frame()` just before `cavedraw.draw()`, after the bank switch. Both
  addresses are then set far from an NMI, whenever the generator finishes (Mesen's times above). The NMI can still
  come while `half()` writes its data. That is harmless here: rendering is off, and the handler's scroll writes do
  not change the address that `ppu.value` uses. `cavedraw.load()` runs before the NMI is turned on.
- **The test** gives nine caves different delays after the generator, in steps of an eighth of a frame, and checks
  when both addresses are set. It checks the timing that prevents the fault, not the fault itself, as the status
  says.
- **The comments and the skill** now say that turning rendering off is not enough. They give the two ways to do it
  (the NMI off, or `wait_frame()` just before), and say that the second needs the NMI on. They also cover a handler
  that sets the PPU address itself: the NMI must then stay off for the data too. I read them against the code of
  `ppu_address`, `ppu_copy`, `ppu_fill`, `set_palette` and `scroll`, and they match.
- **The other NES examples** do not need the change. `scroll.tern` calls `art.load()` before it turns the NMI on,
  and `hello.tern` does not turn it on.

### 2. Suggestion, done: question 199's text

The text now says that "fits" counts the alignment and the placing by page, and gives the case from the first
review. It also says when the compiler tries again without the placing by page. I read it against `PlaceRam` and the
retry in `TernCompiler.Build.cs`, and it matches them. Two tests record the behavior:

- **Seven indexed arrays of 200 bytes:** the test checks every address, with the last array at `$6000`. Without
  indexed reads, all seven are in the NES's RAM.
- **39 such arrays:** by page there is room for only 38, so they are placed one after another. The test checks the
  sum, the second array's address (`$02C8`, so not by page) and that no variables overlap.

## Provisional choices

The choices in questions 199 to 201 are the same as in the first review, and only 199's text changed. All three are
still cheap to undo, so none of them blocks.

## For the spec session

The status lists these. None of them stops the merge:

- The guide's NES chapter and the other places that need MMC1.
- Guide 9.2 and spec 10.1, which have the same gap as finding 1.
- The first review's "two small things": where the error is for a vector that names `mmc1.select`, and a NES program
  without `main`.

## Done when

- [x] **A program on `mmc1` with code in two banks and variables past `$0800` runs in the test emulator and in
  Mesen.** It is `caves.tern`. Its tests pass, and I ran the changed example in Mesen.
- [x] **Each error has its test.** The errors did not change after the first review, and their tests pass.
- [ ] **The guide's NES chapter covers the board.** Not done; it is for the spec session.
