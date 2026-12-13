using Godot;
using Weft;
using static Weft.WeftLocale;

namespace Weft.View;

/// <summary>Read-only, host-fed view. Owns no world state, asset files or textures.</summary>
public partial class WeftView : Control
{
    private WeftResult? _document;
    public string Source => _document?.Source ?? "";
    private Func<WeftElement, Texture2D?>? _images;
    private WeftStylePatch _style = new();
    private readonly List<Action> _paint = new();
    private readonly Dictionary<WeftSpan, Texture2D?> _textures = new();
    private RichTextLabel? _measure;
    private bool _pending;
    private float _width = -1;
    private int _operations;
    public string? DisplayError { get; private set; }
    public bool Editing { get; set; }
    // Fold rows behind their toggles (the reader's choice, a host setting); otherwise, and while editing, every row shows.
    public bool Folding { get; set; }
    // Inside each table cell, and between blocks; a host that stacks tables into one surface tightens both.
    public Vector2 CellPadding { get; set; } = new(8, 8);
    public const float TableFrameWidth = 2;
    public float BlockGap { get; set; } = 8;
    // Keeps body text and notes off the edges, where a host frames the whole view.
    public float TextInset { get; set; }
    // Centres a cell's content in a taller row (a key beside a long value, a note beside a picture).
    public bool CenterCells { get; set; }
    public bool LinkUnderline { get; set; } = true;
    private float FoldToggleHeight => 18 + 2 * CellPadding.Y;
    // The folds now open, by the host's stable key where it gives one; otherwise by their place in the text.
    public ISet<Guid> OpenFolds { get; set; } = new HashSet<Guid>();
    public Func<WeftTable, WeftFold, Guid>? FoldKey { get; set; }
    private Guid KeyOf(WeftTable table, WeftFold fold) => FoldKey?.Invoke(table, fold) ?? new Guid(table.Span.Start, (short)fold.FirstRow, 0, new byte[8]);
    // A picture was pressed; while no host listens, pictures take no input.
    public event Action<WeftElement>? PhotoActivated;
    private readonly Dictionary<string, WeftElement> _photos = new();
    // The picture named `value` as if pressed, where the document shows it.
    internal bool ActivatePhoto(string value)
    {
        if (!_photos.TryGetValue(value, out var element)) return false;
        PhotoActivated?.Invoke(element); return true;
    }
    private readonly Dictionary<WeftSpan, Rect2> _textAreas = new();
    public bool TryGetTextBounds(WeftSpan span, out Rect2 bounds) => _textAreas.TryGetValue(span, out bounds);
    public event Action<WeftSpan, Rect2>? TextActivated;
    private void Editable(RichTextLabel label, WeftSpan span)
    {
        _textAreas[span] = label.GetRect();
        label.GuiInput += input => {
            if (Editing && input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: true })
            { TextActivated?.Invoke(span, label.GetRect()); AcceptEvent(); }
        };
    }

    public void SetDocument(WeftResult document, Func<WeftElement, Texture2D?>? images = null, WeftStylePatch? style = null)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _images = images; _style = style ?? new(); Refresh();
    }

    // Call when the host publishes a newly loaded image or changes style layers.
    public void Refresh()
    {
        if (_pending || !IsInsideTree()) return;
        _pending = true; Callable.From(Rebuild).CallDeferred();
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Pass;
        Resized += () => { if (!Mathf.IsEqualApprox(Size.X, _width)) Refresh(); };
        ThemeChanged += Refresh;
        Refresh();
    }

    private static Color ColorOf(uint argb) => new(((argb >> 16) & 255) / 255f, ((argb >> 8) & 255) / 255f, (argb & 255) / 255f, (argb >> 24) / 255f);
    private static Rect2 Rect(WeftRectangle r, Vector2 origin) => new(origin + new Vector2((float)r.X, (float)r.Y), new((float)r.Width, (float)r.Height));
    private WeftStyle Styled(WeftElement e, WeftStyle parent) => WeftStyles.Resolve(parent, WeftStyles.FromElement(e, _document!.Version));

    private static void Prepare(RichTextLabel label, double width, WeftStyle style)
    {
        label.Clear(); label.BbcodeEnabled = false; label.Threaded = false;
        label.ScrollActive = false; label.FitContent = false;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.Size = new((float)Math.Max(1, width), 1);
        label.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        label.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        var theme = WeftTheme.Current;
        if (theme.BoldFont is { } bold && label.GetThemeFont("bold_font") != bold)
        {
            label.AddThemeFontOverride("bold_font", bold);
            if (theme.BoldItalicFont is { } boldItalic) label.AddThemeFontOverride("bold_italics_font", boldItalic);
        }
        // The paragraph opens first: pushed after other tags it starts a new line and leaves a blank one above the text.
        label.PushParagraph(style.Alignment switch { WeftAlignment.Center => HorizontalAlignment.Center, WeftAlignment.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Left });
        label.PushFontSize(WeftTheme.Current.FontSize((int)Math.Round(style.FontSize)));
        label.PushColor(ColorOf(style.TextColor));
        if (style.Bold && style.Italic) label.PushBoldItalics();
        else if (style.Bold) label.PushBold();
        else if (style.Italic) label.PushItalics();
        if (style.Underline) label.PushUnderline();
        if (style.Strikethrough) label.PushStrikethrough();
    }

    private void Configure(RichTextLabel label, string text, double width, WeftStyle style)
    {
        Prepare(label, width, style);
        label.AddText(text); // Literal source never becomes Godot BBCode.
    }

    private double Measure(string text, double width, WeftStyle style)
    {
        Budget();
        Configure(_measure!, text, width, style);
        return Math.Max(1, _measure!.GetContentHeight());
    }

    private void Text(string text, Rect2 bounds, WeftStyle style, WeftSpan? source = null)
    {
        Budget();
        var label = new RichTextLabel { SelectionEnabled = true, MouseFilter = MouseFilterEnum.Pass };
        AddChild(label); Configure(label, text, bounds.Size.X, style);
        label.Position = bounds.Position; label.Size = bounds.Size;
        if (source is { } span) { InspectText(label, style, span, bounds.Size.X); Editable(label, span); }
    }

    private Texture2D? Texture(WeftElement e)
    {
        if (!_textures.TryGetValue(e.ValueSpan, out var texture))
        {
            texture = _images?.Invoke(e);
            if (texture is not null && (!GodotObject.IsInstanceValid(texture) || texture.GetWidth() <= 0 || texture.GetHeight() <= 0)) texture = null;
            _textures[e.ValueSpan] = texture;
        }
        return texture;
    }
    private WeftImageSize ImageSize(WeftElement e) => Texture(e) is { } t ? new(t.GetWidth(), t.GetHeight()) : new(160, 100);

    private void Frame(Rect2 rect, WeftStyle style, bool table = false)
    {
        Budget();
        _paint.Add(() => {
            if (style.Background != 0) DrawRect(rect, ColorOf(style.Background));
            if (style.BorderColor != 0 || table) DrawRect(rect, style.BorderColor != 0 ? ColorOf(style.BorderColor) : WeftTheme.Current.Edge, false);
        });
    }

    // The line around a whole table, inside its bounds and over the cells' own edges.
    private void TableFrame(Rect2 table, Color color)
    {
        Budget(); var line = table.Grow(-TableFrameWidth / 2);
        _paint.Add(() => DrawRect(line, color, false, TableFrameWidth));
    }

    private void Group(WeftGroup group, WeftGroupPlacement layout, Vector2 origin, WeftStyle style)
    {
        foreach (var cell in layout.Cells)
        {
            var element = group.Elements[cell.ElementIndex]; var texture = Texture(element);
            var frame = Rect(cell.Photo.Frame, origin);
            var border = frame;
            if (texture is not null)
            {
                var destination = Rect(cell.Photo.Destination, origin); var source = Rect(cell.Photo.Source, Vector2.Zero);
                _paint.Add(() => DrawTextureRectRegion(texture, destination, source));
                // Without pad, hug the drawn picture so contain letterboxing leaves no gap inside the border.
                if (!WeftPhotoLayout.HasPadding(element)) border = destination;
            }
            else { _paint.Add(() => DrawRect(frame, WeftTheme.Current.Selection)); Text(F("No image: {0}", element.Value), frame, style); }
            Frame(border, Styled(element, style) with { Background = 0 });
            if (texture is not null && PhotoActivated is not null)
            {
                _photos[element.Value] = element;
                var hit = new Control { Position = border.Position, Size = border.Size, MouseDefaultCursorShape = CursorShape.PointingHand };
                hit.GuiInput += input => { if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) { PhotoActivated?.Invoke(element); hit.AcceptEvent(); } };
                AddChild(hit);
            }
            if (cell.Caption is { } caption)
            {
                var e = group.Elements.First(e => e.Kind == "caption" && e.OwnerIndex == cell.ElementIndex);
                ElementText(e, Rect(caption, origin), Styled(e, style), e.Span);
            }
        }
    }

    private void FoldToggle(WeftTable table, WeftFoldToggle toggle, Rect2 bounds, WeftStyle style)
    {
        Budget(); Frame(bounds, style with { Background = 0 }, true);
        var button = new Button { Name = $"WeftFold{table.Span.Start}_{toggle.Fold.FirstRow}", Text = WeftTheme.Current.FoldToggleText, ThemeTypeVariation = WeftTheme.Current.FoldToggleVariation,
            ToggleMode = true, ButtonPressed = toggle.Open, Position = bounds.Position, Size = bounds.Size };
        var key = KeyOf(table, toggle.Fold);
        button.Toggled += open => { if (open) OpenFolds.Add(key); else OpenFolds.Remove(key); Refresh(); };
        AddChild(button);
    }

    private void ClearDisplay()
    {
        foreach (var child in GetChildren()) { if (child.HasMeta("hyphen_overlay")) continue; RemoveChild(child); child.QueueFree(); }
        _paint.Clear(); _textures.Clear(); _textAreas.Clear(); _links.Clear(); _photos.Clear(); ClearNotes(); _measure = null;
    }

    private void Budget()
    {
        if (++_operations > 16384) throw new InvalidOperationException(T("The display limit was reached. Split the document."));
    }

    private void Rebuild()
    {
        _pending = false;
        // Before the first layout there is no width to measure with; Resized comes back here.
        if (!IsInsideTree() || _document is null || Size.X <= 1) return;
        ClearDisplay(); ResetNotices(); _operations = 0; _width = Size.X; DisplayError = null;
        Outline = WeftOutline.Of(_document); _headingTops.Clear(); ReadNotes();
        double width = Math.Max(1, Size.X), y = 0;
        _measure = new RichTextLabel { Visible = false }; AddChild(_measure);
        var color = WeftTheme.Current.Text;
        var style = WeftStyles.Resolve(new WeftStyle(TextColor: 0xff000000u | (uint)(color.R8 << 16) | (uint)(color.G8 << 8) | (uint)color.B8), _style);
        try
        {
            if (!_document.IsValid) throw new InvalidOperationException(F("Grammar errors: {0}", string.Join(" / ", _document.Diagnostics.Take(3).Select(d => d.Message))));
            bool contents = Editing || Outline.Count < 2; int shownFrom = 0, nextHeading = 0;
            for (int index = 0; index < _document.Blocks.Count && NotesShown != WeftNotesShown.Only; index++)
            {
                if (index < shownFrom) continue;
                while (nextHeading < Outline.Count && Outline[nextHeading].BlockIndex < index) nextHeading++;
                if (nextHeading < Outline.Count && Outline[nextHeading].BlockIndex == index)
                {
                    var heading = Outline[nextHeading];
                    if (!contents) { y = Contents(width, y, style) + BlockGap; contents = true; }
                    y = Heading((WeftParagraph)_document.Blocks[index], heading, width, y, style) + BlockGap;
                    if (!Editing && IsHeadingClosed(heading)) shownFrom = WeftOutline.SectionEnd(Outline, nextHeading, _document.Blocks.Count);
                    continue;
                }
                var origin = new Vector2(0, (float)y);
                var inset = new Vector2(TextInset, (float)y); double inner = Math.Max(1, width - TextInset * 2);
                switch (_document.Blocks[index])
                {
                    case WeftLink link:
                        double linkHeight = MeasureLink(link.Element, inner, style);
                        Link(link.Element, new(inset, new((float)inner, (float)linkHeight)), style); y += linkHeight; break;
                    case WeftParagraph paragraph:
                        double paragraphHeight = MeasureParagraph(paragraph, inner, style);
                        Paragraph(paragraph, new(inset, new((float)inner, (float)paragraphHeight)), style, paragraph.Span); y += paragraphHeight; break;
                    case WeftText text:
                        double height = Measure(text.Text, inner, style);
                        Text(text.Text, new(inset, new((float)inner, (float)height)), style, text.Span); y += height; break;
                    case WeftGroup group:
                        var layout = WeftGroupLayout.Calculate(_document, index, width, ImageSize, (e, w) => MeasureElement(e, w, Styled(e, style)));
                        Group(group, layout, origin, style); y += layout.Height; break;
                    case WeftTable source:
                        var bodies = new Dictionary<WeftSpan, (WeftCellPlacement Body, WeftStyle Style, Vector2 Pad)>();
                        var padding = WeftTableLayout.Padding(source) is { } written ? new Vector2((float)written, (float)written) : CellPadding;
                        var table = WeftTableLayout.CalculateContent(_document, index, width, (cell, w) => {
                            var s = Styled(cell.Content, style); var pad = new Vector2((float)Math.Min(padding.X, w / 4), padding.Y);
                            var body = WeftCellLayout.Calculate(_document, cell, Math.Max(1, w - pad.X * 2),
                                (text, inner) => Measure(text, inner, s), ImageSize, (e, inner) => MeasureElement(e, inner, Styled(e, s)),
                                (e, inner) => MeasureLink(e, inner, s), (p, inner) => MeasureParagraph(p, inner, s));
                            bodies[cell.Content.Span] = (body, s, pad); return body.Height + pad.Y * 2;
                        }, Folding && !Editing ? fold => OpenFolds.Contains(KeyOf(source, fold)) : null, FoldToggleHeight);
                        origin.X += (float)table.X;
                        foreach (var toggle in table.Toggles) FoldToggle(source, toggle, Rect(toggle.Bounds, origin), style);
                        foreach (var placed in table.Cells)
                        {
                            var (body, s, pad) = bodies[placed.Cell.Content.Span]; var rect = Rect(placed.Bounds, origin);
                            InspectCell(placed.Cell.Content.Span, body.Height);
                            Frame(rect, s, true); Decoration(placed.Cell.Content, rect);
                            var room = Mathf.Max(0, rect.Size.Y - pad.Y * 2 - (float)body.Height);
                            var inside = rect.Position + pad + new Vector2(0, room * (float)WeftTableLayout.VerticalPlace(placed.Cell, CenterCells ? .5 : 0));
                            foreach (var part in body.Parts)
                            {
                                var bounds = Rect(part.Bounds, inside);
                                if (part.Paragraph is { } styled) Paragraph(styled, bounds, s, part.Source);
                                else if (part.Text is { } value) Text(value, bounds, s, part.Source);
                                else if (part.Link is { } linked) Link(linked, bounds, s);
                                else if (part.Photos is { } photos)
                                    Group(placed.Cell.Body.OfType<WeftGroup>().First(g => g.Span == part.Source), photos, bounds.Position, s);
                            }
                        }
                        if (source.Attributes.FirstOrDefault(a => a.Name == "frm") is { } frame) TableFrame(new(origin, new((float)table.Width, (float)table.Height)), new Color(frame.Value));
                        y += table.Height; break;
                }
                y += BlockGap;
            }
            if (!Editing && NotesShown != WeftNotesShown.Elsewhere && _notes.Count > 0) y = NoteList(width, y, style);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            DisplayError = error.Message; ClearDisplay(); ResetNotices();
            _measure = new RichTextLabel { Visible = false }; AddChild(_measure);
            string fallback = DisplayError + "\n\n" + _document.Source[..Math.Min(_document.Source.Length, 16384)];
            if (_document.Source.Length > 16384) fallback += T("\n… rest of the source not shown");
            _operations = 0; y = Measure(fallback, width, style); Text(fallback, new(0, 0, (float)width, (float)y), style);
        }
        CustomMinimumSize = new(0, (float)y); QueueRedraw();
        LayoutNotices = Array.AsReadOnly(_notices.ToArray()); LayoutUpdated?.Invoke(); FinishJump(); FinishReturn();
    }

    public override void _Draw() { foreach (var paint in _paint) paint(); }
}
