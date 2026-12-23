# Grousy for Visual Studio Code

Colouring for Grousy (`.grousy` files), and, from the `grousy lsp` language server:

- errors and warnings as you type, from a check about 300 ms after the last change;
- hover: a function's signature and doc comment, a variable's type and address, a constant's value, a field's
  type and offset, a parameter's type and `@param`;
- go to definition, across modules and into the standard library;
- signature help, with the current parameter's `@param`;
- the outline of each file's declarations.

In a `grousy.json` without `$schema`, the extension gives VS Code the project file's schema, for completion and checks
of its fields. It works offline. A `$schema` in the file comes first; VS Code loads its address after you trust the
domain.

The server checks and never builds: errors that only the build finds (zero page or memory full, an overlay too
big) appear when you build with `grousy`, and costs are in the build's listing.

## Install

1. Install `grousy` (a release's download, or build it from source), and put it on the `PATH`, or set
   `grousy.path` to it.
2. Download `grousy-<version>.vsix` from the release, and in VS Code run **Extensions: Install from VSIX...**
   (or `code --install-extension grousy-<version>.vsix`).

## The build and the target

The status bar shows the build or the machine the active file is checked for. The menu behind it lists the builds
of the nearest `grousy.json` (in the file's folder or above) whose main file is the file or imports it, and starts
at the project's `default` build, or the only one; the build gives the check its target and memory map, so region
names resolve. A file in a platform folder (`c64/`, `nes/`, ...) is always checked for that machine, through a
build for it. With no such build, the file is checked for the target chosen in the menu; else the setting
`grousy.target`; otherwise the C64. When a `grousy.json` changes on disk, the open files are checked again, and the
project file's own errors are shown in it.

A module is checked through a main file that imports it (a build's, else one beside it, the one opened most
recently), so it sees that program's module parameters; a module that no main file imports is checked alone.

## Settings

| Setting | Default | |
|---|---|---|
| `grousy.path` | `grousy` | the compiler, run as `grousy lsp` |
| `grousy.target` | none | the target of a file that no build of a project uses |

## Building the extension

```
cd editors/vscode
npm ci
npm run package        # writes grousy.vsix
```
