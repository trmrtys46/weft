using Godot;
using static Weft.WeftLocale;

namespace Weft.View;

// The colours, fonts and text sizes the Weft views draw with. A game sets Current once at start (wEdit: AppWeftTheme); without that
// the views use the plain light values below. Views read it on every layout, so a subclass may answer differently over time
// (a dark mode, a UI size setting) and only needs the views refreshed.
public class WeftTheme
{
    public static WeftTheme Current { get; set; } = new();

    // Links, heading and list numbers, footnote marks.
    public virtual Color Accent => new("2f62b8");
    // The text colour a document starts from before its own styles.
    public virtual Color Text => new("1c2733");
    // Quoted lines.
    public virtual Color MutedText => new("5a6878");
    // Rules, table borders without their own colour, the contents box.
    public virtual Color Edge => new("d3dbe3");
    // The box of a picture the host could not supply.
    public virtual Color Selection => new("e1eaf6");
    // Faces for bold text; null keeps the label's own theme faces.
    public virtual Font? BoldFont => null;
    public virtual Font? BoldItalicFont => null;
    // A size written in the document (16 = body text) as the size to draw, e.g. scaled by a UI size setting.
    public virtual int FontSize(int size) => Math.Max(8, size);
    // The folding row's toggle button: its text and theme type variation ("" = plain Button).
    public virtual string FoldToggleText => T("[ Expand · Collapse ]");
    public virtual string FoldToggleVariation => "";
    // A sample of the document's script whose height an empty line takes (a fallback font for CJK text is often taller).
    public virtual string LineSample => "Ag";
}
