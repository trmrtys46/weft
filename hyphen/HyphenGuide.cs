namespace Hyphen;

public sealed record HyphenGuideItem(string Title, string Note, string Source);
public sealed record HyphenGuidePage(string Title, string Intro, IReadOnlyList<HyphenGuideItem> Items);

// The grammar as examples for the writer. Each source is shown beside what it draws, and a test parses them all at the current
// grammar, so a rule that changes here or in the parser cannot leave a wrong example on screen.
// A game in another language sets Pages to its own translation of these pages (examples included) at startup.
public static class HyphenGuide
{
    public static IReadOnlyList<HyphenGuidePage> English { get; } =
    [
        new("Text", "Marks pair up within one line. A mark without its pair stays as plain text, with no error.",
        [
            new("Bold, underline, strikethrough", "Wrap text in marks. They can be combined.", """
                **bold**, __underline__, ~~strikethrough~~
                **__bold underline__**
                """),
            new("Colour, size, background",
                "Write {text - attributes}: b (bold), i (italic), u (underline), a size (22px), a colour (#RRGGBB) and a background (bg #RRGGBB), in any order.", """
                {red text - #C0392B}
                {large text - 22px - b}
                {italic - i}
                {highlighter - bg #FFF3B0}
                """),
            new("Text containing ' - '", "Put the text in quotes.", """
                {"North - South" - b}
                """),
            new("Line alignment", "Wrap a whole line and add lft, cnt or rgt. Wrapping only part of a line is an error.", """
                {centred line - cnt}
                {right-aligned line - rgt}
                # {centred heading - cnt}
                """),
            new("Marks as text", "Put \\ before a punctuation mark. A \\ at the start of a line turns the line's command into text.", """
                \*\*literal asterisks\*\*
                \photo) text, not a command
                """),
            new("Unparsed block", "Lines between three backticks show exactly as written.", """
                ```
                **marks stay as they are**
                ```
                """)
        ]),
        new("Paragraphs", "Line breaks show as written. Heading, list and quote marks go at the start of a line, followed by a space.",
        [
            new("Lines and paragraphs", "A following line shows right below; an empty line starts a new paragraph.", """
                first line
                the line right below

                a new paragraph after an empty line
                """),
            new("Headings", "Write 1 to 6 #. Numbers are added for you; do not write them. Two or more headings add a table of contents, and every heading folds.", """
                # History
                ## Founding
                ### Dynasty
                # Geography
                """),
            new("Lists", "Start with - or a number and a full stop. Two spaces of indent go one level deeper, up to three. Numbers show as written.", """
                - Capital: Arden Castle
                - Religion: the Sun Faith
                  - It has two branches
                1. Founding
                2. Secession
                """),
            new("Quotes", "Start with >. Following lines form one block.", """
                > Those who cross the sea
                > do not return
                """),
            new("Footnotes", "Write [* text], with a space after [* and closed on the same line. Numbers are added for you and the notes gather at the end.", """
                Arden was founded in 1871[* Some sources give **1869**.]
                """)
        ]),
        new("Tables", "Commands go at the start of a line. Attributes follow ' - ' in any order. Giving the same attribute twice is an error.",
        [
            new("Making a table", "Open with table), write (row) for each row and (cell) for each cell, then close with ;. An empty line before the ; ends the table.", """
                table) - cols 2
                (row)
                (cell) "Capital" - b
                (cell) "Arden Castle"
                (row)
                (cell) "Religion" - b
                (cell) "the Sun Faith"
                ;
                """),
            new("Size and position",
                "wid is the table width (px, %), widths the column widths (px is fixed, a number is a share of the rest), "
                + "hei a row's minimum height, and lft, cnt, rgt the table's position.", """
                table) - cols 2 - widths 90px,1 - wid 300px - cnt
                (row) - hei 48px
                (cell) "Item"
                (cell) "A row grows with its content"
                ;
                """),
            new("Merging cells", "colspan is the number of cells taken across, rowspan the number taken down.", """
                table) - cols 2
                (row)
                (cell) "Suppliers" - colspan 2 - cnt
                (row)
                (cell) "Parts" - rowspan 2
                (cell) "Tyres"
                (row)
                (cell) "Wheels"
                ;
                """),
            new("Styling cells", "Cells take b, i, u, a size, a text colour, a bg colour and lft, cnt, rgt. Text marks and links work inside a cell's text.", """
                table) - cols 2
                (row)
                (cell) "Emphasis" - b - 18px - #FFFFFF - bg #287FC2 - cnt
                (cell) "**bold text** and a [[link]]"
                ;
                """),
            new("Placing text in a cell",
                "lft, cnt, rgt place it across and top, mid, bot down. They combine, and the default is top left. The Place tool picks one of the nine places.", """
                table) - cols 2
                (row) - hei 56px
                (cell) "top left"
                (cell) "bottom right" - rgt - bot
                (row) - hei 56px
                (cell) "centre" - cnt - mid
                (cell) "middle right" - rgt - mid
                ;
                """),
            new("Cell padding",
                "A table's pad is the inner space of every cell. The default is 8px; there is no separate spacing between cells. The table menu changes it too.", """
                table) - cols 2 - pad 20px
                (row)
                (cell) "Capital"
                (cell) "Arden Castle"
                ;
                """),
            new("Outer border", "A table's frm sets the colour of its outer border.", """
                table) - cols 1 - frm #287FC2
                (row)
                (cell) "A table with a border"
                ;
                """),
            new("Long cell content",
                "Lines indented by two spaces under a (cell) are that cell's body. Tabs do not count. If the last cell has a body, write the ; on its own line.", """
                table) - cols 1
                (row)
                (cell) "National symbols"
                  - Flag: a white tower
                  - Anthem: The King's Sea
                ;
                """),
            new("Folding rows", "Rows with (row) - fld can fold, and following ones fold together. Readers can fold them where the host allows it.", """
                table) - cols 2
                (row)
                (cell) "History" - colspan 2 - b
                (row) - fld
                (cell) "1871"
                (cell) "Empire founded"
                (row) - fld
                (cell) "1918"
                (cell) "Empire dissolved"
                ;
                """)
        ]),
        new("Links and photos", "No pictures are loaded here, so photos show only their names. In a document, use the names of the pictures you added.",
        [
            new("Links in text", "Wrap the text to show in [[ ]]. To style a link, put the marks outside.", """
                The capital is [[Arden Castle]].
                They follow **[[the Sun Faith]]**.
                """),
            new("One-line links", "Write link) and the target, then close with ;. as is the name to show, icon a small picture in front.", """
                link) France - as "French Third Republic" - icon "Flag of France" - 14px;
                """),
            new("Photos", "Write photo) and the picture's name, then close with ;. With des, the next line (\" gives a caption.", """
                photo) Palace - hei 80px - des
                ("The palace front" - cnt;
                """),
            new("Photo size",
                "Use wid (px, %), hei (px), pad (inner space), frm (border colour) and lft, cnt, rgt (position). "
                + "fit is contain (whole picture), cover (fill and crop) or stretch.", """
                photo) Palace - wid 200px - hei 80px - pad 4px - fit cover - frm #B80000 - cnt;
                """),
            new("Photo groups", "Continue with (photo) and close at the end: (h; lays them across, (w; down. Write no ; in between.", """
                photo) Palace - hei 80px
                (photo) Arms - hei 80px
                (h;
                """),
            new("Photo columns", "The closing line takes cols (photos per row), widths (column shares) and gap (spacing).", """
                photo) Palace - hei 60px
                (photo) Arms - hei 60px
                (photo) Harbour - hei 60px
                (h - cols 2 - gap 12px - widths 2,1;
                """),
            new("Cell decoration", "deco is a background picture in a cell's corner: deco-pos is br, bl, tr or tl and deco-wid px or %. It takes no room from the text.", """
                table) - cols 1
                (row)
                (cell) "Kingdom of Arden" - cnt - 20px - deco "Crown" - deco-pos br - deco-wid 23%
                ;
                """)
        ])
    ];

    // Declared after English: static initializers run in order.
    public static IReadOnlyList<HyphenGuidePage> Pages { get; set; } = English;
}
