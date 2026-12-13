using System.Globalization;

namespace Weft;

public static class WeftDecoration
{
    // A synthetic photo reference lets image hosts use the same stable-span resolver.
    public static WeftElement? Image(WeftElement element, string attribute)
    {
        var a = element.Attributes.FirstOrDefault(a => a.Name == attribute);
        return a is null ? null : new("photo", a.Value, a.ValueSpan ?? a.Span, Array.Empty<WeftAttribute>(), a.Span, null);
    }

    /// <summary>Background-only, cell-local bounds. Never changes text geometry. Preserves aspect ratio.</summary>
    public static WeftRectangle Calculate(WeftElement cell, double width, double height, WeftImageSize image, int version = WeftParser.CurrentVersion)
    {
        ArgumentNullException.ThrowIfNull(cell);
        if (version is < 5 or > WeftParser.CurrentVersion) throw new ArgumentOutOfRangeException(nameof(version));
        WeftGrid.Measure(width, false); WeftGrid.Measure(height, false);
        WeftGrid.Measure(image.Width, false); WeftGrid.Measure(image.Height, false);
        var errors = new List<WeftDiagnostic>(); WeftRules.Validate(cell, errors, version);
        if (cell.Kind != "cell" || Image(cell, "deco") is null || errors.Count > 0) throw new ArgumentException("A valid cell decoration is required.");
        string size = cell.Attributes.FirstOrDefault(a => a.Name == "deco-wid")?.Value ?? "28%";
        double desired = size.EndsWith('%') ? width * double.Parse(size[..^1], CultureInfo.InvariantCulture) / 100
            : double.Parse(size[..^2], CultureInfo.InvariantCulture);
        double scale = Math.Min(Math.Min(width, desired) / image.Width, height / image.Height);
        double w = image.Width * scale, h = image.Height * scale;
        string pos = cell.Attributes.FirstOrDefault(a => a.Name == "deco-pos")?.Value ?? "br";
        return new(pos.EndsWith('r') ? width - w : 0, pos.StartsWith('b') ? height - h : 0, w, h);
    }
}
