using Weft.Tests;

// dotnet run --project addons/weft/tests [-- --write | --add-guide | --strings]
//   (no option)  check every case and unit test; exit code 1 when one differs or fails
//   --write      rewrite .expected files that differ (after a deliberate grammar change; review the diff)
//   --add-guide  add the grammar help's examples as new cases, then write their .expected files
//   --strings    list every English WeftLocale translation key used across the addon
var folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "cases");
folder = Path.GetFullPath(Directory.Exists(folder) ? folder : Path.Combine(Directory.GetCurrentDirectory(), "cases"));
var repoRoot = Path.GetFullPath(Path.Combine(folder, "..", ".."));
if (args.Contains("--strings"))
{
    foreach (var key in WeftLocaleCatalog.Keys(repoRoot)) Console.WriteLine(key.Replace("\n", "\\n"));
    return 0;
}
var write = args.Contains("--write") || args.Contains("--add-guide");
if (args.Contains("--add-guide")) Console.WriteLine($"added {WeftCases.AddGuideExamples(folder)} guide examples");
var results = WeftCases.Run(folder, write);
foreach (var line in results) Console.WriteLine(line);
var count = Directory.GetFiles(folder, "*.weft").Length;
var failed = results.Count(r => !r.EndsWith(": written", StringComparison.Ordinal));
Console.WriteLine(failed == 0 ? $"all {count} Weft cases match" : $"{failed} of {count} Weft cases differ");
var unitFailures = WeftUnitTests.Run(repoRoot);
foreach (var line in unitFailures) Console.WriteLine("FAIL " + line);
Console.WriteLine(unitFailures.Count == 0 ? $"all {WeftUnitTests.Count} unit tests pass" : $"{unitFailures.Count} of {WeftUnitTests.Count} unit tests failed");
return failed == 0 && unitFailures.Count == 0 ? 0 : 1;
