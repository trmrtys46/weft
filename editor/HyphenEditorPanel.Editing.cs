using Godot;
using Hyphen;
using Weft;

namespace Hyphen.Editor;

public enum HyphenMode { Edit, Source, Split, Preview }

public partial class HyphenEditorPanel
{
    public HyphenDraft Draft { get; private set; } = new("", WeftParser.CurrentVersion);
    public HyphenMode Mode { get; protected set; } = HyphenMode.Split;
    public TextEdit? VisualInput { get; private set; }
    private ScrollContainer? _previewScroll;
    private HyphenTarget? _selected;
    private int _selectedIndex = -1;
    private long _selectedRevision;
    private long _lastTypeMs;
    private bool _syncing;
    private readonly Dictionary<HyphenMode, Button> _modes = new();
    private Button _undo = null!, _redo = null!;

    private void InitializeEditing(ScrollContainer scroll)
    {
        _previewScroll = scroll;
        Preview.TextActivated += BeginVisual;
        Preview.LayoutUpdated += () => {
            if (Mode == HyphenMode.Edit && _snapshot is { IsValid: false }) ShowSource();
            if (VisualInput is not null && _selected is not null && Preview.TryGetTextBounds(_selected.Span, out var bounds))
            { VisualInput.Position = bounds.Position; VisualInput.Size = new(bounds.Size.X, Math.Max(bounds.Size.Y, 42)); VisualInput.MoveToFront(); }
        };
        ApplyMode(); UpdateTools();
    }
    private void ResetDraft(string source, int version, IEnumerable<WeftBoundReference>? bindings = null)
    { CancelVisual(); Draft = new(source, version, bindings); _selected = null; _selectedIndex = -1; _lastTypeMs = 0; if (_built) UpdateTools(); }
    private void TrackSource()
    {
        if (_syncing) return;
        long now = System.Environment.TickCount64;
        bool burst = now - _lastTypeMs < 1000;
        _lastTypeMs = now;
        try { Draft.SetText(SourceEdit.Text, burst); SourceEdit.ClearUndoHistory(); }
        catch (ArgumentException error) { ShowMessage(error.Message); }
        _selected = null; if (_built) UpdateTools();
    }
    private void UpdateTools()
    {
        _undo.Disabled = !Draft.CanUndo; _redo.Disabled = !Draft.CanRedo;
        foreach (var (mode, button) in _modes) button.SetPressedNoSignal(mode == Mode);
        bool source = Mode is HyphenMode.Source or HyphenMode.Split, element = _selected?.Element is not null;
        foreach (var button in _inlineTools) button.Disabled = !InlineReady && !(element && (button.Name == "HyphenBold" || button.Name == "HyphenItalic" || button.Name == "HyphenUnderline"));
        foreach (var button in _objectTools) button.Disabled = !InlineReady && !element;
        _headingMenu.Disabled = !InlineReady;
        _sizeMenu.Disabled = _textColor.Disabled = _backColor.Disabled = !InlineReady && !element;
        _tableMenu.Disabled = _tableFrame.Disabled = !source;
        _cellAlign.Disabled = !source && !(Mode == HyphenMode.Edit && _selected is not null);
    }
    private void ApplyMode()
    {
        SourceEdit.Visible = Mode is HyphenMode.Source or HyphenMode.Split;
        if (_previewScroll is not null) _previewScroll.Visible = Mode != HyphenMode.Source;
        Preview.Editing = Mode == HyphenMode.Edit;
        UpdateTools();
    }
    private void ShowSource() { CancelVisual(); Mode = HyphenMode.Source; ApplyMode(); }
    public void SwitchMode(HyphenMode mode)
    {
        if (!CommitVisual()) return;
        if (mode == HyphenMode.Edit && !WeftParser.Parse(SourceEdit.Text, _version).IsValid)
        { ShowSource(); RefreshPreview(); return; }
        Mode = mode; ApplyMode(); RefreshPreview();
    }
    private void FinishInput(Action action)
    {
        if (HyphenHost.Current.FinishInput(GetWindow(), action)) return;
        if (SourceEdit.HasImeText()) SourceEdit.ApplyIme();
        if (VisualInput?.HasImeText() == true) VisualInput.ApplyIme();
        action();
    }
    public override void _Input(InputEvent input)
    {
        var focus = GetViewport().GuiGetFocusOwner();
        if (focus is null || !IsAncestorOf(focus)) return;
        if (input is not InputEventKey { Pressed: true, Echo: false } key || !(key.CtrlPressed || key.MetaPressed)) return;
        if (key.Keycode is not (Key.Z or Key.Y or Key.B or Key.I or Key.U or Key.K) || SourceEdit.HasImeText() || VisualInput?.HasImeText() == true) return;
        if (key.Keycode == Key.Z && key.ShiftPressed || key.Keycode == Key.Y) RedoDraft();
        else if (key.Keycode == Key.Z) UndoDraft();
        else if (key.Keycode == Key.B) Mark("**", "b");
        else if (key.Keycode == Key.I) Attribute("i");
        else if (key.Keycode == Key.U) Mark("__", "u");
        else UseLinkTool();
        GetViewport().SetInputAsHandled();
    }
    public void UndoDraft() { if (!CommitVisual()) return; if (Draft.Undo()) RestoreDraftCaret(); }
    public void RedoDraft() { if (!CommitVisual()) return; if (Draft.Redo()) RestoreDraftCaret(); }
    private void RestoreDraftCaret()
    {
        SyncDraft();
        if (Mode is HyphenMode.Source or HyphenMode.Split && Draft.Caret is { } caret)
        {
            Select(SourceEdit, new(caret, 0));
            SourceEdit.CenterViewportToCaret();
        }
    }
    private void SyncDraft()
    {
        _lastTypeMs = 0;
        int line = SourceEdit.GetCaretLine(), column = SourceEdit.GetCaretColumn();
        _syncing = true; SourceEdit.Text = Draft.Source; SourceEdit.ClearUndoHistory(); _syncing = false;
        SourceEdit.SetCaretLine(Math.Min(line, SourceEdit.GetLineCount() - 1)); SourceEdit.SetCaretColumn(column);
        _selected = null; UpdateTools(); RefreshPreview(); SourceChanged?.Invoke();
    }
    public void BeginVisual(WeftSpan source, Rect2 bounds)
    {
        if (Mode != HyphenMode.Edit || !PreviewIsCurrent) return;
        if (VisualInput is not null) { CommitVisual(); return; }
        var targets = HyphenEdits.Targets(_snapshot!);
        _selectedIndex = targets.ToList().FindIndex(t => t.Span == source);
        if (_selectedIndex < 0) return;
        _selected = targets[_selectedIndex]; _selectedRevision = Draft.Revision;
        VisualInput = new TextEdit { Text = _selected.Text, Position = bounds.Position, Size = new(bounds.Size.X, Math.Max(bounds.Size.Y, 42)),
            WrapMode = TextEdit.LineWrappingMode.Boundary, ContextMenuEnabled = false, DeselectOnFocusLossEnabled = false };
        VisualInput.SetMeta("hyphen_overlay", true);
        if (_selected.Element is { } e)
        {
            var s = WeftStyles.Resolve(new(), WeftStyles.FromElement(e, _version));
            HyphenHost.Current.SetFontSize(VisualInput, (int)Math.Round(s.FontSize));
        }
        Preview.AddChild(VisualInput); VisualInput.GrabFocus(); VisualInput.SetCaretColumn(VisualInput.GetLine(0).Length);
        VisualInput.GuiInput += input => {
            if (input is InputEventKey { Pressed: true } key && !VisualInput.HasImeText())
            {
                if (key.Keycode == Key.Escape) { CancelVisual(); UpdateTools(); GetViewport().SetInputAsHandled(); }
                else if (key.Keycode == Key.Enter && (key.CtrlPressed || _selected?.Plain == false)) { CommitVisual(); GetViewport().SetInputAsHandled(); }
            }
        };
        UpdateTools();
    }
    public bool CommitVisual()
    {
        if (VisualInput is null || _selected is null) return true;
        if (VisualInput.HasImeText()) VisualInput.ApplyIme();
        try
        {
            HyphenEdits.Text(Draft, _selectedRevision, _selected, VisualInput.Text);
            int index = _selectedIndex; CancelVisual(); SyncDraft();
            var targets = HyphenEdits.Targets(WeftParser.Parse(Draft.Source, Draft.Version));
            if (index >= 0 && index < targets.Count) { _selected = targets[index]; _selectedRevision = Draft.Revision; }
            UpdateTools(); return true;
        }
        catch (ArgumentException error) { ShowMessage(error.Message); return false; }
        catch (InvalidOperationException error) { ShowMessage(error.Message); return false; }
    }
    private void CancelVisual()
    { if (VisualInput is not null) { Preview.RemoveChild(VisualInput); VisualInput.QueueFree(); VisualInput = null; } }
    public void ApplyStyle(string attribute)
    {
        if (!CommitVisual() || _selected is null) return;
        try {
            int index = _selectedIndex;
            HyphenEdits.Style(Draft, _selectedRevision, _selected, attribute); SyncDraft();
            var targets = HyphenEdits.Targets(WeftParser.Parse(Draft.Source, Draft.Version));
            if (index >= 0 && index < targets.Count) { _selected = targets[index]; _selectedRevision = Draft.Revision; }
            UpdateTools();
        }
        catch (ArgumentException error) { ShowMessage(error.Message); }
        catch (InvalidOperationException error) { ShowMessage(error.Message); }
    }
}
