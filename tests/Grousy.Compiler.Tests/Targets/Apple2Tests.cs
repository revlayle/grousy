using Grousy.Compiler.Syntax;
using Grousy.Compiler.Semantics;
using Grousy.Compiler.Tools;

namespace Grousy.Compiler.Tests;

/// <summary>The Apple II platform (spec 12.2, M26): memory map, encoding, volatile areas, the system file and its startup code.</summary>
public class Apple2Tests : TempFolderTest
{
    private static CompileResult Compile(string source, string? build = null) =>
        GrousyCompiler.Compile(source, new() { Platform = Targets.Apple2, Build = TestTarget.Build(source, Targets.Apple2, build) });

    private static Run RunApple2(string source, string? build = null) => Run.Program(source, platform: Targets.Apple2, build: build);

    [Fact]
    public void The_memory_map_is_the_specs()
    {
        var layout = MemoryLayout.Default(Targets.Apple2);
        Assert.Equal([new AddressRange(0x2000, 0xBEFF)], layout.Program);
        Assert.Equal([new AddressRange(0x50, 0xFF), new AddressRange(0x00, 0x1F)], layout.ZeroPage);
        Assert.Same(CharEncoding.Apple2, Targets.Apple2.DefaultEncoding);
        Assert.Same(Targets.Apple2, Targets.ByName("apple2"));
    }

    [Fact]
    public void Zero_page_is_filled_from_50_and_leaves_20_to_4f_alone()
    {
        // 183 bytes: 176 fill $50-$FF, the rest go to $00 on. Filled from $00, the pointer would cross $1F.
        var r = Compile("""
            var a: [u8; 31] @ zp
            var p: ptr u8 @ zp
            var b: [u8; 143] @ zp
            var c: [u8; 7] @ zp
            fn main() {
                a[1] = 1
                b[1] = 2
                c[1] = 3
                p[0] = 4
            }
            """);
        Assert.Equal(0x50, r.Symbols["a"]);
        Assert.Equal(0x6F, r.Symbols["p"]);
        Assert.Equal(0x00, r.Symbols["c"]);
    }

    /// <summary>175 u8 globals, each used once: they fill $50-$FE, one byte short of the end of the range.</summary>
    private static readonly string Bytes175 =
        string.Concat(Enumerable.Range(0, 175).Select(i => $"var b{i}: u8\n"));

    private static readonly string Uses175 = string.Concat(Enumerable.Range(0, 175).Select(i => $"    b{i} += 1\n"));

    [Fact]
    public void A_variable_the_compiler_puts_in_zero_page_never_crosses_from_ff_to_00()
    {
        // Review M26, finding 1: w would have been placed at $FF-$00.
        var r = RunApple2(Bytes175 + "var w: u16\nfn main() {\n" + Uses175 + "    w += 300\n}\n");
        Assert.Equal(300, r.U16("w"));
        Assert.NotEqual(0xFF, r.Address("w"));
        Assert.All(Enumerable.Range(0, 175), i => Assert.Equal(1, r.U8($"b{i}")));
    }

    [Fact]
    public void A_frame_variable_the_compiler_puts_in_zero_page_never_crosses_from_ff_to_00()
    {
        var r = RunApple2(Bytes175 + """
            var out: u16
            fn f(n: u16) {
                out = n + 1
            }
            fn main() {

            """ + Uses175 + "    f(1000)\n}\n");
        Assert.Equal(1001, r.U16("out"));
        Assert.NotEqual(0xFF, r.Address("f.n"));
    }

    [Fact]
    public void A_variable_required_in_zero_page_moves_one_the_compiler_chose_to_ram()
    {
        // Review M26, finding 8: the compiler's own choices filled $50-$FE, and p must be in zero page.
        var r = RunApple2(Bytes175 + "var buf: [u8; 4]\nvar p: ptr u8\nfn main() {\n" + Uses175 + "    p = addr(buf)\n    p[1] = 7\n}\n");
        Assert.Equal(7, r.U8("buf", 1));
        Assert.InRange(r.Address("p"), 0x50, 0xFE);
        Assert.All(Enumerable.Range(0, 175), i => Assert.Equal(1, r.U8($"b{i}")));
        // One of the b's went to RAM to make room.
        Assert.Contains(Enumerable.Range(0, 175), i => r.Address($"b{i}") >= 0x2000);
    }

