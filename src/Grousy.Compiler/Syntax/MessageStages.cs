namespace Grousy.Compiler.Syntax;

/// <summary>
/// The stage that finds each message (spec 13; decisions 2026-12-20, "message stages", and 2026-12-21, question 252), by its code: a code names one
/// kind of message, so its stage is part of its definition. A new message's code is added here, and
/// <c>FixSentenceTests.Every_message_has_a_stage</c> fails until it is.
/// </summary>
internal static class MessageStages
{
    private static readonly (string Stage, string Codes)[] Table =
    [
        // The lexer and the parser.
        ("syntax", "E0599-0619 E0621 E0623-0637 E0643-0706 E0730-0731 E0774-0776 E0821-0822 E0947-0950 E0958 E0965-0972 E0978-0980 E0987 E0998-1000"),
        // Names, types, the call graph, asm operands: the checker, before anything is placed.
        ("check", """
            E0119-0205 E0262 E0264 E0268-0321 E0325-0405 E0407-0561 E0567-0568 E0570-0572 E0576 E0580 E0582-0588
            E0590-0595 E0598 E0709 E0721 E0723-0726 E0732 E0901 E0912-0915 E0922 E0929 E0940 E0951-0956 E0959-0961 E0963 E0973-0977 E0981-0983 E0988-0990 E0995-0997 E1001-1011 E1030-1031 E1036 E1039 W0001-0010 W0012
            """),
        // const fn, generators, assert.
        ("compile-time", "E0021-0099 E0206-0261 E0322-0324 E0707-0708 E0991"),
        // Where things go, in registers and in memory: a free index register, keeps, allocation, placement. After the checks.
        ("layout", "E0001-0020 E0100-0102 E0104-0115 E0710-0718 E0916 E0935 E0957 E0984-0986 E1013 E1017-1018 E1020-1022 E1024 E1032-1033 E1035 E1040 W0013"),
        // A platform's or a board's rules, found before or after the checks.
        ("platform", """
            E0406 E0562 E0564-0566 E0569 E0573-0575 E0577-0579 E0581 E0589 E0596-0597 E0719-0720 E0722 E0727-0729 E0798
            E0800 E0893 E0902 E0905 E0911 E0917 E0925 E1012 E1023 E1034 E1037-1038 E1042 W0011
            """),
        // The file writer's rules.
        ("write", "E0116-0118"),
        // The command line, grousy run, bench and platform, reading and writing files.
        ("command", "E0733-0769 E0811 E0813-0818 E0824 E0855-0861 E0909 E0936-0939 E0944 E1041"),
        // The files that describe a build or a machine: grousy.json, platform.json, label formats, plug-ins.
        ("project", """
            E0770-0773 E0777-0797 E0799 E0801-0808 E0819-0820 E0823 E0825-0835 E0837-0854 E0862-0863 E0865-0879
            E0881-0892 E0894-0900 E0903-0904 E0906-0908 E0910 E0918-0920 E0923-0924 E0926-0928 E0930-0934 E0941-0943
            E0945-0946 E0962 E0964 E1014-1015 E1025-1029
            """),
    ];

    /// <summary>The stages: a build's in the order it runs them, then the two that are not about the program.</summary>
    public static IEnumerable<string> All => Table.Select(t => t.Stage);

    /// <summary>The codes that have a stage.</summary>
    public static IEnumerable<string> Codes => ByCode.Keys;

    private static readonly Dictionary<string, string> ByCode = Table
        .SelectMany(t => Expand(t.Codes).Select(code => (code, t.Stage)))
        .ToDictionary(p => p.code, p => p.Stage);

    /// <summary>The stage of the message with <paramref name="code"/>.</summary>
    public static string Of(string code) => ByCode[code];

    /// <summary>The codes in a list such as <c>E0042 E0045-0047</c>, with spaces and line breaks between its parts.</summary>
    public static IEnumerable<string> Expand(string codes) =>
        codes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).SelectMany(part =>
        {
            int first = int.Parse(part.AsSpan(1, 4)), last = part.Length > 5 ? int.Parse(part.AsSpan(6)) : first;
            return Enumerable.Range(first, last - first + 1).Select(n => $"{part[0]}{n:D4}");
        });
}
