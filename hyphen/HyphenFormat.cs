using System.Text.RegularExpressions;
using Weft;
using static Weft.WeftLocale;

namespace Hyphen;

// The source after a tool ran, and what to select in it.
public sealed record HyphenChange(string Source, WeftSpan Selection);

// Toolbar edits of the text under a selection. Each edit writes ordinary Weft syntax, so the result reads the same in every
// screen; one that would turn an object command into text or break the grammar is refused.
public static partial class HyphenFormat
{
    private readonly record struct Piece(int Start, int Length);
    [GeneratedRegex(@"^ *(#{1,6} |- |\d+\. |> )")] private static partial Regex LinePrefix();

    // Toggles a pair like ** on each selected line (a pair never crosses lines). With no selection the pair opens at the caret.
    public static HyphenChange Mark(string source, WeftSpan selection, string mark, int version)
    {
        if (selection.Length == 0)
        {
            int at = selection.Start;
            bool between = at >= mark.Length && at + mark.Length <= source.Length && string.CompareOrdinal(source, at - mark.Length, mark, 0, mark.Length) == 0
                && string.CompareOrdinal(source, at, mark, 0, mark.Length) == 0;
            return between ? Checked(source, new(source.Remove(at - mark.Length, mark.Length * 2), new(at - mark.Length, 0)), version)
                : Checked(source, new(source.Insert(at, mark + mark), new(at + mark.Length, 0)), version);
        }
        var pieces = Pieces(source, selection); if (pieces.Count == 0) return new(source, selection);
        bool Wrapped(Piece p) => Outside(source, p, mark) || Inside(source, p, mark);
        var remove = pieces.All(Wrapped);
        return Rewrite(source, pieces, version, p =>
        {
            if (!remove) return Wrapped(p) ? null : (p.Start, p.Length, mark + source.Substring(p.Start, p.Length) + mark, mark.Length, p.Length);
            if (Outside(source, p, mark)) return (p.Start - mark.Length, p.Length + mark.Length * 2, source.Substring(p.Start, p.Length), 0, p.Length);
            int inner = p.Length - mark.Length * 2;
            return (p.Start, p.Length, source.Substring(p.Start + mark.Length, inner), 0, inner);
        });
    }

    // Sets one style (b, u, 18px, #RRGGBB, bg #RRGGBB) on each selected line through {text - style}. A selection in such a group
    // changes the group: the same kind of style is replaced, and pressing b or u again takes it away.
    public static HyphenChange Style(string source, WeftSpan selection, string attribute, int version)
    {
        var group = selection.Length == 0 || !selection.Contains(source, '\n') ? Group(source, selection) : null;
        if (group is { } found)
        {
            var parts = Split(source.Substring(found.Start + 1, found.Length - 2));
            var attributes = parts.Skip(1).ToList(); int index = attributes.FindIndex(a => Family(a) == Family(attribute));
            bool toggleOff = index >= 0 && attributes[index] == attribute && attribute is "b" or "u" or "i" or "cnt" or "rgt" or "lft";
            if (toggleOff) attributes.RemoveAt(index); else if (index >= 0) attributes[index] = attribute; else attributes.Add(attribute);
            string text = parts[0];
            string value = attributes.Count == 0 ? Plain(text) : "{" + text + " - " + string.Join(" - ", attributes) + "}";
            int offset = attributes.Count == 0 ? 0 : 1, shown = attributes.Count == 0 ? value.Length : text.Length;
            return Checked(source, new(source[..found.Start] + value + source[(found.Start + found.Length)..], new(found.Start + offset, shown)), version);
        }
        if (selection.Length == 0) throw new ArgumentException(T("Select the text to style."));
        var pieces = Pieces(source, selection); if (pieces.Count == 0) return new(source, selection);
        return Rewrite(source, pieces, version, p =>
        {
            string text = source.Substring(p.Start, p.Length);
            if (text.AsSpan().IndexOfAny('{', '}') >= 0) throw new ArgumentException(T("Styled text cannot be styled again inside."));
            string written = NeedsQuotes(text) ? "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"" : text;
            return (p.Start, p.Length, "{" + written + " - " + attribute + "}", 1, written.Length);
        });
    }

    // Aligns each selected line as a whole (lft, cnt, rgt) through {line - cnt}; the same alignment again takes it away.
    public static HyphenChange Align(string source, WeftSpan selection, string attribute, int version)
    {
        int first = LineStart(source, selection.Start), last = LineStart(source, Math.Max(selection.Start, selection.Start + selection.Length - 1));
        var starts = new List<int>();
        for (int line = first; line <= last && line <= source.Length; line = LineEnd(source, line) + 1) starts.Add(line);
        string result = source;
        int lastStop = LineEnd(source, starts[^1]);
        foreach (int line in Enumerable.Reverse(starts))
        {
            int stop = LineEnd(result, line), from = line + LinePrefix().Match(result[line..stop]).Length, to = stop;
            while (from < to && char.IsWhiteSpace(result[from])) from++;
            while (to > from && char.IsWhiteSpace(result[to - 1])) to--;
            if (to == from) continue;
            var whole = new WeftSpan(from, to - from);
            bool plainLeft = attribute == "lft" && Group(result, whole) is null;
            if (!plainLeft)
            {
                string next = Style(result, whole, attribute, version).Source;
                lastStop += next.Length - result.Length;
                result = next;
            }
        }
        return new(result, new(first, Math.Max(0, lastStop - first)));
    }