    [Fact]
    public void A_variable_required_in_zero_page_across_the_gap_is_still_an_error()
    {
        var e = Assert.Throws<CompileError>(() => Compile("var a: [u8; 175] @ zp\nvar p: ptr u8 @ zp\nfn main() {\n    a[1] = 1\n    p[0] = 2\n}\n"));
        Assert.Equal("'p' (2 bytes) would cross the end of a zero-page range at $00. Zero-page ranges: $50-$FF, $00-$1F. Join the ranges or reorder the variables", e.Description);
    }

    [Fact]
    public void A_program_is_a_system_file_that_loads_and_starts_at_2000()
    {
        var r = RunApple2("""
            var n: u8
            var big: [u8; 200]
            fn main() {
                n = 5
                big[199] = n
            }
            """);
        Assert.Equal(5, r.U8("n"));
        Assert.Equal(5, r.U8("big", 199));
        Assert.Equal(0x2000, r.Result.Entry);
        Assert.Equal(0x2000, r.Result.LoadAddress);
        // One block, the program's bytes and nothing else.
        Assert.Equal(r.Result.Image, r.Result.File);
        Assert.True(r.Address("big") >= 0x2000 + r.Result.File.Length);
        Assert.Contains("System file: ", r.Result.Report);
        Assert.DoesNotContain("copies", r.Result.Report);
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void The_startup_sets_up_40_column_text()
    {
        var r = RunApple2("fn main() { }");
        var listing = Listing.Text(r, Listing.Startup);
        // Ctrl-U through COUT when the 80-column firmware prints, then SETNORM, INIT, SETVID, SETKBD, HOME.
        Assert.Contains("lda $37", listing);
        Assert.Contains("cmp #$C3", listing);
        Assert.Contains("lda #$95", listing);
        int[] calls = [0xFDED, 0xFE84, 0xFB2F, 0xFE93, 0xFE89, 0xFC58];
        var order = calls.Select(c => listing.IndexOf($"jsr ${c:X4}", StringComparison.Ordinal)).ToList();
        Assert.All(order, i => Assert.True(i > 0));
        Assert.Equal(order.Order(), order);
        // The startup file calls build.move_areas first, and ends with a jmp to the compiler's part.
        Assert.Contains("jsr build.move_areas", listing);
        Assert.Contains("jmp setup", listing);
    }

    private const string NeverQuits = "fn main() { }", UsesFiles = "import io\nfn main() { }",
        Exits = "import apple2\nvar n: u8\nfn main() { if n == 9 { apple2.exit() } }", NamesExit = "import apple2\nfn main() { if false { apple2.exit() } }";

    /// <summary>
    /// Reset (spec 12.2; decision 2026-12-24, question 257) is what the build's variant of the group "reset" says, whatever the program names or
    /// imports: it closes the files and quits, the default, or the power-up byte is invalid, so that the ROM starts the machine again, and
    /// the quit routine is linked only when the program uses it.
    /// </summary>
    [Theory]
    [InlineData(NeverQuits, false)]
    [InlineData("import apple2\nfn main() { apple2.home() }", false)]
    [InlineData(NamesExit, false)]        // not compiled
    [InlineData(UsesFiles, false)]
    [InlineData("import apple2\nvar n: u8\nfn main() { if n == 9 { n = apple2.mli(apple2.MLI_CLOSE, 0) } }", false)]
    [InlineData(Exits, true)]
    [InlineData("import apple2\nvar n: u8\nfn main() { if n == 9 { asm {\n jmp apple2.exit\n } } }", true)]
    [InlineData("import apple2\nvar at: u16\nfn main() { at = addr(apple2.exit) }", true)]
    public void Reset_quits_or_restarts_as_the_builds_variant_says(string source, bool usesExit)
    {
        foreach (var (variant, quits) in new[] { (null, true), ("reset_quits", true), ("reset_restarts", false) })
        {
            var platform = variant is null ? Targets.Apple2 : Targets.Apple2.WithVariants([variant]);
            // $00 at $03F3 and $A5 at $03F4: what the machine had is a valid vector.
            var r = Run.Program(source, setup: ram => { ram.Bytes[0x3F3] = 0; ram.Bytes[0x3F4] = 0xA5; }, platform: platform);
            bool valid = (r.Ram.Bytes[0x3F3] ^ 0xA5) == r.Ram.Bytes[0x3F4];
            Assert.Equal(quits, valid);
            Assert.Equal(quits || usesExit, r.Result.Symbols.ContainsKey("apple2.exit"));
            if (quits) Assert.Equal(r.Address("apple2.exit"), r.Ram.Bytes[0x3F2] | r.Ram.Bytes[0x3F3] << 8);
        }
    }

    /// <summary>The startup code's last instructions, which set what reset does.</summary>
    [Theory]
    [InlineData(NeverQuits)]
    [InlineData(UsesFiles)]
    public void The_startup_code_of_each_reset_variant(string source)
    {
        string Reset(Platform platform)
        {
            string code = string.Join("|", Listing.Instructions(Run.Compile(source, platform: platform), Listing.Startup));
            int home = code.IndexOf("jsr $FC58|", StringComparison.Ordinal);
            Assert.True(home >= 0, code);
            return code[(home + "jsr $FC58|".Length)..(code.IndexOf("|jmp setup", StringComparison.Ordinal))];
        }
        Assert.Equal("lda #apple2.exit.lo|sta $03F2|lda #apple2.exit.hi|sta $03F3|eor #$A5|sta $03F4", Reset(Targets.Apple2));
        Assert.Equal("lda $03F3|sta $03F4", Reset(Targets.Apple2.WithVariants(["reset_restarts"])));
    }

    /// <summary>What is written in code that is not compiled changes no byte, with either variant.</summary>
    [Theory]
    [InlineData("reset_quits")]
    [InlineData("reset_restarts")]
    public void Naming_exit_in_code_that_is_not_compiled_changes_nothing(string variant)
    {
        var platform = Targets.Apple2.WithVariants([variant]);
        Assert.Equal(Run.Compile("import apple2\nfn main() { }", platform: platform).File, Run.Compile(NamesExit, platform: platform).File);
    }

    private static Projects.Project ResetProject(string folder, string build, string main = NeverQuits)
    {
        File.WriteAllText(Path.Combine(folder, "main.grousy"), main);
        string path = Path.Combine(folder, "grousy.json");
        File.WriteAllText(path, $$"""{ "target": "apple2", "main": "main.grousy", "builds": { "a": {{build}} } }""");
        return Projects.Project.Read(path);
    }

    private static CompileResult CompileBuild(Projects.Project project)
    {
        var build = Assert.Single(project.Builds);
        return GrousyCompiler.Compile(File.ReadAllText(build.Main), new() { Platform = build.Platform, SourcePath = build.Main, Build = build });
    }

    [Fact]
    public void A_project_names_the_reset_variant()
    {
        Assert.Contains("apple2.exit", CompileBuild(ResetProject(_dir.FullName, "{ }")).Symbols.Keys);
        Assert.Contains("apple2.exit", CompileBuild(ResetProject(_dir.FullName, """{ "variants": [ "reset_quits" ] }""")).Symbols.Keys);
        Assert.DoesNotContain("apple2.exit", CompileBuild(ResetProject(_dir.FullName, """{ "variants": [ "reset_restarts" ] }""")).Symbols.Keys);
        var e = Assert.Throws<CompileError>(() => ResetProject(_dir.FullName, """{ "variants": [ "reset_quits", "reset_restarts" ] }"""));
        Assert.Equal(("E0902", "The variants 'reset_quits' and 'reset_restarts' are both of the group 'reset', and a build names one variant of each group. Remove 'reset_restarts' or 'reset_quits'"), (e.Parts.Code, e.Description));
    }

    /// <summary>
    /// A build's own startup file decides what reset does: the variant changes nothing in it, unless the file declares the package's
    /// parameter (spec 12.2, 12.4; decision 2026-12-20, question 248 (a)).
    /// </summary>
    [Fact]
    public void A_builds_own_startup_takes_the_reset_variant_only_when_it_declares_the_parameter()
    {
        byte[] With(string startup, string variant)
        {
            File.WriteAllText(Path.Combine(_dir.FullName, "mine.grousy"), startup);
            return CompileBuild(ResetProject(_dir.FullName, $$"""{ "startup": "mine.grousy", "variants": [ "{{variant}}" ] }""")).File;
        }
        const string plain = "asm fn reset() {\n    cld\n    jmp build.setup\n}\n";
        Assert.Equal(With(plain, "reset_quits"), With(plain, "reset_restarts"));
        string copy = File.ReadAllText(Path.Combine(Targets.Apple2.Folder, "startup.grousy")).Replace("module startup(", "module mine(");
        Assert.Equal(Run.Compile(NeverQuits, platform: Targets.Apple2).File, With(copy, "reset_quits"));
        Assert.Equal(Run.Compile(NeverQuits, platform: Targets.Apple2.WithVariants(["reset_restarts"])).File, With(copy, "reset_restarts"));
    }

    [Fact]
    public void Literals_without_a_prefix_are_apple2_codes()
    {
        var r = RunApple2("""
            data t = "Hi~ {}\n"
            var c: u8
            var d: u8
            fn main() {
                c = 'a'
                d = apple2' '
            }
            """);
        Assert.Equal([0xC8, 0xE9, 0xFE, 0xA0, 0xFB, 0xFD, 0x8D], r.Ram.Bytes[r.Address("t")..(r.Address("t") + 7)]);
        Assert.Equal(0xE1, r.U8("c"));
        Assert.Equal(0xA0, r.U8("d"));
    }

    [Fact]
    public void A_character_outside_ascii_has_no_apple2_code()
    {
        Expect.Error(() => Compile("data t = \"£\"\nfn main() { }\n"), 1, 10, "'£' has no code in the apple2 encoding. Write the byte as \\$NN");
    }

    [Theory]
    [InlineData(0xC000)]   // keyboard
    [InlineData(0xC030)]   // speaker
    [InlineData(0xC054)]   // page 1
    [InlineData(0xCFFF)]   // slot ROMs off
    public void Soft_switches_and_io_are_volatile(int address)
    {
        var r = Run.Program($"var v: u8 @ ${address:X4}\nfn main() {{\n    v = 1\n    v = 2\n}}\n", platform: Targets.Apple2,
            watch: _ => [address]);
        Assert.Equal([1, 2], r.Log!.Writes(address));
    }

    [Theory]
    [InlineData(0x0024, false)]   // CH, changed only inside COUT
    [InlineData(0x0400, false)]   // the text screen
    [InlineData(0x03F2, false)]   // the reset vector
    [InlineData(0xC000, true)]    // the keyboard
    public void Memory_that_changes_only_inside_a_call_is_not_volatile(int address, bool isVolatile)
    {
        // A volatile variable is read again after it is written.
        var r = Run.Program($"var v: u8 @ ${address:X4}\nvar n: u8\nfn main() {{\n    v = 1\n    n = v\n}}\n", platform: Targets.Apple2,
            watch: _ => [address]);
        Assert.Equal(isVolatile ? 1 : 0, r.Log!.Reads(address));
    }

    /// <summary>Areas below and above the hi-res pages, the first with the startup code, and data in both: <see cref="Split"/> with <see cref="SplitBuild"/>.</summary>
    private const string SplitBuild = """{ "memory": { "program": [ "$0800..=$08FF", "$6000..=$BEFF" ] } }""";

    private const string Split = """
        data A: [u8; 200] = repeat(7, 200)
        data B: [u8; 200] = repeat(9, 200)
        data C: [u8; 200] = repeat(11, 200)
        var sum: u16
        var last: u8
        fn main() {
            for i in 0..200 {
                sum += A[i] as u16 + B[i] as u16 + C[i] as u16
            }
            last = C[199]
        }
        """;

    [Fact]
    public void Areas_elsewhere_are_copied_into_place_from_the_file()
    {
        var r = RunApple2(Split, SplitBuild);
        Assert.Equal(200 * 27, r.U16("sum"));
        Assert.Equal(11, r.U8("last"));
        // The file: the area with the startup code, then the other, with no gap; it starts at $2000.
        var areas = r.Result.Segments;
        Assert.Equal([0x0800, 0x6000], areas.Select(s => s.Address));
        Assert.Equal(areas[0].Bytes.Concat(areas[1].Bytes), r.Result.File);
        Assert.Equal(0x2000, r.Result.Entry);
        int first = areas[0].Bytes.Length;
        Assert.Contains($"System file: {r.Result.File.Length} bytes, loaded at $2000-${0x2000 + r.Result.File.Length - 1:X4}; " +
            $"the startup code copies 2 areas into place: $2000 to $0800, {first} bytes, ${0x2000 + first:X4} to $6000, {areas[1].Bytes.Length} bytes", r.Result.Report);
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void An_area_that_overlaps_its_place_in_the_file_is_copied_from_its_end()
    {
        // The second area holds 2,000 bytes and moves up by less than that: copied from its first byte up,
        // it would overwrite bytes not copied yet.
        var tables = string.Concat(Enumerable.Range(0, 10).Select(k => $"data T{k}: [u8; 200] = [{string.Join(", ", Enumerable.Range(0, 200).Select(i => (i * 7 + k) & 0xFF))}]\n"));
        var sums = string.Concat(Enumerable.Range(0, 10).Select(k => $"        sum += T{k}[i] as u16\n"));
        var r = RunApple2($$"""
            {{tables}}
            var sum: u16
            fn main() {
                for i in 0..200 {
            {{sums}}
                }
            }
            """, build: """
            {
                "memory": {
                    "program": [ "$0800..=$08FF", "$2400..=$BEFF" ]
                }
            }
            """);
        int expected = Enumerable.Range(0, 10).Sum(k => Enumerable.Range(0, 200).Sum(i => (i * 7 + k) & 0xFF));
        Assert.Equal(expected & 0xFFFF, r.U16("sum"));
        var second = r.Result.Segments[1];
        int from = 0x2000 + r.Result.Segments[0].Bytes.Length;
        Assert.True(second.Bytes.Length > second.Address - from, "the area must overlap its place in the file");
        Assert.Contains("dec $51", Listing.Instructions(r, Listing.Startup));
    }

    [Fact]
    public void Fixed_data_in_a_gap_is_copied_and_the_first_area_stays_in_place()
    {
        var r = RunApple2("""
            data table: [u8; 3] @ $9000 = [$11, $22, $33]
            var n: u8
            fn main() { n = table[2] }
            """, build: """{ "memory": { "reserved": [ "$9000..=$90FF" ] } }""");
        Assert.Equal(0x33, r.U8("n"));
        Assert.Equal(0x2000, r.Result.Segments[0].Address);
        Assert.Equal(r.Result.Segments[0].Bytes.Length + 3, r.Result.File.Length);
        Assert.Equal([0x11, 0x22, 0x33], r.Result.File[^3..]);
        Assert.Contains("copies 1 area into place", r.Result.Report);
    }

    [Trait("Shape", "nmos6502")]
    [Fact]
    public void A_copy_of_whole_pages_has_no_loop_for_the_rest_and_no_test_of_its_counts()
    {
        // Review M26, suggestion 5: 256 bytes copied up to $9000 and 512 copied down to $0800.
        var r = RunApple2($$"""
            data low: [u8; 256] @ $0800 = [{{string.Join(", ", Enumerable.Range(0, 256).Select(i => (i * 3) & 0xFF))}}]
            data low2: [u8; 256] @ $0900 = [{{string.Join(", ", Enumerable.Range(0, 256).Select(i => (i * 5 + 1) & 0xFF))}}]
            data high: [u8; 256] @ $9000 = [{{string.Join(", ", Enumerable.Range(0, 256).Select(i => (i * 7 + 2) & 0xFF))}}]
            var n: u8
            fn main() { n = low[1] + low2[1] + high[1] }
            """, build: """
            {
                "memory": {
                    "reserved": [ "$0800..=$09FF", "$9000..=$90FF" ]
                }
            }
            """);
        Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)(i * 3)), r.Ram.Bytes[0x0800..0x0900]);
        Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)(i * 5 + 1)), r.Ram.Bytes[0x0900..0x0A00]);
        Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)(i * 7 + 2)), r.Ram.Bytes[0x9000..0x9100]);
        var listing = Listing.Text(r, Listing.Startup);
        Assert.DoesNotContain("_rest:", listing);
        Assert.DoesNotContain("beq move", listing);
        Assert.Contains("move0_page:", listing);
        Assert.Contains("move1_page:", listing);
    }

    [Fact]
    public void An_area_over_the_running_copier_is_an_error()
    {
        var e = Assert.Throws<CompileError>(() => Compile("""
            data A: [u8; 200] = repeat(7, 200)
            var n: u8
            fn main() { n = A[5] }
            """, build: """
            {
                "memory": {
                    "program": [ "$0800..=$08FF", "$2000..=$BEFF" ]
                }
            }
            """));
        Expect.Message(e, 2, 15, "The area at $2000-$20C7 would overwrite the startup code that copies the areas into place, which runs at $2000-$2030 in the system file. Start the first program area at $2000, or leave $2000-$2030 out of the program areas");
    }

    [Fact]
    public void Copies_that_would_each_overwrite_the_others_bytes_are_an_error()
    {
        // Review M26, finding 2: the start area's copy to $8000 lands on the second area's bytes in the
        // file, and the second area's copy to $2400 on the start area's.
        var tables = string.Concat(Enumerable.Range(0, 100).Select(k => $"data T{k}: [u8; 256] = repeat({k}, 256)\n"));
        var uses = string.Concat(Enumerable.Range(0, 100).Select(k => $"    n += T{k}[1]\n"));
        var e = Assert.Throws<CompileError>(() => Compile($$"""
            {{tables}}
            var n: u8
            fn main() {
            {{uses}}
            }
            """, build: """
            {
                "memory": {
                    "program": [ "$8000..=$BEFF", "$2400..=$7FFF" ]
                }
            }
            """));
        // The build's memory map placed the areas, so the error points at it (review M26, suggestion 6).
        Expect.Message(e, 2, 15, "The startup code copies the program's areas from the system file, which ProDOS loads at $2000, to their places, but every order of the copies overwrites bytes of the file before they are copied (the area at $8000-$BEE7 first). Start the first program area at $2000, or place the areas further from $2000-$85E7");
    }

    [Fact]
    public void A_system_file_past_beff_is_an_error()
    {
        var tables = string.Concat(Enumerable.Range(0, 160).Select(k => $"data T{k}: [u8; 256] = repeat({k}, 256)\n"));
        var uses = string.Concat(Enumerable.Range(0, 160).Select(k => $"    n += T{k}[1]\n"));
        var e = Assert.Throws<CompileError>(() => Compile($$"""
            {{tables}}
            var n: u8
            fn main() {
            {{uses}}
            }
            """, build: """
            {
                "memory": {
                    "program": [ "$0800..=$1FFF", "$2000..=$BEFF" ]
                }
            }
            """));
        Assert.Matches(@"^The system file is \d+ bytes, but ProDOS loads it at \$2000 and it may reach only \$BEFF \(40704 bytes\)\. Make the program smaller", e.Description);
    }

    [Fact]
    public void Grousy_writes_a_system_file_and_an_applewin_symbol_file()
    {
        var dir = Directory.CreateTempSubdirectory("grousy-apple2-");
        try
        {
            var path = Path.Combine(dir.FullName, "game.grousy");
            File.WriteAllText(path, "var n: u8\nfn main() { n = 1 }\n");
            var output = new StringWriter();
            Assert.Equal(0, Cli.Run(["--target", "apple2", path], output, output));
            var file = File.ReadAllBytes(Path.ChangeExtension(path, ".system"));
            Assert.Equal(0xD8, file[0]);   // cld, at $2000
            // AppleWin's symbol tables: "ADDRESS NAME", ';' for comments (question 138).
            var labels = File.ReadAllLines(Path.ChangeExtension(path, ".sym"));
            Assert.StartsWith(";", labels[0]);
            var main = GrousyCompiler.Compile(File.ReadAllText(path), new() { Platform = Targets.Apple2 }).Symbols["main"];
            Assert.Contains($"{main:X4} main", labels);
            Assert.All(labels[1..], l => Assert.Matches(@"^[0-9A-F]{4} [A-Za-z_.0-9]+$", l));
            Assert.True(File.Exists(Path.ChangeExtension(path, ".lst")));
        }
        finally { dir.Delete(recursive: true); }
    }

    [Fact]
    public void Overlays_and_binaries_are_plain_binary_files()
    {
        var dir = Directory.CreateTempSubdirectory("grousy-apple2-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "level1.grousy"), "var hits: u8\nfn start() { hits = 1 }\n");
            var main = Path.Combine(dir.FullName, "main.grousy");
            File.WriteAllText(main, "import level1 @ lv\nfn main() { level1.start() }\n");
            var r = GrousyCompiler.Compile(File.ReadAllText(main), new()
            {
                Platform = Targets.Apple2, SourcePath = main,
                Build = TestTarget.Build("", Targets.Apple2, """{ "memory": { "overlays": { "lv": "$6000..=$6FFF" } } }""", main),
            });
            var overlay = Assert.Single(r.Overlays);
            Assert.Equal(overlay.Image, overlay.File);
            Assert.Contains("level1.bin:", r.Report);

            var binary = GrousyCompiler.Compile("""
                var count: u8
                fn add(n: u8 using A) { count += n }
                export add
                """, new() { Platform = Targets.Apple2, SourcePath = Path.Combine(dir.FullName, "counter.grousy"), Build = TestTarget.Build("", Targets.Apple2, """{ "memory": { "program": [ "$9000..=$90FF" ] } }""") });
            Assert.Equal(binary.Image, binary.File);
            Assert.Equal(0x9000, binary.LoadAddress);
            Assert.Contains("counter.bin", binary.ApiModule);
        }
        finally { dir.Delete(recursive: true); }
    }
}
