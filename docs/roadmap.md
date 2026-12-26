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
- `saves` and `excludes` on an `interrupt fn`, and `changes` on a fixed routine, are promises the compiler does not check (6.3, 6.6)
- Grousy's operators are binary: after `sed` their results are not promised; decimal arithmetic is `bcd`, or a whole sum in `asm` (3.1)

## After the first release

### NuGet package (small, after the first release, when the developer wants it)

Decision 2026-12-08 (the developer's). Ship `grousy` as a .NET tool on nuget.org, installed with `dotnet tool install -g grousy`, besides the release's own download. The package carries the standard library (`lib/`) next to the tool, as the build output does. No author signing: nuget.org signs every package it accepts.

- **Coding session:** `Grousy.Cli.csproj` gets `PackAsTool`, `ToolCommandName` `grousy`, the package id, version, license (MIT) and description; `dotnet pack` builds it; a test installs the package into a temporary tool path and builds an example with it.
- **The developer's:** a nuget.org account (a Microsoft account) and an API key, and the `dotnet nuget push`.

Done when: `dotnet tool install -g grousy` from nuget.org gives a `grousy` that builds every example for its platforms.

### Joystick, and random numbers by position (next)

Decisions 2026-12-26, "What stays in Grousy, and the kit's name" and "`joystick`, `random.at`, and what belongs in Grousy". Spec 10.1 (`random`, `joystick`). Small: one coding session.

- **`joystick`** in `platforms/c64/`: `read1`, `read2`, `clear1`, `clear2`, and `one` and `two` with `held`, `pressed` and `released`.
- **`random.at(seed, n)`** in `lib/random.grousy`. The coding session compares a few formulas in bytes, cycles and how unrelated neighbours look, and says in `docs/status.md` why it chose one.
- **The skill:** both, with their costs; the C64 page's advice on ports.

Tests: each bit of each port, held, pressed and released over several reads; `clear` with a button down; port 1 with a key down, and port A's value after `read1`, also while joystick 2 is moved; a program that uses one port has no code or memory for the other. `random.at` against the same formula in C#, at 0, 1, 255, 256 and 65535 for both parameters; the same values in both orders, with `next8` calls between, whose sequence does not change; neighbouring `n` and seeds: each bit of the result changes about half the time, and each byte's values are spread evenly over the first 256 and 4,096 positions; on every platform.

Done when: the tests pass; the costs are in the skill and in `docs/status.md`; and `joystick` is checked in VICE on both ports, with keys held. After the merge the spec session writes the guide's part (chapter 6 and the library's), and the release notes say that a program's own module named `joystick` must be renamed for the C64.

### The game kit: a repository of its own (beside the milestone above)

Decisions 2026-12-26, "The game kit is a separate repository" and "What stays in Grousy, and the kit's name". The C64's kit is `grousy-c64-kit`; a kit for another platform is another repository. It has its own download and releases, and names the Grousy version it needs. Its converters are C# programs in that download. The entries "C64 game kit 1", "1b", "2" and "3" below stay here until that repository exists, then move to its own roadmap; what Grousy itself must gain stays here as milestones. Where those entries name `examples/`, the spec, the skill or the guide, the kit's parts mean the kit's own.

- **What stays in Grousy:** what exposes the machine or is a general technique, which is `joystick` and random numbers from a seed and a position (the milestone above), and the changes to `sprites`. The kit has the rest: sound, the scroller and the panel, what is at a pixel, the converters, the starter and the step examples, and later `actors`, paths and score.
- **How a game gets the kit's modules:** they are copied into the project, as the starter already has them, so Grousy needs no new mechanism and a person can read and change them. `sound` then finds the converter's `effects` and `instruments` beside it. The trade-off: a fix in the kit reaches a game only when it is copied again.
- **The scroller and `sprites` share the raster interrupt** across the two repositories. The prototype shows whether that works.
- **To settle when the repository is set up:** its license, how its tests run Grousy and a C64, and which of "A game simulator", "C64 fast loader" and "C64 Ultimate" belong to it.

### C64 game kit 1: a cavern that generates itself (starts with the kit's repository)

Decisions 2026-12-24, "The C64 game kit", 2026-12-26, "The game kit after two whole games", 2026-12-26, "The kit leaves the person in control", 2026-12-26, "Kit 1 in two parts, and the sound engine kept", and 2026-12-26, "Converters are separate tools, not part of `grousy`". The first version of the kit: library modules and tools for a person who writes a C64 game in Grousy. The first game is the developer's: a vertical shooter that dives into a procedurally generated cavern, destroys a target at the bottom and flies back up the same way. The developer writes the game; the kit is what it would otherwise write by hand. **Built in two parts,** A and B, each with its own spec session first, its own branch, review and merge; the prototype may be made beside part A. Nothing here is a specified API yet. Each interface is settled with the other three machines in mind, and only the C64's is built now.

