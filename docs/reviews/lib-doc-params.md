# Review: The library's doc comments, parameters and results (`lib-doc-params`)

Reviewed at `a70545d` (3 commits on `main` at `fc05395`). Roadmap "The library's doc comments, parameters and results"; decision 2026-12-12, "every library function documents its parameters and its result"; `CLAUDE.md`'s rule for library doc comments.

## Verdict

Verdict: ready

Every public library function now has an `@param` for each named parameter and an `@returns` for its result. The test checks this on every module and every platform. Its counts before (475 tags in 196 functions: 363 `@param`, 112 `@returns`, the roadmap's figures) and after (0) are in `docs/status.md`. The hover test covers the four machines. I read every changed comment against its function's body: each `asm` routine's loops and ranges, what each `bool` result is true for, and the memory each routine writes. None of them is wrong in a way that would mislead a caller. Three ranges are stricter than the code needs, which is safe, and a few spots are untidy. These are suggestions. `dotnet test` on the branch passes: 12,493 compiler tests passed and 19 skipped (the hardware checks), with exit code 0. That matches `docs/status.md`.

## Findings

### 1. Suggestion: three ranges are one byte stricter than the code needs

- `src/lib/bcd.grousy` and `src/lib/nes/bcd.grousy`, `equal` and `is_zero`: "@param n ... 1 to 128". The loop is `dey` first and then `dey` / `bpl .loop` after each byte, so it ends when Y goes from 0 to $FF. With n = 129, Y starts at 128: that byte is compared, `dey` gives 127 (positive), and the loop goes on down to 0. So 129 works and 130 is the first value that fails (Y goes 129 to 128, negative, after one byte). `docs/status.md`'s reason ("whose loops end on `bpl`") gives 128.
- `bcd.digits` (both versions): "@param n ... 0 to 127". With n = 128, the last pass has k = 254 and writes `dst[254]` and `dst[255]`. The wrap of `k += 2` to 0 comes after the last write, so 128 works: 256 digits, which a `u8` index reaches exactly. `bcd.text`'s "1 to 127" is right, since `n << 1` is 0 for 128.

A stricter range is safe for callers, so this is not a must-fix. Either give the real limits (129, 128) or leave them as they are on purpose and say so in `docs/status.md`.

### 2. Suggestion: `bcd.text` says the same thing twice, on one long line

`src/lib/bcd.grousy` and `src/lib/nes/bcd.grousy`, `text`: the description still says "dst needs room for 2 * n digits, since the digits are written first and then moved up", and `@param dst` says "needs room for 2 * n digits". The two lines of the description were also joined into one line of about 170 characters. `docs/status.md` says that a sentence a tag now holds was moved out of the description. Here it was copied instead. Keep the reason ("since the digits are written first and then moved up") in one place and wrap the line as before.

### 3. Suggestion: `text.dec16z` and `dec8z` list `@param width` before `dst` and `value`

`src/lib/text.grousy`: the `@param width` that was already there comes first, and the new `dst` and `value` tags follow it. Every other function lists its tags in signature order. Move `width` last, after `value`.

### 4. Suggestion: `scroll.set_color_map`'s `m` reads as a colour, not an address

`src/lib/c64/scroll.grousy`: "@param m the color of the map's first cell; one byte per cell, as in the map". `m` is a pointer to the colours. "the colours, one byte per cell in the map's layout, from its first cell" says what is passed.

## Done when

- [x] The test's counts before and after are in `docs/status.md` (475 in 196 functions: 363 `@param` and 112 `@returns`, the roadmap's figures; then 0), and it passes on every library module. `MissingTags` builds each module for each platform, with a board's memory block on the NES. It reads every public `FunctionSymbol` and `ConstFnSymbol` and skips parameters with fixed values. It rejects empty text and text that is only the name, and it lists everything missing, sorted.
- [x] The hover test passes: `Hover_on_a_library_call_shows_its_parameters_and_result_on_each_machine` on c64, atari, apple2 and nes, covering an `asm fn` register parameter, a plain `fn` parameter and an `@returns`.
- [x] No doc comment warnings in a build of the library (`WarningTests.The_library_compiles_with_no_warnings` passes).
- [x] The review found no wrong or vague comment that misleads a caller. Checked against the code:
  - `bcd`'s wrap results (`sub` and `sub_byte` invert the borrow to true) and `less`'s `q - p - 1` carry.
  - `math.div8` and `div16` with a divisor of 0: quotient $FF / $FFFF, remainder the dividend.
  - `muls8`'s range, -16256 to 16384.
  - `atari.display_list`'s rows + 8 bytes and `row_bytes`'s 10, 20 or 40.
  - The vectors that `set_irq`, `set_nmi`, `set_dli`, `set_vbi` and `set_display_list` write.
  - `c64.get_cursor`'s row in `.lo`.
  - `apple2.tone`'s 0 meaning 256.
  - `nes.pad`'s strobe and `$4015,x`.
  - The 39- and 64-character name cuts in the Atari and Apple II `io`.
  - The decimal-mode notes on the C64 `bcd` routines, which the NES's routines rightly lack.
- [x] Benchmarks and `SkillTests` unchanged (only comments changed in `src/lib/`; both pass in the full run).
