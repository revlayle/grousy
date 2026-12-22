# Grousy: a programming language for 6502 processors

Grousy is a small, readable language that compiles to efficient 6502 machine code. The compiler is written in C# and has its own assembler and 6502 emulator. The first target is the Commodore 64; Atari 8-bit, Apple II and NES follow, in that order, for the first release. The Commander X16 and the Commodore 128 (native mode) come after the release.

## Key documents

| File | What it is | Owner |
|---|---|---|
| `docs/spec-v0.md` | The language specification. The source of truth for language behavior. | spec session |
| `docs/decisions.md` | Design decisions and their reasons. Read before proposing a language change. | spec session |
| `docs/roadmap.md` | Milestones to do: scope, spec sections, "done when" criteria. | spec session |
| `docs/roadmap-archive.md` | Finished milestones. Search it; do not read it whole. | spec session |
| `docs/status.md` | Current state, handoff notes, known limitations, questions for the spec session. | coding session |
| `docs/status-archive.md` | Status entries of merged milestones. Search it; do not read it whole. | coding session |
| `docs/reviews/` | Review findings, one file per milestone. | review session |
| `docs/guide/` | User guide in chapters (index: `docs/guide/README.md`): the language, the compiler, each machine, and the developer guide (chapter 10, how programs behave), with examples. | spec session |
| `docs/workflow.md` | How the spec, coding and review sessions work together. | spec session |

Each session edits only the files it owns (see `docs/workflow.md`). Start a session with `/spec`, `/code`, `/review` or `/merge`, or run the code and review loop unattended with `/cycle` (`tools/cycle.ps1`).

## Layout

```
src/Grousy.Cpu/          instruction set table, encoder, cycle-exact 6502 emulator
src/Grousy.Compiler/
  Syntax/                lexer, AST, parser
  Semantics/             symbols, types, checker (names, types, constant folding, call graph)
  CompileTime/           interpreter for const fn and code generators (values, emit)
  Backend/               code generator, allocator (zero page, shared frames), assembler
  Output/                writing the program files and cartridge images
  Plugins/               loading a package's plug-in
  Projects/              grousy.json and platform.json
  Server/                the language server (grousy lsp)
  Tools/                 agent tools: --json diagnostics, .lines table, grousy run, grousy bench, grousy platform
  Platform.cs            a target machine's description, read from its platform.json
  GrousyCompiler.cs      driver: source -> .prg, listing, labels, report
src/Grousy.Cli/          `grousy` command-line tool
src/Grousy.Plugins/      the published plug-in interface; Grousy.Plugins.Core and .Nes are the built-in plug-ins
lib/                     standard library source (.grousy), the portable modules; copied to lib/ next to the compiler
platforms/<platform>/    the built-in platform packages: platform.json, startup files, the platform's library modules
labels/                  the built-in label file formats
tests/Grousy.Cpu.Tests/  CPU tests, including Klaus Dormann's 6502 functional test
tests/Grousy.Compiler.Tests/  end-to-end tests: compile, run in the emulator, check memory
  Source/ ... Tools/       one folder per spec section (Source 2, Types 3, ..., Compiler 13, Tools 13's tools)
  Programs/ Benchmarks/ Harness/  the examples and ports, the benchmarks (13.2), the test helpers (Run, Expect, Listing, TestTarget)
examples/c64/            example .grousy programs for the C64
examples/atari/          example .grousy programs for the Atari
.claude/commands/        session commands: /spec, /code, /review, /merge, /cycle
tools/cycle.ps1          runs /code and /review in a loop, unattended (docs/workflow.md)
.claude/skills/grousy/   the Grousy skill for coding agents (checked by SkillTests)
.claude/skills/grousy-emulators/  running programs in VICE, Altirra, AppleWin and Mesen; its scripts/ (checked by EmulatorSkillTests)
.claude-plugin/          plugin.json and marketplace.json: the repository as a Claude Code plugin
```

## Commands

```
dotnet build
dotnet test                                              # all tests: about 2-5 minutes on the developer's PC, about 4-8 on GitHub's Linux runner, depending on how busy the runners are
dotnet run --project src/Grousy.Cli -- --target c64 examples/c64/border.grousy  # writes .prg, .lst, .vs next to the source
```

To run, debug or screenshot a program on a real machine's emulator, use the `grousy-emulators` skill (`.claude/skills/grousy-emulators/`: a page per emulator, and the screenshot scripts in its `scripts/`, which the `GROUSY_REAL` checks use too).

On this machine:

