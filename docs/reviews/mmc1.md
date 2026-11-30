# Review: MMC1, a NES board with work RAM

Branch `mmc1` at `64fc70c`, against `main` at `b4a5dcd` (four commits). Roadmap "MMC1"; spec 12.2 (NES), 8.1, 8.4
and 8.5; decisions 2026-11-22 (question 188). This is the branch's first review.

## Verdict

Verdict: ready

There are no must-fix items and two suggestions. The board, the variables in two memories and the handler error
match the spec. The first suggestion is a rare race in the new example, and the second corrects the text of
question 199.

**One "done when" item is not met: the guide's NES chapter does not cover the board.** The guide belongs to the spec
session, so the coding session cannot do it. It does not stop the merge, but the milestone is not complete without it.

What I ran:

- **`dotnet test`** (the coding worktree): 11,993 compiler tests passed and 6 skipped. The 50 CPU tests passed.
- **With `TERN_TARGET=nes`, without the C64 tests:** 11,412 compiler tests passed and 4 skipped. I did not run them
  with `TERN_TARGET` atari or apple2.
- **Output compared with `main`'s compiler:** of the programs on `main` with a `main` directly in `examples/c64`,
  `atari`, `apple2` and `nes`, 25 have the same program file, listing and printed output. One more did not build with
  `main`'s compiler and was left out; I did not look into why. I did not repeat the status's comparison of 126 builds,
  which also covers `validation/`, the benchmarks and the other examples.
- **60 random programs** in `tern run`: 3 to 14 arrays each (plain, larger than 256, aligned, noinit, with initial
  values), some with a reserved range in the NES's RAM or an empty region in the board's. Each gave the sum worked
  out in Python. The sum leaves out the arrays larger than 256, which only change the layout. A program with 500
  arrays also gave the right sum, and compiled in about 0.3 s.
- **Mesen 2.1.1**, `caves.nes` built from the branch, for 720 frames: right held, then A, then left held. I looked at
  four screenshots: the first cave, after scrolling right, after A, and after scrolling left. All four show caves
  with no visible faults. This covers what the status says was not looked at in the final version. I did not run the
  status's reset test in Mesen again, or compare the first cave's hash with Mesen's again.
- **Mesen and `tern run`**, the race in finding 1.

Not checked: a real cartridge, other emulators, other power-on states in Mesen, and the labels in Mesen's debugger.
The scratch programs were outside the repository, and the temporary worktree is removed.

## Findings

### 1. suggestion: `caves.tern` draws with the NMI on, and its handler can break a PPU address

`examples/nes/caves.tern:33-41` (`new_cave`) and `:25-29` (`frame`).

`new_cave()` turns rendering off but leaves the NMI on. `cavedraw.draw()` calls `nes.ppu_address()` twice, and each
call writes `$2006` twice. The handler's `nes.scroll()` starts with `bit $2002`, which resets the latch that tells
the PPU which of the two writes comes next. If the NMI comes between the two writes, the low byte is taken as a new
high byte and the address is not set. The writes to `ppu.value` then go to the old address.

**Reproduced in a smaller program, not in `caves.tern`:** it has the same kind of handler, with rendering off. `main`
repeats this until frame 250:

```
nes.ppu_address($2000)
nes.ppu.value = 1
```

With no interrupt between the writes, only `$2000` can change. At the end, one byte of `$2001-$23FF` is not 0 in
Mesen. In `tern run`, the program reads back 200 bytes after `$2000`, and one is not 0.

**In `caves.tern`, worked out:** the chance is about 4 cycles in 29,781 for each address, if the NMI can come at any
point. It depends on when the generator finishes. The first address of a later cave matters most, since rendering has
changed the PPU's address by then: the left half of the map can go to the wrong place. For the second address, the
old address is already `$2400`, so the map is still drawn in the right place. It is rare, but the skill sends readers
to this example.

A fix: call `nes.wait_frame()` just before `cavedraw.draw()`. The first address is then set just after an NMI. The
second comes about 16,500 cycles later (estimated from the listing), well before the next one. This fix was not
built or run. Turning the NMI off while drawing also works, but it must be on again before the `wait_frame()` that
follows. A comment in the example should give the reason. The skill could also say that "rendering off" is not enough
while a handler that uses the PPU's latch can run.

For the spec session: guide chapter 9 ("with rendering off, as here, or inside vblank") has the same gap, from before
this branch. So does the comment in `nes.tern`, which is the coding session's.

### 2. suggestion: question 199 is wrong when indexed arrays are placed by page

`docs/status.md`, question 199; `src/Tern.Compiler/Backend/Allocator.cs:317` (`PlaceRam`).

