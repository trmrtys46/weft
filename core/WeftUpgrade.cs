using System.Text;
using static Weft.WeftLocale;

namespace Weft;

// Stored text keeps the grammar it was written in and reads by it. An edit carries it to the current one, with what would newly
// act as syntax written as letters, so it reads the same as before. Every result is proved by reading it back.
public static class WeftUpgrade
{
    public static string ToCurrent(string source, int grammar)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (grammar is < 1 or > WeftParser.CurrentVersion) throw new ArgumentOutOfRangeException(nameof(grammar));
        if (grammar == WeftParser.CurrentVersion) return source;
        var before = WeftParser.Parse(source, grammar);
        string current = source;
        if (grammar < 7) current = EscapePreParagraph(source, before);
        else if (grammar < WeftOutline.MinimumVersion) current = EscapeDeepHeadings(source, before);
        var written = new StringBuilder(current);
        for (int pass = 0; pass < 32; pass++)
        {
            var notes = WeftNotes.Of(WeftParser.Parse(current));
            if (notes.Count == 0) break;
            foreach (var mark in notes.Reverse()) written.Insert(mark.Source.Start, '\\');
            current = written.ToString();
        }
        var after = WeftParser.Parse(current);
        if (before.IsValid != after.IsValid || WeftVisibleText.Of(before).Text != WeftVisibleText.Of(after).Text)
            throw new FormatException(T("The text could not be moved to the new grammar."));
        return current;
    }

    private static string EscapePreParagraph(string source, WeftResult before)
    {
        var edits = new List<(WeftSpan Span, string Text)>();
        void Collect(IReadOnlyList<WeftBlock> blocks)
        {
            int fenceLength = 0;
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case WeftText text:
                        string line = text.Text.TrimEnd('\r', '\n');
                        string eol = text.Text[line.Length..];
                        int ticks = 0; while (ticks < line.Length && line[ticks] == '`') ticks++;
                        if (fenceLength > 0 || ticks >= 3)
                        {
                            if (fenceLength == 0) fenceLength = ticks;
                            else if (ticks >= fenceLength && string.IsNullOrWhiteSpace(line[ticks..])) fenceLength = 0;
                            continue;
                        }
                        if (line.Length > 0 && !StaysPlainLine(line))
                            edits.Add((text.Span, WeftWriter.Inline(line) + eol));
                        break;
                    case WeftGroup group:
                        foreach (var element in group.Elements)
                            if (element.Kind == "caption" && element.Value.Length > 0 && !StaysPlainInline(element.Value))
                                edits.Add((element.ValueSpan, WeftWriter.Quoted(element.Value)));
                        break;
                    case WeftTable table:
                        foreach (var cell in table.Cells)
                        {
                            if (cell.Content.Value.Length > 0 && !StaysPlainInline(cell.Content.Value))
                                edits.Add((cell.Content.ValueSpan, WeftWriter.Quoted(cell.Content.Value)));
                            Collect(cell.Body);
                        }
                        break;
                }
            }
        }
        Collect(before.Blocks);
        return Apply(source, edits);
    }

    private static string EscapeDeepHeadings(string source, WeftResult before)
    {
        var edits = new List<(WeftSpan Span, string Text)>();
        void Collect(IReadOnlyList<WeftBlock> blocks)
        {
            foreach (var block in blocks)
            {
                if (block is WeftParagraph { Kind: WeftParagraphKind.Text } paragraph)
                {
                    foreach (var line in paragraph.Lines)
                    {
                        string text = source.Substring(line.Source.Start, line.Source.Length);
                        int hashes = 0; while (hashes < text.Length && text[hashes] == '#') hashes++;
                        if (hashes is >= 4 and <= 6 && hashes < text.Length && text[hashes] == ' ')
                            edits.Add((new(line.Source.Start, 0), "\\"));
                    }
                }
                else if (block is WeftTable table)
                    foreach (var cell in table.Cells) Collect(cell.Body);
            }
        }
        Collect(before.Blocks);
        return Apply(source, edits);
    }

    private static bool StaysPlainLine(string line)
    {
        var parsed = WeftParser.Parse(line, WeftParser.CurrentVersion);
        if (!parsed.IsValid || parsed.Blocks.Count != 1 || parsed.Blocks[0] is not WeftParagraph { Kind: WeftParagraphKind.Text } p || p.Alignment is not null) return false;
        return p.Lines.Count == 1 && IsLiteralRuns(p.Lines[0].Runs, line);
    }

    private static bool StaysPlainInline(string text)
    {
        var errors = new List<WeftDiagnostic>();
        var runs = WeftInline.Parse(text, i => i, WeftParser.CurrentVersion, errors);
        return errors.Count == 0 && IsLiteralRuns(runs, text);
    }

    private static bool IsLiteralRuns(IReadOnlyList<WeftRun> runs, string expected) =>
        runs.Count == 1 && runs[0].Text == expected && runs[0].Style == new WeftStylePatch() && runs[0].Link is null && runs[0].Note is null;

    private static string Apply(string source, List<(WeftSpan Span, string Text)> edits)
    {
        if (edits.Count == 0) return source;
        var result = new StringBuilder(source);
        foreach (var (span, text) in edits.OrderByDescending(e => e.Span.Start))
        {
            result.Remove(span.Start, span.Length);
            result.Insert(span.Start, text);
        }
        return result.ToString();
    }
}
