using Godot;
using Weft;

namespace Weft.View;

// Grammar 7 body text: one label per paragraph block, styled pieces pushed as literal text.
public partial class WeftView
{
    private static readonly double[] HeadingScale = [1, 1.75, 1.4, 1.2, 1.1, 1.05, 1];

    private static WeftStyle BlockStyle(WeftParagraph paragraph, WeftStyle style)
    {
        var block = paragraph.Alignment is { } alignment ? style with { Alignment = alignment } : style;
        return paragraph.Kind == WeftParagraphKind.Heading ? block with { FontSize = Math.Min(512, block.FontSize * HeadingScale[paragraph.Lines[0].Level]), Bold = true } : block;
    }

    // `number` leads a numbered heading; it is the outline's, not the document's text.
    private void ConfigureParagraph(RichTextLabel label, WeftParagraph paragraph, double width, WeftStyle style, string? number = null)
    {
        var block = BlockStyle(paragraph, style);
        Prepare(label, width, block); label.MetaUnderlined = LinkUnderline;
        if (number is not null) { label.PushColor(WeftTheme.Current.Accent); label.AddText(number + ". "); label.Pop(); }
        for (int index = 0; index < paragraph.Lines.Count; index++)
        {
            var line = paragraph.Lines[index];
            if (index > 0) label.Newline();
            int pushed = 0;
            if (paragraph.Kind == WeftParagraphKind.List) { label.PushIndent(line.Level); pushed++; label.AddText(line.Marker + " "); }
            else if (paragraph.Kind == WeftParagraphKind.Quote) { label.PushIndent(1); label.PushColor(WeftTheme.Current.MutedText); pushed += 2; }
            foreach (var run in line.Runs) AddRun(label, run, block);
            for (; pushed > 0; pushed--) label.Pop();
        }
    }

    private void AddRun(RichTextLabel label, WeftRun run, WeftStyle block)
    {
        if (run.Note is not null) { AddNoteMark(label, run, block); return; }
        var s = WeftStyles.Resolve(block, run.Style); int pushed = 0;
        void Push(Action push) { push(); pushed++; }
        if (run.Style.FontSize is { } size) Push(() => label.PushFontSize(WeftTheme.Current.FontSize((int)Math.Round(size))));
        if (run.Link is { } link) Push(() => label.PushMeta(link.Start));
        if (run.Style.TextColor is { } color) Push(() => label.PushColor(ColorOf(color)));
        else if (run.Link is not null) Push(() => label.PushColor(WeftTheme.Current.Accent));
        if (run.Style.Background is { } background && background != 0) Push(() => label.PushBgcolor(ColorOf(background)));
        if (s.Bold && s.Italic && !(block.Bold && block.Italic)) Push(label.PushBoldItalics);
        else if (s.Bold && !block.Bold) Push(label.PushBold);
        else if (s.Italic && !block.Italic) Push(label.PushItalics);
        if (s.Underline && !block.Underline) Push(label.PushUnderline);
        if (s.Strikethrough && !block.Strikethrough) Push(label.PushStrikethrough);
        label.AddText(run.Text);
        for (; pushed > 0; pushed--) label.Pop();
    }

    private double MeasureParagraph(WeftParagraph paragraph, double width, WeftStyle style, string? number = null)
    {
        // A blank run is a paragraph gap: half a line, then one full line for each extra blank line.
        if (paragraph.Kind == WeftParagraphKind.Blank) return Measure(WeftTheme.Current.LineSample, width, style) * (paragraph.Lines.Count - 0.5);
        Budget(); ConfigureParagraph(_measure!, paragraph, width, style, number);
        return Math.Max(1, _measure!.GetContentHeight());
    }

    private void Paragraph(WeftParagraph paragraph, Rect2 bounds, WeftStyle style, WeftSpan source, string? number = null)
    {
        if (paragraph.Kind == WeftParagraphKind.Blank) return;
        Budget();
        var label = new RichTextLabel { SelectionEnabled = true, MouseFilter = MouseFilterEnum.Pass };
        AddChild(label); ConfigureParagraph(label, paragraph, bounds.Size.X, style, number);
        label.Position = bounds.Position; label.Size = bounds.Size;
        if (paragraph.Kind == WeftParagraphKind.Quote)
        {
            var bar = new Rect2(bounds.Position, new(3, bounds.Size.Y));
            _paint.Add(() => DrawRect(bar, WeftTheme.Current.Edge));
        }
        InspectText(label, BlockStyle(paragraph, style), source, bounds.Size.X); Editable(label, source);
        var links = paragraph.Runs.Where(r => r.Link is not null).ToArray(); RememberMarks(paragraph, label);
        foreach (var run in links) _links[run.Text] = new("link", run.Text, run.Link!.Value, Array.Empty<WeftAttribute>(), run.Link.Value, null);
        if (links.Length > 0 || paragraph.Runs.Any(r => r.Note is not null))
            label.MetaClicked += meta =>
            {
                if (Editing || PressNote(meta) || links.FirstOrDefault(r => r.Link!.Value.Start == meta.AsInt32()) is not { } run) return;
                LinkActivated?.Invoke(new("link", run.Text, run.Link!.Value, Array.Empty<WeftAttribute>(), run.Link.Value, null));
            };
    }

    // Grammar 7 cell and caption values carry pieces; older values keep their single style.
    private double MeasureElement(WeftElement element, double width, WeftStyle style) => element.Runs is { } runs
        ? MeasureParagraph(WeftParagraph.FromRuns(runs, element.ValueSpan), width, style) : Measure(element.Value, width, style);

    private void ElementText(WeftElement element, Rect2 bounds, WeftStyle style, WeftSpan source)
    {
        if (element.Runs is { } runs) Paragraph(WeftParagraph.FromRuns(runs, element.ValueSpan), bounds, style, source);
        else Text(element.Value, bounds, style, source);
    }
}
