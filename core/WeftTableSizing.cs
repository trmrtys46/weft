using System.Globalization;

namespace Weft;

internal static class WeftTableSizing
{
    internal static bool ValidColumns(string raw)
    {
        var parts = raw.Split(',');
        return parts.Length is >= 1 and <= 64 && parts.All(p =>
            WeftPhotoLayout.ValidLength(p.Trim(), false, false) || WeftGrid.ValidWeights(p.Trim()));
    }

    internal static double Length(IReadOnlyList<WeftAttribute> attrs, string key, double fallback, double available)
    {
        var value = attrs.FirstOrDefault(a => a.Name == key)?.Value;
        if (value is null) return fallback;
        bool percent = value.EndsWith('%');
        double number = double.Parse(value[..^(percent ? 1 : 2)], CultureInfo.InvariantCulture);
        return percent ? available * number / 100 : number;
    }

    internal static double[] Columns(IReadOnlyList<WeftAttribute> attrs, int count, double available)
    {
        var parts = attrs.FirstOrDefault(a => a.Name == "widths")?.Value.Split(',').Select(p => p.Trim()).ToArray()
            ?? Enumerable.Repeat("1", count).ToArray();
        var fixedColumns = parts.Select(p => p.EndsWith("px", StringComparison.Ordinal)).ToArray();
        var values = parts.Select((p, i) => double.Parse(fixedColumns[i] ? p[..^2] : p, CultureInfo.InvariantCulture)).ToArray();
        double fixedTotal = values.Where((_, i) => fixedColumns[i]).Sum();
        double weights = values.Where((_, i) => !fixedColumns[i]).Sum();
        if (weights == 0)
        {
            // Fully fixed columns keep their lengths; the table may be narrower than its width cap.
            return values.Select(v => v * Math.Min(1, available / fixedTotal)).ToArray();
        }
        int flexibleCount = fixedColumns.Count(f => !f);
        double reserve = Math.Min(available / count, 1) * flexibleCount;
        double fixedBudget = Math.Min(fixedTotal, available - reserve);
        double remaining = available - fixedBudget;
        return values.Select((v, i) => fixedColumns[i] ? v * fixedBudget / fixedTotal : remaining * v / weights).ToArray();
    }
}
