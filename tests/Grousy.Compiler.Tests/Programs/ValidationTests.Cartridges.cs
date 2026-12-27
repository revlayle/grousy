namespace Grousy.Compiler.Tests;

/// <summary>
/// Cartridge images on the real machines' emulators (roadmap "Cartridges 1", done when): the examples at 8 and 16 KB, and what a
/// C64 cartridge's startup has to leave for the KERNAL.
/// </summary>
public partial class ValidationTests
{
    public sealed class Cartridges : TempFolderTest
    {
        /// <summary>Data that makes a small program's image 16 KB. Zeros, also where the Atari would take one for a second cartridge.</summary>
        private const string Padding = "\ndata pad1: [u8; 4500] = repeat(0, 4500)\ndata pad2: [u8; 4500] = repeat(0, 4500)\n";

        /// <summary>The cartridge example of <paramref name="platform"/>, as its project builds it, at 8 or 16 KB, written to a file.</summary>
        private string Example(Platform platform, bool large)
        {
            string path = Path.Combine(FindRepositoryFolder("examples"), platform.Name, "cartridge.grousy");
            var result = GrousyCompiler.Compile(File.ReadAllText(path) + (large ? Padding : ""), TestTarget.Program(path, platform));
            Assert.Contains($"{(large ? 16 : 8)} KB of ROM", result.Report);
            string file = Path.Combine(_dir.FullName, "cartridge" + result.FileExtension);
            File.WriteAllBytes(file, result.File);
            return file;
        }

        private static string Expected(string name) => Path.Combine(FindRepositoryFolder("tests"), "Grousy.Compiler.Tests", "Programs", "expected", name);

        /// <summary>Six seconds after power-on: the balls move with the KERNAL's clock, so both sizes show the same picture.</summary>
        [Trait("Platform", "c64")]
        [TheoryWhen("GROUSY_REAL", "it runs the C64's cartridge example in VICE and compares the screenshot")]
        [InlineData(false)]
        [InlineData(true)]
        public void The_c64s_cartridge_example_shows_its_sprites_in_vice(bool large)
        {
            string shot = Path.Combine(_dir.FullName, "shot.png");
            RunVice(Example(Targets.C64, large), 6_000_000, shot);
            ExpectScreenshot(shot, Expected("cartridge-vice.png"));
        }

