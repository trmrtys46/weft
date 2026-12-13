using System.Text;
using static Weft.WeftLocale;

namespace Weft;

/// <summary>Independent, non-executing Weft foundation. Plain body text remains lossless.</summary>
public static class WeftParser
{
    public const int CurrentVersion = 10;
    public const int MaximumCharacters = 2_000_000;
    public const int MaximumLineCharacters = 16_384;
    public const int MaximumElementsPerGroup = 1024;
    public const int MaximumDiagnostics = 1024;
    public const int MaximumBlocks = 32_768;

    public static WeftResult Parse(string source, int version = CurrentVersion, CancellationToken cancellation = default)
        => ParseContent(source, version, cancellation, true);

    internal static WeftResult ParseContent(string source, int version, CancellationToken cancellation, bool allowTables)
    {
        ArgumentNullException.ThrowIfNull(source);
        var blocks = new List<WeftBlock>(); var errors = new List<WeftDiagnostic>();
        var elements = new List<WeftElement>(); int groupStart = 0, groupEnd = 0; int? owner = null;
        int fenceLength = 0;
        var text = new WeftParagraphBuilder(version, errors);
        void Error(string code, string message, WeftSpan span) { if (errors.Count < MaximumDiagnostics) errors.Add(new(code, message, span)); }
        void Flush(bool terminated, WeftDirection direction = WeftDirection.Vertical, IReadOnlyList<WeftAttribute>? attributes = null)
        {
            text.Flush(blocks);
            if (elements.Count == 0) return;
            if (!terminated) Error("WEFT_UNCLOSED", T("The group needs a closing mark."), new(groupEnd, 0));
            blocks.Add(new WeftGroup(Array.AsReadOnly(elements.ToArray()), direction, terminated, new(groupStart, groupEnd - groupStart))
                { Attributes = attributes ?? Array.Empty<WeftAttribute>() });
            elements.Clear(); owner = null;
        }
        WeftResult Result() => new(source, version, Array.AsReadOnly(blocks.ToArray()), Array.AsReadOnly(errors.Take(MaximumDiagnostics).ToArray()));
        if ((version < 1 || version > CurrentVersion) || source.Length > MaximumCharacters)
        {
            Error((version < 1 || version > CurrentVersion) ? "WEFT_VERSION" : "WEFT_LIMIT", T("Unsupported grammar version or input limit."), new(0, source.Length));
            blocks.Add(new WeftText(source, new(0, source.Length))); return Result();
        }
        for (int start = 0; start < source.Length;)
        {
            cancellation.ThrowIfCancellationRequested();
            if (blocks.Count >= MaximumBlocks - 2)
            {
                Flush(false); Error("WEFT_LIMIT", T("Too many blocks."), new(start, source.Length - start));
                blocks.Add(new WeftText(source[start..], new(start, source.Length - start))); break;
            }
            int newline = source.IndexOf('\n', start); int end = newline < 0 ? source.Length : newline + 1;
            string line = source[start..end].TrimEnd('\r', '\n'); var span = new WeftSpan(start, end - start);
            int ticks = 0; while (ticks < line.Length && line[ticks] == '`') ticks++;
            if (fenceLength > 0 || ticks >= 3)
            {
                Flush(false);
                if (fenceLength == 0) fenceLength = ticks;
                else if (ticks >= fenceLength && string.IsNullOrWhiteSpace(line[ticks..])) fenceLength = 0;
                blocks.Add(new WeftText(source[start..end], span)); start = end; continue;
            }
            if (version >= 3 && line.StartsWith("table)", StringComparison.Ordinal))
            {
                Flush(false);
                if (!allowTables)
                {
                    Error("WEFT_NESTING", T("Tables inside cells are not supported yet."), span);
                    blocks.Add(new WeftText(source[start..end], span)); start = end; continue;
                }
                var table = WeftTableParser.Read(source, start, version, cancellation);
                blocks.Add(table.Table);
                errors.AddRange(table.Errors.Take(Math.Max(0, MaximumDiagnostics - errors.Count)));
                start = table.End; continue;
            }
            bool nextPhoto = line.StartsWith("(photo)", StringComparison.Ordinal);
            bool firstPhoto = line.StartsWith("photo)", StringComparison.Ordinal);
            bool caption = line.StartsWith("(\"", StringComparison.Ordinal);
            string closing = line.TrimEnd();
            bool close = closing is "(w;" or "(h;";
            bool extendedClose = version >= 3 && (closing.StartsWith("(h ", StringComparison.Ordinal) || closing.StartsWith("(w ", StringComparison.Ordinal));
            close |= extendedClose;
            // From grammar 9 only object lines have a limit: a document's text may hold a long unbroken line.
            if (line.Length > MaximumLineCharacters
                && (version < WeftOutline.MinimumVersion || firstPhoto || nextPhoto || caption || close || line.StartsWith("link)", StringComparison.Ordinal)))
            {
                Flush(false); Error("WEFT_LIMIT", T("The line is too long."), span);
                blocks.Add(new WeftText(source[start..end], span)); start = end; continue;
            }
            if (version >= 5 && line.StartsWith("link)", StringComparison.Ordinal))
            {
                Flush(false);
                var link = ReadElement(line, start, 5, "link", null, errors, version, out bool terminated);
                if (!terminated) Error("WEFT_UNCLOSED", T("The link needs a closing ;."), span);
                blocks.Add(new WeftLink(link, span));
            }
            else if (close && elements.Count > 0)
            {
                var direction = closing[1] == 'h' ? WeftDirection.Horizontal : WeftDirection.Vertical;
                IReadOnlyList<WeftAttribute>? settings = null;
                bool terminated = true;
                if (extendedClose)
                {
                    var layout = ReadElement(line, start, 2, direction == WeftDirection.Horizontal ? "horizontal" : "vertical", null, errors, version, out terminated);
                    settings = layout.Attributes;
                    if (layout.Value.Length > 0) Error("WEFT_VALUE", T("A layout line takes attributes only."), layout.ValueSpan);
                    if (!errors.Any(d => d.Span.Start >= start))
                        WeftGrid.ValidateSettings(settings, direction == WeftDirection.Vertical ? 1 : elements.Count(e => e.Kind == "photo"), direction == WeftDirection.Vertical, errors, span);
                }
                groupEnd = end; Flush(terminated, direction, settings);
                if (errors.Count > MaximumDiagnostics) errors.RemoveRange(MaximumDiagnostics, errors.Count - MaximumDiagnostics);
            }
            else if (firstPhoto || nextPhoto || caption)
            {
                if (firstPhoto) Flush(false);
                if ((nextPhoto || caption) && elements.Count == 0)
                {
                    text.Flush(blocks);
                    Error("WEFT_ORPHAN", T("There is no object above to attach to."), span); blocks.Add(new WeftText(source[start..end], span)); start = end; continue;
                }
                if (elements.Count >= MaximumElementsPerGroup)
                {
                    Flush(false); Error("WEFT_LIMIT", T("Too many items in the group."), span);
                    blocks.Add(new WeftText(source[start..end], span)); start = end; continue;
                }
                if (elements.Count == 0) groupStart = start;
                groupEnd = end;
                int offset = firstPhoto ? 6 : nextPhoto ? 7 : 1;
                var parsed = ReadElement(line, start, offset, caption ? "caption" : "photo", caption ? owner : null, errors, version, out bool terminated);
                if (!caption) owner = elements.Count;
                else if (owner is null || !elements[owner.Value].Attributes.Any(a => a.Name == "des") || elements.Any(e => e.Kind == "caption" && e.OwnerIndex == owner))
                    Error("WEFT_CAPTION", T("A caption needs a photo with des, and a photo takes one caption."), span);
                elements.Add(parsed);
                if (errors.Count > MaximumDiagnostics) errors.RemoveRange(MaximumDiagnostics, errors.Count - MaximumDiagnostics);
                if (terminated) Flush(true);
            }
            else
            {
                if (elements.Count > 0 || close) Flush(false);
                if (close) { Error("WEFT_ORPHAN", T("There is no group to close."), span); blocks.Add(new WeftText(source[start..end], span)); }
                else AddText(blocks, text, source, line, start, end, version);
            }
            start = end;
        }
        Flush(false); return Result();
    }

