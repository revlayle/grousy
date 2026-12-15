# AppleWin: the Apple II

AppleWin emulates the Apple II, II+, IIe and enhanced IIe on Windows (`AppleWin-x64.exe`, or
`AppleWin.exe`); its ROMs are built in. There is a Linux port of it; this page covers the Windows
program, and its screenshot script needs Windows. Grousy's Apple II build writes `game.system`, a ProDOS
system file that ProDOS loads at `$2000` and starts, and `game.sym`, symbols for AppleWin's debugger.

## A boot disk

AppleWin boots disks, not files, so the `.system` file goes on a ProDOS disk image first.
`scripts/apple2-disk.ps1` makes one (PowerShell 7):

```text
pwsh <skill>/scripts/apple2-disk.ps1 build/game/game.system game.po
```

`<skill>` is this skill's folder. The disk is a copy of ProDOS 2.4.3's boot disk (`ProDOS_2_4_3.po`,
shipped with AppleWin) that holds only `PRODOS` and the program, named after the file in capitals, cut
to 8 letters and digits (`GAME.SYSTEM`). ProDOS starts the first `.SYSTEM` file in the volume at boot,
so the program is the only one: on the boot disk as it comes, the first is the Bitsy Bye menu.

The script uses CiderPress II's command-line tool, `cp2`, found on `PATH` or given with `-Cp2 <path>`.
It finds `ProDOS_2_4_3.po` beside AppleWin when AppleWin is on `PATH`; otherwise give it with
`-Prodos <path>`. If `cp2` is not installed, ask the user: CiderPress II is a free download.

**Overlays and binaries** go on the same disk, each with its load address after `@`, the overlay area's
first address from the memory report (`level1.bin: ... ($4000-$5FFF)`). In PowerShell, put each in single
quotes, since `$4000` would be a variable:

```text
pwsh <skill>/scripts/apple2-disk.ps1 build/game/game.system game.po 'build/game/level1.bin@$4000' 'build/game/level2.bin@$4000'
```

Each becomes a BIN file (type `$06`) with that address as its aux type, named as the file in capitals
(`LEVEL1.BIN`), so `io.load_bin("LEVEL1.BIN", ...)` loads it there.

## Starting it

```text
AppleWin-x64.exe -model apple2ee -s7 empty -d1 game.po
AppleWin-x64.exe -model apple2p -s0 languagecard -s7 empty -d1 game.po
```

- `-d1` puts the disk in slot 6, drive 1, and powers the machine on; `-s7 empty` takes out a hard disk
  card in slot 7, which would boot first.
- **Machine models.** A Grousy program needs 64 KB. Check on an enhanced IIe (`-model apple2ee`) and on a
  II+ with a language card (`-model apple2p -s0 languagecard`). The II+ has its language card by
  default, but settings saved with slot 0 empty override that, and ProDOS then stops with "REQUIRES
  64K"; `-s0 languagecard` puts it back.
- `-conf <file.ini>` keeps the settings in that file rather than the registry; an `AppleWin.ini` beside
  the program is the usual one for a portable install. `-m` turns the sound off.

## The debugger: breakpoints and watches by name

F7 opens the debugger (and closes it again). Load the symbols in its command line:

```text
symuser load "..\game\build\game\game.sym"
```

The path is in quotes and relative to AppleWin's folder: AppleWin puts its folder in front of the name,
and an absolute path, an unquoted one, or one longer than the input line loads nothing, with no
message. `sym main` shows a symbol's address, so it checks that they loaded. Then:

```text
bpx main             stop when main starts (bp is the same)
bpx ship.move        stop at a module's function (symbols are module.name)
bpmw score           stop when score is written (bpmr: read, bpm: either)
m1 score             show memory from score in the info panel's first memory area
bpl                  list breakpoints; bpc * clears them
help                 the commands
```

F7 runs the machine again. Grousy's listing (`game.lst`) gives each source line's address.

## A screenshot, then stop

AppleWin needs a window, and has no switch to save a picture and quit. `scripts/applewin-shot.ps1`
boots a disk, copies the window's picture after the given seconds and closes it (Windows, PowerShell 7):

```text
pwsh <skill>/scripts/applewin-shot.ps1 game.po shot.png 10 -model apple2ee
pwsh <skill>/scripts/applewin-shot.ps1 game.po shot.png 10 -model apple2p -s0 languagecard
pwsh <skill>/scripts/applewin-shot.ps1 game.po shot.png 6,9,12,15 -model apple2ee
```

The switches after the seconds go to AppleWin; the script adds the disk (`-s7 empty -d1`), turns the
sound off and suppresses the screenshot dialog. It finds `AppleWin-x64.exe` on `PATH`, or takes
`-AppleWin <path>`, and runs AppleWin on a copy of its settings, without the last disk's path (whose
absence would bring up a message box). With a list of seconds it takes a shot at each
(`shot-6.png`, ...), and stops early once a file `shot.stop` is there: a checker that reads the shots
as they come makes it when one shows what it waits for.

AppleWin does not always run at full speed (often about 80%, sometimes far slower on a busy PC), so
take shots until one matches rather than one shot at a set time, and never time a program by the
clock there: count frames or cycles in the program.

## Pitfalls

- "REQUIRES 64K" at boot on a II+: slot 0 is empty; add `-s0 languagecard`.
- The Bitsy Bye menu instead of the program: the program's file is not the first `.SYSTEM` file on the
  disk. Make the disk with `apple2-disk.ps1`.
- A message box at start about a missing disk: the settings name the last disk used, which is gone.
  Start with another `-conf` file, or delete the `Last Disk Image` line.
- AppleWin's screenshot key (Print Screen) asks where to save unless `-no-printscreen-dlg` is given.