        /// <summary>
        /// The KERNAL on a cartridge as in a .prg: the same program built as both. It counts its KERNAL interrupts, checks the clock, the
        /// vectors, the variables of RAMTAS and an empty keyboard buffer, scrolls the screen with CHROUT, and goes through the NMI
        /// handler as the RESTORE key does, which must change nothing on a cartridge. A green border says that all is as it should be; else its
        /// colour is the number of the check.
        /// </summary>
        [Trait("Platform", "c64")]
        [TheoryWhen("GROUSY_REAL", "it checks the KERNAL on a cartridge in VICE")]
        [InlineData("prg", "pal")]
        [InlineData("crt", "pal")]
        [InlineData("crt", "ntsc")]
        [InlineData("crt16", "pal")]
        public void The_kernal_works_on_a_cartridge(string kind, string model)
        {
            bool cartridge = kind != "prg";
            string source = $$"""
                import c64
                data LINE = "KERNAL\n"
                var ticks: u8
                var clock: u8 @ $A2
                var border: u8 @ $D020
                var memory_end: u16 @ $0283
                var memory_start: u16 @ $0281
                var screen_page: u8 @ $0288
                var irq_vector: u16 @ $0314
                var nmi_vector: u16 @ $0318
                var screen: [u8; 256] @ $0700
                var video: u8 @ $02A6
                var wrong: u8
                var kept: u8
                volatile var cia_status: u8 @ $DC0D
                interrupt fn count() {
                    _ = cia_status              // acknowledge the KERNAL's timer
                    ticks += 1
                }
                fn check(ok: bool, number: u8) {
                    if !ok && wrong == 0 { wrong = number }
                }
                fn main() {
                    check(irq_vector == $EA31, 2)
                    check(nmi_vector == $FE47, 3)
                    check(memory_start == $0800, 4)
                    check(memory_end == ${{(cartridge ? "8000" : "A000")}}, 6)
                    check(screen_page == 4, 7)
                    check(video == {{(model == "pal" ? 1 : 0)}}, 8)
                    var start: u8 = clock
                    while clock - start < 10 { }
                    check(c64.getin() == 0, 9)
                    for _ in 0..30 { c64.print(addr(LINE), len(LINE)) }
                    check(screen[$98] == $0B, 10)          // K, on the last line but one
                    {{(cartridge ? """
                    asm {
                        ldx #$12
                        ldy #$34
                        lda #back.hi
                        pha
                        lda #back.lo
                        pha
                        php
                        lda #$56
                        jmp ($FFFA)
                    }
                    """ : "after()")}}
                }
                // Where the NMI returns to, with the registers as they were.
                asm fn back() {
                    cmp #$56
                    bne .changed
                    cpx #$12
                    bne .changed
                    cpy #$34
                    beq .same
                .changed:
                    lda #11
                    sta wrong
                .same:
                    jmp after
                }
                fn after() {
                    c64.set_kernal_irq(addr(count))
                    var start: u8 = ticks
                    while ticks - start < 10 { }
                    if wrong == 0 { border = c64.GREEN } else { border = wrong }
                    while true { }
                }
                {{(kind == "crt16" ? Padding : "")}}
                """;
            var result = GrousyCompiler.Compile(source, new() { Platform = Targets.C64, Build = TestTarget.Build(source, Targets.C64, cartridge ? TestTarget.Cartridge(Targets.C64) : null) });
            string file = Path.Combine(_dir.FullName, "kernal" + result.FileExtension), shot = Path.Combine(_dir.FullName, "shot.png");
            File.WriteAllBytes(file, result.File);
            RunVice(file, 8_000_000, shot, Vice, "-model", model == "pal" ? "c64" : "ntsc");
            var (_, _, pixels) = Png.Read(shot);
            var (red, green, blue) = (pixels[0] >> 16, pixels[0] >> 8 & 255, pixels[0] & 255);
            Assert.True(green > red + 40 && green > blue + 40, $"The border is {pixels[0]:X6}, not green");
        }

        /// <summary>The display list and the character set in ROM, on both machines and both sizes; the bricks' colour changes, so only what is black counts.</summary>
        [Trait("Platform", "atari")]
        [TheoryWhen("GROUSY_REAL", "it runs the Atari's cartridge example in Altirra and compares the screenshot")]
        [InlineData("800", false)]
        [InlineData("800", true)]
        [InlineData("800xl", false)]
        [InlineData("800xl", true)]
        public void The_ataris_cartridge_example_shows_its_text_in_altirra(string model, bool large)
        {
            // Altirra starts in a varying time, so one run takes three shots, and the closest counts.
            string expected = Expected($"cartridge-altirra-{model}.png");
            RunAltirra(Example(Targets.Atari, large), "6,8,11", Path.Combine(_dir.FullName, "shot.png"), model == "800" ? ["/hardware:800", "/memsize:48K", "/pal"] : ["/hardware:800xl", "/memsize:64K", "/ntsc"]);
            string[] shots = [.. new[] { 6, 8, 11 }.Select(t => Path.Combine(_dir.FullName, $"shot-{t}.png"))];
            if (Environment.GetEnvironmentVariable("GROUSY_UPDATE_VALIDATION") == "1") File.Copy(shots[1], expected, overwrite: true);
            var theirs = Png.Read(expected);
            Assert.Contains(theirs.Pixels, p => p != 0);
            Assert.Equal(0, shots.Select(Png.Read).Min(mine => (mine.Width, mine.Height) != (theirs.Width, theirs.Height) ? int.MaxValue
                : mine.Pixels.Zip(theirs.Pixels).Count(p => p.First == 0 != (p.Second == 0))));
        }
    }
}
