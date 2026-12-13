using Weft;
using static Weft.WeftLocale;

namespace Hyphen;

/// <summary>One transient source and history for every editing surface. No world history or I/O.</summary>
public sealed class HyphenDraft
{
	private sealed record State(string Source, IReadOnlyList<WeftBoundReference> Bindings, int EditStart, int EditEnd);
	private readonly List<State> _history = new();
	private int _index;
	private int _lastEditAt = -1, _lastEditKind; // 1 = insert, -1 = delete
	private bool _lastWasSpace;
	public int Version { get; }
	public long Revision { get; private set; }
	public string Source => _history[_index].Source;
	public IReadOnlyList<WeftBoundReference> Bindings => _history[_index].Bindings;
	public int? Caret { get; private set; }
	public bool CanUndo => _index > 0;
	public bool CanRedo => _index + 1 < _history.Count;
	public HyphenDraft(string source, int version, IEnumerable<WeftBoundReference>? bindings = null)
	{
		ArgumentNullException.ThrowIfNull(source); Version = version;
		var refs = (bindings ?? Array.Empty<WeftBoundReference>()).ToArray();
		foreach (var r in refs) CheckSpan(source, r.Span);
		_history.Add(new(source, Array.AsReadOnly(refs), 0, 0));
	}
	// A reference that is not an edit: it joins the current state and goes with it through Undo.
	public void Bind(WeftBoundReference reference)
	{
		CheckSpan(Source, reference.Span);
		_history[_index] = _history[_index] with { Bindings = Array.AsReadOnly(Bindings.Append(reference).ToArray()) };
	}
	public void ClearHistory()
	{
		var current = _history[_index] with { EditStart = 0, EditEnd = 0 };
		_history.Clear(); _history.Add(current); _index = 0; _lastEditAt = -1; _lastEditKind = 0; _lastWasSpace = false; Caret = null;
	}
	public bool Undo()
	{
		if (!CanUndo) return false;
		int target = _history[_index].EditStart;
		_index--; _lastEditAt = -1; _lastEditKind = 0; _lastWasSpace = false;
		Caret = Math.Clamp(target, 0, Source.Length);
		Revision++; return true;
	}
	public bool Redo()
	{
		if (!CanRedo) return false;
		_index++; _lastEditAt = -1; _lastEditKind = 0; _lastWasSpace = false;
		Caret = Math.Clamp(_history[_index].EditEnd, 0, Source.Length);
		Revision++; return true;
	}
	public void SetText(string next, bool coalesce = false)
	{
		ArgumentNullException.ThrowIfNull(next);
		int start = 0; while (start < Source.Length && start < next.Length && Source[start] == next[start]) start++;
		if (start == Source.Length && start == next.Length) return;
		if (start > 0 && start < Source.Length && char.IsLowSurrogate(Source[start])) start--;
		int oldEnd = Source.Length, newEnd = next.Length;
		while (oldEnd > start && newEnd > start && Source[oldEnd - 1] == next[newEnd - 1]) { oldEnd--; newEnd--; }
		if (oldEnd < Source.Length && oldEnd > start && char.IsLowSurrogate(Source[oldEnd])) { oldEnd++; newEnd++; }
		Replace(new(start, oldEnd - start), next[start..newEnd], coalesce);
	}
	public void Replace(WeftSpan span, string value, bool coalesce = false)
	{
		ArgumentNullException.ThrowIfNull(value); CheckSpan(Source, span);
		if (Source.Substring(span.Start, span.Length) == value) return;
		string next = Source[..span.Start] + value + Source[(span.Start + span.Length)..];
		if (next.Length > WeftParser.MaximumCharacters) throw new ArgumentException(T("The text is too long."));
		int delta = value.Length - span.Length;
		var refs = new List<WeftBoundReference>();
		bool droppedBinding = false;
		foreach (var r in Bindings)
		{
			if (r.Span.Start + r.Span.Length <= span.Start) refs.Add(r);
			else if (r.Span.Start >= span.Start + span.Length) refs.Add(r with { Span = r.Span with { Start = r.Span.Start + delta } });
			// An edit inside a reference invalidates it. Never guess identity by name.
			else droppedBinding = true;
		}
		bool singleInsert = span.Length == 0 && value.Length is 1 or 2 && !value.Contains('\n') && (value.Length == 1 || char.IsSurrogatePair(value, 0));
		bool singleDelete = value.Length == 0 && span.Length is 1 or 2 && !Source.AsSpan(span.Start, span.Length).Contains('\n')
			&& (span.Length == 1 || char.IsSurrogatePair(Source, span.Start));
		int kind = singleInsert ? 1 : singleDelete ? -1 : 0;
		bool space = singleInsert && char.IsWhiteSpace(value[0]);
		bool canMerge = coalesce && !droppedBinding && _index > 0 && _index == _history.Count - 1 && kind != 0 && kind == _lastEditKind
			&& (kind == 1 ? span.Start == _lastEditAt && (!_lastWasSpace || space) : span.Start + span.Length == _lastEditAt || span.Start == _lastEditAt);
		_history.RemoveRange(_index + 1, _history.Count - _index - 1);
		int editEnd = span.Start + value.Length;
		if (canMerge) _history[_index] = new(next, Array.AsReadOnly(refs.ToArray()), Math.Min(_history[_index].EditStart, span.Start), editEnd);
		else { _history.Add(new(next, Array.AsReadOnly(refs.ToArray()), span.Start, editEnd)); _index++; }
		Caret = editEnd;
		_lastEditKind = kind;
		_lastEditAt = kind == 1 ? editEnd : kind == -1 ? span.Start : -1;
		_lastWasSpace = space;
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
