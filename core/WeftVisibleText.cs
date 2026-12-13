using System.Text;

namespace Weft;

public sealed record WeftVisible(string Text, IReadOnlyList<string> Links);

/// <summary>What a reader sees of a document: its words without the marks, one line of text per written line, and the names of
/// its links as the host binds them. Derived from the parse, never stored.</summary>
public static class WeftVisibleText
{
    public static WeftVisible Of(WeftResult document, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        var text = new StringBuilder(); var links = new List<string>(); var notes = new List<WeftNote>();
        void Runs(IEnumerable<WeftRun> runs)
        {
            foreach (var run in runs)
            {
                text.Append(run.Text); if (run.Link is not null) links.Add(run.Text);
                if (run.Note is { } note) notes.Add(note);
            }
            text.Append('\n');
        }
        void Element(WeftElement element)
        {
            if (element.Kind == "photo") return;
            if (element.Kind == "link") links.Add(element.Value);
            if (element.Runs is { } runs) Runs(runs);
            else text.Append(element.Attributes.FirstOrDefault(a => a.Name == "as")?.Value ?? element.Value).Append('\n');
        }
        void Block(WeftBlock block)
        {
            cancel.ThrowIfCancellationRequested();
            switch (block)
            {
                case WeftText plain: text.Append(plain.Text.TrimEnd('\r', '\n')).Append('\n'); break;
                case WeftParagraph paragraph: foreach (var line in paragraph.Lines) Runs(line.Runs); break;
                case WeftLink link: Element(link.Element); break;
                case WeftGroup group: foreach (var element in group.Elements) Element(element); break;
                case WeftTable table:
                    foreach (var cell in table.Cells) { Element(cell.Content); foreach (var inner in cell.Body) Block(inner); }
                    break;
            }
        }
        foreach (var block in document.Blocks) Block(block);
        // Footnotes read at the end, where they are listed.
        foreach (var note in notes.ToArray()) Runs(note.Runs);
        return new(text.ToString(), links.AsReadOnly());
    }
}
