using System.Globalization;
using Weft;
using static Weft.WeftLocale;

namespace Hyphen;

// Table structure tools. They work on the source lines: a row is its (row) line and cells, a cell its (cell) line and indented
// body, so every other character of the table stays as written. The table's end is first moved to a ; line of its own.
public static class HyphenTableEdits
{
    private const string Cell = "(cell)", Row = "(row)";
    private readonly record struct Edit(int Start, int Length, string Text);
    private sealed record Spot(string Source, WeftTable Table, int Row, WeftTableCell? Cell, int End, string Eol)
    {
        public int RowStart(int row) => row < Table.Rows ? Table.RowSettings[row].Span.Start : End;
        public IEnumerable<WeftTableCell> InRow(int row) => Table.Cells.Where(c => c.Row == row);
        public int CellEnd(WeftTableCell cell) => InRow(cell.Row).FirstOrDefault(c => c.Content.Span.Start > cell.Content.Span.Start)?.Content.Span.Start ?? RowStart(cell.Row + 1);
        public bool Covers(WeftTableCell c, int row) => c.Row <= row && row < c.Row + c.RowSpan;
    }

    public static bool Inside(WeftResult document, int caret) => document.Blocks.OfType<WeftTable>().Any(t => Holds(t, caret));
    private static bool Holds(WeftTable t, int caret) => caret >= t.Span.Start && caret <= t.Span.Start + t.Span.Length;
    public static WeftTable? TableAt(WeftResult document, int caret) => document.Blocks.OfType<WeftTable>().FirstOrDefault(t => Holds(t, caret));
    public static WeftTableCell? CellAt(WeftResult document, int caret) => TableAt(document, caret) is { } table ? CellOf(table, RowOf(table, caret), caret) : null;
    private static int RowOf(WeftTable table, int caret) { int row = 0; for (int r = 0; r < table.Rows; r++) if (table.RowSettings[r].Span.Start <= caret) row = r; return row; }
    private static WeftTableCell? CellOf(WeftTable table, int row, int caret) => table.Cells.Where(c => c.Row == row
        && c.Content.Span.Start <= caret).LastOrDefault() ?? table.Cells.FirstOrDefault(c => c.Row == row);

    public static HyphenChange Insert(string source, int caret, int rows, int columns, int version)
    {
        if (rows < 1 || columns < 1) throw new ArgumentException(T("A table needs at least one cell."));
        string eol = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        int line = source.LastIndexOf('\n', Math.Max(0, caret - 1)) + 1; if (caret == 0) line = 0;
        int next = source.IndexOf('\n', caret), end = next < 0 ? source.Length : next;
        if (end > 0 && source[end - 1] == '\r') end--;
        bool empty = source[line..end].Trim().Length == 0;
        string before = empty || line == end ? "" : eol + eol;
        var text = "table) - cols " + columns.ToString(CultureInfo.InvariantCulture) + eol
            + string.Concat(Enumerable.Repeat(Row + eol + string.Concat(Enumerable.Repeat(Cell + eol, columns)), rows)) + ";";
        int at = empty ? line : end;
        string candidate = source[..at] + before + text + source[at..];
        int firstCell = at + before.Length + text.IndexOf(Cell, StringComparison.Ordinal) + Cell.Length;
        var after = WeftParser.Parse(candidate, version);
        if (!after.IsValid && WeftParser.Parse(source, version).IsValid) throw new ArgumentException(after.Diagnostics[0].Message);
        return new(candidate, new(firstCell, 0));
    }

