using Godot;
using static Weft.WeftLocale;

namespace Hyphen.Editor;

// The nine places of a cell's content, each drawn as the place it gives.
public partial class HyphenAlignGrid : PopupPanel
{
    private static readonly string[] Across = ["lft", "cnt", "rgt"], Down = ["top", "mid", "bot"];
    private static string[] AcrossNames => [T("Left"), T("Center"), T("Right")];
    private static string[] DownNames => [T("Top"), T("Middle"), T("Bottom")];
    private readonly List<Place> _places = new();
    public event Action<string, string>? Picked;

    public HyphenAlignGrid()
    {
        Name = "HyphenAlignGrid";
        var grid = new GridContainer { Columns = Across.Length }; AddChild(grid);
        for (int down = 0; down < Down.Length; down++)
            for (int across = 0; across < Across.Length; across++)
            {
                string horizontal = Across[across], vertical = Down[down];
                var place = new Place(across, down) { Name = "HyphenAlign_" + horizontal + "_" + vertical, TooltipText = DownNames[down] + " " + AcrossNames[across] };
                grid.AddChild(place); _places.Add(place);
                place.Pressed += () => { Hide(); Picked?.Invoke(horizontal, vertical); };
            }
    }
    // Shows the place the cell has now.
    public void Mark(string horizontal, string vertical)
    {
        foreach (var place in _places) place.Chosen = Across[place.Across] == horizontal && Down[place.Down] == vertical;
    }

    private sealed partial class Place : Button
    {
        private const float Box = 36, Inset = 5, Margin = 4, LineHeight = 2, LineGap = 3;
        private static readonly float[] Lines = [16, 10, 16];
        public int Across { get; }
        public int Down { get; }
        private bool _chosen;
        public bool Chosen { get => _chosen; set { _chosen = value; QueueRedraw(); } }
        public Place(int across, int down)
        {
            Across = across; Down = down; Flat = true; FocusMode = FocusModeEnum.None; CustomMinimumSize = new(Box, Box);
        }
        public override void _Draw()
        {
            if (Chosen || IsHovered())
            {
                var mark = new StyleBoxFlat { BgColor = Chosen ? HyphenPalette.Active : HyphenPalette.Hover, BorderColor = HyphenPalette.Muted }; mark.SetCornerRadiusAll(5);
                if (Chosen) mark.SetBorderWidthAll(1);
                DrawStyleBox(mark, new Rect2(Vector2.Zero, Size));
            }
            var frame = new Rect2(Inset, Inset, Size - new Vector2(Inset, Inset) * 2);
            DrawRect(frame, HyphenPalette.Muted, false, 1);
            float height = Lines.Length * LineHeight + (Lines.Length - 1) * LineGap, room = frame.Size.Y - Margin * 2 - height;
            float y = frame.Position.Y + Margin + room * Down / 2;
            foreach (var width in Lines)
            {
                float x = frame.Position.X + Margin + (frame.Size.X - Margin * 2 - width) * Across / 2;
                DrawRect(new Rect2(x, y, width, LineHeight), HyphenPalette.Of(global::Hyphen.HyphenObjectKind.Table));
                y += LineHeight + LineGap;
            }
        }
    }
}