    // Toggles a line kind on each selected line: "# "…"###### ", "- ", "1. " (numbered in order) or "> ".
    public static HyphenChange Line(string source, WeftSpan selection, string prefix, int version)
    {
        int first = LineStart(source, selection.Start), end = LineEnd(source, Math.Max(selection.Start, selection.Start + selection.Length - 1));
        var lines = source[first..end].Split('\n');
        bool numbered = prefix == "1. ";
        bool Same(string line) => LinePrefix().Match(line) is { Success: true } m && (numbered ? char.IsAsciiDigit(m.Value.TrimStart()[0]) : m.Value.TrimStart() == prefix);
        bool remove = lines.Where(l => l.Trim().Length > 0).All(Same);
        int number = 1;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r'), tail = lines[i][line.Length..]; if (line.Trim().Length == 0) continue;
            string body = LinePrefix().Replace(line, "", 1);
            lines[i] = (remove ? "" : numbered ? number++ + ". " : prefix) + body + tail;
        }
        string written = string.Join('\n', lines);
        return Checked(source, new(source[..first] + written + source[end..], new(first, written.Length)), version);
    }

    // Marks the selection as a [[link]], or takes the marks away when it is one already.
    public static HyphenChange Link(string source, WeftSpan selection, int version)
    {
        if (selection.Length == 0) return Mark(source, selection, "[[", "]]", version);
        var pieces = Pieces(source, selection);
        if (pieces.Count != 1) throw new ArgumentException(T("Select a link within one line."));
        return Mark(source, new(pieces[0].Start, pieces[0].Length), "[[", "]]", version);
    }
    private static HyphenChange Mark(string source, WeftSpan selection, string open, string close, int version)
    {
        int at = selection.Start, length = selection.Length;
        if (at >= open.Length && at + length + close.Length <= source.Length && string.CompareOrdinal(source, at - open.Length, open, 0, open.Length) == 0
            && string.CompareOrdinal(source, at + length, close, 0, close.Length) == 0)
            return Checked(source, new(source.Remove(at + length, close.Length).Remove(at - open.Length, open.Length), new(at - open.Length, length)), version);
        return Checked(source, new(source.Insert(at + length, close).Insert(at, open), new(at + open.Length, length)), version);
    }

    // Turns the selection into a footnote at its place, or opens an empty one at the caret.
    public static HyphenChange Note(string source, WeftSpan selection, int version)
    {
        if (version < WeftNotes.MinimumVersion) throw new ArgumentException(T("This text's grammar has no footnotes."));
        if (source.IndexOf('\n', selection.Start, selection.Length) >= 0) throw new ArgumentException(T("Select a footnote within one line."));
        return Checked(source, new(source.Insert(selection.Start + selection.Length, "]").Insert(selection.Start, "[* "), new(selection.Start + 3, selection.Length)), version);
    }

    // A block of lines under the caret's line; inside a table it goes, indented, into the cell above.
    public static HyphenChange Block(string source, int at, string block, int version)
    {
        int end = LineEnd(source, at);
        HyphenChange Under(string text)
        {
            string written = (source.Length == 0 ? "" : "\n") + text + (end == source.Length ? "\n" : "");
            int caret = end + (source.Length == 0 ? 0 : 1) + text.Length;
            return new(source[..end] + written + source[end..], new(caret, 0));
        }
        var before = WeftParser.Parse(source, version); var plain = Under(block);
        if (!before.IsValid || WeftParser.Parse(plain.Source, version).IsValid) return plain;
        var indented = Under(string.Join('\n', block.Split('\n').Select(line => "  " + line)));
        if (WeftParser.Parse(indented.Source, version).IsValid) return indented;
        throw new ArgumentException(T("Nothing can be inserted below this line."));
    }

    private static bool Contains(this WeftSpan span, string source, char value) => source.IndexOf(value, span.Start, span.Length) >= 0;
    private static bool Outside(string source, Piece p, string mark) => p.Start >= mark.Length && p.Start + p.Length + mark.Length <= source.Length
        && string.CompareOrdinal(source, p.Start - mark.Length, mark, 0, mark.Length) == 0 && string.CompareOrdinal(source, p.Start + p.Length, mark, 0, mark.Length) == 0;
    private static bool Inside(string source, Piece p, string mark) => p.Length > mark.Length * 2
        && string.CompareOrdinal(source, p.Start, mark, 0, mark.Length) == 0 && string.CompareOrdinal(source, p.Start + p.Length - mark.Length, mark, 0, mark.Length) == 0;

    // The selected text of each line, without its surrounding spaces and without the marker that makes the line a heading or list.
    private static List<Piece> Pieces(string source, WeftSpan selection)
    {
        var pieces = new List<Piece>(); int end = selection.Start + selection.Length;
        for (int line = LineStart(source, selection.Start); line < end;)
        {
            int stop = LineEnd(source, line), from = Math.Max(line, selection.Start), to = Math.Min(stop, end);
            var prefix = LinePrefix().Match(source[line..stop]);
            if (prefix.Success) from = Math.Max(from, line + prefix.Length);
            while (from < to && char.IsWhiteSpace(source[from])) from++;
            while (to > from && char.IsWhiteSpace(source[to - 1])) to--;
            if (to > from) pieces.Add(new(from, to - from));
            line = stop + 1;
        }
        return pieces;
    }
    private static int LineStart(string source, int at) => at == 0 ? 0 : source.LastIndexOf('\n', at - 1) + 1;
    private static int LineEnd(string source, int at) { int next = source.IndexOf('\n', Math.Min(at, source.Length)); return next < 0 ? source.Length : next; }

    // Pieces are rewritten last to first so earlier offsets stay true. The selection covers the text they keep.
    private static HyphenChange Rewrite(string source, List<Piece> pieces, int version, Func<Piece, (int Start, int Length, string Text, int Inner, int InnerLength)?> rewrite)
    {
        var edits = pieces.Select(rewrite).ToArray();
        string result = source; int selectEnd = -1, selectStart = 0; long delta = 0;
        for (int i = pieces.Count - 1; i >= 0; i--)
        {
            if (edits[i] is not { } edit) continue;
            result = result[..edit.Start] + edit.Text + result[(edit.Start + edit.Length)..];
            delta += edit.Text.Length - edit.Length;
        }
        long shift = 0;
        for (int i = 0; i < pieces.Count; i++)
        {
            int start = pieces[i].Start + (int)shift, stop = start + pieces[i].Length;
            if (edits[i] is { } edit)
            {
                start = edit.Start + (int)shift + edit.Inner; stop = start + edit.InnerLength;
                shift += edit.Text.Length - edit.Length;
            }
            if (i == 0) selectStart = start;
            selectEnd = stop;
        }
        return Checked(source, new(result, new(selectStart, selectEnd - selectStart)), version);
    }

    private static string Family(string attribute) => attribute is "lft" or "cnt" or "rgt" ? "align" : attribute.StartsWith("bg", StringComparison.Ordinal) ? "bg" : attribute.StartsWith('#') ? "color" : attribute.EndsWith("px", StringComparison.Ordinal) ? "size" : attribute;
    private static string Plain(string text) => text.Length >= 2 && text[0] == '"' && text[^1] == '"' ? text[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\") : text;
    private static WeftSpan? Group(string source, WeftSpan selection)
    {
        int line = LineStart(source, selection.Start), stop = LineEnd(source, selection.Start), end = selection.Start + selection.Length;
        if (stop <= line) return null;
        int from = Math.Min(selection.Start, stop - 1);
        int open = source.LastIndexOf('{', from, from - line + 1);
        if (open < line) return null;
        int close = source.IndexOf('}', open, stop - open);
        if (close < 0 || close + 1 < end) return null;
        string inner = source.Substring(open + 1, close - open - 1);
        return !inner.Contains('{') && HasSeparator(inner) ? new WeftSpan(open, close + 1 - open) : null;
    }
    private static bool NeedsQuotes(string text) => text.Contains('"') || text.EndsWith('\\') || HasSeparator(text);
    private static bool HasSeparator(string text)
    {
        bool quote = false;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\') { i++; continue; }
            if (text[i] == '"') { quote = !quote; continue; }
            if (!quote && text[i] == '-' && i > 0 && char.IsWhiteSpace(text[i - 1])) return true;
        }
        return false;
    }
    // Text and attributes of {…}; a quoted text may hold " - ".
    private static List<string> Split(string inner)
    {
        var parts = new List<string>(); int start = 0; bool quote = false;
        for (int i = 0; i < inner.Length; i++)
        {
            if (inner[i] == '\\') { i++; continue; }
            if (inner[i] == '"') quote = !quote;
            else if (!quote && inner[i] == '-' && i > 0 && char.IsWhiteSpace(inner[i - 1])) { parts.Add(inner[start..i].Trim()); start = i + 1; }
        }
        parts.Add(inner[start..].Trim()); return parts;
    }

    // Object commands, and the parts of each table, are the same before and after: an edit of text cannot change them.
    private static string Shape(WeftResult document) => string.Join('|', document.Blocks.Where(b => b is not (WeftParagraph or WeftText)).Select(b => b switch
    { WeftTable t => $"table{t.Columns}x{t.Rows}:{t.Cells.Count}", WeftGroup g => $"group{g.Elements.Count}", _ => "link" }));
    internal static HyphenChange Checked(string source, HyphenChange change, int version)
    {
        var before = WeftParser.Parse(source, version); if (!before.IsValid) return change;
        var after = WeftParser.Parse(change.Source, version);
        if (!after.IsValid) throw new ArgumentException(after.Diagnostics[0].Message);
        if (Shape(before) != Shape(after)) throw new ArgumentException(T("Object lines cannot be styled."));
        return change;
    }
}
