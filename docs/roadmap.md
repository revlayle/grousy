# Roadmap

Milestones in planned order. Each is sized for one to three coding sessions. Progress is tracked in `docs/status.md`, not here. The spec session owns this file and may reorder or split milestones. Finished milestones are in `docs/roadmap-archive.md`: search it, do not read it whole.

Every milestone is done only when: all tests pass, new features have end-to-end emulator tests and error tests, generated code matches spec section 11 (or is shorter), and `docs/status.md` is updated.

## Developer guide (spec session, from M19 on)

Decision 2026-11-07, scheduled 2026-11-08. User documentation that explains how the language behaves on the machine, with examples; it informs and does not forbid. It is chapter 10 of the guide, `docs/guide/10-behavior.md` (decision 2026-11-14: the guide in chapters), each behavior with an example. Written by the spec session after M19 (which with M17 gives most of its content), extended as each later milestone lands, and complete before the first release (below), with wrapping arithmetic and unchecked indexes covered in detail. It must cover each behavior below; the spec session adds to this list whenever a decision leaves a behavior that the programmer may rely on, or that may surprise them:

- all arithmetic wraps, including index expressions: `buf[head + 1]` with `head = 255` is `buf[0]` (3.1, 3.2); when the optimizer folds a constant offset into the address
- an index outside the array is not checked, as in C, and the optimizer assumes it does not happen; reaching other memory on purpose uses a pointer; the emulator reports a bad index in test runs (3.2, 14.4)
- flags after an `asm` block: `if f()`, `while f()` (first test, and each later test when the body ends with an `asm` block) and `v = f()` with an empty-body flag function; after compiled Grousy code the flags are unspecified (7)
- a variable `for` step of 0 never ends the loop; stepped loops stop when the step carries past the end of the type (5.1)
- signed `>>` rounds down, not toward zero (3.1)
- `keeps` on a fixed routine is a promise the compiler does not check (6.6); a function reached only through `addr()` has no known root (6.5, 8.1)
- a handler that leaves through an asm `jmp` gets `cld` only if its own code has `adc`, `sbc` or `jsr`; code it jumps to runs in decimal mode if main was in it, unless the asm block clears it (6.3)
- a call into an overlay that is not loaded runs whatever is in the area (8.5)
- an interrupt handler installed from an overlay must be removed before that overlay is replaced (8.5)
- an overlay's zero-page bytes at a fixed address hold whatever was there before it loaded; the overlay sets them (8.5)
- a `volatile` fixed-address variable over an overlay reads whatever overlay is loaded; addresses inside an overlay's file move when the overlay changes (8.5)
- a binary's entries are one root: the host must not call one from an interrupt while another runs (12.3)
- a plug-in's memory is checked only against its own `memory` block, not against the game or other slots; gaps in an interface's jump table are zeros (`brk`) (12.3)
- a game's exported functions are an unknown root: globals they share are always read from memory, and the two-roots check cannot see a plug-in calling them from an interrupt (12.3, 6.5)
- evaluation order: calls and `volatile` reads in one statement happen left to right, the index of `a[f()] = g()` first; a variable that a call in the same statement changes may be read before or after the call (5)
- a fixed address outside the platform's volatile areas is ordinary memory: unlisted hardware needs `volatile` (4)
- `@ align(n)` can leave up to `n - 1` bytes of padding, shown in the report; in `data` or an overlay the padding is in the file (4)
- a function shared by main and a handler may have loop counters only in registers; only `using X` / `using Y` guarantees one (8.1)
- `indexed match` does not check its value: outside the span it jumps through whatever follows the tables; a plain `match` skips values it does not list (5.2)
- on negative constants `/` rounds toward zero and `%` takes the left operand's sign, while `>>` rounds down (3.1)
- when `main` returns, the program stops in an endless loop and interrupt handlers keep running; there is no return to BASIC (12.2)
- fields left out of a struct literal are 0 (3.3)
- which ROM bank is selected is not checked: a call into a bank area runs whatever bank is selected (8.5, 14.1)
- `sed` does nothing on the NES: code that adds BCD with `sed` gives wrong digits there (warned, 13; 12.1)

## After the first release

### NuGet package (small, after the first release, when the developer wants it)

