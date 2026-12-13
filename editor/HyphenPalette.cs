using Godot;
using Hyphen;

namespace Hyphen.Editor;

// VS Code's Dark+ and Light+ colours, chosen by the app's theme.
public static class HyphenPalette
{
    private static bool Dark => HyphenHost.Current.Dark;
    public static Color Editor => new(Dark ? "1e1e1e" : "ffffff");
    public static Color Bar => new(Dark ? "252526" : "f3f3f3");
    public static Color Status => new(Dark ? "181818" : "e8e8e8");
    public static Color Line => new(Dark ? "3c3c3c" : "d4d4d4");
    public static Color Text => new(Dark ? "d4d4d4" : "1f1f1f");
    public static Color Muted => new(Dark ? "a0a0a0" : "616161");
    public static Color LineNumber => new(Dark ? "858585" : "237893");
    public static Color CurrentLine => new(Dark ? "2a2d2e" : "f0f0f0");
    public static Color Selection => new(Dark ? "264f78" : "add6ff");
    public static Color Active => new(Dark ? "37373d" : "dcdcdc");
    public static Color Hover => new(Dark ? "2a2d2e" : "e4e6e8");
    public static Color Error => new(Dark ? "f14c4c" : "e51400");
    public static Color Warning => new(Dark ? "cca700" : "bf8803");

    public static Color Of(HyphenObjectKind kind) => new(kind switch
    {
        HyphenObjectKind.Table => Dark ? "569cd6" : "0451a5",
        HyphenObjectKind.Photo => Dark ? "4ec9b0" : "267f99",
        _ => Dark ? "c586c0" : "af00db"
    });
    public static Color Of(HyphenTokenKind kind) => new(kind switch
    {
        HyphenTokenKind.Command => Dark ? "569cd6" : "0000ff",
        HyphenTokenKind.Attribute => Dark ? "9cdcfe" : "0451a5",
        HyphenTokenKind.String => Dark ? "ce9178" : "a31515",
        HyphenTokenKind.Heading => Dark ? "dcdcaa" : "795e26",
        HyphenTokenKind.Marker => Dark ? "6796e6" : "0070c1",
        HyphenTokenKind.Link => Dark ? "4ec9b0" : "267f99",
        _ => Dark ? "c586c0" : "af00db"
    });

    private static SystemFont? _mono;
    public static Font Mono => _mono is not null && GodotObject.IsInstanceValid(_mono)
        ? _mono : _mono = new SystemFont { FontNames = ["Consolas", "D2Coding", "Cascadia Mono", "Malgun Gothic", "monospace"] };
    public static void ReleaseCache()
    {
        if (_mono is not null && GodotObject.IsInstanceValid(_mono)) _mono.Dispose();
        _mono = null;
    }

    public static StyleBoxFlat Fill(Color color, int horizontal = 0, int vertical = 0) => new()
    { BgColor = color, ContentMarginLeft = horizontal, ContentMarginRight = horizontal, ContentMarginTop = vertical, ContentMarginBottom = vertical };
}
