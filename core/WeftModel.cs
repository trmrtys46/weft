namespace Weft;

// UTF-16 offsets into the unchanged input, suitable for C# editor selections.
public readonly record struct WeftSpan(int Start, int Length);
public sealed record WeftDiagnostic(string Code, string Message, WeftSpan Span);
public sealed record WeftAttribute(string Name, string Value, WeftSpan Span)
{
    public WeftSpan? ValueSpan { get; init; }
}
public abstract record WeftBlock(WeftSpan Span);
public sealed record WeftText(string Text, WeftSpan Source) : WeftBlock(Source);
public sealed record WeftLink(WeftElement Element, WeftSpan Source) : WeftBlock(Source);
public sealed record WeftElement(string Kind, string Value, WeftSpan ValueSpan,
    IReadOnlyList<WeftAttribute> Attributes, WeftSpan Span, int? OwnerIndex)
{
    // Grammar 7 cell and caption text pieces. Null keeps the older single-style Value.
    public IReadOnlyList<WeftRun>? Runs { get; init; }
}
public enum WeftDirection { Vertical, Horizontal }
public sealed record WeftGroup(IReadOnlyList<WeftElement> Elements, WeftDirection Direction,
    bool Terminated, WeftSpan Source) : WeftBlock(Source)
{
    public IReadOnlyList<WeftAttribute> Attributes { get; init; } = Array.Empty<WeftAttribute>();
}
public sealed record WeftResult(string Source, int Version, IReadOnlyList<WeftBlock> Blocks,
    IReadOnlyList<WeftDiagnostic> Diagnostics)
{
    public bool IsValid => Diagnostics.Count == 0;
}

// The caller owns stable bindings and name resolution. The grammar never resolves by display name,
// opens files, or depends on countries, world sessions, Godot, or storage schemas.
public sealed record WeftReference(string Domain, string StableId, string DisplayName);
public interface IWeftReferenceResolver
{
    WeftReference? Resolve(WeftSpan sourceSpan);
}
public sealed record WeftBoundReference(WeftSpan Span, WeftReference? Target);
public static class WeftReferences
{
    public static IReadOnlyList<WeftBoundReference> Bind(WeftResult result, IWeftReferenceResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(result); ArgumentNullException.ThrowIfNull(resolver);
        static IEnumerable<WeftElement> Elements(WeftBlock block) => block switch
        {
            WeftGroup group => group.Elements,
            WeftLink link => new[] { link.Element },
            WeftTable table => table.Cells.SelectMany(c => new[] { c.Content }.Concat(c.Body.SelectMany(Elements))),
            _ => Array.Empty<WeftElement>()
        };
        static IEnumerable<WeftRun> Runs(WeftBlock block) => block switch
        {
            WeftParagraph paragraph => paragraph.Runs,
            WeftTable table => table.Cells.SelectMany(c => c.Body.SelectMany(Runs)),
            _ => Array.Empty<WeftRun>()
        };
        static IEnumerable<WeftSpan> Links(IEnumerable<WeftRun> runs) => runs.SelectMany(r => r.Note is { } note ? note.Runs : [r]).Where(r => r.Link is not null).Select(r => r.Link!.Value);
        var spans = result.Blocks.SelectMany(Elements).SelectMany(e =>
            (e.Kind is "photo" or "link" ? new[] { e.ValueSpan } : Array.Empty<WeftSpan>())
            .Concat(e.Attributes.Where(a => a.Name is "icon" or "deco").Select(a => a.ValueSpan ?? a.Span))
            .Concat(Links(e.Runs ?? Array.Empty<WeftRun>())))
            .Concat(Links(result.Blocks.SelectMany(Runs)));
        return Array.AsReadOnly(spans.OrderBy(s => s.Start).Select(s => new WeftBoundReference(s, resolver.Resolve(s))).ToArray());
    }
}