**The person stays in control.** The kit is modules that the game calls, not a framework that calls the game. The spec session checks each interface against this:

- The game has its own main loop, and says what happens in a frame and in what order.
- Each module can be used without the others, or left out for the game's own code. Where two must share something (the raster interrupt), the spec says how.
- Nothing runs in an interrupt until the game starts it, and the module's comment says what it then costs in each frame.
- A module's source is written to be read, so that a person can learn from it, or copy it and change it.

**The compiler knows no music, art or disk formats.** A converter is a separate program that comes in the kit's download. It reads the files a person edits and writes ordinary `.grousy` modules or binary files (`include_bytes`), so `grousy` and `grousy.json` do not change for it, and a person can use a converter of their own instead.

**Input:** the two C64 games written in Grousy, `../c64-run-and-gun` (Emberline) and `../c64-shmup` (Dawnline), with their `DESIGN.md` (budgets, measurements, reasons) and `gaps.md`. Both are the developer's. They use the same `sound`, `input`, `page`, `unpack` and `disk` modules and the same music converter, byte for byte; each wrote its own scroller and multiplexer. An agent wrote both, unattended, and the second was told to reuse the first: they show that the shared code can be reused and what it costs, not that a person finds it easy to use.

#### The prototype (before part B's spec session)

- **A vertical scroller with a status panel,** in VICE, before the interface is settled. Throwaway code in a folder outside this repository, written by a session of its own; the spec session first lists what it must measure. Both games scroll only sideways, so nothing yet shows how the panel's edge can be made clean while the vertical fine scroll changes (bad lines move with it), nor what it costs: a blank row, or a second screen for the panel.

#### Part A: sound and the starter

- **Sound: the two games' engine, kept** (the developer likes how it works). `src/sound.grousy` and `tools/music.py`, the same in both games, are the design, not only a starting point.
  - **What stays:** the three kinds of text file (instruments, songs, effects) and their notation, with patterns by name (`$name`), repeats (`[ ]n`) and the loop mark (`:`); effects made of parts, with an importance; `play`, `song`, `stop`, and `tick` once a frame from the game's own interrupt.
  - **The converter is a separate tool,** written in C# so that nobody needs Python, and run before `grousy`. It writes `.grousy` modules, as `tools/music.py` does. Its errors name the file and line, say what is wrong and how to fix it, as the compiler's do.
  - **The voice that effects take** is the program's choice, voice 3 by default (today always 3, where these songs have their drums and chords).
  - **PAL and NTSC:** the note table and the speed of a song. Today both are PAL's, so on NTSC a song is about 20% faster and slightly sharp. PAL by default, with a setting for NTSC.
  - **Music or effects can be left out,** so that a program does not pay for the one it does not use.
  - To settle: how the tools are divided (proposed: one for each platform, over shared code for what is the same everywhere, such as the song notation), and their names. The song format is meant for every machine; instruments and effects belong to a sound chip. Later: more than one effect at a time.
- **Step examples** in `examples/c64/`, each small enough to read whole and written with the module it shows, not at the end: a sprite moved by the joystick; a sound tester, which plays a song and the effects from the joystick, so that a person can edit a text file, build and listen.
- **A simple starter:** a folder to copy, with a `grousy.json`, a main loop and one sprite, that builds and runs, and a small script that runs the converter and then `grousy`. Kit 1b adds art files to it.

Done when: a song and effects from text files play in VICE, PAL and NTSC, with a test for each kind of mistake in the files; each module's cost is in the spec and the skill; and the step examples and the starter build in the tests and run in VICE. After the merge the spec session writes the guide's part (chapter 6), with a section on writing instruments, songs and effects. The developer can start the cavern game from here; what is hard or unclear goes in its `gaps.md`, which is input for part B.

#### Part B: the scroller, the panel and the sprites (after part A and the prototype)

