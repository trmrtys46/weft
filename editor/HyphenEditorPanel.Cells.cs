using Godot;
using Hyphen;
using Weft;
using static Weft.WeftLocale;

namespace Hyphen.Editor;

// Where a cell keeps its content, and how far its table keeps content from the cell lines. They act on the cell under the caret,
// or in the edit screen on the text chosen there.
public partial class HyphenEditorPanel
{
    private const int MaximumPadding = 200;
    private readonly HyphenAlignGrid _alignGrid = new();
    private readonly PopupPanel _tablePadding = new() { Name = "HyphenTablePadding" };
    private readonly SpinBox _paddingValue = new() { Name = "HyphenPaddingValue", MinValue = 0, MaxValue = MaximumPadding, Step = 1, Format = "%d px" };
    private Button _cellAlign = null!;

    private void BuildCellTools()
    {
        AddChild(_alignGrid); _alignGrid.Picked += (horizontal, vertical) => FinishInput(() => CellAlign(horizontal, vertical));
        AddChild(_tablePadding);
        var form = new HBoxContainer(); _tablePadding.AddChild(form); form.AddChild(_paddingValue);
        var apply = new Button { Name = "HyphenPaddingApply", Text = T("Apply") }; form.AddChild(apply);
        var clear = new Button { Name = "HyphenPaddingClear", Text = T("Default") }; form.AddChild(clear);
        apply.Pressed += () => { _tablePadding.Hide(); FinishInput(() => TablePadding((int)_paddingValue.Value)); };
        clear.Pressed += () => { _tablePadding.Hide(); FinishInput(() => TablePadding(null)); };
    }
    private int Caret => Offset(SourceEdit, SourceEdit.GetCaretLine(), SourceEdit.GetCaretColumn());
    private int? CellOffset => Mode is HyphenMode.Source or HyphenMode.Split ? Caret : Mode == HyphenMode.Edit ? _selected?.Span.Start : null;
    // What a cell does with nothing written: the view may centre its cells on its own.
    private string VerticalDefault => Preview.CenterCells ? "mid" : "top";

    public void OpenCellAlign()
    {
        if (!CommitVisual()) return;
        if (CellOffset is not { } at || HyphenTableEdits.CellAt(WeftParser.Parse(Draft.Source, _version), at) is not { } cell) { ShowMessage(T("Put the cursor in a cell.")); return; }
        string? Written(params string[] names) => cell.Content.Attributes.FirstOrDefault(a => names.Contains(a.Name))?.Name;
        _alignGrid.Mark(Written("lft", "cnt", "rgt") ?? "lft", Written("top", "mid", "bot") ?? VerticalDefault);
        _alignGrid.Popup(); HyphenHost.Current.PlacePopup(_alignGrid, _cellAlign);
    }
    public void CellAlign(string horizontal, string vertical)
    {
        if (!CommitVisual() || CellOffset is not { } at) return;
        int index = _selectedIndex;
        try
        {
            var change = HyphenTableEdits.CellAlign(Draft.Source, at, horizontal == "lft" ? null : horizontal, vertical == VerticalDefault ? null : vertical, _version);
            Draft.SetText(change.Source); SyncDraft();
            if (Mode != HyphenMode.Edit) { Select(SourceEdit, change.Selection); SourceEdit.GrabFocus(); return; }
            var targets = HyphenEdits.Targets(WeftParser.Parse(Draft.Source, Draft.Version));
            if (index >= 0 && index < targets.Count) { _selected = targets[index]; _selectedRevision = Draft.Revision; }
            UpdateTools();
        }
        catch (ArgumentException error) { ShowMessage(error.Message); }
    }
    private void OpenTablePadding()
    {
        var table = HyphenTableEdits.TableAt(WeftParser.Parse(SourceEdit.Text, _version), Caret);
        _paddingValue.Value = table is not null && WeftTableLayout.Padding(table) is { } written ? written : Preview.CellPadding.X;
        _tablePadding.Popup(); HyphenHost.Current.PlacePopup(_tablePadding, _tableMenu);
    }
    public void TablePadding(int? pixels) => Source(s => HyphenTableEdits.Padding(s, Caret, pixels, _version));
}
