using System.Text;
using Hyphen;

namespace Weft.Tests;

// The shared grammar cases: each cases/<name>.weft (plain text whose first line is "weft N") must parse to exactly
// cases/<name>.expected (WeftDump). Used by this folder's console runner and reusable from a host project's test suite,
// so any game copying the addon checks the same pairs. Files are compared byte for byte; .gitattributes keeps them out of newline changes.
public static class WeftCases
{
    // One line per case that does not match; empty when all match. With write, mismatching or missing .expected files
    // are rewritten instead and listed as "written".
    public static IReadOnlyList<string> Run(string folder, bool write = false)
    {
        var failures = new List<string>();
        var sources = Directory.GetFiles(folder, "*.weft").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        if (sources.Length == 0) return ["no cases in " + folder];
        foreach (var path in sources)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            WeftFileContent content;
            try { content = WeftFile.Decode(File.ReadAllBytes(path)); }
            catch (FormatException error) { failures.Add(name + ": cannot read (" + error.Message + ")"); continue; }
            if (!content.HadVersion) { failures.Add(name + ": the first line must pin the grammar (\"weft N\")"); continue; }
            var actual = WeftDump.Write(WeftParser.Parse(content.Source, content.Version));
            var expectedPath = Path.ChangeExtension(path, ".expected");
            var expected = File.Exists(expectedPath) ? File.ReadAllText(expectedPath, Encoding.UTF8) : null;
            if (expected == actual) continue;
            if (write) { File.WriteAllText(expectedPath, actual, new UTF8Encoding(false)); failures.Add(name + ": written"); continue; }
            failures.Add(name + ": " + (expected is null ? "no .expected file" : FirstDifference(expected, actual)));
        }
        return failures;
    }

    // Writes each example of the grammar help as guide-PP-II.weft at the current grammar, skipping files that exist.
    public static int AddGuideExamples(string folder)
    {
        int added = 0;
        for (int p = 0; p < HyphenGuide.Pages.Count; p++)
            for (int i = 0; i < HyphenGuide.Pages[p].Items.Count; i++)
            {
                var path = Path.Combine(folder, $"guide-{p + 1:00}-{i + 1:00}.weft");
                if (File.Exists(path)) continue;
                var item = HyphenGuide.Pages[p].Items[i];
                File.WriteAllText(path, "weft " + WeftParser.CurrentVersion + "\n" + item.Source, new UTF8Encoding(false)); added++;
            }
        return added;
    }

    private static string FirstDifference(string expected, string actual)
    {
        var a = expected.Split('\n'); var b = actual.Split('\n');
        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var x = i < a.Length ? a[i] : "(end)"; var y = i < b.Length ? b[i] : "(end)";
            if (x != y) return $"line {i + 1}: expected {x.Trim()} | got {y.Trim()}";
        }
        return "differs";
    }
}
