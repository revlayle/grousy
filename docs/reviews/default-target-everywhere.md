# Review: `default-target-everywhere`

Branch `default-target-everywhere` (one commit, `765784e`, from `main` at `cedcd1c`). A small task with no milestone: `default target <machine>` in every single-machine main file, so the language server opens each for its machine (the developer saw VS Code open the NES examples as the C64).

Verdict: ready

The change is ten one-line additions and two tests. Every main file in `examples/nes/`, `examples/apple2/` and `validation/<machine>/` now names its machine. The line sits after the imports, or after the memory block where there is one, as in the C64 and Atari examples (question 223). `validation/all/` is correctly left alone, since its shared `main.grousy` builds for four machines. No code changes, so the generated code cannot change; `BenchmarkTests` and `SkillTests` pass unchanged. `dotnet test` passes on the branch (12,454 compiler tests passed, 19 skipped; 51 CPU tests).

Checked by hand: `grousy --check` with no `--target` accepts `examples/nes/hello.grousy`, `examples/apple2/hello.grousy` and `validation/c64/bars/src/main.grousy`. `--check --target c64` on `validation/atari/rainbow/src/main.grousy` still gives the import error for `atari`, so `--target` still overrides the line. `examples/apple2/greet.grousy` (the overlay) has no `fn main` or `export`, so it is correctly left without the line; a `default target` there would be E0265.

## Findings

### 1. Suggestion: question 225 is still open in `docs/status.md`, but the branch has answered it

`docs/status.md`, "Questions for the spec session", item 225 still asks whether `examples/apple2/` and `examples/nes/` should get `default target`, and says they are left without it. The branch adds the line to both, at the developer's request (the status's "Task" line). The question should say it was answered by the developer's request (and built on this branch), so the spec session does not decide it again or record a decision that contradicts the examples. Decision 221 in `docs/decisions.md` also names only the C64 and Atari examples; that is the spec session's file, so the status note is the right place to flag it.

## Checklist

There is no roadmap milestone; the task's own scope, from `docs/status.md`:

- [x] The NES examples (`caves`, `hello`, `scroll`) name `nes`.
- [x] The Apple II examples (`files`, `hello`, `hires`) name `apple2`; the overlay `greet` does not (it is not a main file).
- [x] The single-machine validation programs (`valley`, `picture`, `rainbow`, `bars`) name their machine; `validation/all/` is unchanged.
- [x] Tests: `ExampleBuildTests.The_examples_of_one_machine_name_it_as_the_default_target` covers `nes` and `apple2`; `The_validation_programs_of_one_machine_name_it_as_the_default_target` covers every folder under `validation/<machine>/`, and fails on a folder with no `src/main.grousy`.
- [x] `BenchmarkTests` and `SkillTests` unchanged.
- [x] `dotnet test` passes.
