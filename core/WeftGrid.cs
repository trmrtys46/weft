using System.Globalization;
using static Weft.WeftLocale;

namespace Weft;

internal static class WeftGrid
{
	internal static bool ValidWeights(string raw)
	{
		var parts = raw.Split(',');
		return parts.Length is >= 1 and <= 64 && parts.All(p => double.TryParse(p.Trim(), NumberStyles.AllowDecimalPoint,
			CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) && n >= 0.001 && n <= 10000);
	}
	internal static int Integer(IReadOnlyList<WeftAttribute> attrs, string key, int fallback) =>
		attrs.FirstOrDefault(a => a.Name == key) is { } a ? int.Parse(a.Value, CultureInfo.InvariantCulture) : fallback;

	internal static int Columns(IReadOnlyList<WeftAttribute> attrs, int fallback) =>
		Integer(attrs, "cols", attrs.FirstOrDefault(a => a.Name == "widths") is { } a ? a.Value.Split(',').Length : fallback);

	internal static void ValidateSettings(IReadOnlyList<WeftAttribute> attrs, int fallback, bool vertical, List<WeftDiagnostic> errors, WeftSpan span)
	{
		int cols = Columns(attrs, fallback);
		if (vertical && cols != 1) errors.Add(new("WEFT_COLUMNS", T("A vertical group has one column. Use h for several columns."), span));
		if (attrs.FirstOrDefault(a => a.Name == "widths") is { } widths && widths.Value.Split(',').Length != cols)
			errors.Add(new("WEFT_COLUMNS", T("The number of columns and widths differ."), widths.Span));
	}

	internal static (double[] Widths, double Gap) Widths(IReadOnlyList<WeftAttribute> attrs, int cols, double available)
	{
		Measure(available, false);
		if (cols < 1 || cols > WeftParser.MaximumElementsPerGroup) throw new ArgumentOutOfRangeException(nameof(cols));
		double gap = attrs.FirstOrDefault(a => a.Name == "gap") is { } g ? double.Parse(g.Value[..^2], CultureInfo.InvariantCulture) : 0;
		if (cols > 1) gap = Math.Min(gap, available / (2 * (cols - 1)));
		var weights = attrs.FirstOrDefault(a => a.Name == "widths") is { } a ? a.Value.Split(',').Select(s => double.Parse(s.Trim(), CultureInfo.InvariantCulture)).ToArray() : Enumerable.Repeat(1d, cols).ToArray();
		if (weights.Length != cols) throw new ArgumentException(T("The number of columns and widths differ."));
		double usable = available - gap * (cols - 1), total = weights.Sum();
		return (weights.Select(w => usable * w / total).ToArray(), gap);
	}
	internal static void Measure(double value, bool zero = true)
	{
		if (!double.IsFinite(value) || (zero ? value < 0 : value <= 0) || value > 10_000_000)
			throw new ArgumentOutOfRangeException(nameof(value), "A finite size within the supported range is required.");
	}
}
