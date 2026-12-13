using Godot;
using Weft;

namespace Weft.View;

public partial class WeftView
{
    // The host resolves ValueSpan to a stable target and owns navigation/deleted-target handling.
    public event Action<WeftElement>? LinkActivated;
    private readonly Dictionary<string, WeftElement> _links = new();
    internal IEnumerable<string> LinkTexts => _links.Keys;
    // The link to `value` as if pressed, where the document shows one.
    internal bool Activate(string value)
    {
        if (!_links.TryGetValue(value, out var element)) return false;
        LinkActivated?.Invoke(element); return true;
    }

    private void ConfigureLink(RichTextLabel label, WeftElement element, double width, WeftStyle parent)
    {
        var style = Styled(element, parent);
        Configure(label, "", width, style); label.MetaUnderlined = LinkUnderline;
        if (!element.Attributes.Any(a => a.Name == "color")) label.PushColor(WeftTheme.Current.Accent);
        label.PushMeta(element.ValueSpan.Start);
        var image = WeftDecoration.Image(element, "icon");
        if (image is not null && Texture(image) is { } texture)
        {
            float height = WeftTheme.Current.FontSize((int)Math.Round(style.FontSize));
            float w = height * texture.GetWidth() / texture.GetHeight();
            float scale = Math.Min(1, (float)Math.Max(1, width) / w);
            label.AddImage(texture, width: w * scale, height: height * scale);
            label.AddText("\u00a0");
        }
        label.AddText(element.Attributes.FirstOrDefault(a => a.Name == "as")?.Value ?? element.Value);
    }

    private double MeasureLink(WeftElement element, double width, WeftStyle parent)
    {
        Budget(); ConfigureLink(_measure!, element, width, parent);
        return Math.Max(1, _measure!.GetContentHeight());
    }

    private void Link(WeftElement element, Rect2 bounds, WeftStyle parent)
    {
        Budget();
        var label = new RichTextLabel { SelectionEnabled = true, MouseFilter = MouseFilterEnum.Pass };
        AddChild(label); ConfigureLink(label, element, bounds.Size.X, parent);
        label.Position = bounds.Position; label.Size = bounds.Size;
        InspectText(label, Styled(element, parent), element.Span, bounds.Size.X);
        Editable(label, element.Span);
        _links[element.Value] = element;
        label.MetaClicked += _ => { if (!Editing) LinkActivated?.Invoke(element); };
    }

    private void Decoration(WeftElement cell, Rect2 bounds)
    {
        var image = WeftDecoration.Image(cell, "deco");
        if (image is null || Texture(image) is not { } texture) return;
        Budget();
        var placement = WeftDecoration.Calculate(cell, bounds.Size.X, bounds.Size.Y, new(texture.GetWidth(), texture.GetHeight()), _document!.Version);
        var destination = Rect(placement, bounds.Position);
        _paint.Add(() => DrawTextureRect(texture, destination, false));
    }
}