- **The scroller.** Built for the direction, the panel and its place that the program chooses at build time (module parameters), so that what is not used is not in the program.
  - **Direction:** vertical or horizontal, both ways along the axis. Both axes at once with a panel comes later; until then `scroll` does it without a panel.
  - **Status panel:** 0 rows (none) to about 6, at the top or at the bottom. It stays still.
  - **A panel at the side, a question** (the developer's interest, 2026-12-26): a vertical game with a panel 8 to 10 characters wide at the left or right. The VIC has one vertical fine scroll for the whole line, so characters in the panel would move with the field. The idea to try in the prototype: the panel's columns hold only what looks the same on every line (a plain color, vertical stripes), which hides the scroll, and its text and numbers are sprites, 3 across for 9 characters, only in the bands that have content. To measure: the sprites left for the game on those lines, the multiplexer with reserved sprites, and the copying saved by a narrower field. Built in kit 1 only if the prototype is good.
  - **The new edge is asked for:** the scroller says which row or column it needs next, at either end, and the program fills a buffer, over several frames if it likes, from a generator or from a map of its own.
  - To settle: speeds above 1 pixel a frame; the cost of turning around; color RAM, which has no second buffer (a color for each row is free when scrolling sideways, for each column when scrolling up and down; a color for each cell is an option with its cost); one module with `scroll` or a new one; how it shares the raster handler with `sprites`.
- **`sprites`:** sprites that are never left out (both games kept one for the player), which ones give way first when a line is full, and staying out of the panel.
- **What is at a pixel:** the character under a point, for walls and targets, and changing it on the screen, with either direction of scroller. In this part because it depends on how the scroller keeps its screens.
- **More step examples:** a field that scrolls, the panel, walls, several sprites, shots, each adding one thing to the one before.

Done when: an example scrolls generated rows down and back up under a status panel, with multiplexed sprites over them, flown by the joystick, stopped by the walls, with part A's music and sound effects, without visible glitches in VICE; the scroller is checked in both directions, with the panel at the top and at the bottom, with 0, 1 and 4 rows; a test shows each generated row the same in both directions; what is at a pixel is tested at the edges of a character and at each scroll position; each module's cost is in the spec and the skill; every step example builds in the tests and runs in VICE; and the developer has started the cavern game from the starter and written down what was hard or unclear in a `gaps.md`, which is input for kits 1b and 2. After the merge the spec session writes the guide's part (chapter 6), which follows the step examples.

### C64 game kit 1b: files and disks (after kit 1)

Decisions 2026-12-26, "The game kit after two whole games" and "Converters are separate tools, not part of `grousy`". Tools that both games had to write (a build script of about 250 lines each), as separate programs in the kit, like kit 1's music converter. Starts with a spec session.

- **Sprite and tile files:** an indexed PNG in the C64's palette, with a text file that names the cells. A tool converts them and reports mistakes by file and place (a color that does not fit, by cell). SpritePad and CharPad files wait until someone asks. Not level files: a level's contents are each game's own, and a game converts them itself.
- **Packed files:** a packer, as a tool, and a small unpacker in `lib/`, for overlays, art and music. To compare: the games' format with published ones, in size and speed, with their licenses.
- **Disk images, a question:** the decision of 2026-12-15 leaves disks to the programmer's own tools. Both games needed a boot file, packed overlays and an image with its sectors spaced for the loader. `grousy` itself writes none. The spec session decides whether a separate tool writes a `.d64`, together with the interleave question of "C64 fast loader".
- **The starter project with files:** kit 1's starter, with its sprites, tiles and music in files. To settle: whether a command (such as `grousy new`) makes a copy of it.

Done when: the starter project builds its sprites, tiles and music from files a person can edit, with a test for each kind of mistake in them, and runs in VICE.

### A game simulator (after kit 1; may run beside kit 1b)

Decision 2026-12-26, "The game kit after two whole games". `grousy run` has no raster, so it cannot run a game. The games' `tests/sim` can: the raster line and its interrupt, the cycles that bad lines and sprites take, the joystick, files from a folder. Starts with a spec session.

- Run the real program without a window, for a number of frames.
- Replay a recording of joystick input, and give the same result each time.
- Report late frames (main not ready when the frame ends) and the cycles of each function, on average and in the worst frame.
- To settle: a part of `grousy run` or a command of its own; how a program says that a frame is finished; what a machine's package gives, since each machine needs its own model; the picture stays with the emulators.

Done when: kit 1's example runs from a recording with the same result as in VICE, and a late frame made on purpose is reported.

### V2: Programs from the wild (after the guide proofreading, before Cartridges 1)

Decision 2026-12-17, "programs from the wild". V1 checked Grousy on programs written for it; V2 checks it against assembly that people wrote for their own reasons. Small assembly programs found "in the wild", with their source, are written again in Grousy, and each Grousy version must give the original's result. V1's rules for others' code hold (the license check, the developer's approval, a port in natural Grousy written from the `grousy` skill in a session that does not change the compiler, a known result, a `gaps.md`), with these additions:

