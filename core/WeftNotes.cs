namespace Weft;

// Inner is the written text between [* and ].
public sealed record WeftNote(IReadOnlyList<WeftRun> Runs, WeftSpan Inner)
{
    internal WeftNote Remap(Func<WeftSpan, WeftSpan> map) => new(Array.AsReadOnly(Runs.Select(r => r.Remap(map)).ToArray()), map(Inner));
}
// A footnote where its mark stands. Number is never written in the source, so moving text renumbers everything.
public sealed record WeftNoteMark(int Number, WeftNote Note, WeftSpan Source);

/// <summary>Grammar 10: the footnotes of a text, numbered in reading order from `first`. Derived, never stored.</summary>
public static class WeftNotes
{
    public const int MinimumVersion = 10;
    private static IEnumerable<WeftRun> Runs(WeftBlock block) => block switch
    {
        WeftParagraph paragraph => paragraph.Runs,
        WeftGroup group => group.Elements.SelectMany(e => e.Runs ?? []),
        WeftTable table => table.Cells.SelectMany(c => (c.Content.Runs ?? []).Concat(c.Body.SelectMany(Runs))),
        _ => []
    };
    public static IReadOnlyList<WeftNoteMark> Of(WeftResult document, int first = 1)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Version < MinimumVersion) return [];
        var marks = document.Blocks.SelectMany(Runs).Where(r => r.Note is not null).OrderBy(r => r.Source.Start).ToArray();
        return Array.AsReadOnly(marks.Select((run, index) => new WeftNoteMark(first + index, run.Note!, run.Source)).ToArray());
    }
}
