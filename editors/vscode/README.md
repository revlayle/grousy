# Grousy for Visual Studio Code

Colouring for Grousy (`.grousy` files), and, from the `grousy lsp` language server:

- errors and warnings as you type, from a check about 300 ms after the last change;
- hover: a function's signature and doc comment, a variable's type and address, a constant's value, a field's
  type and offset, a parameter's type and `@param`;
- go to definition, across modules and into the standard library;
- signature help, with the current parameter's `@param`;
- the outline of each file's declarations.

The server checks and never builds: errors that only the build finds (zero page or memory full, an overlay too
big) appear when you build with `grousy`, and costs are in the build's listing.

## Install

1. Install `grousy` (a release's download, or build it from source), and put it on the `PATH`, or set
   `grousy.path` to it.
2. Download `grousy-<version>.vsix` from the release, and in VS Code run **Extensions: Install from VSIX...**
   (or `code --install-extension grousy-<version>.vsix`).

## The target

The status bar shows the machine the active file is checked for. A file in a platform folder (`c64/`, `nes/`,
...) is always checked for that machine. Any other file is checked for the target chosen in the status bar's
menu, which starts at the main file's `default target` line; with no such line, the setting `grousy.target`;
otherwise the C64.

A module is checked through a main file beside it that imports it (the one opened most recently), so it sees
that program's module parameters; a module that no main file imports is checked alone.

## Settings

| Setting | Default | |
|---|---|---|
| `grousy.path` | `grousy` | the compiler, run as `grousy lsp` |
| `grousy.target` | none | the target when the main file has no `default target` |

## Building the extension

```
cd editors/vscode
npm ci
npm run package        # writes grousy.vsix
```
