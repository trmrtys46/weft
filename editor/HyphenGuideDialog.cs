using Godot;
using Hyphen;
using Weft;
using Weft.View;
using static Weft.WeftLocale;

namespace Hyphen.Editor;

// The grammar help: what to write beside what it draws, both from the same example. It keeps its tab and place between openings,
// because a writer comes back to the same rule while working. Pages are built at the first opening.
public partial class HyphenGuideDialog : Window
{
    private const int MaximumWidth = 900, MaximumHeight = 640;
    private Button _close = null!;
    public TabContainer? Tabs { get; private set; }

    public HyphenGuideDialog()
    {
        Name = "HyphenGuide"; Title = T("Grammar help");
        CloseRequested += Hide; HyphenHost.Current.DecorateDialog(this, Hide);
    }

    private void Build()
    {
        var panel = new PanelContainer(); AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var margin = new MarginContainer(); panel.AddChild(margin);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 20);
        var page = new VBoxContainer(); margin.AddChild(page); page.AddThemeConstantOverride("separation", HyphenHost.Current.GapLarge);
        var header = new HBoxContainer(); page.AddChild(header);
        var title = new Label { Text = Title, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        HyphenHost.Current.SetFontSize(title, HyphenHost.Current.HeadingFontSize); header.AddChild(title);
        _close = new Button { Name = "HyphenGuideClose", Text = "×", TooltipText = T("Close (Esc)") }; header.AddChild(_close); _close.Pressed += Hide;
        Tabs = new TabContainer { Name = "HyphenGuideTabs", SizeFlagsVertical = Control.SizeFlags.ExpandFill }; page.AddChild(Tabs);
        foreach (var guide in HyphenGuide.Pages)
        {
            var scroll = new ScrollContainer { Name = "HyphenGuidePage" + Tabs.GetTabCount(), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            Tabs.AddChild(scroll); Tabs.SetTabTitle(Tabs.GetTabCount() - 1, guide.Title);
            var content = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; scroll.AddChild(content);
            content.AddThemeConstantOverride("separation", HyphenHost.Current.GapLarge);
            content.AddChild(Wrapped(guide.Intro, HyphenHost.Current.MutedLabelVariation));
            foreach (var (item, index) in guide.Items.Select((item, index) => (item, index))) content.AddChild(Example(item, index));
        }
    }

    private static Control Example(HyphenGuideItem item, int index)
    {
        var box = new VBoxContainer { Name = "HyphenGuideExample" + index }; box.AddThemeConstantOverride("separation", HyphenHost.Current.GapSmall);
        var heading = Wrapped(item.Title); if (WeftTheme.Current.BoldFont is { } bold) heading.AddThemeFontOverride("font", bold); box.AddChild(heading);
        box.AddChild(Wrapped(item.Note, HyphenHost.Current.MutedLabelVariation));
        var pair = new HBoxContainer(); pair.AddThemeConstantOverride("separation", HyphenHost.Current.GapSmall); box.AddChild(pair);
        pair.AddChild(new HyphenSourceEdit { Name = "HyphenGuideSource", Example = true, Text = item.Source, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var result = new PanelContainer { ThemeTypeVariation = HyphenHost.Current.GroupPanelVariation, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; pair.AddChild(result);
        var inset = new MarginContainer(); result.AddChild(inset);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) inset.AddThemeConstantOverride("margin_" + side, 10);
        // Links and pictures have no host here: a link goes nowhere and a picture shows its name.
        var view = new WeftView { Name = "HyphenGuideResult", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Folding = true }; inset.AddChild(view);
        view.SetDocument(WeftParser.Parse(item.Source));
        return box;
    }

    private static Label Wrapped(string text, string variation = "") => new()
    {
        Text = text, ThemeTypeVariation = variation, AutowrapMode = TextServer.AutowrapMode.WordSmart,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore
    };

    private Viewport? _hostViewport;

    public void Open()
    {
        if (Tabs is null) Build();
        if (_hostViewport is null && GetParent() is Node parent)
        {
            _hostViewport = parent.GetViewport();
            _hostViewport.SizeChanged += OnHostResized;
        }
        CenterInHost(); Popup(); _close.GrabFocus();
    }
    private void OnHostResized() { if (Visible) CenterInHost(); }
    public override void _ExitTree()
    {
        if (_hostViewport is not null && GodotObject.IsInstanceValid(_hostViewport))
            _hostViewport.SizeChanged -= OnHostResized;
        _hostViewport = null;
    }
    private void CenterInHost()
    {
        var host = (Vector2I)GetParent().GetViewport().GetVisibleRect().Size;
        Size = new(Math.Min(MaximumWidth, Math.Max(1, host.X - 32)), Math.Min(MaximumHeight, Math.Max(1, host.Y - 32)));
        Position = (host - Size) / 2;
    }
}