Decision 2026-12-08 (the developer's). Ship `grousy` as a .NET tool on nuget.org, installed with `dotnet tool install -g grousy`, besides the release's own download. The package carries the standard library (`lib/`) next to the tool, as the build output does. No author signing: nuget.org signs every package it accepts.

- **Coding session:** `Grousy.Cli.csproj` gets `PackAsTool`, `ToolCommandName` `grousy`, the package id, version, license (MIT) and description; `dotnet pack` builds it; a test installs the package into a temporary tool path and builds an example with it.
- **The developer's:** a nuget.org account (a Microsoft account) and an API key, and the `dotnet nuget push`.

Done when: `dotnet tool install -g grousy` from nuget.org gives a `grousy` that builds every example for its platforms.

### Message stages (small, after P1, before the guide proofreading)

Decisions 2026-12-20, "message stages", and 2026-12-21, question 252; spec 13. Each message's definition gets its stage (`syntax`, `check`, `compile-time`, `layout`, `platform`, `write`, `command`, `project`); `grousy --json` reports it as `"stage"`, after the existing fields, and `codes.md` gains a column. A test fails on a message with no stage. Codes are not renumbered. If a message fits no stage, the coding session asks the spec session rather than adding one.

Done when: every message has a stage, in `--json` and `codes.md`; the `--json` tests check the field for one message of each stage; `SkillTests` rewritten where the skill shows `--json` output.

### Benchmark comparison as a dated snapshot (small, after P1, before the guide proofreading)

Decision 2026-12-17, "the benchmark comparison as a dated snapshot". `ComparisonTests` writes `tests/benchmarks/comparison.md`; the report it generates gains:

- **A header with the date of the run and each tool's version and options** (64tass, Prog8, cc65, llvm-mos, and the Grousy commit), read from the tools where they report it.
- **One neutral line:** the other compilers have their own goals, and the numbers are from the versions named.
- **A section "What these numbers are"**, before "How the numbers are taken": Claude wrote the assembly versions (M8, 2026-11-02), and no experienced 6502 programmer has reviewed them; M17 and M18 tuned the optimizer against these nine programs, so the Grousy-to-assembly figure measures a known target; the tasks are nine small ones chosen for the suite; the numbers come from Grousy's emulator, from `main` to its `rts`, without startup code or the machines' DMA. V2 measures against assembly that people wrote.

Done when: `GROUSY_COMPARE=1 dotnet test` writes the report with the header, the line and the section, and the refreshed `comparison.md` is committed.

### Guide proofreading (spec session, after P1, before V2)

Decision 2026-12-15, "the guide's project files now, a proofreading pass after P1". The guide was rewritten for project files right after that milestone, before Build folders and project defaults, the emulators skill and P1, each of which changes what the guide shows. One pass after P1 reads the whole guide against the compiler as built:

- **Build folders and defaults:** output paths under `build/<build name>/` (1.3, 1.4, the examples' commands, 3.3-3.5's file names), project files that use the top-level defaults where they repeat a field (1.2, 2.11, 14.1), and the error for two builds writing one interface module (3.3).
- **The emulators skill:** 1.4's commands and `tests/tools/` paths point to the `grousy-emulators` skill.
- **The library's place in the repository:** 1.4 and 5 say "source in `src/lib/`"; after P1 the source is in `lib/` and `platforms/<name>/` (decision 2026-12-15, "the library leaves `src/`").
- **P1:** platform packages, variants (`variants` in a build), boards in `platform.json`, label formats and `--labels`, `io.set_prefix()` on the Apple II (chapter 8), and anything the four machines' chapters say about the compiler that is now the package's.
- **Chapter 15 gains what P1 found** (questions 247 (b) and (e)): the interface members `DeviceStart.BankWindows`, `IDevices.BankAt(address)` and `BankStart.BanksOf(window)`; that the code starts right after `header`, so a variant that moves `load` gives its own `header`; the types of `IRun`'s registers and memory (bytes); how to run one of several builds of a file (`grousy run grousy.json expanded`); and that a program's main file must not be beside the package's folder (spec 2.2).
- **Every example and command** in the guide checked against the compiler: each JSON block and program builds, and each output shown is what the compiler gives.

Done when: the guide describes the compiler as built after P1, with no stale path, field or syntax; the spec session commits the corrections, and reports to the coding session anything in the compiler that disagrees with the spec.

### V2: Programs from the wild (after the guide proofreading, before Cartridges 1)

Decision 2026-12-17, "programs from the wild". V1 checked Grousy on programs written for it; V2 checks it against assembly that people wrote for their own reasons. Small assembly programs found "in the wild", with their source, are written again in Grousy, and each Grousy version must give the original's result. V1's rules for others' code hold (the license check, the developer's approval, a port in natural Grousy written from the `grousy` skill in a session that does not change the compiler, a known result, a `gaps.md`), with these additions:

