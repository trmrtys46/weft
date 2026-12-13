using Godot;
using Hyphen;

namespace Hyphen.Editor;

public partial class HyphenSyntax : SyntaxHighlighter
{
    public override Godot.Collections.Dictionary _GetLineSyntaxHighlighting(int line)
    {
        var colors = new Godot.Collections.Dictionary();
        string text = GetTextEdit().GetLine(line); int position = 0, column = 0;
        // Godot columns count code points; tokens are UTF-16 offsets.
        int Column(int offset)
        {
            for (; position < offset; position++, column++) if (char.IsHighSurrogate(text[position]) && position + 1 < text.Length) position++;
            return column;
        }
        void Paint(int at, Color color) => colors[at] = new Godot.Collections.Dictionary { ["color"] = color };
        foreach (var token in HyphenOutline.Tokens(text))
        {
            Paint(Column(token.Start), HyphenPalette.Of(token.Kind));
            Paint(Column(token.Start + token.Length), HyphenPalette.Text);
        }
        return colors;
    }
}