    // The line around the table under the caret; null takes it away.
    public static HyphenChange Frame(string source, int caret, string? color, int version) => Setting(source, caret, "frm", color, version);
    // Every cell's inner margin; null goes back to the view's own.
    public static HyphenChange Padding(string source, int caret, int? pixels, int version) => Setting(source, caret, "pad", pixels is { } value ? value.ToString(CultureInfo.InvariantCulture) + "px" : null, version);
    private static HyphenChange Setting(string source, int caret, string name, string? value, int version)
    {
        var spot = Open(source, caret, version); var edits = new List<Edit>(); int start = spot.Table.Span.Start, line = spot.Source.IndexOf('\n', start);
        Attribute(spot.Source, edits, spot.Table.Attributes, End(spot.Source, line < 0 ? spot.Source.Length : line, start), name, value);
        return Finish(spot, edits, caret, version, spot.Table.Rows, spot.Table.Columns);
    }
    // Where the content sits in its cell; null on an axis clears what is written there, back to the view's default.
    public static HyphenChange CellAlign(string source, int caret, string? horizontal, string? vertical, int version)
    {
        var spot = Open(source, caret, version); var cell = spot.Cell ?? throw new ArgumentException(T("Put the cursor in a cell.")); var edits = new List<Edit>();
        int end = End(spot.Source, cell.Content.Span.Start + cell.Content.Span.Length, cell.Content.Span.Start);
        Flag(spot.Source, edits, cell.Content.Attributes, end, ["lft", "cnt", "rgt"], horizontal);
        Flag(spot.Source, edits, cell.Content.Attributes, end, ["top", "mid", "bot"], vertical);
        return Finish(spot, edits, caret, version, spot.Table.Rows, spot.Table.Columns);
    }
    // Toggles `fld` on the current row so readers can fold it (grammar 8+).
    public static HyphenChange ToggleFold(string source, int caret, int version)
    {
        if (version < 8) throw new ArgumentException(T("This text's grammar has no folding rows."));
        var spot = Open(source, caret, version); var edits = new List<Edit>();
        var row = spot.Table.RowSettings[spot.Row];
        bool folded = row.Attributes.Any(a => a.Name == "fld");
        int end = End(spot.Source, row.Span.Start + row.Span.Length, row.Span.Start);
        Flag(spot.Source, edits, row.Attributes, end, ["fld"], folded ? null : "fld");
        return Finish(spot, edits, caret, version, spot.Table.Rows, spot.Table.Columns);
    }
    public static HyphenChange AddRow(string source, int caret, bool below, int version)
    {
        var spot = Open(source, caret, version); var table = spot.Table; var edits = new List<Edit>();
        int anchor = below ? spot.Row + (spot.Cell?.RowSpan ?? 1) - 1 : spot.Row - 1;
        var crossing = table.Cells.Where(c => c.Row <= anchor && c.Row + c.RowSpan - 1 > anchor).ToArray();
        foreach (var c in crossing) Span(spot, edits, c, "rowspan", c.RowSpan + 1);
        int free = table.Columns - crossing.Sum(c => c.ColumnSpan);
        int at = spot.RowStart(anchor + 1); edits.Add(new(at, 0, Row + spot.Eol + string.Concat(Enumerable.Repeat(Cell + spot.Eol, free))));
        return Finish(spot, edits, at + Row.Length + spot.Eol.Length + (free > 0 ? Cell.Length : 0), version, table.Rows + 1, table.Columns);
    }
    public static HyphenChange AddColumn(string source, int caret, bool right, int version)
    {
        var spot = Open(source, caret, version); var table = spot.Table; var edits = new List<Edit>();
        int column = spot.Cell?.Column ?? 0, anchor = right ? column + (spot.Cell?.ColumnSpan ?? 1) - 1 : column - 1;
        var crossing = table.Cells.Where(c => c.Column <= anchor && c.Column + c.ColumnSpan - 1 > anchor).ToArray();
        foreach (var c in crossing) Span(spot, edits, c, "colspan", c.ColumnSpan + 1);
        for (int row = 0; row < table.Rows; row++)
        {
            int current = row;
            if (crossing.Any(c => spot.Covers(c, current))) continue;
            edits.Add(new(Before(spot, row, anchor), 0, Cell + spot.Eol));
        }
        Header(spot, edits, table.Columns + 1, widths => { widths.Insert(anchor + 1, "1"); });
        return Finish(spot, edits, caret, version, table.Rows, table.Columns + 1);
    }
    public static HyphenChange DeleteRow(string source, int caret, int version)
    {
        var spot = Open(source, caret, version); var table = spot.Table; var edits = new List<Edit>();
        if (table.Rows == 1) throw new ArgumentException(T("The last row cannot be deleted."));
        if (spot.InRow(spot.Row).Any(c => c.RowSpan > 1)) throw new ArgumentException(T("Split the vertically merged cells first."));
        foreach (var c in table.Cells.Where(c => c.Row < spot.Row && spot.Covers(c, spot.Row))) Span(spot, edits, c, "rowspan", c.RowSpan - 1);
        int start = spot.RowStart(spot.Row); edits.Add(new(start, spot.RowStart(spot.Row + 1) - start, ""));
        return Finish(spot, edits, start, version, table.Rows - 1, table.Columns);
    }
    public static HyphenChange DeleteColumn(string source, int caret, int version)
    {
        var spot = Open(source, caret, version); var table = spot.Table; var edits = new List<Edit>();
        if (table.Columns == 1) throw new ArgumentException(T("The last column cannot be deleted."));
        int column = spot.Cell?.Column ?? 0;
        foreach (var c in table.Cells.Where(c => c.Column <= column && column < c.Column + c.ColumnSpan))
            if (c.ColumnSpan > 1) Span(spot, edits, c, "colspan", c.ColumnSpan - 1);
            else { int start = c.Content.Span.Start; edits.Add(new(start, spot.CellEnd(c) - start, "")); }
        Header(spot, edits, table.Columns - 1, widths => widths.RemoveAt(column));
        return Finish(spot, edits, spot.RowStart(spot.Row), version, table.Rows, table.Columns - 1);
    }
    public static HyphenChange MergeRight(string source, int caret, int version)
    {
        var spot = Open(source, caret, version); var cell = spot.Cell ?? throw new ArgumentException(T("Put the cursor in a cell.")); var edits = new List<Edit>();
        int next = cell.Column + cell.ColumnSpan;
        if (next >= spot.Table.Columns) throw new ArgumentException(T("There is no cell to the right."));
        var neighbor = spot.InRow(cell.Row).FirstOrDefault(c => c.Column == next);
        if (neighbor is null && spot.Table.Cells.Any(c => c.Column == next && spot.Covers(c, cell.Row))) throw new ArgumentException(T("These cells cannot be merged."));
        if (neighbor is not null && neighbor.RowSpan != cell.RowSpan) throw new ArgumentException(T("Only cells of the same height can be merged."));
        Absorb(spot, edits, neighbor);
        Span(spot, edits, cell, "colspan", cell.ColumnSpan + (neighbor?.ColumnSpan ?? 1));
        return Finish(spot, edits, caret, version, spot.Table.Rows, spot.Table.Columns);
    }
    public static HyphenChange MergeDown(string source, int caret, int version)
    {
        var spot = Open(source, caret, version); var cell = spot.Cell ?? throw new ArgumentException(T("Put the cursor in a cell.")); var edits = new List<Edit>();
        int next = cell.Row + cell.RowSpan;
        var neighbor = spot.Table.Cells.FirstOrDefault(c => c.Row == next && c.Column == cell.Column) ?? throw new ArgumentException(T("There is no cell below."));
        if (neighbor.ColumnSpan != cell.ColumnSpan) throw new ArgumentException(T("Only cells of the same width can be merged."));
        Absorb(spot, edits, neighbor);
        Span(spot, edits, cell, "rowspan", cell.RowSpan + neighbor.RowSpan);
        return Finish(spot, edits, caret, version, spot.Table.Rows, spot.Table.Columns);
    }
    public static HyphenChange Unmerge(string source, int caret, int version)
    {
        var spot = Open(source, caret, version); var cell = spot.Cell ?? throw new ArgumentException(T("Put the cursor in a cell.")); var edits = new List<Edit>();
        if (cell.RowSpan == 1 && cell.ColumnSpan == 1) throw new ArgumentException(T("This is not a merged cell."));
        Span(spot, edits, cell, "colspan", 1); Span(spot, edits, cell, "rowspan", 1);
        string cells(int count) => string.Concat(Enumerable.Repeat(Cell + spot.Eol, count));
        if (cell.ColumnSpan > 1) edits.Add(new(spot.CellEnd(cell), 0, cells(cell.ColumnSpan - 1)));
        for (int row = cell.Row + 1; row < cell.Row + cell.RowSpan; row++) edits.Add(new(Before(spot, row, cell.Column), 0, cells(cell.ColumnSpan)));
        return Finish(spot, edits, caret, version, spot.Table.Rows, spot.Table.Columns);
    }

