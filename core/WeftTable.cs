using static Weft.WeftLocale;

namespace Weft;

public sealed record WeftTableCell(WeftElement Content, int Row, int Column, int RowSpan, int ColumnSpan)
{
    public IReadOnlyList<WeftBlock> Body { get; init; } = Array.Empty<WeftBlock>();
}
public sealed record WeftTable(IReadOnlyList<WeftAttribute> Attributes, int Columns, int Rows,
    IReadOnlyList<WeftTableCell> Cells, bool Terminated, WeftSpan Source) : WeftBlock(Source)
{
    public IReadOnlyList<WeftElement> RowSettings { get; init; } = Array.Empty<WeftElement>();
}

internal static class WeftTableParser
{
    internal sealed record Result(WeftTable Table, int End, IReadOnlyList<WeftDiagnostic> Errors);
    internal static Result Read(string source, int start, int version, CancellationToken cancel)
    {
        var errors = new List<WeftDiagnostic>(); var cells = new List<WeftTableCell>();
        var rowSettings = new List<WeftElement>();
        int pos = start, row = -1, cols = 1; bool done = false;
        int? activeCell = null; bool canAttachBody = false; int bodyCharacters = 0, bodyBlocks = 0;
        IReadOnlyList<WeftAttribute> attributes = Array.Empty<WeftAttribute>();
        // Bounded occupancy, never one UI Node per cell.
        var occupied = new bool[256, 64];
        while (pos < source.Length)
        {
            cancel.ThrowIfCancellationRequested();
            int newline = source.IndexOf('\n', pos); int end = newline < 0 ? source.Length : newline + 1;
            string line = source[pos..end].TrimEnd('\r', '\n');
            if (version >= 4 && pos != start && line.TrimEnd() == ";") { done = true; pos = end; break; }
            if (version >= 4 && line.StartsWith("  ", StringComparison.Ordinal))
            {
                int bodyStart = pos;
                while (pos < source.Length)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (pos + 1 >= source.Length || source[pos] != ' ' || source[pos + 1] != ' ') break;
                    int next = source.IndexOf('\n', pos); pos = next < 0 ? source.Length : next + 1;
                }
                bodyCharacters += pos - bodyStart;
                if (!canAttachBody || activeCell is null)
                    errors.Add(new("WEFT_CELL_BODY", T("Indented text needs a valid cell above it."), new(bodyStart, pos - bodyStart)));
                else if (bodyCharacters > WeftCellBody.MaximumCharactersPerTable)
                    errors.Add(new("WEFT_LIMIT", T("The table's indented text is too long."), new(bodyStart, pos - bodyStart)));
                else
                {
                    var body = WeftCellBody.Parse(source, bodyStart, pos, version, cancel);
                    bodyBlocks += body.Blocks.Count;
                    if (bodyBlocks > 4096) errors.Add(new("WEFT_LIMIT", T("Too many blocks in the table."), new(bodyStart, pos - bodyStart)));
                    else cells[activeCell.Value] = cells[activeCell.Value] with { Body = body.Blocks };
                    errors.AddRange(body.Diagnostics.Take(Math.Max(0, WeftParser.MaximumDiagnostics - errors.Count)));
                }
                canAttachBody = false;
                if (errors.Count >= WeftParser.MaximumDiagnostics) break;
                continue;
            }
            bool first = pos == start, nextRow = line.StartsWith("(row)", StringComparison.Ordinal), cell = line.StartsWith("(cell)", StringComparison.Ordinal);
            if (!first && !nextRow && !cell) break;
            if (line.Length > WeftParser.MaximumLineCharacters || cells.Count >= 4096 || (nextRow && row == 255) || errors.Count >= WeftParser.MaximumDiagnostics)
            {
                errors.Add(new("WEFT_LIMIT", T("The table is too large."), new(pos, end - pos)));
                if (first) pos = end;
                break;
            }
            string kind = first ? "table" : nextRow ? "row" : "cell";
            canAttachBody = false; activeCell = null;
            int before = errors.Count;
            var element = WeftParser.ReadElement(line, pos, nextRow ? 5 : 6, kind, null, errors, version, out done);
            if (first)
            {
                attributes = element.Attributes;
                if (element.Value.Length != 0) errors.Add(new("WEFT_VALUE", T("Give table settings as ' - ' attributes."), element.ValueSpan));
                if (before == errors.Count)
                {
                    cols = WeftGrid.Columns(attributes, 1);
                    WeftGrid.ValidateSettings(attributes, cols, false, errors, element.Span);
                }
            }
            else if (nextRow)
            {
                row++;
                rowSettings.Add(element);
                if (element.Value.Length != 0) errors.Add(new("WEFT_VALUE", T("A row takes no text; add cells after it."), element.ValueSpan));
            }
            else if (before == errors.Count)
            {
                if (row < 0) errors.Add(new("WEFT_ROW", T("Start a row with (row) before its cells."), element.Span));
                else
                {
                    int column = 0; while (column < cols && occupied[row, column]) column++;
                    int across = WeftGrid.Integer(element.Attributes, "colspan", 1), down = WeftGrid.Integer(element.Attributes, "rowspan", 1);
                    if (column + across > cols || row + down > 256)
                        errors.Add(new("WEFT_SPAN", T("The merged cell goes past the table's edge."), element.Span));
                    else
                    {
                        bool overlap = false;
                        for (int r = row; r < row + down; r++) for (int c = column; c < column + across; c++) overlap |= occupied[r, c];
                        if (overlap) errors.Add(new("WEFT_SPAN", T("The merged cell overlaps another cell."), element.Span));
                        else
                        {
                            for (int r = row; r < row + down; r++) for (int c = column; c < column + across; c++) occupied[r, c] = true;
                            cells.Add(new(element, row, column, down, across));
                            activeCell = cells.Count - 1; canAttachBody = true;
                        }
                    }
                }
            }
            pos = end; if (done) break;
        }
        if (!done) errors.Add(new("WEFT_UNCLOSED", T("The table needs a closing ;."), new(pos, 0)));
        if (row < 0 || cells.Count == 0) errors.Add(new("WEFT_ROW", T("The table needs rows and cells."), new(start, pos - start)));
        foreach (var cell in cells)
            if (cell.Row + cell.RowSpan > row + 1) errors.Add(new("WEFT_SPAN", T("There are not enough rows for the vertical merge."), cell.Content.Span));
            else if (Enumerable.Range(cell.Row, cell.RowSpan).Select(r => WeftFolds.Folds(rowSettings[r])).Distinct().Count() > 1)
                errors.Add(new("WEFT_FOLD", T("Folding and non-folding rows cannot be merged vertically."), cell.Content.Span));
        return new(new(attributes, cols, row + 1, Array.AsReadOnly(cells.ToArray()), done, new(start, pos - start))
            { RowSettings = Array.AsReadOnly(rowSettings.ToArray()) }, pos,
            Array.AsReadOnly(errors.Take(WeftParser.MaximumDiagnostics).ToArray()));
    }
}

