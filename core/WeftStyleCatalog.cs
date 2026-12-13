using static Weft.WeftLocale;

namespace Weft;

// Name is the English name; Label is it translated for display (WeftLocale).
public sealed record WeftStyleOption(WeftStyleProperty Property, string Attribute, string Name)
{
    public string Label => T(Name);
}

/// <summary>Shared source-style capabilities for validation and future authoring tools.</summary>
public static class WeftStyleCatalog
{
    private static readonly IReadOnlyList<WeftStyleOption> Text = Array.AsReadOnly(new[]
    {
        new WeftStyleOption(WeftStyleProperty.FontSize, "size", N("Font size")),
        new WeftStyleOption(WeftStyleProperty.TextColor, "color", N("Text color")),
        new WeftStyleOption(WeftStyleProperty.Bold, "b", N("Bold")),
        new WeftStyleOption(WeftStyleProperty.Italic, "i", N("Italic")),
        new WeftStyleOption(WeftStyleProperty.Underline, "u", N("Underline"))
    });
    private static readonly WeftStyleOption[] Alignment =
    [new(WeftStyleProperty.Alignment, "lft", N("Left")), new(WeftStyleProperty.Alignment, "cnt", N("Center")), new(WeftStyleProperty.Alignment, "rgt", N("Right"))];
    private static readonly IReadOnlyList<WeftStyleOption> Photo = Array.AsReadOnly(Alignment.Append(new(WeftStyleProperty.BorderColor, "frm", N("Border color"))).ToArray());
    private static readonly IReadOnlyList<WeftStyleOption> Span = Array.AsReadOnly(Text.Append(new(WeftStyleProperty.Background, "bg", N("Background color"))).ToArray());
    private static readonly IReadOnlyList<WeftStyleOption> LineSpan = Array.AsReadOnly(Span.Concat(Alignment).ToArray());
    private static readonly IReadOnlyList<WeftStyleOption> Cell = Array.AsReadOnly(Text.Concat(Alignment).Append(new(WeftStyleProperty.Background, "bg", N("Background color"))).ToArray());

    public static IReadOnlyList<WeftStyleOption> For(string kind, int version = WeftParser.CurrentVersion)
    {
        if (version is < 1 or > WeftParser.CurrentVersion) throw new ArgumentOutOfRangeException(nameof(version));
        return kind switch
        {
            "photo" => Photo,
            "caption" when version >= WeftNotes.MinimumVersion => Array.AsReadOnly(Text.Concat(Alignment).ToArray()),
            "caption" => Text,
            "link" when version >= 5 => Array.AsReadOnly(Text.Concat(Alignment).ToArray()),
            "cell" when version >= 3 => Cell,
            "span" when version >= 9 => LineSpan,
            "span" when version >= 7 => Span,
            _ => Array.Empty<WeftStyleOption>()
        };
    }
    internal static bool Supports(string kind, string attribute, int version) => For(kind, version).Any(o => o.Attribute == attribute);
}
