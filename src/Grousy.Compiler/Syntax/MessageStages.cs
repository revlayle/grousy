namespace Grousy.Compiler.Syntax;

/// <summary>
/// The stage that finds each message (spec 13; decision 2026-12-20, "message stages"), by its code: a code names one
/// kind of message, so its stage is part of its definition. A new message's code is added here, and
/// <c>FixSentenceTests.Every_message_has_a_stage</c> fails until it is.
/// </summary>
internal static class MessageStages
{
    private static readonly (string Stage, string Codes)[] Table =
    [
        // The lexer and the parser.
        ("syntax", "E0599-0619 E0621 E0623-0637 E0643-0706 E0730-0731 E0774-0776 E0821-0822 E0947-0950"),
        // Names, types, the call graph, asm operands: the checker, before anything is placed.
        ("check", """
            E0119-0205 E0262 E0264 E0268-0321 E0325-0405 E0407-0561 E0567-0568 E0570-0572 E0576 E0580 E0582-0588
            E0590-0595 E0598 E0709 E0721 E0723-0726 E0732 E0901 E0912-0915 E0922 E0929 E0940 E0951-0956 W0001-0010 W0012
            """),
        // const fn, generators, assert.
        ("compile-time", "E0021-0099 E0206-0261 E0322-0324 E0707-0708"),
        // Allocation, placement, banks, overlays, fitting in memory: after the checks.
        ("layout", "E0001-0011 E0100-0102 E0104-0115 E0710-0715 E0718 E0916 E0935 E0957"),
        // A platform's or a board's rules, found before or after the checks.
        ("platform", """
            E0406 E0562 E0564-0566 E0569 E0573-0575 E0577-0579 E0581 E0589 E0596-0597 E0719-0720 E0722 E0727-0729 E0798
            E0800 E0893 E0902 E0905 E0911 E0917 E0925 W0011
            """),
        // The file writer's rules.
        ("write", "E0116-0118"),
    ];

    /// <summary>The stages, in the order a build runs them.</summary>
    public static IEnumerable<string> All => Table.Select(t => t.Stage);

    /// <summary>The codes that have a stage.</summary>
    public static IEnumerable<string> Codes => ByCode.Keys;

    private static readonly Dictionary<string, string> ByCode = Table
        .SelectMany(t => Expand(t.Codes).Select(code => (code, t.Stage)))
        .ToDictionary(p => p.code, p => p.Stage);

    /// <summary>The stage of the message with <paramref name="code"/>; null for one with no stage yet (question 252).</summary>
    public static string? Of(string code) => ByCode.GetValueOrDefault(code);

    /// <summary>The codes in a list such as <c>E0042 E0045-0047</c>, with spaces and line breaks between its parts.</summary>
    public static IEnumerable<string> Expand(string codes) =>
        codes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).SelectMany(part =>
        {
            int first = int.Parse(part.AsSpan(1, 4)), last = part.Length > 5 ? int.Parse(part.AsSpan(6)) : first;
            return Enumerable.Range(first, last - first + 1).Select(n => $"{part[0]}{n:D4}");
        });
}
