using Godot;
using Hyphen;
using Weft;
using Weft.View;
using static Weft.WeftLocale;

namespace Hyphen.Editor;

// The bar above the text and the status line under it. Tools change the selection in the source, or in the box open on a
// text in the edit screen; there a tool with no text box open changes the chosen object as a whole.
public partial class HyphenEditorPanel
{
    public const int TableInsert = 0, RowAbove = 1, RowBelow = 2, ColumnLeft = 3, ColumnRight = 4, RowDelete = 5, ColumnDelete = 6, MergeRight = 7, MergeDown = 8, Unmerge = 9, FrameRemove = 10, CellSpace = 11, RowFold = 12;
    private static readonly int[] Sizes = [12, 14, 16, 18, 20, 24, 28, 32, 40, 48];
    private readonly PanelContainer _bar = new() { Name = "HyphenToolbar" }, _statusBar = new() { Name = "HyphenStatusBar" };
    private readonly Label _message = new() { Name = "HyphenMessage", SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
    private readonly Label _caret = new() { Name = "HyphenCaret" };
    private readonly Button _errors = new() { Name = "HyphenErrors", TooltipText = T("Errors"), Text = "0", Flat = true, FocusMode = FocusModeEnum.None, Icon = HyphenHost.Current.Icon("error"), ExpandIcon = true, CustomMinimumSize = new(40, 22), Alignment = HorizontalAlignment.Left };
    private readonly Button _warnings = new() { Name = "HyphenWarnings", TooltipText = T("Warnings"), Text = "0", Flat = true, FocusMode = FocusModeEnum.None, Icon = HyphenHost.Current.Icon("warning"), ExpandIcon = true, CustomMinimumSize = new(40, 22), Alignment = HorizontalAlignment.Left };
    private readonly PopupPanel _problemPopup = new() { Name = "HyphenProblemsPopup" };
    private readonly List<Button> _inlineTools = new(), _objectTools = new();
    private HFlowContainer _tools = null!;
    private MenuButton _sizeMenu = null!, _tableMenu = null!, _headingMenu = null!;
    private BaseButton _textColor = null!, _backColor = null!, _tableFrame = null!;
    private PopupPanel _tableSize = null!;
    private SpinBox _tableRows = null!, _tableColumns = null!;
    private bool _styling;

    private void BuildToolbar()
    {
        AddChild(_bar);
        var line = new HBoxContainer(); _bar.AddChild(line);
        var tools = new HFlowContainer { Name = "HyphenTools", SizeFlagsHorizontal = SizeFlags.ExpandFill }; line.AddChild(tools);
        tools.AddThemeConstantOverride("h_separation", 2); tools.AddThemeConstantOverride("v_separation", 2);
        Button Tool(string name, string text, string tip, Action action)
        {
            var button = new Button { Name = name, Text = text, TooltipText = tip, Flat = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = new(30, 30) };
            tools.AddChild(button); button.Pressed += () => FinishInput(action); return button;
        }
        void Gap() => tools.AddChild(new VSeparator());
        Button Inline(string name, string text, string tip, Action action) { var b = Tool(name, text, tip, action); _inlineTools.Add(b); return b; }

        _undo = Tool("HyphenUndo", "", T("Undo (Ctrl+Z)"), UndoDraft); _undo.Icon = HyphenHost.Current.Icon("undo");
        _redo = Tool("HyphenRedo", "", T("Redo (Ctrl+Y)"), RedoDraft); _redo.Icon = HyphenHost.Current.Icon("redo");
        foreach (var b in new[] { _undo, _redo }) { b.ExpandIcon = true; b.AddThemeConstantOverride("icon_max_width", 16); b.IconAlignment = HorizontalAlignment.Center; }
        Gap();
        var bold = Inline("HyphenBold", "B", T("Bold (Ctrl+B)"), () => Mark("**", "b")); if (WeftTheme.Current.BoldFont is { } boldFont) bold.AddThemeFontOverride("font", boldFont);
        Inline("HyphenItalic", "I", T("Italic (Ctrl+I)"), () => Attribute("i"));
        Inline("HyphenUnderline", "U", T("Underline (Ctrl+U)"), () => Mark("__", "u"));
        Inline("HyphenStrike", "S", T("Strikethrough"), () => Mark("~~", null));
        Gap();
        _sizeMenu = new MenuButton { Name = "HyphenSize", Text = T("Size"), TooltipText = T("Font size"), Flat = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = new(44, 30) }; tools.AddChild(_sizeMenu);
        foreach (var size in Sizes) _sizeMenu.GetPopup().AddItem(size + "px", size);
        _sizeMenu.GetPopup().IdPressed += id => FinishInput(() => Attribute(id + "px"));
        _textColor = ColorTool("HyphenTextColor", T("Text color"), new Color("c0392b"), c => Attribute(Hex(c)), tools);
        _backColor = ColorTool("HyphenBackColor", T("Background color"), new Color("f5e48e"), c => Attribute("bg " + Hex(c)), tools);
        Gap();
        _headingMenu = new MenuButton { Name = "HyphenHeading", Text = T("Heading"), TooltipText = T("Heading level"), Flat = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = new(44, 30) }; tools.AddChild(_headingMenu);
        for (int level = 1; level <= 6; level++) _headingMenu.GetPopup().AddItem(F("Heading {0}", level), level);
        _headingMenu.GetPopup().IdPressed += id => FinishInput(() => Heading((int)id));
        foreach (var (name, text, tip, prefix) in new[] { ("HyphenList", "•", T("List"), "- "), ("HyphenNumbered", "1.", T("Numbered list"), "1. "), ("HyphenQuote", T("Quote"), T("Quote"), "> ") })
            Inline(name, text, tip, () => EditSelection((s, at) => HyphenFormat.Line(s, at, prefix, _version)));
        Gap();
        foreach (var (name, text, tip, attribute) in new[] { ("HyphenAlignLeft", T("L"), T("Align left"), "lft"), ("HyphenAlignCenter", T("C"), T("Align center"), "cnt"), ("HyphenAlignRight", T("R"), T("Align right"), "rgt") })
            _objectTools.Add(Tool(name, text, tip, () => Align(attribute)));
        _cellAlign = Tool("HyphenCellAlign", T("Place"), T("Place in the cell"), OpenCellAlign);
        Gap();
        _tools = tools;
        Inline("HyphenLink", T("Link"), T("Link (Ctrl+K)"), UseLinkTool).Visible = Links;
        Inline("HyphenNote", T("Footnote"), T("Footnote"), () => EditSelection((s, at) => HyphenFormat.Note(s, at, _version)));
        _tableMenu = new MenuButton { Name = "HyphenTable", Text = T("Table"), TooltipText = T("Table"), Flat = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = new(36, 30) }; tools.AddChild(_tableMenu);
        BuildTableMenu(); BuildCellTools();
        _tableFrame = ColorTool("HyphenTableFrame", T("Table border color"), new Color("0033a0"), c => TableFrame(Hex(c)), tools);

        var modes = new HBoxContainer { Name = "HyphenModes" }; modes.AddThemeConstantOverride("separation", 0); line.AddChild(modes);
        foreach (var (mode, text) in new[] { (HyphenMode.Edit, T("Edit")), (HyphenMode.Source, T("Source")), (HyphenMode.Split, T("Side by side")), (HyphenMode.Preview, T("Preview")) })
        {
            if (mode == HyphenMode.Edit && PreviewText is not null) continue;
            var button = new Button { Name = "HyphenMode" + mode, Text = text, Flat = true, ToggleMode = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = new(0, 30) };
            modes.AddChild(button); button.Pressed += () => FinishInput(() => SwitchMode(mode)); _modes[mode] = button;
        }
        // ?: the grammar help beside every Weft editor, one window per editor made at the first press.
        // A host with its own help button can turn it off via GuideButton.
        var help = new Button { Name = "HyphenGuideButton", Text = "?", TooltipText = T("Grammar help"), Flat = true, FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new(30, 30), Visible = GuideButton };
        line.AddChild(help);
        help.Pressed += () => FinishInput(OpenGuide);
        StyleBars(); ThemeChanged += StyleBars;
    }
    // Shown unless the host offers the help itself; set before the panel is ready.
    public bool GuideButton { get; set; } = true;
    public HyphenGuideDialog? Guide { get; private set; }
    public void OpenGuide()
    {
        if (Guide is null) { Guide = new HyphenGuideDialog(); AddChild(Guide); }
        Guide.Open();
    }
    private static string Hex(Color color) => "#" + color.ToHtml(false).ToUpperInvariant();
    private BaseButton ColorTool(string name, string tip, Color start, Action<Color> pick, Container parent)
    {
        var field = HyphenHost.Current.CreateColorButton(start, color => FinishInput(() => pick(color)));
        field.Name = name; field.TooltipText = tip; field.FocusMode = FocusModeEnum.None;
        field.CustomMinimumSize = new(26, 22); field.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        parent.AddChild(field); return field;
    }
    private void BuildTableMenu()
    {
        var menu = _tableMenu.GetPopup();
        menu.AddItem(T("Insert table…"), TableInsert); menu.AddSeparator();
        menu.AddItem(T("Insert row above"), RowAbove); menu.AddItem(T("Insert row below"), RowBelow); menu.AddItem(T("Insert column left"), ColumnLeft); menu.AddItem(T("Insert column right"), ColumnRight); menu.AddSeparator();
        menu.AddItem(T("Delete row"), RowDelete); menu.AddItem(T("Delete column"), ColumnDelete); menu.AddSeparator();
        menu.AddItem(T("Toggle folding row"), RowFold); menu.AddSeparator();
        menu.AddItem(T("Merge with the right cell"), MergeRight); menu.AddItem(T("Merge with the cell below"), MergeDown); menu.AddItem(T("Split merged cell"), Unmerge); menu.AddSeparator();
        menu.AddItem(T("Cell padding…"), CellSpace); menu.AddItem(T("Remove border"), FrameRemove);
        _tableMenu.AboutToPopup += () =>
        {
            bool inside = HyphenTableEdits.Inside(WeftParser.Parse(SourceEdit.Text, _version), Offset(SourceEdit, SourceEdit.GetCaretLine(), SourceEdit.GetCaretColumn()));
            for (int item = 0; item < menu.ItemCount; item++) if (menu.GetItemId(item) != TableInsert && !menu.IsItemSeparator(item)) menu.SetItemDisabled(item, !inside);
        };
        menu.IdPressed += id => FinishInput(() => { if (id == TableInsert) OpenTableSize(); else if (id == CellSpace) OpenTablePadding(); else TableTool((int)id); });
        _tableSize = new PopupPanel { Name = "HyphenTableSize" }; AddChild(_tableSize);
        var form = new HBoxContainer(); _tableSize.AddChild(form);
        _tableRows = new SpinBox { Name = "HyphenTableRows", MinValue = 1, MaxValue = 256, Value = 3, Format = T("%d rows") }; form.AddChild(_tableRows);
        _tableColumns = new SpinBox { Name = "HyphenTableColumns", MinValue = 1, MaxValue = 64, Value = 3, Format = T("%d columns") }; form.AddChild(_tableColumns);
        var insert = new Button { Name = "HyphenTableInsert", Text = T("Insert") }; form.AddChild(insert);
        insert.Pressed += () => { _tableSize.Hide(); InsertTable((int)_tableRows.Value, (int)_tableColumns.Value); };
    }
    private void OpenTableSize() { _tableSize.Popup(); HyphenHost.Current.PlacePopup(_tableSize, _tableMenu); }
    public void InsertTable(int rows, int columns) => Source(s => HyphenTableEdits.Insert(s, Offset(SourceEdit, SourceEdit.GetCaretLine(), SourceEdit.GetCaretColumn()), rows, columns, _version));
    public void TableFrame(string? color) => Source(s => HyphenTableEdits.Frame(s, Offset(SourceEdit, SourceEdit.GetCaretLine(), SourceEdit.GetCaretColumn()), color, _version));
    public void TableTool(int tool) => Source(s =>
    {
        int at = Offset(SourceEdit, SourceEdit.GetCaretLine(), SourceEdit.GetCaretColumn());
        return tool switch
        {
            RowAbove => HyphenTableEdits.AddRow(s, at, false, _version), RowBelow => HyphenTableEdits.AddRow(s, at, true, _version),
            ColumnLeft => HyphenTableEdits.AddColumn(s, at, false, _version), ColumnRight => HyphenTableEdits.AddColumn(s, at, true, _version),
            RowDelete => HyphenTableEdits.DeleteRow(s, at, _version), ColumnDelete => HyphenTableEdits.DeleteColumn(s, at, _version),
            MergeRight => HyphenTableEdits.MergeRight(s, at, _version), MergeDown => HyphenTableEdits.MergeDown(s, at, _version),
            RowFold => HyphenTableEdits.ToggleFold(s, at, _version),
            FrameRemove => HyphenTableEdits.Frame(s, at, null, _version),
            _ => HyphenTableEdits.Unmerge(s, at, _version)
        };
    });
    private void BuildStatusBar()
    {
        AddChild(_statusBar);
        var line = new HBoxContainer(); line.AddThemeConstantOverride("separation", HyphenHost.Current.GapLarge); _statusBar.AddChild(line);
        var counts = new HBoxContainer(); counts.AddThemeConstantOverride("separation", 2); line.AddChild(counts);
        foreach (var button in new[] { _errors, _warnings })
        {
            counts.AddChild(button); button.AddThemeConstantOverride("icon_max_width", 14); HyphenHost.Current.SetFontSize(button, HyphenHost.Current.CaptionFontSize); button.Pressed += OpenProblems;
        }
        line.AddChild(_message); line.AddChild(_caret);
        foreach (var label in new[] { _message, _caret }) HyphenHost.Current.SetFontSize(label, HyphenHost.Current.CaptionFontSize);
        AddChild(_problemPopup); _problemPopup.AddChild(Issues);
    }
    public void OpenProblems()
    {
        if (Issues.ItemCount == 0) return;
        const int Width = 760, RowHeight = 32, Room = 16, MaximumHeight = 320;
        _problemPopup.Popup(new Rect2I(0, 0, Math.Min(Width, (int)Size.X), Math.Min(MaximumHeight, Issues.ItemCount * RowHeight + Room)));
        HyphenHost.Current.PlacePopup(_problemPopup, _errors);
    }
    private void ShowCounts(int errors, int warnings)
    {
        _errors.Text = errors.ToString(); _warnings.Text = warnings.ToString();
        Paint(_errors, errors > 0 ? HyphenPalette.Error : HyphenPalette.Muted); Paint(_warnings, warnings > 0 ? HyphenPalette.Warning : HyphenPalette.Muted);
    }
    private static void Paint(Button button, Color color)
    {
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "icon_normal_color", "icon_hover_color", "icon_pressed_color" }) button.AddThemeColorOverride(state, color);
    }
    private void StyleBars()
    {
        if (_styling) return; _styling = true;
        _bar.AddThemeStyleboxOverride("panel", HyphenPalette.Fill(HyphenPalette.Bar, 6, 3));
        _statusBar.AddThemeStyleboxOverride("panel", HyphenPalette.Fill(HyphenPalette.Status, 10, 2));
        foreach (var label in new[] { _message, _caret }) label.AddThemeColorOverride("font_color", HyphenPalette.Muted);
        ShowCounts(int.Parse(_errors.Text), int.Parse(_warnings.Text));
        foreach (var button in _modes.Values)
        {
            button.AddThemeStyleboxOverride("normal", HyphenPalette.Fill(HyphenPalette.Bar, 12, 4)); button.AddThemeStyleboxOverride("hover", HyphenPalette.Fill(HyphenPalette.Hover, 12, 4));
            foreach (var state in new[] { "pressed", "hover_pressed" }) button.AddThemeStyleboxOverride(state, HyphenPalette.Fill(HyphenPalette.Active, 12, 4));
        }
        _styling = false;
    }
    private void ShowMessage(string text) => _message.Text = text;
    private void ShowCaret()
    {
        _caret.Text = F("Ln {0}, Col {1}  ·  {2:N0} chars", SourceEdit.GetCaretLine() + 1, SourceEdit.GetCaretColumn() + 1, SourceEdit.Text.Length);
        if (_built) UpdateTools();
    }

    private bool InlineReady => VisualInput is not null || Mode is HyphenMode.Source or HyphenMode.Split;
    private TextEdit Target => VisualInput ?? SourceEdit;
    public void Mark(string mark, string? objectAttribute)
    {
        if (!InlineReady) { if (objectAttribute is not null) ObjectStyle(objectAttribute); return; }
        EditSelection((s, at) => HyphenFormat.Mark(s, at, mark, _version));
    }
    public void Attribute(string attribute)
    {
        if (!InlineReady) { ObjectStyle(attribute); return; }
        EditSelection((s, at) => HyphenFormat.Style(s, at, attribute, _version));
    }
    // A host with its own records picks the target; otherwise the tool only writes the [[marks]].
    public Action? LinkTool { get; set; }
    // Text whose host has nowhere to keep a link's target offers no link tool.
    protected bool Links { get; set; } = true;
    public void UseLinkTool() { if (!Links) return; if (LinkTool is { } pick) pick(); else EditSelection((s, at) => HyphenFormat.Link(s, at, _version)); }
    public Button AddTool(string name, string text, string tip, Action action)
    {
        var button = new Button { Name = name, Text = text, TooltipText = tip, Flat = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = new(30, 30) };
        _tools.AddChild(button); button.Pressed += () => FinishInput(action); return button;
    }
    // A menu of tools that each write one thing.
    public MenuButton AddMenu(string name, string text, string tip, IReadOnlyList<string> items, Action<string> pick)
    {
        var menu = new MenuButton { Name = name, Text = text, TooltipText = tip, Flat = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = new(36, 30) }; _tools.AddChild(menu);
        foreach (var item in items) menu.GetPopup().AddItem(item);
        menu.GetPopup().IndexPressed += index => FinishInput(() => pick(items[(int)index]));
        return menu;
    }
    public int ActiveOffset => VisualInput is not null && _selected is not null ? _selected.Span.Start : Selection(SourceEdit).Start;
    public string ActiveText => Target.Text;
    public string SelectedText => Target.GetSelectedText();
    public void InsertText(string text) => EditSelection((s, at) => new(s[..at.Start] + text + s[(at.Start + at.Length)..], new(at.Start + text.Length, 0)));
    public void ReplaceSource(string source) { if (Draft.Source == source) return; Draft.SetText(source); SyncDraft(); }
    // Lines of their own under the caret, in the source whichever screen is open.
    public void InsertBlock(string block)
    {
        if (Mode is not (HyphenMode.Source or HyphenMode.Split)) ShowSource();
        Source(s => HyphenFormat.Block(s, Offset(SourceEdit, SourceEdit.GetCaretLine(), SourceEdit.GetCaretColumn()), block, _version));
    }
    public void Heading(int level) => EditSelection((s, at) => HyphenFormat.Line(s, at, new string('#', level) + " ", _version));
    // A cell, link or photo line aligns its object; any other line aligns as text.
    public void Align(string attribute)
    {
        bool text = VisualInput is not null ? _selected?.Plain == true
            : Mode is HyphenMode.Source or HyphenMode.Split
                && HyphenEdits.TargetAt(WeftParser.Parse(Draft.Source, _version), Offset(SourceEdit, SourceEdit.GetCaretLine(), SourceEdit.GetCaretColumn())) is null;
        if (text) EditSelection((s, at) => HyphenFormat.Align(s, at, attribute, _version)); else ObjectStyle(attribute);
    }
    private void ObjectStyle(string attribute)
    {
        if (Mode is HyphenMode.Source or HyphenMode.Split)
        {
            _selected = HyphenEdits.TargetAt(WeftParser.Parse(Draft.Source, _version), Offset(SourceEdit, SourceEdit.GetCaretLine(), SourceEdit.GetCaretColumn()));
            _selectedRevision = Draft.Revision; _selectedIndex = -1;
            if (_selected is null) return;
        }
        int line = SourceEdit.GetCaretLine(), column = SourceEdit.GetCaretColumn();
        ApplyStyle(attribute);
        if (Mode is HyphenMode.Source or HyphenMode.Split) { SourceEdit.SetCaretLine(line); SourceEdit.SetCaretColumn(column); }
    }
    public void EditSelection(Func<string, WeftSpan, HyphenChange> edit)
    {
        if (!InlineReady) return;
        var target = Target;
        try
        {
            var change = edit(target.Text, Selection(target));
            if (target == SourceEdit) { Draft.SetText(change.Source); SyncDraft(); } else target.Text = change.Source;
            Select(target, change.Selection); target.GrabFocus();
        }
        catch (ArgumentException error) { ShowMessage(error.Message); }
    }
    private void Source(Func<string, HyphenChange> edit)
    {
        if (Mode is not (HyphenMode.Source or HyphenMode.Split)) return;
        try
        {
            var change = edit(SourceEdit.Text);
            Draft.SetText(change.Source); SyncDraft(); Select(SourceEdit, change.Selection); SourceEdit.GrabFocus();
        }
        catch (ArgumentException error) { ShowMessage(error.Message); }
    }
    public WeftSpan Selection(TextEdit input)
    {
        if (!input.HasSelection()) { int at = Offset(input, input.GetCaretLine(), input.GetCaretColumn()); return new(at, 0); }
        int from = Offset(input, input.GetSelectionFromLine(), input.GetSelectionFromColumn());
        return new(from, Offset(input, input.GetSelectionToLine(), input.GetSelectionToColumn()) - from);
    }
    public void Select(TextEdit input, WeftSpan span)
    {
        (int Line, int Column) Position(int offset)
        {
            for (int line = 0; line < input.GetLineCount(); line++)
            {
                string text = input.GetLine(line);
                if (offset <= text.Length) return (line, text[..offset].EnumerateRunes().Count());
                offset -= text.Length + 1;
            }
            return (Math.Max(0, input.GetLineCount() - 1), 0);
        }
        var from = Position(span.Start); var to = Position(span.Start + span.Length);
        input.Deselect(); input.SetCaretLine(to.Line); input.SetCaretColumn(to.Column);
        if (span.Length > 0) input.Select(from.Line, from.Column, to.Line, to.Column);
    }
    // Godot columns count code points; Weft offsets are UTF-16.
    private static int Offset(TextEdit input, int line, int column)
    {
        int offset = 0;
        for (int i = 0; i < line; i++) offset += input.GetLine(i).Length + 1;
        string text = input.GetLine(line); int at = 0;
        for (int c = 0; c < column && at < text.Length; c++) at += char.IsHighSurrogate(text[at]) && at + 1 < text.Length ? 2 : 1;
        return offset + at;
    }
}
