using System.Globalization;
using static Weft.WeftLocale;

namespace Weft;

internal static class WeftRules
{
    internal static (string Name, string Value) Decode(string raw, int version)
    {
        if (raw.StartsWith('#')) return ("color", raw);
        if (raw.EndsWith("px", StringComparison.Ordinal) && (version == 1 || raw.IndexOfAny([' ', '\t']) < 0)) return ("size", raw[..^2]);
        int split = raw.IndexOfAny([' ', '\t']);
        return split < 0 ? (raw, "") : (raw[..split], raw[(split + 1)..].Trim());
    }

    internal static void Validate(WeftElement element, List<WeftDiagnostic> errors, int version)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in element.Attributes)
        {
            string key = a.Name is "cnt" or "lft" or "rgt" ? "alignment" : a.Name is "top" or "mid" or "bot" ? "vertical" : a.Name;
            if (!seen.Add(key)) errors.Add(new("WEFT_DUPLICATE", T("The same kind of attribute cannot be given twice."), a.Span));
            bool allowed = WeftStyleCatalog.Supports(element.Kind, a.Name, version) || (element.Kind == "photo" && a.Name == "des");
            if (version >= 2 && element.Kind == "photo" && a.Name is "wid" or "hei" or "pad" or "fit") allowed = true;
            if (version >= 3 && element.Kind is "table" or "horizontal" or "vertical")
                allowed = a.Name is "cols" or "widths" || (element.Kind != "table" && a.Name == "gap");
            if (version >= 3 && element.Kind == "row") allowed = false;
            if (version >= 6 && element.Kind == "table" && a.Name is "wid" or "lft" or "cnt" or "rgt") allowed = true;
            if (version >= 9 && element.Kind == "table" && a.Name == "frm") allowed = true;
            if (version >= 10 && element.Kind == "table" && a.Name == "pad") allowed = true;
            if (version >= 10 && element.Kind == "cell" && a.Name is "top" or "mid" or "bot") allowed = true;
            if (version >= 6 && element.Kind == "row" && a.Name == "hei") allowed = true;
            if (version >= 8 && element.Kind == "row" && a.Name == "fld") allowed = true;
            if (version >= 3 && element.Kind == "cell")
                allowed = allowed || a.Name is "colspan" or "rowspan";
            if (version >= 5 && element.Kind == "link" && a.Name is "as" or "icon") allowed = true;
            if (version >= 5 && element.Kind == "cell" && a.Name is "deco" or "deco-pos" or "deco-wid") allowed = true;
            if (!allowed) { errors.Add(new("WEFT_ATTRIBUTE", T("This attribute cannot be used here."), a.Span)); continue; }
            bool valid = a.Name switch
            {
                "as" or "icon" or "deco" => !string.IsNullOrWhiteSpace(a.Value),
                "deco-pos" => a.Value is "br" or "bl" or "tr" or "tl",
                "deco-wid" => WeftPhotoLayout.ValidLength(a.Value, true, false),
                "wid" => WeftPhotoLayout.ValidLength(a.Value, true, false),
                "hei" => WeftPhotoLayout.ValidLength(a.Value, false, false),
                "pad" => WeftPhotoLayout.ValidLength(a.Value, false, true),
                "fit" => a.Value is "contain" or "cover" or "stretch",
                "cols" or "colspan" => int.TryParse(a.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var columns) && columns is >= 1 and <= 64,
                "rowspan" => int.TryParse(a.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var rows) && rows is >= 1 and <= 256,
                "widths" => version >= 6 && element.Kind == "table" ? WeftTableSizing.ValidColumns(a.Value) : WeftGrid.ValidWeights(a.Value),
                "gap" => WeftPhotoLayout.ValidLength(a.Value, false, true),
                "frm" or "color" or "bg" => a.Value.Length == 7 && a.Value[0] == '#' && a.Value.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0,
                "size" => double.TryParse(a.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var size) && size > 0 && size <= 512,
                _ => a.Value.Length == 0
            };
            if (!valid) errors.Add(new("WEFT_VALUE", T("The attribute value is missing, malformed or out of range."), a.Span));
        }
        if (version >= 5 && element.Attributes.Any(a => a.Name is "deco-pos" or "deco-wid") && !seen.Contains("deco"))
            errors.Add(new("WEFT_REQUIRED", T("deco-pos and deco-wid need a deco image."), element.Span));
    }
}
