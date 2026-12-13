using System.Text;

namespace Weft;

// Writes Weft source from values a program holds: whatever a value contains shows as those very characters and never
// reads as Weft syntax. No Godot, no world data.
public sealed class WeftWriter
{
    // A longer line is cut, so one long text never hits the parser's line limit once escaped.
    private const int MaximumPiece = 4096;
    private readonly StringBuilder _source = new();
    public override string ToString() => _source.ToString();

    // Every ASCII punctuation mark escaped: plain marks stay plain, a line's start never reads as a command.
    public static string Inline(string text)
    {
        var result = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            if (c < 128 && char.IsPunctuation(c) || c < 128 && char.IsSymbol(c)) result.Append('\\');
            result.Append(c);
        }
        return result.ToString();
    }
    // A quoted element value of `text`, shown as written.
    public static string Quoted(string text) => '"' + Inline(text).Replace("\\", "\\\\").Replace("\"", "\\\"") + '"';
    private static string Literal(string text) => '"' + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + '"';
    // An element value as a person would write it, quoted only when it must be.
    public static string Value(string text) => text.AsSpan().IndexOfAny("\";-\\") >= 0 ? Literal(text) : text;
    private static IEnumerable<string> Lines(string text)
    {
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (raw.Length == 0) yield return raw;
            for (var start = 0; start < raw.Length; start += MaximumPiece) yield return raw.Substring(start, Math.Min(MaximumPiece, raw.Length - start));
        }
    }
    private static string Settings(string attributes) => attributes.Length == 0 ? "" : " - " + attributes;

    public WeftWriter Table(string attributes = "") { _source.Append("table)").Append(Settings(attributes)).Append('\n'); return this; }
    public WeftWriter Row(bool folding = false) { _source.Append(folding ? "(row) - fld\n" : "(row)\n"); return this; }
    // A cell of `text`; several lines go into the cell's body.
    public WeftWriter Cell(string text, string attributes = "")
    {
        var lines = Lines(text).ToArray();
        _source.Append("(cell)");
        if (lines.Length == 1 && text.Length > 0) _source.Append(' ').Append(Quoted(lines[0]));
        _source.Append(Settings(attributes)).Append('\n');
        if (lines.Length > 1) foreach (var line in lines) Body(line);
        return this;
    }
    // A plain line, or a styled one with {text - attributes}, inside the cell above.
    public WeftWriter Body(string text, string attributes = "")
    {
        // A quoted {text} is literal already.
        _source.Append("  ").Append(attributes.Length == 0 || text.Length == 0 ? Inline(text) : "{" + Literal(text) + " - " + attributes + "}").Append('\n');
        return this;
    }
    // Adjacent literal segments form one line, with independent styles (e.g. a coloured date and plain description).
    public WeftWriter BodyParts(params (string Text, string Attributes)[] parts)
    {
        _source.Append("  ");
        foreach (var (text, attributes) in parts)
            _source.Append(attributes.Length == 0 || text.Length == 0 ? Inline(text) : "{" + Literal(text) + " - " + attributes + "}");
        _source.Append('\n'); return this;
    }
    public WeftWriter BodyLink(string target, string label, string attributes = "") { _source.Append("  "); return Link(target, label, attributes); }
    public WeftWriter BodyPhoto(string name, string attributes = "") { _source.Append("  ").Append("photo) ").Append(Literal(name)).Append(Settings(attributes)).Append(";\n"); return this; }
    public WeftWriter Link(string target, string label, string attributes = "")
    { _source.Append("link) ").Append(Literal(target)).Append(" - as ").Append(Literal(label)).Append(Settings(attributes)).Append(";\n"); return this; }
    public WeftWriter End() { _source.Append(";\n"); return this; }
    // Text already in Weft, as a person wrote it.
    public WeftWriter Raw(string source) { _source.Append(source); if (source.Length > 0 && source[^1] != '\n') _source.Append('\n'); return this; }
    // Lines of plain text between tables.
    public WeftWriter Text(string text)
    {
        foreach (var line in Lines(text)) _source.Append(Inline(line)).Append('\n');
        return this;
    }
}