The question says: "if everything outside zero page fits in `$0200–$07FF`, it all goes there". The spec session will
decide from that text, but the check includes the placing by page (F12) when there are indexed arrays. A program can
fit without it and still use the board's RAM. With `cartridge mmc1 vertical`:

```
var a: [u8; 200]        // and b to g, the same
var s: u8               // goes in zero page
fn main() { for i in 0..200 { s += a[i] + b[i] + c[i] + d[i] + e[i] + f[i] + g[i] } }
```

The seven arrays are 1,400 bytes, and `$0200-$07FF` has 1,536. `a` to `f` each get a page from `$0200` to `$0700`,
and `g` goes to `$6000`.

The code is reasonable. Both memories cost the same cycles, and placing by page keeps the indexed reads from crossing
one. If the layout by page does not fit in both memories, the compiler tries again without it. The question should
say that "fits" includes the alignment and, when it is used, the placing by page. A test of this case would record
the behavior.

## What I checked

By reading the code and the tests, except where it says I ran something.

- **Two memories.** `Assembler.StartIn` decides where a block fits for both the allocator and the assembler, so they
  agree. Initial values are copied to each block from its own table. All of the RAM is cleared first, so no block or
  region is cleared again. A fixed-address variable on a block in the board's RAM is an error that names the range
  (I ran this).
- **The startup code.** The PPU's NMI is off before the setup's writes. Control is `$0E` or `$0F`. The CHR and PRG
  registers are 0, so bit 4 leaves the RAM on. The code that clears the board's RAM relies on A and `$00` being 0,
  and they are. Its loop ends when X is `$80` (`stx` does not change the flags), and the pointer's bytes end as 0.
- **The reset stub.** It is the same in every bank, unused ones too. NMI and IRQ point to its `rti` in every bank
  but the fixed one, where the program can set them. Data on the stub is an error in the fixed bank, and a module
  cannot use the last 16 bytes of its bank.
- **`mmc1.select`** is the five writes. The error for handlers also comes through an interface implemented in a
  bank (`frame -> level_api.update -> level1.update -> helper.go -> mmc1.select`) and a `jmp mmc1.select` in an
  `asm fn` handler. I ran both; the tests have neither. The branch's tests cover plain calls, inline functions,
  parts, `jsr` in assembly, an `asm fn` in a vector, a handler nothing installs, and a module's IRQ handler.
- **`NesBus`:** the shift register, the PRG modes, the mirroring, the RAM's enable bits and the rule for two writes
  by one instruction. Each has a test, and the power-on state makes every run need the stub and the setup.
- **Errors:** the board's new errors have tests, and "Select", which the handlers' error needs, is in `FixVerbs`.
- **Code size:** I saw no new method over 100 lines.

**Two small things, not counted as findings:**

- A vector that names `mmc1.select` itself gives the error in the library's `mmc1.tern`, not at the vector's `data`
  line. The spec session can consider it with question 201, which puts the error at the handler's declaration.
- A NES program without `main` (a binary with `export`) is not stopped with an error. On `uxrom` it ends in an
  internal error ("Label rti is not defined"), with `main`'s compiler too, so the branch did not cause it. On `mmc1`
  it builds a `.nes` file whose reset goes to the jump table. The spec session should decide whether it is an error.

## Provisional choices

All three are cheap to undo, so none of them blocks.

- **199, which variables go in which memory:** the order is all in `PlaceRam`. See finding 2 for the question's text.
  Changing the order moves variables, but it does not change the language.
- **200, the last 16 bytes of every bank:** `BankTail`, the stub and the vectors written after it. Making the tail
  larger later would take bytes from modules that fill a bank; making it smaller would not.
- **201, which handlers the error covers:** one method (`CheckBankSelection`). A call through an address is not
  seen: a handler with `jmp (v)`, where `v` holds `addr(mmc1.select)`, builds with no error (I ran it), as the
  question says. Covering more cases later could give errors in programs that build now.

## Done when

- [x] **A program on `mmc1` with code in two banks and variables past `$0800` runs in the test emulator and in
  Mesen.** It is `caves.tern`, with the generator in bank 0, the graphics in bank 1 and 3,840 bytes of maps at
  `$6000`. Its test passes, and I ran it in Mesen. `Code_in_two_banks_and_variables_past_0800_run` is a second
  program, for the test emulator.
- [x] **Each error has its test.**
- [ ] **The guide's NES chapter covers the board.** Not done; it is for the spec session. The status lists the places
  in chapters 3, 9 and 10, the guide's README, and spec 10.1 and 12.2 (which still says "Planned").

The roadmap's scope is otherwise built: the `cartridge` line, the RAM, CHR RAM, the startup code, `nes/mmc1`, the
iNES 1.0 output, and the model in `tern run` and the test emulator (`NesBus`). What it leaves out (CHR banks,
mirroring set at run time, a battery and saves) was not added.
