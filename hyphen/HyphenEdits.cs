using Weft;
using static Weft.WeftLocale;

namespace Hyphen;

public sealed record HyphenTarget(WeftSpan Span, string Text, WeftElement? Element, bool Plain, bool Nested);

public static class HyphenEdits
{
    public static IReadOnlyList<HyphenTarget> Targets(WeftResult document)
    {
        var targets = new List<HyphenTarget>();
        void Element(WeftElement e)
        {
            if (e.Kind == "link")
            {
                var alias = e.Attributes.FirstOrDefault(a => a.Name == "as");
                targets.Add(new(e.Span, alias?.Value ?? e.Value, e, false, false));
            }
            else targets.Add(new(e.Kind == "cell" ? e.ValueSpan : e.Span, e.Value, e, false, false));
        }
        void Block(WeftBlock b, bool nested)
        {
            if (b is WeftText t) targets.Add(new(t.Span, t.Text.TrimEnd('\r', '\n'), null, true, nested));
            else if (b is WeftParagraph { Kind: not WeftParagraphKind.Blank } p)
            {
                // The whole paragraph is edited as written, marks included, without the cell body indentation.
                string raw = document.Source.Substring(p.Span.Start, p.Span.Length).Replace("\r\n", "\n");
                targets.Add(new(p.Span, (nested ? raw.Replace("\n  ", "\n") : raw).TrimEnd('\n'), null, true, nested));
            }
            else if (b is WeftLink link) Element(link.Element);
            else if (b is WeftGroup g) { foreach (var e in g.Elements.Where(e => e.Kind == "caption")) Element(e); }
            else if (b is WeftTable table) foreach (var cell in table.Cells)
                { Element(cell.Content); foreach (var child in cell.Body) Block(child, true); }
        }
        if (document.IsValid) foreach (var b in document.Blocks) Block(b, false);
        return targets.AsReadOnly();
    }
    // The styled element under a source offset: what the object tools act on while editing the source.
    public static HyphenTarget? TargetAt(WeftResult document, int offset) => Targets(document).FirstOrDefault(t => t.Element is { } e
        && offset >= e.Span.Start
        && offset <= e.Span.Start + e.Span.Length);
    public static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    public static void Text(HyphenDraft draft, long revision, HyphenTarget target, string text)
    {
        if (revision != draft.Revision) throw new InvalidOperationException(T("The text has changed. Select again."));
        if (text.Contains('\r') || (!target.Plain && text.Contains('\n'))) throw new ArgumentException(T("Enter this object's text on one line. Add paragraphs in the source view."));
        WeftSpan span; string replacement;
        if (target.Element is { Kind: "link" } link)
        {
            var alias = link.Attributes.FirstOrDefault(a => a.Name == "as");
            if (alias?.ValueSpan is { } a) { span = a; replacement = Quote(text); }
            else { span = End(draft.Source, link); replacement = " - as " + Quote(text); }
        }
        else if (target.Element is { } element) { span = element.ValueSpan; replacement = Quote(text); }
        else
        {
            span = target.Span;
            var parsed = WeftParser.Parse(text, draft.Version);
            if (!parsed.IsValid || parsed.Blocks.Any(b => b is not (WeftText or WeftParagraph))) throw new ArgumentException(T("Add grammar objects in the source view."));
            string old = draft.Source.Substring(span.Start, span.Length);
            string newline = old.EndsWith("\r\n") ? "\r\n" : old.EndsWith('\n') ? "\n" : "";
            string eol = old.Contains("\r\n", StringComparison.Ordinal) || newline == "\r\n" ? "\r\n" : "\n";
            replacement = text.Replace("\n", eol + (target.Nested ? "  " : ""));
            replacement += newline;
        }
        ValidateAndReplace(draft, span, replacement);
    }
    public static void Style(HyphenDraft draft, long revision, HyphenTarget target, string attribute)
    {
        if (revision != draft.Revision) throw new InvalidOperationException(T("Select again."));
        var e = target.Element ?? throw new ArgumentException(T("Styling plain body text is not supported yet."));
        string trimmed = attribute.Trim();
        int space = trimmed.IndexOfAny([' ', '\t']);
        string name = trimmed.StartsWith('#') ? "color"
            : trimmed.EndsWith("px", StringComparison.Ordinal) && space < 0 ? "size"
            : space < 0 ? trimmed : trimmed[..space];
        var old = e.Attributes.FirstOrDefault(a => a.Name == name
            || (name is "cnt" or "lft" or "rgt" && a.Name is "cnt" or "lft" or "rgt")
            || (name is "top" or "mid" or "bot" && a.Name is "top" or "mid" or "bot"));
        if (old is not null)
        {
            int end = old.Span.Start + old.Span.Length;
            while (end > old.Span.Start && char.IsWhiteSpace(draft.Source[end - 1])) end--;
            if (trimmed is "b" or "i" or "u" && old.Name == trimmed)
            {
                int removeStart = old.Span.Start > 0 && char.IsWhiteSpace(draft.Source[old.Span.Start - 1]) ? old.Span.Start - 1 : old.Span.Start;
                ValidateAndReplace(draft, new(removeStart, end - removeStart), "");
            }
            else ValidateAndReplace(draft, new(old.Span.Start, end - old.Span.Start), "- " + trimmed);
        }
        else ValidateAndReplace(draft, End(draft.Source, e), " - " + trimmed);
    }
    private static WeftSpan End(string source, WeftElement e)
    {
        int end = e.Span.Start + e.Span.Length;
        while (end > e.Span.Start && char.IsWhiteSpace(source[end - 1])) end--;
        if (end > e.Span.Start && source[end - 1] == ';') end--;
        return new(end, 0);
    }
    private static void ValidateAndReplace(HyphenDraft draft, WeftSpan span, string value)
    {
        string candidate = draft.Source[..span.Start] + value + draft.Source[(span.Start + span.Length)..];
        var parsed = WeftParser.Parse(candidate, draft.Version);
        if (!parsed.IsValid) throw new ArgumentException(parsed.Diagnostics[0].Message);
        draft.Replace(span, value);
    }
}
