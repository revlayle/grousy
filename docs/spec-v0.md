# Grousy language specification — v0 (draft)

Grousy is a programming language for 6502-family processors. It aims to be easy to read and write, and to compile to code close to what a skilled assembly programmer would write.

## 1. Goals and non-goals

**Goals**

1. **Efficient by construction.** The language is shaped around the 6502: 8-bit values, a tiny hardware stack, fast zero page and indexed addressing. A construct that the 6502 cannot do cheaply should look expensive in the source. **Rule: operators always compile to a short, fixed sequence of instructions. Any operation that needs a loop or a runtime routine (multiply, divide, variable shifts, block copies) is a library function call**, so developers decide each time whether to spend those cycles.
2. **Restriction is acceptable.** Assembly is restrictive too. If a feature cannot compile to efficient code, the language leaves it out and a library function covers the need.
3. **One meaning per symbol and keyword.** Each symbol and keyword means exactly one thing, which keeps the language easy to read and the compiler simple. There are two exceptions: unary `+` and `-` (`-5`, `-x`), as in ordinary mathematics, and assembly blocks (section 9), which use standard 6502 assembly syntax.
4. **Predictable output.** Each construct has a documented code shape (section 11). A reader can estimate the generated code from the source.
5. **Readable output.** The compiler writes a listing with source lines, addresses, bytes and cycle counts next to the binary.
6. **Cheap mixing with assembly.** Inline assembly and assembly functions are parsed by the compiler and can use Grousy variables by name.
7. **Multiple targets.** CPU variant (which instructions exist) and platform (memory map, file format) are separate settings. Commodore 64 is the first platform; Atari 8-bit, Apple II and NES follow, in that order, for the first release; the Commander X16 and then the Commodore 128 in native mode come after it.

**Non-goals**

- Recursion (see 6.4).
- C compatibility or a C-like standard library.

**Not in v0**

- Floating point.
- Heap allocation. All memory is static.

## 2. Source text

