# Review: Cartridges 2, `magicdesk` and `atarimax`

Branch `cartridges-2` at `e08ef9b2`, against `main` at `54883681`.

Verdict: ready

Both boards do what spec 12.2 and the decisions of 2026-12-13 and 2026-12-27 say, and every item of the roadmap entry is met. There are no must-fix items. The three suggestions are about messages and checks that only a board of another package reaches, and about two tests.

## What was run

- `dotnet test` on the branch: 14,843 compiler tests passed, 33 skipped (the opt-in checks); 51 CPU tests passed.
- `GROUSY_REAL` on `ValidationTests+Cartridges`: all 32 passed, 24 in VICE and 8 in Altirra (the 800 with 48 KB, PAL, and the 800XL, NTSC, with AltirraOS).
- Programs of my own on both boards, with their listings, reports and `grousy run`: two modules in banks; a second program area at `$C000`; a variable at `$8000`; a program without banks; an interrupt handler in a bank, used through a `data` table and through a variable's initial value (both E1036); a bank that switches itself away; and two boards of a package of my own.
- Not run: Release build, `GROUSY_PUBLISHED`, `GROUSY_TARGET` and `GROUSY_BOARD` (the status file gives their results).

## Findings

1. **Suggestion: E1038 has no bank number when no module is in a bank.** `src/Grousy.Compiler/Output/RamCartridgeBuild.cs`, `File`: `banks.Max(m => m.Bank)` is null for an empty list. Failing case: a package's board with `"program": [ "$0801..=$7FFF" ]` and `"banks": { "area": "$8000..=$9FFF", "max": 2 }`, and a program with 25,000 bytes of `data` and no banked module. The error is "The program goes on in the banks above the highest module's, which is bank , and needs 4 banks; the board 'tiny' has at most 2. Use lower bank numbers for the modules". The fix does not apply either: there are no modules to move. The built-in boards cannot reach it, since their 128 banks hold any program that fits in RAM.

2. **Suggestion: on a board with fixed ROM and banks, a variable under the bank area is allowed only where no bank has bytes.** `src/Grousy.Compiler/GrousyCompiler.cs:416` skips E0108 for `RunsFromRam` boards only, while `CartridgeBuild.CheckVariables` now leaves the windows out for every board with banks. Failing case: a package's board with `rom` at `$A000-$BFFF` and a window at `$8000-$9FFF`, a module of 9 bytes in bank 1, and `var u: u8 @ $8001`: "'u' at $8001 overlaps the overlay levels[1] at $8000-$8008, which is loaded there". At `$8100` the same variable builds (`A_board_with_fixed_rom_and_banks_runs_on_the_core_machine`). So whether it builds depends on how large the module is, and the message calls the bank an overlay. The decision is about the two built-in boards, which are right. Use one rule for all boards with banks on a machine with RAM there, or correct `docs/status.md`, item 5, which says that E0108 leaves the windows out.

3. **Suggestion: two tests check less than they say.** Both are in `tests/Grousy.Compiler.Tests/Targets/BankedCartridgeTests.cs`.
   - `A_variable_may_be_under_the_bank_area` ends with `Assert.NotEqual(0, Error(...).Parts.Code!.Length)`, which any error passes. It stands for "the compiler places none there by itself". Give the code expected, or check that variables that nearly fill the RAM stay below the window.
   - `A_vector_may_not_point_into_the_bank_area` says "and in a table" in its comment, and has no such case. The compiler does find it (`data H: [u16; 1] = [addr(m.tick)]`, read in main); add the case, and one for a variable's initial value.

## What was checked and is right

- **The copy.** The list of moves settles, since its room only grows and the layout depends on that room alone. Whole pages, the bytes after them, pieces that end at a bank's end, and several program areas are copied to the right places. The copier uses relative branches only, and its 69 and 67 bytes stay well below the stack. On the C64 the KERNAL's interrupt runs during the copy, and every bank has the header that RESTORE needs.
- **The images.** Type 19 with a CHIP packet for each bank and a power of two of banks; `.car` type 75, always 128 banks. The header or the stub is the same in every bank.
- **Code shapes.** `magicdesk.select` is one `sta $DE00`, `atarimax.select` one `sta $D500,x`, and `rom_on` and `rom_off` are 5 cycles each, all in line.
- **`grousy run`** shows the selected bank and keeps the banks apart in the profile. The skill says that it models neither `$01` nor the RAM under the banks.
- **The changes to shared code** (`CartridgeBuild`, `RomBus`, the `crt` writer, `Board.WindowOf`) leave the older boards' tests and all benchmarks as they were.

## Provisional choices (question 269)

None blocks. The names in (a) and (b), `program`, `eachBank.first`, `banks.min` and `build.moves`, are used by the two packages, the schema and the skill only, so a rename stays cheap until a release documents them for other packages. (g) needs the spec session's answer for spec 12.2: a variable under an AtariMax bank cannot be read or written while the cartridge is on. As built it follows the decision, and the skill states the limit.

(e) is confirmed: `c64.set_kernal_irq_fast(addr(m.plain))` with `m` in a bank builds with no message.

## Done when

- [x] `magicdesk`: type 19, 8 KB bank area, up to 128 banks, a power of two, 9 header bytes in every bank, `select`, `rom_on`, `rom_off`
- [x] `atarimax`: the 1 MB type that starts in bank 0 (75), 128 banks always, stub and header in the last 16 bytes of every bank, `select`
- [x] Variables under the bank area allowed on both boards; the RAM under an AtariMax bank checked in Altirra and reported (question 269 (g))
- [x] Comments of `scroll.start()` and `sprites.start()`
- [x] Errors, each with a test: bank 0 (E1030), a module past its bank's room (E0010), `data` on the header or the stub (E1032, E0114), the wrong board's module (E0720), a vector into the bank area (E1036)
- [x] `grousy run` honours the boards' `run`; tests call into two banks and check memory
- [x] The VICE check of banks with the KERNAL off; the handler's delay measured (50 cycles, by the status file; not measured again here)
- [x] Both examples run in VICE and in Altirra (800 with 48 KB, 800XL) with screenshots, the Atari's after a RESET too
- [x] Benchmarks unchanged; `SkillTests` pass with the skill's new pages
