using Grousy.Compiler.Syntax;

namespace Grousy.Compiler.Tests;

/// <summary>
/// Startup files (spec 12.2, "Startup files"; decision 2026-12-20, question 241): the file used is the build's own, else
/// the board's, else the platform's; its <c>asm fn reset()</c> comes first and ends with a jmp to the compiler's part; the
/// <c>build</c> names; a per-bank file's rules; and each error.
/// </summary>
public class StartupFileTests : TempFolderTest
{
    private const string Uxrom = """{ "cartridge": { "board": "uxrom", "options": [ "vertical" ] }, "startup": "my_startup.grousy" }""";

    /// <summary>Writes the build's own startup file beside the main file, and returns the main file's path.</summary>
    private string WithStartup(string startup)
    {
        File.WriteAllText(Path.Combine(_dir.FullName, "my_startup.grousy"), startup);
        return Path.Combine(_dir.FullName, "main.grousy");
    }

    private static CompileResult Compile(string source, string? path, Platform platform, string build, PlatformCatalog? catalog = null) =>
        GrousyCompiler.Compile(source, new() { Platform = platform, Platforms = catalog, SourcePath = path, Build = TestTarget.Build(source, platform, build, path) });

    private static CompileError Error(Func<object> compile) => Assert.Throws<CompileError>(compile);

    private const string ReadsMarker = """
        var seen: u8
        fn main() {
            asm {
                lda $07F0
                sta seen
            }
        }
        """;

    /// <summary>A startup that ends with <c>build.setup</c> leaves clearing the globals to the compiler, aligned ones too.</summary>
    [Fact]
    public void Build_setup_clears_aligned_variables_on_a_cartridge()
    {
        string path = WithStartup("asm fn reset() {\n    sei\n    cld\n    ldx #$FF\n    txs\n    jmp build.setup\n}\ndata reset_vector: u16 @ $FFFC = addr(reset)\nasm fn ignore() {\n    rti\n}\n");
        var r = Run.Of(Compile("var page: [u8; 40] @ align(256)\nvar plain: [u8; 5]\nfn main() {\n    page[1] += 1\n    plain[4] += 1\n}", path, Targets.Nes, Uxrom));
        Assert.Equal((0, 1, 1), (r.U8("page"), r.U8("page", 1), r.U8("plain", 4)));
    }

    [Fact]
    public void A_builds_own_startup_comes_before_the_boards_and_the_platforms()
    {
        string path = WithStartup("""
            //! A startup that marks RAM.
            /// Where the NES starts.
            asm fn reset() {
                sei
                cld
                ldx #$FF
                txs
                lda #$5A
                sta $07F0
                jmp build.setup
            }
            /// Where a vector the program does not set points.
            asm fn ignore() {
                rti
            }
            /// The reset vector.
            data reset_vector: u16 @ $FFFC = addr(reset)
            """);
        var r = Run.Program(ReadsMarker, sourcePath: path, platform: Targets.Nes, build: Uxrom);
        Assert.Equal(0x5A, r.U8("seen"));
        var listing = Listing.Text(r, Listing.Startup);
        Assert.StartsWith("start:", listing.TrimStart());
        Assert.Contains("my_startup.reset:", listing);
        Assert.DoesNotContain("uxrom_startup", r.Result.Listing);
        // build.setup zeroes the variables; the board's file and the platform's are used without one.
        Assert.Contains("\nsetup:", listing);
        Assert.Contains("uxrom_startup.reset:", GrousyCompiler.Compile("fn main() { }", new() { Platform = Targets.Nes, Build = TestTarget.Build("", Targets.Nes, """{ "cartridge": { "board": "uxrom", "options": [ "vertical" ] } }""") }).Listing);
        Assert.Contains("\nstartup.reset:", GrousyCompiler.Compile("fn main() { }", new() { Platform = Targets.Nes, Build = TestTarget.Build("", Targets.Nes) }).Listing);
    }

    /// <summary>
    /// What a board's options give the package's startup file, they give the build's own (spec 12.2): the NES's file for MMC1,
    /// copied beside the program, sets the mirroring the build's option names, as the header says it.
    /// </summary>
    [Theory]
    [InlineData("vertical", 2, 1)]
    [InlineData("horizontal", 3, 0)]
    public void A_boards_options_reach_the_builds_own_startup(string option, int mirroring, int header)
    {
        string path = WithStartup(File.ReadAllText(Path.Combine(Targets.Nes.Folder, "mmc1_startup.grousy")).Replace("module mmc1_startup(", "module my_startup("));
        string build = """{ "cartridge": { "board": "mmc1", "options": [ "OPTION" ] }, "startup": "my_startup.grousy" }""".Replace("OPTION", option);
        var result = Compile("fn main() { }", path, Targets.Nes, build);
        Assert.Contains("my_startup.reset:", result.Listing);
        Assert.Contains($"lda #${0x0C | mirroring:X2}", result.Listing);
        Assert.Equal(header, result.File[6] & 1);
        // A file that does not declare the parameter is not given it.
        path = WithStartup("asm fn reset() {\n    jmp build.setup\n}\n");
        Assert.NotEmpty(Compile("fn main() { }", path, Targets.Nes, build).File);
    }

