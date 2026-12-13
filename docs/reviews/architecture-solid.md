# Review: Architecture review: SOLID

Roadmap item "Architecture review: SOLID" (decision 2026-12-13). Read on `main` at `450840b`, not a branch. The brief in `docs/roadmap.md` replaces the usual branch checks: findings ranked, each with a recommendation, no code changed. Line numbers are from `450840b`.

## Verdict

Verdict: not ready

- The review is done; the milestone is not. Its done-when needs the spec session to sort the findings, so the next step is a spec session, not a coding session.
- Nothing here is a defect that must be fixed. Each finding is a recommendation, marked **suggestion** in the format the review session uses. Three are "do it" now (1-3), one is "do it" in a small form (4), seven go to the platform packages design or P1 (5-11), three are front-door changes for the spec session to decide (12-14), and one is "leave" (15).
- The code is in better shape than a solution-wide SOLID review would usually find. The checker and the code generator never test which platform they are on, the backend sees only an `InstructionSet`, and output formats and machines are already subclasses chosen by the platform. The real costs are at the boards, the platform registry and folders, and `grousy run`'s loop, which are what P1 and the cartridges will change.
- `dotnet test` on `main` passes (see "Tests" below).

## Findings, ranked

Ranked by benefit against lines moved. "Fold into P1" means: give it to the platform packages design as an input, and build it as part of P1 (or of the cartridges after it), not in the cleanup.

### 1. The default platform is written in three places — suggestion, do it