- **Private first** (decision 2026-12-22, "V2 is done in a private repository first"): the candidate list, the originals, the ports and the numbers are in `../grousy-wild`, a separate repository that is not published. Where this entry says "the repository" or "the suite", it means that one and its own runner. Only compiler fixes come here, each with a test that holds nothing from the programs. The developer decides later what is published.
- **Step 1, a candidate list** (a search session, before any port): 2 or 3 programs for each of the C64, the Atari, the Apple II and the NES, in `../grousy-wild/candidates.md` (done 2026-12-22). For each: the URL, the author, the date, the license, the size, what the program does, and how its known result is taken. All twelve may be ported privately; each needs the developer's approval before it is published.
- **Small:** an effect, a utility or a small game, with at most about 2 KB of code.
- **Written by people:** a named author and source dated before 2022.
- **Licenses:** public domain, CC0, CC BY, or a permissive software license (MIT, BSD, zlib, Unlicense). Not ShareAlike or GPL (the Grousy version would have to take that license), not NonCommercial, and not code with no license stated. The original's source is in the repository only where its license allows it; the `README` names the source, the author and the license.
- **The original is measured as it is:** its published binary, or one built with its own assembler, runs in the test suite's emulator for its known result, bytes and cycles. The repository keeps the binary (where its license allows) and the numbers, not the assembler; the `README` names the assembler and version used.
- **"Matches" means the same known result:** memory or the text screen after a set number of frames or cycles, the same for the original and the Grousy version, checked by the suite, and a screenshot on the platform's emulator with `GROUSY_REAL=1`. Bytes and cycles are recorded beside the original's in the `README`; they are not pass or fail.
- **Differences are sorted:** where Grousy is more than 5% larger or slower than the original (V1's threshold, question 181), the difference is classified as in M17 (optimizer, how the Grousy is written, language, assembly only) in the program's `gaps.md`, and a spec session sorts the gaps as for V1.
- **One batch per machine** after the list, in the order C64, Atari, Apple II, NES, each on its own branch with its review and merge; a "V2 fixes" milestone follows if the gaps call for one. The C64 batch is done (2026-12-23); "V2 fixes 1" (merged the same day, `roadmap-archive.md`) came before the Atari batch, done on 2026-12-24 (the third program used "V2 fixes 2"). The Apple II and NES batches started on 2026-12-24, in parallel with "V2 fixes 3"; their gaps go to "V2 fixes 4".

Layout: `<platform>/<program>/` in `../grousy-wild`; a program that is published later goes in `validation/<platform>/<program>/`, as V1.

Done when (privately): every program on the list has a Grousy version that gives the original's known result in the test suite's emulator and on its emulator with `GROUSY_REAL=1`; each program's source, author, license and approval are recorded; bytes and cycles are recorded beside the original's; every gap is sorted and each bug fixed. Then the developer decides what is published; if numbers are, the README's and the guide's figure against assembly comes from these programs, or names both sets (the spec session updates the text).

### C64 game kit 2: moving things (after kit 1, when the cavern game needs it)

Decisions 2026-12-24, "The C64 game kit", and 2026-12-26, "The game kit after two whole games". Starts with a spec session, from what the developer's game wrote by hand and from the two games named in kit 1. The parts marked (portable) go in `lib/`.

- **`actors`:** position with a fraction, speed, animation frames and box collision, feeding `sprites`. The collision and movement parts are portable where they can be.
- **`aim`** (portable): the direction from one place to another in 64 steps, and a speed in a direction.
- **Paths and waves:** enemies that fly a path of simple steps (move, bend, hover, aim, repeat), alone or in groups. To settle: whether paths are text files as in the shooter, or `data` in the source.
- **Bullets drawn as characters,** for more shots than the sprites allow, with either direction of scroller.
- **Score** (portable): points in decimal, extra lives, and a top 10 with a checksum; saving it is each machine's `io`.

Done when: the cavern example has enemies, targets that stay destroyed on the way back, and a score, in VICE without visible glitches.

### C64 game kit 3: a roguelike (after kit 2, when the developer starts that game)

Decision 2026-12-24, "The C64 game kit". For a single-player, turn-based RPG of many screens. Starts with a spec session.

- **Rooms:** each generated from the world's seed and its number (kit 1's random numbers), with only the changes stored; moving from room to room.
- **Text:** a message log and menus.
- **Line of sight** over a grid of cells. Portable, in `lib/`. See also "Grids, `g[y][x]`" (Not scheduled), which this game may be the reason to build.
- **Saved games** through `io`.

Done when: an example with several rooms can be left, saved, loaded and entered again with its changes kept.

### C64 fast loader (after C64 game kit 1, beside kit 1b)

Decision 2026-12-26, "A C64 fast loader". A library module that loads files from a 1541-type drive several times faster than the KERNAL, for games that load between stages. Does not depend on kit 1 and may move before it. **Starts with a spec session** that settles the interface; nothing here is a specified API yet.

**Starting point:** the loader of the developer's shooter, `../c64-shmup` (commit `f8165b3`): `src/fastload.grousy`, `src/drive.grousy` (the part that runs in the drive), `tests/loader.py` and `tools/d64.py`. It works in that game but is not settled as the right design. What its source and notes say, not measured again here:

