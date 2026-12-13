using System.Text;
using static Weft.WeftLocale;

namespace Weft;

internal static class WeftCellBody
{
	internal const int MaximumCharactersPerTable = 131072;
	internal static WeftResult Parse(string source, int start, int end, int version, CancellationToken cancel)
	{
		var text = new StringBuilder(); var flatStarts = new List<int>(); var originalStarts = new List<int>();
		for (int pos = start; pos < end;)
		{
			cancel.ThrowIfCancellationRequested();
			int newline = source.IndexOf('\n', pos); int next = newline < 0 ? end : Math.Min(end, newline + 1);
			flatStarts.Add(text.Length); originalStarts.Add(pos + 2);
			text.Append(source, pos + 2, next - pos - 2); pos = next;
		}
		var parsed = WeftParser.ParseContent(text.ToString(), version, cancel, false);
		int Offset(int offset)
		{
			if (offset >= text.Length) return end;
			int index = flatStarts.BinarySearch(offset); if (index < 0) index = ~index - 1;
			return originalStarts[index] + offset - flatStarts[index];
		}
		WeftSpan Span(WeftSpan s) => new(Offset(s.Start), s.Length == 0 ? 0 : Offset(s.Start + s.Length - 1) + 1 - Offset(s.Start));
		WeftAttribute Attribute(WeftAttribute a) => a with { Span = Span(a.Span), ValueSpan = a.ValueSpan is { } v ? Span(v) : null };
		WeftElement Element(WeftElement e) => e with { Span = Span(e.Span), ValueSpan = Span(e.ValueSpan), Attributes = Array.AsReadOnly(e.Attributes.Select(Attribute).ToArray()),
			Runs = e.Runs is null ? null : Array.AsReadOnly(e.Runs.Select(r => r.Remap(Span)).ToArray()) };
		WeftBlock Block(WeftBlock block) => block switch
		{
			WeftText t => new WeftText(t.Text, Span(t.Span)),
			WeftParagraph p => p.Remap(Span),
			WeftLink l => new WeftLink(Element(l.Element), Span(l.Span)),
			WeftGroup g => new WeftGroup(Array.AsReadOnly(g.Elements.Select(Element).ToArray()), g.Direction, g.Terminated, Span(g.Span))
				{ Attributes = Array.AsReadOnly(g.Attributes.Select(Attribute).ToArray()) },
			_ => throw new InvalidOperationException("Unsupported cell body structure.")
		};
		var errors = parsed.Diagnostics.Select(d => d with { Span = Span(d.Span) }).ToList();
		if (parsed.Blocks.Count > 1024) errors.Add(new("WEFT_LIMIT", T("Too many blocks in a cell."), new(start, end - start)));
		return new(source, version, Array.AsReadOnly(parsed.Blocks.Take(1024).Select(Block).ToArray()), Array.AsReadOnly(errors.ToArray()));
	}
}

public sealed record WeftCellPart(WeftSpan Source, string? Text, WeftRectangle Bounds, WeftGroupPlacement? Photos)
{
	public WeftElement? Link { get; init; }
	// Grammar 7 styled text; takes precedence over Text when present.
	public WeftParagraph? Paragraph { get; init; }
}
public sealed record WeftCellPlacement(double Width, double Height, IReadOnlyList<WeftCellPart> Parts);

public static class WeftCellLayout
{
	/// <summary>Returns cell-local positions. Host measures styled text; backgrounds/padding remain host concerns.</summary>
	public static WeftCellPlacement Calculate(WeftResult document, WeftTableCell cell, double availableWidth,
		Func<string, double, double> measureText, Func<WeftElement, WeftImageSize> imageSize,
		Func<WeftElement, double, double> measureCaption, Func<WeftElement, double, double>? measureLink = null,
		Func<WeftParagraph, double, double>? measureParagraph = null)
	{
		ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(cell);
		ArgumentNullException.ThrowIfNull(measureText); ArgumentNullException.ThrowIfNull(imageSize); ArgumentNullException.ThrowIfNull(measureCaption);
		if (!document.IsValid || document.Version is < 3 or > WeftParser.CurrentVersion)
			throw new ArgumentException("A valid table parse is required.");
		WeftGrid.Measure(availableWidth, false);
		var parts = new List<WeftCellPart>(); double y = 0;
		void Text(string value, WeftSpan span)
		{
			double height = measureText(value, availableWidth); WeftGrid.Measure(height);
			parts.Add(new(span, value, new(0, y, availableWidth, height), null)); y += height; WeftGrid.Measure(y);
		}
		void Paragraph(WeftParagraph paragraph, string? text)
		{
			if (measureParagraph is null) throw new ArgumentException("A paragraph measure function is required.");
			double height = measureParagraph(paragraph, availableWidth); WeftGrid.Measure(height);
			parts.Add(new(paragraph.Span, text, new(0, y, availableWidth, height), null) { Paragraph = paragraph }); y += height; WeftGrid.Measure(y);
		}
		if (cell.Content.Value.Length > 0)
		{
			if (cell.Content.Runs is { } runs) Paragraph(WeftParagraph.FromRuns(runs, cell.Content.ValueSpan), cell.Content.Value);
			else Text(cell.Content.Value, cell.Content.ValueSpan);
		}
		var bodyDocument = new WeftResult(document.Source, document.Version, cell.Body, Array.Empty<WeftDiagnostic>());
		for (int index = 0; index < cell.Body.Count; index++)
		{
			if (cell.Body[index] is WeftText text) Text(text.Text, text.Span);
			else if (cell.Body[index] is WeftParagraph paragraph) Paragraph(paragraph, null);
			else if (cell.Body[index] is WeftLink link)
			{
				if (measureLink is null) throw new ArgumentException("A link measure function is required.");
				double height = measureLink(link.Element, availableWidth); WeftGrid.Measure(height);
				parts.Add(new(link.Span, null, new(0, y, availableWidth, height), null) { Link = link.Element });
				y += height; WeftGrid.Measure(y);
			}
			else if (cell.Body[index] is WeftGroup group)
			{
				var placement = WeftGroupLayout.Calculate(bodyDocument, index, availableWidth, imageSize, measureCaption);
				// The nested photo positions are relative to this part's Bounds, not the whole table.
                parts.Add(new(group.Span, null, new(0, y, availableWidth, placement.Height), placement));
                y += placement.Height; WeftGrid.Measure(y);
            }
            else throw new ArgumentException("Tables inside cells are not supported.");
        }
        return new(availableWidth, y, Array.AsReadOnly(parts.ToArray()));
    }
}
