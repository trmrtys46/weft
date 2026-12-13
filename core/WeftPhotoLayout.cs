using System.Globalization;

namespace Weft;

public readonly record struct WeftRectangle(double X, double Y, double Width, double Height);
public sealed record WeftPhotoPlacement(WeftRectangle Frame, WeftRectangle Destination, WeftRectangle Source);

/// <summary>Pure image-region geometry, in host logical UI units. Captions are outside this region.</summary>
public static class WeftPhotoLayout
{
    /// <summary>True when the photo requests a positive inner margin around the picture.</summary>
    public static bool HasPadding(WeftElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Attributes.FirstOrDefault(a => a.Name == "pad") is { } pad
            && pad.Value.EndsWith("px", StringComparison.Ordinal)
            && double.TryParse(pad.Value[..^2], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value)
            && value > 0;
    }

    internal static bool ValidLength(string value, bool percent, bool zero)
    {
        bool isPercent = value.EndsWith('%');
        if (isPercent ? !percent : !value.EndsWith("px", StringComparison.Ordinal)) return false;
        string number = value[..^(isPercent ? 1 : 2)];
        return double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double n)
            && double.IsFinite(n) && (zero ? n >= 0 : n > 0) && n <= (isPercent ? 100 : 16384);
    }

    // Requires a validated parse result so contradictory/invalid attributes can never silently win.
    public static WeftPhotoPlacement Calculate(WeftResult document, int blockIndex, int elementIndex,
        double availableWidth, double imageWidth, double imageHeight)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!document.IsValid || document.Version is < 1 or > WeftParser.CurrentVersion)
            throw new ArgumentException("A valid Weft parse is required.", nameof(document));
        Positive(availableWidth, nameof(availableWidth)); Positive(imageWidth, nameof(imageWidth)); Positive(imageHeight, nameof(imageHeight));
        if (document.Blocks[blockIndex] is not WeftGroup group || group.Elements[elementIndex].Kind != "photo")
            throw new ArgumentException("A photo element is required.", nameof(elementIndex));
        var element = group.Elements[elementIndex];
        // Validate again: these public records can also be constructed by callers.
        var errors = new List<WeftDiagnostic>(); WeftRules.Validate(element, errors, document.Version);
        if (errors.Count > 0) throw new ArgumentException("The photo attributes are invalid.", nameof(document));
        var attributes = element.Attributes.ToDictionary(a => a.Name, a => a.Value, StringComparer.Ordinal);
        double Length(string name, double fallback)
        {
            if (!attributes.TryGetValue(name, out string? value)) return fallback;
            bool percent = value.EndsWith('%');
            double number = double.Parse(value[..^(percent ? 1 : 2)], CultureInfo.InvariantCulture);
            return percent ? availableWidth * number / 100 : number;
        }
        double width = Math.Min(availableWidth, Length("wid", availableWidth));
        double requestedPad = Length("pad", 0);
        // Keep at least half the region for content in narrow hosts instead of creating negative sizes.
        double padX = Math.Min(requestedPad, width / 4);
        double height = Length("hei", (width - 2 * padX) * imageHeight / imageWidth + 2 * requestedPad);
        Positive(height, "calculatedHeight");
        double padY = Math.Min(requestedPad, height / 4);
        double innerWidth = width - 2 * padX, innerHeight = height - 2 * padY;
        double x = attributes.ContainsKey("lft") ? 0 : attributes.ContainsKey("rgt") ? availableWidth - width : (availableWidth - width) / 2;
        var frame = new WeftRectangle(x, 0, width, height);
        var source = new WeftRectangle(0, 0, imageWidth, imageHeight);
        double dx = x + padX, dy = padY, dw = innerWidth, dh = innerHeight;
        string fit = attributes.GetValueOrDefault("fit", "contain");
        if (fit == "contain")
        {
            double scale = Math.Min(innerWidth / imageWidth, innerHeight / imageHeight);
            dw = imageWidth * scale; dh = imageHeight * scale;
            dx += (innerWidth - dw) / 2; dy += (innerHeight - dh) / 2;
        }
        else if (fit == "cover")
        {
            double scale = Math.Max(innerWidth / imageWidth, innerHeight / imageHeight);
            double sw = innerWidth / scale, sh = innerHeight / scale;
            source = new((imageWidth - sw) / 2, (imageHeight - sh) / 2, sw, sh);
        }
        return new(frame, new(dx, dy, dw, dh), source);
    }

    private static void Positive(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0.000001 || value > 10_000_000)
            throw new ArgumentOutOfRangeException(name, "The size must be finite, positive and within the supported range.");
    }
}
