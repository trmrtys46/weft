using Godot;

namespace Hyphen.Editor;

// The editor's own icons, drawn from SVG text at runtime so the addon needs no imported image files.
public static class HyphenIcons
{
    private const string Head = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\""
        + " stroke=\"#ffffff\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\">";
    private static readonly Dictionary<string, string> Bodies = new()
    {
        ["undo"] = "<path d=\"M9 5 4 10l5 5M4 10h10a6 6 0 0 1 0 12\" transform=\"translate(0 -2)\"/>",
        ["redo"] = "<path d=\"m15 5 5 5-5 5m5-5H10a6 6 0 0 0 0 12\" transform=\"translate(0 -2)\"/>",
        ["error"] = "<circle cx=\"12\" cy=\"12\" r=\"9\"/><path d=\"m9 9 6 6M15 9l-6 6\"/>",
        ["warning"] = "<path d=\"M12 4 2.5 20h19z\"/><path d=\"M12 10v5M12 17.5v.5\"/>",
    };
    private static readonly Dictionary<string, Texture2D> Cache = new();

    public static Texture2D Get(string name)
    {
        if (Cache.TryGetValue(name, out var cached) && GodotObject.IsInstanceValid(cached)) return cached;
        using var image = new Image();
        if (!Bodies.TryGetValue(name, out var body) || image.LoadSvgFromString(Head + body + "</svg>") != Error.Ok)
        {
            using var empty = Image.CreateEmpty(24, 24, false, Image.Format.Rgba8);
            return Cache[name] = ImageTexture.CreateFromImage(empty);
        }
        return Cache[name] = ImageTexture.CreateFromImage(image);
    }

    // Frees the textures before the engine shuts down (a game calls this from its exit cleanup).
    public static void ReleaseCache()
    {
        foreach (var texture in Cache.Values) if (GodotObject.IsInstanceValid(texture)) texture.Dispose();
        Cache.Clear();
    }
}
