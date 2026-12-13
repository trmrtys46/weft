using static Weft.WeftLocale;

namespace Weft;

public enum WeftParagraphKind { Text, Heading, List, Quote, Blank }

// A visible piece of text. Source covers its original characters including hidden escapes;
// Link is the [[...]] interior that hosts bind to a stable target.
public sealed record WeftRun(string Text, WeftSpan Source, WeftStylePatch Style)
{
    public WeftSpan? Link { get; init; }
    // Grammar 10: a footnote mark, which shows no text of its own.
    public WeftNote? Note { get; init; }
    internal WeftRun Remap(Func<WeftSpan, WeftSpan> map) => this with { Source = map(Source), Link = Link is { } l ? map(l) : null, Note = Note?.Remap(map) };
}

// Level is the heading level (1-3) or list depth (1-3); Marker is the list mark as written.
public sealed record WeftLine(int Level, string Marker, IReadOnlyList<WeftRun> Runs, WeftSpan Source);

/// <summary>Grammar 7 body text. Derived from the unchanged source; never stored on its own.</summary>
public sealed record WeftParagraph(WeftParagraphKind Kind, IReadOnlyList<WeftLine> Lines, WeftSpan Source) : WeftBlock(Source)
{
    // Grammar 9: a line written whole as {text - cnt}. Such lines form their own block; null follows the surroundings.
    public WeftAlignment? Alignment { get; init; }
    public static WeftParagraph FromRuns(IReadOnlyList<WeftRun> runs, WeftSpan source) =>
        new(WeftParagraphKind.Text, Array.AsReadOnly(new[] { new WeftLine(0, "", runs, source) }), source);

    internal WeftParagraph Remap(Func<WeftSpan, WeftSpan> map) => new(Kind, Array.AsReadOnly(Lines.Select(l =>
        l with { Source = map(l.Source), Runs = Array.AsReadOnly(l.Runs.Select(r => r.Remap(map)).ToArray()) }).ToArray()), map(Span)) { Alignment = Alignment };

    public IEnumerable<WeftRun> Runs => Lines.SelectMany(l => l.Runs);
}

/// <summary>Collects consecutive body lines of one kind into paragraph blocks.</summary>
internal sealed class WeftParagraphBuilder(int version, List<WeftDiagnostic> errors)
{
    private readonly List<WeftLine> _lines = new();
    private WeftParagraphKind _kind;
    private WeftAlignment? _alignment;
    private int _start, _end;

    // start/end cover the whole source line including its terminator; line excludes it.
    internal void Add(string line, int start, int end, List<WeftBlock> blocks)
    {
        var (kind, level, marker, content) = Classify(line, version);
        var runs = kind == WeftParagraphKind.Blank ? Array.Empty<WeftRun>()
            : WeftInline.Parse(line[content..], i => start + content + i, version, errors, kind == WeftParagraphKind.Text, kind != WeftParagraphKind.Heading);
        var alignment = LineAlignment(runs, new(start, line.Length));
        if (_lines.Count > 0 && (kind != _kind || kind == WeftParagraphKind.Heading || alignment != _alignment)) Flush(blocks);
        if (_lines.Count == 0) { _kind = kind; _start = start; _alignment = alignment; }
        _lines.Add(new(level, marker, runs, new(start, line.Length)));
        _end = end;
    }

    internal void Flush(List<WeftBlock> blocks)
    {
        if (_lines.Count == 0) return;
        blocks.Add(new WeftParagraph(_kind, Array.AsReadOnly(_lines.ToArray()), new(_start, _end - _start)) { Alignment = _alignment });
        _lines.Clear();
    }

    // Alignment belongs to a whole line, so it must cover all of the line's text.
    private WeftAlignment? LineAlignment(IReadOnlyList<WeftRun> runs, WeftSpan line)
    {
        var aligned = runs.Where(r => r.Style.Alignment is not null).ToArray(); if (aligned.Length == 0) return null;
        if (runs.Any(r => r.Style.Alignment != aligned[0].Style.Alignment && r.Text.Trim().Length > 0))
            errors.Add(new("WEFT_ALIGN", T("Alignment can only wrap a whole line."), line));
        return aligned[0].Style.Alignment;
    }

    private static (WeftParagraphKind Kind, int Level, string Marker, int Content) Classify(string line, int version)
    {
        if (string.IsNullOrWhiteSpace(line)) return (WeftParagraphKind.Blank, 0, "", 0);
        int hashes = 0; while (hashes < line.Length && line[hashes] == '#') hashes++;
        if (hashes >= 1
            && hashes <= (version >= WeftOutline.MinimumVersion ? 6 : 3)
            && hashes < line.Length
            && line[hashes] == ' ') return (WeftParagraphKind.Heading, hashes, "", hashes + 1);
        if (line == ">") return (WeftParagraphKind.Quote, 1, "", 1);
        if (line.StartsWith("> ", StringComparison.Ordinal)) return (WeftParagraphKind.Quote, 1, "", 2);
        int spaces = 0; while (spaces < line.Length && line[spaces] == ' ') spaces++;
        if (spaces % 2 == 0 && spaces <= 4)
        {
            int level = spaces / 2 + 1;
            if (line.AsSpan(spaces).StartsWith("- ")) return (WeftParagraphKind.List, level, "•", spaces + 2);
            int digits = 0; while (spaces + digits < line.Length && digits < 10 && char.IsAsciiDigit(line[spaces + digits])) digits++;
            if (digits is >= 1 and <= 9 && line.AsSpan(spaces + digits).StartsWith(". "))
                return (WeftParagraphKind.List, level, line.Substring(spaces, digits + 1), spaces + digits + 2);
        }
        return (WeftParagraphKind.Text, 0, "", 0);
    }
}
