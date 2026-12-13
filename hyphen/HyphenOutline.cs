using System.Text.RegularExpressions;
using Weft;

namespace Hyphen;

public enum HyphenObjectKind { Table, Photo, Link }

// The source lines of one object, for the editor's line numbers. Second tells two touching objects of one kind apart.
public readonly record struct HyphenObject(int FirstLine, int LastLine, HyphenObjectKind Kind, bool Second);

public enum HyphenTokenKind { Command, Attribute, String, Heading, Marker, Link, Style }
public readonly record struct HyphenToken(int Start, int Length, HyphenTokenKind Kind);

public static partial class HyphenOutline
{
    // Top-level objects written as commands, in source order. Headings, paragraphs and lists are ordinary text and are not listed.
    public static IReadOnlyList<HyphenObject> Objects(WeftResult document)
    {
        var starts = LineStarts(document.Source);
        int LineOf(int offset) => Line(starts, offset);
        var objects = new List<HyphenObject>();
        foreach (var block in document.Blocks)
        {
            var kind = Kind(block); if (kind is null || block.Span.Length == 0) continue;
            int first = LineOf(block.Span.Start), last = LineOf(block.Span.Start + block.Span.Length - 1);
            if (objects.Count > 0 && objects[^1] is { } before && before.LastLine + 1 == first && before.Kind == kind)
            {
                objects.Add(new(first, last, kind.Value, !before.Second)); continue;
            }
            objects.Add(new(first, last, kind.Value, false));
        }
        return objects.AsReadOnly();
    }
    // The lines the errors point at. An error at the very end of a line (a missing closing mark) stays on that line.
    public static IReadOnlyList<int> ErrorLines(WeftResult document)
    {
        var starts = LineStarts(document.Source); var source = document.Source;
        return document.Diagnostics.Select(d =>
        {
            int at = Math.Clamp(d.Span.Start, 0, source.Length);
            return Line(starts, d.Span.Length == 0 && at > 0 && source[at - 1] == '\n' ? at - 1 : at);
        }).Distinct().ToArray();
    }
    private static List<int> LineStarts(string source)
    {
        var starts = new List<int> { 0 };
        for (int i = source.IndexOf('\n'); i >= 0; i = source.IndexOf('\n', i + 1)) starts.Add(i + 1);
        return starts;
    }
    private static int Line(List<int> starts, int offset) { int at = starts.BinarySearch(offset); return at >= 0 ? at : ~at - 1; }
    private static HyphenObjectKind? Kind(WeftBlock block) => block switch
    {
        WeftTable => HyphenObjectKind.Table,
        WeftGroup => HyphenObjectKind.Photo,
        WeftLink => HyphenObjectKind.Link,
        _ => null
    };

    [GeneratedRegex(@"^(table\)|\(row\)|\(cell\)|photo\)|\(photo\)|\((?="")|link\)|\(w;|\(h;|\(w(?=\s|$)|\(h(?=\s|$)|;\s*$)")] private static partial Regex Command();
    [GeneratedRegex(@"^  (photo\)|\(photo\)|\((?="")|link\)|\(w;|\(h;|\(w(?=\s|$)|\(h(?=\s|$)|;\s*$)")] private static partial Regex IndentedCommand();
    [GeneratedRegex("\"(?:\\\\.|[^\"\\\\])*\"")] private static partial Regex Quoted();
    [GeneratedRegex(@"(?<=\s)-\s?[^\s""-][^\s""]*(?: [^\s""-][^\s""]*)?")] private static partial Regex Setting();
    [GeneratedRegex(@"^#{1,6} .*$")] private static partial Regex Heading();
    [GeneratedRegex(@"^ *(- |\d+\. )|^>( |$)")] private static partial Regex LineMark();
    [GeneratedRegex(@"\*\*|__|~~|\[\* ")] private static partial Regex InlineMark();
    [GeneratedRegex(@"\[\[[^\[\]\n]{1,200}\]\]")] private static partial Regex InlineLink();
    [GeneratedRegex(@"\{[^{}\n]* -\s?[^}\n]+\}")] private static partial Regex InlineStyle();

    // Colour ranges of one source line, sorted and never overlapping (UTF-16 offsets into the line).
    public static IReadOnlyList<HyphenToken> Tokens(string line)
    {
        var tokens = new List<HyphenToken>();
        void Add(Regex pattern, HyphenTokenKind kind)
        {
            foreach (Match m in pattern.Matches(line))
                if (m.Length > 0 && !tokens.Any(t => m.Index < t.Start + t.Length && t.Start < m.Index + m.Length)) tokens.Add(new(m.Index, m.Length, kind));
        }
        if (Command().Match(line) is { Success: true } command)
        {
            tokens.Add(new(0, command.Length, HyphenTokenKind.Command));
            Add(Quoted(), HyphenTokenKind.String); Add(Setting(), HyphenTokenKind.Attribute);
        }
        else if (IndentedCommand().Match(line) is { Success: true } indented)
        {
            tokens.Add(new(2, indented.Groups[1].Length, HyphenTokenKind.Command));
            Add(Quoted(), HyphenTokenKind.String); Add(Setting(), HyphenTokenKind.Attribute);
        }
        Add(Heading(), HyphenTokenKind.Heading); Add(LineMark(), HyphenTokenKind.Marker);
        Add(InlineLink(), HyphenTokenKind.Link); Add(InlineStyle(), HyphenTokenKind.Style); Add(InlineMark(), HyphenTokenKind.Marker);
        tokens.Sort((a, b) => a.Start.CompareTo(b.Start));
        return tokens.AsReadOnly();
    }
}