- **Step 1, a candidate list** (a search session, before any port): 2 or 3 programs for each of the C64, the Atari, the Apple II and the NES, in `validation/wild/candidates.md`. For each: the URL, the author, the date, the license, the size, what the program does, and how its known result is taken. The developer approves the list; only approved programs are ported.
- **Small:** an effect, a utility or a small game, with at most about 2 KB of code.
- **Written by people:** a named author and source dated before 2022.
- **Licenses:** public domain, CC0, CC BY, or a permissive software license (MIT, BSD, zlib, Unlicense). Not ShareAlike or GPL (the Grousy version would have to take that license), not NonCommercial, and not code with no license stated. The original's source is in the repository only where its license allows it; the `README` names the source, the author and the license.
- **The original is measured as it is:** its published binary, or one built with its own assembler, runs in the test suite's emulator for its known result, bytes and cycles. The repository keeps the binary (where its license allows) and the numbers, not the assembler; the `README` names the assembler and version used.
- **"Matches" means the same known result:** memory or the text screen after a set number of frames or cycles, the same for the original and the Grousy version, checked by the suite, and a screenshot on the platform's emulator with `GROUSY_REAL=1`. Bytes and cycles are recorded beside the original's in the `README`; they are not pass or fail.
- **Differences are sorted:** where Grousy is more than 5% larger or slower than the original (V1's threshold, question 181), the difference is classified as in M17 (optimizer, how the Grousy is written, language, assembly only) in the program's `gaps.md`, and a spec session sorts the gaps as for V1.
- **One batch per machine** after the list, in the order C64, Atari, Apple II, NES, each on its own branch with its review and merge; a "V2 fixes" milestone follows if the gaps call for one.

Layout: `validation/<platform>/<program>/`, as V1.

Done when: every approved program has a Grousy version that gives the original's known result in the test suite's emulator and on its emulator with `GROUSY_REAL=1`; each program's source, author, license and approval are recorded; bytes and cycles are recorded beside the original's; every gap is sorted and each bug fixed; and the README's and the guide's figure against assembly comes from these programs, or names both sets (the spec session updates the text).

### Cartridges 1: standard C64 and Atari cartridges (after V2)

Decision 2026-12-13. Spec 8.4, 12.2 (C64 and Atari, "Cartridges"), 12.3. The `cartridge` line on the C64 and the Atari, for the plain board of each: `cartridge standard`. Built after P1, as additions to the C64 and Atari platform packages through the published interface (decision 2026-12-13, "platform packages first"): the first feature added to a package after P1, so it shows whether a package can grow without a compiler change. What the interface cannot express is reported to the spec session, not worked around in the compiler.

- **Output:** a `.crt` on the C64 (type 0; EXROM and GAME for 8 or 16 KB), a `.car` on the Atari (type 1 or 2, with its checksum). The size follows from the program; more than 16 KB is an error that names the banked board.
- **Startup:** the C64's `CBM80` header and vectors, IOINIT, RAMTAS's work without its RAM test, RESTOR, CINT, `cli`, RESTORE to `$FEBC` (check the KERNAL variables RAMTAS sets against the KERNAL listing, and that `chrout`, `getin` and `c64.set_kernal_irq` work); the Atari's header at `$BFFA` with option `$04` and an init `rts`.
- **Memory:** code and `data` in ROM, variables in RAM (C64 `$0800–$7FFF`; Atari from `$0700` to `$9C1F` or `$7C1F`); `data` placed at a RAM address copied by the startup code.
- **Boards on a platform with program files** (question 248 (f)): a board field for the RAM that holds variables (today `ram` in `memory` replaces `program`, so without it a board's variables go in its ROM), and no `header` for a cartridge build (today the BASIC line makes every board's build E0715). The interface gains both before the C64's and the Atari's boards are written.
- **Errors**, each with a test: a `program` line; a variable at a fixed address in ROM; a program over 16 KB; no `main`; an overlay area; the Atari's `io` imported; an unknown board or an option (the message lists the boards).
- **`grousy run`:** ROM mapped as ROM (a store does not change it), the C64 stand-ins for IOINIT, RESTOR and CINT; the whole portable suite passes for a cartridge build where it can (a `TestTarget` setting, or a test per feature: the coding session chooses and says which).
- **Examples:** `examples/c64/cartridge.grousy` (sprites from `data` copied to RAM, text through the KERNAL) and `examples/atari/cartridge.grousy` (a display list and a character set left in ROM).
- **The skill:** the C64 and Atari pages name `cartridge standard` and what changes (VIC-II data in RAM; no DOS on the Atari).

Done when: both examples build at 8 KB and at 16 KB (the 16 KB build with padding `data`) and run, the C64's in VICE (`-cartcrt`) and the Atari's in Altirra on an 800 with 48 KB and an 800XL, with screenshots; the images' headers are checked byte for byte against the formats in tests; each error has a test; benchmarks and `SkillTests` unchanged unless the skill's pages move. After the merge the spec session writes the cartridge sections of guide chapters 6 and 7.

### Cartridges 2: banked cartridges, `magicdesk` and `atarimax` (after Cartridges 1)

Decision 2026-12-13. Spec 12.2 (C64 and Atari, "Cartridges"), 14.1. The banked board of each machine, both with no fixed bank, so they are built the same way: the resident program runs from RAM, copied by the startup code from bank 0 and the banks above the highest module bank, and modules are placed in banks 1 and up with `import m @ area[n]`.

- **`magicdesk`** (C64, `.crt` type 19): a `$8000–$9FFF` bank area, up to 128 banks, the size rounded up to a power of two; the first 9 bytes of every bank are the header; `lib/c64/magicdesk` with `select(n)`. Check first that VICE and Kung Fu Flash (by its documentation) run 1 MB Magic Desk images; if VICE's limit is lower, the limit is VICE's, and the spec session records it.
- **`atarimax`** (Atari, the 1 MB AtariMax type that selects bank 0 at power-on, its number from Altirra's list): a `$A000–$BFFF` bank area, 128 banks always; the last 16 bytes of every bank are the stub and the header, as on `mmc1`; `lib/atari/atarimax` with `select(n)`.
- **Errors**, each with a test: bank 0 in an import; a module past its bank's room (`$8009–$9FFF`, `$A000–$BFEF`); `data` on the header or stub; the wrong board's module imported (as `uxrom` and `mmc1`); a vector into the bank area.
- **`grousy run`:** `$DE00` and `$D500–$D57F` select the bank seen in the window, through the boards' `run` data forms, which the core machine now honours (it ignored `run` until here, question 245 (c)); the windows are 8 KB (question 245); a test calls into two banks and checks memory.
- **Examples:** one per machine with two modules in banks (e.g. two levels), run in VICE and Altirra; and a RESET check on the Atari (Altirra's warm reset with a module bank selected restarts the program).

Done when: both examples run in VICE and in Altirra (800 with 48 KB, 800XL) with screenshots, the Atari's after a RESET too; benchmarks and `SkillTests` unchanged unless the skill's pages move. After the merge the spec session writes the guide's bank sections for both machines.

### 65C02: analysis (spec session, before M29)

Decision 2026-11-12. Before the X16 platform and its library, a spec session checks how far the compiler should go with the 65C02, beyond the instructions listed in M29. The result may split M29 into a CPU milestone and a platform milestone. Notes from the spec session of 2026-11-12, a starting point, not decisions:

- **Which variants.** The 65C02 family differs: the base CMOS set (`bra`, `stz`, `phx`/`phy`/`plx`/`ply`, `trb`/`tsb`, `inc a`/`dec a`, `(zp)`, `jmp (abs,x)`, `bit #`/`bit zp,x`/`bit abs,x`) is on every part, the Apple IIc and enhanced IIe included; `rmb`/`smb`/`bbr`/`bbs` are on Rockwell and WDC parts only, `wai`/`stp` on WDC parts. The 65C816, which the X16 can take, has the base set and `wai`/`stp` but not `rmb`/`smb`/`bbr`/`bbs`. To settle: one variant or two (e.g. `65c02` and `wdc65c02`), and which one the X16 uses by default.
- **CPU layer** (small): the table, encoder and emulator; new modes `(zp)`, `(abs,x)` and `zp,relative` (`bbr0 $10, label`); timing differences (decimal mode +1 cycle with valid N and Z, `jmp (abs)` without the page bug, shifts on `abs,x`, unused opcodes as `nop`s of fixed size). Klaus Dormann's 65C02 extended-opcodes test checks it.
- **Inline assembly:** a 65C02 instruction in an `nmos6502` build is an error naming the variant; the spelling of the bit instructions (`rmb3 $10` or `rmb 3, $10`); `AsmEffects` for the new instructions. NMOS read-modify-write instructions write twice and 65C02 ones do not (the C64's `inc $d019` acknowledge), which matters for library asm moved between variants.
- **Code shapes** (spec 11, a column per variant; design rule 4): `stz` for stores of 0; `bra` for `jmp` within range; `lda (p)` for `p[0]` and pointer fields at offset 0, which also frees Y (relaxes `using Y` limits); `phx`/`phy` in interrupt handlers; `inc a` for `+ 1` in A when the carry is not needed; `tsb`/`trb` for `|=` and `&= ~` on memory; `jmp (table,x)` for `indexed match` and calls through pointers; `smb`/`rmb`/`bbr`/`bbs` for `bool`s in zero page (only where the variant has them). The optimizer's register tracking must know each one.
- **Testing:** making the CPU variant a build setting separate from the platform (spec 12) would let the whole end-to-end suite and the benchmarks run as 65C02 code on the C64 description before the X16 platform exists; benchmark baselines then per variant.
- **Library:** whether a module can have variant-specific bodies (e.g. `mem.fill` with `stz`), and how, without a general conditional compilation feature.
- **Out of scope:** the 65C816's native mode (16-bit registers would change the language); an exploration after the first release (Not scheduled).

### M29: 65C02 and Commander X16

- The 65C02 CPU variant (spec 12.1): new instructions in the CPU table, emulator and code generator (`stz`, `bra`, `phx`/`phy`, `inc a`, `(zp)` addressing); code shapes per variant
- An `interrupt fn` emits `cld` only when the variant has decimal mode (not on the NES's 2A03; decision 2026-11-16)
- X16 platform, as a platform package (P1) that the user installs, not built in (decision 2026-12-21, "later platforms are packages the user installs"); the spec session before it settles that decision's open points (where packages are published, a download command, the compiler version a package needs, the "not installed" message): memory map, banked RAM, VERA register structs, KERNAL routines

Done when: the benchmarks compile for the 65C02 and use the new instructions where shorter (listing tests), and an X16 example runs in its emulator.

### M30: Commodore 128 (native mode)

Decision 2026-11-10. C64 programs already run on a C128 in C64 mode; this target is for native mode. Built as a platform package (P1) that extends the C64's, and installed by the user (decision 2026-12-21). Starts with a spec session that checks the machine's details against the C128 reference.


- Platform description: the `.prg` with a BASIC 7 `SYS` line at `$1C01`, the free zero page (smaller than the C64's), volatile areas (the C64's plus the MMU and the VDC)
- The library: most of `lib/c64` applies (VIC, SID, CIA, `sprites`, `scroll`, much of `io`). To settle: a C128 build searching `lib/c128/`, then `lib/c64/`, then `lib/` (recommended), shared chips in their own folder, or copies
- `lib/c128`: MMU, 2 MHz mode, `SETBNK` before loading, the 80-column VDC through `$D600`/`$D601`, the KERNAL's own raster interrupts for split screens
- RAM bank 1 (128 KB) uses bank switching from the NES milestone (spec 14.1); it may be a follow-up

Done when: the benchmarks and a sprite example build for the C128 and run in VICE's `x128`.

## Not scheduled

Each has a reason to wait; the spec session schedules one when that reason changes.

- **Reporting an installed package whose name became built in** (decision 2026-12-21, question 249 (c)): `platform list` and `verify` say that the installed package is not used, and `uninstall` removes it. Waits until a release adds a built-in platform, since install refuses a built-in name and the clash cannot happen before then. Overrides of built-in platforms are not planned: a better C64 is a package of its own name.

- **Signed platform packages** (decision 2026-12-15, "installing platform packages"): install checking a signature, so a package is known to come from its author. Waits until packages are distributed through a channel that could vouch for authors; until then install checks that a package is valid, not who wrote it.

- **The emulators skill on macOS and Linux** (question 237 (d), decision 2026-12-15): the pages' notes for macOS and Linux (VICE's app bundle, Linux packages without the C64 ROMs, Altirra under Wine, AppleWin's Linux port, Mesen's paths) and some debugger commands (Mesen's Ctrl+D, `.mlb` loading and `[score]` watches; AppleWin's `bpx` and `bpmw` with Grousy's symbols) come from the emulators' documentation, not runs, and the pages say so. Checked when a Mac or Linux machine is at hand, or when a user reports one wrong.
- **Starting emulators from Grousy** (emulator profiles, `grousy launch`, checks, disk images; decision 2026-12-15): the programmer's own tools start their emulator, in their OS's own language, and handle its models, disks and quirks; Grousy gives the one thing only it can, the label file. Reconsidered if users ask.
- **More targets** (decision 2026-12-12, the developer's): after M30, each as a platform package (P1) that the user installs (decision 2026-12-21), each starting with a spec session that checks the machine against its references, in this order:
  - **Commodore VIC-20** (decision 2026-12-12, added first): the nearest machine to the C64, so its package extends the C64's (P1), as the C128's does. The same KERNAL calls and a `.prg` with a BASIC line; the VIC chip (a 22 x 23 text screen, colour RAM, no sprites, its own sound) instead of the VIC-II and SID, and two VIAs instead of the CIAs. The load address, the screen and the colour RAM move with the memory expansion (unexpanded at `$1001`, +3K at `$0401`, +8K and more at `$1201`), so the spec session settles how a build names the configuration. VICE's `xvic` runs it.
  - **Foenix F256** (decision 2026-12-14, the developer's): a modern 8-bit machine (the F256 Jr. and F256K) with a WDC 65C02 at about 6.3 MHz, so after M29's 65C02 work. 512 KB of RAM seen through an MMU in 8 KB pages, the Tiny VICKY graphics chip (text, bitmaps, tiles, sprites), SID-type sound, an SD card and the TinyCore MicroKernel; programs as `.pgx` or `.pgz` files. The spec session checks these facts against Foenix's documentation, settles how the MMU's pages fit Grousy's banks (14.1, as the X16's and C128's RAM banks), and chooses an emulator.
  - **Commodore PET:** the C64's `.prg` with a BASIC line, a text screen only (no sprites, no sound chip); ROM versions 1, 2 and 4 differ in their KERNAL entry points. VICE's `xpet` runs it.
  - **KIM-1** (decision 2026-12-14, the developer's): MOS Technology's 1976 single-board computer, a plain NMOS 6502, so it needs nothing from M29. 1 KB of RAM (more with expansion boards), two 6530 RRIOTs (ROM, RAM, I/O and a timer each), a hex keypad, a six-digit LED display, a serial terminal and a cassette interface; no screen and no sound chip, so its library is the keypad, the display, the serial port and the timers. The spec session settles the memory configuration a build names (1 KB or expanded) and the program file (a raw binary or the paper-tape format).
  - **Atari 5200:** the 8-bit line's ANTIC, GTIA and POKEY at other addresses, a small BIOS instead of the OS, cartridges only, analog joysticks; it reuses most of the Atari package's chip modules (P1's "extends").
  - **The Acorn line:** BBC Micro, Acorn Electron and Acorn Atom, then the BBC Master. The BBC Micro, Electron and Master share the MOS's calls (`OSWRCH`, `OSBYTE`, `OSWORD`), so one Acorn base with a package per machine; the Atom predates the MOS and has its own. The Master's 65SC12 is a CMOS part, so its instructions wait for M29's 65C02 work.
  - **Oric-1:** a plain 6502, the ULA's screen, the AY sound chip, tape images.
  - **Atari Lynx:** a 65SC02 (after M29), graphics through the Suzy blitter's sprite lists, its own file format. Its cartridge is not mapped into memory: the program sets a block number and reads bytes from a port (`$FCB2`), and a boot loader copies code into RAM, so a Lynx package needs a file writer and a loading library, as overlays, and no bank register (decision 2026-12-20, question 245).
  - **TurboGrafx-16 / PC Engine** (not a target yet; noted 2026-12-20, question 245): its HuC6280 is a 65C02 with an MMU of eight 8 KB windows set by its own instructions (`TAM`, `TMA`), zero page and the stack at logical `$2000`, and I/O in a physical bank. Banks are the CPU's, not a board's, so it is a CPU variant first, and its relocated zero page tests the compiler's assumptions. Plain HuCards up to 1 MB need no mapper.
  - **Neo6502** (decision 2026-12-14, the developer's): Olimex's board (2023), a WDC 65C02 (after M29) whose RAM, HDMI video, sound, keyboard and storage are emulated by an RP2040. Programs reach the hardware through the firmware's message area in high memory rather than chip registers, so its library wraps those calls and its `grousy run` stand-in models the firmware's API. Programs as `.neo` files. The spec session checks these facts against Olimex's documentation.
  - **Atari 2600:** the farthest out, attempted last. 128 bytes of RAM, 4 KB cartridges with bank switching beyond that, and no frame buffer: drawing races the beam in cycle-exact kernels, which 2600 developers write in assembly. Grousy's fixed addresses and shared memory suit the RAM; whether the kernels can be anything but `asm` blocks inside Grousy's frame logic is the analysis's question.
  - The emulators are not settled: VICE has `xpet`; RetroArch (installed) has cores for the 5200 (`atari800`) and the 2600 (`stella`); the Acorn machines, the Oric, the Lynx, the F256, the KIM-1 and the Neo6502 need one each (the spec session that schedules them chooses, preferring ones with a scriptable, windowless test mode, as Mesen has).

- **Costs in hover** (decision 2026-12-10): addresses, bytes and cycles in the editor. M28's server only checks, so a build's costs stay in its listing. Looked at once M28's server works well: first measure how long a whole compile takes on the largest programs, then choose between compiling in the background when typing pauses and reading the last build's output. Not a reason to slow down errors as you type.

- **Smarter completion** (decision 2026-12-10): completion that understands the half-written statement: members after any expression (`enemies[i].`, `get_player().`), what fits the place (a type after `:`, a `bool` in a condition), names and mnemonics inside `asm { }`. It needs the parser to keep the statement under the cursor with a hole in it, and the checker to type a half-written function. A spec session designs it, once M28c has been used for a while.

- **`c64.stable()` on an NTSC C64** (decision 2026-12-08, question 214): detect the line length (65 cycles, 64 on the oldest machines) at start-up and wait accordingly. Waits until a program needs NTSC; the C64 programs so far are timed for PAL.

- **The developer's horizontal shooter in Grousy** (decision 2026-11-21): the unfinished game whose Prog8 frame rate started Grousy. Not in V1: about ten phases of work in Prog8 and half done, too big for a validation program, and a one-frame slice still needs its whole frame engine. Scheduled when the developer wants to finish it in Grousy.
- **Question 63 (b)** (deferred 2026-11-07): folding `a[i + c]` proved from another access (no benchmark needs it, and it makes one line's cost depend on another, rule 4). Reconsider when a real program needs it. F20 is rejected and F14 is replaced by `indexed match` (decision 2026-11-08).
- **Arrays of structs as struct fields** (spec 3.3, decision 2026-11-12): designed; built after the first release or when a program needs it. (Second copies of functions called from two roots, 14.2, are not planned: decision 2026-11-12.)
- **`pha`/`pla` temporaries** (spec 14.3, decision 2026-11-12): first count, in the benchmarks and examples, the temporaries outside zero page that are saved from A and restored into A with no `jsr` or `asm` block between; build it with the optimizer work after M21 if there are enough.
- **The `nmos6502+undoc` CPU variant** (spec 12.1, opt-in undocumented opcodes).
- **65C816 native mode** (decision 2026-11-12): an exploration, after the first release is complete. 16-bit A, X and Y, a 24-bit address space and a movable direct page and stack would change types, code shapes and the memory model, so it starts with a spec session on what the language would need. Emulation mode needs nothing new: it runs the base 65C02 set (see the 65C02 analysis).
- **Calls through pointers** (spec 6.5, planned): `var handler: fn() targets [idle, walk] = idle`, then `handler()`, a `jsr` to a `jmp (handler)` stub; the `targets` list keeps the call graph, and so frame sharing, correct. The Grousy way to write what an asm `jmp (v)` does today. Wanted by the developer (2026-11-09), not urgent; scope and syntax are checked in a spec session before it is scheduled.
- **A generator that also returns a value** (decision 2026-11-11, question 100): such as the cycles or bytes of the code it emitted, with a built-in that measures them, so a caller can pad cycle-exact raster code to the end of a line. Scheduled when such a generator is written; nothing breaks, since it only removes a restriction.
- **`bcd` counters at fixed addresses through a generator** (decision 2026-12-12): e.g. `bcd.add_at(dst, src, 3)` in an `asm` block, emitting unrolled `lda abs / adc abs / sta abs` with no pointer setup, about 66 cycles for Galaxy Stars' score event against about 140 through `bcd.add`. The NES needs its own version of the generator. Scheduled when a program needs those cycles.
- **A cycle-delay generator in the library** (the developer, 2026-12-07): a `const fn` generator, such as `wait(cycles)`, that emits the shortest straight-line code taking exactly that many cycles (`nop` for 2, `bit $00` for 3 and to make a count odd, `pha`/`pla` pairs for 7), named in an `asm` block (`asm { wait(47) }`), since a generator is not called from Grousy statements (spec 13). For cycle-counted raster code: `c64.stable()`'s 47-cycle wait is written by hand today, and a per-line raster routine would use it. Not a built-in: a `const fn` already does it, so it costs the language nothing. Which module it belongs in (the waits are the CPU's, not a machine's) is for the session that schedules it; no count can take 1 cycle.

- **The Galaxy Stars routines kept in assembly, as a measurement set** (decision 2026-11-09, gaps 16, 21, 25): `stars.draw_tile`, `explode.hits` with `hostiles.explosion_hit`, `hostiles.draw` and `title.sweep_all`, in plain Grousy and as the asm port, measured and classified as in M17 (optimizer, code shape, or needs assembly). Candidates from the port: a carry known clear after an `adc` that cannot overflow, repeated reloads, the absolute value of a 16-bit difference. After M21; scheduled by a spec session.
- **Grids, `g[y][x]` over memory made of fixed-size rows** (decision 2026-11-21): `var screen: [[u8; 40]; 25] @ $0400`; a constant row is `abs,x`, a variable row reads a row-address table the compiler builds, `g[y]` is a pointer to the row. For the screen, colour RAM, tile maps, character sets, sprite data and records; rows not evenly spaced (Apple II screens) through a named row table (`rows apple2.TEXT_ROWS`). Today: a `const fn` row table and a pointer. Scheduled when a port or example does much `[y][x]` work.
- **Quoted import paths and aliases** (decision 2026-11-09; spec 2.2, planned): `import "levels/level1.grousy"` (relative to the importing file, `/` only) for subfolders, and `import my_io = "./io.grousy"` to use a module under another name. Paths when a program wants subfolders; an alias when renaming a file cannot solve a clash. The points to settle first are in the decision.
- **A 16-bit value from two bytes, stored directly** (decision 2026-11-30; smashy smashy gap 6): `(h as u16) << 8 | (l as u16)` stores each byte in its place, with no widening and no 16-bit temporary (34 bytes and 53 cycles become 18 and 31 in guide 11.12's example). It needs a spec 11 row, and care when the destination is also read, as in `w = (w.lo as u16) << 8 | (w.hi as u16)`, which swaps the bytes. Until then, setting each half of a local `u16` gives that code. After the first release.
- **The loop counter's register chosen by cost** (decision 2026-11-30; smashy smashy gap 7): keep the counter in memory when X is worth more as an index next to `p[k]`. It needs a cost estimate for the whole loop, and a small edit could change all the loop's code (rule 4). When a program needs it and no simple rewrite works (guide 11.13).
- **Registers reused in the row-palette DLI's body** (decision 2026-12-08; Galaxy Stars gap 35): a `u8` local used as an index is stored and loaded again, and `v = x + 1` with x already in X compiles to `txa / clc / adc #1 / sta` where `inx / stx` would do. The body stays assembly meanwhile (decision 2026-11-21's rule). Optimizer work, with the run of stores below: after the first release.
- **A value kept in A across a run of stores** (decision 2026-11-21, question 181; gap 16): `ch + 1`, `ch + 2`, `ch + 3` chained with `adc`, where a known range (`ch` at most 252) shows no carry. What Galaxy Stars' tile and explosion drawing loses to the assembly. Larger optimizer work: after the first release, or when a program needs it.
- **Control over an `interrupt fn`'s prologue** (decision 2026-12-05, "interrupt prologue control, later"): Galaxy Stars' Atari row-palette DLI must store within about 26 cycles of the interrupt, before an `interrupt fn`'s `cld` and saves, so its head is an `asm fn` that saves A and X, stores, restores and `jmp`s into an `interrupt fn` that saves them again (about 14 cycles a row wasted). The candidate: an assembly head with a save promise (`interrupt fn dli() head saves A, X { asm { ... } } { ... }`): the head runs first, the compiler's prologue then saves only the rest and does `cld` if the body needs it, and the exit restores all. A smaller one with no syntax: leave out `cld` when no code in the program sets decimal mode. It reopens the M6 decision "a handler saves the registers its instructions change ... No override". When a second program needs it, or when Galaxy Stars' Atari front end keeps a Grousy DLI body behind an assembly head.
- **Counting a `jsr`'s registers in an `interrupt fn`'s prologue** (decision 2026-12-07): today any `jsr` counts as changing A, X and Y (spec 6.3), so a handler that calls a part saves all three. Instead, a call to a compiled `fn`, `inline fn` or part counts the registers the callee and everything it calls change (no recursion, so the call graph is worked from its leaves); an `asm fn` or a routine at a fixed address counts all three less its `keeps`. About 10 cycles per interrupt per register not saved. Not needed for correctness anywhere; it moves the benchmarks' baselines, so it waits until after the first release.
- **`@ inpage`, and placing functions** (decision 2026-12-07): `@ inpage` places a function, a `data` item or a global `var` where the compiler would, but so that it does not cross a page (it moves to the next page only when it would straddle one), and functions also take `@ align(n)`, as `var` and `data` do (spec 4). `inpage` is a word only after `@`, like `zp`; the rules are `align`'s (no locals, not with an address or a region), and an item over 256 bytes is an error. The compiler fills the padding in front of a placed item with other items that fit, largest first; a function's size does not depend on its address, so the sizes are known before placing. For code, a cycle-counted loop's branches cost the same wherever it is; for data, `lda table,x` always costs 4 cycles, with less padding than `@ align(256)`. Built when a program needs it: a timed loop in a raster effect or a sample player, or a table read with `abs,x` in a frame-timed path; the stable raster routine is written so it does not need it.
- **EasyFlash and saving to flash** (decision 2026-12-13): the C64's `easyflash` board (64 banks of 16 KB at `$8000` and `$A000`, 256 bytes of RAM at `$DF00`, a boot in Ultimax mode that switches to 16 KB mode before the KERNAL starts), and saving to the flash of EasyFlash and AtariMax cartridges (erase and write by sector, through a library module per board). The most used format for large new C64 releases; after Cartridges 2, when a program needs it.
- **More Atari cartridges** (decision 2026-12-13): the XEGS's bank-switched cartridges (an 8 KB window at `$8000`, the last bank fixed at `$A000`, so the resident program could run from ROM), SIC! (16 KB banks at `$8000` and `$A000`, flash), and a `dos` option on the `cartridge` line that boots a disk first so that `io` works. The developer may research which formats new Atari releases use and change Cartridges 2's choice of AtariMax before it is built.
- **Overlays and raw ROM files in cartridge builds** (decision 2026-12-13): loading overlays from disk in a cartridge program, and a raw `.bin` beside the `.crt` or `.car` for burning EPROMs (VICE's `cartconv` converts meanwhile).
- **The rest of MMC1** (decisions 2026-11-14, 2026-11-22): CHR banks, mirroring set at run time, and a battery for saves. The minimal board is the MMC1 milestone (`docs/roadmap-archive.md`).
- **A small ProDOS file loader in the `apple2` module** (decision 2026-11-30, question 197): it takes the path, the 1 KB file buffer, the address and the size, so a program can use memory that is free only during the load, as smashy smashy's `title.load()` does. `io` keeps its own buffer. Scheduled when a second program needs it.
- **Raw NES binaries** (decision 2026-11-30): a NES main file with `export` and no `main` builds a binary with no iNES header. It is included when another ROM is built (such as a sound driver for a program not written in Grousy), not loaded at run time, or is a step towards a music file such as NSF. Until it is built, such a program is an error (MMC1 follow-up); Grousy programs share code by importing modules. A future feature the developer wants. A spec session settles it first: the output format (raw bytes, NSF or both), where the code goes and whether it can be in a bank, which RAM and zero page it may use next to the host's, how initial values are copied from ROM, and what the board, the startup code and the vectors mean for it. Replacing the error breaks no program that builds. The Famicom Disk System loads files from disk, so it would be a target of its own, not part of this; it is not planned.
- **Atari RAM banks** (decision 2026-11-13): a spec session settles them, reusing the NES session's bank syntax: the 130XE's four 16 KB banks at `$4000–$7FFF`, selected through PORTB, with separate CPU and ANTIC access (bits 4 and 5), and perhaps the larger third-party expansions that extend the scheme. Cartridges were settled on their own (decision 2026-12-13, Cartridges 1 and 2).
- **An `reu` library module** (decision 2026-11-13): block copies between C64 RAM and a RAM Expansion Unit by DMA (`reu.fetch`, `reu.stash`), and the REU as a place overlays are loaded from (8.5). Not bank switching: the 6502 cannot run code or read data in the REU directly. GeoRAM (a 256-byte window at `$DE00`) is considered with it. Scheduled with or after EasyFlash.

After the compiler is complete (far off, not planned):

- A standalone assembler extracted from Grousy: the asm syntax, `emit` generators, the memory block and the listing, for `.asm` files with no Grousy code