- **Speed:** about 1,560 bytes a second against the KERNAL's 365, about 4 times ("six times" in its header is wrong), on a disk image written with 13 sectors between blocks. On an image from `c1541`, which uses 10, it is 740, about 2 times.
- **Works in VICE** on the 1541, 1541-II, 1570 and 1571, PAL and NTSC. For any other drive, a wrong checksum or a missing file it reports a failure, and the game loads with the KERNAL. Not run on real hardware, nor with JiffyDOS, SD2IEC, Pi1541 or the Ultimate.
- **The screen stays on** and the file comes in parts, so music can play between them. The price: no sprites, vertical scroll 3, and no interrupt while a byte is on its way (one on line 251 is safe).
- **Tied to its game:** drive 8 only, program files only, and a KERNAL-out state that the caller manages.

To settle:

- **This protocol or another.** Compare it with the known published loaders in speed, size, drives and what they ask of the program (sprites, interrupts, interleave). Published loaders are compared, not copied, unless their license allows it and the developer approves.
  First look (2026-12-26, from each project's own text; nothing run):
  - **Covert Bitops Loadersystem** 3.06 (Lasse Öörni, `github.com/cadaver/c64loader`): MIT terms, made for games, the closest fit. 1541, 1571, 1581, CMD FD and HD, SD2IEC by its own protocol (ELoad), and the KERNAL for the rest; PAL and NTSC. Two bits at a time, timed, as the shooter's, but interrupts are held off only for each byte, and sprites may stay on in a range of lines that the program sets. File names are two hexadecimal digits; saving only over a file of the same size. An older version of it: about 3.3 times the KERNAL, at interleave 15.
  - **Krill's loader** (version 146, 2013): "no strings attached" on its download page; the current version's license is not read. The computer clocks each pair of bits by ATN, so interrupts, sprites and bad lines may come at any time; 1541, 1570, 1571, 1581, CMD FD; up to 4 KB a second. One drive on the bus.
  - **Bitfire** (`github.com/bboxy/bitfire`): BSD 3-clause. Reads and decodes a sector in one pass; very fast, made for demos, with its own disk format and image tool.
  - **Sparkle:** GPL 3 (the first version; Sparkle 2 states none), so not a source for the library. **Spindle:** for demos, license not checked.
  - A port of MIT or BSD code keeps its notice, and so must a game that contains it: the module's header and the guide would have to say so.
- **The interface:** a whole load in one call, a load in parts, or both; the device number; whether the module falls back to the KERNAL itself or reports failure; loading overlays (8.5) with it.
- **The drive's part:** it is a separate Grousy program built to a binary. How a platform package holds it (a built file with a test that it matches its source, or another way).
- **The disk's interleave:** half of the speed depends on it, and Grousy writes no disk images. A documented `c1541` way if there is one, a script, or a protocol that is fast at 10.
- **A KERNAL hang found by the game** (its `gaps.md`): LOAD of a file that a 1541 does not have can wait for good at `$EDD6` when a bad line hides the drive's short CLK pulse; the game blanks the screen first. Check it in VICE, then decide whether `c64.load` and `io.load` say so in their comments. It matters to the fallback.

Done when: an example loads its overlays with the module in VICE on a 1541 and a 1571, PAL and NTSC, with every byte compared, and with the KERNAL on a 1581; a missing file and a damaged block end in a failure, never a hang; the speed against the KERNAL's is measured and in the spec and the skill; and the developer has run it on the C64 Ultimate. After the merge the spec session writes the guide's part (chapter 6).

### C64 Ultimate: the REU and turbo speeds (after C64 game kit 1)

Decision 2026-12-24, "The C64 game kit". The developer owns a Commodore 64 Ultimate. Optional extras: a program that uses them must still be able to run on an ordinary C64. Starts with a spec session that checks the facts below against the machine's documentation and the machine.

- **`reu`:** block copies between RAM and a RAM Expansion Unit by DMA (`reu.fetch`, `reu.stash`), finding whether there is one and its size. Tested in VICE. Loading overlays from it (8.5) stays with EasyFlash (Not scheduled).
- **Turbo:** finds whether a program may set the speed, sets it, and goes back to 1 MHz for cycle-counted code (`c64.stable()`, the KERNAL's serial routines). From the Ultimate's documentation: `$D031` holds a speed index (bits 0-3) and turns badlines off (bit 7), only when the machine's Turbo Mode setting allows it, and reads `$FF` otherwise; the top speed is 64 MHz on the Ultimate 64 Elite-II and 48 MHz on the Ultimate 64. To check: the index table, which differs between two sources; what the C64 Ultimate's firmware does; the multiplexer's timing at speed.

Done when: an example uses each when it is there and runs without it, `reu` in VICE, and both on the developer's C64 Ultimate (the developer's check, since no emulator we use is known to have the turbo registers).

### Cartridges 1: standard C64 and Atari cartridges (after V2)

Decision 2026-12-13. Spec 8.4, 12.2 (C64 and Atari, "Cartridges"), 12.3. The `cartridge` line on the C64 and the Atari, for the plain board of each: `cartridge standard`. Built after P1, as additions to the C64 and Atari platform packages through the published interface (decision 2026-12-13, "platform packages first"): the first feature added to a package after P1, so it shows whether a package can grow without a compiler change. What the interface cannot express is reported to the spec session, not worked around in the compiler.

- **Output:** a `.crt` on the C64 (type 0; EXROM and GAME for 8 or 16 KB), a `.car` on the Atari (type 1 or 2, with its checksum). The size follows from the program; more than 16 KB is an error that names the banked board.
- **Startup:** the C64's `CBM80` header and vectors, IOINIT, RAMTAS's work without its RAM test, RESTOR, CINT, `cli`, RESTORE to `$FEBC` (check the KERNAL variables RAMTAS sets against the KERNAL listing, and that `chrout`, `getin` and `c64.set_kernal_irq` work); the Atari's header at `$BFFA` with option `$04` and an init `rts`.
- **Memory:** code and `data` in ROM, variables in RAM (C64 `$0800–$7FFF`; Atari from `$0700` to `$9C1F` or `$7C1F`); `data` placed at a RAM address copied by the startup code.
- **Boards on a platform with program files** (question 248 (f)): a board field for the RAM that holds variables (today `ram` in `memory` replaces `program`, so without it a board's variables go in its ROM), and no `header` for a cartridge build (today the BASIC line makes every board's build E0715). The interface gains both before the C64's and the Atari's boards are written.
- **Errors**, each with a test: a `program` line; a variable at a fixed address in ROM; a program over 16 KB; no `main`; an overlay area; the Atari's `io` imported; an unknown board or an option (the message lists the boards).
- **`grousy run`:** ROM mapped as ROM (a store does not change it), the C64 stand-ins for IOINIT, RESTOR and CINT; the whole portable suite passes for a cartridge build where it can (a `TestTarget` setting, or a test per feature: the coding session chooses and says which).
- **Examples:** `examples/c64/cartridge.grousy` (sprites from `data` copied to RAM, text through the KERNAL) and `examples/atari/cartridge.grousy` (a display list and a character set left in ROM).
- **A test that fails on the Atari** (the review of the benchmark snapshot, 2026-12-22): `AsmTests.Jump_vectors_never_start_at_the_end_of_a_page` fails with `GROUSY_TARGET=atari`, since its 142-byte zero-page array does not fit the Atari's 128 free bytes. It gets a smaller array on that target, or the `c64` trait.
- **The examples' header comments:** `examples/c64/levels.grousy`, `examples/apple2/files.grousy` and any other that gives commands name the files next to the source; a build of the examples' project writes them in `build/<build name>/`. Correct the commands.
- **Stale text the guide proofreading found** (2026-12-22): `grousy --help` says a project's files are "written next to its main file" (they go in `build/<build name>/`), and the hi-res comment in `platforms/apple2/apple2.grousy` shows a `memory` block (the build's `"memory"` in the project file since 2026-12-14). Correct both; the source comments in `src/` that still say "memory block" may follow. The header of `examples/c64/speedcode.grousy` gives `_cycle_plain` as 66 bytes and 29,537 cycles; `grousy bench` gives 64 and 29,534.
- **The skill:** the C64 and Atari pages name `cartridge standard` and what changes (VIC-II data in RAM; no DOS on the Atari).

