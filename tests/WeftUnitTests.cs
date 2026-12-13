using System.Text;
using Hyphen;

namespace Weft.Tests;

// Dependency-free unit tests for core (layout, files, upgrade, writer, references) and hyphen (draft, edits, format, tables, outline).
public static class WeftUnitTests
{
    private static readonly (string Name, Action Test)[] Cases =
    [
        ("decoration accepts grammar 10 cell alignment", DecorationGrammar10),
        ("decoration validates explicit older version", DecorationOlderVersion),
        ("decoration corner positions and sizing", DecorationPositions),
        ("upgrade v9 to v10 escapes footnotes", UpgradeV9ToV10),
        ("upgrade v8 to v10 escapes deep headings and footnotes", UpgradeV8ToV10),
        ("upgrade v6 to v10 preserves plain text, fences and escapes marks", UpgradeV6ToV10),
        ("upgrade rejects unsupported grammar version", UpgradeInvalidVersion),
        ("weft file zip and text round-trip and validation", FileRoundTripAndErrors),
        ("weft writer produces valid escaped source", WriterRoundTrip),
        ("photo and group layout geometry", PhotoAndGroupLayout),
        ("photo padding detection and height-only centering", PhotoPaddingAndCentering),
        ("table and cell layout with folds and spans", TableAndCellLayout),
        ("outline numbering, footnotes and reference binding", OutlineNotesAndReferences),
        ("hyphen draft undo, coalescing, caret, bindings and surrogates", DraftHistoryAndCoalescing),
        ("hyphen edits replaces bg color and toggles styles cleanly", EditsStyleBgAndToggle),
        ("hyphen edits updates cell, link and nested paragraph text", EditsTextTargets),
        ("hyphen format style handles end-of-line, quotes and compact separators", FormatStyleEdgeCases),
        ("hyphen format align toggles selection accurately", FormatAlignSelection),
        ("hyphen format mark, line, link, note and block", FormatTools),
        ("hyphen table edits structure, fold, merge and cell alignment", TableEditsWorkflow),
        ("hyphen outline objects, error lines and tokens", OutlineAndTokens),
    ];

    public static IReadOnlyList<string> Run(string? repoRoot = null)
    {
        var failures = new List<string>();
        foreach (var (name, test) in Cases)
        {
            try { test(); }
            catch (Exception error) { failures.Add($"{name}: {error.GetType().Name}: {error.Message}"); }
        }
        if (repoRoot is not null)
        {
            try { LocaleKeysValid(repoRoot); }
            catch (Exception error) { failures.Add($"locale catalog keys valid: {error.GetType().Name}: {error.Message}"); }
        }
        return failures;
    }