- **VICE** 3.9: `C:\Vice\bin\x64sc.exe`.
- **Altirra** 4.40: `C:\Altirra\Altirra64.exe`, in portable mode (settings in `C:\Altirra\Altirra.ini`). Run Altirra checks one at a time: copies starting together conflict over the `.ini`. No OS ROM images are registered yet, so checks use AltirraOS (`/kernel:default`); once the OS-B and XL OS images are registered (Configure System, Firmware), check with `/kernel:osb` on the 800 and the XL OS on the 800XL.
- **AppleWin** 1.32.1.0: `C:\AppleWin\AppleWin-x64.exe`, with `-conf C:\AppleWin\AppleWin.ini` (portable; the `.ini` leaves slot 0 empty, so a II+ needs `-s0 languagecard`). The ProDOS 2.4.3 boot disk is `C:\AppleWin\ProDOS_2_4_3.po`.
- **CiderPress II**: `C:\Program Files\CiderPress\cp2.exe` (ProDOS disk images; `Manual-cp2.md` beside it).
- **Mesen** 2.1.1: `C:\Mesen\Mesen.exe`, in portable mode (settings in `C:\Mesen\settings.json`, with scripts' file access on).
- **FCEUX** 2.8.1: `C:\FCEUX\fceux64.exe` (the NES; for checking its `.nl` label files, decision 2026-12-16). Its settings go in `C:\FCEUX\fceux.cfg`, written when it closes normally (not when its process is killed).

The scripts find these on `PATH` or take their path (`-Altirra`, `-AppleWin`, `-Mesen`, `-Cp2`, `-Prodos`); the `GROUSY_REAL` checks put these folders on the scripts' `PATH`. From Git Bash, put `MSYS_NO_PATHCONV=1` in front of a command with `/` switches (Altirra's), or run it from PowerShell.

## Design rules

These come from the spec and `docs/decisions.md`. Apply them to every change.

1. **Cost is visible.** Operators compile to a short, fixed instruction sequence. Anything that needs a loop or a runtime routine is a library function call, never an operator.
2. **Restriction is acceptable.** If a feature cannot compile to efficient code, leave it out.
3. **One meaning per symbol and keyword.** Exceptions: unary `+`/`-`, and assembly blocks.
4. **Predictable code shapes.** Spec section 11 lists the intended output for each construct. Generated code must match it or be shorter.
5. **No recursion, no stack frames.** Every variable has a fixed address; functions that never run at the same time share memory.

## Coding conventions

- Keep methods under about 100 lines, a guideline rather than a rule. Readability comes first: never split a method only to get under 100 lines, since a long `switch` or a lookup may read best whole. List each longer method, with the reason, in `docs/status.md` (Known limitations) and name it in the session's report to the developer. Over 300 lines is almost always wrong: split it, unless it is a single `switch` or lookup that reads best whole. The hard maximum is 500 lines: a method that long is always split, and a lookup that long becomes a data table (an array or dictionary) instead of code.
- Every language feature gets end-to-end tests in `tests/Grousy.Compiler.Tests` that compile a program, run it in the emulator (`Run.Program`) and check memory. Test edge values (0, 255, 256, -128, wrap-around) and compare against results computed in C#.
- A new test file goes in its spec section's folder. A test that names a C64 fact (an address, a cartridge) gets `[Trait("Platform", "c64")]`; the rest pass with `GROUSY_TARGET` set to each platform.
- Every public name in the standard library (`lib/` and `platforms/`) has a `///` comment (decision 2026-12-12), and `DocCommentTests.The_library_uses_doc_comments` checks it. A function's comment has a description, an `@param` for each named parameter (register parameters included) and `@returns` when it returns something. A `bool` result or parameter says what true means. An `asm fn` also says what it changes that its signature does not show: memory it writes, the decimal flag, interrupts, zero page it uses. The text says what a value means, with units or a range where that helps (a count of bytes, a row 0-24); it does not repeat the name or the register, which the signature shows.
- Every new compile error gets a test, in the feature's test file (`AsmTests`, `PointerTests`, ...), or in `ErrorTests.cs` for errors with no feature file (lexer, parser, general type errors). Error messages say what is wrong, then how to fix it in a sentence that starts with a verb from `Diagnostic.FixVerbs` (Use, Write, Remove, ...); `grousy --json` reports that sentence as the suggestion.
- When code shape matters, check the listing (`result.Listing`) in a test.
- A spec keyword that is not implemented yet must give "'x' is not supported yet", not a confusing parse error.
- No new NuGet dependencies without asking.
- Keep source files under about 1,000 lines. When a class grows past that, split it into partial class files by area, named `Class.Area.cs` (e.g. `Checker.Asm.cs`).
- `BenchmarkTests` fails on any change in bytes or cycles, better or worse. Rewrite the baseline (`GROUSY_UPDATE_BENCHMARKS=1 dotnet test`) in the same commit as the change that caused it, and give the old and new totals in the commit message.
- `SkillTests` fails when the skill's examples or tool outputs change (addresses, cycles). Rewrite them with `GROUSY_UPDATE_SKILL=1 dotnet test --filter SkillTests` in the same commit as the change that moved them, read the diff, and fix any prose that no longer matches. Listing excerpts (```` ```lst ````) are updated by hand.
- Commit messages: a short summary line, then what changed and why.
- User-facing documentation is written in ASD-STE100 Simplified Technical English, with the `ste-writing` skill: every change to the guide (`docs/guide/`), and the root `README.md`. Lint the changed text with the skill's `scripts/ste-lint.py` before and after, and give both scores in the commit message. Code, commands and quoted messages are not rewritten. The linter counts a possessive ("the C64's") as a contraction; ignore those hits.
