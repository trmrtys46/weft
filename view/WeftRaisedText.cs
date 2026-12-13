using Godot;

namespace Weft.View;

// Lifts text above its line, as a footnote's number stands. Godot has no superscript of its own.
public partial class WeftRaisedText : RichTextEffect
{
    public float Rise { get; set; }
    public override bool _ProcessCustomFX(CharFXTransform charFX) { charFX.Offset += new Vector2(0, -Rise); return true; }
}
