# Picture

One of V1's hardware programs (roadmap V1, batch 7): a small Apple II program that uses hi-res
graphics and ProDOS files. Written for this repository from the `grousy` skill; no license check is
needed. MIT-licensed, as the repository.

It draws a picture on hi-res page 1 (a white frame, three bands of colour stripes and a rose curve
of 256 points, each two pixels wide so it shows white), saves the page as the file `PICTURE` with
`io.save` (a BIN file with `$2000` as its aux type), clears the page, reads the file back into it in
eight parts of 1 KB (`io.open`, `io.read`, `io.close`), and compares the page's checksum before and
after. The mixed screen's four text rows say each step; then `main` returns with the picture on the
screen. A ProDOS error is shown with its code instead.

The program stays off both hi-res pages (`$0800-$1FFF` and `$6000-$BEFF`). It needs a disk that can
be written: it writes `PICTURE` next to itself.

## Files

- `src/main.grousy`: the program.
- `expected/end.txt`: the known result in the test suite's emulator.
- `expected/applewin-iie.png`: the screenshot in AppleWin (`GROUSY_REAL=1`).
- `gaps.md`: where the compiler, the language or the skill fell short.

## Building and running

```
grousy --target apple2 src/main.grousy         # build/apple2/main.system
pwsh .claude/skills/grousy-emulators/scripts/apple2-disk.ps1 build/apple2/main.system picture.po
AppleWin-x64 -model apple2ee -s7 empty -d1 picture.po
```

## Known result

`ValidationTests.Hardware.cs`, `Picture_saves_its_hires_page_and_reads_it_back`: the program runs in the
test suite's emulator to the end of `main`, with `ProDosFiles` (in the test project) in place of the
MLI: a disk's files in memory, since `grousy run`'s MLI does not write. Checked against C#: hi-res page 1
and the file `PICTURE` hold the picture as C# draws it, the file is a BIN file with aux type `$2000`,
eight parts were read, the checksums before and after are C#'s, and the four text rows. The MLI's calls
and their codes, the text rows and the page are compared with `expected/end.txt`. With `GROUSY_REAL=1`,
AppleWin (an enhanced IIe) boots a ProDOS disk with the program, which writes the file to it, and a
screenshot is compared with `expected/applewin-iie.png`.

`Picture_reports_the_prodos_error_when_the_read_back_fails`: `ProDosFiles` fails the read-back's OPEN
(`$46`, no file open) or its first READ (`$27`, the file open), and the program shows that code on row 22
and keeps it in `error`, not the result of the close after it.

## Bytes and cycles

3,805 bytes from `$0800`, and 1,093 bytes of variables (most of them `io`'s 1 KB file buffer). From the
`.lines` table: `draw` 171 bytes, `checksum` 52, `clear_page` 24, `read_back` 89. `checksum()` takes
370,126 cycles for the page's 8,192 bytes (`grousy bench`; 762,236 before V1 fixes 4, and `gaps.md` has it
written two other ways).
