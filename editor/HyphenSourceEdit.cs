using Godot;
using Hyphen;

namespace Hyphen.Editor;

// The source view. An object written as commands gets a soft band with round ends under its line numbers. The band is a child
// layer over the editor, so the editor's own drawing cannot cover it, and it spans wrapped lines as one piece.
public partial class HyphenSourceEdit : CodeEdit
{
    private const float BandAlpha = .2f, SecondBandAlpha = .12f, ProblemAlpha = .13f, ProblemNumberAlpha = .35f;
    private const int BandRadius = 9;
    private readonly Control _bands = new() { Name = "HyphenObjectBands", MouseFilter = Control.MouseFilterEnum.Ignore, ClipContents = true };
    private IReadOnlyList<HyphenObject> _objects = [];
    private HashSet<int> _problemLines = [];
    private bool _styling;
    public IReadOnlyList<HyphenObject> Objects => _objects;
    public IReadOnlyCollection<int> ProblemLines => _problemLines;
    // An example on a help page: the same colours and font, selectable but not editable, as tall as its text.
    public bool Example { get; init; }

    public override void _Ready()
    {
        GuttersDrawLineNumbers = !Example; HighlightCurrentLine = !Example; ContextMenuEnabled = false; Editable = !Example; ScrollFitContentHeight = Example;
        DeselectOnFocusLossEnabled = false; DragAndDropSelectionEnabled = true; WrapMode = LineWrappingMode.Boundary;
        SyntaxHighlighter = new HyphenSyntax();
        AddChild(_bands, false, InternalMode.Front); _bands.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _bands.Draw += DrawBands; Resized += _bands.QueueRedraw; TextChanged += _bands.QueueRedraw;
        GetVScrollBar().ValueChanged += _ => _bands.QueueRedraw();
        Style(); ThemeChanged += Style;
    }
    public void ShowObjects(IReadOnlyList<HyphenObject> objects) { _objects = objects; _bands.QueueRedraw(); }
    public void ShowProblems(IEnumerable<int> lines) { _problemLines = lines.ToHashSet(); _bands.QueueRedraw(); }
    // Top and bottom of a run of lines, wrapped rows included, in this control's coordinates.
    private (float Top, float Bottom) Rows(int first, int last)
    {
        float height = GetLineHeight(), margin = GetThemeStylebox("normal").GetMargin(Side.Top);
        // The engine reports an error for the position of the very first line while lines wrap.
        double Top(int line) => line == 0 ? 0 : GetScrollPosForLine(line);
        return ((float)((Top(first) - ScrollVertical) * height) + margin, (float)((Top(last) + GetLineWrapCount(last) + 1 - ScrollVertical) * height) + margin);
    }
    private bool OnScreen(int first, int last) => last >= GetFirstVisibleLine() && first <= GetFirstVisibleLine() + GetVisibleLineCount() + 1 && last < GetLineCount();
    // The bands of the objects on screen.
    public IEnumerable<(HyphenObject Object, Rect2 Rect)> Bands()
    {
        float gutter = GetTotalGutterWidth();
        foreach (var item in _objects.Where(o => OnScreen(o.FirstLine, o.LastLine)))
        {
            var (top, bottom) = Rows(item.FirstLine, item.LastLine);
            yield return (item, new Rect2(2, top + 1, gutter - 4, bottom - top - 2));
        }
    }
    // The text rows of the lines with an error on screen.
    public IEnumerable<Rect2> ProblemRows()
    {
        float gutter = GetTotalGutterWidth(), right = Size.X - (GetVScrollBar().Visible ? GetVScrollBar().Size.X : 0);
        foreach (var line in _problemLines.Where(l => OnScreen(l, l)))
        {
            var (top, bottom) = Rows(line, line);
            yield return new Rect2(gutter, top, Math.Max(0, right - gutter), bottom - top);
        }
    }
    private void DrawBands()
    {
        foreach (var (item, rect) in Bands()) Band(rect, HyphenPalette.Of(item.Kind) with { A = item.Second ? SecondBandAlpha : BandAlpha });
        foreach (var row in ProblemRows())
        {
            _bands.DrawRect(row, HyphenPalette.Error with { A = ProblemAlpha });
            Band(new(2, row.Position.Y + 1, row.Position.X - 4, row.Size.Y - 2), HyphenPalette.Error with { A = ProblemNumberAlpha });
        }
    }
    private void Band(Rect2 rect, Color color)
    {
        var box = new StyleBoxFlat { BgColor = color }; box.SetCornerRadiusAll(BandRadius); _bands.DrawStyleBox(box, rect);
    }
    // Applying an override sends the theme change again.
    private void Style()
    {
        if (_styling) return; _styling = true;
        var box = new StyleBoxFlat { BgColor = HyphenPalette.Editor, ContentMarginLeft = Example ? 10 : 0, ContentMarginRight = 4, ContentMarginTop = 4, ContentMarginBottom = 4 };
        AddThemeStyleboxOverride("normal", box); AddThemeStyleboxOverride("read_only", box); AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        AddThemeColorOverride("background_color", HyphenPalette.Editor); AddThemeColorOverride("font_color", HyphenPalette.Text); AddThemeColorOverride("font_readonly_color", HyphenPalette.Text);
        AddThemeColorOverride("line_number_color", HyphenPalette.LineNumber); AddThemeColorOverride("current_line_color", HyphenPalette.CurrentLine);
        AddThemeColorOverride("selection_color", HyphenPalette.Selection); AddThemeColorOverride("caret_color", HyphenPalette.Text);
        AddThemeColorOverride("word_highlighted_color", HyphenPalette.Selection with { A = .4f });
        AddThemeConstantOverride("line_spacing", 5); AddThemeFontOverride("font", HyphenPalette.Mono); HyphenHost.Current.SetFontSize(this, HyphenHost.Current.SmallFontSize);
        (SyntaxHighlighter as HyphenSyntax)?.ClearHighlightingCache();
        _styling = false;
    }
}
