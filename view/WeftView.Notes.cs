using Godot;
using Weft;

namespace Weft.View;

// Where a view lists its footnotes: under its text; elsewhere, when one text is shown in several views and another lists them; or
// nothing but the list.
public enum WeftNotesShown { Below, Elsewhere, Only }

// Grammar 10 footnotes: a small [n] where the mark stands and the numbered list; each leads to the other.
public partial class WeftView
{
    private const string NoteMeta = "note:", ReturnMeta = "return:";
    private const float NoteGap = 2, NoteRise = .32f;
    private readonly Dictionary<int, int> _noteNumbers = new();
    private readonly Dictionary<int, Control> _noteMarks = new(), _noteRows = new();
    private IReadOnlyList<WeftNoteMark> _notes = [];
    private int? _returnTo;
    public WeftNotesShown NotesShown { get; set; } = WeftNotesShown.Below;
    // Where the numbers start, when this view shows a later part of a text.
    public int FirstNote { get; set; } = 1;
    // A mark pressed while another view lists the notes, and a listed note's number pressed while another view shows the marks.
    public event Action<int>? NoteActivated, NoteReturned;

    private void ReadNotes()
    {
        _notes = WeftNotes.Of(_document!, FirstNote); _noteNumbers.Clear();
        foreach (var mark in _notes) _noteNumbers[mark.Source.Start] = mark.Number;
    }
    private void ClearNotes() { _noteMarks.Clear(); _noteRows.Clear(); }

    private void AddNoteMark(RichTextLabel label, WeftRun run, WeftStyle block)
    {
        if (!_noteNumbers.TryGetValue(run.Source.Start, out int number)) return;
        label.PushFontSize(WeftTheme.Current.FontSize((int)Math.Round(Math.Max(10, block.FontSize * .72))));
        label.PushCustomfx(new WeftRaisedText { Rise = WeftTheme.Current.FontSize((int)Math.Round(block.FontSize)) * NoteRise }, new());
        label.PushMeta(NoteMeta + number, RichTextLabel.MetaUnderline.Never); label.PushColor(WeftTheme.Current.Accent);
        label.AddText("[" + number + "]");
        label.Pop(); label.Pop(); label.Pop(); label.Pop();
        // An effect asks for a redraw every frame so it can animate. This one stands still, so idle rendering stays idle.
        label.SetProcessInternal(false);
    }
    private void RememberMarks(WeftParagraph paragraph, Control label)
    {
        foreach (var run in paragraph.Runs)
            if (run.Note is not null && _noteNumbers.TryGetValue(run.Source.Start, out int number)) _noteMarks[number] = label;
    }
    // A pressed [n] of either kind; false for anything else.
    private bool PressNote(Variant meta)
    {
        if (meta.VariantType != Variant.Type.String) return false;
        string value = meta.AsString();
        if (value.StartsWith(NoteMeta, StringComparison.Ordinal)) ActivateNote(int.Parse(value[NoteMeta.Length..]));
        else if (value.StartsWith(ReturnMeta, StringComparison.Ordinal)) ReturnFromNote(int.Parse(value[ReturnMeta.Length..]));
        else return false;
        return true;
    }
    public void ActivateNote(int number) { if (NotesShown == WeftNotesShown.Below) ShowNote(number); else NoteActivated?.Invoke(number); }
    public void ReturnFromNote(int number) { if (NotesShown == WeftNotesShown.Only) NoteReturned?.Invoke(number); else ShowMark(number); }
    public void ShowNote(int number) { if (_noteRows.TryGetValue(number, out var row)) ScrollTo(row); }
    // A mark inside a closed section or folded table row appears once they open.
    public void ShowMark(int number)
    {
        if (_noteMarks.TryGetValue(number, out var mark)) { ScrollTo(mark); return; }
        _returnTo = number; _closedHeadings.Clear();
        if (_document is not null && _notes.FirstOrDefault(n => n.Number == number) is { } note)
            foreach (var table in _document.Blocks.OfType<WeftTable>())
                if (note.Source.Start >= table.Span.Start && note.Source.Start < table.Span.Start + table.Span.Length)
                    foreach (var fold in WeftFolds.Of(table)) OpenFolds.Add(KeyOf(table, fold));
        Refresh();
    }
    private void FinishReturn()
    {
        if (_returnTo is not { } number) return;
        _returnTo = null;
        if (_noteMarks.TryGetValue(number, out var mark)) Callable.From(() => ScrollTo(mark)).CallDeferred();
    }
    private void ScrollTo(Control target)
    {
        for (var node = GetParent(); node is not null; node = node.GetParent())
            if (node is ScrollContainer scroll) { scroll.ScrollVertical += (int)(target.GlobalPosition.Y - scroll.GlobalPosition.Y); return; }
    }

    private void ConfigureNote(RichTextLabel label, WeftNoteMark mark, double width, WeftStyle style)
    {
        Prepare(label, width, style); label.MetaUnderlined = LinkUnderline;
        label.PushMeta(ReturnMeta + mark.Number, RichTextLabel.MetaUnderline.Never); label.PushColor(WeftTheme.Current.Accent); label.AddText("[" + mark.Number + "] "); label.Pop(); label.Pop();
        foreach (var run in mark.Note.Runs) AddRun(label, run, style);
    }
    private double NoteList(double width, double y, WeftStyle style)
    {
        var small = style with { FontSize = Math.Max(10, style.FontSize * .85) };
        if (NotesShown == WeftNotesShown.Below)
        {
            y += HeadingGap; var rule = new Rect2(0, (float)y, (float)width, 1); _paint.Add(() => DrawRect(rule, WeftTheme.Current.Edge)); y += 1 + RuleGap;
        }
        double inner = Math.Max(1, width - TextInset * 2);
        foreach (var mark in _notes)
        {
            Budget(); ConfigureNote(_measure!, mark, inner, small); double height = Math.Max(1, _measure!.GetContentHeight());
            var label = new RichTextLabel { Name = "WeftNote" + mark.Number, SelectionEnabled = true, MouseFilter = MouseFilterEnum.Pass };
            AddChild(label); ConfigureNote(label, mark, inner, small);
            label.Position = new(TextInset, (float)y); label.Size = new((float)inner, (float)height); _noteRows[mark.Number] = label;
            var links = mark.Note.Runs.Where(r => r.Link is not null).ToArray();
            foreach (var run in links) _links[run.Text] = new("link", run.Text, run.Link!.Value, Array.Empty<WeftAttribute>(), run.Link.Value, null);
            label.MetaClicked += meta =>
            {
                if (PressNote(meta) || links.FirstOrDefault(r => r.Link!.Value.Start == meta.AsInt32()) is not { } run) return;
                LinkActivated?.Invoke(new("link", run.Text, run.Link!.Value, Array.Empty<WeftAttribute>(), run.Link.Value, null));
            };
            y += height + NoteGap;
        }
        return y;
    }
}