    // Grammar 7 groups ordinary lines into paragraphs; older grammars keep one literal block per line.
    private static void AddText(List<WeftBlock> blocks, WeftParagraphBuilder text, string source, string line, int start, int end, int version)
    {
        if (version >= 7) text.Add(line, start, end, blocks);
        else blocks.Add(new WeftText(source[start..end], new(start, end - start)));
    }

    internal static WeftElement ReadElement(string line, int lineStart, int offset, string kind, int? owner,
        List<WeftDiagnostic> errors, int version, out bool terminated)
    {
        var separators = new List<int>(); bool quote = false, escape = false; int stop = line.Length; terminated = false;
        // Grammar 7 cell/caption text may hold {text - attrs}; its separators belong to the inline group.
        bool inline = version >= 7 && kind is "cell" or "caption";
        var braces = new List<(int Open, int Close)>();
        for (int i = offset; i < line.Length; i++)
        {
            char c = line[i];
            if (escape) { escape = false; continue; }
            if (c == '\\') { escape = true; continue; }
            if (c == '"') { quote = !quote; continue; }
            if (quote) continue;
            if (inline && braces.Count > 0 && i <= braces[^1].Close) continue;
            if (inline && c == '{' && Brace(line, i) is int close) { braces.Add((i, close)); continue; }
            if (c == ';')
            {
                stop = i; terminated = true;
                if (!string.IsNullOrWhiteSpace(line[(i + 1)..])) errors.Add(new("WEFT_TRAILING", T("Nothing may follow the closing mark."), new(lineStart + i + 1, line.Length - i - 1)));
                break;
            }
            if (c == '-' && i > offset && char.IsWhiteSpace(line[i - 1])) separators.Add(i);
        }
        if (quote) errors.Add(new("WEFT_STRING", T("The quote is not closed."), new(lineStart + offset, stop - offset)));
        int valueEnd = separators.Count == 0 ? stop : separators[0];
        int valueStart = offset; while (valueStart < valueEnd && char.IsWhiteSpace(line[valueStart])) valueStart++;
        while (valueEnd > valueStart && char.IsWhiteSpace(line[valueEnd - 1])) valueEnd--;
        string value = line[valueStart..valueEnd];
        if (value.StartsWith('"'))
        {
            bool escaped = false; int closingQuote = -1;
            for (int i = 1; i < value.Length; i++)
            {
                if (escaped) { escaped = false; continue; }
                if (value[i] == '\\') { escaped = true; continue; }
                if (value[i] == '"') { closingQuote = i; break; }
            }
            if (closingQuote >= 0 && closingQuote != value.Length - 1)
                errors.Add(new("WEFT_STRING", T("Separate what follows the quote with ' - '."), new(lineStart + valueStart, valueEnd - valueStart)));
        }
        else if (inline ? Enumerable.Range(valueStart, valueEnd - valueStart).Any(k => line[k] == '"' && !braces.Any(b => k > b.Open && k < b.Close))
            : value.Contains('"')) errors.Add(new("WEFT_STRING", T("A value containing quotes must be quoted as a whole."), new(lineStart + valueStart, valueEnd - valueStart)));
        bool quotedValue = value.Length >= 2 && value[0] == '"' && value[^1] == '"';
        if (quotedValue) value = Unescape(value[1..^1]);
        if (value.Length == 0
            && kind is not ("table" or "row" or "cell" or "horizontal" or "vertical")) errors.Add(new("WEFT_REQUIRED", T("The object needs a value."), new(lineStart + valueStart, 0)));
        var attributes = new List<WeftAttribute>();
        for (int n = 0; n < separators.Count; n++)
        {
            int a = separators[n], b = n + 1 < separators.Count ? separators[n + 1] : stop;
            var decoded = WeftRules.Decode(line[(a + 1)..b].Trim(), version);
            var attribute = new WeftAttribute(decoded.Name, decoded.Value, new(lineStart + a, b - a));
            if (version >= 5 && decoded.Name is "as" or "icon" or "deco")
            {
                int v = a + 1; while (v < b && char.IsWhiteSpace(line[v])) v++;
                v += decoded.Name.Length; while (v < b && char.IsWhiteSpace(line[v])) v++;
                int last = b; while (last > v && char.IsWhiteSpace(line[last - 1])) last--;
                string raw = line[v..last];
                bool quoted = raw.Length >= 2 && raw[0] == '"' && raw[^1] == '"';
                if (raw.Contains('"') && !quoted || quoted && HasUnescapedQuote(raw[1..^1]))
                    errors.Add(new("WEFT_STRING", T("The quotes in the attribute value are invalid."), new(lineStart + v, last - v)));
                attribute = attribute with { Value = quoted ? Unescape(raw[1..^1]) : raw, ValueSpan = new(lineStart + v, last - v) };
            }
            attributes.Add(attribute);
        }
        var element = new WeftElement(kind, value, new(lineStart + valueStart, valueEnd - valueStart),
            Array.AsReadOnly(attributes.ToArray()), new(lineStart, line.Length), owner);
        WeftRules.Validate(element, errors, version);
        if (inline && valueEnd > valueStart)
        {
            element = element with { Runs = WeftInline.ParseValue(line, lineStart, valueStart, valueEnd, quotedValue, version, errors) };
            if (element.Runs.Any(r => r.Style.Alignment is not null)) errors.Add(new("WEFT_ALIGN", T("Align cells and captions with an attribute."), element.ValueSpan));
        }
        return element;
    }

    // Matching close of an inline group that has at least one attribute separator; null keeps the brace literal.
    private static int? Brace(string line, int open)
    {
        bool quote = false, separator = false;
        for (int i = open + 1; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '\\') { i++; continue; }
            if (c == '"') { quote = !quote; continue; }
            if (quote) continue;
            if (c == '{') return null;
            if (c == '}') return separator ? i : null;
            if (c == '-' && i > open + 1 && char.IsWhiteSpace(line[i - 1])) separator = true;
        }
        return null;
    }
    private static string Unescape(string text)
    {
        var result = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] is '\\' or '"') i++;
            result.Append(text[i]);
        }
        return result.ToString();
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
