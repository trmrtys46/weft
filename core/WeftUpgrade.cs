using System.Text;
using static Weft.WeftLocale;

namespace Weft;

// Stored text keeps the grammar it was written in and reads by it. An edit carries it to the current one, with what would newly
// act as syntax written as letters, so it reads the same as before. Every result is proved by reading it back.
public static class WeftUpgrade
{
    public static string ToCurrent(string source, int grammar)
    {
        if (grammar == WeftParser.CurrentVersion) return source;
        var written = new StringBuilder(source); string current = source;
        for (var notes = WeftNotes.Of(WeftParser.Parse(current)); notes.Count > 0; notes = WeftNotes.Of(WeftParser.Parse(current)))
        {
            foreach (var mark in notes.Reverse()) written.Insert(mark.Source.Start, '\\');
            current = written.ToString();
        }
        var before = WeftParser.Parse(source, grammar); var after = WeftParser.Parse(current);
        if (before.IsValid != after.IsValid || WeftVisibleText.Of(before).Text != WeftVisibleText.Of(after).Text) throw new FormatException(T("The text could not be moved to the new grammar."));
        return current;
    }
}