    /// <summary>
    /// A parameter of the build's own file whose type cannot hold what the option gives it is an error there, not in the
    /// package's <c>platform.json</c>, which the user cannot change.
    /// </summary>
    [Theory]
    [InlineData("bool = false", "bool")]
    [InlineData("i8 = 0", null)]
    public void A_parameter_that_cannot_hold_the_boards_option_is_an_error_in_the_builds_own_startup(string type, string? wrong)
    {
        string path = WithStartup($"module my_startup(MIRRORING: {type})\nasm fn reset() {{\n    jmp build.setup\n}}\n");
        const string build = """{ "cartridge": { "board": "mmc1", "options": [ "horizontal" ] }, "startup": "my_startup.grousy" }""";
        if (wrong is null)
        {
            Assert.NotEmpty(Compile("fn main() { }", path, Targets.Nes, build).File);
            return;
        }
        var e = Error(() => Compile("fn main() { }", path, Targets.Nes, build));
        Expect.Message(e, 1, 19, $"The build's board option 'horizontal' sets 'MIRRORING' to 3, which its type {wrong} cannot hold. Declare it as 'MIRRORING: u8'");
        Assert.Equal(("E0940", Path.Combine(_dir.FullName, "my_startup.grousy")), (e.Parts.Code, e.Pos.File));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_c64_build_with_its_own_startup_starts_there_after_the_basic_line()
    {
        string path = WithStartup("""
            //! A C64 startup that marks RAM.
            /// Where the BASIC line's SYS goes.
            asm fn reset() {
                cld
                lda #$33
                sta $07F0
                jmp build.setup
            }
            """);
        var r = Run.Program(ReadsMarker, sourcePath: path, platform: Targets.C64, build: """{ "startup": "my_startup.grousy" }""");
        Assert.Equal(0x33, r.U8("seen"));
        Assert.Equal(0x080D, r.Result.Entry);
        Assert.Contains("my_startup.reset:", Listing.Text(r, Listing.Startup));
        // One cld: the file's. The compiler's part adds none after a startup file.
        Assert.Equal(1, Listing.Count(Listing.Instructions(r, Listing.Startup), "cld"));
    }

    [Trait("Platform", "c64")]
    [Fact]
    public void A_startup_files_bytes_lines_name_what_the_layout_decides()
    {
        string path = WithStartup("""
            //! A C64 startup that goes on through a vector.
            /// Where the BASIC line's SYS goes.
            asm fn reset() {
                cld
                lda .marker
                sta $07F0
                jmp (.to)
            .to:
                .word build.setup
            .marker:
                .byte $44, build.start.lo, build.start.hi, build.bank_count
            }
            """);
        var r = Run.Program(ReadsMarker, sourcePath: path, platform: Targets.C64, build: """{ "startup": "my_startup.grousy" }""");
        Assert.Equal(0x44, r.U8("seen"));
        Assert.Contains($"44 {r.Result.Entry & 0xFF:X2} {r.Result.Entry >> 8:X2} 01  ; .byte $44, start.lo, start.hi, $01", Listing.Outside(r) + Listing.Text(r, Listing.Startup));
    }

    [Fact]
    public void A_startup_that_cleared_ram_jumps_to_setup_values_which_stores_no_zeros()
    {
        string path = WithStartup("""
            //! A startup.
            /// Where the NES starts.
            asm fn reset() {
                sei
                cld
                jmp build.setup_values
            }
            /// Where a vector the program does not set points.
            asm fn ignore() {
                rti
            }
            /// The reset vector.
            data reset_vector: u16 @ $FFFC = addr(reset)
            """);
        var result = Compile("var a: [u8; 40]\nvar b: u8 = 7\nfn main() { a[1] = b }", path, Targets.Nes, Uxrom);
        var listing = Listing.Text(result, Listing.Startup);
        Assert.Contains("setup_values:", listing);
        Assert.DoesNotContain("\nsetup:", listing);
        Assert.DoesNotMatch(@"(?m)^clear\d*:", listing);
    }

    [Theory]
    [InlineData("jmp build.begin", "E0913", "'build.begin' is not a build name: they are build.start, build.setup, build.setup_values, build.bank_count, build.move_areas, build.moves. Use one of them")]
    [InlineData("jsr build.move_areas\n    jmp build.setup", "E0916", "'build.move_areas' has no value: a NES build moves no areas into place. Remove the call")]
    public void Build_name_errors_in_a_startup_file(string code, string expected, string message)
    {
        string path = WithStartup($$"""
            asm fn reset() {
                {{code}}
            }
            asm fn ignore() {
                rti
            }
            """);
        var e = Error(() => Compile("fn main() { }", path, Targets.Nes, Uxrom));
        Assert.Equal(expected, e.Parts.Code);
        Assert.Equal(message, e.Description);
        Assert.EndsWith("my_startup.grousy", e.Pos.File);
    }

    [Fact]
    public void A_build_name_in_the_program_is_an_error()
    {
        var e = Error(() => GrousyCompiler.Compile("fn main() {\n    asm {\n        jmp build.setup\n    }\n}"));
        Assert.Equal("E0912", e.Parts.Code);
        Expect.Message(e, 3, 13, "'build.setup' is a name the layout decides, which only a startup file and a per-bank file may use. Use it in the build's startup file, or name something of the program");
    }

    [Theory]
    [InlineData("fn reset() { }", "E0911")]
    [InlineData("asm fn start() {\n    jmp build.setup\n}", "E0911")]
    [InlineData("asm fn reset(a: u8 using A) {\n    jmp build.setup\n}", "E0911")]
    public void A_startup_file_without_asm_fn_reset_is_an_error(string startup, string expected)
    {
        string path = WithStartup(startup);
        var e = Error(() => Compile("fn main() { }", path, Targets.C64, """{ "startup": "my_startup.grousy" }"""));
        Assert.Equal(expected, e.Parts.Code);
        Assert.Contains("has no 'asm fn reset()' with no parameters: the compiler places it first, where the machine starts. Write asm fn reset() { ... jmp build.setup }", e.Description);
    }

    [Fact]
    public void A_startup_without_the_boards_default_vector_function_is_an_error()
    {
        string path = WithStartup("asm fn reset() {\n    jmp build.setup\n}");
        var e = Error(() => Compile("fn main() { }", path, Targets.Nes, Uxrom));
        Assert.Equal("E0917", e.Parts.Code);
        Assert.Equal("The board 'uxrom' points the interrupt vectors the program does not set to 'ignore', and the startup file has no function 'ignore'. Write asm fn ignore() { rti } in the startup file", e.Description);
    }

    // ---------- Vectors in ROM (question 243) ----------

    /// <summary>A NES startup with its own reset <c>data</c> and <paramref name="more"/> after it.</summary>
    private string WithResetData(string more = "") => WithStartup($$"""
        asm fn reset() {
            sei
            jmp build.setup
        }
        asm fn ignore() {
            rti
        }
        data reset_vector: u16 @ $FFFC = addr(reset)
        {{more}}
        """);

    [Fact]
    public void A_startup_file_sets_the_reset_vector_with_data_and_the_compiler_fills_the_others()
    {
        var r = Compile("fn main() { }", WithResetData(), Targets.Nes, Uxrom);
        int reset = r.Symbols["my_startup.reset"], ignore = r.Symbols["my_startup.ignore"];
        Assert.Equal(new byte[] { (byte)ignore, (byte)(ignore >> 8), (byte)reset, (byte)(reset >> 8), (byte)ignore, (byte)(ignore >> 8) }, r.Image[^6..]);
    }

    [Fact]
    public void A_startup_file_that_does_not_set_the_reset_vector_is_an_error()
    {
        string path = WithStartup("asm fn reset() {\n    jmp build.setup\n}\nasm fn ignore() {\n    rti\n}");
        var e = Error(() => Compile("fn main() { }", path, Targets.Nes, Uxrom));
        Assert.Equal("E0925", e.Parts.Code);
        Assert.Equal("The board 'uxrom' requires the reset vector ($FFFC), and no data sets it. Write data reset_vector: u16 @ $FFFC = addr(reset), with your function", e.Description);
    }

    [Fact]
    public void A_startup_files_data_and_the_programs_on_one_vector_overlap()
    {
        string path = WithResetData("data nmi_vector: u16 @ $FFFA = addr(ignore)");
        var e = Error(() => Compile("asm fn frame() {\n    rti\n}\ndata nmi: u16 @ $FFFA = addr(frame)\nfn main() { }", path, Targets.Nes, Uxrom));
        Assert.Contains("overlap", e.Description);
    }

    [Fact]
    public void The_programs_data_on_the_reset_vector_is_an_error_with_a_startup_that_sets_it()
    {
        var e = Error(() => Compile("asm fn mine() {\n    rti\n}\ndata v: u16 @ $FFFC = addr(mine)\nfn main() { }", WithResetData(), Targets.Nes, Uxrom));
        Assert.Equal("E0113", e.Parts.Code);
    }

    [Fact]
    public void A_builds_startup_that_does_not_exist_is_an_error()
    {
        var e = Error(() => Projects.Project.ForSource(Targets.C64, """{ "startup": "nothere.grousy" }""", Path.Combine(_dir.FullName, "main.grousy")));
        Assert.Equal("E0918", e.Parts.Code);
        Assert.StartsWith("The startup file 'nothere.grousy' does not exist (", e.Description);
    }

    // ---------- A package's files ----------

    /// <summary>The built-in packages in a folder of their own, with the NES's MMC1 per-bank file replaced by <paramref name="stub"/>.</summary>
    private PlatformCatalog WithStub(string stub)
    {
        var catalog = Targets.In(_dir.FullName);
        File.WriteAllText(Path.Combine(_dir.FullName, "nes", "mmc1_stub.grousy"), stub);
        return catalog;
    }

    private static CompileResult Mmc1(PlatformCatalog catalog) =>
        Compile("fn main() { }", null, catalog.ByName("nes")!, """{ "cartridge": { "board": "mmc1", "options": [ "vertical" ] } }""", catalog);

    [Theory]
    [InlineData("jmp build.setup", "E0914", "A per-bank file is copied to the end of every bank, and 'build.setup' could point into the wrong bank: a per-bank file names only build.start. Use it, or move the code to the startup file")]
    [InlineData("lda #build.bank_count", "E0914", "A per-bank file is copied to the end of every bank, and 'build.bank_count' could point into the wrong bank: a per-bank file names only build.start. Use it, or move the code to the startup file")]
    [InlineData("jsr math.mul8", "E0915", "A per-bank file is copied to the end of every bank, so it names only its own functions and labels, and 'math.mul8' is not the file's. Use build.start, or a function of this file")]
    public void A_per_bank_file_names_only_what_is_the_same_in_every_bank(string code, string expected, string message)
    {
        var catalog = WithStub($$"""
            import math
            asm fn reset_stub() {
                {{code}}
            }
            asm fn ignore() {
                rti
            }
            """);
        var e = Error(() => Mmc1(catalog));
        Assert.Equal(expected, e.Parts.Code);
        Assert.Equal(message, e.Description);
    }

    [Fact]
    public void A_per_bank_file_is_placed_at_the_end_of_the_fixed_bank_where_reset_points()
    {
        var catalog = WithStub("""
            asm fn reset_stub() {
                ldx #$FF
                stx $8000
                jmp build.start
            }
            asm fn ignore() {
                rti
            }
            data reset_vector: u16 @ $FFFC = addr(reset_stub)
            """);
        var r = Mmc1(catalog);
        Assert.Equal(0xFFF0, r.Symbols["mmc1_stub.reset_stub"]);
        Assert.Equal(0xFFF8, r.Symbols["mmc1_stub.ignore"]);
        Assert.Equal(0xFFF0, r.Entry);
        // The vectors: NMI and IRQ to the board's default, reset as the per-bank file's data sets it.
        Assert.Equal(new byte[] { 0xF8, 0xFF, 0xF0, 0xFF, 0xF8, 0xFF }, r.Image[^6..]);
    }

    [Fact]
    public void A_packages_startup_file_that_is_missing_is_an_error()
    {
        var catalog = Targets.In(_dir.FullName);
        File.Delete(Path.Combine(_dir.FullName, "nes", "startup.grousy"));
        var e = Error(() => Compile("fn main() { }", null, catalog.ByName("nes")!, """{ "cartridge": { "board": "nrom", "options": [ "vertical" ] } }""", catalog));
        Assert.Equal("E0922", e.Parts.Code);
        Assert.Contains("startup.grousy does not exist. Write the file, or correct the name that gives it", e.Description);
    }

    [Theory]
    [InlineData("\"startup\": \"startup.grousy\"", "\"startup\": \"sub/startup.grousy\"", "E0919")]
    [InlineData("\"vectors\": { \"default\": \"ignore\", \"required\": [ \"reset\" ] },\n      \"file\": { \"writer\": \"ines\"", "\"vectors\": { },\n      \"file\": { \"writer\": \"ines\"", "E0920")]
    public void Startup_fields_in_platform_json_are_checked(string from, string to, string expected)
    {
        Targets.In(_dir.FullName);
        string file = Path.Combine(_dir.FullName, "nes", Projects.PlatformFile.FileName);
        string text = File.ReadAllText(file).ReplaceLineEndings("\n");
        Assert.Contains(from, text);
        File.WriteAllText(file, text.Replace(from, to));
        var e = Error(() => Projects.PlatformFile.Read(Path.GetDirectoryName(file)!));
        Assert.Equal(expected, e.Parts.Code);
    }
}
