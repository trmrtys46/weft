using System.Text;
using static Weft.WeftLocale;

namespace Weft;

/// <summary>Grammar 7 inline marks: **bold**, __underline__, ~~strike~~, {text - attrs}, [[link]], \ escapes.
/// Body text never fails: unmatched marks stay literal. Only attributes inside {…} are diagnosed.</summary>
internal static class WeftInline
{
    internal const int MaximumLinkCharacters = 200;
    private abstract record Atom;
    private sealed record Plain(string Text, int From, int To) : Atom;
    private sealed record Mark(char Kind, int From) : Atom;
    private sealed record Link(int From, int To) : Atom;
    private sealed record Note(int From, int To, WeftNote Value) : Atom;
    private sealed record Group(IReadOnlyList<WeftRun> Runs) : Atom;

    // text[i] comes from source position(i); position(text.Length) is the end of the text.
    // A heading's text names it in lists and contents, so it holds no footnote.
    internal static IReadOnlyList<WeftRun> Parse(string text, Func<int, int> position, int version, List<WeftDiagnostic> errors,
        bool lineStart = false, bool notes = true) => Parse(text, position, version, errors, lineStart, true, notes && version >= WeftNotes.MinimumVersion);

    // A quoted element value: unescapes \" and \\ like the element grammar while keeping source positions.
    internal static IReadOnlyList<WeftRun> ParseValue(string line, int lineStart, int start, int end, bool quoted, int version, List<WeftDiagnostic> errors)
    {
        if (!quoted) return Parse(line[start..end], i => lineStart + start + i, version, errors);
        var text = new StringBuilder(); var positions = new List<int>();
        for (int i = start + 1; i < end - 1; i++)
        {
            positions.Add(lineStart + i);
            if (line[i] == '\\' && i + 1 < end - 1 && line[i + 1] is '\\' or '"') i++;
            text.Append(line[i]);
        }
        positions.Add(lineStart + end - 1);
        return Parse(text.ToString(), i => positions[i], version, errors, false, true, version >= WeftNotes.MinimumVersion);
    }

    private static bool Escapable(char c) => c < 128 && (char.IsPunctuation(c) || char.IsSymbol(c));

