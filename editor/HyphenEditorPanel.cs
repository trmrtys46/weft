using Godot;
using Hyphen;
using Weft;
using Weft.View;
using static Weft.WeftLocale;

namespace Hyphen.Editor;

/// <summary>Standalone source/preview panel. The host owns persistence and snapshot-specific asset bindings.</summary>
public partial class HyphenEditorPanel : VBoxContainer
{
    private const double PreviewDelay = .25;
    public HyphenSourceEdit SourceEdit { get; } = new() { Name = "WeftSource", CustomMinimumSize = new(0, 180), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
    // An author sees folding rows work in the preview, whatever the reader's setting.
    public WeftView Preview { get; } = new() { Name = "WeftPreview", SizeFlagsHorizontal = SizeFlags.ExpandFill, Folding = true };
    public ItemList Issues { get; } = new() { Name = "WeftIssues", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly HSplitContainer _split = new() { Name = "HyphenSplit", SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly Godot.Timer _previewTimer = new() { OneShot = true, WaitTime = PreviewDelay };
    private readonly List<WeftSpan?> _locations = new();
    private WeftResult? _snapshot;
    private string _previewText = "";
    private int _version = WeftParser.CurrentVersion;
    private bool _built;
    private Func<WeftResult, Func<WeftElement, Texture2D?>?>? _images;
    // For text that stands for something larger: what the preview shows, with the style it is shown in. Such a preview is not the
    // source, so its screen offers no direct editing.
    public Func<string, string>? PreviewText { get; set; }
    public WeftStylePatch? PreviewStyle { get; set; }
    // Proportionally scrolls the preview alongside the source in side-by-side mode.
    public bool SyncScroll { get; set; } = true;
    public event Action? SourceChanged;
    public event Action<WeftResult, WeftElement>? LinkRequested;
    public WeftResult? PreviewSnapshot => _snapshot;
    public bool PreviewIsCurrent => _snapshot is not null && SourceEdit.Text == _previewText;

    public override void _Ready()
    {
        if (_built) return;
        _built = true;
        AddThemeConstantOverride("separation", 0);
        BuildToolbar();
        AddChild(_split); _split.AddChild(SourceEdit);
        var scroll = new ScrollContainer { Name = "HyphenPreviewScroll", CustomMinimumSize = new(0, 180), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _split.AddChild(scroll); scroll.AddChild(Preview);
        var sourceBar = SourceEdit.GetVScrollBar();
        var previewBar = scroll.GetVScrollBar();
        sourceBar.ValueChanged += value =>
        {
            if (!SyncScroll || Mode != HyphenMode.Split) return;
            double sourceMax = sourceBar.MaxValue - sourceBar.Page;
            double previewMax = previewBar.MaxValue - previewBar.Page;
            if (sourceMax <= 0 || previewMax <= 0) return;
            scroll.ScrollVertical = (int)Math.Round(Math.Clamp(value / sourceMax, 0, 1) * previewMax);
        };
        BuildStatusBar(); AddChild(_previewTimer);
        _previewTimer.Timeout += RefreshPreview;
        SourceEdit.TextChanged += DraftChanged;
        SourceEdit.TextSet += DraftChanged;
        SourceEdit.CaretChanged += ShowCaret;
        Preview.LayoutUpdated += UpdateIssues;
        Preview.LinkActivated += element => { if (PreviewIsCurrent) LinkRequested?.Invoke(_snapshot!, element); };
        Issues.ItemSelected += index => SelectIssue((int)index);
        InitializeEditing(scroll);
        RefreshPreview();
    }

    public void SetSource(string source, int version = WeftParser.CurrentVersion,
        Func<WeftResult, Func<WeftElement, Texture2D?>?>? images = null, IEnumerable<WeftBoundReference>? bindings = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        _version = version; _images = images; _snapshot = null; ClearIssues();
        _syncing = true; SourceEdit.Text = source; _syncing = false;
        ResetDraft(source, version, bindings);
        if (Draft.Source != SourceEdit.Text)
        {
            if (source.Replace("\r\n", "\n") == SourceEdit.Text)
            {
                for (int i = source.Length - 1; i >= 0; i--)
                    if (source[i] == '\r' && i + 1 < source.Length && source[i + 1] == '\n') Draft.Replace(new(i, 1), "");
            }
            else Draft.SetText(SourceEdit.Text);
            Draft.ClearHistory();
            if (_built) UpdateTools();
        }
        if (_built) RefreshPreview();
    }

    public void RefreshPreview()
    {
        if (!_built) return;
        // HyphenDraft owns the undo history; do not rewrite SourceEdit while previewing.
        _previewTimer.Stop();
        _previewText = SourceEdit.Text;
        _snapshot = WeftParser.Parse(_previewText, _version);
        ClearIssues(); ShowMessage("");
        SourceEdit.ShowObjects(HyphenOutline.Objects(_snapshot));
        var shown = _snapshot.IsValid && PreviewText is { } text ? WeftParser.Parse(text(_previewText), _version) : _snapshot;
        Preview.SetDocument(shown, shown.IsValid ? _images?.Invoke(shown) : null, PreviewStyle);
        UpdateIssues(); ShowCaret();
    }

    // The counts and red lines stay until the next result, so they do not blink while typing.
    private void ClearIssues() { Issues.Clear(); _locations.Clear(); }

    private void DraftChanged()
    {
        if (_syncing) return;
        TrackSource();
        if (PreviewIsCurrent) return;
        ClearIssues(); _previewTimer.Start(); ShowCaret(); SourceChanged?.Invoke();
    }

    private void UpdateIssues()
    {
        if (!PreviewIsCurrent) return;
        ClearIssues();
        void Add(string text, WeftSpan? span)
        {
            if (_locations.Count >= 256) return;
            int index = Issues.AddItem(text); Issues.SetItemTooltip(index, text); _locations.Add(span);
        }
        foreach (var error in _snapshot!.Diagnostics) Add(F("Error: {0}", error.Message), error.Span);
        if (_snapshot.IsValid && Preview.DisplayError is { } failure) Add(F("Display error: {0}", failure), null);
        // Notices point into the previewed text, which is not this source.
        var notices = PreviewText is null ? Preview.LayoutNotices : [];
        foreach (var notice in notices) Add(F("Warning: {0} {1}", notice.Message, notice.Suggestion), notice.Source);
        ShowCounts(_snapshot.Diagnostics.Count + (_snapshot.IsValid && Preview.DisplayError is not null ? 1 : 0), notices.Count);
        SourceEdit.ShowProblems(HyphenOutline.ErrorLines(_snapshot));
    }

    public void SelectIssue(int index)
    {
        if (!PreviewIsCurrent || index < 0 || index >= _locations.Count || _locations[index] is not { } span) return;
        (int Line, int Column) Position(int offset)
        {
            offset = Math.Clamp(offset, 0, _previewText.Length);
            int line = 0, start = 0;
            for (int i = 0; i < offset; i++) if (_previewText[i] == '\n') { line++; start = i + 1; }
            // Godot columns are Unicode code points; parser spans are UTF-16 code units.
            int column = _previewText[start..offset].EnumerateRunes().Count();
            return (line, column);
        }
        _problemPopup.Hide();
        if (Mode is not (HyphenMode.Source or HyphenMode.Split)) ShowSource();
        var from = Position(span.Start); var to = Position(span.Start + span.Length);
        SourceEdit.GrabFocus(); SourceEdit.Deselect(); SourceEdit.SetCaretLine(from.Line); SourceEdit.SetCaretColumn(from.Column);
        if (span.Length > 0) SourceEdit.Select(from.Line, from.Column, to.Line, to.Column);
        SourceEdit.CenterViewportToCaret();
    }
}
