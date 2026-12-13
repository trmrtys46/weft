using Godot;

namespace Hyphen.Editor;

// What the Hyphen editor asks of the game it runs in: sizes and looks, where a popup opens, how typing in progress is finished,
// the colour button and the help window's frame. A game sets Current once at start (wEdit: AppHyphenHost); without that the
// editor uses the plain Godot behaviour below. The editor asks on use, so a subclass may answer differently over time.
public class HyphenHost
{
    public static HyphenHost Current { get; set; } = new();

    // VS Code's Dark+ colours instead of Light+ (HyphenPalette).
    public virtual bool Dark => false;
    public virtual int GapSmall => 8;
    public virtual int GapLarge => 16;
    // Status line, source text, the help window's title.
    public virtual int CaptionFontSize => 12;
    public virtual int SmallFontSize => 14;
    public virtual int HeadingFontSize => 20;
    // The size given in the sizes above, applied to a control (a game may scale it and keep it in step with a UI size setting).
    public virtual void SetFontSize(Control control, int size)
        => control.AddThemeFontSizeOverride(control is RichTextLabel ? "normal_font_size" : "font_size", size);
    public virtual void SetFontSize(Window window, int size) => window.AddThemeFontSizeOverride("font_size", size);
    // Theme type variations for the help window's notes and its drawn examples ("" = plain).
    public virtual string MutedLabelVariation => "";
    public virtual string GroupPanelVariation => "";
    // Toolbar and status icons: undo, redo, error, warning. White, so buttons tint them with their text colour.
    public virtual Texture2D Icon(string name) => HyphenIcons.Get(name);

    // Places a popup opened from a toolbar control: below it, inside the window.
    public virtual void PlacePopup(Window popup, Control anchor)
    {
        if (!anchor.IsInsideTree()) return;
        var rect = anchor.GetGlobalRect();
        var bounds = anchor.GetViewport().GetVisibleRect().Size;
        var x = Math.Clamp(rect.Position.X, 0, Math.Max(0, bounds.X - popup.Size.X));
        var y = Math.Min(rect.End.Y + 4, Math.Max(0, bounds.Y - popup.Size.Y));
        popup.Position = new((int)Math.Round(x), (int)Math.Round(y));
    }

    // Runs `action` once the text being composed (an IME) is committed. Return false to let the editor commit its own fields
    // first and then run it, which is right unless the game routes focus changes through something of its own.
    public virtual bool FinishInput(Window window, Action action) => false;

    // A colour button for the toolbar. `picked` runs once when the user settles on a colour, not while dragging.
    public virtual BaseButton CreateColorButton(Color start, Action<Color> picked)
    {
        var button = new ColorPickerButton { Color = start, EditAlpha = false };
        var opened = start;
        button.Pressed += () => opened = button.Color;
        button.PopupClosed += () => { if (button.Color != opened) picked(button.Color); };
        return button;
    }

    // Frames the grammar help window and makes Escape close it. The default is an ordinary titled window.
    public virtual void DecorateDialog(Window dialog, Action close)
    {
        dialog.Visible = false; dialog.Transient = true; dialog.Exclusive = true;
        dialog.WindowInput += input =>
        {
            if (input is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
            dialog.GetViewport().SetInputAsHandled(); close();
        };
    }
}
