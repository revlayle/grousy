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

        /// <summary>The same for the board `ultimax`, whose first 8 KB the programs here divide with their graphics.</summary>
        private const string UltimaxPadding = "\ndata pad1: [u8; 6000] = repeat(0, 6000)\n";

        /// <summary>The cartridge example of <paramref name="platform"/>, as its project builds it, at 8 or 16 KB, written to a file.</summary>
        private string Example(Platform platform, bool large, string name = "cartridge")
        {
            string path = Path.Combine(FindRepositoryFolder("examples"), platform.Name, name + ".grousy");
            var result = GrousyCompiler.Compile(File.ReadAllText(path) + (!large ? "" : name == "ultimax" ? UltimaxPadding : Padding), TestTarget.Program(path, platform));
            Assert.Contains($"{(large ? 16 : 8)} KB of ROM", result.Report);
            string file = Path.Combine(_dir.FullName, name + result.FileExtension);
            File.WriteAllBytes(file, result.File);
            return file;
        }

        private static string Expected(string name) => Path.Combine(FindRepositoryFolder("tests"), "Grousy.Compiler.Tests", "Programs", "expected", name);

        /// <summary>The cycles that the C64's startup code takes to copy $8000-$BFFF to the RAM under it, whatever the image's size.</summary>
        private const int CopyCycles = 64 * (256 * 16 + 9);

        /// <summary>Six seconds after power-on and the copy: the balls move with the KERNAL's clock, so both sizes show the same picture.</summary>
        [Trait("Platform", "c64")]
        [TheoryWhen("GROUSY_REAL", "it runs the C64's cartridge example in VICE and compares the screenshot")]
        [InlineData(false)]
        [InlineData(true)]
        public void The_c64s_cartridge_example_shows_its_sprites_in_vice(bool large)
        {
            string shot = Path.Combine(_dir.FullName, "shot.png");
            RunVice(Example(Targets.C64, large), 6_000_000 + CopyCycles, shot);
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

        /// <summary>
        /// Programs that switch the KERNAL off, which takes the cartridge's ROM away too, so they go on in the copy that the startup code made,
        /// and one whose graphics the VIC-II can only see there. Each ends with a picture that stands still.
        /// </summary>
        private static string InTheCopy(string name) => name switch
        {
            // Green when the program's own interrupt has come 100 times, and the end of its data is right.
            "interrupts" => """
                import c64
                import mem
                data last: [u8; _] = [3, 1, 4, 1, 5]
                var frames: u8
                interrupt fn frame() {
                    c64.vic.irq_status = 1
                    frames += 1
                }
                fn main() {
                    mem.fill(c64.SCREEN as ptr u8, 32, 1000)
                    c64.kernal_off()
                    c64.set_irq(addr(frame))
                    c64.vic.control1 &= $7F
                    c64.vic.raster = 250
                    c64.vic.irq_enable = 1
                    c64.vic.irq_status = 1
                    c64.interrupts_on()
                    while frames < 100 { }
                    var sum: u8 = 0
                    for i in 0..5 { sum += last[i] }
                    if sum == 14 { c64.vic.border = c64.GREEN } else { c64.vic.border = c64.RED }
                    while true { }
                }
                """,
            "scroll" => """
                import c64
                import mem
                import scroll(SCREEN_A = $2000, SCREEN_B = $2400)
                const MAP = $4000
                fn main() {
                    mem.fill(c64.COLOR, c64.WHITE, 1000)
                    var row: ptr u8 = MAP
                    for y in 0..60 {
                        for x in 0..100 { row[x] = 1 + ((x + y) & 31) }
                        row += 100
                    }
                    scroll.set_map(MAP, 100)
                    scroll.draw(2, 2)
                    scroll.start()
                    for _ in 0..100 {
                        scroll.wait_frame()
                        scroll.move(1, 1)
                    }
                    c64.vic.border = c64.GREEN
                    while true { }
                }
                """,
            "sprites" => """
                import c64
                import mem
                import sprites(COUNT = 12)
                data square: [u8; 63] @ $2000 = repeat($FF, 63)
                fn main() {
                    mem.fill(c64.SCREEN as ptr u8, 32, 1000)
                    for i in 0..12 {
                        sprites.xpos[i] = 40 + (i << 4)
                        sprites.ypos[i] = 10 + (i << 3)
                        sprites.frame[i] = $2000 / 64
                        sprites.color[i] = 1 + (i & 3)
                        sprites.flags[i] = sprites.VISIBLE
                    }
                    sprites.start()
                    for _ in 0..50 {
                        sprites.wait_frame()
                        for i in 0..12 { sprites.ypos[i] += 1 }
                        sprites.update()
                    }
                    c64.vic.border = c64.GREEN
                    while true { }
                }
                """,
            // VIC bank 2: a screen with its sprite pointer, and the sprite. The KERNAL stays on.
            "graphics" => """
                import c64
                import mem
                const SPRITES = $03F8
                const fn screen() -> [int; _] {
                    var s = repeat(32, 1024)
                    for i in 0..1000 { s[i] = 1 + i % 26 }
                    s[SPRITES] = ($8800 - $8000) / 64
                    return s
                }
                data SCREEN: [u8; 1024] @ $8400 = screen()
                data square: [u8; 63] @ $8800 = repeat($FF, 63)
                fn main() {
                    mem.fill(c64.COLOR, c64.WHITE, 1000)
                    c64.cia2.port_a = (c64.cia2.port_a & $FC) | 1
                    c64.vic.memory = $14
                    c64.vic.sprite0_x = 160
                    c64.vic.sprite0_y = 120
                    c64.vic.sprite_enable = 1
                    c64.vic.border = c64.GREEN
                    while true { }
                }
                """,
            _ => File.ReadAllText(AsmTests.FindExample("stable.grousy")),
        };

        /// <summary>
        /// The C64's `standard` board copies itself to the RAM under it (decision 2026-12-27), so a program that switches the KERNAL off shows
        /// from a cartridge, at 8 and at 16 KB, exactly what it shows from a .prg.
        /// </summary>
        [Trait("Platform", "c64")]
        [TheoryWhen("GROUSY_REAL", "it compares cartridges with the KERNAL off with the same programs as .prg files in VICE")]
        [InlineData("interrupts")]
        [InlineData("scroll")]
        [InlineData("sprites")]
        [InlineData("stable")]
        [InlineData("graphics")]
        public void A_c64_cartridge_runs_in_its_copy_as_a_prg_does(string name)
        {
            const string Memory = "\"memory\": { \"reserved\": [ \"$2000..=$27FF\", \"$4000..=$5FFF\" ] }";
            string source = InTheCopy(name);
            var shots = new List<(int Width, int Height, int[] Pixels)>();
            foreach (var (kind, size) in new[] { ("prg", 0), ("crt", 8), ("crt16", 16) })
            {
                string text = source + (size == 16 ? Padding : "");
                string build = (kind, name) switch
                {
                    ("prg", "scroll") => $"{{ {Memory} }}",
                    ("prg", _) => "{ }",
                    (_, "scroll") => $"{{ \"cartridge\": {{ \"board\": \"standard\" }}, {Memory} }}",
                    _ => TestTarget.Cartridge(Targets.C64),
                };
                var result = GrousyCompiler.Compile(text, new() { Platform = Targets.C64, Build = TestTarget.Build(text, Targets.C64, build) });
                if (size > 0) Assert.Contains($"{size} KB of ROM", result.Report);
                string file = Path.Combine(_dir.FullName, kind + result.FileExtension), shot = Path.Combine(_dir.FullName, kind + ".png");
                File.WriteAllBytes(file, result.File);
                RunVice(file, 12_000_000, shot);
                shots.Add(Png.Read(shot));
            }
            var prg = shots[0];
            if (name != "stable")
            {
                int border = prg.Pixels[0];
                Assert.True((border >> 8 & 255) > (border >> 16) + 40 && (border >> 8 & 255) > (border & 255) + 40, $"The .prg's border is {border:X6}, not green");
            }
            Assert.True(prg.Pixels.Distinct().Count() >= 2, "The .prg shows one colour only");
            foreach (var crt in shots[1..])
            {
                Assert.Equal((prg.Width, prg.Height), (crt.Width, crt.Height));
                Assert.Equal(0, prg.Pixels.Zip(crt.Pixels).Count(p => p.First != p.Second));
            }
        }

        /// <summary>The character set and the sprites in the ROM of the board `ultimax`, and its raster interrupt, on two lines: the same picture at both sizes.</summary>
        [Trait("Platform", "c64")]
        [TheoryWhen("GROUSY_REAL", "it runs the C64's example for the board ultimax in VICE and compares the screenshot")]
        [InlineData(false)]
        [InlineData(true)]
        public void The_c64s_ultimax_example_shows_its_rom_graphics_in_vice(bool large)
        {
            string shot = Path.Combine(_dir.FullName, "shot.png");
            RunVice(Example(Targets.C64, large, "ultimax"), 6_000_000, shot);
            ExpectScreenshot(shot, Expected("ultimax-vice.png"));
        }

        /// <summary>
        /// A map that scrolls under 12 multiplexed sprites, from the program's own handler, then stands still: on the board `ultimax`, with the
        /// character set and the sprite in ROM and the vector as data, and as a .prg, with both in RAM and the KERNAL off.
        /// </summary>
        private static string ScrollsWithSprites(bool ultimax) => $$"""
            import c64
            import mem
            import scroll(SCREEN_A = {{(ultimax ? "$0400" : "$2000")}}, SCREEN_B = {{(ultimax ? "$0800" : "$2400")}})
            import sprites(COUNT = 12, SCREEN = {{(ultimax ? "$0400" : "$2000")}}, SCREEN2 = {{(ultimax ? "$0800" : "$2400")}})
            const CHARS = {{(ultimax ? "$F800" : "$3800")}}
            const SQUARE = {{(ultimax ? "$F600" : "$3600")}}
            const fn shapes() -> [int; _] {
                var s = repeat(0, 256)
                for i in 0..256 { s[i] = (i * 37 + i / 8 * 5) & 255 }
                return s
            }
            const fn cells() -> [int; _] {
                var m = repeat(0, 2400)
                for i in 0..2400 { m[i] = (i % 60 + i / 60) & 31 }
                return m
            }
            data chars: [u8; 256] @ CHARS = shapes()
            data square: [u8; 63] @ SQUARE = repeat($FF, 63)
            data MAP: [u8; 2400] = cells()
            {{(ultimax ? "data irq_vector: u16 @ $FFFE = addr(frame)" : "")}}
            interrupt fn frame() {
                if sprites.raster() { scroll.top() }
            }
            fn main() {
                {{(ultimax ? "" : "c64.kernal_off()\n    c64.set_irq(addr(frame))")}}
                mem.fill(c64.COLOR, c64.WHITE, 1000)
                c64.vic.memory = (CHARS & $3800) >> 10
                c64.vic.background = c64.BLUE
                scroll.set_map(addr(MAP), 60)
                scroll.draw(2, 2)
                sprites.init()
                for i in 0..12 {
                    sprites.xpos[i] = 40 + (i << 4)
                    sprites.ypos[i] = 40 + (i << 3)
                    sprites.frame[i] = (SQUARE & $3FFF) / 64
                    sprites.color[i] = 1 + (i & 3)
                    sprites.flags[i] = sprites.VISIBLE
                }
                sprites.update()
                c64.vic.control1 &= $7F
                c64.vic.raster = sprites.TOP_LINE
                c64.vic.irq_enable = 1
                c64.interrupts_on()
                for _ in 0..50 {
                    scroll.wait_frame()
                    for i in 0..12 { sprites.ypos[i] += 1 }
                    sprites.update()
                    scroll.move(1, 1)
                }
                c64.vic.border = c64.GREEN
                while true { }
            }
            """;

        [Trait("Platform", "c64")]
        [FactWhen("GROUSY_REAL", "it compares a program for the board ultimax with the same program as a .prg in VICE")]
        public void Sprites_and_scroll_show_on_ultimax_what_they_show_from_a_prg()
        {
            const string Prg = "{ \"memory\": { \"reserved\": [ \"$2000..=$3FFF\" ] } }";
            const string Cartridge = "{ \"cartridge\": { \"board\": \"ultimax\" }, \"memory\": { \"reserved\": [ \"$0800..=$0BFF\" ] } }";
            (int Width, int Height, int[] Pixels) Shot(string name, string source, string build)
            {
                var result = Run.Compile(source, platform: Targets.C64, build: build);
                string file = Path.Combine(_dir.FullName, name + result.FileExtension), shot = Path.Combine(_dir.FullName, name + ".png");
                File.WriteAllBytes(file, result.File);
                RunVice(file, 12_000_000, shot);
                return Png.Read(shot);
            }
            var prg = Shot("prg", ScrollsWithSprites(ultimax: false), Prg);
            int border = prg.Pixels[0];
            Assert.True((border >> 8 & 255) > (border >> 16) + 40 && (border >> 8 & 255) > (border & 255) + 40, $"The .prg's border is {border:X6}, not green");
            Assert.True(prg.Pixels.Distinct().Count() >= 5, "The .prg does not show the map and the sprites");
            foreach (string more in new[] { "", UltimaxPadding })
            {
                var crt = Shot($"crt{more.Length}", ScrollsWithSprites(ultimax: true) + more, Cartridge);
                Assert.Equal(0, prg.Pixels.Zip(crt.Pixels).Count(p => p.First != p.Second));
            }
        }

        // ---------- Banks: magicdesk and atarimax ----------

        /// <summary>The build of a program for the board <paramref name="board"/>, with its bank area named <c>levels</c>.</summary>
        private static string Banked(string board, string area) =>
            $$"""{ "cartridge": { "board": "{{board}}" }, "memory": { "banks": { "levels": "{{area}}" } } }""";

        /// <summary>Compiles <paramref name="source"/> for a banked board, with its modules in this test's folder, and writes the image.</summary>
        private string BankedFile(string source, Platform platform, string board, string area)
        {
            string main = Path.Combine(_dir.FullName, "main.grousy");
            var result = GrousyCompiler.Compile(source, new() { Platform = platform, SourcePath = main, Build = TestTarget.Build(source, platform, Banked(board, area), main) });
            string file = Path.Combine(_dir.FullName, board + result.FileExtension);
            File.WriteAllBytes(file, result.File);
            return file;
        }

        private void Module(string name, string source) => File.WriteAllText(Path.Combine(_dir.FullName, name + ".grousy"), source);

        private static void ExpectGreen(string shot, string what)
        {
            int border = Png.Read(shot).Pixels[0];
            Assert.True((border >> 8 & 255) > (border >> 16) + 40 && (border >> 8 & 255) > (border & 255) + 40, $"{what}: the border is {border:X6}, not green");
        }

        /// <summary>The example's two places, one after the other: each picture is in a bank of its own.</summary>
        [Trait("Platform", "c64")]
        [TheoryWhen("GROUSY_REAL", "it runs the C64's example with banks in VICE and compares the screenshot")]
        [InlineData(4_000_000, "banks-vice-garden.png")]
        [InlineData(7_000_000, "banks-vice-cave.png")]
        public void The_c64s_banks_example_shows_each_banks_picture_in_vice(int cycles, string expected)
        {
            string path = Path.Combine(FindRepositoryFolder("examples"), "c64", "banks.grousy");
            var result = GrousyCompiler.Compile(File.ReadAllText(path), TestTarget.Program(path, Targets.C64));
            string file = Path.Combine(_dir.FullName, "banks.crt"), shot = Path.Combine(_dir.FullName, "shot.png");
            File.WriteAllBytes(file, result.File);
            RunVice(file, cycles, shot);
            ExpectScreenshot(shot, Expected(expected));
        }

        /// <summary>
        /// VICE runs an image of any size, up to 1 MB (its manual says 128 KB), and the program's copy goes over several banks: the last byte
        /// of 20,000 that it reads in RAM, and a byte of the module in the bank given.
        /// </summary>
        [Trait("Platform", "c64")]
        [TheoryWhen("GROUSY_REAL", "it runs cartridges of several sizes in VICE")]
        [InlineData(1)]
        [InlineData(9)]
        [InlineData(120)]
        public void A_program_and_a_module_in_a_high_bank_run_in_vice(int bank)
        {
            Module("m", "data T: [u8; 3] = [1, 2, 5]\nfn color() -> u8 { return T[2] }\n");
            string file = BankedFile($$"""
                import c64
                import magicdesk
                import m @ levels[{{bank}}]
                data big: [u8; 20000] = [i * 7 & 255 for i in 0..20000]
                var last: u8
                fn main() {
                    asm {
                        lda big+19999
                        sta last
                    }
                    magicdesk.select({{bank}})
                    if last == {{19999 * 7 & 255}} { c64.vic.border = m.color() } else { c64.vic.border = c64.RED }
                    while true { }
                }
                """, Targets.C64, "magicdesk", "$8000..=$9FFF");
            string shot = Path.Combine(_dir.FullName, "shot.png");
            RunVice(file, 6_000_000, shot);
            ExpectGreen(shot, $"bank {bank}");
        }

        /// <summary>
        /// Banks with the KERNAL off (decision 2026-12-27): main reads two banks between rom_on() and rom_off(), again and again, while one raster
        /// handler, installed both ways, runs in both states. A variable at $8000, under the banks, is written in both states and read with
        /// the KERNAL off. The border is green when 200 interrupts came, at least 20 in each state, and no read was wrong; else its color is
        /// the number of the check.
        /// </summary>
        [Trait("Platform", "c64")]
        [FactWhen("GROUSY_REAL", "it reads banks with the KERNAL off, under a raster interrupt, in VICE")]
        public void Banks_are_read_with_the_kernal_off_while_interrupts_go_on()
        {
            foreach (var (name, first) in new[] { ("m1", 3), ("m2", 90) })
                Module(name, $"data T: [u8; 200] = [({first} + i * 5) & 255 for i in 0..200]\n");
            string file = BankedFile("""
                import c64
                import magicdesk
                import m1 @ levels[1]
                import m2 @ levels[2]
                var under: [u8; 4] @ $8000
                var port: u8 @ $01
                var frames: u8
                var on: u8
                var off: u8
                var wrong: u8
                interrupt fn frame() {
                    c64.vic.irq_status = 1
                    frames += 1
                    if port & 2 != 0 { on += 1 } else { off += 1 }
                }
                fn fail(n: u8) { if wrong == 0 { wrong = n } }
                fn main() {
                    c64.kernal_off()
                    c64.set_irq(addr(frame))
                    c64.set_kernal_irq(addr(frame))
                    c64.vic.control1 &= $7F
                    c64.vic.raster = 100
                    c64.vic.irq_enable = 1
                    c64.vic.irq_status = 1
                    c64.interrupts_on()
                    var pass: u8 = 0
                    while frames < 200 {
                        pass += 1
                        under[0] = pass                 // with the KERNAL off
                        magicdesk.rom_on()
                        under[1] = pass ^ $FF           // with it on: the store goes to the RAM
                        magicdesk.select(1)
                        var expected: u8 = 3
                        for i in 0..200 {
                            if m1.T[i] != expected { fail(2) }
                            expected += 5
                        }
                        magicdesk.select(2)
                        expected = 90
                        for i in 0..200 {
                            if m2.T[i] != expected { fail(4) }
                            expected += 5
                        }
                        magicdesk.rom_off()
                        if under[0] != pass { fail(6) }
                        if under[1] != pass ^ $FF { fail(7) }
                        for _ in 0..200 { under[2] = pass }
                    }
                    if on < 20 { fail(8) }
                    if off < 20 { fail(9) }
                    if wrong == 0 { c64.vic.border = c64.GREEN } else { c64.vic.border = wrong }
                    while true { }
                }
                """, Targets.C64, "magicdesk", "$8000..=$9FFF");
            string shot = Path.Combine(_dir.FullName, "shot.png");
            RunVice(file, 10_000_000, shot);
            ExpectGreen(shot, "both states");
        }

        /// <summary>With the KERNAL off, a program on `magicdesk` shows what it shows from a .prg: `scroll` with its own screens, at $8000 under the banks, `sprites` and `stable()`.</summary>
        [Trait("Platform", "c64")]
        [TheoryWhen("GROUSY_REAL", "it compares a program for the board magicdesk with the same program as a .prg in VICE")]
        [InlineData("scroll")]
        [InlineData("sprites")]
        [InlineData("stable")]
        public void A_magicdesk_program_with_the_kernal_off_shows_what_a_prg_does(string name)
        {
            const string Memory = "\"memory\": { \"reserved\": [ \"$2000..=$27FF\", \"$4000..=$5FFF\" ] }";
            string source = InTheCopy(name).Replace("import scroll(SCREEN_A = $2000, SCREEN_B = $2400)", "import scroll");
            var shots = new List<(int Width, int Height, int[] Pixels)>();
            foreach (string cartridge in new[] { "", "\"cartridge\": { \"board\": \"magicdesk\" }, " })
            {
                var result = Run.Compile(source, platform: Targets.C64, build: $"{{ {cartridge}{Memory} }}");
                string file = Path.Combine(_dir.FullName, "main" + result.FileExtension), shot = Path.Combine(_dir.FullName, result.FileExtension[1..] + ".png");
                File.WriteAllBytes(file, result.File);
                RunVice(file, 12_000_000, shot);
                shots.Add(Png.Read(shot));
            }
            Assert.True(shots[0].Pixels.Distinct().Count() >= 2, "The .prg shows one colour only");
            Assert.Equal(0, shots[0].Pixels.Zip(shots[1].Pixels).Count(p => p.First != p.Second));
        }

        /// <summary>RESTORE does nothing, whichever bank is selected: the NMI's way through the header at $8004 is run as the key runs it.</summary>
        [Trait("Platform", "c64")]
        [FactWhen("GROUSY_REAL", "it takes an NMI with each bank selected in VICE")]
        public void Restore_does_nothing_with_any_bank_selected()
        {
            Module("m1", "data T: [u8; 3000] = repeat($02, 3000)\n");
            string file = BankedFile("""
                import c64
                import magicdesk
                import m1 @ levels[2]
                fn main() {
                    asm {
                        lda m1.T
                    }
                    for bank in 0..4 {
                        magicdesk.select(bank)
                        asm {
                            lda #.back.hi
                            pha
                            lda #.back.lo
                            pha
                            php
                            jmp ($FFFA)
                        .back:
                        }
                    }
                    c64.vic.border = c64.GREEN
                    while true { }
                }
                """, Targets.C64, "magicdesk", "$8000..=$9FFF");
            string shot = Path.Combine(_dir.FullName, "shot.png");
            RunVice(file, 5_000_000, shot);
            ExpectGreen(shot, "after four NMIs");
        }

        /// <summary>
        /// The Atari's example shows both of its pictures, before RESET and after it (a warm reset, whichever bank is selected), on both
        /// machines. Altirra starts in a varying time and each picture stays for 2.5 to 3 seconds, so several shots are taken, and each must be one of the two.
        /// </summary>
        [Trait("Platform", "atari")]
        [TheoryWhen("GROUSY_REAL", "it runs the Atari's example with banks in Altirra, with a RESET, and compares the screenshots")]
        [InlineData("800")]
        [InlineData("800xl")]
        public void The_ataris_banks_example_shows_each_banks_picture_in_altirra(string model)
        {
            string path = Path.Combine(FindRepositoryFolder("examples"), "atari", "banks.grousy");
            var result = GrousyCompiler.Compile(File.ReadAllText(path), TestTarget.Program(path, Targets.Atari));
            string file = Path.Combine(_dir.FullName, "banks.car");
            File.WriteAllBytes(file, result.File);
            int[] before = [5, 7, 8, 10], after = [16, 18, 19, 21];
            RunAltirra(file, string.Join(",", before.Concat(after)), Path.Combine(_dir.FullName, "shot.png"), [.. AltirraModel(model), "-Reset", "12"]);
            var places = new[] { "cave", "garden" }.Select(p => Expected($"banks-altirra-{model}-{p}.png")).ToList();
            foreach (var times in new[] { before, after })
            {
                var seen = times.Select(t => ShownPlace(Path.Combine(_dir.FullName, $"shot-{t}.png"), places)).ToList();
                Assert.True(seen.Contains(0) && seen.Contains(1) && seen.Count(p => p < 0) <= 1, $"{(times == before ? "Before" : "After")} RESET the shots at {string.Join(", ", times)} s show {string.Join(", ", seen)} (0 the cave, 1 the garden, -1 neither)");
            }
        }

        private static string[] AltirraModel(string model) => model == "800" ? ["/hardware:800", "/memsize:48K", "/pal"] : ["/hardware:800xl", "/memsize:64K", "/ntsc"];

        /// <summary>Which of the <paramref name="places"/>' pictures the shot is, or -1; one shot may be taken while the picture is copied.</summary>
        private static int ShownPlace(string shot, List<string> places)
        {
            var mine = Png.Read(shot);
            return places.FindIndex(p => Png.Read(p) is var theirs && (theirs.Width, theirs.Height) == (mine.Width, mine.Height) && theirs.Pixels.SequenceEqual(mine.Pixels));
        }

        /// <summary>
        /// RESET with module bank 2 selected starts the program again, from a fresh copy: it counts its starts in RAM that nothing clears, and
        /// shows them as the brightness of its screen, with a variable that has its initial value again. Three starts give three pictures; a
        /// wrong value in a bank or a variable stops the program on a red screen.
        /// </summary>
        [Trait("Platform", "atari")]
        [TheoryWhen("GROUSY_REAL", "it presses RESET with a bank selected in Altirra")]
        [InlineData("800")]
        [InlineData("800xl")]
        public void Reset_starts_an_atarimax_program_again(string model)
        {
            foreach (int n in new[] { 1, 2 }) Module($"r{n}", $"data V: [u8; 1] = [{n}]\nfn value() -> u8 {{ return V[0] }}\n");
            string file = BankedFile("""
                import atari
                import atarimax
                import r1 @ levels[1]
                import r2 @ levels[2]
                var marks: [u8; 3] @ $9000          // RAM that the startup code does not clear
                var changed: u8 = 7
                fn main() {
                    if marks[0] == $A5 && marks[1] == $5A { marks[2] += 1 } else {
                        marks[0] = $A5
                        marks[1] = $5A
                        marks[2] = 1
                    }
                    var good: bool = changed == 7
                    changed = 3
                    atarimax.select(1)
                    if r1.value() != 1 { good = false }
                    atarimax.select(2)
                    if r2.value() != 2 { good = false }
                    atari.color[2] = $20
                    if good { atari.color[2] = $C0 + (marks[2] << 2) }
                    atari.color[4] = atari.color[2]
                    while true { }
                }
                """, Targets.Atari, "atarimax", "$A000..=$BFFF");
            RunAltirra(file, "5,8,11", Path.Combine(_dir.FullName, "shot.png"), [.. AltirraModel(model), "-Reset", "6,9"]);
            var colors = new[] { 5, 8, 11 }.Select(t => Png.Read(Path.Combine(_dir.FullName, $"shot-{t}.png"))).Select(p => p.Pixels[p.Height / 2 * p.Width + p.Width / 2]).ToList();
            Assert.All(colors, c => Assert.True((c >> 8 & 255) > (c >> 16 & 255) && (c >> 8 & 255) > (c & 255), $"{string.Join(", ", colors.Select(x => $"{x & 0xFFFFFF:X6}"))}: not all green"));
            Assert.True((colors[0] >> 8 & 255) < (colors[1] >> 8 & 255) && (colors[1] >> 8 & 255) < (colors[2] >> 8 & 255), $"{string.Join(", ", colors.Select(x => $"{x & 0xFFFFFF:X6}"))}: not brighter at each start");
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
