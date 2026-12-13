using Weft;
using static Weft.WeftLocale;

namespace Hyphen;

/// <summary>One transient source and history for every editing surface. No world history or I/O.</summary>
public sealed class HyphenDraft
{
	private sealed record State(string Source, IReadOnlyList<WeftBoundReference> Bindings);
	private readonly List<State> _history = new();
	private int _index;
	public int Version { get; }
	public long Revision { get; private set; }
	public string Source => _history[_index].Source;
	public IReadOnlyList<WeftBoundReference> Bindings => _history[_index].Bindings;
	public bool CanUndo => _index > 0;
	public bool CanRedo => _index + 1 < _history.Count;
	public HyphenDraft(string source, int version, IEnumerable<WeftBoundReference>? bindings = null)
	{
		ArgumentNullException.ThrowIfNull(source); Version = version;
		var refs = (bindings ?? Array.Empty<WeftBoundReference>()).ToArray();
		foreach (var r in refs) CheckSpan(source, r.Span);
		_history.Add(new(source, Array.AsReadOnly(refs)));
	}
	// A reference that is not an edit: it joins the current state and goes with it through Undo.
	public void Bind(WeftBoundReference reference)
	{
		CheckSpan(Source, reference.Span);
		_history[_index] = _history[_index] with { Bindings = Array.AsReadOnly(Bindings.Append(reference).ToArray()) };
	}
	public bool Undo() { if (!CanUndo) return false; _index--; Revision++; return true; }
	public bool Redo() { if (!CanRedo) return false; _index++; Revision++; return true; }
	public void SetText(string next)
	{
		ArgumentNullException.ThrowIfNull(next);
		int start = 0; while (start < Source.Length && start < next.Length && Source[start] == next[start]) start++;
		if (start == Source.Length && start == next.Length) return;
		if (start > 0 && start < Source.Length && char.IsLowSurrogate(Source[start])) start--;
		int oldEnd = Source.Length, newEnd = next.Length;
		while (oldEnd > start && newEnd > start && Source[oldEnd - 1] == next[newEnd - 1]) { oldEnd--; newEnd--; }
		if (oldEnd < Source.Length && oldEnd > start && char.IsLowSurrogate(Source[oldEnd])) { oldEnd++; newEnd++; }
		Replace(new(start, oldEnd - start), next[start..newEnd]);
	}
	public void Replace(WeftSpan span, string value)
	{
		ArgumentNullException.ThrowIfNull(value); CheckSpan(Source, span);
		if (Source.Substring(span.Start, span.Length) == value) return;
		string next = Source[..span.Start] + value + Source[(span.Start + span.Length)..];
		if (next.Length > WeftParser.MaximumCharacters) throw new ArgumentException(T("The text is too long."));
		int delta = value.Length - span.Length;
		var refs = new List<WeftBoundReference>();
		foreach (var r in Bindings)
		{
			if (r.Span.Start + r.Span.Length <= span.Start) refs.Add(r);
			else if (r.Span.Start >= span.Start + span.Length) refs.Add(r with { Span = r.Span with { Start = r.Span.Start + delta } });
			// An edit inside a reference invalidates it. Never guess identity by name.
		}
		_history.RemoveRange(_index + 1, _history.Count - _index - 1);
		_history.Add(new(next, Array.AsReadOnly(refs.ToArray()))); _index++;
		while (_history.Count > 128 || _history.Count > 1 && _history.Sum(s => (long)s.Source.Length) > 8_000_000)
		{ _history.RemoveAt(0); _index--; }
		Revision++;
	}
	private static void CheckSpan(string source, WeftSpan span)
	{
		if (span.Start < 0 || span.Length < 0 || span.Start > source.Length - span.Length) throw new ArgumentOutOfRangeException(nameof(span));
		foreach (int p in new[] { span.Start, span.Start + span.Length })
			if (p > 0 && p < source.Length && char.IsHighSurrogate(source[p - 1]) && char.IsLowSurrogate(source[p]))
				throw new ArgumentException("Cannot split inside a character.");
	}
}