    // Where a new cell goes in a row so that it lands right of `column`.
    private static int Before(Spot spot, int row, int column) => spot.InRow(row).FirstOrDefault(c => c.Column > column)?.Content.Span.Start ?? spot.RowStart(row + 1);
    private static void Absorb(Spot spot, List<Edit> edits, WeftTableCell? cell)
    {
        if (cell is null) return;
        if (cell.Content.Value.Length > 0 || cell.Body.Count > 0) throw new ArgumentException(T("Clear the cell being merged first."));
        edits.Add(new(cell.Content.Span.Start, spot.CellEnd(cell) - cell.Content.Span.Start, ""));
    }
    private static void Span(Spot spot, List<Edit> edits, WeftTableCell cell, string name, int value)
        => Attribute(spot.Source, edits, cell.Content.Attributes, End(spot.Source, cell.Content.Span.Start + cell.Content.Span.Length, cell.Content.Span.Start), name, value == 1 ? null : value.ToString(CultureInfo.InvariantCulture));
    private static void Header(Spot spot, List<Edit> edits, int columns, Action<List<string>> changeWidths)
    {
        int start = spot.Table.Span.Start, line = spot.Source.IndexOf('\n', start); if (line < 0) line = spot.Source.Length;
        int end = End(spot.Source, line, start); var attributes = spot.Table.Attributes;
        Attribute(spot.Source, edits, attributes, end, "cols", columns.ToString(CultureInfo.InvariantCulture));
        if (attributes.FirstOrDefault(a => a.Name == "widths") is not { } widths) return;
        var list = widths.Value.Split(',').Select(w => w.Trim()).ToList(); changeWidths(list);
        Attribute(spot.Source, edits, attributes, end, "widths", string.Join(',', list));
    }
    private static int End(string source, int end, int start) { while (end > start && char.IsWhiteSpace(source[end - 1])) end--; return end; }
    // null removes the attribute together with the space before it.
    private static void Attribute(string source, List<Edit> edits, IReadOnlyList<WeftAttribute> attributes, int insertAt, string name, string? value)
    {
        var old = attributes.FirstOrDefault(a => a.Name == name);
        if (old is null) { if (value is not null) edits.Add(new(insertAt, 0, " - " + name + " " + value)); return; }
        int end = End(source, old.Span.Start + old.Span.Length, old.Span.Start);
        edits.Add(value is null ? new(old.Span.Start - 1, end - old.Span.Start + 1, "") : new(old.Span.Start, end - old.Span.Start, "- " + name + " " + value));
    }
    // An attribute without a value, one of a set that exclude each other.
    private static void Flag(string source, List<Edit> edits, IReadOnlyList<WeftAttribute> attributes, int insertAt, string[] names, string? value)
    {
        var old = attributes.FirstOrDefault(a => names.Contains(a.Name));
        if (old is null) { if (value is not null) edits.Add(new(insertAt, 0, " - " + value)); return; }
        int end = End(source, old.Span.Start + old.Span.Length, old.Span.Start);
        edits.Add(value is null ? new(old.Span.Start - 1, end - old.Span.Start + 1, "") : new(old.Span.Start, end - old.Span.Start, "- " + value));
    }

