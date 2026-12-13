using Godot;
using Weft;
using static Weft.WeftLocale;

namespace Weft.View;

/// <summary>Host preferences, not syntax limits. Values use unscaled font pixels and logical layout pixels.</summary>
public sealed record WeftReadabilityPolicy(double LargeFontSize = 64, double TallCellHeight = 600);
public sealed record WeftLayoutNotice(string Code, WeftSpan Source, string Message, string Suggestion);

public partial class WeftView
{
    private WeftReadabilityPolicy _readability = new();
    private readonly List<WeftLayoutNotice> _notices = new();
    private readonly HashSet<(string, WeftSpan)> _noticeKeys = new();
    public IReadOnlyList<WeftLayoutNotice> LayoutNotices { get; private set; } = Array.Empty<WeftLayoutNotice>();
    public event Action? LayoutUpdated;

    public void SetReadabilityPolicy(WeftReadabilityPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (!double.IsFinite(policy.LargeFontSize) || policy.LargeFontSize <= 0 ||
            !double.IsFinite(policy.TallCellHeight) || policy.TallCellHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(policy));
        _readability = policy; Refresh();
    }

    private void Notice(string code, WeftSpan source, string message, string suggestion)
    {
        if (_notices.Count < 256 && _noticeKeys.Add((code, source))) _notices.Add(new(code, source, message, suggestion));
    }

    private void InspectText(RichTextLabel label, WeftStyle style, WeftSpan source, double width)
    {
        if (style.FontSize > _readability.LargeFontSize)
            Notice("WEFT_LARGE_TEXT", source, T("The text is set in a large size."), T("Check that it is meant as a heading, or make it smaller."));
        if (label.GetContentWidth() > width + 1)
            Notice("WEFT_TEXT_OVERFLOW", source, T("Some text does not fit the current cell width."), T("Make the text smaller or the cell wider."));
    }

    private void InspectCell(WeftSpan source, double contentHeight)
    {
        if (contentHeight > _readability.TallCellHeight)
            Notice("WEFT_TALL_CELL", source, T("This cell's text runs long."), T("Split it into rows or paragraphs if needed."));
    }

    private void ResetNotices()
    {
        _notices.Clear(); _noticeKeys.Clear(); LayoutNotices = Array.Empty<WeftLayoutNotice>();
    }
}
