using Godot;
using Weft;
using static Weft.WeftLocale;

namespace Weft.View;

// Grammar 9 sections: numbered headings over a rule, each folding its section, and a contents box before the first of them.
// Fold state is the reader's and is not written anywhere.
public partial class WeftView
{
    private const float HeadingFoldWidth = 24, HeadingGap = 14, RuleGap = 4, ContentsPadding = 12, ContentsWidth = 460;
    private const int FoldFontSize = 18;
    private const string Open = "▾", Closed = "▸";
    private readonly HashSet<string> _closedHeadings = new();
    private readonly Dictionary<string, float> _headingTops = new();
    private bool _contentsClosed;
    private string? _jumpTo;
    public IReadOnlyList<WeftHeading> Outline { get; private set; } = Array.Empty<WeftHeading>();
    private static string Key(WeftHeading heading) => heading.Number + " " + heading.Text;
    public bool IsHeadingClosed(WeftHeading heading) => _closedHeadings.Contains(Key(heading));
    public void ToggleHeading(WeftHeading heading)
    { if (!_closedHeadings.Remove(Key(heading))) _closedHeadings.Add(Key(heading)); Refresh(); }

    // Shows a heading from the contents, opening the sections around it first.
    public void JumpToHeading(WeftHeading heading)
    {
        int target = Outline.ToList().IndexOf(heading);
        for (int i = 0; i < target; i++) if (WeftOutline.SectionEnd(Outline, i, int.MaxValue) > heading.BlockIndex) _closedHeadings.Remove(Key(Outline[i]));
        _jumpTo = Key(heading); Refresh();
    }
    private void FinishJump()
    {
        if (_jumpTo is not { } key) return;
        _jumpTo = null;
        if (!_headingTops.TryGetValue(key, out var top)) return;
        Callable.From(() =>
        {
            for (var node = GetParent(); node is not null; node = node.GetParent())
                if (node is ScrollContainer scroll) { scroll.ScrollVertical += (int)(GlobalPosition.Y + top - scroll.GlobalPosition.Y); return; }
        }).CallDeferred();
    }

    private double Heading(WeftParagraph paragraph, WeftHeading heading, double width, double y, WeftStyle style)
    {
        if (y > 0) y += HeadingGap;
        float indent = Editing ? 0 : HeadingFoldWidth;
        double height = MeasureParagraph(paragraph, width - indent, style, heading.Number);
        if (!Editing)
        {
            var fold = new Button { Name = "WeftHeadingFold" + heading.BlockIndex, Text = IsHeadingClosed(heading) ? Closed : Open, Flat = true, FocusMode = FocusModeEnum.None,
                Position = new(0, (float)y), Size = new(HeadingFoldWidth, (float)height), TooltipText = IsHeadingClosed(heading) ? T("Expand") : T("Collapse") };
            fold.AddThemeFontSizeOverride("font_size", FoldFontSize); fold.Pressed += () => ToggleHeading(heading); AddChild(fold);
        }
        _headingTops[Key(heading)] = (float)y;
        Paragraph(paragraph, new(indent, (float)y, (float)width - indent, (float)height), style, paragraph.Span, heading.Number);
        y += height + RuleGap;
        var rule = new Rect2(0, (float)y, (float)width, 1); _paint.Add(() => DrawRect(rule, WeftTheme.Current.Edge));
        return y + 1;
    }

    private void ConfigureContents(RichTextLabel label, double width, WeftStyle style)
    {
        Prepare(label, width, style); label.MetaUnderlined = false;
        for (int i = 0; i < Outline.Count; i++)
        {
            if (i > 0) label.Newline();
            var heading = Outline[i]; int depth = heading.Depth - 1;
            if (depth > 0) label.PushIndent(depth);
            label.PushMeta(i); label.PushColor(WeftTheme.Current.Accent); label.AddText(heading.Number + ". "); label.Pop();
            label.AddText(heading.Text); label.Pop();
            if (depth > 0) label.Pop();
        }
    }
    private double Contents(double width, double y, WeftStyle style)
    {
        Budget();
        float box = Math.Min((float)width, ContentsWidth), inner = box - ContentsPadding * 2, top = (float)y + ContentsPadding;
        var title = style with { FontSize = style.FontSize * 1.2, Bold = true };
        double titleHeight = Measure(T("Contents"), inner - HeadingFoldWidth, title), listHeight = 0;
        Text(T("Contents"), new(ContentsPadding, top, inner - HeadingFoldWidth, (float)titleHeight), title);
        var toggle = new Button { Name = "WeftContentsToggle", Text = _contentsClosed ? Closed : Open, Flat = true, FocusMode = FocusModeEnum.None,
            Position = new(box - ContentsPadding - HeadingFoldWidth, top), Size = new(HeadingFoldWidth, (float)titleHeight), TooltipText = _contentsClosed ? T("Expand contents") : T("Collapse contents") };
        toggle.AddThemeFontSizeOverride("font_size", FoldFontSize); toggle.Pressed += () => { _contentsClosed = !_contentsClosed; Refresh(); }; AddChild(toggle);
        if (!_contentsClosed)
        {
            Budget(); ConfigureContents(_measure!, inner, style); listHeight = Math.Max(1, _measure!.GetContentHeight());
            var label = new RichTextLabel { Name = "WeftContents", SelectionEnabled = true, MouseFilter = MouseFilterEnum.Pass };
            AddChild(label); ConfigureContents(label, inner, style);
            label.Position = new(ContentsPadding, top + (float)titleHeight + 6); label.Size = new(inner, (float)listHeight);
            label.MetaClicked += meta => JumpToHeading(Outline[meta.AsInt32()]);
            listHeight += 6;
        }
        var frame = new Rect2(0, (float)y, box, (float)(titleHeight + listHeight) + ContentsPadding * 2);
        _paint.Add(() => DrawRect(frame, WeftTheme.Current.Edge, false));
        return y + frame.Size.Y;
    }
}