    private static Spot Open(string source, int caret, int version)
    {
        var document = WeftParser.Parse(source, version);
        if (!document.IsValid) throw new ArgumentException(T("Fix the grammar errors first."));
        var index = document.Blocks.ToList().FindIndex(b => b is WeftTable t && Holds(t, caret));
        if (index < 0) throw new ArgumentException(T("Put the cursor in a table."));
        string eol = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var table = (WeftTable)document.Blocks[index]; int end = End(source, table.Span.Start + table.Span.Length, table.Span.Start);
        int line = source.LastIndexOf('\n', end - 1) + 1;
        if (source[line..end].Trim() != ";")
        {
            int mark = End(source, end - 1, table.Span.Start);
            source = source[..mark] + eol + ";" + source[end..]; if (caret > mark) caret = mark;
            document = WeftParser.Parse(source, version); table = (WeftTable)document.Blocks[index]; end = End(source, table.Span.Start + table.Span.Length, table.Span.Start);
            line = source.LastIndexOf('\n', end - 1) + 1;
        }
        int row = RowOf(table, caret);
        return new(source, table, row, CellOf(table, row, caret), line, eol);
    }
    private static HyphenChange Finish(Spot spot, List<Edit> edits, int caret, int version, int rows, int columns)
    {
        string result = spot.Source; int moved = caret;
        foreach (var edit in edits.Select((e, i) => (Edit: e, Order: i)).OrderByDescending(e => e.Edit.Start).ThenByDescending(e => e.Order).Select(e => e.Edit))
        {
            result = result[..edit.Start] + edit.Text + result[(edit.Start + edit.Length)..];
            if (edit.Start < caret) moved += edit.Text.Length - Math.Min(edit.Length, caret - edit.Start);
        }
        var after = WeftParser.Parse(result, version);
        if (!after.IsValid) throw new ArgumentException(after.Diagnostics[0].Message);
        if (!after.Blocks.OfType<WeftTable>().Any(t => t.Rows == rows && t.Columns == columns)) throw new ArgumentException(T("The table could not be changed."));
        return new(result, new(Math.Clamp(moved, 0, result.Length), 0));
    }
}
