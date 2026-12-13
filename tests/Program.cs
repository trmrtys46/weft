using Weft.Tests;

// dotnet run --project addons/weft/tests [-- --write | --add-guide]
//   (no option)  check every case; exit code 1 when one differs
//   --write      rewrite .expected files that differ (after a deliberate grammar change; review the diff)
//   --add-guide  add the grammar help's examples as new cases, then write their .expected files
var folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "cases");
folder = Path.GetFullPath(Directory.Exists(folder) ? folder : Path.Combine(Directory.GetCurrentDirectory(), "cases"));
var write = args.Contains("--write") || args.Contains("--add-guide");
if (args.Contains("--add-guide")) Console.WriteLine($"added {WeftCases.AddGuideExamples(folder)} guide examples");
var results = WeftCases.Run(folder, write);
foreach (var line in results) Console.WriteLine(line);
var count = Directory.GetFiles(folder, "*.weft").Length;
var failed = results.Count(r => !r.EndsWith(": written", StringComparison.Ordinal));
Console.WriteLine(failed == 0 ? $"all {count} Weft cases match" : $"{failed} of {count} Weft cases differ");
return failed == 0 ? 0 : 1;