public sealed record WeftPlacedTableCell(WeftTableCell Cell, WeftRectangle Bounds);
public sealed record WeftFoldToggle(WeftFold Fold, WeftRectangle Bounds, bool Open);
public sealed record WeftTablePlacement(double Width, double Height, IReadOnlyList<WeftPlacedTableCell> Cells)
{
    // Cells are table-local; the host applies this offset once to the entire table.
    public double X { get; init; }
    public IReadOnlyList<WeftFoldToggle> Toggles { get; init; } = Array.Empty<WeftFoldToggle>();
}

// Following rows marked `fld` (grammar 8) are one fold, an inclusive range of rows that a host may close behind one toggle.
public sealed record WeftFold(int FirstRow, int LastRow);
public static class WeftFolds
{
    internal static bool Folds(WeftElement row) => row.Attributes.Any(a => a.Name == "fld");
    public static IReadOnlyList<WeftFold> Of(WeftTable table)
    {
        var folds = new List<WeftFold>();
        for (int r = 0; r < table.Rows; r++)
        {
            if (!Folds(table.RowSettings[r])) continue;
            int last = r; while (last + 1 < table.Rows && Folds(table.RowSettings[last + 1])) last++;
            folds.Add(new(r, last)); r = last;
        }
        return Array.AsReadOnly(folds.ToArray());
    }
}

public static class WeftTableLayout
{
    // The share of a cell's spare height above its content; what is written wins over the host's own habit.
    public static double VerticalPlace(WeftTableCell cell, double fallback) => cell.Content.Attributes.FirstOrDefault(a => a.Name is "top" or "mid" or "bot")?.Name switch
    {
        "top" => 0, "mid" => .5, "bot" => 1, _ => fallback
    };
    // The inner margin of the table's cells where it is written; otherwise the host's.
    public static double? Padding(WeftTable table) => table.Attributes.Any(a => a.Name == "pad") ? WeftTableSizing.Length(table.Attributes, "pad", 0, 0) : null;