- **Where:** `GrousyCompiler.cs:138` (`Check`) and `:202` (`CompileHere`): `platform ?? DefaultTarget(source) ?? Platform.C64`; `Server/Workspace.cs:119`: `... : Platform.C64`. (The tests' `TestTarget.Default` is a fourth, out of scope.)
- **Principle:** open/closed, a small case: the fallback target is a fact about the set of platforms, decided in three places.
- **Change:** one `Platform.Default` (later the registry's default, finding 6), used by all three.
- **Benefit:** changing the fallback, or making it the package registry's, touches one line instead of three in two files.
- **Cost:** 4 lines; no risk.

### 2. "Is this address volatile?" is asked in two halves — suggestion, do it

- **Where:** `Semantics/MemoryLayout.cs:58` (`IsVolatile`: only the memory block's `volatile` lines) and `Platform.cs:82` (`IsVolatile`: only the platform's areas). `Checker.Placement.cs:66` asks both; `Checker.Placement.cs:75` asks only the platform, and `Checker.cs:243` (`MarkFixedGlobals`) asks only the layout later, so a fixed-address variable gets the full answer from two passes in two files.
- **Principle:** single responsibility: `MemoryLayout` is "what the program may use of the machine's memory" and already copies in the platform's zero page and program area (`MemoryLayout.Default`, `Build`), but not its volatile areas.
- **Change:** `MemoryLayout` holds the platform's volatile areas too, and its `IsVolatile` answers for both. The three call sites ask it alone.
- **Benefit:** one question in one place. A new rule about volatile memory (a board's registers, a cartridge's I/O area) is added once, and no caller can forget half of it.
- **Cost:** about 10 lines. Rule 1's comparison catches any difference in which variables are volatile, since that changes the code.

### 3. The step loop is written three times — suggestion, do it before P1

- **Where:** `Tools/Runner.cs:107-155` (`grousy run`, `grousy bench`); the tests' `Harness/Run.cs:61-96`; the tests' `Harness/Library.cs:77-97`. The stand-in call with its `rts` (identical 4 lines in all three), `Machine.AfterStep`, the index check and the IRQ timer are repeated. Known debt: `docs/status.md:2005`, R6 suggestion 4, R8 finding 6, accepted for after the release.
- **Principle:** single responsibility and open/closed: how a machine runs a program is one job, and a change to it (P1's stand-ins as 6502 code with host calls, a machine whose chips raise interrupts) has to be made in three loops, two of them in the tests.
- **Change:** one loop in `src/` (in `Tools/`, beside `Runner`) with the hooks the harness needs: traps before a stand-in, a stop condition (`until`), a wrapped bus, and a bus that raises IRQs and NMIs (today `IIrqSource` and `INmiSource` are in the tests, used by `C64Chips` and `AtariChips`). `Runner.Run`, `Run` and `Library` become set-ups around it. The harness keeps its own failures (`XunitException`), so no assertion changes (rule 2).
- **Benefit:** P1's stand-in change and any new interrupt source touch one loop instead of three. The chips the tests model could then run under `grousy run` too.
- **Cost:** about 150 lines moved, from the tests into `src/`. This is the emulator's instruction loop, so rule 4 applies: measure instructions per second on a long `grousy run` before and after, and keep the per-step hooks as plain null checks, not delegates called on every step when none is set.

### 4. File reads go around the loader's own seam — suggestion, do it (small form)

- **Where:** `ModuleLoader` has a seam for files (`Semantics/Module.cs:191-196`, `SourceFiles` over `openFile`), but `Module.cs:156` (`Directory.GetFiles` for the file name's case), `Module.cs:171-172` (`Directory.Exists`, `GetDirectories`) and `Checker.Declarations.cs:613` (`File.ReadAllBytes` for `include_bytes`) read the disk directly.
- **Principle:** dependency inversion: the checker reads the file system itself.
- **Change:** give `SourceFiles` the four reads it lacks (bytes, the name as on disk, a folder's subfolders, whether a folder exists), pass it to the checker for `include_bytes`, and create it in one place, the driver (`GrousyCompiler.Checking`). A `Compile`/`Check` overload that takes it may follow (allowed by the brief), but the cleanup does not need to add one.
- **Benefit:** every file read of a compile goes through one object. The language server, which already supplies open buffers, then covers every read. A test can give a module tree or an `include_bytes` file without a temporary folder (59 test files write files today, 129 writes), though moving them is not part of this finding.
- **Cost:** about 40 lines. Errors E0363, E0594 and E0596 keep their texts; rule 1's `--json` corpus should include one of each.

### 5. A board's behaviour is spread over six files as flag tests — suggestion, fold into P1 and the cartridges design

- **Where:** `Cartridge.cs` describes a board as data with NES-shaped members (`Mapper` is the iNES mapper number, `ChrRom`, `Board.Mirroring`, and `Cartridge.VerticalMirroring`). Its behaviour is in branches elsewhere: `Output/Ines.cs` tests `Board.SerialRegisters` 8 times (lines 54, 85, 174, 192, 203, 246, 294) and `BankArea`, `ChrRom` or `WorkRam` 14 times; it also holds MMC1's register addresses and setup (`Ines.cs:37-39`, `SetUpMmc1`, the reset stub). `Tools/NesBus.cs` tests the mapper number 5 times (lines 92, 98, 208, 210, 221). `Tools/NesMachine.cs:147` names UxROM and MMC1 in the help. `MemoryLayout.cs:81-90` gives every board the NES's mirroring options. `Checker.Banks.cs:50` and `MemoryLayout.cs:85` test `SerialRegisters`. MMC1 is named in 9 C# files.
- **Principle:** open/closed: a new board edits branches in `Ines.cs`, `NesBus.cs`, `MemoryLayout.cs` and the help, besides adding its description. `InesBuild` also has four jobs (NES startup, MMC1's setup and stub, the iNES file, the report), which is single responsibility.
- **Change (for the design):** a board as one object that holds its options, its startup steps and stubs, its file layout, and its bank register's model for `grousy run`. The iNES file and the NES startup then ask the board. Cartridges 1 and 2 need this anyway: the C64's and the Atari's boards have no mapper number or mirroring, a different file (`.crt`, `.car`), and their own startup and per-bank bytes (roadmap, "Cartridges").
- **Benefit:** a new board touches its own class and its library module, instead of 4-6 files.
- **Cost:** about 300 lines moved in `Ines.cs`, `NesBus.cs` and `Cartridge.cs`. Not worth doing before the design settles what a board is in a package (data, or plug-in code).

### 6. The core reads the static platform list — suggestion, fold into P1

- **Where:** `Platform.All` and `Platform.ByName` are static. Besides where a name arrives (the CLI, `Cli.Options.cs:123`; the language server's target list, `LanguageServer.cs:195`), they are read inside the pipeline: `Semantics/Module.cs:177` (E0597 looks through the other platforms' folders), `Module.cs:188`, `Semantics/Checker.cs:195-196` (an unknown `default target` name), `GrousyCompiler.cs:170`, and `Server/Workspace.cs:83, 117-119`.
- **Principle:** the brief's line between an extension point and a service locator: the registry is fine where the name arrives; a class fetching it from a static is not.
- **Change (for P1):** the platforms installed (a catalogue made once from the packages) are passed from the CLI and the language server through the driver to the loader and the checker. `Platform.All` goes.
- **Benefit:** P1's done-when says "no list of platforms in the compiler". Today that list is reached from six places in four files; after this, from one parameter.
- **Cost:** about 30 lines, mostly signatures. Small, but done now it would be redone by P1's loading, so it belongs there.

### 7. Which folder belongs to which platform is decided four ways — suggestion, fold into P1

- **Where:** `Semantics/Module.cs:187-188` (`PlatformOfFolder`, full path, `Platform.ByName`); `Module.cs:171-175` (any subfolder of the library is a platform's, by folder name); `Module.cs:199-205` (`InLibrary`); `Server/Workspace.cs:83` (its own `PlatformOfFolder`, without `GetFullPath`) and `Workspace.cs:158-163` (`LibraryFor`: a folder named `lib`).
- **Principle:** single responsibility: the layout of the library and of platform folders (spec 2.2) is one fact, held in two classes in four forms.
- **Change (for P1):** one class for the layout: a platform's library folders (with a package that extends another, the design's `c128` over `c64`), whether a folder is a platform's or the library's. The loader and the workspace ask it.
- **Benefit:** P1 moves the libraries to `platforms/<name>/`, which changes exactly these rules. Then it changes one class instead of five functions in two files, and the compiler and the language server cannot disagree about a folder.
- **Cost:** about 60 lines moved.

### 8. `Platform` holds four consumers' data and depends on `grousy run` — suggestion, fold into P1 (one step may come first)

- **Where:** `Platform.cs:76` (`NewMachine`, a `Func<..., Tools.Machine>`) and lines 136, 169, 199, 231 construct `Tools.C64Machine`, `AtariMachine`, `Apple2Machine` and `NesMachine`. So the target description, which the checker reads, depends on the emulator. Its members serve four readers: the checker (`ZeroPage`, `RamEnd`, `VolatileAreas`, `DefaultEncoding`, `Cpu`, `Boards`, `CartridgeRequired`, `Title`), the build (`Header`, `LoadAddress`, `Format`, `PrefixModule`), the label file (`Labels`), and `grousy run` (`NewMachine`, `Rom`), plus the help (`Description`). `CartridgesPlanned` (`Platform.cs:54`) is a flag for one interim message.
- **Principle:** interface segregation and dependency inversion.
- **Change (for the design):** the design's own split. The package description holds the machine's facts, the emulator profile holds the label format (as the design notes already say), and the machine for `grousy run` is chosen by the platform's name from what `Tools` has (or from the package's stand-ins). One step could come before P1 if the spec session wants it: move the name-to-machine table into `Machine.For`, so `Platform` no longer references `Tools` (about 20 lines).
- **Benefit:** the design starts from a description with no code in it, which a JSON file can hold. `Platform` stops depending on the emulator.
- **Cost:** decided by the design.

### 9. Label places are packed into flag bits that only Mesen's format reads — suggestion, fold into P1 (emulator profiles)

- **Where:** `LabelFormat.cs:361-366` (`PrgRom`, `ChrRom`, `WorkRam`: bits above an offset in an `int`) and `LabelFormat.cs:396-404` (Mesen's line decodes them); `Output/Ines.cs:340-352` (`LabelPlaces` encodes them); `OutputBuild.LabelPlaces` returns `Func<string, int, int>`.
- **Principle:** open/closed: the place of a label (CPU address, offset into PRG ROM, CHR ROM or the board's RAM) is NES knowledge, written as magic bits that one label format decodes.
- **Change (for P1):** a label's place as a small record (memory, offset) that a profile's label-line template renders.
- **Benefit:** P1's done-when needs a second NES emulator's labels (FCEUX or Nestopia). With a record, that is one template. With the bits, it is a second decoder.
- **Cost:** about 40 lines.

### 10. NES-only members in the generic run API — suggestion, fold into P1

- **Where:** `Machine.Load(program, ram, buttons)` (`Tools/Machine.cs:68`) takes the NES's pads on every machine; `RunOptions.Buttons` (`Runner.cs:20`); `RunResult.Nes` (`Runner.cs:68`) and the harness's `Run.Nes` (`Harness/Run.cs:26`) cast `Machine as NesMachine`; `NesChips` casts its inner bus to `NesBus` (`Harness/NesChips.cs:34`). `Machine.Screen(Ram)` returns a PPU address on the NES (`NesMachine.cs:177`), not one in the `Ram` it is given.
- **Principle:** interface segregation and Liskov: callers check the concrete machine type, and one base member means a different memory on one machine.
- **Change (for P1):** a machine's inputs as an object that machine reads (pads, a joystick, keys), and its chips reached through one typed accessor instead of a cast per caller.
- **Benefit:** a machine from a package can take input and show its chips without new members on `RunOptions`, `RunResult` and `Machine`, and without new casts.
- **Cost:** about 50 lines, plus the tests' set-up where they pass `buttons` (rule 2).

### 11. The compile help describes each platform's files by hand — suggestion, fold into P1

- **Where:** `Tools/Cli.cs:66-78`: "On the Atari the program is `<output>.xex` and the labels `<output>.lbl` ..." for each platform. The paragraph about `grousy run` beside it is already built from the machines (`Cli.cs:178-189`, review R6 suggestion 3).
- **Principle:** open/closed: a new platform edits this string.
- **Change (for P1):** the sentence comes from the platform's format and its emulator profile (the extension, and how the emulator loads the labels). The text can stay as it is, which keeps the CLI's output the same (rule 5).
- **Benefit:** a package platform shows up in `--help` without a compiler change, as P1 requires.
- **Cost:** about 20 lines.

### 12. Front door: almost every type is public — suggestion, for the spec session (rule 5)

- **Where:** `Grousy.Compiler` declares 248 public types in 81 files (Syntax 93, Backend 53, Semantics 41, Tools 23, Server 12, CompileTime 11, and others). Its only other user in the solution, `Grousy.Cli` (`Program.cs`), uses `Cli.Run`, `LanguageServer.Run` and `GrousyCompiler.DefaultLibraryDirectory`. The tests already see internals (`InternalsVisibleTo`, `Grousy.Compiler.csproj:14`).
- **Principle:** interface segregation at the assembly's edge: nothing marks what is published.
- **Change:** make internal what is not the front door. The front door is `GrousyCompiler`, `CompileResult`, `CheckResult`, `CompileError`, `Platform`, the `Tools` and `Server` entry points, and whatever the design publishes. This is a mechanical change with no test changes.
- **Benefit:** P1 publishes an interface with a version number, and the design may add a .NET plug-in tier. What is public then becomes a promise, and should be decided rather than inherited. The change also shows what the language server and the tools really need from the core.
- **Cost:** small edits in many files. Decided by the spec session, best before P1's design fixes the interface.

### 13. Front door: `Compile` and `Check` take 8 and 7 optional parameters, in different sets — suggestion, for the spec session

- **Where:** `GrousyCompiler.cs:119-121` and `:134-135`. `warnLibrary` and `optimize` are only on `Compile`, and `openFile` only on `Check`. The tests make 302 `Compile` calls and 16 `Check` calls.
- **Principle:** interface segregation: two lists of loose parameters that will grow together. Findings 4 and 6 each add a dependency, which would mean a ninth parameter on both.
- **Change:** one options record for both (platform, paths, limits, warnings, optimizer, files). Built in its own milestone, with the tests' calls changed mechanically, as the brief requires for the front door.
- **Benefit:** a new dependency or setting is one member, not two signature changes. `Check` and `Compile` cannot drift apart.
- **Cost:** 318 call sites in the tests, mechanical.

### 14. Front door: `CompileResult` carries what only `grousy run` reads — suggestion, for the spec session

- **Where:** `GrousyCompiler.cs:24-79`, 25 members. `BankWindow`/`PlaceOf`, `SetsIrqVector` and `TextEncoding` are read only by `Tools/NesMachine.cs` and `Runner` (no test reads them). `VariableInfo.InChr` and `VariableInfo.Of` (internal) serve the tools.
- **Principle:** interface segregation: each new machine need adds a member to the result every caller sees.
- **Change:** group what a run needs (entry, halt, sections, bank window, IRQ vector, text encoding) in one member the machines read.
- **Benefit:** with finding 10, a package machine's needs stop reaching the front door.
- **Cost:** few test changes (`Entry` 20 uses, `HaltAddress` 14), so it belongs with finding 13's milestone if the spec session takes it.

### 15. Source texts in a thread-static table — suggestion, leave

- **Where:** `Syntax/SourceTexts.cs:9` (`[ThreadStatic]` dictionary), written by `Parser.cs:38` and read by `CompileError`'s constructors (`Syntax/Lexer.cs:65, 84`) to give an error its range. The language server parses on its own thread (`Server/Navigator.cs:221`, `Server/Outline.cs:14`), so the table there keeps one entry per file it was asked about, never cleared.
- **Principle:** dependency inversion: global state that an error's range depends on.
- **Why leave:** 634 `new CompileError(` sites rely on it. The clean form, filling a missing end where errors are collected (`ErrorList`, the driver's catch) from the modules' texts, touches the `--json` ranges every tool reads, for no gain a user sees. The server's table is bounded by the number of files. Worth doing only when the error type changes for another reason.

## Fine as it is

**Tier 1, the platform boundary.** No code in the checker, the code generator or the tools tests which platform it is on. Outside `Platform.cs`, `Platform.C64/Atari/Apple2/Nes` is named only as the default (finding 1), and there are no `if (platform == ...)` tests at all. Everything else is a property of the platform. CPU variants are data (`InstructionSet`: opcodes plus `DecimalMode` and `IndirectJumpWrapsInPage`). The backend receives only an `InstructionSet` (`CodeGen.cs:66`), and the 65C02 adds an enum value, a set, and the new instructions' execution in `Cpu6502`, with no branches elsewhere. Output formats are the extension point that review code-quality-syntax 6 asked for: `OutputFormat` and `OutputBuild` subclasses, with no test of the format in the `Builder`. `CharEncoding` and `LabelFormat` are named data. `Machine` subclasses keep their stand-ins in lists (`OverlayDisk` and `TextScreen` are shared), and `Cpu6502`'s `IBus` with `Attach` is a good seam: the tests' chips wrap it. `Apple2Rom` is the one list of the ROM addresses that the startup code and the stand-ins share.

**Tier 2, the edges.** The driver is the one place that creates and wires the stages: `Checking` makes the loader and the checker, and `Builder` makes `CodeGen`, the allocator, the assembler and the output build. Nothing deeper calls `new` on a platform, output or machine. The CLI takes its two `TextWriter`s (`Cli.Run`, used by the tests' `Command.Grousy`). The language server takes a send action and its transport is `JsonRpc` over streams, so both are testable without a process. No clock or console is used below `Program.cs`. `Diagnostics`, `JsonOutput`, `LineTable`, `IndexChecker` and `Bench` each do one job. `Builder`'s report and interface module are partial files and helpers of the build that reads their state, which is fine.

**Tier 3, the core.** Apart from `SourceTexts` (finding 15) there is no static mutable state: the static collections are read-only keyword and builtin tables. `CheckedProgram` is the checked program, not a context for anything to pull from. The per-pass contexts (`BodyContext`, `FunctionContext`) are private to their pass. The interpreter uses the checker's static constant helpers, which is shared arithmetic, not coupling. No class found mixes unrelated jobs.

## For the spec session, outside the ranking

- **The tests' chips as a start for "hardware that is more than memory".** The tests model more of each machine than `grousy run` does: `C64Chips` and `FakeVic` (raster IRQs, bad lines), `AtariChips` (vertical blank and display-list NMIs), `NesChips`, and `Apple2Chips`. The design's open question, whether simple devices can be declared as data and what needs a plug-in, can be answered from what these needed. Finding 3's loop would let a package machine use them.
- **Board as data or code.** Finding 5 shows that a board today is about one third data (areas, sizes) and two thirds behaviour (startup, stubs, register model). Whether a package can describe MMC1 without C# is the cartridges' main design question.

## Questions for the spec session

None. No behaviour found while reading looked wrong.

## Tests

`dotnet test` on `main` at `450840b`: Grousy.Compiler.Tests 12497 passed, 0 failed, 19 skipped (the emulator screenshot checks), 3 min 6 s. The review changed no code, so this is the baseline the cleanup starts from.

## The developer's response (2026-12-13)

The developer agreed with the review's recommendations for the three front-door findings, for the spec session to record:

- **Finding 12** (types made internal): in the cleanup milestone, with findings 1-4, before the platform packages design.
- **Finding 13** (one options record for `Compile` and `Check`): a milestone of its own after the cleanup and before P1, with the tests' calls changed mechanically and nothing else.
- **Finding 14** (`CompileResult`'s run-only members): folded into P1, with finding 10.

Proposed order: the cleanup (1-4, 12), then the front-door milestone (13), then the platform packages design (input: 5-11, 14), then P1. Findings 5-11 and 15 are not yet sorted.

## Done when

- [x] `docs/reviews/architecture-solid.md` on `main` with the findings ranked, each with its recommendation (15 findings; "fine as it is" for each tier)
- [ ] The spec session has sorted them
