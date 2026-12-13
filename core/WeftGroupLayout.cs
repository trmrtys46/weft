namespace Weft;

public readonly record struct WeftImageSize(double Width, double Height);
public sealed record WeftGroupCell(int ElementIndex, WeftRectangle Bounds, WeftPhotoPlacement Photo, WeftRectangle? Caption);
public sealed record WeftGroupPlacement(double Width, double Height, IReadOnlyList<WeftGroupCell> Cells);

/// <summary>Host supplies image dimensions and caption measurement at the allocated width. No UI or I/O.</summary>
public static class WeftGroupLayout
{
    public static WeftGroupPlacement Calculate(WeftResult document, int blockIndex, double availableWidth,
        Func<WeftElement, WeftImageSize> imageSize, Func<WeftElement, double, double> measureCaption)
    {
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(imageSize); ArgumentNullException.ThrowIfNull(measureCaption);
        if (!document.IsValid || document.Version is < 1 or > WeftParser.CurrentVersion || document.Blocks[blockIndex] is not WeftGroup group || !group.Terminated)
            throw new ArgumentException("A complete, valid photo group is required.");
        var errors = new List<WeftDiagnostic>();
        string kind = group.Direction == WeftDirection.Horizontal ? "horizontal" : "vertical";
        WeftRules.Validate(new(kind, "", group.Span, group.Attributes, group.Span, null), errors, document.Version);
        if (errors.Count != 0) throw new ArgumentException("The group attributes are invalid.");
        var indices = Enumerable.Range(0, group.Elements.Count).Where(i => group.Elements[i].Kind == "photo").ToArray();
        int fallback = group.Direction == WeftDirection.Vertical ? 1 : indices.Length;
        WeftGrid.ValidateSettings(group.Attributes, fallback, group.Direction == WeftDirection.Vertical, errors, group.Span);
        if (errors.Count != 0 || indices.Length == 0) throw new ArgumentException("The group's column settings are invalid.");
        int columns = WeftGrid.Columns(group.Attributes, fallback);
        var (widths, gap) = WeftGrid.Widths(group.Attributes, columns, availableWidth);
        var cells = new List<WeftGroupCell>(); double y = 0;
        for (int rowStart = 0; rowStart < indices.Length; rowStart += columns)
        {
            double x = 0, height = 0;
            var pending = new List<WeftGroupCell>();
            for (int column = 0; column < columns && rowStart + column < indices.Length; column++)
            {
                int index = indices[rowStart + column]; var size = imageSize(group.Elements[index]);
                var photo = WeftPhotoLayout.Calculate(document, blockIndex, index, widths[column], size.Width, size.Height);
                var caption = group.Elements.FirstOrDefault(e => e.Kind == "caption" && e.OwnerIndex == index);
                double captionHeight = caption is null ? 0 : measureCaption(caption, widths[column]);
                WeftGrid.Measure(captionHeight);
                double cellHeight = photo.Frame.Height + captionHeight; WeftGrid.Measure(cellHeight);
                height = Math.Max(height, cellHeight);
                static WeftRectangle Move(WeftRectangle r, double dx, double dy) => r with { X = r.X + dx, Y = r.Y + dy };
                var placed = photo with { Frame = Move(photo.Frame, x, y), Destination = Move(photo.Destination, x, y) };
                pending.Add(new(index, new(x, y, widths[column], cellHeight), placed,
                    caption is null ? null : new(x, y + photo.Frame.Height, widths[column], captionHeight)));
                x += widths[column] + gap;
            }
            cells.AddRange(pending.Select(c => c with { Bounds = c.Bounds with { Height = height } }));
            y += height;
            if (rowStart + columns < indices.Length) y += gap;
            WeftGrid.Measure(y);
        }
        return new(availableWidth, y, Array.AsReadOnly(cells.ToArray()));
    }
}