- UTF-8 files with the extension `.grousy`.
- Comments: `// to end of line` and `/* block */`.
- Doc comments (M28; decision 2026-12-02, question 176; until M28 the compiler keeps `///` before top-level functions, variables, constants and structs and treats the rest as plain comments). `///` lines document the declaration directly after them: no blank line between, though plain `//` lines may be. Any declaration that introduces a name takes one: `const`, `var` and `data` (top-level and local), every kind of `fn`, `struct`, each struct field, and `encoding`. `//!` lines before the file's first declaration other than its `module` line, imports and `default encoding` line document the module (decision 2026-12-10, question 222: the library's module comments often follow `import` lines). The text is Markdown. In a function's comment, the text before the first tag is its description, then `@param <name> text` for each parameter it documents and `@returns text`; a tag's text runs to the next tag or the end of the comment. Not every parameter needs one. A `///` that documents nothing (before a statement or a blank line, at the end of a block) is a plain comment. Warnings (13): a tag outside a function's comment, an unknown tag, an `@param` that names no parameter or names one twice, and `@returns` on a function that returns nothing. Parameters, `for` variables and asm `.label`s take no doc comment of their own.
- Statements end at a newline or `;`. A `;` is optional at the end of a line, so `x = 1;` and `x = 1` are the same, and an empty statement (`;;`) is ignored. A statement that ends with a block (`if`, `while`, `for`, `match`, `asm`, a plain block) ends at its `}`, so another may follow on the same line: `if a == 0 { a = 1 } b = 2` (decision 2026-12-22). A newline inside `( )` or `[ ]` does not end a statement, so argument lists and tables can span lines; there, elements are separated by `,` only. A `{` or `}` ends that rule: inside braces a newline separates again, which is why struct fields, in a declaration (3.3) or a literal, may be separated by `,` or a newline.
- A line that ends with a binary operator (`&&`, `||`, `+`, `==`, ...) continues on the next line, since nothing can end there: a long condition is split after `&&`. A line cannot start with a binary operator; that is an error that says to move the operator to the end of the line before. Reason: `-` and `+` are also unary, so `-1 => ...` on the next line of a `match` is a new arm, not a continuation.
- Where a block must follow (after the header of `fn`, `asm fn`, `interrupt fn`, `if`, `else`, `while`, `for`, `match`, `struct`, `asm`, `memory`), newlines before the `{` are skipped, so a brace may go on its own line (C# style). An `else` may also start the line after the `}`.
- Indentation has no meaning.
- Identifiers: `[A-Za-z_][A-Za-z0-9_]*`, ASCII only: another letter or digit, such as `é`, is an error. Case-sensitive. Names reach the debuggers' label files, which take ASCII.
- A program can be split into modules, one per file. `import name` loads `name.grousy` (2.2).

### 2.1 Literals

| Form | Example | Meaning |
|---|---|---|
| Decimal | `200`, `-5`, `+5` | |
| Hex | `$C000` | |
| Binary | `0b1010_0101` | `_` is allowed as a separator in any number |
| Char | `'A'`, `screen'A'` | One byte in the target's default encoding, or in the named encoding |
| String | `"HELLO"`, `screen"HELLO"` | Byte array in the target's default encoding, or in the named encoding. No terminator unless written: `"HI\0"` |
| Bool | `true`, `false` | |

A number literal is at most 2^63 - 1 (`$7FFF_FFFF_FFFF_FFFF`, 9223372036854775807), the top of the range of constant arithmetic (3.1). A literal has no sign; `-` is the unary operator, so the lowest value is written `-9223372036854775807 - 1`, and all 64 bits set is `~0`.

**Escapes** in char and string literals: `\0` (zero byte), `\n` (the encoding's line break; PETSCII `$0D`, `apple2` `$8D`; an error in an encoding that has none, such as `screen` and `screen_mixed`), `\\`, `\"`, `\'`, and `\$NN` (a raw byte, not converted by the encoding). A character the encoding has no code for is a compile error that suggests `\$NN`.

A string literal is only an initial value, of `data` or of a global array. It is not an expression: `c64.print("HI", 2)` is an error that suggests declaring the text (`data HI = "HI"`) and passing `addr(HI), len(HI)`. An unnamed table would be memory the source does not show.

**Encodings** are built into the compiler. The compilation target sets the default for literals without a prefix; a prefix names another encoding: `petscii_mixed"Hello"`. Any encoding may be used on any target, since an encoding is only a mapping from characters to bytes. A prefix has one meaning: the encoding of the literal right after it.

| Encoding | Machine | Notes |
|---|---|---|
| `petscii` | C64, Commander X16 | Default on the C64. Upper case and graphics character set; `a`-`z` give the same codes as `A`-`Z` |
| `petscii_mixed` | C64, Commander X16 | For the lower/upper-case character set. No `π` (`$FF` shows another character in this set) |
| `screen` | C64 | Screen codes (bytes stored directly in screen memory), upper case and graphics set |
| `screen_mixed` | C64 | Screen codes for the lower/upper-case set |
| `ascii` | Commander X16 (ISO mode), general | Plain 7-bit ASCII |
| `apple2` | Apple II | Default on the Apple II. ASCII with the high bit set: the codes COUT prints and, for normal text, the codes in screen memory, so the Apple II needs no separate screen encoding. Inverse and flashing text are library functions. A II+ shows lower case as other characters |
| `atascii` | Atari 8-bit | Default on the Atari |
| `atari_screen` | Atari 8-bit | Atari internal screen codes |

Each encoding is implemented together with its platform. The NES has no character set (text is tile numbers chosen by each game), so it has no default encoding: the program declares one (below).

**Encodings declared by the program** (decisions 2026-11-12, 2026-11-13). A game with its own character set, on the C64 or the NES, declares which byte each character is. The name is then a prefix like a built-in one:

```
encoding tiles {
    '0'..='9' = $00          // a range: consecutive bytes from the one given
    'A'..='Z' = $0A
    ' '       = $24
    '♥'       = $25
}

data SCORE = tiles"SCORE 00"
screen[i] = tiles'0' + digit
```

- **Based on another encoding:** `encoding hud: screen { '♥' = $53 }` starts from `screen` (built-in or declared) and changes or adds the characters listed.
- The rules of built-in encodings apply: a character with no code is an error that suggests `\$NN`; `\n` is an error unless the encoding maps `'\n'`; `\$NN` is a raw byte. A character listed twice, or a range whose bytes pass `$FF`, is an error. Two characters may have the same byte.
- A byte is any constant expression with a value 0-255 (`'A'..='Z' = LETTERS`). A range is written with `..=` and goes up: `'a'..'z'` and `'Z'..='A'` are errors. `'\n'`, `'\''` and `'\\'` may be listed; `'\0'` and `'\$NN'` may not, since they are bytes, not characters.
- A module's encoding (not `private`) is used with the module's name: `font.tiles"HI"`, so a font and its encoding can live in one module. A `private encoding` is used only inside its module.
- An encoding's name shares the module's namespace with its other declarations (`var tiles` and `encoding tiles` in one file are "already declared"; encodings are declared first, so the error is at the other declaration). It may not be the name of a built-in encoding, since the prefix would have two meanings.
- `default encoding` may name a built-in encoding (`default encoding screen`) or a module's (`font.tiles`).
- **The program's default:** `default encoding tiles` (or `font.tiles`) in the main file makes it the encoding of literals without a prefix, in the main file and the program's own modules, on any target; at most one such line. Library modules always use the platform's default (on a platform without one they write a prefix on every literal), so a program's default never changes a library's text. On a platform with no default encoding, a literal without a prefix and no `default encoding` line is an error that says to declare one.
- `encoding` is a word only at the start of a top-level declaration (after `private`), and `default` only before `encoding`; elsewhere both are ordinary names, as `step` and `emit` are (13).
- Everything happens at compile time; the encoding takes no memory.

### 2.2 Modules and imports

```
import mem
import text
import c64                 // platform module: only when compiling for the C64

fn main() {
    text.put(c64.SCREEN, addr(title), len(title))
    mem.fill(c64.COLOR, 1, 1000)
}
```

- **Top-level order is free** (decision 2026-12-12): `import` lines, the `default encoding` line and the declarations may come in any order, and names may be used above their declarations. Only a `module` header (below) has a fixed place, the file's first line. Imports at the top is the convention the examples and the library follow.
- `import name` loads a module. It looks for `name.grousy` in, in order: the compiler's `platforms/<platform>/` folder (e.g. `platforms/c64/`), the compiler's `lib/` folder (the standard library, 10.1), the importing file's own platform folder (below), then the folder of the importing file. The same mechanism splits your own program into files. A module name must match its file name exactly, including case.
- Everything declared at the top level of a module is used with the module name: `text.put`, `c64.SCREEN`. `.` still means "member of", as for fields and `.lo`/`.hi`. Names in different modules never clash.
- **`private`** before a declaration (`private var w0: u8`, `private data TABLE ...`, `private fn helper()`, `private const`, `private struct`) makes it usable only inside its own module, including from assembly. Without it, a top-level declaration is public.
- A module is loaded once, however many files import it. Modules may import each other, in a ring too, and their declarations may use each other's names in any order, constants included (`const COLOR: u8 = video.MC` in a module that `video` imports through another). Only a real cycle, a constant whose value depends on itself, is an error.
- Only the program's main file has `fn main()`. A main file with `export` and no `main` builds a binary that another program calls (12.3). The main file cannot be imported; that is an error that says to move what the other module needs into a module both import.
- Only functions reachable from `main` (or from the exports, 12.3) are compiled. A module's global variables and `data` are kept only if a compiled function names them (in Grousy code or as an assembly operand). An imported module costs nothing for the parts that are not used. The main file's globals are always kept, since an unused one may reserve memory on purpose (e.g. `@ zp`). `data` with a placement (a fixed address, `@ region`, `@ region + offset`, a `chr` area) is always kept, in the main file and in every imported module, since hardware may read it where no code names it: interrupt vectors, sprites the VIC reads, tiles the PPU reads (decision 2026-11-14).
- **Module parameters** are constants the program sets when it imports a module. The module declares them once, in a header that is the first line of the file (before its imports):
  ```
  // platforms/c64/sprites.grousy
  module sprites(COUNT: u8 = 32, FLICKER: bool = false)

  var list: [Sprite; COUNT]
  ```
  and the main file sets any of them by name: `import sprites(COUNT = 40)`. `import sprites` alone uses the defaults.
  - Only the main file may set parameters, since a module is loaded once. Other files import the module plainly and get the program's values.
  - Each parameter has a type (an integer type or `bool`) and a default. A value is a constant expression using literals and the main file's constants that do not depend on imported modules; it is checked against the type. An unknown name, a name given twice, or a value that does not fit is an error.
  - Inside the module a parameter is an ordinary constant; outside it is `sprites.COUNT`. Parameters cost nothing at runtime. An `if` on a constant condition compiles only the branch taken, and a function called only from the other branch is not compiled and has no memory, so an option that is off costs nothing.
  - The name in the header must match the file name. A main file has no header; a module needs one only if it has parameters.
- Platform modules live in `platforms/<platform>/` and can only be imported when compiling for that platform; importing one for another platform is an error naming the platform. A platform folder can also provide its own version of a general module. **The build's target decides which library modules exist**: every build names its platform, so `import io` is the C64's `io` in a C64 build and the Apple II's in an Apple II build, and the import line needs no platform name.
- **Platform folders in your own program** (decision 2026-11-22). A program built for several machines keeps its shared modules in one folder and each machine's own modules in a subfolder named after the target (`c64`, `atari`, `apple2`, `nes`), the program's version of `platforms/<platform>/`:
  ```
  game/
    main.grousy  player.grousy  nav.grousy  levelgen.grousy    // shared
    c64/       video.grousy  sound.grousy  input.grousy
    nes/       video.grousy  sound.grousy  input.grousy
  ```
  - When building for target T, `import video` in a file of `game/` looks for `game/T/video.grousy` before `game/video.grousy`, so `grousy --target nes game/main.grousy` builds with `nes/video.grousy`. A module in both places is allowed: the platform folder's version replaces the shared one on that target, as a library platform folder can replace a general module.
  - **A file in a platform folder imports as if it were in the folder above.** `nes/video.grousy` finds `nes/tiles.grousy` through the platform step and the shared `score.grousy` through the plain one; there is no `nes/nes/`. The same holds for a main file in a platform folder (`grousy --target nes game/nes/main.grousy`).
  - **Targets that place modules differently have a main file each** (decisions 2026-11-30, 2026-12-14). Only the main file may place modules in overlays or banks (8.5), and it cannot be imported. So the program goes in a shared module, and a small main file for each placement calls it: `main.grousy` for the targets that place nothing, and one in the platform folder of each other target, which its build in the project file names (12.4). Targets that differ only in their memory maps share a main file, since the map is the build's (8.4).
  - **Another platform's folder is never searched.** When only `game/atari/video.grousy` exists in a NES build, the import is an error naming the platform: "'video' is a module for the atari platform (game/atari/video.grousy); this program is compiled for nes. Add nes/video.grousy, or remove the import". A main file in another platform's folder is an error too.
  - Shared code that imports a library platform module (`import c64`) fails on the other targets with the existing error (above), so the compiler keeps machine code out of shared modules on every target but its own. A function the shared code calls and a platform folder's module lacks is the ordinary "not declared" error, in a build for that target: build every target the program supports.
  - The module's name is its file name, wherever it was found (`video.draw_tile`), so labels, listings, `.lines`, `--json` and the language server name it as any other module; messages give the file's path.
  - Any subfolder named after a platform is a platform folder; a program does not use those names for other folders.
  - Nothing is chosen at run time and nothing is declared: the build's target picks the files, so the layout costs nothing (rule 1), and `--target` remains the only switch. Rejected: a search-path option (`--path nes`), which every build script must repeat and the folder tree already shows; and an `#if`-style switch, a second way to write the same choice (rule 3).
- **A module of your own may not have a library module's name.** When `import name` finds both a library module (of the target's folder or `lib/`) and `name.grousy` in the importing file's folder or its platform folder, it is an error that names both files and says to rename yours. So each import has one meaning, never a library module that silently hides your file. A main file may still have a library module's name, since it is never imported.
- **Planned (not scheduled): quoted paths and aliases for your own modules.** `import "levels/level1.grousy"` loads a file by its path, relative to the importing file and written with `/` on every system (no absolute paths, so a project can move), which allows subfolders. `import my_io = "./io.grousy"` gives the module another name for use in code (`my_io.read`), so it can sit next to a library module of the same name. Not `as`, which already means a conversion (rule 3). A path into a platform folder (`import "nes/video.grousy"`) is an error that says to import the module by its name, so a platform module has one way in.

## 3. Types

| Type | Size | Notes |
|---|---|---|
| `u8`, `i8` | 1 | The default numeric types |
| `u16`, `i16` | 2 | Little endian. `.lo` and `.hi` give the bytes as `u8` |
| `bool` | 1 | `0` or `1` in memory. Can live in a CPU flag (section 7) |
| `ptr T` | 2 | Pointer to `T` |
| `[T; N]` | varies | Array, `1 ≤ N ≤ 256`; longer for one-byte elements, used through a pointer (3.2) |
| `struct` | varies | See 3.3 |

**`bool`** values are `true` and `false`. `==` and `!=` compare two bools; `&&`, `||` and `!` combine them (3.6). A `bool` in memory (a variable, an array element, a struct field) is one byte, 0 or 1. The condition of `if` and `while` must be a `bool`: a number is an error that suggests a compare such as `x != 0`.

### 3.1 Arithmetic rules

- All integer arithmetic **wraps**. There is no integer promotion: `u8 + u8` is `u8`.
- **Grousy's arithmetic is binary** (decision 2026-12-24, question 262). While decimal mode is on (`sed`), the result of `+`, `-` and every other operator, index and pointer step is not promised: some of the code for them is `adc` or `sbc`, which decimal mode changes, and some is not (`inc` for `x += 1`). Decimal arithmetic is the `bcd` library's (10.1) or the program's own `asm`, with the whole sum in assembly and `cld` at its end. The compiler does not warn about it.
- Mixing `u8` with `u16` widens the `u8` to `u16`, and the result is `u16`.
- Narrowing must be explicit: `x = big as u8`. `as` on integers keeps the low bits.
- Mixing signed and unsigned operands is a compile error. Cast one side.
- **`*`, `/` and `%` are allowed only in constant expressions**, which are evaluated at compile time: `const SIZE = 40 * 25` is fine, `y * 40` with a variable `y` is a compile error. The 6502 has no multiply or divide instruction, so runtime multiplication and division use library functions (section 10.1), which makes their cost visible in the source.
- `<<` and `>>` require a constant shift count, less than the width of the type (0 to 7 for 8-bit, 0 to 15 for 16-bit; a larger count is an error), and compile to `asl`/`lsr`/`rol`/`ror` sequences; a 16-bit shift by 8 or more moves a byte first (section 11). Shifting by a variable amount uses the library functions `math.shl8`/`math.shr8` (section 10.1).
- `>>` on unsigned types is a logical shift (`lsr`). On signed types it keeps the sign (`cmp #$80` / `ror` per shift), which rounds down, not toward zero: `-1 >> 1` is `-1`, and `-3 >> 1` is `-2`.
- **A number literal takes its type from where it is used.** A literal that does not fit that type is a compile error: `300` or `-1` assigned to a `u8`. Where nothing gives a type (`var v = 390`, a `for` bound), it takes the smallest that holds it: `u8` for 0 to 255, `u16` up to 65535, `i8` or `i16` for a negative value.
- **A constant has a type only when its declaration writes one.** `const AREA = BOX * 30` is the plain number 390 even with a typed `BOX`, and is used like the literal `390`: `w + AREA` adds 390 to a `u16`, and `var v = AREA` is a `u16`. Write `const AREA: u16 = BOX * 30` to give it a type.
- **A constant expression is computed exactly.** An expression made only of literals and constants, typed or not, is evaluated at compile time as an `int` (4.1), with no wrapping, and takes its type from where it is used, like a literal: only the final value is checked against that type. With `const BOX: u8 = 13`, `const MAX_X: u16 = 320 - BOX` is 307, and `const SECS: u8 = 400 / 50` is 8 with no `as`; `const B: u8 = BOX + 250` is an error (263 does not fit), where `(BOX + 250) as u8` keeps the low byte on purpose. That includes a typed constant on its own: `var s: i8 = BOX`, and `BOX` as the argument of an `i16` parameter, are allowed, since 13 fits. `~` and a negative value take the width of that type: `x & ~$0F` on a `u8` is `and #$F0`. Next to a runtime value, a typed constant takes part in choosing the operation's type as a variable of its type would: with `x: u8`, `x + BOX` is `u8`; with `w: u16`, `w + BOX` is `u16`, since `u8` widens. The constant part is then computed exactly at the operation's type and checked against it: `x + BOX * 2` adds 26, `w + BOX * 30` adds 390, and `x + BOX * 30` is an error. A constant's type never narrows the constant part below the operation's width, so `~` takes that width too: with `const M: u8 = $0F`, `w & ~M` is `w & $FFF0`, the same as `w & ~$0F`. A compound assignment is checked as the operation it stands for: `w &= ~M` is `w = w & ~M`.
- **Constant arithmetic uses signed 64-bit integers**; a value outside that range, at any step, is an error. `/` rounds toward zero and `%` has the sign of the left operand: `-7 / 2` is -3 and `-7 % 2` is -1, as `math.divs8` does at runtime. `>>` rounds down, as at runtime: `-7 >> 1` is -4. A shift count in a constant expression is 0 to 63.

### 3.2 Arrays

- Array length is at most 256, so any index fits in the X or Y register.
- **Long byte arrays.** An array of one-byte elements (`u8`, `i8`) may be longer than 256: a `var` buffer (`var map: [u8; 2048]`, zeroed at startup or `noinit`, with no initial value), or `data` from any initializer: a string literal, `include_bytes` (e.g. a 2 KB character set) or a list literal (e.g. a table printed by a tool). It cannot be indexed; indexing it is an error that says to use a pointer. `addr(name)` gives a `ptr u8` (or `ptr i8`) to its first byte and `len(name)` its length, a constant with no type (3.1), so it fits a `u16` and not a `u8`. To reach byte 300, step the pointer: `var p: ptr u8 = addr(map) + 256`, then `p[44]`. A long array can be placed like any variable or data (`@ addr`, `@ region`). Arrays with multi-byte elements stay at most 256 elements.
- Array indexes are always `u8` and produce `abs,X`/`abs,Y` addressing. For memory larger than 256 bytes, use a `ptr`.
- **An index expression wraps like all arithmetic** (3.1): with `i = 255`, `a[i + 1]` is `a[0]`, so a 256-element ring buffer can use `buf[head + 1]`. The optimizer folds a constant offset into the address (`a[i - 1]` as `lda a-1,x`) only where the result is the same: when a wrapped index would be outside the array anyway, or when the bounds of a `for` loop counter prove the sum does not wrap: constant bounds, or a variable end of the counter's type (`for i in 0..last` with `last: u8` gives `i <= 254`, so `a[i + 1]` is `lda a+1,x`). The proof comes from the loop header only, not from other accesses in the body, so the cost of an access can be read from the loop it is in. Otherwise `a[i + c]` computes the index first (`lda i` / `clc` / `adc #c` / `tax`).
- **An index outside the array is not supported.** The compiler may assume it never happens: the optimizer treats `a[i] = v` as changing only `a`. There is never a check in the program. A constant index past the end is a compile error, and so is a `for` loop with constant bounds that indexes past the end (`for i in 0..20 { a[i] }` on a `[u8; 10]`). A variable index is checked by the built-in emulator in test runs (14.4). Code that writes across variables on purpose uses a pointer, whose writes the optimizer treats as changing any memory (4).
- **Arrays with multi-byte elements are split.** `[u16; 32]` is stored as two 32-byte tables, low bytes and high bytes. `a[i]` becomes `lda a_lo,x` / `lda a_hi,x`. Declare it `linear` to get a normal interleaved layout, e.g. for data shared with hardware or assembly: `linear var pts: [u16; 32]`.
- **`linear` arrays of 16-bit elements** (`u16`, `i16`, `ptr T`) store each value whole, low byte first, as in C. `linear` goes before `var` or `data`. Costs and rules:
  - A variable index is doubled first: `pts[i]` is `lda i` / `asl` / `tax` / `lda pts,x` / `lda pts+1,x` (section 11). A constant index is a fixed offset, with no extra code.
  - A linear 16-bit array has at most 128 elements, so the doubled index fits in a register.
  - `addr(pts)` gives a `ptr u16` (or `ptr i16`, ...) to the first element, which `p[i]` and `p + 2` use as usual (3.4).
  - `linear` on an array of one-byte elements is an error, since they are already stored in order. `linear` arrays of structs are described in 3.3.

### 3.3 Structs

```
struct Enemy { x: u8, y: u8, hp: u8, vel: i16 }

struct Voice {                     // one field per line also works
    freq: u16
    pulse: u16
    control: u8,                   // commas are optional at line ends; a trailing comma is allowed
}
```

A struct describes a **memory layout**: field names, types and offsets. It works as an overlay on memory and is always used in place. **Structs are never copied:** there is no struct assignment, comparison, struct parameter or struct return value. To pass a struct to a function, pass a `ptr` or an array index. To copy one, call `mem.copy(addr(dst), addr(src), sizeof(T))` (10.1).

A struct can be used in three ways:

1. **As a variable.** The fields get fixed addresses: `player.hp` is `lda player+2`.
2. **At a fixed address**, e.g. over hardware registers. A field can give its offset from the start of the struct with `@`, which leaves gaps for unused registers:
   ```
   struct Vic { sprite0_x: u8 @ $00, border: u8 @ $20, background: u8 @ $21 }
   var vic: Vic @ $D000
   vic.border = 0                 // sta $D020 (volatile: in the platform's I/O area, 4)
   ```
3. **Through a pointer.** `p.field` reads or writes the field of the struct `p` points to:
   ```
   var e: ptr Enemy @ zp
   e.hp -= 1                      // ldy #2 / lda (e),y / sec / sbc #1 / sta (e),y
   e = e + sizeof(Enemy)          // step to the next record
   ```

**Nested structs.** A struct field can be another struct. It is a sub-layout inside the outer struct, and the compiler adds the offsets at compile time, so nesting costs nothing at runtime:

```
struct Point { x: u8, y: u8 }
struct Enemy { pos: Point, hp: u8, next: ptr Enemy }

var player: Enemy
player.pos.y = 5                   // sta player+1

var e: ptr Enemy @ zp
e.pos.y = 5                        // ldy #1 / sta (e),y
```

- A struct cannot contain itself directly (its size would be infinite). A pointer to its own type, like `next`, is fine.
- **Field offsets.** A field without `@` follows the previous field in the declaration, wherever that one is. Fields with `@` may be given in any order. Overlapping fields are an error (there are no unions).
- Struct names share the namespace of constants, variables and functions in their file. A struct cannot be named like a built-in type.
- Following a pointer field, as in `e.next.hp`, first copies the pointer into a zero-page temporary, then reads through it.
- Through a pointer, a field's offset must be 0-255, since that is what `(p),Y` reaches. A larger offset is an error at the access, not at the declaration, since the struct may still be used as a variable or at a fixed address.
- **Array fields** such as `name: [u8; 8]` work normally in a single struct (`player.name[i]` is `lda player+off,x`). Through a pointer, the index and the field offset are added: `lda i` / `clc` / `adc #off` / `tay` / `lda (e),y`. Array fields with 16-bit elements are split inside the record, as in 3.2: `pts: [u16; 2]` is two low bytes, then two high bytes.
- **Array fields whose elements are structs** (`parts: [Point; 4]`; planned, decision 2026-11-12; until built, "not supported yet"):
  - Stored as one table per byte of the element inside the record, as arrays of structs are (below): `parts: [Point; 4]` is four `x` bytes, then four `y` bytes. On a struct variable `boss.parts[i].x` is `lda boss+off,x`; through a pointer the index and offset are added, as for array fields above; inside an array of structs the index must be a constant, as for array fields there.
  - `linear parts: [Point; 4]` stores whole elements one after another, for hardware layouts such as interleaved x/y registers. A constant index is a fixed offset; a variable index needs an element size of 1, 2, 4 or 8 (a shift), otherwise it is an error that suggests padding the struct with `_` fields, as for `linear` arrays.
  - `addr()` of such a field works where it does for other array fields.
- **Struct literals in initial values.** A global struct variable, a global array of structs and `data` may have an initial value written as struct literals: the struct's name, then `field = value` for each field to set, in any order. Fields not listed are 0.
  ```
  struct Point { x: u8, y: u8 }
  struct Line { row: u8, col: u8, text: ptr u8 }

  data lines: [Line; _] = [
      Line { row = 1, col = 14, text = addr(TITLE) },
      Line { row = 3, col = 2, text = addr(HOW) },
  ]
  data start = Point { x = 160, y = 140 }
  var player: Enemy = Enemy { hp = 3 }
  ```
  - Fields are separated by `,` or a newline, with an optional trailing `,`, as in a struct declaration (spec 2: a newline separates inside braces). The literals of a list are separated by `,` only, as any list elements: inside `[ ]` a newline means nothing, so `[10` / `-5]` on two lines is `10 - 5`.
  - The name is always written, also where the destination gives the type, so a long table can be read line by line and a literal in the wrong table is an error. `field = value`, not `field: value`, since `:` means "has type" (as `import m(P = value)`, 2.2).
  - A value is what an initial value of the field's type allows (4): a constant, checked against the field's type; an address filled in when the program is placed (`addr(boss)`, `addr(map) + 40`, `.lo` / `.hi`); a list or string of exactly the field's length, or an array returned by a `const fn` (4.1) of that length, for an array field (`float.F32 { bytes = float.of(9.81) }`, 10.1); a struct literal of the nested struct's type for a nested struct.
  - An unknown field, a field given twice, and a `_` padding field are errors.
  - An array of structs gets the layout its declaration gives (one table per byte, `linear` or `indexed`), filled in at compile time. No code is generated beyond what any initial value costs: none for `data`, the startup copy for a `var`.
  - **Only initial values.** A struct literal is never a runtime value: in code, or as a local's initial value, it is an error that suggests assigning the fields one by one, since structs are never copied (above).
  - Global struct variables without an initial value are zeroed at startup. Local struct variables are allowed without one, like local arrays; their memory is shared (8.1), so it holds leftovers.
- `addr(player)` gives a `ptr Enemy`. `addr(player.name)` gives the address of a field of a struct variable, or of a struct at a fixed address (3.4).

**Indexing small linear struct arrays.** `list[i].field` with a variable index works on an array of structs stored as whole records whose whole size is at most 256 bytes, so every byte is reachable from one base address with an 8-bit offset in a register. The developer chooses how the record offset is found:

- **`linear var list: [Enemy; 20]`: shifts.** The struct size must be 1, 2, 4 or 8: `lda i` / `asl` / `asl` / `tax` / `lda list+off,x` for size 4; size 1 is `ldx i` / `lda list+off,x`. No extra memory.
- **`indexed var list: [Enemy; 20]`: an offset table**, for any struct size. The compiler adds a read-only table `list.offsets` of `i * sizeof(T)`, one byte per element (`n` bytes, built at compile time, included only when the array is indexed with a variable): `ldx i` / `ldy list.offsets,x` / `lda list+off,y`. That is 7 cycles to the offset, faster than shifting for sizes 4 and 8, at the cost of the table. The table's name cannot be written in source. The listing shows the table and the report gives its size.
- `indexed` stores records exactly as `linear` does (pointers, `addr()`, `sizeof` work the same), and replaces it: `indexed linear` is an error. It is a word only before `var` (it may follow `noinit`, `volatile`, `private`) and before `match` (5.2), not a reserved word; it works for globals and locals. It applies only to arrays of structs, whose whole size is at most 256 bytes; anything else (a non-struct array, a larger one, `data`) is an error at the declaration.
- **Errors at the index, not the declaration.** A `linear` array of any struct size stays valid for pointer use, and a constant index is always a fixed address with no code, whatever the struct and array size. A variable index into a `linear` array whose struct size is not 1, 2, 4 or 8 is an error that names the size and suggests padding the struct with `_` fields to the next of those sizes, or declaring the array `indexed` (giving the table's size). A variable index into a `linear` struct array larger than 256 bytes is an error that suggests a pointer. `addr()` of a field with a variable index, and a variable index into an array field of such a record, are errors.

**Padding fields.** A field named `_` takes space but has no name: `struct Enemy { x: u8, y: u8, hp: u8, vel: i16, _: [u8; 3] }` is 8 bytes. A struct may have several. They cannot be read or written, and they follow the usual offset rules (a `_` field may have an `@` offset). Uses: making a struct a power-of-two size for indexing, and matching a hardware or file layout. In an array of structs stored as tables, a padding field costs its tables like any field.

**Arrays of structs are stored as one array per field** ("structure of arrays"). `enemies[i].x` is a single `lda enemies_x,x`, and multi-byte fields are split as in 3.2. Nested structs flatten all the way down: `enemies[i].pos.x` is one table, `enemies_pos_x`. Precisely, there is one table per *byte* of the record: byte k of record i is at `base + k * n + i`, where `n` is the array length. A gap left by `@` offsets costs one table of `n` bytes per gap byte. An array field inside an array of structs, as in `enemies[i].name[j]`, can only be indexed with a constant `j`, because a variable `j` would need a multiply. Use a `linear` array and a pointer instead. A `linear` array of structs (`linear var list: [Enemy; 8]`; `linear` goes before `var`) stores whole records one after another, so a `ptr Enemy` can step through it; `addr(list)` points to the first record. A variable index into a linear struct array works as described above (shifts or `indexed`); otherwise use a pointer. `addr()` of an array of structs stored as tables is an error.

### 3.4 Pointers

- `ptr T` is a 16-bit address. `addr(name)` gives a pointer to a variable or array: `ptr T` for a variable of type `T`, a pointer to the first element for an array of one-byte elements, `ptr u8` to the low-byte table for a split array of 16-bit values, and `ptr u16` (or the element type) for a `linear` array of 16-bit values (3.2). A field of a struct variable or of a struct at a fixed address works too: `addr(player.name)` (no code beyond loading the constant address). **`addr()` takes any place whose address is known when the program is built** (from V2 fixes 4; decision 2026-12-24): also an element with a constant index, `addr(buf[4])` (the same as `addr(buf) + 4`; also past 255 in a long byte array, `addr(map[300])`, which cannot be indexed otherwise, 3.2), `addr(list[2])` (a `ptr` to the record) and `addr(list[2].y)` in a `linear` array, at no cost beyond loading the constant address. So `addr(nes.oam[9].y)`, given to an `inline fn` (6.2), names a part of a program's own layout of a library's array. An index known only at run time is an error ("Write addr(buf) + i", for one-byte elements), and so is an element whose bytes are in several tables: a split array of 16-bit values, and an array of structs that is not `linear` or `indexed`. A field through a pointer is an error. A pointer converts to `u16` by itself where a `u16` is expected (3.5): `var a: u16 = addr(map)`. `addr(f)` of a function is a `u16` constant: its address, e.g. for a vector or a jump table (6.5).
- A number literal, or any constant expression (3.1), converts to a pointer without `as`, since it takes its type from context: `var p: ptr u8 = $0400`, `p == 0`, `mem.copy(CHARSET + FIRST * 8, ...)`. A `u16` variable or other runtime value needs `as`.
- **An address used with a runtime offset is declared as a pointer**: `const SCREEN: ptr u8 = $C000`, so `SCREEN + col` with `col: u8` is pointer arithmetic and gives a `ptr u8`. With `const SCREEN = $C000` (no type) the constant takes `col`'s type next to it (3.1), and 49152 does not fit in a `u8`; where a pointer is expected, that error says to declare the constant as a pointer (roadmap "V1 fixes 2"; decision 2026-11-22, question 185).
- **A constant pointer plus or minus a constant is a constant** (from V2 fixes 2; decision 2026-12-23): `const COLORS: ptr u8 = SCREEN + 800` is allowed, and `p = SCREEN + 40` or an argument `SCREEN + 40` is two immediate loads with no add. `addr(x) + 40`, whose address is known when the program is placed, compiles the same way (11); it is still not the value of a `const`.
- `p[i]` with `i: u8` compiles to `(zp),Y` addressing. There is no separate dereference operator: use `p[0]`.
- On a pointer to a 16-bit type, the index counts elements: `p[i]` reads the bytes at offsets `2*i` and `2*i+1`. The byte offset must fit in the 256 bytes `(zp),Y` reaches: a constant index above 127 is an error, and a variable index of 128 or more wraps within those 256 bytes.
- `.lo` and `.hi` cannot be used on pointers, since `p.name` means a field of the struct `p` points to (3.3). Write `(p as u16).hi`. The exception is an address the compiler fills in: `addr(...)` alone or plus or minus a constant, the forms an initial value allows (4). `addr(map).lo`, `addr(map).hi` and `(addr(map) + 299).hi` are bytes of the address, in code and in initial values, like the assembler's `#<map` / `#>(map+299)`, with no code beyond the load. On these forms they always mean the address bytes, even when the struct has a field named `lo` or `hi`.
- For a pointer to a struct, `p.field` accesses a field (3.3). `p[i]` is not allowed on struct pointers, since it would need a multiply by the struct size.
- A pointer that is dereferenced must be in zero page. The compiler puts it there automatically (section 8.2) and reports an error if zero page runs out.
- Pointer arithmetic is in bytes: `p + 1` is the next byte. It is written with the pointer first: `n + p` with a runtime `n` is an error (write `p + n`); a constant may come first (`2 + addr(map)`), since it takes its type from where it is used. Use `p + sizeof(T)` to step by one element. Offsets are unsigned; use `p - n` to move back.
- `p - q` of two pointers of the same type gives the distance in bytes as a `u16`. For different types, convert one with `as` (no code).
- **Any pointer converts to any other pointer type with `as`**, with no restrictions and no generated code: `p as ptr Enemy` reads the same memory as an `Enemy`. Pointers also convert to and from `u16` with `as`; to `u16` it is automatic where a `u16` is expected (3.5). The element type only tells the compiler how to read the memory; it never limits what the memory can be used as.

### 3.5 Conversions

**Automatic:** widening to a larger type of the same signedness: `u8` to `u16`, `i8` to `i16`.

**Automatic where a `u16` is expected:** a pointer to `u16`, the address as a number, with no code. "Expected" means the destination gives the type: an assignment, an initial value or table element, an argument, a return value: `var a: u16 = p`, `data t: [u16; 2] = [addr(a), addr(b)]`. Inside an operator a pointer still needs `as`: `w + p` and `p == w` are errors (write `p as u16`), since `p + w` is pointer arithmetic (3.4) and the order of the operands must not change the result's type. The other way, `u16` to a pointer, always needs `as` (a literal or constant converts by itself, 3.4).

**Explicit, with `as`:**

| Conversion | Meaning | Generated code |
|---|---|---|
| `u16 as u8` | keep the low byte | none |
| `u8 as i8`, `i8 as u8` | same bits, read as the other type | none |
| `i8 as i16` (or automatic) | sign extend | a few instructions: high byte becomes `$FF` or `$00` |
| `u8 as u16` (or automatic) | zero extend | high byte = 0 |
| `bool as u8` | `0` or `1` | e.g. from the carry flag: `lda #0` / `rol` |
| `ptr T as u16` (or automatic, above), `u16 as ptr T` | address as a number and back | none |
| `ptr T as ptr U` | same memory, read as another type (3.4) | none |

- `as` binds tighter than every operator: `x as u16 << 5` is `(x as u16) << 5`.
- Converting between sizes and signedness extends according to the source type, then reinterprets: `i8 as u16` sign extends.
- `as` never checks a value; it keeps the low bits, on a constant as at runtime: `(BOX + 250) as u8` keeps the low byte on purpose (3.1). Without `as`, a constant must fit where it is used (3.1), and so must a value computed by a `const fn` (4.1).
- **Not allowed:** narrowing without `as`; mixing signed and unsigned in one operation; `u8 as bool` (write `x != 0`).

### 3.6 Operator precedence

Tightest first. Binary operators on one line are left associative.

| Level | Operators |
|---|---|
| 1 | postfix: index `a[i]`, member `s.x`, conversion `x as T` |
| 2 | unary `-` `+` `~` `!` |
| 3 | `*` `/` `%` (constant expressions only, 3.1) |
| 4 | `+` `-` |
| 5 | `<<` `>>` |
| 6 | `&` |
| 7 | `^` |
| 8 | `\|` |
| 9 | `==` `!=` `<` `<=` `>` `>=` |
| 10 | `&&` |
| 11 | `\|\|` |

- Unlike C, `&`, `^` and `|` bind tighter than the compares: `flags & 4 != 0` is `(flags & 4) != 0`.
- As in C, `<<` and `>>` bind looser than `+`: `w << 5 + 3` is `w << 8`; write `(w << 5) + 3`.
- `as` is postfix, so it binds tighter than a unary operator: `-x as i16` is `-(x as i16)`. For an `i8` holding -128 that is 128, while `(-x) as i16` is -128.
- Compares do not chain: `a < b < c` is a compile error. Write `a < b && b < c`.
- Unary `-x` negates (two's complement, wrapping like all arithmetic). Unary `+x` has no effect.
- `&&`, `||` and `!` are logical operators on `bool`, with short-circuit evaluation. `&`, `|`, `^`, `~` are bitwise operators on integers. Each is a separate operator with one meaning (`!` and `!=` are different tokens).
- Assignment operators: `=`, `+=`, `-=`, `&=`, `|=`, `^=`, `<<=`, `>>=`. `x += 1` on memory compiles to `inc`. Assignment is a statement, not an expression.

## 4. Declarations

```
const SCREEN = $0400               // compile-time constant, no storage
const WIDTH: u8 = 40

var score: u16                     // static RAM, placed by the compiler
var lives: u8 = 3                  // initialized at program start
var p: ptr u8 @ zp                // somewhere in zero page
var border: u8 @ $D020             // fixed address: memory-mapped I/O, volatile
volatile var flags: u8 @ $C000     // fixed-address RAM that something else changes

data sine: [u8; 256] = [ ... ]     // read-only table in memory (may be placed in ROM)
data msg = "GAME OVER"
```

- `const` always means "known at compile time": `const` values take no memory, and `const fn` functions (4.1) run only during compilation.
- `data` declares read-only arrays and strings stored in memory. A single value (`data v: u16 = 5`) is an error that says to use `const`, unless it is placed with `@` (an address or a region): hardware or assembly then reads it at that address, as the NES interrupt vectors (`data nmi_vector: u16 @ $FFFA = addr(frame)`, 12.2; decision 2026-11-14).
- **`[T; _]` takes the length from the list**: `data script: [u8; _] = [1, 2, 3]` has length 3, as has a `var` global with a list initial value. A string initial value works the same way: `var text: [u8; _] = screen"GALAXY 00\0"` has length 10. A written length is still checked against the list or string. `_` is allowed only there, with a list or string literal, a list built with `for`, `repeat(value, count)`, an array returned by a `const fn` (4.1): `data sine: [u8; _] = tables.sine(256)`, or `include_bytes`, whose length is the file's: `data font: [u8; _] = include_bytes("font.bin")` (from V2 fixes 4).
- **`@` gives a location**, and that is its only meaning. In a struct field it is the offset from the start of the struct (3.3). Elsewhere it is followed by one of:
  - a constant expression: a fixed address, e.g. `@ $D020` or `@ VIC + $20`,
  - `zp`: anywhere in zero page, chosen by the compiler. This is a guarantee: if zero page is full, compilation fails (8.2).
  - `align(n)`: where the compiler would place it, but at an address that is a multiple of `n`, a constant power of two from 2 to 32768 (decision 2026-11-13): `noinit var buffer: [u8; 1024] @ align(256)` for a page-aligned buffer, `@ align(64)` for sprite data, `@ align(2048)` for a character set. It is allowed on global `var`s and `data`, also in an overlay module (the padding is then in its file), not on locals, in zero page or with a region (`@` takes one location). It costs no code. The padding before it shows in the report, and the compiler may place other variables in it (it does not yet: aligned `noinit` variables start the variables' block, so the block has no gaps of its own, and the space before the block, less than the largest alignment, stays empty; decision 2026-11-13). `align` is a word only after `@`. Errors: `n` not a power of two in that range, an aligned declaration that does not fit, and an aligned variable that must be in zero page (a dereferenced pointer, a zero-page operand of assembly), which says to remove `@ align(n)`.

  - a region or `chr` area's name (8.4): in that area, placed in order (`var map: [u8; 2048] @ buffers`), or at an offset from its start with `@ name + offset`, `offset` a constant expression (`data font @ tiles + $1000`; decision 2026-11-14). The offset form follows the area when its range moves; `@ $C100` stays a fixed address. An area name is never a constant's name (8.4), so `@ buffers + $100` and `@ VIC + $20` cannot be confused. Declarations with an offset are placed first; the others follow in declaration order from the area's start, and do not skip around the placed ones, so the order a program writes stays the order in memory. Errors: an offset past the area's end, overlapping declarations (also an in-order one running into a placed one).
  Code and `data` go into an overlay or a ROM bank by module, with `@` on the module's import (8.5, 14.1), not on single declarations.
- **Volatile memory.** Every read and write of volatile memory in the source happens exactly once and in order; the optimizer never removes, merges or reorders them. One order is not promised: that of a read through a pointer that is not constant, relative to the other reads of the same expression (5, evaluation order). An operation on a volatile value of more than one byte reads and writes every byte once, low byte first, even a byte the operation leaves unchanged: a volatile `u16` `w += 1` is the general add (`lda w` / `clc` / `adc #1` / `sta w` / `lda w+1` / `adc #0` / `sta w+1`), not `inc w` / `bne +` / `inc w+1`, since hardware such as a timer latch acts on the high byte's write (decision 2026-11-15, question 170). The same holds for a shift by 8 or more: `w >> 8` and `w << 8` read both bytes, though the result needs only one (decision 2026-12-23). To read one byte, name it: `w.lo`, `w.hi`, or `w as u8`, which is the low byte. Memory is volatile when:
  - it lies in one of the platform's volatile areas (12.2), such as I/O registers. This needs no keyword: `var border: u8 @ $D020` is volatile,
  - the variable is marked `volatile`, a prefix like `noinit`: `volatile var flags: u8 @ $C000`. Use it for RAM that hardware or outside code changes behind the program's back. On a struct or array it covers every field and element. It is allowed only on global `var`s; writing it on a variable that is already volatile is allowed,
  - the variable is used by functions reachable from main and from an interrupt handler, or from two handlers (8.1). The compiler finds this from the call graph,
  - it is read or written through a pointer, since the compiler cannot know where a pointer points.

  All other memory is ordinary: its values may be kept in registers, and redundant reads and writes removed. That includes a fixed address outside the volatile areas: `var reg: u8 @ $C000` is ordinary memory, and the optimizer may remove a read of it whose value is not used, or a repeated read, though it need not. Hardware that the platform's table does not list, such as a cartridge register, is marked `volatile`. An asm block, and a call to a routine at a fixed address, make the optimizer forget the values it holds for ordinary memory. There is no way to mark memory inside a volatile area as ordinary; a memory layout declaration may add one later (14.12).
- **A fixed-address variable must not overlap the program**, its data, or the variables the compiler places. That is a compile error that names the variable and both address ranges. Fixed-address variables are often graphics data that the VIC must find in a given 16 KB bank; move the data or make the program smaller. Fixed-address variables may overlap each other, but two 16-bit values that share only one byte are not supported (from 0.4.5; decision 2026-12-24): two variables of a 16-bit type (`u16`, `i16` or a pointer) at addresses one apart, `x: u16 @ $C200` and `y: u16 @ $C201`, are a compile error that names both and their addresses, `volatile` or not. Variables of two overlays of one area are left out, since they are never loaded together (8.5). 16-bit code stores one byte before it reads the other operand's second byte, so such a pair could give wrong results. The same address for both, or a `u8` on either byte, is fine. An overlap of this kind that the error does not find (an array element, a struct field) is not supported either. The one exception is the memory an overlay loads (8.5): a fixed-address variable marked `volatile` may overlap an overlay's file.
- **Addresses in initial values.** The initial value of a global or of `data` is known at compile time, with one exception: the address of anything the compiler places, filled in when the program is placed, at no runtime cost. `addr()` of a global variable, `data`, a field of a struct global or a function (6.5) may be an element of an initial value, alone, plus or minus a constant (`addr(screen) + 40`, `addr(handler) - 1` for an `rts` jump table), as `.lo` / `.hi` of either (one-byte tables of address halves), or converted with `as` to another pointer type (`addr(buf) as ptr Enemy`) or to `u16`: `data rows: [ptr u8; 3] = [addr(map), addr(map) + 40, addr(map) + 80]`. In a `[u16; n]` table the address converts by itself (3.5): `data t: [u16; 2] = [addr(a), addr(b)]`. Anything else built from an address, such as two addresses added or an address multiplied, is an error. Addresses in a sibling overlay are errors as everywhere (8.5).
- Global variables without an initializer are zeroed at startup. Storing 0 into such a variable at the start of `main`, before any label, branch, call or asm block and before `main` has written it, therefore generates no code. A global variable can be marked `noinit` to skip that. It is a prefix like `linear`: `noinit var buf: [u8; 256]`. It is an error with an initial value, at a fixed address (never zeroed anyway), on `data` and on locals.
- Local variables (other than arrays and structs) must have an initial value. Their memory is shared with other functions (8.1), so it holds no useful value on entry.
- A `const` may also be declared inside a function body. It follows the rules of a top-level `const` and takes no memory.
- **Scope.** A local variable or constant can be used from its declaration to the end of the block that contains it. Blocks that do not contain each other may use the same name. A name is never declared again where it is already visible: a local cannot take the name of a parameter, of a local in an enclosing block, or of a top-level declaration of its module (names from other modules are qualified, 2.2, so they never clash). Top-level declarations may be used before the line that declares them, in any order, including a constant in a struct field's `@` offset. That includes a constant computed from them, such as `const KINDS: u8 = len(star_char)` with `star_char` declared as `data` anywhere in the program (2.2).

### 4.1 Compile-time evaluation

**Constant expressions** may use every operator including `*`, `/` and `%`, plus `include_bytes`, which loads a file into a `data` table: `data ship = include_bytes("ship.bin")`. Tables can be built with external tools and loaded this way.
From "Game fixes 1" (decision 2026-12-25), the file may also fill one struct, `data head: Head = include_bytes("head.bin")`, or a `linear` array of structs, `linear data waves: [Wave; 20] = include_bytes("waves.bin")`. It also fills a global `var` struct, and an `indexed var` array of structs, whose records are stored as those of a `linear` array are (decision 2026-12-26, question 263).
- **The file holds the bytes as they are in memory:** the fields at their offsets (3.3), 16-bit values low byte first, gaps left by `@` included, and an array field with 16-bit elements split inside the record, as 3.3 describes. The compiler converts nothing and checks no values; a `bool` field's byte must be 0 or 1.
- The file's size must be exactly `sizeof(Head)`, or the array's length times `sizeof(Wave)`. Anything else is an error with both sizes.
- An array of structs without `linear` is stored as one table per byte (3.3), so a file of records does not match it: an error that says to use `linear`.
- `@`, `align(n)` and overlays work as for any `data`, and a `const fn` reads the fields as it does those of a struct literal.

**`const fn`** (M22). A function the compiler runs during compilation. Only its result goes into the program; the function itself never becomes 6502 code. It is mainly for building lookup tables.

```
const fn row_addr(row: int) -> int {
    return $0400 + row * 40
}
data rows: [u16; 25] = [row_addr(i) for i in 0..25]
```

- Allowed: all statements, integer math including `*`, `/`, `%`, local arrays, and calls to other `const fn`. A `const fn` may call itself (directly or through others), at most 200 calls deep; deeper is an error: "Const fn calls are nested more than 200 deep here, through 'f'. Use a loop instead of calling 'f' from itself". Recursion is left out of runtime code only because the 6502 has no room for stack frames (6.4); a `const fn` never runs there. Its variables follow the scope rule of 4 (no name of a parameter, an enclosing block's variable or a top-level declaration of its module), and its `for` loops follow 5.1 exactly, with the same direction rule.
- Not allowed: program variables, `@` addresses, running assembly, and calls to normal functions. A `const fn` may *emit* assembly (below).
- Callable only at compile time: from `const` declarations, `data` initializers, `var` globals' initial values and other `const fn`. A `const` inside a function body is a `const` declaration (4). Calling one from runtime code is an error, and an asm operand outside `emit` is runtime code here: `lda #round(1.5)` is an error; declare a constant and use its name. Constant built-ins such as `len`, `sizeof` and `offset` work in operands as before (9).
- **Compile-time types.** Parameters, locals and the return use only `int`, `real`, `bool`, arrays of these, and `label` (for generators, below). Neither `int` nor `real` exists at runtime, and a runtime type (`u8`, `i16`, a pointer, a struct) in a `const fn` is an error: "'u8' is a runtime type. Use int; the value is checked when it leaves the const fn". Arguments widen into these types (a `const COUNT: u8` passes into an `int` parameter). When a value leaves compile time into a `u8`, `u16` or `data` table, the compiler checks that it fits and reports an error if not, as for constant expressions (3.1). Strings and structs are not compile-time values.
  - `int` is a signed 64-bit whole number; leaving that range is an error, as in constant expressions (3.1). It never wraps: write `& $FF` for 8-bit behavior. `/` rounds toward zero, as in 3.1.
  - `real` is a 64-bit IEEE double. A decimal number with a `.` between digits or an exponent is a `real` literal (`1.5`, `0.25`, `2e3`; `0..25` is still a range), allowed only in compile-time code; in runtime code it is an error that says to compute the value with a `const fn`. Functions: `sin`, `cos`, `tan`, `atan2`, `sqrt`, `pow`, `exp`, `log`, `log2`, `abs`, `min`, `max` (angles in radians), and the constants `PI` and `TAU`. Division by zero, and `sqrt` or `log` of a negative number, are errors, so no NaN or infinity reaches a table.
  - **A `const` may hold a `real`**: `const SCALE = 1.5`, `const K = PI / 128`. It has no type written and is used only in compile-time code (a `const fn`, a list built with `for`, another constant, an initial value computed at compile time); in runtime code it is the error a `real` literal gets. A `const` holds an `int`, a `real` or a `bool`, never an array: an array the program reads is `data` ("'T' is an array, which a const cannot hold. Use data").
  - An `int` becomes a `real` where one is expected (`i * 1.5`); `int / int` stays whole-number division. A `real` never becomes an `int` by itself: `round(x)` (halves away from zero), `floor(x)`, `ceil(x)` and `trunc(x)` give an `int`, and a `real` where an `int` or a runtime type is expected is an error naming them. `as` does not round a `real`.
- **Arrays** have a length fixed when they are made: `repeat(value, count)` (`repeat(0, n)`, `n` may be a parameter) or a list built with `for`. Inside a `const fn` an array may have 0 elements; a table made from one needs at least 1 (3.2). `len(t)` is the length. A `const fn` may return one, with the type written `[int; _]`. A `data` table or a `var` global takes it with a written length, which is checked, or with `_`, which takes the array's length (4): `data sine: [u8; _] = tables.sine(256)`. Each element is checked against the table's type.
- **`repeat(value, count)`** is an array of `count` copies of `value`, wherever compile-time code runs: `data spaces: [u8; 40] = repeat($20, 40)`, `var row = repeat(0, n)` in a `const fn`. It is a compile-time built-in like the list below; in runtime code it is an error, since it would be a hidden loop: "'repeat' builds an array at compile time. Use a 'for' loop to fill the array at runtime". `[value; count]`, Rust's spelling, is an error: "Write repeat(7, 4)"; in Grousy, `[T; n]` is only an array type.
- **Array-building syntax: `[expr for i in range]`**, in `const` and `data` declarations, `var` globals' initial values and `const fn`. The range has the forms and meanings of a `for` loop (5.1): `0..n`, `0..=n`, `9..=0 step -1`, `step k`, with compile-time bounds. The expression may use `i` and anything a `const fn` may: `real` values, the math functions and calls to `const fn` (`data sine: [u8; _] = [round(128 + 127 * sin(i * TAU / 256)) for i in 0..256]`). One `for`, no filter, no nesting; anything more is a `const fn` with ordinary loops. In runtime code it is an error, since it would be a hidden loop: "A list built with 'for' is computed at compile time. Use a 'for' loop to fill the array at runtime".
- **What a `const fn` reads:** constants (typed ones as their value), module parameters (2.2), `sizeof` and `offset(T.field)` (10), and `data` tables element by element, including `include_bytes` tables (from V2 fixes 4, decision 2026-12-24: of a table of structs, a field of an element, `t[i].f`, or an element of its array field, `t[i].f[j]`; a whole record is an error that says so; of a single `data` struct, a field, `p.x`). `_ = f()` (5) runs the call. Not a `var`, even one with an initial value ("'score' is a variable, which a const fn cannot read. Use a const or data"), not a `volatile` or fixed-address table over an overlay, and not `addr()`, which is decided after compile-time evaluation. (An `emit` operand may name addresses, since it is assembled after placement like any asm block.) Evaluation follows dependencies, as constants do; a cycle is an error.
- **A step limit** of 10,000,000 steps (a statement run or a loop pass) for each top-level evaluation: one `const`, `data` or initial value, or one generator call in assembly. The error names the `const fn`, its line, and the declaration or asm line that started it: "'sine' did not finish after 10,000,000 steps (called from main.grousy:5). Check its loops for one that never ends". There is no setting.
- A `const fn` can live in an imported module (2.2), so table generators can be shared between programs as Grousy scripts: `import tables` … `data sine: [u8; _] = tables.sine(256)`. Reading files from compile-time code (e.g. converting an image into sprite data) is a possible later extension; `include_bytes` tables can already be read.
- No built-in for the bits of a `real`: `floor`, `log2` and `pow` split it into sign, exponent and mantissa, enough for the float library (M24) to build its constants.
- **A module's own function hides a compile-time built-in of the same name** in that module's `const fn`s: in `float`, which declares `floor`, `trunc` and `abs`, `floor(x)` inside `float.of` names `float.floor`, and is the error "'floor' runs on the 6502, so compile-time code cannot call it". A name has one meaning inside a module (rule 3); such a module uses another built-in (`round`) or names its function differently. Other modules are not affected.
- **`assert` inside a `const fn`** is a statement with the form of the top-level `assert` (below): `assert e <= 127, "float.of: the value is larger than the largest float, about 1.7e38"`. When the condition is false, compilation fails with the message, at the `assert` line with "(called from main.grousy:3)", like any error raised while a `const fn` runs. The condition is a compile-time `bool` and may use the function's parameters and locals; the message is a string literal. `assert` is a statement only in a `const fn`; in runtime code it is an error ("An assert is checked at compile time. Write it at the top level or in a const fn").

**Code generators (`emit`)** (M22). A `const fn` may build assembly with all of its control flow (`while`, `if`, nested loops, its own variables). Each `emit { ... }` adds instructions to the asm block or `asm fn` that called the generator. This is for generated "speedcode": unrolled copies, plotters, sprite clearing, any repeated code whose shape depends on parameters.

```
const fn copy_rows(src: int, dst: int, rows: int, skip: int) {
    var r = 0
    while r < rows {
        if r != skip {
            emit {
                lda src + r * 40, x
                sta dst + r * 40, x
            }
        }
        r += 1
    }
}

asm fn shift_left() {
    ldx #0
.loop:
    copy_rows(SCREEN + 1, BACK, 25, 12)     // 24 row copies placed here
    inx
    cpx #39
    bne .loop
}
```

- **Instructions, not text.** An `emit` fragment is parsed like an asm block when the `const fn` is read, so a typo is reported at the `emit` line even if that line never runs. Its operands are compile-time expressions, which may use the generator's variables and parameters and call other `const fn`. No string pasting.
- **Called only inside assembly**: an asm block or `asm fn` body names the generator on a line of its own. A generator call in Grousy code is an error, so a Grousy statement never expands into generated code. A generator is any `const fn` without a return value named on an asm line, also one with no `emit` of its own that only calls other generators. A `const fn` that returns a value cannot emit, also through the `const fn`s it calls: "'h' returns a value, so the const fns it calls cannot emit assembly", an error when the `emit` runs. (A generator that also returns a value, such as the cycles of the code it emitted, is left out until a cycle-exact generator needs it; roadmap.)
- **Arguments** are compile-time values, as for any `const fn`. A program variable is not one ("'x' is a variable, whose value is not known at compile time"); a generator names the variable in its `emit` text, or takes its address as a `label` (below): `copy_rows(addr(back) + 1, addr(screen), 25, 12)`.
- The finished block is ordinary assembly: the compiler computes its register, flag and variable effects (9), and it is never changed afterwards.
- **Labels.** The local `.labels` of one `emit` are its own, so a loop emitting `.skip:` gets a fresh label each time; the generator's code cannot name them outside the fragment. Every other label is a `label` value: an address decided when the program is placed (a branch to it stores the distance, which the assembler works out). A `label` comes from one of three places:
  - `label()`, in a `const fn`: a new label. `var top = label()` makes one, `emit { top: }` places it, `emit { bne top }` refers to it, in any of the generator's fragments, and it can be passed to another generator. Placing it twice, or never when it is used, is an error.
  - `addr(name)` of a global, `data` or function, as an argument or in the `const fn`: already placed by the compiler.
  - a `.label` of the calling asm block, written as an argument on the call line: `clear_rows(0, 3, .done)`. It must be a label of that block ("'.done' is not a label of this block"), which places it. The generator sees only the labels named in the call.

  In an `emit` operand a `label` may be used alone, plus or minus an `int`, or as `.lo` / `.hi`, as addresses in initial values (4); its number cannot be read, compared or multiplied in the `const fn`, since it is not known yet. `name:` in an `emit` places only a `label()` value: a name that is not a `label` variable is an error, since an `emit` creates no named symbol ("'finish' is not a label variable. Make one with 'var finish = label()'"), as is placing a label from `addr()` ("'dst' is the address of 'buf', which is already placed. Use label() for a new label") or from the calling block ("'done' is placed by the calling block"). `label()` outside a `const fn` is an error: "A label() value is only for emit in a generator".
- **Listing and errors.** Each generated instruction shows the `emit` line it came from and the call that ran the generator: the listing shows the call line once, then each generated instruction under its `emit` line with "(generated by line N)". An error in the generated code (a branch out of range) is reported at the `emit` line with "(generated by the call at main.grousy:12)", as module asserts name the import line (4.1). Every error raised while a `const fn` runs is reported at its line in the `const fn`, with "(called from main.grousy:5)" after the first sentence. `grousy --json` gives the call's location as a field of its own, `calledFrom`, besides the message; like `suggestion`, the field is in every diagnostic and is `null` when the error is not in a `const fn` or generated code.
- A generator may call other generators, and may live in an imported module (2.2), so generators can be shared between programs.
- Grousy statements cannot be generated: there are no macros and no textual preprocessor. Generators, module parameters (2.2) and `assert` are the compile-time tools.

**Compile-time `assert`**: a top-level declaration that generates no code and fails compilation with its message when the condition is false:

```
assert COUNT >= 8 && COUNT <= 64, "sprites.COUNT must be 8 to 64"
assert sizeof(Enemy) * 32 <= 256, "the enemy table must fit in a page"
```

The condition is a constant `bool` expression and the message a string literal. In a module, the error also names the main file's `import` line when a module parameter caused it, so a wrong setting is reported where it was made.

## 5. Statements

```
if x < 10 { ... } else if x == 20 { ... } else { ... }

while cond { ... }
while true { ... }                 // endless; leave with break or return

for i in 0..10 { ... }             // 0 to 9
for i in 0..=9 { ... }             // 0 to 9
for i in 9..=0 step -1 { ... }     // 9 down to 0
for i in n..0 step -1 { ... }      // n down to 1
for x in 0..40 step 8 { ... }      // 0, 8, 16, 24, 32
for i in a..=b step -1 { ... }     // variable bounds, counting down
for i in 0..len using X { ... }    // loop variable kept in the X register
for _ in 0..10 { ... }             // repeat 10 times, no loop variable

match state {
    0 => idle()
    1, 2 => walk()
    3..=7 => attack()
    _ => {}
}

break; continue; return value
```

- There is one endless loop form, `while true`. There is no C-style `for (init; cond; step)`.
- **`_ = e` reads a value that is not wanted** (from V2 fixes 4; decision 2026-12-24): `_ = nes.pad_port[0]` is `lda $4016`. For hardware that acts on a read (an interrupt acknowledged, a latch reset). It takes no memory. `e` reads `volatile` memory, reads through a pointer or calls a function; anything else is an error, since the statement would do nothing ("Remove it"). `_` cannot be read, only `=` works with it, and no variable, constant, parameter or function can be named `_`.
- **Evaluation order.** Function calls and reads of `volatile` memory in one statement happen in source order, left to right: in `(rand() + 1) << 2 | rand()` the left `rand()` runs first, in `f(g(), h())` `g` runs before `h`, and in `a[f()] = g()` the index's call runs first. In an assignment to an indexed place (`a[i] = v`, `a[i] op= v`, also with a record or pointer index), the index is evaluated before the value. In a compound assignment the index is evaluated once, and the element read and written is the one it chose: `counts[pick()] += 1` calls `pick` once, the same as `var i: u8 = pick()` then `counts[i] += 1` and with the same code (roadmap "V1 fixes 2"; decision 2026-11-22, question 185). A read through a pointer that is not constant has no promised order relative to the other reads of volatile memory in the same expression, whether they go through a pointer or not: `b + (p[i] as u8)` with a volatile `b` can read `p[i]` first. Each value is still read once, low byte first. A program that needs the order writes two statements, or uses a constant pointer or a declared `volatile` variable for each of the reads (decision 2026-12-24, question 256). The order of the other parts is unspecified, since it cannot be seen, with one exception: a variable that a call in the same statement changes. In `x = seed + next()` where `next` changes `seed`, whether the old or new `seed` is added is unspecified; write the call or the variable into a local first.

### 5.1 `for` loops

`for` is a counted loop. Unlike a `while` loop with a counter, it guarantees how the loop variable changes, which lets the compiler choose the best loop shape (section 11).

- `a..b` excludes `b`, `a..=b` includes it.
- **The bounds and step are evaluated once**, before the loop starts.
- **The loop variable is read-only inside the body.** It changes only by the step, at the end of each pass.
- **Direction comes from the step alone.** Without `step` the step is 1 and the loop counts up, whatever its bounds; a negative `step` counts down: `for i in 9..=0 step -1`, `for i in n..0 step -1`. The bounds never decide the direction, so it can be read from the loop header without knowing which bounds are constants. A loop that counts up and can never run, whatever its variables hold, is an error, since it is almost always a down-count without its step: both bounds constant with the start past the end (`9..=0`, `255..=0 step n`), or an unsigned counter ending before the constant 0 (`n..0`): "'9..=0' counts up, so it never runs. Write 'step -1' to count down" (with a variable step, "Use a constant negative step to count down", since a variable step cannot be negative). A loop whose variables decide whether it runs is allowed, with no warning: an unsigned `n..=0` runs once when `n` is 0 (also `a..=0 step n`), and a signed `n..=0` counts up from a negative `n`. (Before 2026-11-11 the bounds chose the direction; decisions.md.)
- `step` is a non-zero constant, 1 when not written.
- **Variable step:** a loop that counts up with a `u8` counter may have a `u8` expression as its step, evaluated once like the bounds: `for m in (n << 1)..=255 step n`. It follows the rule for a variable end below: the loop stops when adding the step carries past 255, so `..=255` compiles to `adc` / `bcc` with no compare (section 11). A step that is 0 at runtime never ends the loop; the compiler adds no check (design rule 1). A negative or 16-bit variable step is an error. As in C, `for i in x..=y step 2` matches `for (i = x; i <= y; i += 2)`, and `x..y` matches `i < y`.
- With a step other than ±1, the counter can jump past the end. With constant bounds the compiler computes the last value and compares against the value after it, as usual. With a variable end, the loop tests "less than" (`cmp` / `bcc`) instead of "not equal", and stops if adding the step carries past the end of the type (e.g. 250, 254, then 258 would wrap to 2). This costs a few extra instructions per pass.
- **Constant ranges:** an empty range (`5..5`) generates no code, with no warning (13), since a module parameter of 0 (`0..COUNT`) is how an option is turned off. A range with one value (`5..=5`) generates the body once, with no loop instructions. The compiler never unrolls longer loops on its own.
- **Variable bounds:** if the range can be empty at runtime, the compiler adds one check before the loop. This costs a few cycles per loop, not per pass, and is left out when the compiler can prove the range is not empty.
- `_` as the loop variable means the value is not needed. The compiler may then count in either direction, e.g. `dex` / `bne`. A loop with `_` is never slower than the same loop with a named counter that the body does not read, so writing `_` (as the unused-variable warning suggests, 13) never costs cycles.
- The loop variable is `u8` unless the values it takes need more. With constant bounds, the type comes from those values, not from the bounds as written: `0..256` (0 to 255), and `0..len(buf)` over a 256-byte array, count with a `u8`, which ends the loop with `inx` / `bne`; `1..257` (up to 256) needs a `u16`. With a variable bound, the type comes from the bound's type. One exception: a `u8` variable start with an exclusive end of exactly 256 (`start..256`, `start..len(page)` over a 256-byte array) counts with a `u8` from `start` to 255, ending with `inx` / `bne` as `0..256` does, the natural way to walk from an offset to the end of a page (decision 2026-11-15, question 172). `using X` or `using Y` keeps it in that register.
- **Signed loop variables.** If a bound is a negative constant or has a signed type, the loop variable is `i8` when the bounds fit in -128..127, and `i16` otherwise: `for i in -10..10`, `for i in n..=0 step -1` (n: `i8`). A signed bound with an unsigned variable bound (`-5..n`, n: `u8`) is an error, as mixing signed and unsigned is anywhere (3.1); write `n as i8`. The rules above apply unchanged, with the order of values signed:
  - With a step of ±1 the code is the unsigned code: the counter steps through the same bytes and is tested for equality. Only where order matters does the code differ.
  - With variable bounds, the check for an empty range before the loop is a signed compare, a few bytes more than the unsigned check, once per loop. `n..=0 step -1` and `n..0 step -1` need none: the `ldx n` sets the sign flag, which is the check.
  - With a step other than ±1 and a variable end, the loop stops when adding the step overflows past the end of the type (the V flag, the signed form of the carry rule above), and the test against the end is a signed compare: the end is flipped (`eor #$80`) once before the loop, and the counter is flipped before each `cmp`.
  - An `i8` or `i16` counter takes only a constant step; a variable step is an error. `using X` / `using Y` is allowed on an `i8` counter, not on an `i16` one (as for `u16`).

### 5.2 `match`

- The value is a `u8` or `i8`. A 16-bit value is not supported yet (match on `.lo` or `.hi`, or use `if`); `bool`, pointers and structs are errors.
- One arm per line: `patterns => body`, where the body is a block or one statement.
- Patterns are constant expressions (numbers, characters, `const`s), alternatives separated by `,`, and inclusive ranges `lo..=hi`. `lo..hi` is an error: a range in a match includes its end.
- `_` matches every other value. It must be alone in the last arm. Without `_`, a value that matches no pattern skips the match.
- A value in two patterns, or an empty range, is an error. There is no fall-through.
- Code shapes: section 11.
- **`indexed match`.** A plain `match` is always a chain of compares; `indexed match` is always a jump table: the value, minus the lowest pattern value, indexes a table of arm addresses, 2 bytes per value from the lowest pattern value to the highest (the span; the report shows the tables). A value inside the span that no pattern lists goes to `_`, or skips the match without `_`. A value outside the span is not checked, as an array index is not (3.2): it jumps through whatever bytes follow the tables. In test runs the emulator reports it, with the source line, and stops the run (14.4). A value that cannot leave the span needs no care: `indexed match op & 15` with patterns 0 to 15. `indexed` is the word of 3.3, meaning a table the compiler generates; it is a word only before `var` and `match`.

## 6. Functions

```
fn add(a: u8, b: u8) -> u8 { return a + b }
fn plot(x: u8 using X, y: u8 using Y) { ... }
fn get_pos() -> u16 { ... }        // returned in A (lo) / X (hi)
fn collides(i: u8 using X) -> bool using carry { ... }
inline fn wait_frame() { ... }
```

### 6.1 Calling convention

- **Parameters** without an annotation are ordinary variables in the callee's frame. The caller stores the arguments directly into them, then calls: `move_to(10, 20)` is `lda #10` / `sta move_to.x` / `lda #20` / `sta move_to.y` / `jsr move_to`. No copying or stack is used.
- Function calls inside arguments, as in `f(a, g(b))`, run before any parameter of the outer call is written. `f` and `g` may share memory (8.1), so writing `f`'s parameters first could let `g` overwrite them.
- Grousy code cannot read a function's parameters from outside the function. After the call, their memory may already be in use by another function.
- `using` always means "kept in this register or flag". A parameter written `using A`, `using X` or `using Y` is passed in that register. A `u16` parameter can use a register pair: `using AX`, `using AY` or `using XY` (low byte first).
- **Return values:** `u8`/`i8` in A; `u16`/`i16` in A (low) and X (high); `bool` in the carry flag. Other placements can be written out: `-> u8 using Y`, `-> u16 using XY` (any register pair `AX`, `AY`, `XY`, low byte first), `-> bool using zero` (the Z flag), `-> bool using negative` (the N flag).
- **`-> bool using overflow`** (the V flag), for testing what `bit` copies from bit 6 of memory, or the signed overflow of an `adc`/`sbc`. Allowed on an `inline asm fn`, an `asm fn` and a routine at a fixed address (6.6), where the instructions that set V are visible or documented; not on a plain `fn`, since the 6502 has no instruction that sets V (`clv` only clears it), so `return true` would need a trick such as `bit` on a byte with bit 6 set. A return value only, never a fixed input (6.6). `if f()` is `bvc skip`; an empty body reads the V flag left by the `asm` block before it, under the rules of section 7.
- **A parameter `using X` or `using Y` stays in its register** (from V2 fixes 3; decision 2026-12-24) while the body never assigns it, every call and `asm` block in the body keeps the register, and nothing else in the body needs it (`p[i]` needs Y): `from[i] = next_byte()` then `left[i] -= 1`, with `next_byte` `keeps X`, is `jsr next_byte` / `sta from,x` / `dec left,x`, as with a `for` counter `using X`. This holds in an `inline fn` too. Otherwise the parameter is stored on entry. It is code quality, not a promise: only `keeps` is checked.
- Registers not used for return values may be changed by any call. The compiler knows each function's actual register use and uses that instead where it can.
- **`keeps` on a function with a body** (roadmap "V1 fixes"; decision 2026-11-21, question 181): `fn hits(o: u8) -> bool using carry keeps Y { ... }`, written after the return type and before the body, lists registers (`A`, `X`, `Y`) the function leaves unchanged, so a `for ... using Y` loop may call it (6.6). On a compiled `fn` or `inline fn` the compiler checks it: the body's code indexes with the other register, and a statement that needs the kept register (`p[i]` needs Y), a call to a function that does not keep it, or a return value in it is an error naming the statement. Nothing is saved and restored behind the program's back (rule 1). On an `asm fn` it is a promise, as on a routine at a fixed address (6.6): the compiler does not follow the block's code. The compiler's own knowledge of a function's register use (above) never allows such a call by itself, so changing a function's body cannot break a loop elsewhere without an error at the function. `keeps A` is allowed and checked in the same way, so it suits a body that never needs A (`n += 1` is `inc n`). `keeps` on an `interrupt fn` that only the CPU runs is an error, since the handler saves and restores what it changes, or what its `saves` lists (6.3) ("Remove 'keeps'"); an interrupt part called from another handler is checked as a `fn`. On a routine at a fixed address `keeps` comes after the address (6.6); written before `@` it is an error that says so (decision 2026-11-21, question 183).

### 6.2 Inline functions

`inline fn` bodies are copied into each caller. An inline function has no frame of its own: its parameters, locals and temporaries go in the frame of each function that calls it, as in C. All copies in one caller share one set; two callers have two sets. So inlining saves the `jsr`/`rts` but adds the inline function's variables to every caller's frame; frames are shared between functions that are never active at the same time (8.1), so this usually costs little. Because each caller has its own set, an inline function with locals may be called from main and from a handler.
- Calling an inline function counts as a call (e.g. in a `for ... using X` loop, where it is allowed only when it keeps X, 6.1).
- A function that an inline function calls is still one function, with one frame: if it has memory of its own, calling it through the inline function from two roots shares that memory between the roots (8.1).
- A function reachable from two roots that calls an inline function with variables has those variables in its own frame, so they are shared between the roots (8.1).

`inline asm fn` copies its assembly into each caller in place of the `jsr`; its parameters must all be registers (fixed inputs and memory parameters are errors) and the compiler adds no `rts`. Its body may start with `var` lines for work variables (section 9), which go in each caller's frame like the variables of an `inline fn`. With a flag return it is a cheap way to test a flag (section 7).

**The compiler never inlines a function on its own** (decision 2026-12-23), also not one with a single caller: `inline` in the source says so, and the listing shows a `jsr` where the source has a call.

**A pointer parameter that stands for a known address** (from V2 fixes 2; decision 2026-12-23). In a copy of an `inline fn`, a pointer parameter that the body never assigns, and whose argument is `addr()` of a variable, an array or a field, or a constant address, each plus or minus a constant (also an element with a constant index, 3.4), is replaced by that address: `p[i]` is `lda x,y`, not `(p),y`, `p.lo` is the variable's own byte, and the pointer takes no memory. The accesses then follow the variable's own rules, not those for pointers: for volatile memory (4), and for an index outside the variable, which is not supported, as for an array (3.2; decision 2026-12-24, question 255 (e)). A helper that runs past its variable on purpose is not `inline`, or takes an address known only at run time. An argument that is only known at run time keeps the pointer. From V2 fixes 4 (decision 2026-12-24), three more:
- The parameter plus or minus a constant is a known address too: `(p + 32)[i]` is `sta x+32,y`, and `p + 32` may be handed on to another `inline fn`. The same holds outside an `inline fn`: `addr(x)[i]` and `(addr(x) + 32)[i]` make no pointer.
- A use of the parameter counts as a use of the variable when zero page is given out (8.2).
- **A parameter that stands for a variable.** A `u8`, `i8`, `u16`, `i16`, `bool` or pointer parameter without `using`, that the body never assigns, takes the address of or names in assembly, and whose argument is a variable of the same type, is that variable in the copy, with no store and no memory of its own; a loop counter in a register stays there. Only when nothing in the body can change the variable while the parameter is still read: not an argument that is `volatile`, one the body assigns, a global that a function called in the body assigns, one whose address is taken when the body writes through a pointer or calls a function, or a variable of a module in a bank or an overlay, unless the function that has the copy is in the same module (the body may show another bank, and the address then holds something else; decision 2026-12-24, question 260). A global pointer used this way is one that is dereferenced, so it must be in zero page (8.2, step 2). Otherwise, and for any other expression (`v + 1`), the value is copied as before.

**A parameter that stands for a constant** (from V2 fixes 3; decision 2026-12-24). In a copy of an `inline fn`, an integer or `bool` parameter without `using`, that the body never assigns, takes the address of or names in assembly, and whose argument is a constant, is replaced by that constant and takes no memory. The constant has the parameter's type, so arithmetic with it wraps as it does with a variable (`n + 1` with a `u8` `n` of 255 is 0), and the copy does the same as before in every case. A branch that the constant rules out is left out of that copy, with no warning, since another call may need it. `play(addr(song), len(song))` with `song + size` in the body is then one constant address.

### 6.3 Interrupt handlers

`interrupt fn raster() { ... }` saves and restores the registers it changes and ends with `rti`; the CPU saves the flags.

- A register is saved if any instruction in the handler changes it, including instructions in asm blocks. Any `jsr` counts as changing A, X and Y. X and Y are saved through A, so A is saved whenever X or Y is. The order is A, X, Y.
- **`saves` gives the list instead** (from V2 fixes 4; decision 2026-12-24): `interrupt fn frame() saves A, X { ... }`, written where `keeps` goes, saves and restores exactly the registers listed, and `saves none` none. Without it nothing changes: the rule above holds.
  - **It is the programmer's promise, obeyed and not checked.** A register that the handler changes and does not list comes back changed in the interrupted code, with no error and no warning. Three things change registers besides the handler's own lines: the functions it calls, the registers that the compiler chooses for its code (another compiler version may choose others), and the saving itself. X and Y are saved through A, so `saves X` alone gives A back changed; write `saves A, X`. The listing shows what is saved and every instruction.
  - The registers are `A`, `X` and `Y`, saved in that order however the list is written; `none` stands alone. A register given twice, a pair, a flag or an empty list is an error.
  - **A warning** when the list has a register that nothing in the handler changes (13). The program is built as the source says.
  - **On a part it is an error** ("'top' is called by 'frame', and the handler that is installed saves the registers. Remove 'saves'"), as it would do nothing. On any other kind of function it is an error too: `saves` belongs to `interrupt fn`.
  - A handler that saves for itself, for instance to store to a register of the machine within a set number of cycles, is `saves none` with the pushes in an `asm` block at its start and the pulls in one at its end. A `return` between them would skip the pulls.
  - `saves` is a word only there, and `none` only after it; elsewhere both are ordinary names.
- **`excludes` names handlers that never run at the same time as this one** (from "Game fixes 1"; decision 2026-12-25): `interrupt fn page_irq() excludes game_irq { ... }`, e.g. two handlers of which only one is installed at a time. It comes after `saves`, if there is one, and takes one or more names separated by commas; a handler of another module by its qualified name.
  - **What it does:** between the two handlers, the compiler treats them as never active at the same time (8.1). A module's `private` variable may be used from both, and their frames may share memory.
  - **It holds for the pair, in both directions,** so one of the two says it. It does not pass on: if `a` excludes `b` and `b` excludes `c`, `a` and `c` may still overlap. It says nothing about main.
  - **It is the programmer's promise, obeyed and not checked,** as `saves` is. If one of the two does interrupt the other, they overwrite each other's memory with no message. The I flag does not stop an NMI: a handler of an NMI can interrupt an IRQ's, and on the Atari a display list interrupt can interrupt the vertical blank's. A handler with `cli` in it lets another IRQ in.
  - **Errors:** on a function that is not an `interrupt fn`; on a part, or naming one ("'top' is called by 'frame'. Write 'excludes' on 'frame'", since the installed handler is the root); a name that is not an `interrupt fn`; the handler itself; the same name twice.
  - `excludes` is a word only there; elsewhere it is an ordinary name.
- The handler starts with `cld`, since main may be in decimal mode (the `bcd` library, or an asm block with `sed`) when the interrupt arrives. Decimal mode only changes `adc` and `sbc`, so `cld` is left out when the handler executes neither: no `adc` or `sbc` in its code or asm blocks, and no `jsr`. `saves` does not change this rule: `cld` is about the flags, which the CPU saves, and it comes before the registers are saved.
- Code the compiler cannot follow, such as an asm `jmp` out of the handler, saves and restores registers itself, and clears decimal mode itself: a `jmp` does not count as a `jsr` for the `cld` rule. A handler that chains to other code (`jmp $EA31`) and may interrupt decimal-mode code puts `cld` in its asm block.
- A handler cannot be called from ordinary code, neither from Grousy nor with `jsr`. Naming it in assembly (`lda #raster.lo`) or with `addr(raster)` is not a call.
- **An `interrupt fn` may be called from another `interrupt fn`.** The called one is then compiled as a *part*: its body ending in `rts`, with no register saving and no `rti`; the installed (outer) handler saves registers once and ends with the one `rti`. Each `interrupt fn` has one form: a part if it is called, otherwise a handler. Calling one and also installing it (its address taken) is an error. A library that offers both writes a small handler that calls the part (`interrupt fn handler() { top() }`), which costs one `jsr`/`rts`. This lets a program combine library interrupt code (a sprite multiplexer, a scroller) in one handler it installs itself:
  ```
  interrupt fn frame() {
      if sprites.raster() { scroll.top() }
  }
  ```
  A part may have register parameters and a return value (e.g. `-> bool using carry`); such an `interrupt fn` cannot be installed (`addr()` of it is an error). A part reached from two handlers is an error, as for any function with memory (8.1).
- **A part is never `inline`.** Code to copy into a handler is a plain `inline fn`, which a handler may call as any function may; it costs no `jsr`, so the handler saves only what the copy changes. `inline interrupt fn` is an error that says so ("Remove 'interrupt'").
- Every `interrupt fn` in the main file is compiled, even if nothing installs it. A module's handler is compiled only when a compiled function names it.
- **Installing a handler is platform specific**, done by platform library functions (e.g. in `c64`) or an asm block, using `addr()` (6.5).

### 6.4 No recursion

The compiler builds the full call graph. A cycle in the call graph (recursion) is a compile error. This is a permanent design decision, not a v0 limit: it is what allows every local variable to have a fixed address (section 8.1). Supporting recursion would need a software stack, which makes every local variable access slower, in every function.

Algorithms that are naturally recursive (flood fill, tree walks) use an explicit stack: an array plus an index, in a loop. The cost is then visible in the code.

### 6.5 Function addresses

`addr(f)` is the address of function `f`, a `u16` constant that costs nothing: `irq_vector = addr(raster)`, or a jump table in `data` (with a constant offset or `.lo` / `.hi`, as for any address in an initial value, 4).

- Allowed for functions without memory parameters (register parameters are fine), since a call through the address cannot set them. An error for `inline fn`, which has no single body.
- The compiler cannot see calls through an address, so a function whose address is taken, and every function it reaches, get frames that overlap no other frame (8.1). For an `interrupt fn` or a routine at a fixed address nothing changes.
- A handler that the CPU calls must be an `interrupt fn`; an ordinary function ends with `rts`. The compiler cannot check this: `addr()` gives a plain `u16`, so `c64.set_irq(addr(plain_fn))` compiles. It is a documented convention of the installing functions. The exception is a handler entered with the registers already saved and left through a routine that never returns (6.6), which is a plain `fn` (`c64.set_kernal_irq_fast`, 10.1).
- In assembly, `#f.lo` / `#f.hi` take the address of `f` like `addr(f)`; `jsr f` and `jmp f` are calls. Assembly may take the address of a function with memory parameters, since it can set them itself.
- A function reached only through its address has no known root, so the compiler cannot see when it runs (8.1). Calling it through its address from two roots (main and a handler) is the program's responsibility, like `keeps` (6.6). Globals it uses count as used from an unknown root, so any it shares with other code are volatile.

**Planned: calls through pointers** (not built, not scheduled). A variable can hold a function address and be called like a function. The compiler cannot see which function runs, so the variable's type lists every possible target, which keeps the call graph complete:

```
var handler: fn() targets [idle, walk, attack] = idle
handler = walk
handler()                          // jsr to a "jmp (handler)" stub
```

### 6.6 Routines at a fixed address

A routine that already exists in memory, such as a KERNAL routine in ROM, is declared as a function with no body, placed with `@`:

```
fn chrout(ch: u8 using A) @ $FFD2 keeps X, Y
fn getin() -> u8 using A @ $FFE4

chrout('A')                        // lda #$41 / jsr $FFD2
```

- A call is a direct `jsr` to the address. No stand-in function is generated.
- The address is a constant expression, as for any `@`.
- **Parameters must be passed in registers** (`using A`, `X`, `Y`, `AX`, `AY`, `XY`). A memory parameter is an error, since the routine has no frame to write into. Return values follow 6.1, including flags: `-> bool using carry`.
- **Fixed inputs.** A constant in place of a parameter name is a value the compiler passes on every call; callers do not write it. It can go in a register (`3 using X`) or in the carry (`true using carry`, `false using carry`). Fixed inputs and ordinary parameters can be mixed. This lets one routine that takes a mode in a flag or register be declared under several names:
  ```
  fn get_cursor(true using carry) -> u16 using XY @ $FFF0       // KERNAL PLOT: read
  fn set_cursor(false using carry, row: u8 using X, col: u8 using Y) @ $FFF0

  set_cursor(5, 10)                // ldx #5 / ldy #10 / clc / jsr $FFF0
  var pos = get_cursor()           // sec / jsr $FFF0 (row in pos.lo, column in pos.hi)
  ```
  A fixed register value is loaded with `lda`/`ldx`/`ldy #n`, and a fixed carry is one `sec` or `clc` right before the `jsr`, after all other arguments. The carry is the only flag allowed, since it is the only one with both a set and a clear instruction. Fixed inputs are only for routines at a fixed address: an `asm fn` sets them up in its own code.
- **Registers:** the compiler cannot see inside the routine, so it assumes that a call changes A, X, Y and the flags. `keeps` after the address lists registers the routine leaves unchanged (`A`, `X`, `Y`; flags always count as changed). This is a promise taken from the routine's documentation; the compiler does not check it. Several routines may be declared at one address (`io.kernal_load` and `io.kernal_load_own`): a `jsr` to the address counts as keeping what all of them keep, in the `keeps` of an export or an interface's table and in the check of `keeps` on a compiled function, while a `for ... using X` loop and an `asm` block that call one by its name go by that routine's own `keeps` (decision 2026-12-26, question 263). A `for ... using X` loop may call a routine or function that keeps X (likewise Y; `keeps` on a function with a body, 6.1); calls to other functions in such a loop are still an error. From V1 fixes 2 (decision 2026-11-22, gap 32): such a call may pass the loop variable itself to a parameter in the loop's register (`for s in 0..n using Y { if hits(s) { } }` with `fn hits(s: u8 using Y) -> bool keeps Y`), since the value is already there and the function leaves it unchanged; any other argument for that parameter is still an error, since it would overwrite the loop variable.
- **`changes` lists the memory that the routine writes** (from V2 fixes 4; decision 2026-12-24), for a ROM routine with work bytes of its own: `fn rnd() -> u8 using A @ $EFAE changes $5E..=$CD`. It comes last, after `keeps`; each entry is a constant address or a range (`a..b`, `a..=b`), with commas between. When the program uses the routine, the compiler places no variable, parameter or temporary at those addresses, in zero page or elsewhere, for the whole program and not only around the calls. Code or `data` that the build's map puts there is an error; a variable that the program itself places there, with `@` and an address or with an offset in a region, is the program's choice. With `@ region` and no offset the compiler chooses the address, so it skips the memory. Like `keeps` it is a promise from the routine's documentation, which the compiler does not check, and without it the compiler assumes that the routine writes to none of the program's memory. `changes` is a word only there.
- The routine is a leaf in the call graph: it has no frame and calls nothing the compiler knows about.
- In assembly the name stands for the address, as for any function: `jsr chrout`, `lda #chrout.lo`. For a routine with fixed inputs, `jsr get_cursor` is a plain `jsr $FFF0`: the block sets the carry or registers itself. `addr(chrout)` is the routine's address.
- A routine that returns values in more than the return registers of 6.1, or needs other setup, is wrapped in an `asm fn` (section 9).
- **Routines that never return: `-> never`** (from V2 fixes 1; decision 2026-12-23). In place of a return type, `never` says that the routine does not come back to its caller, such as the end of a ROM's interrupt code or a return to BASIC:
  ```
  fn kernal_irq_end() -> never @ $EA81
  fn warm_start() -> never @ $E37B

  if quit { warm_start() }         // jmp $E37B
  ```
  - **A call is always a `jmp`**, never a `jsr`, with its arguments and fixed inputs loaded first as for any call. This is the call's meaning, not an optimization.
  - Nothing after the call runs: a path that ends in it needs no `return` and gets no `rts`, and a statement after it is unreachable (13). The call has no value, so using it as one is an error. It may be made anywhere a call statement may, also in a `for ... using X` loop, since no register has to be kept.
  - Allowed on a routine at a fixed address and on an `asm fn` (a library's `exit()`; not an `inline asm fn`, which has no address to jump to), where it is a promise the compiler does not check, like `keeps`. An `asm fn` still gets its final `rts` under the rule of section 9; from V2 fixes 4 one with `-> never` gets none. On any other function it is an error, and so is `keeps` beside it.
  - **The stack is the program's responsibility.** The `jmp` leaves it as it is. A routine that pulls what an interrupt's entry pushed (`$EA81`) is called only from the handler itself, not from a function that the handler calls, whose return address would still be on the stack; one that sets the stack itself (`$E37B`) can be called from anywhere, `main` included. A library routine's `///` comment says which.
  - In an `interrupt fn` the call is as an asm `jmp` out of the handler (6.3): the registers it saved are not restored, and it does not count as a `jsr` for the `cld` rule.
  - `never` is a word only after `->`; elsewhere it is an ordinary name.
- A function with a body and `@ $addr` (compiled code placed at a fixed address) is not supported yet.

## 7. Flags as values

A `bool` can live in a CPU flag instead of memory. This removes the "load 0 or 1, then compare" step common in compiled code.

```
fn collides(i: u8 using X) -> bool using carry { ... }

if collides(n) { ... }             // jsr collides / bcc skip
```

- Inside a function returning `bool using carry`, `return true` compiles to `sec`/`rts`, and `return cond` evaluates the condition straight into the carry where possible.
- Comparisons evaluate into flags directly: `if a < b` (unsigned) is `lda a / cmp b / bcs skip`.
- An `inline asm fn` with a flag return tests a flag set by its own instructions, with no `jsr`:
  ```
  inline asm fn fire_pressed() -> bool using zero {
      lda #$10
      bit $DC00          // joystick 2 fire, 0 when pressed
  }
  if fire_pressed() { shoot() }      // lda #$10 / bit $DC00 / bne skip
  ```
- With an empty body (`inline asm fn carry_set() -> bool using carry {}`) it reads the flag as the code before it left it, at no cost (`if carry_set()` is `bcc skip`). This is defined only right after an `asm` block: when the statement following the block is `if f()`, `while f()` or `v = f()` (also with `!`), the compiler puts nothing that changes flags between the block and the test. For `while f()`, the test after each pass is defined the same way when the loop body ends with an `asm` block; that block's flag is what the next test reads:
  ```
  asm { jsr read_byte }              // carry set at end of file
  while !carry_set() {
      process()
      asm { jsr read_byte }          // sets the flag for the next test
  }
  ```
  A test reached any other way (a body ending in Grousy code, `continue`) reads whatever flags that code left. The compiler never checks where the flag came from: using it is the programmer's choice. After compiled Grousy code the flags are unspecified (generated code makes no promise about them, and the optimizer may change it), with no error or warning. Prefer putting the instructions that set the flag inside the function.

## 8. Memory model

### 8.1 Static frames and overlays

- Every function has a static frame: its parameters, locals and compiler temporaries, at fixed addresses.
- **Two frames may share memory if the functions can never be active at the same time**, that is, neither is reachable from the other in the call graph. This is computed from the call graph, so total RAM use is the deepest call path, similar to a stack, but with absolute addressing.
- Interrupt handlers are separate roots. Their frames never overlap with frames reachable from the main program.
- **Two handlers of which one `excludes` the other** (6.3; from "Game fixes 1"; decision 2026-12-25) are never active at the same time, so the rule above lets their frames share memory. Where this section speaks of two roots, such a pair does not count as two: a function, a `private` variable or a global that only handlers excluding each other use is treated as used from one root, and is neither an error, nor volatile for that reason, nor in the report's list. With three or more handlers, each pair must be excluded.
- **A function reachable from two roots** (main and a handler, or two handlers) is allowed, with no error or warning. It can be active while any function of either root is, so its frame shares memory with no frame reachable from those roots. It has one frame, not one per root: if a handler calls it while main is inside it, the handler's call overwrites the memory main's call is using (memory parameters, locals, loop counters in memory, the compiler's temporaries), and main's call goes on with those values. Making that impossible is the program's responsibility (decision 2026-11-12), as is any timing between main and a handler. The ways (developer guide): call it in main only with interrupts off (`sei` ... `cli`); make it an `inline fn`, whose variables are in each caller's frame (6.2); give it no memory of its own (register parameters, `using X`/`using Y` loop counters, no locals or temporaries), since the handler saves the registers; or write a second function for the handler. The compiler never copies a function for a second root (14.2). The report (13) lists each function with memory reachable from two roots, with its roots; this is information, not a warning, since the safe ways above would have no way to silence one. Routines at a fixed address may be called from any root.
- **A module's `private` variable used from two roots** is a compile error, e.g. the library's work bytes (`math.w0`-`w2`): the two sides would overwrite each other's values. Public variables and `data` may be shared.
  - Exception: when one of the two roots is an `interrupt fn` declared in the variable's own module, sharing is allowed. A function of that module called only from the module's own `interrupt fn`s (directly or through other such functions) counts as that side too, so a handler's helpers need not be `interrupt fn`s themselves. The module's author wrote both sides, so the sharing is by design, e.g. a `timer` module whose handler counts `private var ticks` and whose `now()` reads it. The variable is volatile, as below.
- A global variable used from two roots is volatile (4), so a main loop that waits for a flag set by a handler reads it on every pass.

### 8.2 Zero page allocation

The platform lists which zero-page bytes are free. The compiler fills them in this order:

1. Variables marked `@ zp`.
2. Pointers that are dereferenced (required for `(zp),Y`).
3. Other variables ranked by estimated access count: each use in the source counts 1, multiplied by 8 for each enclosing loop.

Steps 1 and 2 are guarantees: if they do not fit, compilation fails with an error that lists every zero-page user and its size. Step 3 is best effort: variables that do not fit go to normal RAM.

Frames may overlap in zero page in the same way as in normal RAM, so zero page is shared between functions that never run at the same time. The listing and report show the final zero-page map.

### 8.3 Hardware stack

The hardware stack is used only for return addresses, interrupt entry, and temporaries in a few runtime routines. Expression evaluation does not use it.

### 8.4 Memory layout

The platform gives a default memory map (12.2). A build declares what it changes in its `memory` object, in the project file (12.4; decision 2026-12-14, "Project files"). The map describes the whole program, so it belongs to the build, not to a source file: two builds of one main file may have different maps.

```jsonc
"memory": {
  "program":  [ "$0801..=$1FFF", "$4000..=$9FFF" ],
  "reserved": [ "$2000..=$3FFF" ],                  // VIC bank 0: sprites, character set
  "regions":  { "buffers": "$C000..=$CFFF" },
  "volatile": [ "$D000..=$DFFF" ],
  "zeropage": [ "$FB..=$FE" ]
}
```

Each field is a kind. The kinds without a name hold a list of ranges; the kinds that `@ name` points at hold an object from each name to its range. Every field is optional:

| Field | Meaning |
|---|---|
| `program` | Code, `data` and variables |
| `zeropage` | Zero-page bytes the compiler may allocate (8.2) |
| `reserved` | The compiler places nothing here, except what the program puts there with `@` |
| `regions` | Placed only on request: `var map: [u8; 2048] @ buffers`, also for `data`. `@` stays a location |
| `volatile` | Volatile memory (4), in addition to the platform's volatile areas |
| `overlays` | Overlay areas (8.5) |
| `banks` | Bank areas: windows in each of which one of several banks of a cartridge's ROM is visible at a time (8.5, 14.1) |
| `chr` | NES only: CHR ROM, the tile memory the PPU reads; its range is in the PPU's addresses, not the CPU's (12.2) |

A platform's own map (`platform.json`, roadmap "Platform packages") uses the same fields, and two more that only a platform may use: `rom`, ROM as the machine starts, and `ram`, the NES's variable RAM. In a build they are errors, as `chr` is off the NES. A kind may be platform-specific, like `chr`; the board (below) lists which it accepts, and another target's kind is an error.

- **A range** is a string, `"start..=end"`, inclusive. In a build, `start` and `end` are constant expressions read as at the top level of the build's main file: literals, the main file's constants, and the constants of modules the program imports as `module.NAME` (`"player_api.CODE_FIRST - 2..=player_api.CODE_LAST"`, 12.3). An error in a range is reported at its place in the project file. In `platform.json` a range is two number literals, and every address, byte or register value is a string holding one number literal as Grousy source writes it (2.1): decimal, `$` hex or `0b` binary, with `_` separators (`"$0801"`, `"2049"`, `"0b0000_1000"`); counts and flags are JSON numbers (decision 2026-12-16, "number strings in `platform.json`").
- **Cartridge images.** A build's `cartridge` field, `{ "board": "uxrom", "options": ["vertical"] }`, means the build is a cartridge image for that board instead of the platform's disk file. The board name and its options are platform-specific: 12.2 lists, for each platform, the boards it supports, the options each takes, the output format, the startup code, the board's fixed and bank areas, and the library module that selects banks. On the NES the field is required, since every NES program is a cartridge; elsewhere it is optional. A board or option the target does not have is an error that lists the target's boards or the board's options. Settled 2026-11-14 for every platform; built for the NES in M27. The C64's and the Atari's boards are settled 2026-12-13 (12.2) and built in the roadmap's "Cartridges 1" and "Cartridges 2".
- **Replacing or adding.** If the build has any `program` range, the `program` ranges replace the platform's program and variable areas; the same for `zeropage` ranges and the platform's free zero page. The other kinds add to the platform's map and take their range out of any program area and out of the free zero page. A map with only `reserved` ranges keeps the platform's areas.
- **Functions are placed whole.** A function never crosses from one area into another; the compiler never inserts a `jmp` to continue it elsewhere. Code that does not fit gives an error that lists the areas and what is in them.
- Ranges may not overlap, except that a `volatile` range may lie in any other kind.
- **Several `program` areas:** code and initialized `data` fill the areas in the list's order; the variables, as one block, go in the first area that has room after its code (on the NES's `mmc1` board, one block in each of its two memories, 12.2). `@ region` places a variable elsewhere.
- **Zero page** is allocated in order through the `zeropage` ranges: a build's ranges in address order, a platform's own ranges in the order its description in 12.2 lists them (the Apple II fills `$50–$FF` first). A variable the program requires in zero page that would cross the gap between two ranges is an error; one the compiler chose for zero page goes to RAM instead, and a required one that does not fit moves the compiler's choices placed before it to RAM, so the error comes only when the required variables themselves reach the gap (decision 2026-11-13, question 140). In a program where `changes` of a routine it uses (6.6) takes bytes out of the free zero page, a required variable that would cross any gap goes to a later range instead, and the error comes only when no range has room (decision 2026-12-24, question 259).
- A region, overlay, bank or chr name may not be the name of a constant or other symbol of the main file, or of a module it imports; that is an error, so `@ name` has one meaning. Names are unique across the four kinds. A declaration in any module may be placed in a region by name (`noinit var buf: [u8; 16] @ buffers`, `data font @ tiles` in a font module). A region name that a module uses after `@` may not also be the name of a symbol of that module; that is an error too.
- A program with `main` starts at the platform's code start (C64: `$0801`, with the BASIC line), so its first `program` area must begin there.

**`data` at a fixed address**: `data sprite @ $2000 = [...]` places the bytes there, in a `program` or `reserved` area (the usual case: VIC graphics in a reserved range), or, for a module placed in an overlay area, in that area (8.5). The program file covers every byte from its lowest to its highest used address, so a gap between areas is filled with zeros and makes the file longer; the report shows the file size.

### 8.5 Overlays

An overlay is a set of modules that is loaded into an overlay area when the program needs it, e.g. one level of a game from disk. Overlays in the same area replace each other. The build declares the area (8.4) and the main file places a module with `@` on its import:

```jsonc
"memory": {
  "program":  [ "$0801..=$5FFF" ],
  "overlays": { "levels": "$6000..=$7FFF" }
}
```
```
import level1 @ levels
import level2 @ levels
```

- **One build.** The whole program, overlays included, is compiled together, so the call graph, frame sharing (8.1) and zero-page allocation work as everywhere else.
- **Output:** one file per overlay, named after its module (`level1.prg`), loading at the start of its area. It holds the module's code, `data` and global variables with their initial values (zeros included), so loading it also sets its variables. Startup code never touches an overlay's variables.
- **What is in an overlay:** only the placed modules. Modules they import stay resident unless placed too. The main file cannot be in an overlay.
- **Several modules in one overlay** (from "Game fixes 1"; decision 2026-12-25): `@` followed by the name of an overlay's module, in place of the area's, puts a module in that overlay's file:
  ```
  import level1 @ levels
  import song1  @ level1          // in level1.prg, with level1
  ```
  - The two are one overlay: loaded together, they may call each other and use each other's variables and `data`. Everything this section says of an overlay's module holds for each of them, so every load sets `song1`'s variables again. The file is named after `level1`, and starts at the area's start.
  - The imports may be in any order. As for a bank, the compiler chooses the modules' order in the file, the report lists them, and an import that places a module is never warned as unused (13).
  - A module is in one place only. Code and `data` that two overlays use stay resident, or go in an overlay of another area.
  - Errors: a name after `@` that is neither an area nor a module that the main file places in an overlay area directly (for `@ song1`: "'song1' is in the overlay 'level1'. Write '@ level1'"; for a module in a bank: write the bank, `@ levels[1]`, which modules already share); `implements` on `song1` ("Write 'implements' on the import of 'level1'"); an overlay that does not fit its area, which lists its modules and their sizes.
- **Calls:**
  - An overlay may call resident code, its own code and overlays in other areas.
  - A call between two overlays in the same area is an error, since they are never loaded together.
  - A call from resident code into an overlay is a plain `jsr`. Having that overlay loaded at that moment is the program's responsibility; the compiler cannot check it, and a check at run time would cost every call.
- **Shared memory:** overlays in the same area are never present together, so their global variables may share memory, as frames do. They are in the overlay's file, so loading it sets them.
- **Zero page.** An overlay's global variables are never placed in zero page, since loading a file cannot set it. A global that must be there (`@ zp`, or a pointer that is dereferenced) is an error; the message suggests a local variable or a fixed address. Locals and parameters of overlay functions are in the usual frames, zero page included.
  - An overlay may name zero-page bytes at a fixed address (`var p: ptr u8 @ $FB`). Like any fixed-address variable it is a name for memory, not part of the file, and the overlay sets it itself. The main program may name the same address to share the byte; the same rules for overlapping apply as everywhere (4). A resident module's zero-page global, used by its qualified name, is the other way to share.
- **Other uses between overlays of one area** are errors too, since the other overlay is never loaded: using its global variables or `data`, and `addr()` of its functions or `data`. Resident code may take addresses in any overlay.
- An overlay may declare `interrupt fn`s. Installing one is the program's responsibility, and so is removing it before the overlay is replaced.
- **Fixed-address variables over an overlay.** A fixed-address variable that overlaps an overlay's file is an error, as for the resident program (4), unless it is marked `volatile`. The keyword states that the overlap is intended: the variable reads and writes whatever the loaded overlay holds at that address, e.g. a level header that every level puts in the same place:
  ```
  volatile var header: LevelHeader @ $6000
  ```
  - Without `volatile`, the error names the variable, the overlay and both ranges, and says to add `volatile` if the overlap is intended, or to name the overlay's variable (`level2.lives`), whose address follows the overlay when it changes.
  - Every access is volatile (4). A write to the variable counts as a write through a pointer: the optimizer forgets what it holds for every variable, so an overlay variable at the same address is never read stale from a register.
  - The compiler does not check what is at that address, which overlay is loaded, or whether one is loaded at all. Addresses inside an overlay's file move when its code or data change; a fixed layout is the program's responsibility.
  - A fixed-address variable in the part of an overlay area that no overlay's file covers needs no keyword.
  - Overlapping the resident program stays an error with or without `volatile`.
- **Fixed data in an overlay.** An overlay module may place `data` at a fixed address inside its own area, e.g. a level's header and tables at the addresses the resident code expects:
  ```
  // level1.grousy, imported with `import level1 @ levels`
  data header: LevelHeader @ $6000 = LevelHeader { width = 40, height = 12 }
  ```
  - The bytes are part of that module's file. Its code, other `data` and variables go around them, as in a program area (8.4); a gap between them is zero-filled, and the file still starts at the area's start.
  - Overlays of the same area may put data at the same address, since they are never loaded together.
  - Errors: fixed data overlapping the module's other fixed data or fixed variables; an overlay module's fixed data outside its own area (in another overlay area, or in a program or reserved area: put resident data in the main file or a resident module); a resident module's fixed data in an overlay area.
- An overlay that does not fit its area gives an error with its size.
- **Loading** is a platform library function. C64: `c64.load(name: ptr u8, n: u8, device: u8) -> bool` loads a file to its own address through the KERNAL (logical file 1, secondary address 1) and returns the KERNAL's carry (true when loading failed). The drive's error channel is not read. An overlay's file is named after its module (`level1.prg`); the name on the disk is the program's choice, passed as a PETSCII string (`data NAME = "LEVEL1"`, then `c64.load(addr(NAME), len(NAME), 8)`). Atari: `io.load_xex(name: ptr u8, n: u8) -> bool` loads an overlay's `.xex` (built without a run address) through CIO; the name is ATASCII with its device (`"D1:LEVEL1.XEX"`). It is in `io`, not `atari`, since it is built on `io`'s file reads (10.1). Apple II: `io.load_bin(name: ptr u8, n: u8) -> bool` loads an overlay's `.bin` (a BIN file whose aux type is its load address) through the MLI; the name is a ProDOS path (`"LEVEL1.BIN"`).
- **Interfaces: `implements`.** Overlays that play the same part, such as levels, can offer the same entries at the same addresses, so resident code calls whichever one is loaded without knowing which:
  ```
  import level_api                              // fn init(n: u8 using A) @ $6000, fn update() @ $6003, ...
  import level1 @ levels implements level_api
  import level2 @ levels implements level_api

  level_api.update()                            // jsr $6003: the loaded level's update
  ```
  - **The name after `implements` is a module the main file imports**, like every name in the main file (a module imported only by another module does not count): "'x' is not a module the main file imports. Add 'import x' to the main file".
  - **An interface is an ordinary module.** Its routines at a fixed address (6.6) and its `volatile` fixed-address variables are what `implements` matches; it has no marker of its own. Its other declarations (constants, structs, functions with a body, other variables) are ordinary, so one module can hold the entries and the types and helpers the levels share. Imported by the main file, it is resident, and its functions are compiled once.
  - **The table.** For each routine, the compiler places a `jmp` at the routine's address to the module's function of the same name. The module's code, `data` and variables go around the table, as around fixed `data` (above). The checks are those of `export` naming a module (12.3): a function for each routine, the same register parameters and return, no register changed that the routine's `keeps` promises, `data` of the same name, type and address for each `volatile` variable, routines at least 3 bytes apart, no routine with a fixed input. A `setup` routine is matched like any other; with `implements` none is required, since the build's startup code and the overlay's file set everything up.
  - **Calls.** A call to an interface routine is a `jsr` to its address, as for any routine at a fixed address. The call graph counts it as a call to each implementing module's function, so their frames are shared (8.1) and the two-roots check sees them. Every implementing function is compiled, since its table points to it. Having one of the modules loaded is the program's responsibility, as for every call into an overlay. A plain call (`level1.update()`) stays allowed.
  - **An implementation no interface call reaches** (the interface is never called, or only from code that is not compiled) is still compiled, since its table points to it, as a function whose address is taken (6.5): its frame shares memory with no other, since a call from `asm` or from outside the build cannot be seen.
  - **The module names its own `data`**, not the interface's variable at the same address, as a binary does (12.3): inside `level1`, `level_api.header` is an error, "'level_api.header' is this module's data 'header'. Use 'header'", so the bytes have one name and the module's own reads are not volatile. Other code, resident code and the interface's own functions included, uses `level_api.header`.
  - Several modules in one area may implement the same interface: their tables are at the same addresses, which is allowed since they are never loaded together. In a bank area they must be in different banks: two in one bank would put two tables on the same bytes, an error that names both and says to put them in different banks. A module may implement several interfaces, `implements a, b`, if their routines do not overlap.
  - Errors: `implements` on a module not placed in an overlay or bank (a resident program uses `export ... @ address`, 12.3); an interface routine or `volatile` variable outside the module's area; tables of two interfaces overlapping; an interface module with no routines at a fixed address ("'c64' has no routines at a fixed address to implement"); an interface module placed in an overlay or bank area, reported at the name after `implements` ("'api' is placed in the overlay area 'lv'; an interface must be resident. Remove '@ lv' from its import").
  - `implements` is a reserved word.
- **Bank switching** (14.1) uses the same model, with a bank area switched in by the cartridge's board (the mapper) instead of loaded from disk: modules are placed on their import, a call into a bank is a plain `jsr`, the program selects the bank through the platform library, and `implements` works the same way. Syntax (decision 2026-11-14; the build's part in its project file since 2026-12-14):
  ```jsonc
  "cartridge": { "board": "uxrom", "options": [ "vertical" ] },
  "memory":    { "banks": { "levels": "$8000..=$BFFF" } }
  ```
  ```
  import uxrom
  import level1 @ levels[0]
  import level2 @ levels[1]
  import music  @ levels[1]          // in bank 1 with level2

  const LEVEL2_BANK = 1
  ```
  - `@ area[n]` places the module in bank `n` of the bank area: its code and `data` are assembled for the area's addresses and stored at bank `n`'s place in the image. `n` is a constant expression; a named constant used both here and in the selecting call (`uxrom.select(LEVEL2_BANK)`) keeps the two in step. A bank area cannot be named without a number, and an overlay area cannot take one.
  - Modules with the same number share the bank. The compiler chooses their order inside it; the report lists them by import. They are visible together, so they may call each other and use each other's `data`; calls and data uses between different banks of one area are errors, as between overlays of one area.
  - An import that places a module in a bank is never warned as unused (13): it is how a module that only other modules of the bank use gets into the bank (`import music @ levels[1]`, used by `level2`). The same holds for an import that places a module in an overlay (decision 2026-11-30).
  - A placed module's global variables go in RAM, as for any module; a ROM bank cannot hold them. They have initial values set by the startup code, as resident globals do, since a bank is never loaded.
  - The number of banks follows from the highest number used and the board's fixed banks, rounded up to what the board allows; unused banks are filled with `$FF`. Errors: a number outside the board's range; the number of a fixed bank; a bank whose modules do not fit (listing the modules and their sizes); a `banks` area on a board that has no bank area at those addresses.
  - The bank number is on the import only. There is no `@ area[n]` on single functions or `data` (decision 2026-11-12): a binary file goes in a bank through a module that holds its `data` line (`data song = include_bytes("song.bin")`).
  - Selecting a bank is a function of the board's library module (`uxrom`, in `platforms/nes/`, 2.2), one module per board, since boards switch banks differently and each routine shows its own cost (rule 1).

## 9. Inline assembly

```
asm {
    lda score
    clc
    adc #10
    sta score
    bcc .done
    inc score+1
.done:
}

asm fn fill(value: u8 using A, count: u8 using X) {
.loop:
    sta buffer-1,x
    dex
    bne .loop
}
```

- Assembly is parsed by the compiler into the same instruction objects it generates itself.
- Operands may name Grousy variables, constants, arrays (use `enemies.x` for a field array) and functions. As usual in assembly, a name stands for its address: `lda score` reads the byte at `score`, and `score+1` is the next byte.
- A field of a struct variable or of a struct at a fixed address is an address too: `sta c64.vic.border` is `sta $D020`, and `#c64.vic.background.hi` works. Fields through a pointer have no fixed address, so they are an error in assembly.
- Low and high bytes of an address are written `.lo` and `.hi`, as in Grousy: `lda #msg.lo` / `ldx #msg.hi`. The assembler-style `<` and `>` are not used, since they are comparison operators in Grousy.
- An immediate operand is a number from -128 to 255, or a byte of an address: `#name.lo`, `#name.hi`. `#name` alone is an error.
- Labels starting with `.` are local to the block.
- One instruction per line. A label may stand before an instruction on the same line: `.loop: dex` (decision 2026-12-22). Comments use `//` and `/* */` as elsewhere; `;` is an error in a block, so pasted assembly with `;` comments fails instead of being misread.
- Mnemonics and the index registers in `,x`/`,y` ignore case (`LDA t,X`). Labels and Grousy names are case-sensitive. `asl a` (or `A`, or `asl` alone) means the accumulator, also for `lsr`, `rol` and `ror`, even if a variable `a` exists.
- The compiler computes which registers, flags and variables a block reads and writes, and works around them. It never changes instructions inside a block, except that an operand in zero page uses the zero-page form of the same instruction, as in any assembler. Branches are never rewritten: a branch out of range is an error. A way to force absolute addressing may be added if timing-exact code needs it.
- **`data` is read-only in assembly too**, except on a cartridge (8.4): there a store to `data` is how a program writes a board's registers through ROM addresses (UxROM's bus conflicts, 12.2), and it counts as no write, since ROM does not change. Grousy code cannot write `data` on any target (decision 2026-11-14).
- `jsr f` and `jmp f` can call Grousy functions whose parameters are all registers (or that have none). For a function with memory parameters they are an error, since its parameters cannot be named outside it (6.1). `#f.lo` / `#f.hi` take a function's address; this counts as a call from the enclosing function, for the call graph and frame sharing.
- **Bytes lines** (decision 2026-12-20, "bytes in `asm`"): `.byte` and `.word` place bytes in the block where the line is, between its instructions: one byte for each `.byte` operand, two for each `.word` operand (low byte first). Operands are separated by commas. A `.byte` operand is what an immediate operand is, without `#`: a number from -128 to 255, a constant, or a byte of an address (`name.lo`, `name.hi`). A `.word` operand is a number from -32768 to 65535, a constant, or an address (`name`, `name+3`, a local label). No strings. The two words ignore case, as mnemonics do, and are not label names. The main use is arguments that a called routine reads after its `jsr` and returns past, as the ProDOS MLI does (12.2, Apple II); tables next to the code that reads them are the other:
  ```
  asm fn close_all() -> u8 using A {
      jsr $BF00              // the MLI reads the 3 bytes after the jsr
      .byte MLI_CLOSE        // the command
      .word CLOSE_ALL        // its parameter list
  }                          // and returns here: the final rts
  ```
  - A bytes line takes bytes and no cycles. The compiler treats its bytes as never executed: its analysis of the registers, flags and variables a block uses (above) skips them.
  - **The bytes cannot be reached as instructions.** The line before a bytes line, labels skipped, is a `jsr` (the called routine reads the bytes and returns past them), a `jmp`, an `rts`, an `rti` or another bytes line; anything else is an error, since the processor would run into the bytes. A bytes line first in a block is an error, and so is a `jmp`, `jsr` or branch to a label that a bytes line follows, with any offset (`jmp .table+3`: write a label after the bytes). A jump from another label into the bytes (`jmp .after-1`) is not found, as a jump into the middle of an instruction is not (decision 2026-12-22, question 251). So overlapping instructions (`.byte $2C` to skip the next one) cannot be written: the compiler could not tell what the block reads and writes.
  - An `emit` (4.1) takes bytes lines too. Their operands follow `emit`'s rules for operands, and the rule about the line before looks at the whole block after its generators have run, so a generator can emit a table after the block's own `rts`.
  - After a `jsr` and its bytes, the code goes on as after the `jsr`. An `asm fn` that ends in bytes after a `jsr` gets the final `rts`; one that ends in bytes after a `jmp`, `rts` or `rti` (a table) does not.
- **`jmp (name)` with the vector at an address that ends in `$FF`** is an error on a CPU that reads its high byte from the start of the same page (the NMOS 6502), for a variable at a fixed address and for a local label. The compiler places other variables so that it does not happen. `jmp ($10FF)`, with the address as a number, is assembled as written, for a program that uses the behavior on purpose (decision 2026-12-22, question 251).
- `asm fn` defines a whole function in assembly with a normal typed signature. The compiler adds the final `rts` unless the block ends in `rts`, `rti` or `jmp`.
- An `inline asm fn` body may start with `var name: type` lines: work variables of any type (scalar, array, struct), named in the instructions like any local, and placed in each caller's frame (6.2):
  ```
  inline asm fn min8(a: u8 using A, b: u8 using X) -> u8 {
      var tmp: u8
      stx tmp
      cmp tmp
      bcc .done
      lda tmp
  .done:
  }
  ```
  `var` lines come before the first instruction, have no initial value (the assembly sets it; an initial value would add code the block does not show) and no `@` (a fixed address would make the copies share it). Each of these is an error, as is a `var` line in an `asm { }` statement (declare the variable before the block).
- A plain `asm fn` body may start with `var` lines too, under the same rules. They are the function's locals, in its frame (8.1), shared with functions that never run at the same time; their names are local to the function. A pointer used as `(p),y` is placed in zero page, as for any pointer that is dereferenced (3.4).

## 10. Built-ins

| Built-in | Meaning |
|---|---|
| `addr(name)` | Pointer to a variable, array, field of a struct variable, or element with a constant index; address of a function (3.4) |
| `sizeof(T)` | Size of a type in bytes |
| `len(a)` | Number of elements in an array or string, a constant with no type (3.1) |
| `offset(T.field)` | Offset of a field from the start of struct `T` in bytes, a constant with no type, like `sizeof`; nested fields too: `offset(Enemy.pos.x)`. For assembly through a pointer: `ldy #offset(Enemy.hp)` / `lda (p),y` (9) |
| `include_bytes("file")` | The bytes of a file, as the initial value of `data`, also of a struct or a `linear` array of structs (4.1); the path is relative to the source file (4.1) |

### 10.1 Standard library

The standard library is ordinary Grousy and `asm fn` source in the compiler's `lib/` folder, imported like any module (2.2). It is not part of the language: the compiler gives it no special treatment, so it can be read, copied and changed (e.g. a faster multiply for one program). Its purpose is to make common tasks easy from the first program, and to be an example of good Grousy code.

**Strings and memory blocks are passed as a pointer plus a length**, matching `len()` on literals. The library has no zero-terminated variants.

The tables below describe the library as built for the first release (through M27). Work variables and tables that callers should not use are `private` (2.2).

**`math`**: cycle-heavy arithmetic (the operators only work on constants, 3.1)

| Function | Signature | Method |
|---|---|---|
| `mul8` | `(a: u8 using A, b: u8 using X) -> u16` | Shift-and-add loop: small, slower |
| `mul8_fast` | `(a: u8 using A, b: u8 using X) -> u16` | Quarter-square tables: much faster, adds 1 KB of tables (four 256-byte tables), only when called |
| `mul16` | `(m: u16, n: u16) -> u16` | Shift-and-add loop, low 16 bits of the product |
| `div8` | `(a: u8 using A, b: u8 using X) -> u8` | Shift-and-subtract loop. Also sets `math.remainder8` |
| `div16` | `(n: u16, d: u16) -> u16` | Shift-and-subtract loop. Also sets `math.remainder16` |
| `shl8`, `shr8` | `(x: u8 using A, n: u8 using X) -> u8` | Loop of `n` shifts |
| `shl16`, `shr16` | `(x: u16 using AX, n: u8 using Y) -> u16` | Loop of `n` shifts |
| `abs8` | `(x: i8 using A) -> u8` | Absolute value; `abs8(-128)` is 128 |
| `abs16` | `(x: i16 using AX) -> u16` | Absolute value |
| `muls8` | `(a: i8 using A, b: i8 using X) -> i16` | Signed multiply |
| `divs8` | `(a: i8 using A, b: i8 using X) -> i8` | Signed divide, rounding towards zero. `math.remainder8` has the sign of `a`. -128 / -1 is -128 |
| `min8`, `max8` | `(a: u8 using A, b: u8 using X) -> u8` | `inline asm fn`: no `jsr` |
| `mins8`, `maxs8` | `(a: i8 using A, b: i8 using X) -> i8` | `inline asm fn` |
| `clamp8` | `(x: u8 using A, lo: u8 using X, hi: u8 using Y) -> u8` | `inline asm fn` |
| `clamps8` | `(x: i8 using A, lo: i8 using X, hi: i8 using Y) -> i8` | `inline asm fn` |
| `sin8`, `cos8` | `(x: u8 using A) -> i8` | `inline asm fn`; 256 steps per circle, results -127..127 (`round(127 * sin(2 pi x / 256))`); one shared 256-byte table, included only when used |

- Division computes the quotient and the remainder together, as in assembly. The remainder is left in a library variable (`math.remainder8`, `math.remainder16`) for the caller to read straight after the call.
- Division by zero does not trap. The result is unspecified.
- `min8`, `max8`, `clamp8` and the signed ones keep their work bytes in `var` lines, so it is in each caller's frame (6.2): they may be called from main and from a handler.
- Multiplying or dividing by a constant needs no library call: write the shifts and adds (`(w << 5) + (w << 3)` for `w × 40`), or `& 7` for "mod 8".
- Memory parameters of `asm fn` routines are not named `a`, since `asl a` means the accumulator (9). Arguments are positional, so callers are not affected.

**`mem`**: memory blocks

| Function | Signature | Purpose |
|---|---|---|
| `copy` | `(dst: ptr u8, src: ptr u8, count: u16)` | Copy forward. Overlapping blocks work only when `dst` is below `src` |
| `fill` | `(dst: ptr u8, value: u8, count: u16)` | Fill a block |
| `copy_back` | `(dst: ptr u8, src: ptr u8, count: u16)` | Copy last byte first, for overlapping blocks with `dst` above `src` |

**`text`**: text in memory, platform independent

| Function | Signature | Purpose |
|---|---|---|
| `put` | `(dst: ptr u8, src: ptr u8, n: u8)` | Copy text to memory, e.g. a `screen"..."` string to screen memory |
| `dec8`, `dec16` | `(dst: ptr u8, value: u8 or u16) -> u8` | Write a number in decimal, without leading zeros; returns the number of digits. Uses repeated subtraction, no division |
| `dec8s`, `dec16s` | `(dst: ptr u8, value: i8 or i16) -> u8` | Signed decimal, with `-` for negative values; returns the number of characters written |
| `dec8z`, `dec16z` | `(dst: ptr u8, value: u8 or u16, width: u8)` | Exactly `width` digits, with leading zeros. The value must fit, otherwise the digits are unspecified; nothing is written past `width` |
| `hex8`, `hex16` | `(dst: ptr u8, value: u8 or u16)` | Write a number as 2 or 4 hex digits |
| `equal` | `(a: ptr u8, b: ptr u8, n: u8) -> bool` | Compare two texts |
| `find` | `(s: ptr u8, n: u8, ch: u8) -> u8` | Index of the first `ch`, or `$FF` if not found |

Digits are written as screen codes, which are the same as PETSCII for `0`-`9`. On the C64, hex letters are screen codes too. The number characters are the library module `text_digits`: `DIGITS` (`0`-`9` then `A`-`F`), `ZERO`, `MINUS` and `POINT`, from which `text`, `wide`, `bcd` and `float` take every character they write. `platforms/atari/` and `platforms/apple2/` replace it (2.2), so a program cannot have its own module of that name. On the Atari, the library writes numbers in ATASCII, the platform's default encoding, so `atari.print` shows them: digits, `-` and `.` have the same codes as on the C64, and hex letters are `$41`-`$46` (decision 2026-11-13, question 132). Screen memory on the Atari takes internal codes (`atari_screen`). From V2 fixes 2 (decision 2026-12-23): the Atari's module has a parameter for a program with its own screen, `import text_digits(SCREEN_CODES = true)` in the main file, and then every number of `text`, `wide`, `bcd` and `float` is written in `atari_screen` codes (digits `$10`-`$19`, hex letters `$21`-`$26`, `-` `$0D`, `.` `$0E`). It is one setting for the program, so such numbers cannot also go to `atari.print`. On the Apple II, numbers are written in `apple2` codes (digits `$B0`-`$B9`, `-` `$AD`, `.` `$AE`, hex letters `$C1`-`$C6`), which COUT prints and screen memory shows as normal text; `platforms/apple2/` replaces `text_digits` (decision 2026-11-13, M26).

**`wide`**: 24- and 32-bit unsigned numbers

`struct U32 { lo: u16, hi: u16 }` and `struct U24 { lo: u16, hi: u8 }`, little-endian. The 16-bit halves are plain fields, so no cast or overlay is needed: `score.hi` is a `u16` (`lda score+2` / `ldx score+3`), and single bytes are `score.lo.hi` and so on. There are no 24- or 32-bit primitive types. Struct parameters are not allowed (3.3), so every function takes pointers, and the result goes into the first operand, as in assembly: `wide.add32(addr(score), addr(bonus))`.

Each function exists for both widths: `W` is `24` or `32`, and `UW` is `U24` or `U32`.

| Function | Signature | Purpose |
|---|---|---|
| `setW` | `(p: ptr UW, v: u16)` | Set from a `u16` |
| `copyW` | `(dst: ptr UW, src: ptr UW)` | Copy |
| `addW`, `subW` | `(p: ptr UW, q: ptr UW)` | `p = p + q`, `p = p - q`, wrapping |
| `addW_u16`, `subW_u16` | `(p: ptr UW, v: u16)` | Add or subtract a `u16` |
| `incW` | `(p: ptr UW)` | Add 1 |
| `incW_fast` | `(p: ptr UW)` | From 0.4.5 (decision 2026-12-24): `incW` as an `inline fn` |
| `add32_fast` | `(p: ptr U32, q: ptr U32)` | From 0.4.5 (decision 2026-12-24): `add32` as an `inline fn`. `p` and `q` must be different variables: the carry is found by comparing the sum with `q`, so `add32_fast(addr(a), addr(a))` loses it. Use `add32` to double a number |
| `lessW` | `(p: ptr UW, q: ptr UW) -> bool using carry` | `p < q` |
| `equalW` | `(p: ptr UW, q: ptr UW) -> bool using carry` | `p == q` |
| `is_zeroW` | `(p: ptr UW) -> bool using zero` | `p == 0` |
| `mulW` | `(p: ptr UW, q: ptr UW)` | Low W bits of the product; shift-and-add |
| `divW` | `(p: ptr UW, q: ptr UW)` | Quotient; shift-and-subtract. Also sets `wide.remainderW` |
| `decW` | `(dst: ptr u8, p: ptr UW) -> u8` | Decimal without leading zeros; returns the number of digits (up to 8 or 10) |
| `decWz` | `(dst: ptr u8, p: ptr UW, width: u8)` | Fixed-width decimal with leading zeros, as `text.dec16z` |
| `hexW` | `(dst: ptr u8, p: ptr UW)` | 6 or 8 hex digits |

The `_fast` functions are plain Grousy, copied into the caller, for a variable whose address is known at compile time (6.2). With variables in zero page, `inc24_fast` is 17 bytes and 20 cycles, `inc32_fast` 21 and 20, `add32_fast` 26 and 44; outside zero page 22 and 22, 27 and 22, 38 and 56. The calls to `inc24` and `inc32` are 8 bytes and 36 cycles, to `add32` 16 and 123, in both places. Each is measured in a function of its own with its `rts`, the increments with no carry. Through a pointer known only at run time they work, but gain little or nothing.

Decimal output converts a copy to BCD (doubling with `bcd.double_add`) and costs thousands of cycles: convert when the value changes, or keep a displayed-only score in `bcd`.

**`bcd`**: packed decimal counters of `n` bytes (two digits per byte, low byte first), passed as pointers; for scores

| Function | Signature | Purpose |
|---|---|---|
| `clear` | `(p: ptr u8, n: u8)` | Set to 0 |
| `add`, `sub` | `(p: ptr u8, q: ptr u8, n: u8 using X) -> bool using carry` | `p = p + q`, `p = p - q`; true when it wrapped |
| `add_byte`, `sub_byte` | `(p: ptr u8, n: u8 using X, v: u8 using A) -> bool using carry` | Add or subtract `v`, two packed digits (`$25` is 25); true when it wrapped |
| `inc`, `dec` | `(p: ptr u8, n: u8 using X) -> bool using carry` | Add or subtract 1; true when it wrapped |
| `less` | `(p: ptr u8, q: ptr u8, n: u8 using X) -> bool using carry` | `p < q` |
| `equal` | `(p: ptr u8, q: ptr u8, n: u8 using Y) -> bool using carry` | `p == q` |
| `is_zero` | `(p: ptr u8, n: u8 using Y) -> bool using zero` | `p == 0` |
| `digits` | `(dst: ptr u8, p: ptr u8, n: u8)` | All `2n` digits, with leading zeros |
| `text` | `(dst: ptr u8, p: ptr u8, n: u8) -> u8` | Without leading zeros; returns the number of digits. Needs room for `2n` at `dst` |
| `double_add` | `(p: ptr u8, n: u8 using X, bit: u8 using A)` | `p = p + p + bit`, `bit` 0 or 1: one step of a binary to decimal conversion, as `wide` and `float` use it |

Values wrap modulo 10^(2n). The six functions that change a counter return true when it wrapped: an add that carried out of the top byte, a subtraction that borrowed (went below 0); a caller that does not need it ignores the result (decision 2026-12-12). The routines use `sed` and always leave decimal mode off; interrupt handlers clear decimal mode (6.3).

**Decimal mode in the library** (decision 2026-12-01, question 206; milestone "Decimal arithmetic on the NES"): `bcd` is the only library module that uses decimal mode. `wide`'s decimal output and `float.dec` do their doubling through `bcd.double_add`. The NES's CPU has no decimal mode (12.1), so `platforms/nes/bcd.grousy` replaces `bcd` there (2.2): the same functions with the same results, in binary with a correction for each digit, and slower (the guide gives the cycles for both). Every routine gives the same result on every target.

**`float`** (M24; decisions 2026-11-13): floating-point numbers in 4 bytes

`struct F32 { bytes: [u8; 4] }`. The format suits the 6502 rather than IEEE 754, whose exponent straddles two bytes:

| Byte | Contents |
|---|---|
| 0-2 | Mantissa, low byte first: 24 bits of precision. The leading 1 is not stored; bit 7 of byte 2 is the sign |
| 3 | Exponent plus `$80`; `$00` means the value is 0 |

As in Microsoft BASIC, the value is 0.1mmm… (binary) × 2^(byte 3 − $80): the mantissa, with its leading 1 restored, is from 1/2 to just under 1. So 1.0 is `00 00 00 81` and -1.0 is `00 00 80 81`; the smallest magnitude is 2^-128 (`00 00 00 01`, about 2.9e-39) and the largest (1 − 2^-24) × 2^127 (`FF FF 7F FF`, about 1.7e38).

About 7.2 significant digits; magnitudes from about 2.9e-39 to 1.7e38. There is no NaN, infinity or denormal. Results are rounded to nearest, halves away from zero (one guard byte in the work area). A result too large becomes the largest value with its sign and sets `float.overflow` (a `bool` that stays set until the program clears it); so does division by zero. A result too small becomes 0, with no flag.

- **Zero.** Any value whose byte 3 is `$00` is 0, whatever its other bytes; every routine reads it so. A routine that stores 0 writes four zero bytes, except that `add` and `sub` with a 0 operand store nothing when p is the result (p + 0 leaves p as it is). `neg` leaves 0 as 0, so no -0 is ever made.
- **Division by zero** gives the largest value with p's sign and sets `overflow`; 0 / 0 gives the positive largest.
- **Toward zero and rounding differ at small negatives:** `to_u16` of -0.5 is 0 without `overflow` (toward zero it is 0), while `round_u16` of -0.5 rounds to -1, so it gives 0 and sets `overflow`.

As in `wide`, every function takes pointers and the result goes into the first operand: `float.mul(addr(v), addr(dt))`. The work bytes are private: use the routines from main only, or from one interrupt handler only.

| Function | Signature | Purpose |
|---|---|---|
| `add`, `sub`, `mul`, `div` | `(p: ptr F32, q: ptr F32)` | `p = p op q` |
| `neg`, `abs` | `(p: ptr F32)` | Flip or clear the sign |
| `cmp` | `(p: ptr F32, q: ptr F32) -> i8` | -1, 0 or 1 |
| `is_zero` | `(p: ptr F32) -> bool using zero` | `p == 0` |
| `copy` | `(dst: ptr F32, src: ptr F32)` | Copy |
| `from_u16`, `from_i16` | `(p: ptr F32, v: u16)` / `(p: ptr F32, v: i16)` | Set from an integer (exact) |
| `to_u16`, `to_i16` | `(p: ptr F32) -> u16` / `-> i16` | Toward zero. Out of range gives the nearest limit and sets `overflow` |
| `round_u16`, `round_i16` | `(p: ptr F32) -> u16` / `-> i16` | Nearest, halves away from zero, as the compile-time `round` (4.1). Out of range as `to_` |
| `trunc` | `(p: ptr F32)` | Toward zero, kept a float: clears the fraction bits. Any value; never overflows |
| `floor` | `(p: ptr F32)` | Toward minus infinity, kept a float: `floor(-2.7)` is -3, so `x - floor(x)` is always in 0 to 1 |
| `dec` | `(dst: ptr u8, p: ptr F32, decimals: u8) -> u8` | Fixed-point decimal text in screen codes, as `wide.dec32`; returns the number of characters. Details below |
| `of` | `const fn (x: real) -> [int; _]` | The 4 bytes of `x`, rounded as above, for constants: `var g: float.F32 = float.F32 { bytes = float.of(9.81) }`. A value too large is an error |

`trunc` and `to_i16` round the same way; `trunc` keeps a float, works for any magnitude and only masks bits, while `to_i16` shifts the mantissa into place. Values of 2^23 or more have no fraction bits, so `trunc` and `floor` leave them unchanged.

`dec` writes the value rounded to `decimals` places (0 to 9; more is taken as 9). There is at least one digit before the point (`0.05`), no point when `decimals` is 0, and a `-` only when the text is not all zeros (-0.004 with 2 decimals is `0.00`). The text is at most 50 characters (39 digits for values near the largest): `dst` needs room for 50, or for the program's largest value. It costs up to about 7,700 cycles below 65536 and up to about 91,000 near the largest, since it converts a 128-bit integer.

Sizes and cycles (cycles include `jsr` and `rts`, best and worst over the test values). Bytes are each routine's own code; the shared steps (unpacking, normalizing, rounding, storing 0 or the largest: 214 bytes) come once with the first routine that needs them, and unpacking a second operand (32) with the first that takes two. With every routine used: about 2,450 bytes of code and tables, and 124 bytes of variables, 19 of them in zero page.

| Routine | Bytes | Cycles | Notes |
|---|---|---|---|
| `add` / `sub` | 22 / 28, + 329 shared | 108-960 / 116-950 | the most after cancelling, with a long normalization |
| `mul` | 32 + 128 | 153-2490 | 153 when an operand is 0 |
| `div` | 37 + 146 | 218-4418 | 32 steps of shift-and-subtract |
| `neg` / `abs` | 14 / 9 | 22-36 / 27 | |
| `cmp` | 94 | 58-138 | |
| `is_zero` | 5 | 19 | |
| `copy` | 10 | 77 | |
| `from_u16` / `from_i16` | 19 / 36, + 34 shared | 102-509 / 106-524 | |
| `to_u16` / `round_u16` | 13 / 13, + 55 + 130 shared | 158-461 / 158-487 | |
| `to_i16` / `round_i16` | 13 / 13, + 76, + the 130 shared with `to_u16` | 164-469 / 164-495 | |
| `trunc` | 31, + 68 shared with `floor` | 94-307 | |
| `floor` | 116, + 68 shared with `trunc` | 94-395 | |
| `dec` | 225 + 375, + `text_digits.DIGITS` (16) | 1251-7633 below 65536; up to 91222 | |
| `of` | none | none | compile time |

**`random`**: xorshift generators

| Function | Signature | Purpose |
|---|---|---|
| `seed` | `(v: u16)` | Set both generators; 0 becomes 1 |
| `next8` | `() -> u8` | 8-bit xorshift (3, 5, 4): values 1-255, period 255 |
| `next16` | `() -> u16` | 16-bit xorshift (7, 9, 8): period 65535 |
| `below` | `(n: u8) -> u8` | A value in `0..n`: the high byte of `next8() * n` (uses `math.mul8`). Not exactly uniform. 0 for `n = 0` |
| `at` | `(series: u16, n: u16) -> u16` | From "Joystick, and random numbers by position" (decision 2026-12-26): the value that belongs to `n` in this `series` (its seed), 0-65535; `at(0, 0)` is 0 |

The state is private and starts at 1, so using `random` from main and a handler is an error (8.1); a handler that needs random numbers uses its own generator.

**`random.at`** keeps no state: the same `series` and `n` always give the same value, in any order of calls, and it neither reads nor changes the generators' state. For a level that is made as it is shown, the same going down as coming up: `random.at(SEED, row)`; for several values in a row, a counter in the position: `random.at(SEED, row << 3 | i)`. Values for neighbouring `n`, and for neighbouring seeds, must look unrelated in both bytes. As with any function, main and a handler that both call it share its parameters' memory (8.1).

The formula (question 265) never changes once released, since programs' levels depend on it. The bytes `n.hi`, `series.lo`, `series.hi`, `n.lo` are a ring, and `a` starts as `n.lo`. Each of 11 steps takes the next byte `b` of the ring, from `n.hi` on, and the byte `c` after it: `a = ((a << 1) ^ b) + c + k` in 8 bits, where `k` is the bit that the shift moved out, and `a` replaces `b` in the ring. Step 10 gives the value's high byte and step 11 its low byte. So `at(1, 0)` is 9521, `at(0, 1)` is 37583 and `at($1234, $5678)` is 16949.

**`cpu`**: the CPU flags after an `asm` block, platform independent

| Function | Signature | `if f()` compiles to |
|---|---|---|
| `carry` | `() -> bool using carry` | `bcc skip` |
| `zero` | `() -> bool using zero` | `bne skip` |
| `negative` | `() -> bool using negative` | `bpl skip` |
| `overflow` | `() -> bool using overflow` | `bvc skip` |

Each is an empty-body `inline asm fn` (section 7), so a call adds no instructions: the test branches on the flag that the instructions before it left. It is defined only directly after an `asm` block, under the rules of section 7: `asm { jsr read_byte }` then `if cpu.carry() { ... }`. After compiled Grousy code the result is unspecified.

**`c64`**: Commodore 64 only

| Name | Purpose |
|---|---|
| `SCREEN`, `COLOR` | Screen memory (`$0400`) and color memory (`$D800`) |
| `BLACK` ... `LIGHT_GREY` | The 16 color numbers |
| `chrout(ch: u8 using A)` | Print one PETSCII character through the KERNAL (`$FFD2`) |
| `print(src: ptr u8, n: u8)` | Print a PETSCII string through the KERNAL |
| `getin() -> u8 using A` | Read a key from the keyboard buffer; 0 if none (KERNAL `$FFE4`) |
| `cursor(row: u8 using X, col: u8 using Y)` | Move the text cursor (KERNAL `PLOT`, `$FFF0`, fixed carry clear) |
| `get_cursor() -> u16 using XY` | Read the cursor position: row in the low byte, column in the high byte (KERNAL `PLOT`, fixed carry set) |
| `load(name: ptr u8, n: u8, device: u8) -> bool` | Load a file to its own address through the KERNAL, e.g. an overlay (8.5); true on failure |
| `kernal_off()` | Switch the KERNAL and BASIC ROMs off (`$01 = $35`, I/O stays), turn off the CIA interrupts, ignore NMIs (RESTORE); leaves interrupts disabled. KERNAL routines cannot be called afterwards |
| `set_irq(handler: u16 using XY)` | Install an `interrupt fn` at `$FFFE`, after `kernal_off()` |
| `set_nmi(handler: u16 using XY)` | Install an `interrupt fn` at `$FFFA`, after `kernal_off()` |
| `interrupts_on()`, `interrupts_off()` | `cli`, `sei` (`inline asm fn`, no `jsr`) |
| `interrupt fn stable()` | A part (6.3; it changes A, X and Y, so a handler with `saves` lists all three) a raster handler calls first, after `kernal_off()` and `set_irq`, that removes the interrupt's entry jitter and returns on the same cycle in every frame, at the start of the horizontal blank at the end of the second line after `vic.raster`'s line (line N + 2 for an interrupt on N): a store made at once (`lda #` and `sta`) lands after the right border's last visible pixel and before line N + 3's left border, so it takes effect from N + 3's first visible pixel, at both edges, and the handler's stores that follow land on fixed cycles (roadmap "C64 stable raster"; decisions 2026-12-07). The usual two-interrupt method, in `asm`: it points `$FFFE` at a second stage, enables interrupts and waits; the second interrupt arrives with at most one cycle of jitter, which a `cmp $D012` / `beq` removes; it drops the second interrupt's stack bytes, restores `$FFFE` and returns. After the check it waits with straight-line code to the end of line N + 2. It takes nearly three raster lines. None of lines N, N + 1 and N + 2 may be a bad line. Its timing does not depend on where it is placed: it has no delay loops and no indexed accesses that can cross a page, only straight-line waits, and its one branch goes to the next instruction. It returns on cycle 56 of line N + 2, counting cycles from 0 where the raster interrupt comes (the VIC-II's cycle 57). Its limits (decision 2026-12-08, question 214): PAL only (the waits count 63-cycle lines); the interrupt's line may not be 255 nor 311, PAL's last (`inc $D012` does not carry into `$D011`: after 255 the compare line becomes 0, so the second interrupt comes about 57 lines late, and after 311 it becomes 312, which a PAL frame does not have; either way `stable()` returns with the timing not fixed and `$FFFE` still pointing at its second stage); sprites on lines N to N + 2 take cycles it cannot spare; and `set_irq` keeps the handler's address in a private zero-page variable, from which the second stage restores `$FFFE` (4 bytes and 6 cycles more in `set_irq`), so the handler must be installed with `set_irq` |
| `cia_irqs_off()` | Turn off the interrupts of both CIAs (`icr = $7F`) and read each `icr` to clear any that are pending, e.g. before `set_kernal_irq` with a raster interrupt; the KERNAL's timer interrupt stops |
| `vic: Vic @ $D000` | VIC-II registers: `sprite0_x`, `sprite0_y` ... `sprite7_y`, `sprite_x_msb`, `control1`, `raster`, `light_pen_x`, `light_pen_y`, `sprite_enable`, `control2`, `sprite_expand_y`, `memory`, `irq_status`, `irq_enable`, `sprite_priority`, `sprite_multicolor`, `sprite_expand_x`, `sprite_collision`, `sprite_bg_collision`, `border`, `background`, `background1`-`background3`, `sprite_mc0`, `sprite_mc1`, `sprite_color: [u8; 8]` |
| `sprite_xy: [u8; 16] @ $D000` | The sprite position registers as an array: x of sprite n at `2n`, y at `2n + 1` (the same memory as `vic.sprite0_x` ... `vic.sprite7_y`) |
| `set_kernal_irq(handler: u16)` | Install an `interrupt fn` with the KERNAL left in: `$0314` points to a library stub that pulls the A, X and Y the KERNAL's entry pushed (`pla` / `tay` / `pla` / `tax` / `pla`) and jumps to the handler, which then runs as if called through `$FFFE` (about 20 cycles more than the KERNAL entry alone). The KERNAL's own IRQ work (keyboard scan, clock) no longer runs, so `getin()` sees no new keys; the handler acknowledges its interrupt source, and a CIA timer interrupt that is left on reaches it too |
| `set_kernal_irq_fast(handler: u16)` | From V2 fixes 1 (decision 2026-12-23): writes the handler's address to `$0314` with interrupts held off, with no stub. The handler is a plain `fn` with no parameters, entered after the KERNAL has pushed A, X and Y, and ends by calling `kernal_irq_end()` or `kernal_irq_next()` itself. For handlers whose first store has a deadline, or that go on to the KERNAL's work. The function keeps no variable, so a handler may call it to install the next one. A plain `fn` has no `cld`: if main may be in decimal mode, a handler that adds or subtracts starts with `asm { cld }` |
| `kernal_irq_end() -> never @ $EA81` | From V2 fixes 1: end the interrupt: the KERNAL pulls Y, X and A and does `rti`. Only from a handler of `set_kernal_irq_fast` itself (6.6) |
| `kernal_irq_next() -> never @ $EA31` | From V2 fixes 1: go on to the KERNAL's own interrupt work (clock, cursor, keyboard), which then ends the interrupt. Only from such a handler |
| `irq_vector: u16 @ $0314` | From V2 fixes 2 (decision 2026-12-23): the KERNAL's IRQ vector, for a handler of `set_kernal_irq_fast` that installs the next one with a plain store, `c64.irq_vector = addr(split)`, in place of the call. Only in a handler or with interrupts held off, since the store is two bytes |
| `warm_start() -> never @ $E37B` | From V2 fixes 1: go back to BASIC, from anywhere in main's code. The program first restores what it changed and BASIC needs, zero page included |
| `sid: Sid @ $D400` | SID registers: `voice1`-`voice3: Voice` (`freq: u16`, `pulse: u16`, `control`, `attack_decay`, `sustain_release`), `cutoff: u16`, `resonance`, `volume`, `paddle_x`, `paddle_y`, `osc3`, `env3` |
| `cia1: Cia @ $DC00`, `cia2: Cia @ $DD00` | CIA registers: `port_a`, `port_b`, `ddr_a`, `ddr_b`, `timer_a: u16`, `timer_b: u16`, `tod_tenths`, `tod_seconds`, `tod_minutes`, `tod_hours`, `serial`, `icr`, `control_a`, `control_b` |

**`joystick`**: the C64's two joysticks. From "Joystick, and random numbers by position" (decision 2026-12-26). A program calls `read1` or `read2` once a frame, from one place, and then uses the port's variable: `if joystick.two.pressed & joystick.FIRE != 0`.

| Name | Purpose |
|---|---|
| `UP`, `DOWN`, `LEFT`, `RIGHT`, `FIRE` | The bits: 1, 2, 4, 8, 16 |
| `struct Stick` | `held`: down now; `pressed`: down now and not at the last read; `released`: down at the last read and not now. One `u8` each, a 1 bit for down, bits 5-7 always 0 |
| `one: Stick`, `two: Stick` | Port 1 and port 2. In the program only when it uses them |
| `read1()`, `read2()` | Read the port and set its three fields |
| `clear1()`, `clear2()` | Read the port and set `pressed` and `released` to 0, so that what is down already is not a new press, e.g. when a menu closes |

- **Port 1 and the keyboard share CIA 1's port B.** `read1` and `clear1` write `$FF` to `cia1.port_a`, so that no key shows as a move, read port B, then write `$7F`, the KERNAL's value between its scans. They do not put back what they read from port A, since a read gives the pins, which joystick 2 pulls low, and not the value last written. A program that scans the keyboard itself writes its column again after them.
- **What cannot be prevented,** and is in the module's comment: joystick 1 types characters where the KERNAL or the program reads the keyboard; a key held while joystick 2 is moved can show as joystick 1; and if the KERNAL's interrupt comes between the write and the read, a key of the last column can show for one read. A game for one player uses port 2.
- `read2` and `clear2` only read `cia1.port_a`. A keyboard scan of the program's own must not run at the same time (one in main, the other in a handler), and leaves columns 0-4 high.

**`io`**: C64 device I/O through the KERNAL (M14). Needs the KERNAL banked in (not after `kernal_off()`). Addresses are `ptr u8` (a plain number converts); counts are `u8`, so larger blocks take several calls. Results that are `bool` are true on failure (the KERNAL's carry).

| Name | Signature | Purpose |
|---|---|---|
| `setlfs`, `setnam`, `kernal_open`, `close`, `chkin`, `chkout`, `clrchn`, `chrin`, `chrout`, `readst` | routines at a fixed address (6.6) | The raw KERNAL routines (`kernal_open` is `OPEN`; `io.chrout` is the same routine as `c64.chrout`) |
| `kernal_load` | `(0 using A, address: ptr u8 using XY) -> bool using carry @ $FFD5` | Raw `LOAD`; `SAVE` has no raw form (it needs a zero-page pointer) |
| `kernal_load_own` | `(0 using A) -> bool using carry @ $FFD5` | Raw `LOAD` to the file's own address (after `setlfs` with secondary address 1) |
| `load` | `(name: ptr u8, n: u8, device: u8, address: ptr u8) -> bool` | Load a whole file to `address` |
| `save` | `(name: ptr u8, n: u8, device: u8, first: ptr u8, last: ptr u8) -> bool using carry` | Save `first` to `last`, `last` included (like `..=`); `last` must be below `$FFFF` (a KERNAL limit) |
| `open` | `(lfn: u8, device: u8, channel: u8, name: ptr u8, n: u8) -> bool` | Open a sequential file |
| `read` | `(lfn: u8, dst: ptr u8, max: u8) -> u8` | Read up to `max` bytes; stops at end of file (the last byte counts) or a timeout (counts nothing, e.g. a missing file) |
| `write` | `(lfn: u8, src: ptr u8, n: u8) -> bool` | Write `n` bytes; true on carry or any status bit |
| `status` | `() -> u8` | `READST`, inline; constants `ST_EOF`, `ST_TIMEOUT`, `ST_NO_DEVICE` |
| `command_open`, `command_close` | `(device: u8) -> bool`, `()` | Open the command channel (15) once, close it last: closing it closes every file on the drive |
| `command` | `(cmd: ptr u8, n: u8) -> bool` | Send a drive command (scratch, rename, ...) and a CR through the open channel |
| `drive_status` | `(dst: ptr u8, max: u8) -> u8` | Read the drive's status message without the CR; 0 if the channel is not open or the drive does not answer |
| `command_once` | `(device: u8, cmd: ptr u8, n: u8) -> bool` | Open, send, close; only when no file is open on the drive |

`c64.load` (8.5) is built on the same routines. It loads at the KERNAL's speed; a fast loader is planned as a module of its own (decision 2026-12-26; roadmap "C64 fast loader").

**`atari`**: Atari 8-bit only (M25). It calls only the OS's documented entry points and vectors and never writes PORTB (12.2), so it works with the 800's OS and the XL/XE OS.

| Name | Purpose |
|---|---|
| `gtia: Gtia @ $D000`, `gtia_in: GtiaIn @ $D000` | GTIA as written (`hposp`, `hposm`, `sizep`, `sizem`, `grafp`, `grafm`, `colpm`, `colpf`, `colbk`, `prior`, `vdelay`, `gractl`, `hitclr`, `consol`) and as read (collisions `mpf`, `ppf`, `mpl`, `ppl`; `trig`, `pal`, `consol`): two structs, since reads and writes at one address are different registers |
| `pokey: Pokey @ $D200`, `pokey_in: PokeyIn @ $D200` | POKEY as written (`audf1`-`audf4`, `audc1`-`audc4`, `audctl`, `stimer`, `skres`, `potgo`, `serout`, `irqen`, `skctl`) and as read (`pot`, `allpot`, `kbcode`, `random`, `serin`, `irqst`, `skstat`) |
| `pia: Pia @ $D300` | `porta`, `portb`, `pactl`, `pbctl` |
| `antic: Antic @ $D400` | `dmactl`, `chactl`, `dlist: u16`, `hscrol`, `vscrol`, `pmbase`, `chbase`, `wsync`, `vcount`, `penh`, `penv`, `nmien`, `nmires` |
| `sdmctl`, `sdlst`, `gprior`, `pcolr`, `color`, `chact`, `chbas` | The OS's shadow registers, copied to the chips each frame: `color: [u8; 5]` is `colpf` 0-3 and `colbk` |
| `paddl`, `stick`, `ptrig`, `strig`, `ch` | Controllers and keyboard as the OS reads them each frame: `stick[n]` bits 0-3 are 0 when pressed (15 centered), `strig[n]` 0 when pressed, `ch` the last key (`$FF` for none) |
| `vdslst`, `vvblki`, `vvblkd`, `dosvec` | The vectors that `set_dli`, `set_vbi_immediate`, `set_vbi` and `exit` use |
| `rtclok: [u8; 3]`, `atract`, `savmsc`, `lmargn`, `rmargn`, `rowcrs`, `colcrs: u16`, `crsinh` | Frame clock (`rtclok[2]` counts every frame), attract mode, the text screen and the screen editor's margins and cursor |
| `CIOV`, `SETVBV`, `XITVBV`, `SYSVBV` | OS entry points, for assembly |
| `put(c: u8 using A)` | Print one ATASCII character through the screen editor (CIO on IOCB 0) |
| `print(text: ptr u8, n: u8)` | Print `n` characters in one CIO call; nothing for `n = 0` |
| `cursor(row: u8, col: u8)` | Move the cursor (rows 0-23, columns 0-39; the left margin is 2) |
| `wait_frame()` | Wait until the OS's vertical blank changes `rtclok[2]` |
| `exit()` | Return to DOS (`jmp (DOSVEC)`) |
| `set_dli(handler: u16 using XY)` | Install an `interrupt fn` as the display-list interrupt and turn DLIs on (`NMIEN = $C0`) |
| `set_vbi(handler: u16 using XY)` | Install an `interrupt fn` as the deferred VBI, after the OS's frame work, through a stub that pulls the OS's pushes (about 20 cycles a frame) |
| `set_vbi_immediate(handler: u16 using XY)` | The same for the immediate VBI; the OS's frame work then no longer runs (no shadow registers, clock or controllers) |
| `set_vbi_fast(handler: u16 using XY)` | From V2 fixes 2 (decision 2026-12-23): the deferred VBI with no stub, set through `SETVBV`. The handler is a plain `fn` with no parameters, entered after the OS has pushed A, X and Y, and ends by calling `vbi_end()` itself (6.6). A plain `fn` has no `cld`, as for `c64.set_kernal_irq_fast` |
| `set_vbi_immediate_fast(handler: u16 using XY)` | From V2 fixes 2 (decision 2026-12-23): the same for the immediate VBI. The handler ends with `vbi_next()`, or with `vbi_end()` to leave the OS's frame work out |
| `vbi_end() -> never @ $E462` | From V2 fixes 2 (decision 2026-12-23): `XITVBV`: end the vertical blank: the OS pulls Y, X and A and does `rti`. Only from a handler of the two functions above itself (6.6) |
| `vbi_next() -> never @ $E45F` | From V2 fixes 2 (decision 2026-12-23): `SYSVBV`: go on to the OS's frame work, which then runs the deferred VBI. Only from an immediate handler |
| `DL_BLANK1`, `DL_BLANK8`, `DL_JMP`, `DL_JVB`, `DL_LMS`, `DL_DLI`, `DL_VSCROLL`, `DL_HSCROLL` | Display-list instructions and their option bits. A `DL_JMP` shows as one blank scan line |
| `MODE_TEXT`, `MODE_TEXT_BIG`, `MODE_TEXT_TALL`, `MODE_PIXELS` | ANTIC modes 2, 6, 7 and 15 |
| `row_bytes(mode: int) -> int` | `const fn`: the screen bytes one row of an ANTIC mode takes |
| `display_list(mode: int, rows: int, screen: int, at: int, dli: int) -> [int; _]` | `const fn`: a whole-screen display list placed at `at`: 24 blank lines, `rows` rows of `mode` from `screen`, a DLI on each row whose bit is set in `dli`, then a jump back to `at`. An error when the list crosses a 1 KB boundary or the screen a 4 KB one |
| `set_display_list(list: u16 using XY)` | Show a display list from the next frame (the display is off while `SDLST` changes) |

**`io` on the Atari**: files through CIO (M25 follow-up; decision 2026-11-13, question 139). Same name as the C64's module, different functions: each follows its machine. Everything uses IOCB 1 (`io.IOCB`), so one file is open at a time; a program that needs more calls CIO itself. Names are ATASCII with their device (`"D1:SCORES.DAT"`, `"H:SCORES.DAT"`); `open` copies the name into a 40-byte buffer and ends it with an end-of-line, so a longer name is cut to 39 characters (a DOS 2 name with its device has at most 15). Counts are `u16`, as CIO's are; a count of 0 does nothing. Results that are `bool` are true on failure.

| Name | Signature | Purpose |
|---|---|---|
| `open` | `(name: ptr u8, n: u8, mode: u8) -> bool` | Open a file; `READ` (4) or `WRITE` (8, a new file or one that replaces the old one). After a failure the IOCB may still be taken: call `close` |
| `close` | `() -> bool` | Close the file. A write's last bytes reach the disk here, so a full disk shows here |
| `read` | `(dst: ptr u8, n: u16) -> u16` | Read up to `n` bytes; returns the count read, fewer at the end of the file (`status()` is then `ST_EOF`), 0 on any other error |
| `write` | `(src: ptr u8, n: u16) -> bool` | Write `n` bytes |
| `status` | `() -> u8` | CIO's code for the last call (`ICSTA`), inline: below 128 is success (not only `ST_OK`: a disk may give 3 before the end of the file), 128 and above an error; constants `ST_OK`, `ST_EOF`, `ST_NOT_FOUND` |
| `load` | `(name: ptr u8, n: u8, dst: ptr u8, max: u16) -> bool` | Load a whole file to `dst`, at most `max` bytes; a shorter file is no error |
| `save` | `(name: ptr u8, n: u8, src: ptr u8, count: u16) -> bool` | Save `count` bytes from `src`: a pointer and a count, the library's rule, where the C64's `save` takes the KERNAL's first and last |
| `load_xex` | `(name: ptr u8, n: u8) -> bool` | Load every segment of an executable, including any `RUNAD` and `INITAD` segments, and run nothing: the loader for overlays (8.5). A file that does not start with `$FF $FF` fails with a success code in `status()`, since CIO has no code for it |

`load`, `save` and `load_xex` always close the file, and `status()` then gives the first error.

**`apple2`**: Apple II only (M26). The ROM routines are the monitor's documented entry points, the same on the II+, IIe, IIc and IIgs, declared as routines at a fixed address (6.6).

| Name | Purpose |
|---|---|
| `put(ch: u8 using A) @ $FDED keeps A, Y` | Print one character through the output hook (COUT) |
| `home() @ $FC58` | Clear the text window, cursor to its top left (HOME) |
| `put_hex(b: u8 using A) @ $FDDA` | Print a byte as two hex digits (PRBYTE) |
| `read_key() -> u8 using A @ $FD0C` | Wait for a key with a flashing cursor; its code with bit 7 set (RDKEY) |
| `bell() @ $FF3A`, `wait(t: u8 using A) @ $FCA8` | BELL; WAIT, about (26 + 27t + 5t²) / 2 cycles, 0 meaning 256 |
| `mli(command: u8 using A, parameters: u16 using XY) -> u8 using A` | An MLI call with its parameter list; returns ProDOS's error code, 0 for success. `MLI_QUIT`, `MLI_CLOSE` |
| `exit()` | Close every file, make reset no longer return to the program, and quit to ProDOS (QUIT) |
| `TEXT`, `TEXT_ROWS: [u16; 24]` | Text page 1 (`$0400`) and the address of each row, which are not in order |
| `ch`, `cv`, `basl`, `invflg` | The monitor's cursor column, row, row address and character mask |
| `print(text: ptr u8, n: u8)` | Print `n` characters through COUT |
| `cursor(row: u8, col: u8)` | Move the cursor (rows 0-23, columns 0-39) |
| `inverse()`, `flashing()`, `normal()` | How COUT shows what follows (sets `invflg`) |
| `show_text()`, `show_graphics()`, `show_full()`, `show_mixed()`, `show_page1()`, `show_page2()`, `show_lores()`, `show_hires()` | The display's soft switches. From V2 fixes 4 each is one `sta` in place of its call, and keeps A, X and Y |
| `clear_lores()`, `clear_lores_mixed()` | Clear the lo-res screen, whole or without the 4 text lines: the ROM's `$F832` and `$F836` (from V2 fixes 4) |
| `HIRES1`, `HIRES2`, `HIRES_ROWS: [u16; 192]` | The hi-res pages (`$2000`, `$4000`) and each row's offset from a page's start |
| `draw_page: u8` | The high byte of the page `clear` and `plot` draw on: `$20` (the default) or `$40` |
| `clear()` | Clear the draw page (8 KB of zeros) |
| `plot(x: u16, y: u8)` | Set the pixel at x 0-279, y 0-191 on the draw page; no color or erase |
| `kbd`, `key() -> u8` | The keyboard register; `key()` gives the waiting key's code with bit 7 set and takes it, or 0 |
| `forget_key()`, `KEY_LEFT`, `KEY_RIGHT`, `KEY_UP`, `KEY_DOWN` | Forget a waiting key (`inline`, the strobe alone); the arrow keys' codes as `key()` gives them: `$88`, `$95`, `$8B`, `$8A` (from V2 fixes 4) |
| `click()`, `tone(half: u8 using A, count: u8 using X)` | Move the speaker once; a square wave of `count` clicks, `half` steps of 5 cycles apart |

Not in M26: interrupt helpers and waiting for the vertical blank (12.2). In `grousy run`, `put_hex`, `read_key`, `bell` and `wait` stop the run, since they have no stand-in.

**`io` on the Apple II**: files through the ProDOS MLI (M26 follow-up; decision 2026-11-13). The same functions as the Atari's where the machine allows. One file is open at a time, since each open file needs its own 1 KB buffer, which ProDOS uses until the file is closed: `io` declares it as `private noinit var buffer: [u8; 1024] @ align(256)` (4). A program that needs more files calls `apple2.mli` itself. Names are ProDOS paths in the `apple2` encoding, partial (relative to the prefix) or full (`"/GAMES/SCORES"`); `open` copies the name into a buffer with a length byte, clearing bit 7 of each character, and cuts it at 64 characters. A partial name is relative to the prefix ProDOS set when it started the program. ProDOS's boot and Bitsy Bye set it to the program's folder; a launcher may leave it empty, and then a partial name is not found. `io.set_prefix()` makes an empty prefix the program's folder, from the path ProDOS left at `$0280`, and leaves a set one alone; a program calls it at the start of `main`, before anything reads a line into page 2 (GETLN), which would overwrite the path (decision 2026-12-15). A program that calls `apple2.mli` with partial names calls it too. Counts are `u16`; a count of 0 does nothing. Results that are `bool` are true on failure.

| Name | Signature | Purpose |
|---|---|---|
| `open` | `(name: ptr u8, n: u8, mode: u8) -> bool` | Open a file: `READ` (1), or `WRITE` (2), which creates the file when it is missing (type BIN, `$06`, aux type 0) and sets its length to 0 when it exists, so it replaces the old one |
| `close` | `() -> bool` | Close the file. With no file open it makes no MLI call (CLOSE with reference 0 would close every file, also those opened through `apple2.mli`) and returns false, `status()` 0. A failed CLOSE keeps the file open, so `close` can be called again |
| `read` | `(dst: ptr u8, n: u16) -> u16` | Read up to `n` bytes; returns the count read, fewer at the end of the file (`status()` is then `ST_EOF`, set by `read` itself, since the MLI gives `$4C` only when it read nothing), 0 on any other error |
| `write` | `(src: ptr u8, n: u16) -> bool` | Write `n` bytes |
| `status` | `() -> u8` | The MLI's error code for the last call, inline: 0 is success; constants `ST_OK` (0), `ST_EOF` (`$4C`), `ST_NOT_FOUND` (`$46`) |
| `load` | `(name: ptr u8, n: u8, dst: ptr u8, max: u16) -> bool` | Load a whole file to `dst`, at most `max` bytes; a shorter file is no error |
| `save` | `(name: ptr u8, n: u8, src: ptr u8, count: u16) -> bool` | Save `count` bytes from `src` as a BIN file with `src` as its aux type, as BSAVE does. After closing, it sets the type and aux type (GET_FILE_INFO, then SET_FILE_INFO with the access, dates and times as read), since WRITE creates the file with aux type 0 and an existing file may have another type; a failure there is `save`'s failure, with the bytes already written |
| `load_bin` | `(name: ptr u8, n: u8) -> bool` | Load a BIN file at the address in its aux type (GET_FILE_INFO, then the whole file): the loader for overlays (8.5). A file that is not BIN, or has aux type 0, fails with `status()` `$4A` (the MLI's "incompatible file format"); a file of 64 KB or more fails with `$4D` ("position out of range"). Neither has an `ST_` constant |

`load`, `save` and `load_bin` always close the file, and `status()` then gives the first error. `io.BIN` (`$06`) is public, for programs that create files through `apple2.mli`. The library does not change ProDOS's system bit map, which marks only ProDOS's own pages, so a buffer or a read in the program's RAM passes the MLI's check; a read into a marked page (such as the text page) fails with the MLI's `$56`, through `status()`.

**C64 graphics (M11):**

- **`sprites`**, a sprite multiplexer: `module sprites(COUNT: u8 = 32, FLICKER: bool = false, SCREEN: u16 = $0400, SCREEN2: u16 = $0400)`, `COUNT` 8 to 64.
  - The sprite table is public parallel arrays, which main writes: `xpos: [u16; COUNT]` (0-511), `ypos`, `frame` (sprite pointer), `color`, `flags` (`VISIBLE`, `MULTICOLOR`, `EXPAND_X`; no expand-Y). Arrays rather than an array of structs, because the sort and the copy are asm, which cannot name an array of structs. `frames` counts frames.
  - `init()` sets up the multiplexer for a program with its own handler; `start()` calls `init()`, turns the KERNAL off and installs the module's own handler (raster interrupt at line 0). `update()` once per frame sorts by y (stable insertion sort, starting from the last order) and builds the next frame's display list (double-buffered; taken at the top of the next frame, never half built). `wait_frame()` waits for the next frame. Hardware sprite *i mod 8* shows sorted sprite *i*.
  - `interrupt fn raster() -> bool using carry` (true at the top of the frame) is the raster code, callable as a part from the program's own handler (6.3): `interrupt fn frame() { if sprites.raster() { scroll.top() } }`.
  - `SCREEN` and `SCREEN2` are the screens whose sprite pointers (`+ $3F8`) are written; two, so the pointers follow `scroll`'s two screens.
  - **Limits.** A sprite must start at least 30 lines below the sprite 8 places earlier in y order (the one using the same hardware sprite); otherwise it is skipped that frame, or, with `FLICKER`, the skipped sprites take turns. The first eight sprites are written in raster lines 0-14, so their y should be at least 24. A y above 251 is not multiplexed reliably (the interrupt would run past line 255). Up to 5 sprites starting on the same line are drawn whole.
- **`scroll`**, smooth character scrolling in eight directions: `module scroll(SCREEN_A: u16 = $8000, SCREEN_B: u16 = $8400, COLORS: bool = false)`. The two screens are 1 KB aligned, different, and in the same 16 KB VIC bank (asserts). The defaults are in bank 2, since a program starting at `$0801` leaves no room for two screens in bank 0.
  - `set_map(m: ptr u8, w: u16)` sets the character map and its width; `set_color_map(m: ptr u8)` the color map (`COLORS`). `draw(x: u16, y: u16)` shows the map from cell (x, y) and selects the VIC bank. `move(dx: i8, dy: i8)`, each -1 to 1, moves one pixel per call. `finish()` (`COLORS`) redraws the color RAM after a coarse step, called straight after `wait_frame()`. `set_fine(x, y)`, `start()` (KERNAL off, own handler), `wait_frame()`. `interrupt fn top()` writes the scroll registers at the top of the frame, as a part of the program's handler. Public: `cell_x`, `cell_y`, `fine_x`, `fine_y`, `frames`.
  - The screen is 38 columns by 24 rows. While the camera moves, the hidden screen is prepared as the shown one moved by one character, spread over the pixels before the coarse step, then the new column or row is filled from the map; at the coarse step the screens swap. A diagonal move first moves straight (up to 7 frames) until both axes reach their coarse step in the same frame. The camera must stay inside the map.
  - **Color RAM** is either fixed, or, with `COLORS`, redrawn from a color map by `finish()` (about 12,000 cycles), not shifted. Limit: with the multiplexer's interrupts the redraw can fall behind the beam, so lower rows may show old colors for one frame at a coarse step. A copy that races the beam is a candidate for a code generator (4.1).

Example: `c64.vic.border = c64.BLACK` is `lda #0` / `sta $D020`.

KERNAL routines that fit 6.1 are declared as routines at a fixed address (6.6), so calls go straight to the ROM. The others are `asm fn` wrappers.

**`nes`**: NES only (M27). The program owns the NMI vector: its handler calls `nes.vblank()` first, then does its own vblank work, with `scroll` last; `main` waits for each frame with `wait_frame()`.

**Writing PPU memory** (decision 2026-11-30). Rendering off is not enough for `main` while the NMI is on: an NMI between `ppu_address`'s two writes breaks the address when the handler uses the PPU's address latch, as `scroll` does. `ppu_copy`, `ppu_fill` and `set_palette` each start by setting an address. The library does not guard against this; the program writes in one of these ways:

- Before it turns the NMI on (rendering is off after the startup).
- Later, from `main`, with rendering off and either the NMI off until the writes are done, or the NMI on, with `wait_frame()` just before the first address and every other address set well before the next NMI. The second way is only for a handler that neither sets the PPU address nor uses `ppu.value`. With the NMI off, `frames` does not count, so `wait_frame()` does not return.
- With rendering on, in vblank, from the NMI handler, after `vblank()` and before `scroll`.

```
interrupt fn frame() {
    nes.vblank()                 // sprites, frame count
    nes.scroll(x, 0)             // last in vblank
}
data nmi_vector: u16 @ $FFFA = addr(frame)

fn main() {
    nes.ppu.ctrl = nes.NMI_ON
    while true { nes.wait_frame(); update() }
}
```

| Name | Purpose |
|---|---|
| `ppu: Ppu @ $2000` | `ctrl`, `mask`, `status`, `oam_address`, `oam_data`, `scroll`, `address`, and `value` for PPUDATA (`data` is a keyword) |
| `NMI_ON`, `SPRITES_8X16`, `BG_TILES_1000`, `SPRITE_TILES_1000`, `INCREMENT_32`, `NAMETABLE_2400`, `NAMETABLE_2800` | `ppu.ctrl` bits |
| `SHOW_SPRITES`, `SHOW_BG`, `SHOW_LEFT_SPRITES`, `SHOW_LEFT_BG`, `GRAYSCALE` | `ppu.mask` bits |
| `VBLANK`, `SPRITE0_HIT`, `OVERFLOW` | `ppu.status` bits |
| `apu: Apu @ $4000` | `pulse1`, `pulse2`, `triangle`, `noise`, `dmc` (each `[u8; 4]`), `status`, `frame_counter` |
| `oam_dma @ $4014`, `pad_port: [u8; 2] @ $4016` | OAM DMA; the controller ports |
| `struct Sprite { y, tile, attributes, x }`, `FLIP_Y`, `FLIP_X`, `BEHIND_BG` | One hardware sprite and its attribute bits (palette in bits 0-1); a `y` of 239 or more hides it |
| `oam: [Sprite; 64]` | The sprite buffer, `linear` and `@ align(256)`, which `vblank()` sends to the PPU |
| `hide_sprites()` | Set every sprite's `y` to `$FF` |
| `frames: u8` | Frames counted by `vblank()` |
| `vblank()` | For the program's NMI handler: OAM DMA, then count the frame. A part (6.3) until V2 fixes 4, which makes it an `inline fn` (decision 2026-12-24): with no call in it, a short handler saves only A and needs no `cld`, 36 cycles less in each frame |
| `wait_frame()` | Wait until `vblank()` counts a new frame |
| `ppu_address(at: u16 using XY)` | Set the PPU address (reads `ppu.status` first, which resets the address latch); no NMI may come between its two writes (above) |
| `ppu_copy(src: ptr u8, dest: u16, n: u16)` | Copy to PPU memory: tiles to CHR RAM, a nametable, a palette |
| `ppu_fill(dest: u16, value: u8, n: u16)` | Fill PPU memory |
| `set_palette(p: ptr u8)` | The 32 palette bytes: 4 background palettes, then 4 sprite palettes. From V2 fixes 4 a loop with a `u8` count of its own, not `ppu_copy` |
| `scroll(x: u8, y: u8)` | Set the scroll position; last in vblank, since PPU address writes change it |
| `render_on()`, `render_off()` | Draw background and sprites, also in the leftmost 8 pixels; draw nothing. `inline` from V2 fixes 4 |
| `BTN_A`, `BTN_B`, `BTN_SELECT`, `BTN_START`, `BTN_UP`, `BTN_DOWN`, `BTN_LEFT`, `BTN_RIGHT` | Button bits, `$80` down to `$01` |
| `pad(n: u8 using X) -> u8 using A` | The buttons of pad 1 or 2, 1 for pressed |

Not in M27: sound, text helpers, and the DMC's interference with controller reads.

**`uxrom`**: the UxROM board (`platforms/nes/uxrom.grousy`, M27).

| Function | Signature | Purpose |
|---|---|---|
| `select` | `(n: u8 using A)` | Show bank `n` at `$8000-$BFFF`. Writes `n` into a 16-byte table of the values 0-15 in the fixed bank, so the ROM's byte matches the CPU's (bus conflicts, 12.2) |

**`mmc1`**: the MMC1 board (`platforms/nes/mmc1.grousy`).

| Function | Signature | Purpose |
|---|---|---|
| `select` | `(n: u8 using A)` | Show bank `n` at `$8000-$BFFF`, with MMC1's five writes. From `main` only: a call that an interrupt handler reaches is an error (12.2) |

## 11. Code shapes

These are the intended translations. The optimizer may produce something shorter, never longer.

| Source | Generated code |
|---|---|
| `x = 0` | `lda #0` / `sta x` (no code at the start of `main` when x is a global zeroed at startup, 4) |
| `x += 1` (x in memory) | `inc x` |
| `a[2] += 1`, `w.lo += 1`, `list[2].f -= 1` (one byte at an address known at compile time: an element with a constant index, a half of a 16-bit variable) | From V2 fixes 2 (decision 2026-12-23): `inc a+2`, `dec` for `-= 1`, as for a variable. A 16-bit element with a constant index, not `volatile`, is as `w += 1` below |
| `x += 2`, `x -= 2` (one-byte variable in memory, `u8` or `i8`, not `volatile`) | `inc x` / `inc x`, `dec x` / `dec x` (4 bytes against 7, the same cycles, A unchanged; a `volatile` variable gets the add, since two `inc`s write the value in between). From V2 fixes 4 (decision 2026-12-24): `lda x` / `clc` / `adc #2` / `sta x` when the next thing the code does is load `x` into A, which is then left out (`x += 2`, `if x >= 200 { }`): 3 cycles less in zero page for a byte more, 4 less outside it for the same bytes |
| `b = y + 8` then `c = y + 8` (a one-byte variable plus or minus a constant, not `volatile`) | From V2 fixes 4 (decision 2026-12-24): the second sum is left out, since A still has it: `lda y` / `clc` / `adc #8` / `sta b` / `sta c`. While nothing between changes A or `y`; the compiler keeps no value in memory for this |
| `w += 1` (u16, not `volatile`) | `inc w` / `bne +` / `inc w+1` (a `volatile` `w` gets the add, which writes both bytes, 4) |
| `w += b as u16` (b: u8) | `lda b` / `clc` / `adc w` / `sta w` / `bcc +` / `inc w+1` |
| `p = q + e` (`q` a pointer or `u16`, `e` a `u8` expression such as `col << 1`) | `e` in A / `clc` / `adc q` / `sta p` / `lda q+1` / `adc #0` / `sta p+1`: an 8-bit add with the carry into the high byte, never a 16-bit temporary |
| `p = q + e + K` (as above, `K` the constant parts of the sum, written anywhere in it, e.g. `COLOR_RAM - SCREEN`) | the constants added together at compile time, the order of the terms does not change the code; `K` with a low byte of 0 goes into the high-byte add (`adc #>K` in place of `adc #0`), otherwise `K` is added once at the end |
| `t = a + b`, `t = a - b` (16-bit; `b` a variable, an element or a constant) | `lda a` / `clc` / `adc b` / `sta t` / `lda a+1` / `adc b+1` / `sta t+1` (`sec` / `sbc` for `-`): no copy of `a` into `t` first, and `b + a` gives the same code as `a + b`. A constant `b` with a low byte of 0 adds only the high byte (`lda a` / `sta t` / `lda a+1` / `clc` / `adc #>b` / `sta t+1`) |
| `s = (a as u16) + e` (`a` and `e` `u8` expressions, e.g. `(d_ay as u16) + (d_ax >> 1)`) | From V1 fixes 2 (decision 2026-11-22): `e` in A / `clc` / `adc a` / `sta s` / `lda #0` / `adc #0` / `sta s+1`: a sum of two widened bytes is a byte add with the carry into the high byte, never a 16-bit temporary for either term |
| `t = a + e`, `t = a - e` within a longer 16-bit sum (`e` a widened `u8`, or any 16-bit term whose high byte is known to be 0, e.g. `p[i]` or `w >> 15` in `sum = (sum << 1) + (sum >> 15) + p[i]`) | From V1 fixes 4 (decision 2026-12-02): the term's byte goes into the add from where it is, with no 16-bit temporary: `clc` / `lda a` / `adc (p),y` / `sta t` / `lda a+1` / `adc #0` / `sta t+1` (`sec` / `sbc` / `sbc #0` for `-`). A term worked out in A goes in through one byte temporary or as the other operand, as the rows above allow. Each term of the sum is added this way, in the order written |
| `var t: u16 = a + b`, then `x = t as u8` and a test of `(t >> 8) as u8` (`t` a local not read again) | From V1 fixes 2 (decision 2026-11-22): `lda a` / `clc` / `adc b` / `sta x` / `lda a+1` / `adc b+1` / `bne` …: each byte goes where it is used while it is in A, and `t` is not stored and loaded again |
| `a + b + 1`, `a - b - 1` (8-bit, the constant anywhere in the sum) | From V2 fixes 3 (decision 2026-12-24): one add or subtract, with the 1 in the carry: `lda a` / `sec` / `adc b`; `lda a` / `clc` / `sbc b` |
| `(a << 1) \| (b >> 1) \| (c << 2)` and other sums of three or more parts that each need A (`\|`, `&`, `^`, `+`; 8-bit) | From V2 fixes 4 (decision 2026-12-24): each part is joined to the result as soon as it is worked out, so one temporary: the first part / `sta t` / the second / `ora t` / `sta t` / the third / `ora t` |
| `if a >= 4 { a += 4 }` and other adds and subtracts of a constant where the carry is known (`n` from 1) | From V2 fixes 4 (decision 2026-12-24): `adc #n-1` with the carry known set, `sbc #n-1` with it known clear, with no `clc` or `sec`: `lda a` / `cmp #4` / `bcc skip` / `adc #3` / `sta a` |
| `p += 128`, `p -= 128` (16-bit in memory, not `volatile`) | From V2 fixes 3 (decision 2026-12-24): `lda p` / `eor #$80` / `sta p` / `bmi +` / `inc p+1` (`bpl +` / `dec p+1` for `-=`): the add of `$80` turns bit 7 over, and it carries exactly when bit 7 was set |
| `v += 2`, `v -= 2` (one-byte variable held in X or Y, e.g. a loop counter) | `inx` / `inx`, `dex` / `dex` (`iny`, `dey` for Y) |
| `p += 256`, `w -= 256` | `inc p+1`, `dec w+1` |
| `o[i].x -= 256`, `t[i] += 256`, `o[i].x.hi -= 1`, `t[i].lo += 1` (16-bit elements and fields, not `volatile`, the index in X) | From "Game fixes 1" (decision 2026-12-25): `ldx i` / `dec hi,x` (`inc` for `+=`), where `hi` is the table or place of the high bytes, as for a variable and for `a[i] -= 1`. With the index in Y, which `inc` and `dec` do not have, the add or subtract touches only the high byte. Any other multiple of 256 (`t[i] += 512`) adds to the high byte only too, and `.lo` by 1 is an `inc` or `dec` of the low byte (decision 2026-12-26, question 263) |
| `w += v as i16` (`v` an `i8`, `w` 16-bit and not `volatile`; also `as i16 as u16`, and an element with its index in X) | From "Game fixes 1" (decision 2026-12-25): no temporaries: `lda v` / `bpl +` / `dec w+1` / `+` `clc` / `adc w` / `sta w` / `bcc +` / `inc w+1` |
| `lx[e] = vx[v]` then `ly[e] = vy[v]` and more statements with the same two indexes, both in memory | From "Game fixes 1" (decision 2026-12-25): `ldx v` / `ldy e` once, then `lda vx,x` / `sta lx,y` / `lda vy,x` / `sta ly,y` ..., where nothing between them needs X or Y for another value or changes `v` or `e`. A loop counter that is no index stays in memory where the two indexes save more than that costs, counting only what every pass does. A handler takes Y for the second index only where it saves Y anyway, or where what every interrupt does saves more than saving Y costs, and never when its `saves` leaves Y out (decision 2026-12-26, question 263) |
| `b = a[i + 1]` in `for i in 0..last` (last: u8) | `lda a+1,x` / `sta b` (3.2) |
| `a[i]` then `a[i + 1]`, `p[i]` then `p[i + 1]` (also `+ 2`), the register still holding the index and not needed for `i` again | From V2 fixes 1 (decision 2026-12-23): `inx` or `iny` between the two accesses (twice for `+ 2`), in place of `txa` / `clc` / `adc #1` / `tax`. The index wraps at 256 in both |
| `a[i] = v` | `ldx i` / `lda v` / `sta a,x` |
| `p[i] = v` | `ldy i` / `lda v` / `sta (p),y` |
| `P[i]` (`P` a constant pointer, e.g. `const SCREEN: ptr u8 = $0400`) | From V2 fixes 1 (decision 2026-12-23): `ldx i` / `lda $0400,x` (or Y), as for an array at that address: no copy of the pointer in zero page. Always the absolute form, since the index may leave zero page. A constant index is the address itself |
| `p = P + 40` (`P` a constant pointer), `p = addr(x) + 40`; also as an argument | From V2 fixes 2 (decision 2026-12-23): `lda #<(P+40)` / `sta p` / `lda #>(P+40)` / `sta p+1`, with no add |
| `p = addr(v)` (`v` a variable at a fixed address, `@ $8000`; also a field of it, and plus or minus a constant) | From "`ultimax`" (decision 2026-12-27): as for the number itself: `lda #$00` / `sta p` / `lda #$80` / `sta p+1`, so a byte that a register already holds is not loaded again |
| `for i in 0..200 { a[i] = v }`, `p[i] = v` with `using Y` (`v` a constant or a variable that is not `volatile` and that the loop does not change; nothing else in the loop changes A) | From V2 fixes 2 (decision 2026-12-23): `lda v` once, before the loop. The same for every loop that is entered from above, and for a loop around it, where the load goes before the outer one; a `while` whose first test is a jump keeps the load in the loop (decision 2026-12-24, question 255 (d)) |
| `l = p[t[x]]` (an index read from a table only to be used in Y, or in X with the table indexed by Y) | From V2 fixes 2 (decision 2026-12-23): `ldx x` / `ldy t,x` / `lda (p),y`, not `lda t,x` / `tay` |
| `v = list[i].f` (`linear`, struct size 4) | `lda i` / `asl` / `asl` / `tax` / `lda list+f,x` / `sta v` |
| `v = list[i].f` (`indexed`) | `ldx i` / `ldy list.offsets,x` / `lda list+f,y` / `sta v` |
| `w = pts[i]` (`linear [u16; n]`) | `lda i` / `asl` / `tax` / `lda pts,x` / `sta w` / `lda pts+1,x` / `sta w+1` |
| `a[i] = a[i] + e` and other 16-bit stores of an expression that reads the place (`a: [u16; n]`, a struct field, a pointer's target; e.g. `x[i] = (x[i] + 1) & 511`) | From V1 fixes 4 (decision 2026-12-02): each byte is stored as soon as it is worked out, the low byte first, when no later byte reads a byte already stored (the high byte needs only the carry and high bytes): `ldx i` / `lda a,x` / `clc` / `adc #1` / `sta a,x` / `lda a+n,x` / `adc #0` / `and #1` / `sta a+n,x`, with no temporary pair. A `volatile` place keeps the temporary (both bytes written together, 4) |
| `list[i].f = v` then `list[i].g = w` (`linear`, and other indexed places whose index takes code: `i * size`, an `indexed` offset) | From V1 fixes 4 (decision 2026-12-02): the index is worked out once and kept in its register (`lda i` / `asl` / `asl` / `tay` / … `sta list+f,y` / … `sta list+g,y`) for statements one after the other that use the same `list[i]`, while nothing in between changes `i` or that register (no call, no `asm` block, no other use of the register, `i` not `volatile`); otherwise it is worked out again |
| the same place again after other statements: `list[i].f` then `list[i].g`, `p[i << 2]` twice, `a[i - 4]` twice | From V2 fixes 4 (decision 2026-12-24): the compiler knows that X or Y holds `i * size`, `i << k` or `i` plus or minus a constant for as long as neither `i` nor the register changes, and does not work it out again: also over statements that do not touch the register, on both sides of a branch, and past a label where every way to it leaves the same. How `i` is stepped at the end of a loop makes no difference. Code quality, not a promise: no register is reserved and nothing is stored for it |
| `for i in 9..=0 step -1 using X` | `ldx #9` … `dex` / `bpl loop` (start ≤ 127; otherwise one extra `cpx #$FF`) |
| `for i in n..0 step -1 using X` | `ldx n` / `beq done` / … `dex` / `bne loop` |
| `for i in 0..n using X` | `ldx #0` / `cpx n` / `beq done` / … `inx` / `cpx n` / `bne loop` |
| `for i in 0..=255 using X` | `ldx #0` … `inx` / `bne loop` |
| `for _ in 0..10` | `ldx #10` … `dex` / `bne loop` |
| `for m in s..=255 step n using Y` (n a `u8` variable) | `ldy s` … `tya` / `clc` / `adc n` / `tay` / `bcc loop` |
| `for i in -10..10 using X` | `ldx #$F6` … `inx` / `cpx #10` / `bne loop` (as unsigned) |
| `for i in n..=0 step -1 using X` (n: `i8`) | `ldx n` / `bmi done` / … `dex` / `bpl loop` |
| `for i in n..0 step -1 using X` (n: `i8`) | `ldx n` / `beq done` / `bmi done` / … `dex` / `bne loop` |
| `for i in a..b using X` (a, b: `i8`), check before the loop | `lda a` / `sec` / `sbc b` / `bvc +` / `eor #$80` / `+ bpl done`, then the unsigned loop |
| `for i in a..b step 3 using X` (a, b: `i8`) | before the loop `lda b` / `eor #$80` / `sta e`; each pass `txa` / `clc` / `adc #3` / `bvs done` / `tax` / `eor #$80` / `cmp e` / `bcc loop` |
| `for i in 5..=5` | the body once, with `i` = 5 |
| `for i in 0..32 step 4`, `for i in 28..=0 step -4` (constant bounds, a step other than ±1, one byte) | From V2 fixes 4 (decision 2026-12-24): the counter is in a register where a step of ±1 would have it there, and the end is one test for equality with the value after the last (5.1), with no test of a carry that cannot come. A step of up to 4 is that many `inx` or `dex`: `ldx #0` / … `inx` four times / `cpx #32` / `bne loop`; `ldx #28` / … `dex` four times / `bpl loop` (start ≤ 127, down to 0). A larger one is `txa` / `clc` / `adc #n` / `tax` / `cmp #end` / `bne loop`; where the last add carries past the end of the type, the carry ends the loop with no `cmp`: `adc #4` / `tax` / `bcc loop` |
| `if a == 0 { }` | `lda a` / `bne skip` |
| `x -= 1` then `if x == 0 { }` (x in memory or an element `a[i]`) | `dec x` / `bne skip`: the `dec` set Z, so `x` is not loaded again (likewise `+= 1` and `inc`) |
| `x += y` then `if x < y { }` (unsigned, 8 or 16 bits; `x` and `y` different variables, neither `volatile`; also `y > x`) | From V2 fixes 1 (decision 2026-12-23): the test is the add's carry: the add, then `bcc skip`, with no compare. When the body is only `z += 1` and the next statement is `z += w` (`z` not `volatile`), the three are one carry chain: the second add has no `clc` and no branch. So a 32-bit add in two `u16` halves is `clc` and four `lda` / `adc` / `sta`. From V2 fixes 2 (decision 2026-12-23): each of `x`, `y`, `z` and `w` may also be an array element or a struct field, with a constant index or one that the statements do not change, when `x` and `y` cannot be the same memory: `lo += K[i]` / `if lo < K[i] { hi += 1 }` / `hi += H[i]` is one chain with `i` in X. Not through a pointer, whose memory is `volatile` |
| `if v == 5 { } else if v != 0 { }`, `if a[i] != b[i] { return a[i] >= b[i] }`, `if n >= 10 { n -= 10 }` | From V2 fixes 2 (decision 2026-12-23): what A holds and what the carry is are kept on both sides of a branch, up to a label that is also reached from elsewhere: the `else` does not load `v` again, a second compare of the same two values is left out, and no `sec` or `clc` is given where the branch shows the carry. A value in A that is needed again only for its flags is tested with `tax` or `tay` where that register is free, else `ora #0` (decision 2026-12-24, question 255 (b)). Not for `volatile` values, which are read each time |
| `if a[i] != b[i] { if a[i] >= b[i] { … } else { … } }` | From V2 fixes 4 (decision 2026-12-24): the row above, also when the second compare has an `else`: one load and one compare. The same for a compare with 0 of a value whose flags are known on every way to it (`tax` / `cpx #0`) |
| `lda #n` and other instructions with known flags, then a jump | From V2 fixes 4 (decision 2026-12-24): `bne` or `beq`, or `bcs` or `bcc` where only the carry is known, in place of `jmp`, when the target is in reach (a byte less, the same cycles unless the branch crosses a page) |
| `x >>= 1` or `x <<= 1` (one byte in memory, or an element `a[i]`; not `volatile`) then a test of `x` against 0 | From V2 fixes 3 (decision 2026-12-24): the shift's own flags, as for `dec`: `lsr x` / `bne skip` |
| `old = x`, `x = old >> 1`, then `if old & 1 != 0 { }` (unsigned; also `old & $80` with `<< 1`, `== 0`, `b = old & 1 != 0` tested later, and `x >>= 1` for the second statement) | From V2 fixes 3 (decision 2026-12-24): the bit tested is the one the shift moved into the carry: `lsr x` / `bcc skip`, with no `and` and, when `old` is not read again, no memory for it. It is the value from before the shift that is tested; `x & 1` after `x >>= 1` is the new bit 0 and keeps its `and`. What the carry holds is kept over instructions that do not change it (`lda`, `sta`, `ora`, `and`, a branch) and past a label when every way to it leaves the same bit there. So a bit reader, `now = bits`, `bits = now >> 1`, `if bits == 0 { now = next(); bits = now >> 1 \| $80 }`, `if now & 1 != 0 { }`, is `lsr bits` / `bne +` / `jsr next` / `lsr` / `ora #$80` / `sta bits` / `+ bcc skip`. Not over a call, which always counts as changing the flags (6.6) |
| `if x < 128 { }`, `if x >= 128 { }`, `if x & $80 != 0 { }` (`u8`; also `<= 127`, `> 127`, `== 0`) | From V2 fixes 3 (decision 2026-12-24): `lda x` / `bmi skip` or `bpl skip`, with no `cmp` or `and`. A has its value and its Z flag still, for a test of `x` against 0 that follows |
| `var now: u8 = clock`, `while clock == now { }` (`clock` `volatile`, an empty body, `now` a local not read again; also `!=`) | From V2 fixes 3 (decision 2026-12-24): `lda clock` / `+ cmp clock` / `beq +`: `now` stays in A. `clock` is read once before the loop and once for each test, as written |
| `if d > 0 { }` (`i8`) | `lda d` / `beq skip` / `bmi skip`, with no compare (`i16`: `lda d+1` / `bmi skip` / `ora d` / `beq skip`) |
| `if a < b { }` unsigned | `lda a` / `cmp b` / `bcs skip` |
| `if w < K { }` (`u16`, `K` a constant with a low byte of 0, e.g. 256; likewise `>=`, and `<=` / `>` with a low byte of `$FF`) | From V1 fixes 2 (decision 2026-11-22): `lda w+1` / `cmp #>K` / `bcs skip` (`K` = 256: `lda w+1` / `bne skip`): only the high byte is compared |
| `if a >= b { d = a - b … }` (`u8`, unsigned, the subtract of the same `a` and `b` first in the body) | From V1 fixes 2 (decision 2026-11-22): `lda a` / `sec` / `sbc b` / `bcc skip` / `sta d`: the subtract is the compare, done once (likewise `if a < b { … } else { d = a - b … }`) |
| `if c { break }`, `if c { continue }` | From V1 fixes 2 (decision 2026-11-22): one branch to the loop's end or its next pass (`beq done`) when the target is in reach, not a branch over a `jmp` |
| `match` (compare chain) | the value is loaded into A once (`i8`: `eor #$80`, so signed order becomes unsigned order); per value `cmp #v` / `beq arm`; a range takes two compares, or one at either end of the byte; tests in source order, the last one inverted to branch to the default |
| `indexed match` | `sec` / `sbc #low` (if the lowest value is not 0; for an `i8` the lowest value is subtracted as a byte, `sbc #$FC` for -4, with no `eor #$80`, since `v - low` is the same byte either way), `tax` (`tay` if X holds a loop variable), `lda hi,x` / `pha` / `lda lo,x` / `pha` / `rts`; the tables hold each target minus 1, and values in the span with no pattern go to `_` or past the match. No range check (5.2) |
| `f(x)` with parameter `using A` | `lda x` / `jsr f` |
| a parameter `using A`, `X` or `Y` that the body reads again | From V2 fixes 4 (decision 2026-12-24): not loaded while its register still holds it, and not stored when nothing reads it from memory: with `n: u8 using A`, `n << 1` first in the body is `asl a` |
| `f(x)` as the last statement, `return f(x)` with the same type and placement | From V2 fixes 1 (decision 2026-12-23): `jmp f` in place of `jsr f` / `rts`. Not in an `interrupt fn` that ends in `rti`, and not when `f` may read its return address (`c64.stable()`): an `asm fn` whose body has `pla`, `plp`, `tsx` or `txs`, a function with such an `asm` block or with a copy of such an `inline asm fn`, or one whose assembly names a function that has them (question 254 (b)). From V2 fixes 2 (decision 2026-12-23): a `jmp` to the instruction that follows it is left out, so a function placed right after its caller is entered with no instruction at all. A function whose only instruction is the `jmp` keeps it, so that it has an address of its own (decision 2026-12-24, question 255 (a)) |
| `chrout(x)` with `fn chrout(...) @ $FFD2` | `lda x` / `jsr $FFD2` |
| `get_cursor()` with `fn get_cursor(true using carry) ... @ $FFF0` | `sec` / `jsr $FFF0` |
| `warm_start()` with `fn warm_start() -> never @ $E37B` | From V2 fixes 1 (decision 2026-12-23): `jmp $E37B` (6.6) |
| `main` whose end is never reached (13, "an unreachable statement"): it ends in `while true` with no `break` of its own, or in a call that never returns | From V2 fixes 4 (decision 2026-12-24): `main` follows the startup code, with no `jsr`, no endless loop after it and no `rts` (`jmp main` where it cannot be placed there). A `main` with a `return` inside its `while true` is called as before. An `asm fn` with `-> never` gets no `rts` either |
| `return flag` (`flag` a `bool` in memory) with `-> bool using carry` | From V2 fixes 3 (decision 2026-12-24): `lda flag` / `cmp #1` / `rts` |
| `return true` with `-> bool using carry` | `sec` / `rts` |
| `-x` (u8) | `lda #0` / `sec` / `sbc x` |
| `x << 2` | `asl` / `asl` (on A or directly on memory) |
| `b << 7`, `b >> 7`, `b << 6`, `b >> 6` (8-bit; `>>` unsigned only) | From V1 fixes 3 (decision 2026-12-02): the bits come round through the carry instead of 6 or 7 shifts. `<< 7`: `lda b` / `lsr` / `lda #0` / `ror`; `>> 7`: `lda b` / `asl` / `lda #0` / `rol`; `<< 6`: `lda b` / `lsr` / `ror` / `ror` / `and #$C0`; `>> 6`: `lda b` / `asl` / `rol` / `rol` / `and #$03`. A signed `>>` keeps the row for `s = a >> 1` |
| `(w << 5) + (w << 3)` (w: u16, i.e. w × 40) | shifts and one 16-bit add, inline |
| `math.mul8(a, b)` | `ldx b` / `lda a` / `jsr math.mul8` (A is loaded last; result in A/X) |
| `i & 7` (i.e. i mod 8) | `lda i` / `and #7` |
| `if a < b { }` signed (`i8`) | `lda a` / `sec` / `sbc b` / `bvc +` / `eor #$80` / `+ bpl skip` |
| `if a < K { }` signed (`i8`, `K` a constant other than 0; likewise `>=`, and `<=` / `>` with `K + 1`, when that is at most 127) | From V2 fixes 1 (decision 2026-12-23): `lda a` / `eor #$80` / `cmp #(K ^ $80)` / `bcs skip` |
| `if s < 0 { }`, `if s >= 0 { }` (`i8`, also `(d as i8) < 0`) | `lda s` / `bpl skip`, `lda s` / `bmi skip` (`i16`: the same on `s+1`) |
| `if w < v { }` (u16) | `lda w` / `cmp v` / `lda w+1` / `sbc v+1` / `bcs skip` |
| `if w == v { }` (u16) | `lda w` / `cmp v` / `bne skip` / `lda w+1` / `cmp v+1` / `bne skip` |
| `if x < 10 && y != 0 { }` | `lda x` / `cmp #10` / `bcs skip` / `lda y` / `beq skip` |
| `if x < 10 \|\| y != 0 { }` | `lda x` / `cmp #10` / `bcc body` / `lda y` / `beq skip` / `body:` |
| `t = x < y` (t: `bool` in memory) | `lda x` / `cmp y` / `bcs +` / `lda #1` / `bne ++` / `+ lda #0` / `++ sta t` |
| `t = x & 1 != 0` (t: `bool` in memory) | From V2 fixes 3 (decision 2026-12-24): `lda x` / `and #1` / `sta t`, with no branch |
| `if c \|\| (K && d) { }` and other conditions with a part that is constant (`K` false) | From V2 fixes 3 (decision 2026-12-24): the same code as without that part, `if c { }`: no branch over a `jmp` |
| `s = a >> 1` (`i8`) | `lda a` / `cmp #$80` / `ror` / `sta s` |
| `w = v << 8` (u16) | `lda v` / `sta w+1` / `lda #0` / `sta w`; `<< k` for k from 9 to 15 adds `k - 8` `asl` on the high byte before its store |
| `t = a + (b << k)`, also `-`, `\|` and `^` (16-bit, k from 8 to 15, or any term whose low byte is known to be 0) | From V2 fixes 1 (decision 2026-12-23): `a`'s low byte passes through and only the high bytes are combined: `lda a` / `sta t` / `lda a+1` / `clc` / `adc b` / `sta t+1`, with no 16-bit temporary; for k over 8, `b << (k - 8)` is worked out first, in A. `t = a` in place leaves the low byte alone. `+`, `\|` and `^` give the same code in either operand order; for `-` the shifted term is the right one |
| `w = v >> 8` (u16) | `lda v+1` / `sta w` / `lda #0` / `sta w+1`; `>> k` for k from 9 to 15 adds `k - 8` `lsr` on the low byte before its store (signed: the high byte is `$00` or `$FF` from the sign, and the shifts are `cmp #$80` / `ror`) |
| `w = v << 7`, `w = v >> 7` (16-bit; `>>` unsigned only) | From V1 fixes 3 (decision 2026-12-02): one shift the other way with the bytes moved one place. `<< 7`: `lda v+1` / `lsr` / `lda v` / `ror` / `sta w+1` / `lda #0` / `ror` / `sta w` (13 bytes, 20 cycles in zero page, against 37 and 73 for seven `asl`/`rol` pairs); `>> 7`: `lda v` / `asl` / `lda v+1` / `rol` / `sta w` / `lda #0` / `rol` / `sta w+1`. Also when `w` is `v` (`x = x << 7`), since `v` is read before either store, and as an operand (`x ^= x << 7`: each byte used while it is in A, with no 16-bit temporary where the existing rows allow it) |
| `w = v >> 15`, `w = v << 15` (16-bit; `>>` unsigned only) | From V1 fixes 4 (decision 2026-12-02): the one bit that is kept comes round through the carry instead of seven shifts. `>> 15`: `lda v+1` / `asl` / `lda #0` / `rol` / `sta w` / `lda #0` / `sta w+1`; `<< 15`: `lda v` / `lsr` / `lda #0` / `ror` / `sta w+1` / `lda #0` / `sta w`. As an operand, the high byte known to be 0 (or the low byte) is used as the row for adding a widened byte allows. A signed `>> 15` keeps the row for `w = v >> 8` (the result is 0 or -1). Two shifts joined with `+` stay a shift and an add; joined with `\|` they are the next row |
| `a << k \| b >> (n - k)`, `a >> k \| b << (n - k)` (unsigned, both of n = 8 or 16 bits, k constant, either operand order) | From V2 fixes 1 (decision 2026-12-23): `b`'s bits go into `a` through the carry, with no temporary: `x = x << 1 \| y >> 7` is `lda y` / `asl` / `rol x`; `lo = lo >> 1 \| hi << 15` is `lda hi` / `lsr` / `ror lo+1` / `ror lo`; repeated k times. Used where it is not longer or slower than the shifts and the `ora`: 8-bit values moved by 3, 4 or 5 into a third variable keep those, and by 4 also in place when the variable is known to be outside zero page (question 254 (c)). `a` and `b` may be the same variable, which is a rotate. From V2 fixes 2 (decision 2026-12-23): also `a << k \| b >> (8 - k)` with a 16-bit `a` and an 8-bit `b`: `w = w << 1 \| b >> 7` is `lda b` / `asl` / `rol w` / `rol w+1`. It is one expression: two statements that together rotate a 32-bit value are two of these |
| `d = ((a ^ b) & c) ^ b` and other trees of `&`, `\|`, `^` and `~` on 16-bit values used in place | From V2 fixes 1 (decision 2026-12-23): one byte at a time, each kept in A from start to end: `lda a` / `eor b` / `and c` / `eor b` / `sta d`, then the high bytes; no 16-bit value is stored between operators. A byte that a later one still reads is not overwritten first. Not when a term is `volatile` or calls a function |
| `t = (b as u16) << k` (`b` a `u8`, k from 1 to 7) | From V1 fixes 3 (decision 2026-12-02): the high byte is known to start at 0, so it is never copied or shifted as a whole. k = 1 or 2: `lda #0` / `sta t+1` / `lda b` / then `asl` / `rol t+1` k times / `sta t`. k from 3 to 7: each byte from `b` on its own, the high byte `b >> (8 - k)` and the low byte `b << k` with the 8-bit rows above (k = 7: `lda b` / `lsr` / `sta t+1` / `lda #0` / `ror` / `sta t`). When `b` is an expression it is worked out once, into a temporary or X, since the second form reads it twice. As an operand of a 16-bit add, each byte goes into the add as the existing rows allow |
| `w & K`, `if w & K != 0` (16-bit, `K` a constant with a byte of `$00` or `$FF`) | From V1 fixes 3 (decision 2026-12-02): a `$00` byte of `K` gives 0 for that byte with no instructions on `w`, an `$FF` byte gives `w`'s byte with no `and`. A test against 0 (`!= 0`, `== 0`) looks only at the other byte, with no temporary: `lda w+1` / `and #>K` / `beq skip`; when that byte of `K` is `$80`, `lda w+1` / `bpl skip` (`== 0`: `bmi skip`) |

## 12. Targets

### 12.1 CPU variants

| Variant | Status | Notes |
|---|---|---|
| `nmos6502` | v0 | All 151 documented opcodes |
| `ricoh2a03` | v0 (encoder/emulator) | NES CPU. Same opcodes; decimal mode has no effect, so the library's `bcd` has its own version (10.1) and `sed` in an `asm` block is warned about (13) |
| `wdc65c02` | Planned, after the first release | Adds `stz`, `bra`, `phx`/`phy`, `(zp)` mode, etc. Needed for the Commander X16 |
| `nmos6502+undoc` | Planned, opt-in | Stable undocumented opcodes such as `lax`, `sax` |

### 12.2 Platforms

A platform description gives: CPU variant, free zero-page ranges, RAM ranges for variables, volatile areas (4), code start address, output file format, startup code, and the default character encoding (2.1), if it has one.

**The build names its target** (decisions 2026-11-12, 2026-12-14): in the project file (12.4), or with `--target` for a file that no build of a project names (`grousy --target c64 game.grousy`), and the same for `grousy run`; `grousy bench` takes `--target`. The target decides the platform's library modules (2.2) and the default encoding. The `default target` line (M28a; decision 2026-12-10) is replaced by the project file's `default` and its builds' targets, and goes with the `memory` block (12.4).

**Startup files** (P1; decisions 2026-12-15, "boards in platform.json", and 2026-12-20, question 241). A program starts in two parts. The machine's part is a startup file, Grousy or `asm` source: the steps that put the hardware in a known state. The program's part is the compiler's: zero the globals, copy initial values, call `main`, and stop in an endless loop when `main` returns. A platform's `header` (the C64's BASIC line) is data of the file format and is in neither part. The platform descriptions below say what each machine's startup does.

- **The file used** is the first that exists of: the build's own `startup` (12.4), the board's, the platform's. With none (the C64 and the Atari without a cartridge), the program starts in the compiler's part.
- **The entry.** A startup file has an `asm fn reset()`, which the compiler places first. It does the machine's steps in its own order and ends with `jmp build.setup` (the compiler's part) or `jmp build.setup_values` (the same without zeroing the globals, for a startup that cleared all of RAM). The compiler does not change the file's instructions.
- **The `build` names** are facts the layout decides, usable only as `asm` operands in startup and per-bank files and resolved as labels are: `build.start` (the address of `reset`), `build.setup`, `build.setup_values`, `build.bank_count`, `build.move_areas` (the compiler's routine that moves areas into place, on the Apple II), and `build.moves` (decision 2026-12-27, question 269: the list of what a startup file copies to RAM, on a board whose program runs from RAM). Each entry of `build.moves` is 7 bytes: the bank, the address there, the address in RAM and the count, words low byte first; `$FF` ends the list. The startup file has the code that copies, since only the package knows how its board selects a bank. An unknown `build` name is an error that lists the valid ones. A board's options and the platform's variants (12.4) reach the file as module parameters.
- **A per-bank file** (a board's `eachBank`) is assembled once, for its place in the fixed bank, and its bytes are copied to the same place in every other bank. It may name only its own labels and `build.start`; any other name is an error, since its value could differ between banks. A board whose program runs from RAM has no fixed bank: the file's place is then in bank 0. `eachBank.last` gives the bytes at the end of every bank, `eachBank.first` those at its start; without a `file`, they are copied from bank 0, where `data` in the startup file sets them (`magicdesk`).
- **A board whose program runs from RAM** (decision 2026-12-27, question 269) gives `program`, the RAM that the resident program runs in, in place of `rom`. It needs one bank window and a `startup`. Bank 0 is the startup file's. `banks.min` is the fewest banks an image has (AtariMax's 128).
- **Vectors and headers in ROM** (decision 2026-12-20, question 243) are `data`, placed at compile time. Each side writes the vectors it owns: the startup file sets reset (`data reset_vector: u16 @ $FFFC = addr(reset)`; on `mmc1` the per-bank file sets it to its stub), and the program sets NMI and IRQ (the NES, below). The compiler fills only a vector no `data` sets, with the function the board names (`"vectors": { "default": "ignore" }`). A vector the board lists in `required` (`"required": ["reset"]`, the NES's three boards) is never filled: no `data` setting it is a platform error that names the board, the vector and its address (decision 2026-12-20, question 245). `data` from a startup file and from the program on one vector is the usual overlap error. A cartridge's header (the Atari's at `$BFFA`, the C64's `CBM80`) is `data` in the startup file too.
- **A build's own startup** replaces the board's or platform's file with the same rules. The compiler checks only these rules; setting up the hardware right is the file's responsibility. There are no partial overrides: the shared steps are library `asm fn`s (the NES's wait for the PPU, clearing RAM) that any startup file calls.
- **Banks in a board** (decision 2026-12-20, question 245). A board's `banks` is one area or a list of areas; each area is a window in which one bank at a time is visible, and its range is the size of a bank in it (layout, 8.5). Windows may differ in size. `grousy run` models the board's bank register (its `run`: one of the two data forms, or a model a plug-in provides) and copies a window's bank when the register says it changed; a board that switches a larger block at run time answers for each window in it. The unit a file format counts in (iNES: PRG in 16 KB, CHR in 8 KB) is the file writer's, not a bank size. Version 1 of the interface models ROM banks on the CPU's bus only: banks on a second bus (the NES's CHR), interrupts a board raises and RAM banks are not modelled, and the data forms do not model UxROM's bus conflicts.

**C64 (first platform)**

- CPU: `nmos6502`. Output: `.prg` with load address `$0801`.
- Startup: a BASIC line `10 SYS 2061`, then the startup code (zero globals, copy initialized data, call `main`).
- When `main` returns, the program stops in an endless loop (`jmp` to itself); interrupt handlers keep running. It does not return to BASIC, whose zero page the program has used.
- Free zero page: `$02–$8F` (BASIC's work area; the program does not return to BASIC) and `$FB–$FE`.
- Variables: RAM after the program up to `$9FFF`. KERNAL and I/O stay mapped in v0.
- Volatile areas (4): memory the hardware or the KERNAL's interrupt changes. Fixed-address variables here are volatile with no keyword.

  | Range | What changes it |
  |---|---|
  | `$00–$01` | CPU port |
  | `$91` | STOP key flag |
  | `$A0–$A2` | jiffy clock |
  | `$C5–$C6` | last key pressed, keyboard buffer count |
  | `$CB–$CF` | current key, cursor blink |
  | `$F5–$F6` | keyboard decode table pointer |
  | `$0277–$0280` | keyboard buffer |
  | `$028D–$028E` | shift/Commodore/Ctrl key flags |
  | `$D000–$DFFF` | VIC, SID, color RAM, CIAs, cartridge I/O |
- Default encoding: `petscii` (2.1).
- **Cartridges** (decision 2026-12-13; roadmap "Cartridges 1" and "Cartridges 2"). A build's `cartridge` (8.4) builds a `.crt` image (VICE's format: a 64-byte header with the hardware type and the EXROM and GAME lines, then one CHIP packet per ROM bank) instead of the `.prg`. The boards are the ones new software is published on:

  | Board | ROM | Resident program | Selecting a bank | `.crt` type |
  |---|---|---|---|---|
  | `standard` | 8 KB at `$8000–$9FFF`, or 16 KB at `$8000–$BFFF` (over BASIC's ROM) | runs from ROM | none | 0; EXROM 0, GAME 1 (8 KB) or 0 (16 KB) |
  | `magicdesk` | a `$8000–$9FFF` bank area of 8 KB banks, at most 128 (1 MB) | runs from RAM, copied by the startup code | `magicdesk.select(n)`, one write to `$DE00` | 19 |
  | `ultimax` | 8 KB at `$E000–$FFFF` (in place of the KERNAL), or 16 KB with `$8000–$9FFF` too | runs from ROM | none | 0; EXROM 1, GAME 0 |

  - **Startup** (`standard` and `magicdesk`). At reset the KERNAL finds `CBM80` at `$8004` and jumps through `$8000` before it has set anything up. The startup code calls IOINIT (`$FDA3`), does RAMTAS's work without its RAM test (which takes about a second): clears `$0002–$0101` and `$0200–$03FF` and sets the KERNAL variables RAMTAS sets (the tape buffer pointer, the memory bounds, the screen page `$0288 = $04`), then calls RESTOR (`$FD15`) and CINT (`$FF5B`) and does `cli`, so the KERNAL's routines and its keyboard interrupt work as they do for a `.prg`. Then it copies the resident program (`magicdesk`), zeroes globals, copies initialized data and `data` placed in RAM (below), and calls `main`. The warm-start vector at `$8002` (the RESTORE key) points to the KERNAL's exit at `$FEBC`, which restores the registers and returns, so RESTORE alone does nothing. When `main` returns, the program stops in an endless loop, as for a `.prg`.
  - **`standard`** runs its code from ROM, as the NES does. Its size follows from the program, as NROM's does: 8 KB if the code and `data` fit, else 16 KB; more than 16 KB is an error that says what the board holds and names the package's boards with banks (`magicdesk`). A program that the board would hold, but for one piece that fits in no part of a ROM divided by fixed data, gets an error of its own: make that piece smaller, or move the fixed data (decision 2026-12-27, question 267). There is no size option. Variables go in RAM, `$0800–$7FFF`; ROM holds no variables, so initial values are copied from ROM by the startup code. A `program` line is an error, as on the NES: the board gives the code area. A variable at a fixed address in the ROM's range is an error, since the CPU reads the ROM there (writes go to the RAM under it).
  - **`standard` copies itself to RAM at startup** (decision 2026-12-27; roadmap "Cartridges 1 follow-up"). The CPU sees the cartridge's ROM only while the KERNAL is on (bits 0 and 1 of `$01` both set), but a write to a ROM address goes to the RAM under it. So the startup code reads each byte of the ROM and writes it back to the same address, before the compiler's part. When `c64.kernal_off()` takes the ROM away, the CPU goes on in the copy, so `kernal_off`, `set_irq` and what needs them work as in a `.prg`. It copies 16 KB at both sizes, since the startup file does not know the image's size (BASIC's ROM is then copied above an 8 KB image, which does no harm). It costs 22 bytes and 262,720 cycles (0.27 seconds) at power-on, always, and no RAM that a program could use: variables cannot go under the ROM.
  - **A store to `$8000–$BFFF` changes the copy** (decision 2026-12-27, question 267), which the program runs from while the KERNAL is off. A variable at an address in the ROM is an error (above), and `scroll` declares its two screens as such variables, so its default ones (`$8000`, `$8400`) are that error on a cartridge: give it others, in RAM. A store through a pointer is not checked; it is the program's responsibility, and the guide explains the risk.
  - **The VIC-II does not see cartridge ROM**, so graphics (sprites, character sets, screens) must be in RAM. The copy is RAM: with VIC bank 2 selected, `data` at an address in `$8000–$BFFF` shows from it and needs no other RAM, except at `$9000–$9FFF`, where the VIC-II sees the character ROM (checked in VICE, 2026-12-27). `data` placed at a RAM address (`data ship @ $2000 = ...`) is in the image, and the startup code copies it there, as the Apple II's startup code moves areas; the report counts the copying code. `data` with no address stays in ROM.
  - **`magicdesk`** has no fixed bank, so the resident program runs from RAM: it and its variables use the `.prg`'s layout (8.4's `program` lines included) up to `$7FFF`. Bank 0 holds the startup code and the start of the resident program's image, which continues in the banks above the highest module bank; the startup code copies it into place. Modules are placed with `import m @ area[n]` in a `$8000..=$9FFF bank name` area, from bank 1; bank 0 is an error that says it holds the startup code. The first 9 bytes of every bank are the compiler's (the two vectors and `CBM80`), so that the RESTORE key behaves the same whichever bank is selected; a module may use `$8009–$9FFF`. The size follows from the highest bank used, rounded up to a power of two, at most 128 banks (1 MB). A reset selects bank 0. `magicdesk.select(n)` is one write, so an interrupt cannot split it; the rest is 14.1's model (a vector may not point into the bank area, as on the NES). Decisions 2026-12-27, "`magicdesk`'s open points":
    - **Size:** VICE 3.9 runs type 19 images of 16, 32, 64 and 128 banks (tested 2026-12-27). The original boards hold 16 banks (128 KB); more needs a newer board or a flash cartridge. No warning; the guide says it.
    - **Banks with the KERNAL off:** the CPU sees a bank only while the KERNAL is on. `magicdesk.rom_on()` writes `$37` to `$01` and `magicdesk.rom_off()` writes `$35` (`inline asm fn`s, 5 cycles each, changing A), for a program that has called `c64.kernal_off()`. For interrupts to go on in both states, the program installs one `interrupt fn` twice, with `c64.set_irq` and `c64.set_kernal_irq`; the second path starts it 50 cycles later (measured in VICE, 2026-12-27). `c64.stable()` works only with the KERNAL off, since it changes `$FFFE`. `scroll.start()` and `sprites.start()` install their handler for the KERNAL-off state only: a raster interrupt after `rom_on()` would reach the KERNAL's handler, which does not acknowledge it, and the program would hang. A program that reads banks while they run uses its own handler, installed both ways, or holds interrupts off during the read.
    - **A handler may select a bank,** and then puts back the program's bank from a variable of the program's own, and `$01`: `$DE00` cannot be read, and `select` keeps no copy.
    - **As built** (decision 2026-12-27, question 269; the same on `atarimax` unless said):
      - The copier runs at `$0100`, the bottom of the stack's page, with 9 bytes of zero page (`$02` up; `$80` up on the Atari), before the program has any variable. It takes about 16 cycles a byte, half a second for 30 KB. Code or `data` that would be copied below `$0200` is an error.
      - The resident program's own `data` at an address in the bank window is an error. A program that wants `data` in the RAM there copies it itself.
      - An `interrupt fn` in a bank is an error where its address is used (`addr()`, `#f.lo`, a table), since these machines' vectors are set at run time. A plain `fn` installed as a fast handler (`c64.set_kernal_irq_fast`, `atari.set_vbi_fast`) is not found: keeping it out of a bank is the program's responsibility.
      - `select`, `rom_on` and `rom_off` are `inline asm fn`s, so they have no address. `select` changes no register.
      - An image is a power of two of banks from 1 (8 KB, no modules) on `magicdesk`, and always 128 on `atarimax`.
      - `grousy run` does not model `$01` hiding a bank: it would need a board's data for what hides one.
    - **RAM under the bank area:** a variable with an address there (`@ $8000`) is allowed, and the compiler places none there by itself. Writes always reach the RAM, the VIC-II always sees it (but at `$9000–$9FFF`), and the CPU reads it only with the KERNAL off; with it on, a read gives the bank's bytes. Not checked, as the selected bank is not. `scroll`'s default screens therefore work with the KERNAL off.
    - **`select(n)` with n above 127** switches the cartridge off (bit 7 of `$DE00`). Not checked; its comment says so.
  - A cartridge program needs `main` (12.3). Overlays (8.5) are an error in a cartridge build (not planned yet). `io` works: the disk drive has its own DOS.
  - **`grousy run`** maps the ROM (and the bank selected through `$DE00`) and has stand-ins for IOINIT, RESTOR and CINT. Real checks: `x64sc -cartcrt game.crt`.
  - **`ultimax`** (decision 2026-12-27; built 2026-12-27) is a third board, `.crt` type 0 with EXROM 1 and GAME 0: 8 KB of ROM at `$E000–$FFFF` in place of the KERNAL, or 16 KB with `$8000–$9FFF` too. The CPU's vectors are fixed in ROM, the startup code sets up the machine without the KERNAL, and RAM is `$0000–$0FFF` only. The VIC-II sees `$F000–$FFFF` at `$3000–$3FFF`, so character sets and sprites may stay in ROM. Calls to the KERNAL are errors. The rest (decisions 2026-12-27, "The `ultimax` board's open points" and "Question 268"):
    - **The VIC-II's address** of `data` in ROM is its address `& $3FFF`, a constant: with `const SHIP = $F000`, the sprite pointer is `(SHIP & $3FFF) / 64`. The library adds nothing for it.
    - **Memory:** the board's `zeropage`, an optional field of a board that replaces the platform's, is `$02–$FF`. Variables go in `$0800–$0FFF` and `$0200–$03FF`; the screen is at `$0400`. `data` placed on the screen needs a `reserved` range in the build's map.
    - **Memory that is not there:** in this mode nothing answers at `$1000–$7FFF` and `$A000–$CFFF`, nor at `$8000–$9FFF` with an 8 KB image. The C64's RAM chips are not reached there, writes included, and `$01` does not change that. The compiler does not check a variable placed there with `@`, `data` in a `reserved` range there, or a pointer, and `grousy run` does not show the mistake. The guide lists it with the board's other limits.
    - **Startup:** the board's file sets up the VIC-II, the CIAs, the SID and the CPU port. It leaves `vic.memory` at `$1C` (the screen at `$0400`, the character set at `$F000`), the screen filled with `$20`, light blue on blue, interrupts off and no CIA timer running. It clears the variables, not all of RAM, so a `noinit` variable is kept over a reset.
    - **The KERNAL's routines:** calling a routine whose address is in the cartridge's ROM, or taking its address with `addr()`, is an error (E1024) at the program's own function, on every board: on `standard`, a BASIC routine under a 16 KB image. A routine that the program places there as `data` is allowed, and a `jsr` to a bare number in assembly is not checked. Importing `io` is an error in the program's own modules; the library's own imports do not count.
    - **Interrupts:** the program sets its vectors as on the NES, `data irq_vector: u16 @ $FFFE = addr(frame)`; the board's `ignore` fills one that no `data` sets. `c64` declares the two vectors it writes, `$FFFA` and `$FFFE`, as private variables, so `kernal_off`, `set_irq`, `set_nmi`, `stable` and what calls them (`sprites.start`, `scroll.start`) are the error for a variable in the cartridge's ROM, (E1013, reported at the program's own function with the way to the library's variable, on every board), whose fix for a CPU vector is that `data` line. `sprites.raster()` and `scroll.top()` are called from the program's own handler (6.3). `set_kernal_irq` compiles and does nothing, since no KERNAL reads `$0314`; its comment says so.
    - **Images** are 8 or 16 KB, never 4.
  - Not planned yet: EasyFlash (64 banks of 16 KB, a boot in Ultimax mode, saving to its flash), with saving on other flash cartridges (roadmap, Not scheduled). Older boards, such as Ocean's, are not planned.

**Atari 8-bit (M25)**

- CPU: `nmos6502`. Output: `.xex`, a series of load segments, one per used area, so gaps between areas are not padded as in a `.prg`; a last segment sets the run address (`RUNAD`, `$02E0`) to the startup code.
- Code start: `$2000`, above DOS 2.5 and most other DOSes. Variables: RAM after the program up to `$BC1F`, below the display list and screen the OS sets up for its 40-column text screen (`RAMTOP` `$C0`). A program with its own display list and screen elsewhere takes that space back in its build's map.
- Free zero page: `$80–$FF`. BASIC is out, and the OS's floating-point routines (`$D4–$FF`) are never called: Grousy's floats are a library (10.1).
- Startup: zero globals, copy initialized data, call `main`. When `main` returns, the program stops in an endless loop, as on the C64; `atari.exit()` returns to DOS.
- Default encoding: `atascii`; `atari_screen` gives the screen's internal codes (2.1).
- `grousy run` has stand-ins for CIO's screen output (put a byte and print text to the screen editor), as it has for the C64's KERNAL, so library and benchmark tests run in the built-in emulator, and (M25 follow-up) for CIO's open, read and close of the build's own overlay files, served by the overlay's file name in capitals after the device (`"D1:LEVEL1.XEX"`); any other name fails as a missing file, and opening a file for writing stops the run. Display lists and DLIs are checked in Altirra. The stand-in's screen is the OS's on a 48 KB machine: at `$BC40`, with a left margin of 2, so a line holds 38 characters; a line that fills them moves the cursor to the next line, so an end-of-line right after it leaves a blank line. The screen editor's logical lines (3 screen lines each) and the cursor's inverse cell are not modelled.
- `platforms/atari`: the `atari` module (10.1): register structs for ANTIC, GTIA, POKEY and PIA, the OS's shadow registers and vectors, `set_dli`, `set_vbi`, `set_vbi_immediate`, `exit`, display lists built by `const fn`s, and screen text (`put`, `print`, `cursor`), as `c64` has it. Files are in the Atari's `io` (10.1).

- One target, `--target atari`, for every Atari 8-bit with at least 48 KB: the 800, a 400 expanded to 48 KB, and every XL/XE model, with the 800's OS (revision A or B) or the XL/XE OS. A 64 KB XL/XE gives a program no more usable RAM than a 48 KB 800, since its extra 16 KB lies under the OS ROM, and Grousy programs keep the OS.
- The library calls only the OS's documented entry points and vectors (CIO at `$E456`, `SETVBV` at `$E45C`, `XITVBV` at `$E462`, the vectors in page 2), the same on every model; never the XL OS's internal routines, which moved between versions.
- The platform's library never writes PORTB (`$D301`): on the 400/800 it reads joystick ports 3 and 4, on the XL/XE it switches BASIC, the OS ROM and the 130XE's banks. Anything that needs it is an XL/XE-only module.
- The startup code does not switch BASIC off. On the 400/800 BASIC is a cartridge left out; on an XL/XE the user (or the loader: DOS, Altirra) boots without it.
- Volatile areas (4): memory the OS's interrupts change or read, and the chips.

  | Range | What changes or reads it |
  |---|---|
  | `$12–$14` | `RTCLOK`, the frame clock |
  | `$4D–$4F` | `ATRACT`, `DRKMSK`, `COLRSH`: attract mode |
  | `$0200–$02FF` | OS vectors, frame-interrupt timers, shadow registers (written by the program, copied to the chips each frame), joystick, paddle and trigger copies, keyboard (`CH`, `SRTIMR`) |
  | `$D000–$D7FF` | GTIA, POKEY, PIA, ANTIC, cartridge control (`$D500`) |

  The rest of the OS's zero page (`$00–$7F`) and page 3 (I/O control blocks) are ordinary memory: the OS changes them only inside a call, and a call to a routine at a fixed address makes the optimizer forget what it holds (4).
- **Interrupts need no language change** (6.3). A display-list interrupt is a plain `interrupt fn`: the OS's NMI code jumps through `VDSLST` with only the CPU's push. `atari.set_dli(handler)` writes `VDSLST` while DLIs are off, then sets `NMIEN` to `$C0`. For the vertical blank the OS pushes A, X and Y before jumping through its vector, so, as with the C64's `set_kernal_irq`, a library stub pulls them and jumps to the `interrupt fn`, whose `rti` then does what `jmp XITVBV` would. `atari.set_vbi(handler)` sets the deferred vector (`VVBLKD`) through `SETVBV`, after the OS's frame work (shadow registers, clock, attract); `atari.set_vbi_immediate(handler)` sets the immediate vector (`VVBLKI`), and the OS's frame work then does not run, so shadow registers are no longer copied to the chips. From V2 fixes 2 (decision 2026-12-23), `atari.set_vbi_fast` and `atari.set_vbi_immediate_fast` install a plain `fn` with no stub, which ends with `atari.vbi_end()` or, to continue into the OS, `atari.vbi_next()`; before it, a handler that continues is written in assembly.
- Machines with 16 KB (an unexpanded 400, the 600XL) are reached through the build's map (8.4), e.g. `"program": [ "$2000..=$3BFF" ]`; there is no separate target.
- Not in M25: the 130XE's extra 64 KB (four 16 KB banks at `$4000–$7FFF`, selected through PORTB), which follows the bank model of 14.1 (roadmap, Not scheduled).
- **Cartridges** (decision 2026-12-13; roadmap "Cartridges 1" and "Cartridges 2"). A build's `cartridge` (8.4) builds a `.car` image (a 16-byte header: `CART`, the type and the checksum of the data, as 32-bit big-endian numbers; then the ROM, banks in order) instead of the `.xex`. A left cartridge, on every model:

  | Board | ROM | Resident program | Selecting a bank | `.car` type |
  |---|---|---|---|---|
  | `standard` | 8 KB at `$A000–$BFFF`, or 16 KB at `$8000–$BFFF` | runs from ROM | none | 1 (8 KB) or 2 (16 KB) |
  | `atarimax` | a `$A000–$BFFF` bank area of 8 KB banks, 128 (the 1 MB AtariMax flash cartridge) | runs from RAM, copied by the startup code | `atarimax.select(n)`, an access to `$D500 + n` | the 1 MB AtariMax type that selects bank 0 at power-on, as Altirra numbers it |

  - **Header** (`$BFFA–$BFFF`): the start address, `$00` (a cartridge is present), the option byte `$04` (start the cartridge; boot no disk), and the init address, which points to an `rts`. The OS sets itself up, screen editor included, and calls init, then jumps to the start address, so the rest of the startup is the `.xex`'s: zero globals, copy initialized data and `data` placed in RAM, call `main`; an endless loop when `main` returns.
  - **`standard`** runs its code from ROM. Its size follows from the program: 8 KB if the code and `data` fit, else 16 KB; more is an error, as on the C64. Variables go in RAM from `$0700` (no DOS is loaded) up to below the OS's screen, which moves down with the cartridge: `$9C1F` with 8 KB, `$7C1F` with 16 KB. A `program` line and a variable at a fixed address in the ROM's range are errors, as on the C64. ANTIC and GTIA read ROM, so display lists, character sets and player-missile data may stay in ROM (with their alignment rules); `data` placed at a RAM address is copied there by the startup code, as on the C64. `data` at an address in `$8000–$9FFF` counts as ROM and makes the image 16 KB. A 16 KB image has a `$FF` at `$9FFC`, so that a 400 or 800 sees no cartridge in the right slot; one table or function is then at most 8,189 bytes, and a program's own `data` on that address is an error (decision 2026-12-27).
  - **`atarimax`** has no fixed bank, so the resident program runs from RAM, `$0700–$9C1F` with its variables (`program` lines allowed). Bank 0 holds the startup code and the start of the image, which continues in the banks above the highest module bank. Modules are placed with `import m @ area[n]` in a `$A000..=$BFFF bank name` area, from bank 1; bank 0 is an error. The OS reads the header in whichever bank is selected when RESET is pressed (a warm start calls init and start again), so the last 16 bytes of every bank are the compiler's, as on `mmc1`: a stub that selects bank 0 and jumps to the startup code, an `rts` for init, and the header; RESET restarts the program. A module may use `$A000–$BFEF`; `data` on the stub is an error that names it. The image is always 128 banks (1 MB, the cartridge's size). `atarimax.select(n)` is one access, so an interrupt cannot split it. A variable with an address in the bank area is allowed, as on `magicdesk` (decision 2026-12-27), but it is of little use here (checked in Altirra on the 800 and the 800XL, with AltirraOS; decision 2026-12-27, question 269): while the cartridge is on, a read gives the bank's byte and a store does not reach the RAM, unlike on the C64. An access to `$D580–$D5FF` switches the cartridge off, and then the RAM can be read and written, on an XL or XE only with BASIC's ROM off too (bit 1 of PORTB); `atarimax.select(n)` switches it on again. The library has no function for this. Not tried: a real XL OS, which may check that the cartridge is still there (`TRIG3`).
  - **No DOS.** The cartridge boots no disk, so there is no `D:` device: importing the Atari's `io` in a cartridge build is an error that says so. A `dos` option that boots a disk first may come later. `atari.exit()` jumps through `DOSVEC`, which without DOS is the OS's own handler (the memo pad on the 400/800, self-test on the XL/XE).
  - A cartridge program needs `main` (12.3); overlays are an error in a cartridge build.
  - **`grousy run`** maps the ROM and the bank selected through `$D500–$D57F`, and starts at the start address. Real checks: Altirra opens a `.car` file, on an 800 with 48 KB and on an 800XL.
  - Not planned yet: the XEGS's bank-switched cartridges, SIC!, and saving to AtariMax flash (roadmap, Not scheduled).

**Apple II (M26)** (decision 2026-11-13)

- One target, `--target apple2`, for every Apple II with 64 KB under ProDOS 8: a II+ with a language card, the IIe, IIc and IIgs. CPU: `nmos6502`; the 65C02 of the enhanced IIe and the IIc runs it.
- Output: a ProDOS system file (`.system`; type `$FF`, loaded and started at `$2000`). It holds one block: the program's areas in order, with no gaps. When the build's map places areas elsewhere (`$0800–$1FFF`, or above the hi-res pages), the startup code first copies each area from the file to its place, as it copies initialized data, so the file is not padded over the hi-res pages. The compiler gives an error when the loaded block would go past `$BEFF`.
- Code start: `$2000`. Variables: RAM after the program up to `$BEFF`; page `$BF` is ProDOS's global page. The default layout covers hi-res page 1 (`$2000–$3FFF`), so a program that uses hi-res graphics gives its build a map (the guide shows one).
- Free zero page: `$50–$FF`, then `$00–$1F`, filled in that order (8.4), so a program meets the gap only after 176 bytes. The program never returns to BASIC, so Applesoft's bytes are free. Not free: `$20–$39` (the monitor's text window, cursor and I/O hooks, used by COUT), `$3A–$3F` (ProDOS's disk drivers, not restored), `$40–$4E` (the MLI, restored after each call) and `$4E–$4F` (KEYIN's random seed). AppleWin showed `$00–$1F` kept through COUT, HOME, scrolling and MLI calls on the IIe and the II+.
- The file starts with the run of bytes that holds the start address (ProDOS starts at the file's first byte; a run that holds it further in is split there), then the other runs by address. The startup code's copying loops cost 16 bytes per moved run, 2 for Y, 16 for each loop a count needs (whole pages, the rest) and 3 for a jmp; nothing in the default layout. A copy that would overwrite the copying code, or a run not yet copied, is an error. If the copies have not settled after 4 assemblies (the code's size changes the counts), both loops are emitted with a run-time test of each count.
- Startup: move the areas into place (this runs from the file at `$2000`, before anything else is in place); set up 40-column text, page 1, full window, with the ROM's input and output hooks (when CSWH, `$37`, is `$C3`, the 80-column firmware is on and `$95` is printed through COUT first, which turns it off); point the reset vector (`$3F2`, with its power-up byte) at a routine that closes files and quits (`apple2.exit`), or, in a build with the variant `reset_restarts`, make the power-up byte invalid, so that reset starts the machine again and the routine is linked only when the program uses it; then zero globals, copy initialized data and call `main`. When `main` returns, the program stops in an endless loop, as on the other targets; `apple2.exit()` closes all files, invalidates the power-up byte and makes the MLI's QUIT call. The two variants are the group `reset`: `reset_quits`, the default, and `reset_restarts` (decision 2026-12-24, question 257), for a program that never quits and has no file open when reset is pressed. What the program names or imports does not change what reset does. The startup code leaves ProDOS's system bit map as it is, and so does `io` (10.1). The startup code does not touch the prefix (decision 2026-12-15, "the program sets the Apple II's prefix"; built in P1, until then the startup code sets it when the program imports `io`, decision 2026-11-13, question 150). A program calls `io.set_prefix()` (10.1) for that.
- Default encoding: `apple2` (2.1).
- Volatile areas (4): `$C000–$CFFF`, the soft switches, I/O and slot ROMs, where a read alone can have an effect. Nothing else changes outside a call: the Apple II has no interrupt source of its own, and the cursor, the screen holes and the global page change only inside ROM or MLI calls, which make the optimizer forget what it holds (4).
- Soft switches need no language change: nearly all of them also respond to a write, so the library wraps them as functions (`apple2.show_hires()`, `apple2.show_page2()`, the keyboard strobe, the speaker), written in assembly where a read is needed.
- `grousy run` has stand-ins for COUT (`$FDED`), HOME (`$FC58`), the routines the startup code calls (SETNORM, INIT, SETVID, SETKBD) and the MLI's CLOSE and QUIT calls, and (M26 follow-up) the MLI's file calls for reading the build's own overlay files, served by the overlay's file name in capitals (`LEVEL1.BIN`) as on the Atari; a call to another ROM routine (RDKEY, BELL, WAIT, PRBYTE) stops the run. The screen is 40×24 text at `$0400` in the Apple II's row order, so library and benchmark tests run in the built-in emulator. Graphics are checked in AppleWin.
- `platforms/apple2`: the `apple2` module (10.1): ROM and MLI entry points as routines at a fixed address (6.6); screen text with a row address table (`put` is COUT itself, `keeps A, Y`, as `c64.chrout`), and `inverse()`, `flashing()` and `normal()`, which set INVFLG; hi-res graphics on `draw_page`; the keyboard and the speaker; the soft switches as `show_*` functions, so none reads like the `text` module; `exit()`, a routine of its own rather than a jump through the reset vector, so it works after a program changes the vector. Not in M26: interrupt helpers (an interrupt needs a card; under ProDOS it is installed through the MLI's `ALLOC_INTERRUPT`) and waiting for the vertical blank, which differs between the IIe, IIc and IIgs. Files are the Apple II's `io`, through the MLI (M26 follow-up).
- Overlays and binaries (8.5) are `.bin` files: the bytes from the area's lowest to its highest address, gaps as zeros, no header (a binary's interface module names `counter.bin`). On the disk they are BIN files (type `$06`) with the load address as their aux type, ProDOS's own convention, so BASIC.SYSTEM's BLOAD loads them too; `io.load_bin` reads the address from there (10.1). The disk script gives each file its type and aux type.
- Disk images are not made by the compiler: a test script puts the `.system` file on a ProDOS 2.4.3 boot image with CiderPress II's `cp2`, and AppleWin boots it.

**NES (M27)** (decisions 2026-11-14)

- CPU: `ricoh2a03`. Every NES program is a cartridge image, so its build names the board (8.4).
- **Memory map** (decision 2026-11-14):

  | Area | Range | Notes |
  |---|---|---|
  | Free zero page | `$00–$FF` | all of it: there is no OS |
  | Stack | `$0100–$01FF` | return addresses (8.3) |
  | Variables | `$0200–$07FF`; on `mmc1` also `$6000–$7FFF` | 2 KB RAM less zero page and stack; the board's 8 KB RAM |
  | Volatile | `$2000–$401F` | PPU, APU, controller and OAM DMA registers |
  | Code and `data` | `$8000–$FFFF` on `nrom`; `$C000–$FFFF`, the fixed bank, on `uxrom` and `mmc1` | ROM; the board's per-bank file fills the last 16 bytes of every `mmc1` bank (below) |

  ROM holds no variables: a global with an initial value keeps the value in ROM, and the startup code copies it to RAM, as initialized data is copied on the other targets.
- **Startup** (the `nes` package's startup file, whose `reset` the reset vector points to): `sei`, `cld`, stack pointer `$FF`, PPU NMI and rendering off (`$2000` and `$2001`: after a reset, unlike a power-on, rendering may be on and the RAM clearing would show), APU frame IRQ and DMC IRQ off; on `uxrom`, select bank 0 (`mmc1`'s setup is below); wait for two vblanks (the PPU ignores writes for about two frames after power-on), clearing RAM `$0000–$07FF` between them; copy initial values; call `main`. When `main` returns, the program stops in an endless loop; the NMI handler keeps running. `data` at `$FFFC` is an error that says the startup owns reset and the program starts in `main`. A NES program without `main` is an error (12.3).
- **Output:** a `.nes` file: a 16-byte iNES 1.0 header (mapper number, PRG size in 16 KB units, CHR size in 8 KB units, 0 for CHR RAM, the mirroring bit), then PRG ROM (banks in order, the fixed bank last), then CHR ROM. One build, one file; banks make no files of their own. Unused PRG bytes are `$FF`, the value of erased ROM: unused banks, and gaps inside NROM's ROM and inside banks (the zeros of 8.4 are for program files that are loaded). On `mmc1` the last 16 bytes of every bank, unused banks included, are the board's per-bank file (below).
- **The build's map:** `reserved` and `regions` ranges take their range out of ROM or RAM as on other targets. A `program` range is an error: the board gives the code areas (ROM) and the variables are in RAM, so the line would have no meaning (decision 2026-11-14).
- Default encoding: none (2.1); a NES program declares one.
- **`platforms/nes`** (decision 2026-11-14): the `nes`, `uxrom` and `mmc1` modules (10.1): register structs for the PPU and APU with bit constants, OAM DMA and the controller ports, a sprite buffer `@ align(256)`, the frame loop through `nes.vblank()`, which the program calls from its own NMI handler, PPU memory writes (also to load CHR RAM on `uxrom` and `mmc1`), and the controllers. Not in M27: sound, text helpers, and the DMC's interference with controller reads.
- **`grousy run`** models PPU memory, not pixels: writes through `$2006`/`$2007` go to a 16 KB PPU memory and OAM DMA to a 256-byte OAM, which tests check and `grousy run` dumps (a nametable as text, as the C64 screen). `$2002`'s vblank flag is set at the start of each frame and cleared by a read or at the end of vblank, 2,273 cycles later, as on the NES; with bit 7 of `$2000` set an NMI fires every 29,781 cycles (one NTSC frame), and setting that bit while the flag is set raises an NMI at once. `$2006` takes the high byte, then the low byte, and changes the address on the second write. A `brk` runs the program's IRQ handler when the program sets the IRQ vector, and otherwise stops the run (on the C64, Atari and Apple II, run without their ROMs, `brk` always stops it). The controllers read as no buttons, or as a test scripts them per frame. Writes to the UxROM latch switch the bank seen at `$8000`. For MMC1 the shift register, the PRG modes, the mirroring and the RAM with its enable bits are modelled. Not modelled: CHR banks, rendering, sprite 0 hits, sprite overflow, sound, other timing within a frame; graphics are checked in Mesen.
- **Boards** (`nrom` and `uxrom` in M27, `mmc1` in the MMC1 milestone):

  | Board | Options | PRG ROM | CHR | Selecting a bank |
  |---|---|---|---|---|
  | `nrom` (mapper 0) | `vertical` or `horizontal` (mirroring) | 16 or 32 KB, no banks | 8 KB ROM, declared as a `chr` area | none |
  | `uxrom` (mapper 2) | `vertical` or `horizontal` | `$8000–$BFFF` bank area of 16 KB banks; the last bank is fixed at `$C000–$FFFF` and holds the resident program | 8 KB RAM | `uxrom` |
  | `mmc1` (mapper 1, SNROM-like) | `vertical` or `horizontal` | as `uxrom`, plus 8 KB of PRG RAM at `$6000–$7FFF` for variables | 8 KB RAM | `mmc1` |

  - **NROM's size follows from the program:** a program that fits in 16 KB is NROM-128, its 16 KB visible twice, at `$8000` and `$C000`; a larger one is NROM-256. There is no size option.
  - **UxROM's size follows from the highest bank number used**, with the fixed bank, rounded up to a power of two: up to 8 banks (128 KB, UNROM) or 16 (256 KB, UOROM). More than 16 is an error.
  - **UxROM's bus conflicts:** the board's latch sees the ROM's byte at the written address as well as the CPU's, so `uxrom.select(n)` writes `n` into a 16-byte table of the values 0-15 in the fixed bank.
  - **The mirroring option is required on every board.** On `nrom` and `uxrom` the board's wiring fixes the mirroring; on `mmc1` the startup sets it.
  - **`mmc1`** (decisions 2026-11-22, 2026-11-30) is for a program whose variables do not fit in the NES's 2 KB. It has UxROM's layout and map, and its size follows from the highest bank used, with the fixed bank, at most 16 banks (256 KB). There is no battery. The output is iNES 1.0, mapper 1. Not planned yet: CHR banks, mirroring set at run time, saves.
    - **Variables in two memories.** Both memories cost the same cycles. Outside zero page, if all the variables fit in `$0200–$07FF`, they go there. Otherwise all the functions' frames go there as one unit, or in `$6000–$7FFF` if that unit does not fit; then each global, in order, goes in `$0200–$07FF` if it still fits, and in `$6000–$7FFF` if not. No variable is split, and each memory takes one block, in its first part with room. "Fits" counts alignment and the placing of arrays so that reads through an index register do not cross a page, so such arrays may use `$6000–$7FFF` although they would fit in `$0200–$07FF` one after another. If the layout with that placing does not fit in the two memories, or meets a fixed-address variable, it is made again without the placing, for all variables. Taking the globals in order can fail where another split would fit; a fixed address or a `region` (8.4) puts a variable where the program wants it.
    - **The end of every bank.** MMC1's state at power-on is not known, so any bank may be at `$C000` at reset. The last 16 bytes of every bank, unused banks included, are the board's per-bank file: a 10-byte stub (`$FFF0–$FFF9` in the fixed bank: `sei`, `ldx #$FF`, `stx $8000`, a `jmp` to the startup code, and an `rti`), then the three vectors. Reset points to the stub in every bank. The program's NMI and IRQ vectors are in the fixed bank only; in the others both point to the stub's `rti`. So a module may use `$8000–$BFEF` (16,368 bytes) of its bank. The `banks` range is still `$8000..=$BFFF`, the board's window; the report, and errors about a module's place or size, give the smaller area. `data` on the stub is an error that names it.
    - **Startup.** The stub's write resets the shift register and fixes the last bank at `$C000`. The startup code then sets PRG mode 3 (the last bank fixed), 8 KB CHR, the mirroring, CHR bank 0, and PRG bank 0 with the RAM on. The rest is the NES startup above, which also clears `$6000–$7FFF`.
    - **Selecting a bank** is `mmc1.select(n)`, five writes to the shift register. An interrupt that selects a bank between the writes would break the switch, so a handler that reaches `select` is an error, "Select banks in main only". The handlers are 8.1's interrupt roots (also an `interrupt fn` of the main file that nothing installs) and an `asm fn` that a vector names. The calls followed include those through inline functions, parts (6.3), interfaces (8.5), and `jsr` and `jmp` in assembly. The error is at the handler's declaration and names the calls (`frame -> tick -> mmc1.select`). For a vector that names `mmc1.select` itself, it is at the vector's `data` line and names the vector (decision 2026-12-01; roadmap "NES messages"): "The vector 'irq_vector' names 'mmc1.select', and an interrupt between the five writes of a bank switch in main would break the switch. Select banks in main only". **The check does not follow calls through an address** (6.5): keeping `select` out of such calls in a handler is the program's responsibility.
- **Tile data (CHR)** (decision 2026-11-14). On `nrom`, the build declares the CHR ROM in its map, with a name of its choice, and the program places `data` there:
  ```jsonc
  "cartridge": { "board": "nrom", "options": [ "vertical" ] },
  "memory":    { "chr": { "tiles": "$0000..=$1FFF" } }
  ```
  ```
  data bg   @ tiles         = include_bytes("bg.chr")    // in order, from the start
  data font @ tiles + $1000 = include_bytes("font.chr")  // 4 KB after the start
  ```
  - The range is in the PPU's addresses, so it does not take CPU memory. `nrom` allows `$0000..=$1FFF` or part of it; at most one `chr` area. The bytes go in the image's CHR ROM; bytes no `data` covers are zero. Without a `chr` area the CHR ROM is all zeros.
  - `@ name` places `data` in order from the area's start, `@ name + offset` at that offset from it, as in any region (4). With the range starting at `$0000`, the offset is also the PPU address.
  - Any `data` initializer works: lists, `[expr for i in range]`, `const fn` results, `include_bytes`. A tile is 16 bytes (bitplane 0, then bitplane 1).
  - Only `data` may be placed there: no code, no `var`. The CPU cannot read it, so code may use only `addr(x)` (its PPU address, a `u16`) and `len(x)`; `x[i]` or a pointer to it is an error.
  - Errors: data past the area, overlapping data, an address outside the area.
  - On `uxrom` and `mmc1` the tiles are in CHR RAM, empty at power-on: they are ordinary `data` in PRG ROM, which the program copies to the PPU (a library routine, 10.1). A `chr` area is an error there that says so.
- **Interrupt vectors** (decision 2026-11-14). The 6502 takes the NMI, reset and IRQ handlers' addresses from `$FFFA`, `$FFFC` and `$FFFE`. On the NES these are the cartridge's own ROM (on `uxrom` and `mmc1`, its fixed bank), so the program sets them when the image is built, with `data`; there is no run-time installation:
  ```
  interrupt fn frame() { ... }
  data nmi_vector: u16 @ $FFFA = addr(frame)
  ```
  - NMI (`$FFFA`, raised by the PPU at the start of vblank when bit 7 of `$2000` is set) and IRQ (`$FFFE`, also `brk`; the APU's frame counter and DMC on these boards) are set by the program. Each must be `addr()` of an `interrupt fn` or an `asm fn` (which ends with `rti` itself); a plain `fn`, which ends with `rts`, is an error. A vector the program does not set points to the board's default function, an `rti` in the fixed area.
  - A vector may not point into a bank area: an interrupt can come with any bank selected. The error names the function and its bank, and says to call it from a resident handler through an interface, or to import its module without `@ area[n]`. Different code per bank is an interface routine (8.5) each bank's module implements, called from the resident handler; the handler can then check that a bank with an implementation is selected (decision 2026-11-14):
    ```
    import level1 @ levels[0] implements level_api
    import level2 @ levels[1] implements level_api

    interrupt fn frame() {
        nes.vblank()
        level_api.on_frame()         // jsr $8000: the selected bank's version
    }
    ```
  - Reset (`$FFFC`) belongs to the startup: the startup file's `data` points it to `reset` (on `mmc1`, the per-bank file's to the stub), and the program's `data` there is an error. A handler that changes at run time is the program's own: a fixed handler that jumps through a RAM variable.

**After the first release:** the Commander X16 (`wdc65c02`), then the Commodore 128 in native mode (`.prg` at `$1C01`); roadmap M29 and M30. These and every later platform are packages that the user installs (`grousy platform install`, 13), not built in; the four platforms of the first release stay built in (decision 2026-12-21).

### 12.3 Programs without `main`

A main file with no `fn main()` and an `export` line builds a binary that another program loads and calls, such as a music player or a disk loader. It may be called by a Grousy program or by code written any other way.

```jsonc
"player": { "target": "c64", "main": "player.grousy",
            "memory": { "program": [ "$C000..=$CFFF" ], "zeropage": [ "$FB..=$FE" ] } }
```
```
export init, play, stop
```

- **Jump table.** The binary starts with a jump table at the beginning of its first `program` area: entry 0 is `jmp setup`, the compiler's startup code without the call to `main` (zero globals, copy initial values, `rts`); then one `jmp` per exported function in the order listed. The order is the binary's interface, so changing it is a visible change in the source. The host calls `setup` once, before any other entry. It calls every entry, `setup` included, with decimal mode off (decision 2026-12-24, question 262); the same holds for a plug-in's entries (below).
- **Exported functions** are functions of the main file with register parameters only (as for `addr(f)`, 6.5), since the caller cannot write their frames. Return values follow 6.1.
- **One root.** `setup` and the exports count as one root (8.1): their frames may share memory, and they may share private variables. The host must call one entry at a time, never an entry from an interrupt while another entry is running. The compiler cannot check this; the developer guide documents it. An `interrupt fn` in the binary is a separate root as usual.
- **Output:** a `.prg` loading at the start of the first `program` area, with no BASIC line.
- **Interface module.** The compiler also writes `name_api.grousy` next to the main file (for `player.grousy`, `player_api.grousy`), even when the build's other files go to its build folder (12.4). It declares each entry as a routine at a fixed address (6.6) with a `keeps` list taken from the code, and constants for every range the binary uses: `CODE_FIRST`/`CODE_LAST` (the whole program file, gaps included), `VARS_FIRST`/`VARS_LAST`, `<REGION>_FIRST`/`_LAST`, and `ZP_FIRST`/`ZP_LAST` (one range from the lowest to the highest zero-page byte used). Ranges inside the file's span are not repeated. `setup` cannot be an export's name. A Grousy host imports it and names those constants in its build's map as `reserved` ranges (8.4), and leaves the binary's zero-page bytes out of its `zeropage` ranges. The binary and its host are usually two builds of one project (12.4).
- **Not on the NES** (decision 2026-11-30). These binaries are for targets that load separately built files from disk or tape. A NES program is one cartridge image that starts in `main`, with nothing to load a binary from, so a main file with `export` and no `main` is an error on every board, at the `export` line. The error says to add `main`, and what else the `export` line needs (decision 2026-12-01): for functions without an address, remove the line or give its table an address; for functions with one, nothing else; for a module, remove the line, since a program with `main` cannot export a module. With neither `main` nor `export`, the error on the NES suggests only `main`. `export f, g @ addr` in a program with `main` (below) is allowed on the NES, with the address in ROM; without an address, the error for functions suggests one in ROM or removing the line, never removing `main` (decision 2026-12-01; roadmap "NES messages"). Raw NES binaries, to include when another ROM is built, may come later (roadmap, Not scheduled). The Famicom Disk System, which loads files, would be a target of its own.
- **Not in C64 and Atari cartridge builds** (decision 2026-12-13): a cartridge starts at reset, as a NES program does, so a build with a `cartridge` whose main file has no `main` is an error, with the NES's messages.
- `export` is a reserved word.

**Plug-ins against a fixed interface.** Use: a game that loads any number of levels with the same entries, including levels built later or outside Grousy (an add-on disk). The interface is an ordinary hand-written module of routines at fixed addresses (6.6), `volatile` fixed-address variables for data every level provides (`volatile var header: LevelHeader @ $6009`; loading a level changes them) and constants for the slot's memory; each level is a binary (above) whose build's map uses those constants, and the game reserves the slot, loads a file, calls `setup`, then the entries.

- **`export` naming a module** (`export level_api`) exports one function per routine in that module, matched by name and placed at the routine's address, instead of in the order of the line. Errors: a routine with no function; different register parameters or return; a function that changes a register the routine's `keeps` promises; a `volatile` variable of the module with no `data` of the same name, type and address in the binary (a plain fixed variable is the host's and needs none); no routine `setup`, or `setup` with parameters, a return, or not at entry 0; routines less than 3 bytes apart (a `jmp`); a routine with a fixed input (6.6), which a function cannot receive. Gaps between routines are allowed and filled with zeros (`brk`), so a host that calls one stops at once. The module's other declarations (constants, structs, functions with a body, variables without a fixed address) are not checked. The binary's memory is limited by its own build's map, not checked against the interface.
- **The binary names its own `data`**, not the interface's variable at the same address: `level_api.header` in a level that defines `data header` is an error, "'level_api.header' is this binary's data 'header'. Use 'header'", so the bytes have one name.
- **`export` in a program with `main`**, with the table's address given: `export play_sound, spawn @ $0900`. The table holds one `jmp` per function in the order listed (no `setup` entry), and lies in a `program` or `reserved` area, like fixed `data` (8.4). Several `export` lines make one table in the order of the lines; exactly one of them gives the address. `setup` may be an export's name here; `main` may not. The compiler writes `name_api.grousy` for plug-in authors, with the entries and their `keeps` but no memory constants: the plug-in's memory is its slot, set by the interface module, not the program's ranges. The table stays valid across versions of the program while its address and order stay the same; new entries go at the end. The entries are called from the plug-in, so they count as an unknown root, as functions whose address is taken (6.5).

### 12.4 Project files

Decision 2026-12-14, "Project files"; built in the roadmap's milestone "Project files", which removed the `memory` block and `default target` from the language; a source that still has one gets an error that says to move it here. The folder per build and the defaults for the builds (decision 2026-12-15) are built in the roadmap's "Build folders and project defaults".

A **project file**, `grousy.json`, says what is built from a program: its builds, each a target, a main file, and the build's memory map and cartridge. The source says what the program is; the project says what is built from it. One project holds every target of a program, so one command builds them all.

```jsonc
{
  "$schema": "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/project-1.json",
  "description": "Galaxy Stars, for the C64, Atari, Apple II and NES",
  "main": "src/main.grousy",
  "output": "galaxy",
  "default": "c64",
  "builds": {
    "c64":    { "target": "c64" },
    "atari":  { "target": "atari" },
    "apple2": { "target": "apple2", "main": "src/apple2/main.grousy",
                "memory": { "reserved": [ "$2000..=$3FFF" ] } },     // hi-res page 1
    "nes":    { "target": "nes",    "main": "src/nes/main.grousy",
                "description": "UxROM cartridge, levels in banks",
                "cartridge": { "board": "uxrom", "options": [ "vertical" ] },
                "memory": { "banks": { "levels": "$8000..=$BFFF" } } }
  }
}
```

This project writes `build/c64/galaxy.prg`, `build/atari/galaxy.xex`, `build/apple2/galaxy.system` and `build/nes/galaxy.nes`, each with its listing and label file beside it.

- **The file** is JSON with `//` and `/* */` comments allowed. A field the format does not have is an error that names it, so a misspelt field is not ignored.
- **`$schema`**: the address of the published schema, which editors read for completion and checks. Its name ends in the format's version (`project-1.json`). The compiler reads only that number and never fetches the address: a version it does not know is an error that names both versions; a file without `$schema` is read as the current version. The schemas are published through jsDelivr, a free CDN that serves the repository's `schema/` folder from `main` (decision 2026-12-23, "the schemas' address"), so the files there keep their names and places. The compiler accepts any address or path that ends in the right name. The schema states the file's format and no platform's facts (decision 2026-12-15, "the schema states the format, platforms give hints"). It checks the fields, their types and patterns, unknown fields, a non-empty `builds`, and that a build's `target` and `main` are required unless the top gives them; a `cartridge` must name a `board`. Which targets exist, which need or forbid a cartridge, a board's names, options and areas, and variants are checked by the compiler, which knows the installed platforms. The schema names them only as `examples`, which editors offer for completion and which reject nothing: one flat list per field (`target`, `board`, `options`) across every platform, so a suggestion may not fit the build's target. What the format's rules cannot express in JSON Schema, such as build names that differ only in case, the compiler checks too.
- **`description`**, optional, on the project and on each build: one line, printed when a build starts (`nes: UxROM cartridge, levels in banks`), so the output of several builds reads under named headings, and given with each build's result in `--json`.
- **`default`**, optional: the build used where one build is needed and none is named (`grousy run`, the language server's first target). Without it, a project with one build uses that one.
- **`warnings`**, optional, on the project and on each build: `"report"` (the default), `"off"` or `"errors"`, as `--no-warnings` and `--warnings-as-errors` (13), which override it.
- **Defaults for the builds** (decision 2026-12-15): `target`, `main`, `variants`, `output` and `warnings` may be given at the top of the file, where each is the default for every build; a build that gives the field overrides it, so a build lists only what differs. `memory`, `cartridge` and `startup` are given per build only: a build's map is never merged with another. Each field means the same at both levels.
- **`platforms`**, optional, at the top only (P1; decision 2026-12-15, "installing platform packages"): a list of platform package folders, relative to the project file's folder (`[ "vendor/f256" ]`), used by this project's builds without installing them (13, "Platform packages"). A project package with the name of an installed one is used instead of it; one with a built-in platform's name is an error.
- **`builds`**: an object from each build's name (letters, digits, `-` and `_`; unique ignoring case, since each name is a folder and Windows and macOS do not tell `c64` from `C64`) to the build:
  - `target`, required, here or at the top: a platform's name. A platform's name is a lowercase letter, then lowercase letters, digits, `_` and `-` (`c64`, `atari-130xe`; decision 2026-12-15, question 236), since it is a folder name; it need not be the name of the platform's library module, which is an identifier.
  - `main`, required, here or at the top: the main file, relative to the project file's folder.
  - `variants`, optional, here or at the top: a list of the platform's variants, at most one from each of its groups (`[ "8k", "ntsc" ]`; decision 2026-12-15, "platform variants"); a group the list does not name gets its first variant, the *default variant*: the platform as described. In `platform.json` a variant may name another variant of its group as its `base` (decision 2026-12-20, question 247 (f)): it starts from that variant's changes and gives only what differs (`"16k": { "title": "16 KB expansion", "base": "8k", "memory": { "program": [ "$1201..=$5FFF" ] } }`). Every variant gives its own `title`, with or without a `base` (decision 2026-12-21, question 249 (a)): one without is an error in the package and in the schema, and a `base`'s title is never taken. A chain of bases is allowed; a cycle, or a base in another group, is an error in the package. A variant is named only in a project file. A variant may set module parameters of the platform's startup file (12.2; the Apple II's `reset_restarts`, decision 2026-12-24, question 257). In a build that has its own `startup`, that file gets the value if it declares the parameter, as a copy of the platform's file does; otherwise the variant changes nothing there (decision 2026-12-26, question 264). It may set those of the platform's library modules (`c64.LINE_CYCLES`), and of the modules of a platform it `extends` (decision 2026-12-20, question 248 (g)), which the program reads as constants and cannot set in its own imports. (Not the CPU variant of 12.1, which the platform gives.)
  - `memory`, optional: the build's map (8.4).
  - `cartridge`, optional (required on the NES): `{ "board": ..., "options": [...] }` (8.4).
  - `startup`, optional (P1; decision 2026-12-20): a startup file, relative to the project file's folder (`"src/nes-startup.grousy"`), used instead of the board's or the platform's (12.2, "Startup files"). Per build only, since one project builds for several targets.
  - `output`, optional, here or at the top: the name of the build's files, without an extension or folder; by default the main file's.
- **Where a build's files go** (decision 2026-12-15): each build writes its files (the program or image, its overlays and binaries, the listing, the label file, the line table) into its own folder, `build/<build name>/` in the project file's folder, so two builds never write the same file and the sources' folders hold only sources. The folder's name is fixed. An interface module (`player_api.grousy`, 12.3) is source that other builds import, so it is written next to its main file, as before; two builds that would write the same interface module (one binary built for two targets) are an error that says to give the binary a main file per target. A file built without a project writes its files next to it, as before.
- **Building a project:** `grousy grousy.json` builds every build, in the file's order; `grousy grousy.json nes c64` builds the ones named; `--target t` builds the ones for target `t`. Each build is compiled on its own, with its own errors and report, under its heading; the exit code is an error when any build failed. `--json` gives one object: `{ "ok", "builds": [...], "diagnostics" }`, a result per build with its name and description and a single compile's fields, and the project file's own errors in the last field, so a broken project still gives one value. `-o` with a project is an error, since builds name their files with `output`.
- **Building a file:** `grousy file.grousy` looks for `grousy.json` in the file's folder, then in each folder above it, and stops at the first. If one of its builds has this file as its main file (its own `main` or the top's), that build is built; when several do, `--target` chooses among them, and otherwise the error lists them and says to name one (`grousy grousy.json <build>`). Otherwise, or with no project file, the file builds with its platform's map and needs `--target`; without it the build is an error. So a single-file program needs no project file.
- `grousy run` and `grousy --check` take a project file and at most one build name (the default without one), or a file as above. `grousy bench` compiles a variant that is a file as the build whose main file it is in the nearest project (for `--target`), so a NES file gets its board and a map keeps code off reserved pages; a `--code` snippet, and a file that is no build's main file, compile alone (decision 2026-12-15, question 233).
- **Errors in the project file** (a value of the wrong type, an unknown target, variant, board or option, a range that does not parse, a main file that does not exist) give the project file's path, line and column, in the format of the program's errors, `--json` included. A range's names are resolved with the program (8.4), so those errors come with the program's.

## 13. Compiler design

```
source → lexer → parser → AST
       → semantic checks (names, types, constant evaluation)
       → call graph → frame overlay and zero-page allocation
       → lowering to instruction objects (symbolic labels and operands)
       → optimizer (peephole, redundant load removal, register tracking)
       → layout (addresses, branch range fixing, optional page alignment)
       → encoder → outputs
```

- **Built-in assembler.** There is no text assembly step. The compiler works on typed instruction objects, which the encoder turns into bytes. The instruction table includes sizes and cycle counts, so layout can pick short branches, avoid page-crossing penalties in marked loops, and report cycles.
- **Errors for habits from other languages.** Where a C habit does not parse, the error names the habit and gives the Grousy spelling, instead of a generic parse error at a later token: `n++` / `n--` at the end of a statement or before a closing bracket ("Write 'n += 1'"; `a++b` stays `a + (+b)`), a `*` dereference such as `*p = 1` ("Write 'p[0]'"), `%0000_1111` where a value is expected ("Write binary numbers as 0b0000_1111"), and a keyword used as a name, such as `fn match()`: the error says what was expected and names the keyword ("Expected function name, found 'match', which is a keyword. Use another name").
- **Several errors per compile.** One run reports every error it finds, sorted by place: the main file first, then each module in the order the compiler first loads it, depth first (a module's own imports come right after it, before the next import of the file that imports it: with `import a` and `import b` in the main file and `import c` in `a`, the order is main, a, c, b); within a file by line and column (errors at the same place in the order found). `--max-errors n` reports the first `n` of that list, and the output then says that more were not reported. After a syntax error the parser goes on at the next statement at the same brace depth (at the top level, the next declaration). The checker reports at most one error per statement or declaration, then goes on. A name whose declaration has an error is still declared, with a type that accepts every use, so its uses add no errors of their own: `var e: Enmy` is one error, not one per use of `e`. A name that is not declared at all is reported at every use, since each use is a place to fix: with `fn updte()` declared, three calls to `update()` are three errors. A module used without its import is such a name too: two uses of `text.put` with no `import text` are two errors, each suggesting the import. The call graph (recursion, private variables used from two roots), allocation, code generation and layout run only when the checks found no error, since they need the whole program; their errors (recursion, a private variable used from two roots, overlaps, a branch out of range) are reported one at a time. Text output ends with the number of errors ("1 error", "3 errors"); `grousy --json` lists them in `diagnostics`, in the same order.
- **Nesting is limited to 256 levels**, so a deep program gets an error instead of crashing the compiler (decision 2026-11-15, question 173). Each bracket, unary operator, binary operator in a row (`a + b + c` is two levels, since the tree is left-deep), `[i]` / `.name` / `as` in a chain, block and type counts one level, counted from the top of the declaration, so a function's body and the statement's own expression count too: 255 pairs of brackets in an assignment in `main` are past the limit. A 251-term sum compiles. The error is at the place that goes past it: "This is nested more than 256 deep (brackets, operators in a row, blocks or types). Split it with a constant, a variable or a function". A const fn's calls have their own limit (200 deep, 4.1).
- **Warnings** are given only for code that does nothing: a declaration that is never used, or a statement that never runs. Never for what code does when it runs: a wrapping index, a flag loop, a loop whose variables decide whether it runs, an empty constant range (`for i in 0..COUNT` with `COUNT` 0) or a constant condition (`if FLICKER`) gets none, since a module parameter turning an option off is the usual cause (decisions 2026-11-07, 2026-11-12). The warnings:
  - **An unused local variable**: a local, a local `const`, a `for` variable or a `const fn`'s local that is never read. One that is only written counts as unused; a compound assignment (`x += 1`) is a write, since nothing reads its result. "'temp' is never used. Remove it, or start its name with '_' to keep it"; for a `for` variable, "Write '_' as the loop variable".
  - **An unused declaration**: a function, variable, constant, `data`, struct or encoding that is `private` in a module, or declared at the top level of the main file (which no file can import), and named nowhere in the program, in Grousy code or as an assembly operand. Not warned: `main`; a global variable at a fixed address (`@ zp`, `@ $C000`, `@ region`), in the main file or `private` in a module, which may reserve memory on purpose (2.2); `data` with a placement, which hardware may read (2.2); exports (12.3); parameters, struct fields and module parameters; and declarations of modules that are not `private`, which are the module's interface. A use counts even in a function that is itself unused, so removing an unused function can bring warnings for what only it used, at the next compile.
  - **An unused import**: a file that imports a module and names nothing of it, in Grousy code or assembly. An import that sets module parameters (`import sprites(COUNT = 40)`) is not warned, since other modules use the values, nor is one that places a module in a bank or an overlay (`import music @ levels[1]`, `import level1 @ levels`, 8.5), since that decides where the module goes, nor is one whose module puts something in the program that nothing has to name, such as `data` placed in the NES's tiles (from V2 fixes 4). "'text' is imported but not used. Remove the import".
  - **An unreachable statement**: a statement after one that never finishes: `return`, `break`, `continue`; a `while true` with no `break` of its own (a `break` of an inner loop does not count); an `if` with an `else`, or a `match` with `_`, whose every branch never finishes. Conditions are not evaluated, so `if DEBUG { return }` finishes, and an `asm` block and a call always finish, except a call of a routine that never returns (6.6, from V2 fixes 1), which never does. One warning per block, at the first such statement: "This statement is never reached, since the 'return' on line 12 ends the function. Remove it".
  - **`sed` on the NES** (decision 2026-12-01, question 206): an `asm` block's `sed` in a NES build does nothing, since the CPU has no decimal mode (12.1). "'sed' does nothing on the NES, whose CPU has no decimal mode. Remove it, and use 'bcd' for decimal arithmetic". `cld` is not warned about, since it is harmless and shared code may need it on other targets.
  - **A register in `saves` that the handler never changes** (from V2 fixes 4; decision 2026-12-24; 6.3): "'frame' saves Y, which nothing in it changes. Remove Y from 'saves'" (or "Write 'saves none'" when it is the only one). Only for a handler with no `jsr` that ends with its own `rti`: one that calls a function, or leaves through a `jmp` or a call that never returns, gets none, since code elsewhere may change or pull the register. A handler in a library module gets none either. A is not reported beside X or Y, whose saving changes it. The code generator finds it, so `--check` and the language server do not show it. There is no warning for the opposite, a register that is changed and not listed.
  - **A name that starts with `_`** (`var _spare: u8`, `fn _dump()`) is never warned as unused; it is otherwise an ordinary name. `_` alone keeps its meaning (5.1, 5.2).
  - **Library modules** (found in the compiler's `lib/` folders, 2.2) are never warned about, since the program cannot change them. The program's own modules are.
  - Warnings are reported only when the checks found no error, since a statement left unchecked after an error could make a used name look unused. They are sorted by place with any later error (allocation, layout). Text output writes `warning:` where an error writes `error:`, and ends with both counts ("2 warnings", "1 error, 2 warnings"). `grousy --json` gives them in `diagnostics` with `"severity": "warning"`, and `ok` stays true when there are only warnings. Warnings do not stop the build. `--max-errors` counts errors only.
  - `--no-warnings` turns them off; `--warnings-as-errors` reports each as an error (it then stops the build and counts as one). Giving both is an error. `grousy run` reports warnings and runs the program; `grousy bench` does not report them, since compared snippets often leave values unused on purpose.
- **`grousy run` starts from a machine that is not cleared** (decision 2026-11-15, question 171), as the test harnesses do: memory outside the program's image is filled with bytes from a fixed seed, and A, X, Y and the carry, overflow and negative flags are not zero (decimal mode is off). A program that reads memory it never wrote, or a register it never loaded, then gives a wrong result in `grousy run` too, not a lucky 0. The seed is fixed, so a run repeats exactly. The text screen the stand-ins print to starts blank (spaces), so a screen dump shows only what the program printed. Input reads as idle, as on the machine with nothing touched (decision 2026-11-21, question 175): the C64's `$DC00` and `$DC01` read `$FF`; on the Atari `CH` (`$2FC`) is `$FF`, `STICK0`-`3` are `$0F`, `STRIG0`-`3` are 1 and `CONSOL` reads 7; the Apple II's keyboard `$C000` and buttons `$C061`-`$C063` read below `$80`; the NES's controllers read no button. Other I/O registers and OS variables are not set this way. Input is given with `--set`. There is no option for a zeroed start.
- **`grousy run` loads overlays.** The emulator has no KERNAL, but SETNAM, SETLFS and LOAD have stand-ins (as CHROUT, GETIN and PLOT do) that load the build's own overlay files: the file name must be the module's name in capitals (`"LEVEL1"` loads `level1.prg`). Any other name fails with carry set, as a missing file does, so a program that names its files otherwise is checked in VICE. Secondary address 0 loads to the address in X/Y; otherwise the file loads to its own address. On the Atari, CIO has a stand-in on IOCBs 1-7 that opens the build's overlay files for reading: the part of the name after the device's `:` must be the overlay's file name in capitals (`"D1:LEVEL1.XEX"`, any device). A name Atari DOS 2 cannot store (1-8 letters and digits starting with a letter, an extension of up to 3) fails with `$A5`, DOS's file name error, so keep overlay module names to 8 letters and digits; the compiler does not warn. Opening a file for writing stops the run with a message, so saving is checked in Altirra.
- **`step` is a keyword only right after the range of a `for`** (5.1). Elsewhere it is an ordinary name: `fn step()`, `var step: u8`, and `for i in 0..step step 2` all work. This is unambiguous, since a name cannot continue an expression that is already complete. **`emit` is a keyword only at the start of a statement in a `const fn`, before `{`** (4.1); elsewhere it is a name (`platforms/c64/sprites.grousy` has a function `emit`). Other keywords stay reserved everywhere, `import`, `private` and `volatile` among them (guide 13.2 lists them; decision 2026-12-08).
- **Branch range fixing.** A conditional branch reaches only −128 to +127 bytes. Layout repeats until every branch fits. Branches that do not fit become an inverted branch over a `jmp`.
- **Outputs:**
  - the program file (`.prg` for the C64, `.xex` for the Atari, `.system` for the Apple II),
  - a listing (`.lst`) with source lines, addresses, bytes and cycles,
  - a label file in the format of the platform's main emulator, which loads it: `.vs` for the C64, in VICE's format; `.lbl` for the Atari, a MADS label table, which Altirra loads by itself with the `.xex` of the same name; for the Apple II, AppleWin's symbol format (checked in AppleWin in M26),
  - a report: bytes and cycle estimates per function, zero-page map, overlay map, the functions with memory reachable from two roots (8.1), from "Game fixes 1" (decision 2026-12-25) each resident module that only one overlay or one ROM bank uses, directly or through other such modules, with its bytes ("Used only by the overlay 'stage1', but resident: song1, 6012 bytes"; one line for each module, library modules too, with the bytes it has in the program file: code, `data` and initial values, not zeroed variables; information, not a warning, and the compiler never moves a module by itself), and, from V2 fixes 2 (decision 2026-12-23), each innermost loop whose branch back crosses a page, with its function and line, since every pass then takes a cycle more.

- **Platform packages** (P1; decision 2026-12-15, "installing platform packages"). A target is a platform package (roadmap "P1"), found in one of three places:
  - **built-in**: `platforms/` next to the compiler, shipped with Grousy; they cannot be uninstalled, and their names are reserved;
  - **installed**: `platforms/` in the user's data folder, .NET's local application data (`%LOCALAPPDATA%\Grousy` on Windows, `~/Library/Application Support/Grousy` on macOS, `$XDG_DATA_HOME/grousy` or `~/.local/share/grousy` on Linux); the variable `GROUSY_HOME` names another folder instead (the tests use it);
  - **project**: the folders a project file's `platforms` names (12.4), which win over an installed package of the same name.
  - **`grousy platform install <folder or .zip>`** checks the package before copying anything: its `platform.json` reads without errors, its interface version is one the compiler supports, the platform it `extends` is present, and its library checks, with each value that a variant or a board's option gives a module parameter fitting the parameter's type (decision 2026-12-21, question 249 (d); a build for the package makes this check too, on every variant and option, also those it does not use, question 250); a package with a plug-in (the DLL its `platform.json`'s `plugin` field names) has it loaded, and every writer and routine the description names, with its settings, must be one the core plug-in or this one provides, and the DLL may use only the parts of .NET the release keeps (read from its references, not run). The checks and the language server never load a plug-in, so a project package's names are checked when it builds or runs (decision 2026-12-16, question 239). A package that carries a DLL is installed with a notice that the DLL runs when you build. A package whose name breaks the rule for platform names (12.4) is an error, as is one with a built-in name; one with an installed package's name replaces it, and the command prints both versions (`platform.json`'s `version`, the package's own, apart from its interface version). Install reads only local files; how the package is downloaded is the user's business.
  - **`grousy platform uninstall <name>`** removes an installed package. A built-in name is an error that says it ships with Grousy; a package that another installed one extends is not removed, and the error names the other.
  - **`grousy platform verify [name]`** (decision 2026-12-20, "platform verify") runs install's checks again on an installed package, or on every installed package when no name is given, with the compiler that runs the command: the interface version, the parent, the library check and the plug-in's checks. It prints each package as ok or with its first error, and exits with 1 when one fails; `--json` gives the same as data. A name that is not an installed package is an error. Reason: a package that passed install can fail after the compiler is upgraded, and `list` reads only `platform.json`.
  - **`grousy platform list`** shows each platform's name, title, version, where it comes from (built-in, installed, project) and whether it carries a DLL; `--json` gives the same as data. The help, the error for an unknown target and the language server use the same lookup (the server reads it at start and when the folders change).
- **Messages in parts** (M28a; decision 2026-12-10, question 177). Every message is made as its parts: the problem, the fix sentence, a code, and the range it covers (start and end). The text a user sees does not change. `grousy --json` adds three fields to each diagnostic, after the existing ones, which keep their names and meaning: `"endLine"` and `"endColumn"` (the end of the range, exclusive) and `"code"`, a stable name for the kind of message: `E` for errors and `W` for warnings, then a number (`"E0042"`). A code is never reused for another kind of message. Each message also has a stage (decisions 2026-12-20 and 2026-12-21, question 252), `"stage"` in `--json` and a column in `codes.md`; it is never `null`, and codes are not renumbered by stage. The stages are `syntax` (lexer, parser), `check` (names, types, the call graph, `asm` operands), `compile-time` (`const fn`, generators, `assert`), `layout` (where things go, in registers and in memory: a free index register, `keeps`, allocation, placement, banks, overlays, fitting in memory), `platform` (a platform's or board's rules that the program breaks), `write` (the file writer's rules), `command` (the command line, `grousy run`, `grousy bench`, `grousy platform`, reading and writing files) and `project` (the files that describe a build or a machine: `grousy.json`, `platform.json`, label formats, plug-ins). A stage is where the message is found, not its subject: a build's memory map that is wrong by itself is `check`, since the checker finds it, and `--check` never reports a `layout` message. The exception is `platform`, which goes by subject: its messages are found before or after the checks. The list of codes, each with its message and fix, is the skill's `codes.md`, made from the compiler's source by a test; the guide links to it (decision 2026-12-10, question 218). `Diagnostic.FixVerbs` checks the fix's first word instead of finding where the fix starts.
- **`grousy --check`** (M28a; decision 2026-12-10): checks the program, the lexer, the parser and the checker, as the language server does, and stops before allocation: it writes no files. It reports the errors and warnings those stages find, with the same text, `--json` format (`files` and `report` empty), `--max-errors` and warning switches as a build, and exits as a build with those errors would. Errors only later stages find (zero page or memory full, an overlay too big) are not reported, so a program that passes `--check` can still fail to build. For coding agents and scripts that only want to know whether the code is right, faster than a build. Not for `grousy run` or `grousy bench`, which need the code.
- **The language server** (M28b; decision 2026-12-10). `grousy lsp` speaks the Language Server Protocol (JSON-RPC over stdio), written on `System.Text.Json` with no new NuGet package.
  - **What it does:** errors and warnings as you type, from a check about 300 ms after the last change, in the `--json` format's parts; hover; go to definition; signature help; the document outline (each file's declarations). Completion is M28c's (below). Not in M28: rename, find references, and completion that types a half-written expression.
  - **It checks, and never compiles:** it runs the lexer, the parser and the checker (names, types, constant folding, the call graph, warnings), never allocation, code generation, the optimizer or layout. Errors those stages find (zero page or memory full, an overlay too big) appear only when the program is built with `grousy`. Costs are not shown in the editor: they are in the listing after a build, as before ("Costs in hover" is for later, roadmap).
  - **Which program a file belongs to:** a main file (one with `main`, or with `export`s and no `main`, 12.3) is checked as itself. A module is checked through a main file in the workspace that imports it, directly or through other modules, the one opened most recently, or else the first found. A module that no main file imports is checked alone, with the module parameters' defaults.
  - **Which target:** a file in a platform folder (2.2: `nes/`, `c64/`, ...) is checked for that platform, since the folder decides which modules exist. Any other file is checked for the build chosen in the editor's status-bar menu, which lists the builds of the nearest project file (12.4) whose main file is the file or imports it, and starts at the project's default build, or the only one; with no such build, the editor's setting `grousy.target`; otherwise the C64. The build also gives the check its map, so region names resolve (8.4).
  - **The project file** (12.4; decision 2026-12-14, "Project files"). The server watches the `grousy.json` files of the workspace; when one changes, it reads it again and checks the open files again, so renaming a region in the project marks every `@ oldname` at once. It reports the project file's own errors in that file, at their line and column, as for a source file: a value of the wrong type, an unknown target, variant, board or option, a main file that does not exist, a range that does not parse, and a name in a range that the program does not declare (`player_api.CODE_FRIST`). The editor's JSON support reads the `$schema` and completes and checks the fields; the server adds only what the schema cannot know.
  - **Placement names:** hover on a region, overlay, bank or chr name after `@` shows its kind and range (`region, $C000–$CFFF`), and go to definition opens `grousy.json` at its line. Completion after `@` offers the build's names of those kinds.
  - **Go to Implementations** (`textDocument/implementation`; decision 2026-12-14, "Project files") lists every version of a name in a module that platform folders replace (2.2): on `video.draw_tile` in shared code, `draw_tile` in `c64/video.grousy`, `atari/video.grousy`, `nes/video.grousy` and the shared `video.grousy` where they exist; on the declaration in one platform's file, the others'. The platforms are those of the project's builds, or with no project the platform folders present. Each file is only lexed and parsed to find the top-level name, so the list does not depend on the selected build and needs no check per target. A version without the name is not listed; its error comes when that build is checked or built. Go to definition stays the selected build's declaration. Hover on such a name ends with the other platforms that have it ("Also in: atari, nes"). Find references stays within the selected build, since searching every build needs a check per target. So a shared module of a program for several machines shows one target's errors and values at a time; switching the menu shows another's. Checking every target at once, with each one's errors side by side, is not planned.
  - **Hover:** a function shows its signature, its doc comment (2) and its modifiers; a variable its type, and its address when the source fixes it (`@ $C000`), or its place when the source names one (`@ zp`, a region); a constant its value; a struct field its type and offset; a parameter its type and `@param`. Where a function's use needs something of the code that names it (a handler passed to `set_irq` must be an `interrupt fn`), hover says so.
  - **Signature help** shows the function's signature, with the current parameter and its `@param`.
  - **Go to definition** works on names, `module.name`, `import` lines, struct fields, `asm` `.label`s and `addr()` arguments.
  - **When the text does not check,** the errors are shown at once; hover, signature help and go to definition answer from the last version of the program that checked, where the name is still in it.
- **Completion** (M28c; decision 2026-12-10): the list of names the editor offers while you type, each with its type or signature and the first line of its doc comment. It answers from the last version of the program that checked and the few tokens before the cursor, without parsing the half-written statement: names in scope (the function's locals declared above the cursor, its parameters and `for` variables, globals, imported modules), a module's public names after `module.`, and a struct's fields after `name.` where `name` is a variable, parameter or constant of struct type. After any other expression (`enemies[i].`, `get_player().`) it offers nothing. Inside `asm { }` it offers nothing in M28c.
- **The VS Code extension** (M28b; decision 2026-12-10) lives in `editors/vscode/`: a TextMate grammar for colouring, and a client that starts `grousy lsp`, built on Microsoft's `vscode-languageclient` npm package. The setting `grousy.target` chooses the target (above), and `grousy.path` the compiler (by default `grousy` on the `PATH`). It is not published to the Visual Studio Marketplace in M28: each release attaches the `.vsix`, installed with "Install from VSIX".

### 13.1 Project layout (C#)

| Project | Contents |
|---|---|
| `Grousy.Cpu` | Instruction set table, encoder, 6502 emulator with cycle counting |
| `Grousy.Compiler` | Front end, allocation, code generation, optimizer, layout, agent tools (`grousy --json`, `grousy run`, `grousy bench`) |
| `Grousy.Cli` | Command-line tool: `grousy file.grousy` writes `.prg`, `.lst` and a VICE label file; `grousy lsp`, the language server |
| `editors/vscode/` | The VS Code extension (TypeScript): colouring and the language server's client |
| `Grousy.Cpu.Tests` | Encoder and emulator tests, including Klaus Dormann's functional test |

### 13.2 Testing approach

- Every language feature has test programs that run in the built-in emulator. Tests check results in memory and record bytes and cycles.
- Benchmarks compare the same task in Grousy, hand-written assembly, and other compilers (cc65, Prog8). A size or speed regression fails the build.

## 14. Open questions

Each item is decided when the feature it belongs to is built.

1. **Bank switching** (NES mappers, C64 cartridges, X16 and C128 RAM banks). Direction settled 2026-11-12: banks follow the overlay model (8.5). A module is placed in a bank on its import; there is no `@ bank(n)` on single functions or `data`. A call into a bank is a plain `jsr`; the program selects the bank first through the board's library module (e.g. `uxrom.select(3)`), and the compiler does not check which bank is selected. The compiler generates no stubs that switch banks around a call. Calls and data uses between two banks of the same area are errors. Calls chosen at run time go through an interface (`implements`, 8.5). A ROM bank's global variables go in resident RAM. The syntax is settled (2026-11-14; the build's part moved to the project file on 2026-12-14, 12.4): the build's `cartridge` naming the board, `banks` areas in its map, and `import m @ area[n]` (8.4, 8.5); C64 and Atari cartridges reuse it (boards settled 2026-12-13, 12.2: `standard`, `magicdesk`, `atarimax`). The NES boards (`nrom`, `uxrom`, `mmc1`) and the iNES layout are settled (12.2, 2026-11-14, 2026-11-22 and 2026-11-30); RAM banks are left to the X16, C128 and 130XE sessions. Possible later: `grousy run` reports a `jsr` into a bank area whose selected bank does not hold the called function.
2. **Functions called from both main and interrupts.** Settled 2026-11-12: allowed, with one frame shared by both roots (8.1); the compiler makes no copy per root and gives no error. Keeping an interrupt from running the function while main is inside it is the program's responsibility; the developer guide explains the risk and the ways to avoid it.
3. **`pha`/`pla` for temporaries.** Settled 2026-11-12: an optimization, not a language rule. `pha`/`pla` is 2 bytes and 7 cycles, against 4 and 6 for a zero-page temporary and 6 and 8 for an absolute one. The optimizer may keep a temporary on the stack when it is saved from A and restored into A, with no `jsr` and no `asm` block between, and the temporary would otherwise be outside zero page; a zero-page temporary stays, being 1 cycle faster. A temporary used as an operand (`adc tmp`) cannot move to the stack. A stack temporary belongs to its call, so an interrupt cannot overwrite it (8.1). Built only if counting the pattern in the benchmarks and examples shows it is worth it.
4. **Checks in debug builds.** Settled 2026-11-07: there is no check in the program. In test runs the built-in emulator reports a variable array index outside its array, with the source line, as a debugging aid (3.2); the program behaves the same with or without it. The run goes on after a bad index, so one run reports every bad access (counted per instruction). An `indexed match` value outside its span (5.2) is reported too and stops the run, since its jump lands on whatever bytes follow the tables. Arithmetic is not checked: it wraps by definition (3.1), and wrapping is often intended.
5. **User-defined encodings.** Settled 2026-11-12: the `encoding` declaration and `default encoding` line (2.1).
6. **`using` on local variables** (`var count: u8 using Y`). Not planned (2026-11-07). Loop counters and register parameters already go in registers, the optimizer removes reloads, and A, X and Y are needed by most expressions and indexing, so a local held in one would mostly produce errors; a hidden save and reload would break rule 1. The M17 analysis found no gap that needs it (its class 3 is empty): values held in registers across loops are an optimizer change (M18).
7. **A general decorator syntax.** Settled 2026-11-12: none. Modifiers are keywords in front of the declaration (`private inline fn`), or words only in their place (13). Reconsidered only if a modifier needs arguments.
8. **Language name.** Settled 2026-12-08: **Grousy** (the grouse, a bird, to match the logo; and "grousy", grumbling, for a compiler with strict errors). Source files end in `.grousy`, the command-line tool is `grousy`. "Tern" was a working title: several languages are already called Tern. The rename is the roadmap's milestone "Rename to Grousy", done on 2026-12-08; the decisions and the reviews keep "Tern" as history.
9. **`data` at a fixed address.** Settled 2026-11-02: section 8.4.
10. **Fixed-address RAM that is not volatile.** Settled 2026-11-02: platform volatile areas plus a `volatile` keyword (section 4).
11. **Arrays of structs as struct fields.** Settled 2026-11-12: section 3.3 (array fields). Built after the first release, or when a program needs it.
12. **Memory layout declaration.** Settled 2026-11-02: sections 8.4 (memory layout), 8.5 (overlays) and 12.3 (programs without `main`).
13. **Bytes in `asm`** (decision 2026-12-20, question 243). Settled 2026-12-20: `.byte` and `.word` lines (9), for the MLI's inline bytes after `jsr $BF00`, MLI calls with a fixed command, and tables next to their code.

## Appendix A. Grammar

The grammar of the syntax, in EBNF, is guide chapter 13 ([`docs/guide/13-grammar.md`](guide/13-grammar.md); decision 2026-11-22). It describes the syntax as built and gives no meaning: where it and this spec disagree, one is wrong and both are fixed together.
