namespace Weft;

// A heading of the document with its place in the outline. Number is "3.1" and never written in the source, so moving a section
// renumbers everything. Depth is the place in the nesting, not the count of #: a ### right under a # is its first child.
public sealed record WeftHeading(int Level, int Depth, string Number, string Text, WeftSpan Source, int BlockIndex);

/// <summary>Grammar 9: the numbered outline of a document's top-level headings. Derived, never stored.</summary>
public static class WeftOutline
{
    public const int MinimumVersion = 9;
    public static IReadOnlyList<WeftHeading> Of(WeftResult document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var headings = new List<WeftHeading>(); if (document.Version < MinimumVersion) return headings.AsReadOnly();
        var open = new List<(int Level, int Count)>();
        for (int index = 0; index < document.Blocks.Count; index++)
        {
            if (document.Blocks[index] is not WeftParagraph { Kind: WeftParagraphKind.Heading } heading) continue;
            int level = heading.Lines[0].Level, count = 1;
            // A shallower heading after deeper ones continues them, so 1, 1.1 (###), 1.2 (##).
            while (open.Count > 0 && open[^1].Level > level) { count = open[^1].Count + 1; open.RemoveAt(open.Count - 1); }
            if (open.Count > 0 && open[^1].Level == level) open[^1] = (level, open[^1].Count + 1); else open.Add((level, count));
            headings.Add(new(level, open.Count, string.Join('.', open.Select(o => o.Count)), string.Concat(heading.Runs.Select(r => r.Text)), heading.Span, index));
        }
        return headings.AsReadOnly();
    }
    // The block after a heading's section: the next heading that is not below it, or the document's end.
    public static int SectionEnd(IReadOnlyList<WeftHeading> outline, int heading, int blocks)
    {
        for (int i = heading + 1; i < outline.Count; i++) if (outline[i].Depth <= outline[heading].Depth) return outline[i].BlockIndex;
        return blocks;
    }
}
