using System.Text;

namespace Weft.Tests;

// Scans core/, hyphen/, view/ and editor/ for WeftLocale T(...), F(...) and N(...) string keys so host games can
// export or diff their translation tables without grepping source files by hand.
public static class WeftLocaleCatalog
{
    public sealed record Entry(string Kind, string Key, string File);

    public static IReadOnlyList<Entry> Scan(string repoRoot)
    {
        var entries = new List<Entry>();
        foreach (var folder in new[] { "core", "hyphen", "view", "editor" })
        {
            var dir = Path.Combine(repoRoot, folder);
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                string source = File.ReadAllText(file, Encoding.UTF8);
                string rel = Path.GetRelativePath(repoRoot, file).Replace('\\', '/');
                Extract(source, rel, entries);
            }
        }
        return entries.AsReadOnly();
    }

    public static IReadOnlyList<string> Keys(string repoRoot) =>
        Scan(repoRoot).Select(e => e.Key).Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToArray();

    private static void Extract(string source, string file, List<Entry> entries)
    {
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '/') { while (i < source.Length && source[i] != '\n') i++; continue; }
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < source.Length && !(source[i] == '*' && source[i + 1] == '/')) i++;
                i++; continue;
            }
            if (c == '"') { SkipString(source, ref i); continue; }
            if (c is not ('T' or 'F' or 'N')) continue;
            if (i > 0 && (char.IsLetterOrDigit(source[i - 1]) || source[i - 1] is '_' or '.')) continue;
            int p = i + 1;
            if (p >= source.Length || source[p] != '(') continue;
            p++;
            while (p < source.Length && char.IsWhiteSpace(source[p])) p++;
            if (p >= source.Length || source[p] != '"') continue;
            if (ReadString(source, ref p) is { } key)
            {
                entries.Add(new(c.ToString(), key, file));
                i = p;
            }
        }
    }

    private static void SkipString(string source, ref int i)
    {
        i++;
        while (i < source.Length)
        {
            if (source[i] == '\\') { i += 2; continue; }
            if (source[i] == '"') return;
            i++;
        }
    }

    private static string? ReadString(string source, ref int i)
    {
        if (source[i] != '"') return null;
        var text = new StringBuilder();
        i++;
        while (i < source.Length)
        {
            char c = source[i];
            if (c == '\\' && i + 1 < source.Length)
            {
                i++;
                text.Append(source[i] switch { 'n' => '\n', 'r' => '\r', 't' => '\t', '\\' => '\\', '"' => '"', var other => other });
                i++; continue;
            }
            if (c == '"') return text.ToString();
            text.Append(c); i++;
        }
        return null;
    }
}