Done when: both examples build at 8 KB and at 16 KB (the 16 KB build with padding `data`) and run, the C64's in VICE (`-cartcrt`) and the Atari's in Altirra on an 800 with 48 KB and an 800XL, with screenshots; the images' headers are checked byte for byte against the formats in tests; each error has a test; benchmarks and `SkillTests` unchanged unless the skill's pages move. After the merge the spec session writes the cartridge sections of guide chapters 6 and 7.

### Cartridges 2: banked cartridges, `magicdesk` and `atarimax` (after Cartridges 1)

Decision 2026-12-13. Spec 12.2 (C64 and Atari, "Cartridges"), 14.1. The banked board of each machine, both with no fixed bank, so they are built the same way: the resident program runs from RAM, copied by the startup code from bank 0 and the banks above the highest module bank, and modules are placed in banks 1 and up with `import m @ area[n]`.

- **`magicdesk`** (C64, `.crt` type 19): a `$8000–$9FFF` bank area, up to 128 banks, the size rounded up to a power of two; the first 9 bytes of every bank are the header; `platforms/c64/magicdesk` with `select(n)`. Check first that VICE and Kung Fu Flash (by its documentation) run 1 MB Magic Desk images; if VICE's limit is lower, the limit is VICE's, and the spec session records it.
- **`atarimax`** (Atari, the 1 MB AtariMax type that selects bank 0 at power-on, its number from Altirra's list): a `$A000–$BFFF` bank area, 128 banks always; the last 16 bytes of every bank are the stub and the header, as on `mmc1`; `platforms/atari/atarimax` with `select(n)`.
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
- The library: most of `platforms/c64` applies (VIC, SID, CIA, `sprites`, `scroll`, much of `io`). To settle: a C128 build searching `lib/c128/`, then `platforms/c64/`, then `lib/` (recommended), shared chips in their own folder, or copies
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
- **The loop counter's register chosen by cost** (decision 2026-11-30; smashy smashy gap 7): keep the counter in memory when X is worth more as an index next to `p[k]`. It needs a cost estimate for the whole loop, and a small edit could change all the loop's code (rule 4). When a program needs it and no simple rewrite works (guide 11.13).
- **Registers reused in the row-palette DLI's body** (decision 2026-12-08; Galaxy Stars gap 35): a `u8` local used as an index is stored and loaded again, and `v = x + 1` with x already in X compiles to `txa / clc / adc #1 / sta` where `inx / stx` would do. The body stays assembly meanwhile (decision 2026-11-21's rule). Optimizer work, with the run of stores below: after the first release. V2's C64 programs show the same (decision 2026-12-23): a hardware register read into a local, compared and stored, goes through memory with X and Y free, and a local copy of a `volatile` variable is loaded again at each use. V2's Atari programs add a parameter `using X` that is counted down in memory, and a value stored for a parameter in memory and loaded again. The third Atari program adds a constant stored while A is in use, which sends A's value through memory where `ldy #0` / `sty` would not (decision 2026-12-24). Two values that change places, `old = a[i]`, `a[i] = y`, `y = old`, go through memory twice, where a second register would hold one (decision 2026-12-24). In four of V2's first five programs, so a milestone of its own, designed after V2's Apple II and NES programs (decision 2026-12-23, "V2's second gaps").
- **A value kept in A across a run of stores** (decision 2026-11-21, question 181; gap 16): `ch + 1`, `ch + 2`, `ch + 3` chained with `adc`, where a known range (`ch` at most 252) shows no carry. What Galaxy Stars' tile and explosion drawing loses to the assembly. Larger optimizer work: after the first release, or when a program needs it.
- **No `cld` in a handler when nothing in the program sets decimal mode** (decisions 2026-12-05 and 2026-12-24; what is left of "control over an `interrupt fn`'s prologue", whose saving `saves` now gives, spec 6.3): 1 byte and 2 cycles in each interrupt. The compiler would have to know that no code it cannot see sets the mode, such as a ROM routine. The NES, whose CPU has no decimal mode, is in M29. When a program needs the 2 cycles.
- **Counting a `jsr`'s registers in an `interrupt fn`'s prologue** (decision 2026-12-07): today any `jsr` counts as changing A, X and Y (spec 6.3), so a handler that calls a part saves all three. Instead, a call to a compiled `fn`, `inline fn` or part counts the registers the callee and everything it calls change (no recursion, so the call graph is worked from its leaves); an `asm fn` or a routine at a fixed address counts all three less its `keeps`. About 10 cycles per interrupt per register not saved. Not needed for correctness anywhere; it moves the benchmarks' baselines, so it waits until after the first release. A handler that needs the cycles now lists its registers with `saves` (6.3, from V2 fixes 4; decision 2026-12-24).
- **`@ inpage`, and placing functions** (decision 2026-12-07): `@ inpage` places a function, a `data` item or a global `var` where the compiler would, but so that it does not cross a page (it moves to the next page only when it would straddle one), and functions also take `@ align(n)`, as `var` and `data` do (spec 4). `inpage` is a word only after `@`, like `zp`; the rules are `align`'s (no locals, not with an address or a region), and an item over 256 bytes is an error. The compiler fills the padding in front of a placed item with other items that fit, largest first; a function's size does not depend on its address, so the sizes are known before placing. For code, a cycle-counted loop's branches cost the same wherever it is; for data, `lda table,x` always costs 4 cycles, with less padding than `@ align(256)`. Built when a program needs it: a timed loop in a raster effect or a sample player, or a table read with `abs,x` in a frame-timed path; the stable raster routine is written so it does not need it. Three of V2's programs had a hot loop move across a page when something else changed (decision 2026-12-23); the report names such loops from V2 fixes 2 on, which shows how often this is wanted. V2's sixth program has one too (decision 2026-12-24).
- **More for the Atari's own screens** (decision 2026-12-23, "V2's second gaps"): a library form for display lists of several modes, `plot` and `clear` for bitmap modes as `apple2` has them, and a counter kept as digits on the screen (any platform). V2's third Atari program has no screen and so said nothing about it (decision 2026-12-24); it waits for a program that needs it.
- **An unpacker module** (decision 2026-12-24): an LZ unpacker for screens, levels and music, which many programs for these machines carry. Looked at again after V2's Apple II and NES programs.
- **Repeating a statement for constants** (decision 2026-12-23): a loop written out by the compiler because the source says so, such as one copy for each column of a screen inside a loop over rows. Today a generator does it, in assembly only (spec 4.1). Needs a design, and more than one program that wants it.
- **EasyFlash and saving to flash** (decision 2026-12-13): the C64's `easyflash` board (64 banks of 16 KB at `$8000` and `$A000`, 256 bytes of RAM at `$DF00`, a boot in Ultimax mode that switches to 16 KB mode before the KERNAL starts), and saving to the flash of EasyFlash and AtariMax cartridges (erase and write by sector, through a library module per board). The most used format for large new C64 releases; after Cartridges 2, when a program needs it.
- **More Atari cartridges** (decision 2026-12-13): the XEGS's bank-switched cartridges (an 8 KB window at `$8000`, the last bank fixed at `$A000`, so the resident program could run from ROM), SIC! (16 KB banks at `$8000` and `$A000`, flash), and a `dos` option on the `cartridge` line that boots a disk first so that `io` works. The developer may research which formats new Atari releases use and change Cartridges 2's choice of AtariMax before it is built.
- **Overlays and raw ROM files in cartridge builds** (decision 2026-12-13): loading overlays from disk in a cartridge program, and a raw `.bin` beside the `.crt` or `.car` for burning EPROMs (VICE's `cartconv` converts meanwhile).
- **The rest of MMC1** (decisions 2026-11-14, 2026-11-22): CHR banks, mirroring set at run time, and a battery for saves. The minimal board is the MMC1 milestone (`docs/roadmap-archive.md`).
- **A small ProDOS file loader in the `apple2` module** (decision 2026-11-30, question 197): it takes the path, the 1 KB file buffer, the address and the size, so a program can use memory that is free only during the load, as smashy smashy's `title.load()` does. `io` keeps its own buffer. Scheduled when a second program needs it.
- **Raw NES binaries** (decision 2026-11-30): a NES main file with `export` and no `main` builds a binary with no iNES header. It is included when another ROM is built (such as a sound driver for a program not written in Grousy), not loaded at run time, or is a step towards a music file such as NSF. Until it is built, such a program is an error (MMC1 follow-up); Grousy programs share code by importing modules. A future feature the developer wants. A spec session settles it first: the output format (raw bytes, NSF or both), where the code goes and whether it can be in a bank, which RAM and zero page it may use next to the host's, how initial values are copied from ROM, and what the board, the startup code and the vectors mean for it. Replacing the error breaks no program that builds. The Famicom Disk System loads files from disk, so it would be a target of its own, not part of this; it is not planned.
- **Atari RAM banks** (decision 2026-11-13): a spec session settles them, reusing the NES session's bank syntax: the 130XE's four 16 KB banks at `$4000–$7FFF`, selected through PORTB, with separate CPU and ANTIC access (bits 4 and 5), and perhaps the larger third-party expansions that extend the scheme. Cartridges were settled on their own (decision 2026-12-13, Cartridges 1 and 2).
- **Overlays loaded from an REU, and GeoRAM** (decisions 2026-11-13, 2026-12-24): the REU as a place overlays are loaded from (8.5), and GeoRAM (a 256-byte window at `$DE00`). Not bank switching: the 6502 cannot run code or read data in the REU directly. Scheduled with or after EasyFlash. The `reu` module itself is in "C64 Ultimate" above.
- **More for the C64 game kit** (decision 2026-12-24): `music`, a player for tunes exported from a tracker such as GoatTracker, sharing the SID's voices with `sfx`; `tiles`, maps built from blocks of 2 x 2 characters or larger; and the kit's modules for the other platforms, each with its own hardware part. When a game needs them.
- **Struct data from JSON files** (the developer's idea, 2026-12-25): something like `data waves: [Wave; _] = include_json("waves.json")`, so that levels, enemy waves and tables are kept in files that people and tools edit, and the compiler fills the structs from them. Unlike `include_bytes` into a struct ("Game fixes 1"), it matches fields by name, checks types and ranges with an error at the line in the JSON file, and fits every array layout, since it gives values and not bytes. To settle: names of constants and `enum`-like values, text and its encoding, fields left out, a list's length taken from the file, and whether a `const fn` can read the file, which is spec 4.1's "Reading files from compile-time code". It costs nothing at run time. Looked at with the art import of "C64 game kit 1", which asks the same question, or when a program needs it.

After the compiler is complete (far off, not planned):

- A standalone assembler extracted from Grousy: the asm syntax, `emit` generators, the memory block and the listing, for `.asm` files with no Grousy code
