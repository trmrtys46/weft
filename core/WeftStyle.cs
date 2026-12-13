using System.Globalization;

namespace Weft;

public enum WeftAlignment { Left, Center, Right }
public enum WeftStyleProperty { FontSize, TextColor, Background, BorderColor, Alignment, Bold, Italic, Underline, Strikethrough }

// Colors are ARGB values; alpha zero is an explicit transparent paint, null in a patch means inherit.
public sealed record WeftStyle(double FontSize = 16, uint TextColor = 0xff1b1f24, uint Background = 0,
    uint BorderColor = 0, WeftAlignment Alignment = WeftAlignment.Left, bool Bold = false, bool Italic = false, bool Underline = false,
    bool Strikethrough = false);

public sealed record WeftStylePatch(double? FontSize = null, uint? TextColor = null, uint? Background = null,
    uint? BorderColor = null, WeftAlignment? Alignment = null, bool? Bold = null, bool? Italic = null, bool? Underline = null,
    bool? Strikethrough = null)
{
    // Removing a local override restores its parent's current value, not a copied old default.
    public WeftStylePatch Reset(WeftStyleProperty property) => property switch
    {
        WeftStyleProperty.FontSize => this with { FontSize = null },
        WeftStyleProperty.TextColor => this with { TextColor = null },
        WeftStyleProperty.Background => this with { Background = null },
        WeftStyleProperty.BorderColor => this with { BorderColor = null },
        WeftStyleProperty.Alignment => this with { Alignment = null },
        WeftStyleProperty.Bold => this with { Bold = null },
        WeftStyleProperty.Italic => this with { Italic = null },
        WeftStyleProperty.Underline => this with { Underline = null },
        WeftStyleProperty.Strikethrough => this with { Strikethrough = null },
        _ => throw new ArgumentOutOfRangeException(nameof(property))
    };
}

public static class WeftStyles
{
    /// <summary>Layers are ordered by scope: theme, template, entity, element. Never by attribute order.</summary>
    public static WeftStyle Resolve(WeftStyle defaults, params WeftStylePatch[] layers)
    {
        ArgumentNullException.ThrowIfNull(defaults); ArgumentNullException.ThrowIfNull(layers);
        var result = defaults; Validate(result.FontSize, result.Alignment);
        foreach (var patch in layers)
        {
            ArgumentNullException.ThrowIfNull(patch);
            result = new(patch.FontSize ?? result.FontSize, patch.TextColor ?? result.TextColor,
                patch.Background ?? result.Background, patch.BorderColor ?? result.BorderColor,
                patch.Alignment ?? result.Alignment, patch.Bold ?? result.Bold, patch.Italic ?? result.Italic, patch.Underline ?? result.Underline,
                patch.Strikethrough ?? result.Strikethrough);
            Validate(result.FontSize, result.Alignment);
        }
        return result;
    }

    /// <summary>Convert an element's explicitly written styles; layout attributes are not inherited here.</summary>
    public static WeftStylePatch FromElement(WeftElement element, int version)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (version is < 1 or > WeftParser.CurrentVersion) throw new ArgumentOutOfRangeException(nameof(version));
        var errors = new List<WeftDiagnostic>(); WeftRules.Validate(element, errors, version);
        if (errors.Count > 0) throw new ArgumentException("Attributes with errors cannot be applied as a style.", nameof(element));
        var patch = new WeftStylePatch();
        static uint Color(string value) => 0xff000000u | uint.Parse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        foreach (var a in element.Attributes)
            patch = a.Name switch
            {
                "size" => patch with { FontSize = double.Parse(a.Value, CultureInfo.InvariantCulture) },
                "color" => patch with { TextColor = Color(a.Value) },
                "bg" => patch with { Background = Color(a.Value) },
                "frm" => patch with { BorderColor = Color(a.Value) },
                "lft" => patch with { Alignment = WeftAlignment.Left },
                "cnt" => patch with { Alignment = WeftAlignment.Center },
                "rgt" => patch with { Alignment = WeftAlignment.Right },
                "b" => patch with { Bold = true },
                "i" => patch with { Italic = true },
                "u" => patch with { Underline = true },
                _ => patch
            };
        return patch;
    }

    private static void Validate(double size, WeftAlignment alignment)
    {
        if (!double.IsFinite(size) || size <= 0 || size > 512 || !Enum.IsDefined(alignment))
            throw new ArgumentException("The font size or alignment is invalid.");
    }
}