    // Cell measurement includes the host's font, wrapping and padding at the supplied width.
    public static WeftTablePlacement Calculate(WeftResult document, int blockIndex, double availableWidth,
        Func<WeftElement, double, double> measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        return CalculateContent(document, blockIndex, availableWidth, (cell, width) =>
        {
            if (cell.Body.Count > 0) throw new ArgumentException("Cells with a body must be measured with CalculateContent.");
            return measure(cell.Content, width);
        });
    }

    // With `open`, each fold gets a toggle row `toggleHeight` tall above its rows, which stay only while `open` says so;
    // closed rows are not measured. Without it every row is simply shown.
    public static WeftTablePlacement CalculateContent(WeftResult document, int blockIndex, double availableWidth,
        Func<WeftTableCell, double, double> measure, Func<WeftFold, bool>? open = null, double toggleHeight = 0)
    {
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(measure);
        if (!document.IsValid || document.Version is < 3 or > WeftParser.CurrentVersion || document.Blocks[blockIndex] is not WeftTable table || !table.Terminated)
            throw new ArgumentException("A complete, valid table is required.");
        // Reparse this bounded table to reject forged public records and contradictory span metadata.
        if (table.Span.Start < 0 || table.Span.Length <= 0 || table.Span.Start > document.Source.Length - table.Span.Length)
            throw new ArgumentException("The table's source span is invalid.");
        var verified = WeftTableParser.Read(document.Source, table.Span.Start, document.Version, default);
        if (verified.Errors.Count > 0 || verified.Table.Span != table.Span) throw new ArgumentException("The table source is invalid.");
        table = verified.Table;
        WeftGrid.Measure(availableWidth, false);
        double width = Math.Min(availableWidth, WeftTableSizing.Length(table.Attributes, "wid", availableWidth, availableWidth));
        var widths = document.Version >= 6 ? WeftTableSizing.Columns(table.Attributes, table.Columns, width)
            : WeftGrid.Widths(table.Attributes, table.Columns, width).Widths;
        width = widths.Sum();
        var x = new double[table.Columns + 1]; for (int i = 0; i < table.Columns; i++) x[i + 1] = x[i] + widths[i];
        var folds = open is null ? Array.Empty<WeftFold>() : WeftFolds.Of(table);
        var closed = new bool[table.Rows];
        foreach (var fold in folds) if (!open!(fold)) for (int r = fold.FirstRow; r <= fold.LastRow; r++) closed[r] = true;
        var heights = new double[table.Rows];
        for (int r = 0; r < table.Rows; r++) heights[r] = closed[r] ? 0 : WeftTableSizing.Length(table.RowSettings[r].Attributes, "hei", 0, 0);
        var shown = table.Cells.Where(c => !closed[c.Row]).ToArray();
        var minimums = shown.Select(c =>
        {
            double h = measure(c, x[c.Column + c.ColumnSpan] - x[c.Column]); WeftGrid.Measure(h); return (Cell: c, Height: h);
        }).ToArray();
        // Single rows first; then distribute only each spanning cell's unmet minimum equally.
        foreach (var item in minimums.OrderBy(c => c.Cell.RowSpan).ThenBy(c => c.Cell.Row).ThenBy(c => c.Cell.Column))
        {
            var cell = item.Cell; double current = 0;
            for (int r = cell.Row; r < cell.Row + cell.RowSpan; r++) current += heights[r];
            double extra = Math.Max(0, item.Height - current) / cell.RowSpan;
            for (int r = cell.Row; r < cell.Row + cell.RowSpan; r++) heights[r] += extra;
        }
        // Each toggle takes its place above its fold's rows, open or closed.
        var y = new double[table.Rows]; double bottom = 0; var toggles = new List<WeftFoldToggle>();
        for (int r = 0; r < table.Rows; r++)
        {
            if (folds.FirstOrDefault(f => f.FirstRow == r) is { } fold)
            { toggles.Add(new(fold, new(0, bottom, width, toggleHeight), !closed[r])); bottom += toggleHeight; }
            y[r] = bottom; bottom += heights[r];
        }
        WeftGrid.Measure(bottom);
        double offset = table.Attributes.Any(a => a.Name == "rgt") ? availableWidth - width
            : table.Attributes.Any(a => a.Name == "cnt") ? (availableWidth - width) / 2 : 0;
        return new(width, bottom, Array.AsReadOnly(shown.Select(c => new WeftPlacedTableCell(c,
            new(x[c.Column], y[c.Row], x[c.Column + c.ColumnSpan] - x[c.Column], y[c.Row + c.RowSpan - 1] + heights[c.Row + c.RowSpan - 1] - y[c.Row]))).ToArray()))
            { X = offset, Toggles = Array.AsReadOnly(toggles.ToArray()) };
    }
}