    private static IReadOnlyList<WeftRun> Parse(string text, Func<int, int> position, int version, List<WeftDiagnostic> errors, bool lineStart, bool braces, bool notes)
    {
        var atoms = new List<Atom>();
        for (int i = 0; i < text.Length;)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < text.Length && Escapable(text[i + 1])) { atoms.Add(new Plain(text[i + 1].ToString(), i, i + 2)); i += 2; continue; }
            // A leading backslash cancels the meaning of the whole line, such as "\photo)".
            if (c == '\\' && lineStart && i == 0) { atoms.Add(new Plain("", 0, 1)); i++; continue; }
            if (c == '[' && i + 1 < text.Length && text[i + 1] == '[' && TryLink(text, i) is { } close)
            { atoms.Add(new Link(i + 2, close)); i = close + 2; continue; }
            if (c == '[' && notes && TryNote(text, i, position, version, errors) is { } note)
            { atoms.Add(note); i = note.To; continue; }
            if (c == '{' && braces && TryGroup(text, i, position, version, errors, notes) is { } group)
            { atoms.Add(group.Atom); i = group.End; continue; }
            if (c is '*' or '_' or '~' && i + 1 < text.Length && text[i + 1] == c) { atoms.Add(new Mark(c, i)); i += 2; continue; }
            atoms.Add(new Plain(c.ToString(), i, i + 1)); i++;
        }
        // Pair marks. The first close wins; marks opened inside it that are still open stay literal.
        var pairs = new List<(int Open, int Close, char Kind)>(); var open = new List<int>();
        for (int i = 0; i < atoms.Count; i++)
        {
            if (atoms[i] is not Mark mark) continue;
            int found = open.FindLastIndex(o => ((Mark)atoms[o]).Kind == mark.Kind);
            if (found < 0) { open.Add(i); continue; }
            int start = open[found]; open.RemoveRange(found, open.Count - found);
            if (i > start + 1) pairs.Add((start, i, mark.Kind));
        }
        var paired = pairs.SelectMany(p => new[] { p.Open, p.Close }).ToHashSet();
        var depth = new Dictionary<char, int[]> { ['*'] = new int[atoms.Count + 1], ['_'] = new int[atoms.Count + 1], ['~'] = new int[atoms.Count + 1] };
        foreach (var (o, c, kind) in pairs) { depth[kind][o + 1]++; depth[kind][c]--; }
        int bold = 0, underline = 0, strike = 0;
        var runs = new List<WeftRun>();
        WeftSpan Span(int from, int to) => new(position(from), position(to) - position(from));
        void Add(WeftRun run)
        {
            if (runs.Count > 0 && runs[^1] is { Link: null, Note: null } last && run.Link is null && run.Note is null && last.Style == run.Style
                && last.Source.Start + last.Source.Length == run.Source.Start)
                runs[^1] = last with { Text = last.Text + run.Text, Source = new(last.Source.Start, last.Source.Length + run.Source.Length) };
            else runs.Add(run);
        }
        for (int i = 0; i < atoms.Count; i++)
        {
            bold += depth['*'][i]; underline += depth['_'][i]; strike += depth['~'][i];
            if (paired.Contains(i)) continue;
            var marks = new WeftStylePatch(Bold: bold > 0 ? true : null, Underline: underline > 0 ? true : null, Strikethrough: strike > 0 ? true : null);
            switch (atoms[i])
            {
                case Plain p: Add(new(p.Text, Span(p.From, p.To), marks)); break;
                case Mark m: Add(new(new string(m.Kind, 2), Span(m.From, m.From + 2), marks)); break;
                case Link l: Add(new(text[l.From..l.To], Span(l.From, l.To), marks) { Link = Span(l.From, l.To) }); break;
                case Note n: Add(new("", Span(n.From, n.To), marks) { Note = n.Value }); break;
                case Group g: foreach (var run in g.Runs) Add(run with { Style = Merge(marks, run.Style) }); break;
            }
        }
        return Array.AsReadOnly(runs.Where(r => r.Text.Length > 0 || r.Link is not null || r.Note is not null).ToArray());
    }

    private static WeftStylePatch Merge(WeftStylePatch outer, WeftStylePatch inner) => new(inner.FontSize ?? outer.FontSize,
        inner.TextColor ?? outer.TextColor, inner.Background ?? outer.Background, inner.BorderColor ?? outer.BorderColor,
        inner.Alignment ?? outer.Alignment, inner.Bold ?? outer.Bold, inner.Italic ?? outer.Italic, inner.Underline ?? outer.Underline,
        inner.Strikethrough ?? outer.Strikethrough);

    private static int? TryLink(string text, int start)
    {
        int close = text.IndexOf("]]", start + 2, StringComparison.Ordinal);
        if (close < 0) return null;
        int length = close - start - 2;
        var inner = text.AsSpan(start + 2, length);
        if (length is < 1 or > MaximumLinkCharacters || inner.Contains("[[", StringComparison.Ordinal) || inner.IndexOfAny('\r', '\n') >= 0) return null;
        return close;
    }

    // [* text]: closes at its own ], past escapes, links and paired brackets. An empty or unclosed one is plain text. A note holds
    // no note, so a reader never follows one from inside the list.
    private static Note? TryNote(string text, int start, Func<int, int> position, int version, List<WeftDiagnostic> errors)
    {
        if (string.CompareOrdinal(text, start, "[* ", 0, 3) != 0) return null;
        int depth = 1;
        for (int i = start + 3; i < text.Length; i++)
        {
            if (text[i] == '\\') { i++; continue; }
            if (text[i] == '[' && TryLink(text, i) is { } link) { i = link + 1; continue; }
            if (text[i] == '[') depth++;
            else if (text[i] == ']' && --depth == 0)
            {
                int from = start + 3; string inner = text[from..i];
                if (inner.Trim().Length == 0) return null;
                var runs = Parse(inner, n => position(from + n), version, errors, false, true, false);
                return new(start, i + 1, new(runs, new(position(from), position(i) - position(from))));
            }
        }
        return null;
    }

    // {value - attr - attr}: braces without an attribute separator, nested or unclosed braces are plain text.
    private static (Atom Atom, int End)? TryGroup(string text, int start, Func<int, int> position, int version, List<WeftDiagnostic> errors, bool notes)
    {
        var separators = new List<int>(); bool quote = false; int close = -1;
        for (int i = start + 1; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\') { i++; continue; }
            if (c == '"') { quote = !quote; continue; }
            if (quote) continue;
            if (c == '{') return null;
            if (c == '}') { close = i; break; }
            if (c == '-' && i > start + 1 && char.IsWhiteSpace(text[i - 1])) separators.Add(i);
        }
        if (close < 0 || separators.Count == 0) return null;
        WeftSpan Span(int from, int to) => new(position(from), position(to) - position(from));
        int valueStart = start + 1, valueEnd = separators[0];
        while (valueStart < valueEnd && char.IsWhiteSpace(text[valueStart])) valueStart++;
        while (valueEnd > valueStart && char.IsWhiteSpace(text[valueEnd - 1])) valueEnd--;
        var attributes = new List<WeftAttribute>();
        for (int n = 0; n < separators.Count; n++)
        {
            int a = separators[n], b = n + 1 < separators.Count ? separators[n + 1] : close;
            var decoded = WeftRules.Decode(text[(a + 1)..b].Trim(), version);
            attributes.Add(new(decoded.Name, decoded.Value, Span(a, b)));
        }
        string raw = text[valueStart..valueEnd]; var valueSpan = Span(valueStart, valueEnd);
        int before = errors.Count;
        bool quoted = raw.Length >= 2 && raw[0] == '"' && raw[^1] == '"' && !HasUnescapedQuote(raw[1..^1]);
        if (raw.Length == 0) errors.Add(new("WEFT_REQUIRED", T("Text to style is required."), valueSpan));
        else if (!quoted && raw.Contains('"')) errors.Add(new("WEFT_STRING", T("Text containing quotes must be quoted as a whole."), valueSpan));
        var element = new WeftElement("span", raw, valueSpan, Array.AsReadOnly(attributes.ToArray()), Span(start, close + 1), null);
        WeftRules.Validate(element, errors, version);
        var style = errors.Count == before ? WeftStyles.FromElement(element, version) : new WeftStylePatch();
        IReadOnlyList<WeftRun> runs;
        if (quoted)
        {
            var literal = new StringBuilder();
            for (int i = 1; i < raw.Length - 1; i++) { if (raw[i] == '\\' && raw[i + 1] is '\\' or '"') i++; literal.Append(raw[i]); }
            runs = new[] { new WeftRun(literal.ToString(), valueSpan, new()) };
        }
        else runs = Parse(raw, i => position(valueStart + i), version, errors, false, false, notes);
        return (new Group(Array.AsReadOnly(runs.Select(r => r with { Style = Merge(style, r.Style) }).ToArray())), close + 1);
    }

    private static bool HasUnescapedQuote(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\') { i++; continue; }
            if (text[i] == '"') return true;
        }
        return false;
    }
}