    public static int Count => Cases.Length + 1;

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void AssertEqual<T>(T expected, T actual, string message = "")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{(message.Length > 0 ? message + ": " : "")}expected <{expected}>, got <{actual}>");
    }

    private static void AssertThrows<TException>(Action action, string message) where TException : Exception
    {
        try { action(); }
        catch (TException) { return; }
        catch (Exception other) { throw new InvalidOperationException($"{message}: expected {typeof(TException).Name}, got {other.GetType().Name}: {other.Message}"); }
        throw new InvalidOperationException($"{message}: expected {typeof(TException).Name}, but no exception was thrown");
    }

    private static void DecorationGrammar10()
    {
        const string source = "table) - cols 1\n(row)\n(cell) \"Arden\" - cnt - mid - deco \"Crown\" - deco-pos br - deco-wid 25%\n;";
        var doc = WeftParser.Parse(source);
        Assert(doc.IsValid, "table with deco + mid must be valid");
        var cell = ((WeftTable)doc.Blocks[0]).Cells[0].Content;
        var rect = WeftDecoration.Calculate(cell, 200, 100, new(100, 50));
        AssertEqual(50d, rect.Width, "25% of 200");
        AssertEqual(25d, rect.Height, "aspect ratio preserved");
        AssertEqual(150d, rect.X, "bottom-right X");
        AssertEqual(75d, rect.Y, "bottom-right Y");
    }

    private static void DecorationOlderVersion()
    {
        const string source = "table) - cols 1\n(row)\n(cell) \"Arden\" - mid - deco \"Crown\"\n;";
        var cell = ((WeftTable)WeftParser.Parse(source).Blocks[0]).Cells[0].Content;
        AssertThrows<ArgumentException>(() => WeftDecoration.Calculate(cell, 200, 100, new(100, 50), version: 5), "mid is invalid at grammar 5");
        AssertThrows<ArgumentOutOfRangeException>(() => WeftDecoration.Calculate(cell, 200, 100, new(100, 50), version: 4), "deco did not exist at grammar 4");
    }

    private static void DecorationPositions()
    {
        const string source = "table) - cols 1\n(row)\n(cell) \"A\" - deco \"X\" - deco-pos tl - deco-wid 40px\n;";
        var cell = ((WeftTable)WeftParser.Parse(source).Blocks[0]).Cells[0].Content;
        var rect = WeftDecoration.Calculate(cell, 200, 100, new(80, 40));
        AssertEqual(0d, rect.X); AssertEqual(0d, rect.Y);
        AssertEqual(40d, rect.Width); AssertEqual(20d, rect.Height);
    }

    private static void UpgradeV9ToV10()
    {
        const string source = "Text with [* literal] and [* second].\nphoto) P - des\n(\"Caption [* here]\";\n";
        string upgraded = WeftUpgrade.ToCurrent(source, 9);
        var before = WeftParser.Parse(source, 9);
        var after = WeftParser.Parse(upgraded);
        Assert(after.IsValid, "upgraded v9 doc must be valid");
        AssertEqual(0, WeftNotes.Of(after).Count, "no footnotes introduced");
        AssertEqual(WeftVisibleText.Of(before).Text, WeftVisibleText.Of(after).Text, "visible text preserved");
        AssertEqual(source, WeftUpgrade.ToCurrent(source, WeftParser.CurrentVersion), "current version is a no-op");
    }

    private static void UpgradeV8ToV10()
    {
        const string source = "# Heading\n#### Not a heading in v8\nPlain [* note].\n";
        string upgraded = WeftUpgrade.ToCurrent(source, 8);
        var before = WeftParser.Parse(source, 8);
        var after = WeftParser.Parse(upgraded);
        Assert(after.IsValid, "upgraded v8 doc must be valid");
        AssertEqual(1, WeftOutline.Of(after).Count, "deep heading stayed plain text");
        AssertEqual(0, WeftNotes.Of(after).Count, "note stayed literal");
        AssertEqual(WeftVisibleText.Of(before).Text, WeftVisibleText.Of(after).Text);
    }

    private static void UpgradeV6ToV10()
    {
        const string source = "Ordinary sentence, kept clean.\n# Literal hash\n**not bold** and [[not link]]\n```\n# inside fence\n```\ntable) - cols 1\n(row)\n(cell) \"**cell literal**\"\n  - not a list\n;\n";
        string upgraded = WeftUpgrade.ToCurrent(source, 6);
        var before = WeftParser.Parse(source, 6);
        var after = WeftParser.Parse(upgraded);
        Assert(after.IsValid, "upgraded v6 doc must be valid");
        Assert(upgraded.StartsWith("Ordinary sentence, kept clean.\n", StringComparison.Ordinal), "plain sentence stays unescaped");
        Assert(upgraded.Contains("```\n# inside fence\n```", StringComparison.Ordinal), "code fence untouched");
        AssertEqual(WeftVisibleText.Of(before).Text, WeftVisibleText.Of(after).Text);
    }

    private static void UpgradeInvalidVersion()
    {
        AssertThrows<ArgumentOutOfRangeException>(() => WeftUpgrade.ToCurrent("(photo) a", 0), "version 0");
        AssertThrows<ArgumentOutOfRangeException>(() => WeftUpgrade.ToCurrent("(photo) a", 99), "version 99");
    }

    private static void FileRoundTripAndErrors()
    {
        const string source = "# Ünïcödé 🌊\r\nBody[* ñote] text.\r\n";
        byte[] zip = WeftFile.Encode(source, 10);
        var decoded = WeftFile.Decode(zip);
        AssertEqual(source, decoded.Source);
        AssertEqual(10, decoded.Version);
        Assert(decoded.HadVersion, "zip must record version");

        byte[] bomText = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes("weft 9\nhello")];
        var plain = WeftFile.Decode(bomText);
        AssertEqual("hello", plain.Source);
        AssertEqual(9, plain.Version);
        Assert(plain.HadVersion, "header pinned version");

        var unversioned = WeftFile.DecodeText("plain text");
        AssertEqual(WeftParser.CurrentVersion, unversioned.Version);
        Assert(!unversioned.HadVersion, "no version header");

        AssertThrows<FormatException>(() => WeftFile.DecodeText("weft 999\nhi"), "future grammar rejected");
        AssertThrows<FormatException>(() => WeftFile.Decode([0xff, 0xfe, 0xfd]), "invalid UTF-8 rejected");
        AssertThrows<FormatException>(() => WeftFile.Decode("PK\u0003\u0004broken"u8), "damaged zip rejected");
    }

    private static void WriterRoundTrip()
    {
        var writer = new WeftWriter()
            .Text("Line with **marks** and [[links]] and \"quotes\"\ntable) not a table")
            .Table("cols 2 - pad 8px")
            .Row()
            .Cell("Key - 1", "b")
            .Cell("First\nSecond - line")
            .Row(folding: true)
            .Cell("")
            .BodyParts(("1871", "#287FC2"), (" — founded", ""))
            .BodyLink("Arden", "Kingdom of Arden")
            .Cell("")
            .BodyPhoto("Flag", "hei 80px")
            .End();
        var doc = WeftParser.Parse(writer.ToString());
        Assert(doc.IsValid, "writer output must parse cleanly: " + string.Join("; ", doc.Diagnostics.Select(d => d.Code)));
        var visible = WeftVisibleText.Of(doc);
        Assert(visible.Text.Contains("Line with **marks** and [[links]] and \"quotes\"", StringComparison.Ordinal), "punctuation preserved");
        Assert(visible.Text.Contains("table) not a table", StringComparison.Ordinal), "command-like text preserved");
        Assert(visible.Links.Contains("Arden"), "body link recorded");
    }

    private static void PhotoAndGroupLayout()
    {
        const string source = "photo) A - wid 50% - hei 100px - pad 10px - fit contain - lft\n(photo) B - hei 100px - fit cover\n(h - cols 2 - gap 20px - widths 1,3;\n";
        var doc = WeftParser.Parse(source);
        Assert(doc.IsValid, "photo group valid");
        var layout = WeftGroupLayout.Calculate(doc, 0, 420, _ => new(200, 100), (_, _) => 0);
        AssertEqual(2, layout.Cells.Count);
        AssertEqual(100d, layout.Cells[0].Bounds.Width, "col 0 share 1/4 of 400");
        AssertEqual(300d, layout.Cells[1].Bounds.Width, "col 1 share 3/4 of 400");
        AssertEqual(120d, layout.Cells[1].Bounds.X, "col 1 offset includes gap");
        AssertEqual(50d, layout.Cells[0].Photo.Frame.Width, "50% of 100");
        AssertEqual(0d, layout.Cells[0].Photo.Frame.X, "lft aligned");
    }

    private static void PhotoPaddingAndCentering()
    {
        const string source = "photo) Flag - hei 100px - frm #CCCCCC\n(photo) Zero - hei 100px - pad 0px - frm #CCCCCC\n(photo) Framed - hei 100px - pad 8px - frm #CCCCCC\n(w;\n";
        var doc = WeftParser.Parse(source);
        Assert(doc.IsValid, "photo group valid");
        var group = (WeftGroup)doc.Blocks[0];
        Assert(!WeftPhotoLayout.HasPadding(group.Elements[0]), "no pad attribute");
        Assert(!WeftPhotoLayout.HasPadding(group.Elements[1]), "pad 0px is not positive padding");
        Assert(WeftPhotoLayout.HasPadding(group.Elements[2]), "pad 8px is positive padding");

        // Height-only 3:2 flag in a 400px column keeps Destination centered (125..275).
        var placed = WeftPhotoLayout.Calculate(doc, 0, 0, 400, 150, 100);
        AssertEqual(150d, placed.Destination.Width, "drawn flag width");
        AssertEqual(100d, placed.Destination.Height, "drawn flag height");
        AssertEqual(125d, placed.Destination.X, "drawn flag centered horizontally");
        AssertEqual(0d, placed.Destination.Y, "drawn flag flush vertically");
    }

    private static void TableAndCellLayout()
    {
        const string source = "table) - cols 2 - widths 100px,1 - pad 12px\n(row)\n(cell) \"H\" - colspan 2 - mid\n(row) - fld\n(cell) \"A\" - bot\n(cell) \"B\"\n  Body line\n;\n";
        var doc = WeftParser.Parse(source);
        Assert(doc.IsValid, "table valid");
        var table = (WeftTable)doc.Blocks[0];
        AssertEqual(12d, WeftTableLayout.Padding(table));
        AssertEqual(0.5d, WeftTableLayout.VerticalPlace(table.Cells[0], 0));
        AssertEqual(1d, WeftTableLayout.VerticalPlace(table.Cells[1], 0));

        var closed = WeftTableLayout.CalculateContent(doc, 0, 300, (cell, w) =>
            WeftCellLayout.Calculate(doc, cell, w, (_, _) => 20, _ => new(10, 10), (_, _) => 10, measureParagraph: (_, _) => 20).Height,
            _ => false, toggleHeight: 24);
        AssertEqual(1, closed.Cells.Count, "folded row hidden");
        AssertEqual(1, closed.Toggles.Count);
        Assert(!closed.Toggles[0].Open, "toggle reports closed");
        AssertEqual(44d, closed.Height, "header 20 + toggle 24");

        var open = WeftTableLayout.CalculateContent(doc, 0, 300, (cell, w) =>
            WeftCellLayout.Calculate(doc, cell, w, (_, _) => 20, _ => new(10, 10), (_, _) => 10, measureParagraph: (_, _) => 20).Height,
            _ => true, toggleHeight: 24);
        AssertEqual(3, open.Cells.Count, "folded row shown");
        AssertEqual(84d, open.Height, "header 20 + toggle 24 + body cell 40");
    }

    private static void OutlineNotesAndReferences()
    {
        const string source = "# First\n### Skipped\n## Sibling\nSee [[Arden]][* Note with [[League]].].\nlink) Capital - icon \"Crown\";\nphoto) Castle;\n";
        var doc = WeftParser.Parse(source);
        Assert(doc.IsValid, "doc valid");
        var outline = WeftOutline.Of(doc);
        AssertEqual(3, outline.Count);
        AssertEqual("1", outline[0].Number);
        AssertEqual("1.1", outline[1].Number);
        AssertEqual("1.2", outline[2].Number);
        AssertEqual(doc.Blocks.Count, WeftOutline.SectionEnd(outline, 0, doc.Blocks.Count));
        AssertEqual(outline[2].BlockIndex, WeftOutline.SectionEnd(outline, 1, doc.Blocks.Count));

        var notes = WeftNotes.Of(doc, first: 5);
        AssertEqual(1, notes.Count);
        AssertEqual(5, notes[0].Number);

        var resolver = new TestResolver(source);
        var bound = WeftReferences.Bind(doc, resolver);
        var names = bound.Select(b => b.Target!.DisplayName).ToArray();
        AssertEqual(5, names.Length, "Arden, League, Capital, Crown, Castle");
        AssertEqual("Arden", names[0]);
        AssertEqual("League", names[1]);
        AssertEqual("Capital", names[2]);
        AssertEqual("Crown", names[3]);
        AssertEqual("Castle", names[4]);
    }

    private sealed class TestResolver(string source) : IWeftReferenceResolver
    {
        public WeftReference? Resolve(WeftSpan span) => new("test", span.Start.ToString(), source.Substring(span.Start, span.Length).Trim('"'));
    }

    private static void DraftHistoryAndCoalescing()
    {
        // Default SetText keeps separate undo steps.
        var draft = new HyphenDraft("", 10);
        draft.SetText("a");
        draft.SetText("ab");
        Assert(draft.Undo(), "undo ab -> a");
        AssertEqual("a", draft.Source);
        Assert(draft.Redo(), "redo a -> ab");
        AssertEqual("ab", draft.Source);

        // Typing burst coalescing groups each word with its trailing space, starting a new step on the next word.
        var burst = new HyphenDraft("", 10);
        burst.SetText("h", coalesce: true);
        burst.SetText("he", coalesce: true);
        burst.SetText("hel", coalesce: true);
        burst.SetText("hel ", coalesce: true);
        burst.SetText("hel w", coalesce: true);
        burst.SetText("hel wo", coalesce: true);
        AssertEqual(6, burst.Caret);
        Assert(burst.Undo(), "undo 'wo'");
        AssertEqual("hel ", burst.Source);
        AssertEqual(4, burst.Caret, "caret returns to start of undone word");
        Assert(burst.Redo(), "redo 'wo'");
        AssertEqual("hel wo", burst.Source);
        AssertEqual(6, burst.Caret, "caret returns to end of redone word");
        Assert(burst.Undo(), "undo 'wo' again");
        Assert(burst.Undo(), "undo 'hel '");
        AssertEqual("", burst.Source);
        AssertEqual(0, burst.Caret);

        // Bindings shift on external edits, drop on internal edits, and survive ClearHistory.
        var bound = new HyphenDraft("😀 [[Arden]]", 10, [new(new(5, 5), new("doc", "1", "Arden"))]);
        bound.Replace(new(0, 2), "X"); // replaces 2-char surrogate pair emoji safely
        AssertEqual(4, bound.Bindings[0].Span.Start, "binding shifted by -1");
        bound.ClearHistory();
        Assert(!bound.CanUndo, "ClearHistory resets CanUndo");
        AssertEqual(1, bound.Bindings.Count, "ClearHistory keeps bindings");
        bound.Replace(new(5, 1), "x"); // inside binding -> invalidates it
        AssertEqual(0, bound.Bindings.Count, "internal edit drops binding");
    }

    private static void EditsStyleBgAndToggle()
    {
        const string source = "table) - cols 1\n(row)\n(cell) \"Title\" - bg #111111 - b\n;";
        var draft = new HyphenDraft(source, 10);
        var doc = WeftParser.Parse(draft.Source);
        var target = HyphenEdits.TargetAt(doc, source.IndexOf("Title", StringComparison.Ordinal))!;

        // Replace bg color (previously failed with WEFT_DUPLICATE).
        HyphenEdits.Style(draft, draft.Revision, target, "bg #222222");
        Assert(draft.Source.Contains("- bg #222222", StringComparison.Ordinal), "bg replaced");
        Assert(!draft.Source.Contains("#111111", StringComparison.Ordinal), "old bg removed");

        // Toggle b off cleanly without trailing spaces.
        doc = WeftParser.Parse(draft.Source);
        target = HyphenEdits.TargetAt(doc, draft.Source.IndexOf("Title", StringComparison.Ordinal))!;
        HyphenEdits.Style(draft, draft.Revision, target, "b");
        Assert(draft.Source.Contains("(cell) \"Title\" - bg #222222\n", StringComparison.Ordinal), "b toggled off cleanly: " + draft.Source);

        // Add u and toggle u off.
        doc = WeftParser.Parse(draft.Source);
        target = HyphenEdits.TargetAt(doc, draft.Source.IndexOf("Title", StringComparison.Ordinal))!;
        HyphenEdits.Style(draft, draft.Revision, target, "u");
        Assert(draft.Source.Contains(" - u", StringComparison.Ordinal), "u added");
        doc = WeftParser.Parse(draft.Source);
        target = HyphenEdits.TargetAt(doc, draft.Source.IndexOf("Title", StringComparison.Ordinal))!;
        HyphenEdits.Style(draft, draft.Revision, target, "u");
        Assert(!draft.Source.Contains(" - u", StringComparison.Ordinal), "u toggled off");
    }

    private static void EditsTextTargets()
    {
        const string source = "link) France;\ntable) - cols 1\n(row)\n(cell) \"A\"\n  line 1\n;\n";
        var draft = new HyphenDraft(source, 10);
        var targets = HyphenEdits.Targets(WeftParser.Parse(draft.Source));
        AssertEqual(3, targets.Count); // link, cell, nested paragraph
        HyphenEdits.Text(draft, draft.Revision, targets[0], "French Republic");
        Assert(draft.Source.Contains("- as \"French Republic\"", StringComparison.Ordinal), "alias added to link");

        targets = HyphenEdits.Targets(WeftParser.Parse(draft.Source));
        HyphenEdits.Text(draft, draft.Revision, targets[2], "first\nsecond");
        Assert(draft.Source.Contains("  first\n  second\n", StringComparison.Ordinal), "nested paragraph keeps 2-space indent");
        Assert(WeftParser.Parse(draft.Source).IsValid, "edited doc stays valid");
    }

    private static void FormatStyleEdgeCases()
    {
        // Regression: empty document or caret at end of single line must throw ArgumentException, not ArgumentOutOfRangeException.
        AssertThrows<ArgumentException>(() => HyphenFormat.Style("", new(0, 0), "18px", 10), "empty doc");
        AssertThrows<ArgumentException>(() => HyphenFormat.Style("hello", new(5, 0), "18px", 10), "end of single line");
        AssertThrows<ArgumentException>(() => HyphenFormat.Style("hello\nworld", new(11, 0), "18px", 10), "end of multi-line");

        // Compact separator {-b} recognized as existing group.
        var compact = HyphenFormat.Style("{hello -b}", new(2, 0), "#C0392B", 10);
        AssertEqual("{hello - b - #C0392B}", compact.Source);

        // Text with quotes or negative number gets quoted safely.
        var quoted = HyphenFormat.Style("say \"hi\" at -5C", new(0, 15), "b", 10);
        Assert(WeftParser.Parse(quoted.Source).IsValid, "quoted styled text must parse validly: " + quoted.Source);
        AssertEqual("say \"hi\" at -5C\n", WeftVisibleText.Of(WeftParser.Parse(quoted.Source)).Text);

        // Italic add and toggle off.
        var italic = HyphenFormat.Style("hello", new(0, 5), "i", 10);
        AssertEqual("{hello - i}", italic.Source);
        var unitalic = HyphenFormat.Style(italic.Source, italic.Selection, "i", 10);
        AssertEqual("hello", unitalic.Source);
    }

    private static void FormatAlignSelection()
    {
        const string source = "alpha\nbeta\ngamma";
        var centered = HyphenFormat.Align(source, new(0, 10), "cnt", 10);
        AssertEqual("{alpha - cnt}\n{beta - cnt}\ngamma", centered.Source);
        AssertEqual("{alpha - cnt}\n{beta - cnt}", centered.Source.Substring(centered.Selection.Start, centered.Selection.Length));

        // Toggling alignment off must select exactly "alpha\nbeta", not bleed into "gamma".
        var unaligned = HyphenFormat.Align(centered.Source, centered.Selection, "cnt", 10);
        AssertEqual(source, unaligned.Source);
        AssertEqual("alpha\nbeta", unaligned.Source.Substring(unaligned.Selection.Start, unaligned.Selection.Length));
    }

    private static void FormatTools()
    {
        var bold = HyphenFormat.Mark("hello world", new(0, 5), "**", 10);
        AssertEqual("**hello** world", bold.Source);
        var unbold = HyphenFormat.Mark(bold.Source, bold.Selection, "**", 10);
        AssertEqual("hello world", unbold.Source);

        var headed = HyphenFormat.Line("a\nb", new(0, 3), "## ", 10);
        AssertEqual("## a\n## b", headed.Source);
        var unheaded = HyphenFormat.Line(headed.Source, headed.Selection, "## ", 10);
        AssertEqual("a\nb", unheaded.Source);

        var linked = HyphenFormat.Link("Arden", new(0, 5), 10);
        AssertEqual("[[Arden]]", linked.Source);
        var unlinked = HyphenFormat.Link(linked.Source, linked.Selection, 10);
        AssertEqual("Arden", unlinked.Source);

        var noted = HyphenFormat.Note("detail", new(0, 6), 10);
        AssertEqual("[* detail]", noted.Source);

        // Block inserted inside a table cell becomes indented body automatically.
        const string table = "table) - cols 1\n(row)\n(cell) \"A\"\n;";
        var inserted = HyphenFormat.Block(table, table.IndexOf("\"A\"", StringComparison.Ordinal), "photo) Flag;", 10);
        Assert(inserted.Source.Contains("  photo) Flag;", StringComparison.Ordinal), "indented inside cell");
        Assert(WeftParser.Parse(inserted.Source).IsValid, "table stays valid");
    }

    private static void TableEditsWorkflow()
    {
        var created = HyphenTableEdits.Insert("", 0, 2, 2, 10);
        var src = created.Source;
        int at = created.Selection.Start;

        src = HyphenTableEdits.Frame(src, at, "#0033A0", 10).Source;
        src = HyphenTableEdits.Padding(src, at, 12, 10).Source;
        src = HyphenTableEdits.CellAlign(src, at, "cnt", "mid", 10).Source;
        var merged = HyphenTableEdits.MergeRight(src, at, 10);
        src = merged.Source;
        var table = (WeftTable)WeftParser.Parse(src).Blocks[0];
        AssertEqual(2, table.Cells[0].ColumnSpan);

        src = HyphenTableEdits.Unmerge(src, at, 10).Source;
        src = HyphenTableEdits.AddRow(src, at, below: true, 10).Source;
        src = HyphenTableEdits.AddColumn(src, at, right: true, 10).Source;
        table = (WeftTable)WeftParser.Parse(src).Blocks[0];
        AssertEqual(3, table.Rows);
        AssertEqual(3, table.Columns);

        src = HyphenTableEdits.DeleteRow(src, at, 10).Source;
        src = HyphenTableEdits.DeleteColumn(src, at, 10).Source;
        src = HyphenTableEdits.ToggleFold(src, at, 10).Source;
        table = (WeftTable)WeftParser.Parse(src).Blocks[0];
        AssertEqual(1, WeftFolds.Of(table).Count, "row marked fld");
        src = HyphenTableEdits.ToggleFold(src, at, 10).Source;
        table = (WeftTable)WeftParser.Parse(src).Blocks[0];
        AssertEqual(0, WeftFolds.Of(table).Count, "row fld cleared");
        AssertThrows<ArgumentException>(() => HyphenTableEdits.ToggleFold(src, at, 7), "grammar 7 has no fld");
        AssertEqual(2, table.Rows);
        AssertEqual(2, table.Columns);
        Assert(WeftParser.Parse(src).IsValid, "final table valid");
    }

    private static void LocaleKeysValid(string repoRoot)
    {
        var entries = WeftLocaleCatalog.Scan(repoRoot);
        Assert(entries.Count > 40, "expected locale strings across addon");
        foreach (var entry in entries)
        {
            Assert(entry.Key.Length > 0, $"empty locale key in {entry.File}");
            if (entry.Kind == "F")
                _ = string.Format(System.Globalization.CultureInfo.InvariantCulture, entry.Key, 1, 2, 3);
        }
        var keys = WeftLocaleCatalog.Keys(repoRoot);
        Assert(keys.Contains("Expand"), "Expand key present");
        Assert(keys.Contains("Italic (Ctrl+I)"), "Italic key present");
        Assert(keys.Contains("Toggle folding row"), "Toggle folding row key present");
    }

    private static void OutlineAndTokens()
    {
        const string docSource = "photo) A;\nphoto) B;\n";
        var objects = HyphenOutline.Objects(WeftParser.Parse(docSource));
        AssertEqual(2, objects.Count);
        Assert(!objects[0].Second && objects[1].Second, "touching same-kind objects alternate Second");

        var errDoc = WeftParser.Parse("photo) A");
        AssertEqual(1, HyphenOutline.ErrorLines(errDoc).Count);

        // Caption command highlighting
        var captionTokens = HyphenOutline.Tokens("(\"Palace\" - cnt;");
        Assert(captionTokens.Any(t => t.Kind == HyphenTokenKind.Command && t.Start == 0 && t.Length == 1), "caption '(' highlighted");
        Assert(captionTokens.Any(t => t.Kind == HyphenTokenKind.String), "caption string highlighted");
        Assert(captionTokens.Any(t => t.Kind == HyphenTokenKind.Attribute), "caption attribute highlighted");

        // Indented cell-body command highlighting
        var indentedTokens = HyphenOutline.Tokens("  photo) Flag -hei 80px;");
        Assert(indentedTokens.Any(t => t.Kind == HyphenTokenKind.Command && t.Start == 2 && t.Length == 6), "indented photo) highlighted");
        Assert(indentedTokens.Any(t => t.Kind == HyphenTokenKind.Attribute), "compact -hei highlighted");

        // Inline compact style highlighting
        var styleTokens = HyphenOutline.Tokens("hello {world -b}");
        Assert(styleTokens.Any(t => t.Kind == HyphenTokenKind.Style), "compact inline style highlighted");
    }
}
