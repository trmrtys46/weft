using System.Globalization;
using System.Text;

namespace Weft;

/// <summary>The whole parse result as stable, readable text: one node per line, children indented two spaces.
/// The shared cases (addons/weft/tests/cases) compare against it, so any game using the addon can check that a source still
/// parses the same. Positions are UTF-16 offsets into the source written as @start+length. Diagnostic messages are left out
/// (their wording may change); their codes and positions are kept.</summary>
public static class WeftDump
{
    public static string Write(WeftResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var text = new StringBuilder();
        void Line(int depth, string line) => text.Append(' ', depth * 2).Append(line).Append('\n');
        Line(0, "weft " + result.Version + (result.IsValid ? "" : " invalid"));
        foreach (var d in result.Diagnostics) Line(0, "error " + d.Code + " " + Span(d.Span));
        foreach (var block in result.Blocks) Block(block, 0, Line);
        return text.ToString();
    }

    private static void Block(WeftBlock block, int depth, Action<int, string> line)
    {
        switch (block)
        {
            case WeftText t: line(depth, "text " + Quote(t.Text) + " " + Span(t.Span)); break;
            case WeftLink l: line(depth, "link " + Span(l.Span)); Element(l.Element, depth + 1, line); break;
            case WeftGroup g:
                line(depth, "group " + g.Direction.ToString().ToLowerInvariant() + (g.Terminated ? "" : " open") + " " + Span(g.Span));
                Attributes(g.Attributes, depth + 1, line);
                foreach (var e in g.Elements) Element(e, depth + 1, line);
                break;
            case WeftParagraph p:
                line(depth, "paragraph " + p.Kind.ToString().ToLowerInvariant() + (p.Alignment is { } a ? " align=" + Lower(a) : "") + " " + Span(p.Span));
                foreach (var l in p.Lines)
                {
                    line(depth + 1, "line " + l.Level + (l.Marker.Length > 0 ? " " + Quote(l.Marker) : "") + " " + Span(l.Source));
                    Runs(l.Runs, depth + 2, line);
                }
                break;
            case WeftTable t:
                line(depth, $"table {t.Rows}x{t.Columns}" + (t.Terminated ? "" : " open") + " " + Span(t.Span));
                Attributes(t.Attributes, depth + 1, line);
                foreach (var r in t.RowSettings) Element(r, depth + 1, line);
                foreach (var c in t.Cells)
                {
                    line(depth + 1, $"cell {c.Row},{c.Column} span {c.RowSpan}x{c.ColumnSpan}");
                    Element(c.Content, depth + 2, line);
                    foreach (var b in c.Body) Block(b, depth + 2, line);
                }
                break;
            default: line(depth, "unknown " + block.GetType().Name + " " + Span(block.Span)); break;
        }
    }

    private static void Element(WeftElement e, int depth, Action<int, string> line)
    {
        line(depth, e.Kind + " " + Quote(e.Value) + " " + Span(e.ValueSpan) + " in " + Span(e.Span) + (e.OwnerIndex is { } o ? " owner " + o : ""));
        Attributes(e.Attributes, depth + 1, line);
        if (e.Runs is { } runs) Runs(runs, depth + 1, line);
    }

    private static void Attributes(IReadOnlyList<WeftAttribute> attributes, int depth, Action<int, string> line)
    {
        foreach (var a in attributes) line(depth, "- " + a.Name + " " + Quote(a.Value) + " " + Span(a.Span) + (a.ValueSpan is { } v ? " value " + Span(v) : ""));
    }

    private static void Runs(IReadOnlyList<WeftRun> runs, int depth, Action<int, string> line)
    {
        foreach (var r in runs)
        {
            line(depth, "run " + Quote(r.Text) + " " + Span(r.Source) + Style(r.Style) + (r.Link is { } l ? " link " + Span(l) : ""));
            if (r.Note is { } note) { line(depth + 1, "note " + Span(note.Inner)); Runs(note.Runs, depth + 2, line); }
        }
    }

    private static string Style(WeftStylePatch s)
    {
        var parts = new List<string>();
        if (s.Bold is { } b) parts.Add(b ? "bold" : "-bold");
        if (s.Italic is { } i) parts.Add(i ? "italic" : "-italic");
        if (s.Underline is { } u) parts.Add(u ? "underline" : "-underline");
        if (s.Strikethrough is { } k) parts.Add(k ? "strike" : "-strike");
        if (s.FontSize is { } size) parts.Add("size=" + size.ToString(CultureInfo.InvariantCulture));
        if (s.TextColor is { } color) parts.Add("color=" + Color(color));
        if (s.Background is { } back) parts.Add("bg=" + Color(back));
        if (s.BorderColor is { } border) parts.Add("border=" + Color(border));
        if (s.Alignment is { } align) parts.Add("align=" + Lower(align));
        return parts.Count == 0 ? "" : " " + string.Join(" ", parts);
    }

    private static string Color(uint argb) => "#" + argb.ToString("X8", CultureInfo.InvariantCulture);
    private static string Lower(Enum value) => value.ToString().ToLowerInvariant();
    private static string Span(WeftSpan s) => "@" + s.Start + "+" + s.Length;

    // A string as one line: quotes, backslashes and control characters escaped.
    private static string Quote(string value)
    {
        var text = new StringBuilder("\"");
        foreach (var c in value)
            text.Append(c switch
            {
                '"' => "\\\"", '\\' => "\\\\", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t",
                < ' ' => "\\u" + ((int)c).ToString("X4", CultureInfo.InvariantCulture),
                _ => c.ToString()
            });
        return text.Append('"').ToString();
    }
}
