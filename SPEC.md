# Weft Grammar

This document defines the Weft grammar: how a source is read and what counts as an error.
How a document is drawn, what a link points to and where pictures come from are left to the host.
The parser is in `core/` (namespace `Weft`); the pairs in `tests/cases` pin its results.

## 1. Principles

- **The source is never rewritten.** Parsing does not normalise the source. Every position is a UTF-16 start and length in the source (`WeftSpan`).
- **Every source has a grammar version.** Versions are 1 to 10, and the same characters can mean different things in different versions (`[* ` is text up to 9 and a footnote from 10). Text is read in the version it was written in; moving it to the current version is an explicit step (`WeftUpgrade.ToCurrent`). An unsupported version gives `WEFT_VERSION`. New text uses version 10 (`WeftParser.CurrentVersion`).
- **Errors are diagnostics.** Parsing always returns a result together with its errors (code and position). A result with errors can be inspected and edited, but must not be drawn as is or partly applied.
- **Body text never fails.** Marks without a pair, or that break a rule, are plain text. Errors come only from command lines and from the attributes of `{… - attributes}`.
- **Line breaks.** LF and CRLF are both accepted and kept as written.
- **Names are not identifiers.** The values of links, photos, icons and decorations are passed on as source positions. The host binds them to stable IDs (`WeftReferences.Bind`); the grammar never looks anything up by name.

## 2. `.weft` files

- A `.weft` file is a small ZIP with `source.txt` (the source as UTF-8 without BOM) and `weft.json` (`{"kind":"weft","format":1,"grammar":N}`). A file with a newer format or grammar is not opened.
- Plain UTF-8 text is read too (a BOM is allowed). If its first line is `weft N`, that line is the grammar version, not part of the source; otherwise the current grammar applies.
- Limits: 8 MiB per file, 64 ZIP entries, 64 KiB of `weft.json`. A damaged file, invalid UTF-8 or a file over a limit throws `FormatException`.

## 3. Lines

What a line is depends on how it starts at column 0. Commands are case-sensitive.

| Line starts with | Meaning | Grammar |
|---|---|---|
| `photo) name` | Starts a photo group | 1 |
| `(photo) name` | Next photo in the group | 1 |
| `("caption"` | Caption of the photo above | 1 |
| `(w;`, `(h;` | Closes a group (vertical, horizontal), optionally with group attributes | 1, 3 |
| `table) - attributes` | Starts a table | 3 |
| `(row)` | New table row | 3 |
| `(cell) text` | Next cell of the current row | 3 |
| two spaces | Body of the cell above | 4 |
| `link) target` | Stand-alone link | 5 |
| ```` ``` ```` (three or more) | Code fence: everything up to the closing fence is text | 1 |
| `\` | Cancels the line's command (`\photo)` is text) | 1 |
| anything else | Body text | 1 |

- `photo)` in the middle of a line and unknown command names are body text.
- In grammars 1 to 6 each body line is plain text (`WeftText`). From grammar 7 body text follows sections 4 and 5 (`WeftParagraph`).
- A code fence is closed by a line of at least as many backticks followed only by spaces.

## 4. Body lines (grammar 7+)

```text
# Kingdom of Arden
Arden split from the Northern League.
This line shows right below the one above.

- Capital: [[Arden Castle]]
  - It has two branches
1. First
> Those who cross the sea do not return
```

- **Paragraphs:** consecutive plain lines form one paragraph, with line breaks kept as written. An empty line is a `Blank` block.
- **Headings:** `# ` to `###### ` (grammar 9+, six levels); grammars 7 and 8 have three. Without a space after `#`, or beyond the last level, the line is text. Each heading is a block of its own.
- **Heading numbers** are not written in the source. They are counted from the top level as `1`, `1.1`, `1.1.1` (`WeftOutline`, grammar 9+). Skipping levels still goes down one step. Headings inside cells are not numbered.
- **Lists:** `- ` or `number. ` (1 to 9 digits). Every two spaces of indent go one level deeper, up to three levels. Numbers show as written. Deeper lines are text.
- **Quotes:** `> ` or a line of only `>`. Consecutive lines of the same kind form one block.
- Line marks have meaning only in top-level body text and in cell bodies.

## 5. Inline marks (grammar 7+)

| Mark | Meaning |
|---|---|
| `**text**`, `__text__`, `~~text~~` | Bold, underline, strikethrough, when paired within one line. They nest; when they cross, only the pair that closes first applies |
| `{text - attributes}` | Attributes: `b` `i` `u`, `NNpx` (above 0, up to 512), `#RRGGBB` (text colour), `bg #RRGGBB` (background) |
| `{text - cnt}` (`lft`, `rgt`) | Line alignment (grammar 9+), only when wrapping a whole line; wrapping part of a line is `WEFT_ALIGN` |
| `[[shown text]]` | Inline link: 1 to 200 characters inside, no line break or `[[`. The inner span is the reference |
| `[* text]` | Footnote (grammar 10+). Numbers are not written; they follow reading order (`WeftNotes`). Text inside headings and footnotes |
| `\` + ASCII punctuation | That character as text, with the `\` hidden. Before anything else the `\` stays (`C:\path`) |

- Empty pairs, pairs across lines, `{…}` without attributes and unclosed `{`, `[[` or `[*` are text. `{…}` does not nest.
- To use ` - ` in the text of `{…}`, quote it: `{"A - B" - b}`. Invalid, repeated or unsupported attributes are errors.
- To style a link, put the marks outside it: `**[[Arden Castle]]**`.
- Cell text (`(cell) …`) and captions (`("…"`) are read with the same marks. Quoted values are read after `\"` and `\\` are unescaped, keeping source positions.

## 6. Attributes

- Attributes follow the value as ` - attribute` (`- b` and `-b` both work). Their order does not matter.
- A value or attribute value containing ` - ` or `;` is put in double quotes, with `\"` and `\\` inside. Quotes do not span lines.
- Giving the same attribute, or two values of one kind (two alignments, say), twice is `WEFT_DUPLICATE`, even when they agree. An attribute the target does not take is `WEFT_ATTRIBUTE`; a malformed or out-of-range value is `WEFT_VALUE`.
- A `;` outside a string closes a group, table or link. Anything after it on the same line is `WEFT_TRAILING`.
- Unless stated otherwise, px values go up to 16384. The unit (logical px) and any scaling are up to the host.

## 7. Photo groups

```text
photo) Palace - hei 160px - fit contain - des
("The palace front" - 12px - b
(photo) Arms - hei 160px - pad 12px - des
("Coat of arms"
(h - cols 2 - gap 12px - widths 2,1;
```

| Target | Attribute | Meaning | Grammar |
|---|---|---|---|
| Photo | `frm #RRGGBB` | Border colour | 1 |
| Photo | `lft` / `cnt` / `rgt` | Position across its column (default centre) | 1 |
| Photo | `des` | Takes a caption | 1 |
| Photo | `wid` | Box width: px, or a % above 0 up to 100 | 2 |
| Photo | `hei`, `pad` | Box height (px), inner padding (px, 0 or more) | 2 |
| Photo | `fit contain` / `cover` / `stretch` | Fitting (default contain) | 2 |
| Caption | `b` `i` `u`, `NNpx`, `#RRGGBB` | Text style | 1 |
| Caption | `lft` / `cnt` / `rgt` | Caption alignment | 10 |
| Closing line | `cols` (1 to 64), `widths` (shares), `gap` (px) | Columns | 3 |

- `(w;` closes a vertical group and `(h;` a horizontal one; a plain `;` closes a vertical group. `cols` above 1 on a vertical group is `WEFT_COLUMNS`.
- A caption attaches only to a photo with `des`, one per photo (`WEFT_CAPTION`). Its `OwnerIndex` names that photo.
- An empty line, body text, a new `photo)` or the end of the source ends an unclosed group with `WEFT_UNCLOSED`. Following text is never pulled into the group.
- `widths` must have `cols` entries (`WEFT_COLUMNS`), each from 0.001 to 10000, at most 64.

## 8. Tables

```text
table) - cols 2 - widths 160px,1 - pad 12px
(row)
(cell) "History" - colspan 2 - b - bg #000000 - #FFFFFF
(row) - fld
(cell) "1871" - cnt - mid
(cell) "Empire founded"
  The body goes on, with **marks** and [[links]].
  photo) Flag - hei 100px - des
  ("Flag";
;
```

| Target | Attribute | Meaning | Grammar |
|---|---|---|---|
| Table | `cols`, `widths` | Column count, column widths (shares and px, mixed) | 3, 6 |
| Table | `wid` | Table width (px or %) | 6 |
| Table | `lft` / `cnt` / `rgt` | Table position | 6 |
| Table | `frm #RRGGBB` | Outer border | 9 |
| Table | `pad` | Inner padding of every cell (px, 0 allowed) | 10 |
| Row | `hei` | Minimum row height (px) | 6 |
| Row | `fld` | Folding row; consecutive `fld` rows fold together | 8 |
| Cell | `colspan` (1 to 64), `rowspan` (1 to 256) | Merging | 3 |
| Cell | `b` `i` `u`, `NNpx`, `#RRGGBB`, `bg #RRGGBB` | Text style and background | 3 |
| Cell | `lft` / `cnt` / `rgt` | Text alignment across | 3 |
| Cell | `top` / `mid` / `bot` | Position down the cell | 10 |
| Cell | `deco "name"`, `deco-pos br/bl/tr/tl`, `deco-wid` | Background decoration, taking no room from the text | 5 |

- A cell takes the first slot of its row not already taken by an earlier cell or a vertical merge. A merge that overlaps another cell or leaves the table is `WEFT_SPAN`; cells are never moved elsewhere.
- `(cell)` without a `(row)` is `WEFT_ROW`; a value on `(row)` is `WEFT_VALUE`.
- A table is closed by `;` at the end of its last cell line or by a lone unindented `;`. An empty line or body text ends it unclosed with `WEFT_UNCLOSED`.
- **Cell bodies (grammar 4+):** the lines right under a cell indented by **two ASCII spaces** are its body. With the two spaces removed they follow the body, photo and link rules, and positions are given in the original source. A `;` inside an indented photo closes only that group. Tabs are not indentation. A table inside a cell is `WEFT_NESTING`.
- Folding and non-folding rows cannot share a `rowspan` (`WEFT_FOLD`). Whether a row is folded belongs to the reader, not the source.
- Limits: 64 columns, 256 rows, 4096 written cells, 131072 characters of indented source per table, 1024 body blocks per cell and 4096 per table.

## 9. Stand-alone links (grammar 5+)

```text
link) France - as "French Third Republic" - icon "Flag of France" - 14px;
```

- A one-line link closed by `;` (otherwise `WEFT_UNCLOSED`). The value is the target, `as` the shown name and `icon` a small picture. It takes size, colour, `b`/`i`/`u` and alignment.
- It can be indented into a cell body. In grammars 1 to 4 the line is body text.

## 10. Limits

| Item | Limit |
|---|---|
| Whole source | 2,000,000 UTF-16 characters |
| One command line | 16,384 characters |
| Items in one group | 1,024 |
| Blocks | 32,768 |
| Errors | 1,024 |

Past a limit the rest stays as source with `WEFT_LIMIT`, and the result is invalid.

## 11. Error codes

| Code | Meaning |
|---|---|
| `WEFT_VERSION` | Unsupported grammar version |
| `WEFT_LIMIT` | Source, line, block or table limit exceeded |
| `WEFT_ATTRIBUTE` | Attribute not allowed on this target |
| `WEFT_DUPLICATE` | Attribute, or value of one kind, given twice |
| `WEFT_VALUE` | Missing, malformed or out-of-range value, or a value on a line that takes none |
| `WEFT_REQUIRED` | Missing required value (object value, text to style, `deco` for `deco-pos`) |
| `WEFT_STRING` | Unclosed or misplaced quotes |
| `WEFT_TRAILING` | Text after a closing mark |
| `WEFT_UNCLOSED` | Group, table or link not closed |
| `WEFT_ORPHAN` | Nothing above to attach to, or no group to close |
| `WEFT_CAPTION` | Caption without a `des` photo, or a second caption |
| `WEFT_COLUMNS` | Column count and widths differ, or several columns in a vertical group |
| `WEFT_ROW` | Cell without a row, or a table without rows and cells |
| `WEFT_SPAN` | Merge overlaps another cell or leaves the table |
| `WEFT_FOLD` | Folding and non-folding rows merged vertically |
| `WEFT_CELL_BODY` | Indented body without a cell above |
| `WEFT_NESTING` | Table inside a cell |
| `WEFT_ALIGN` | Alignment wrapping part of a line, or brace alignment in a cell or caption |

Error messages may change and are translated (`WeftLocale`). The code and position are the contract.

## 12. Versions

| Version | Adds |
|---|---|
| 1 | Photo groups, captions, vertical and horizontal closing, code fences |
| 2 | Photo `wid` `hei` `pad` `fit` |
| 3 | Group `cols` `widths` `gap`; tables, rows, cells, merging |
| 4 | Cell bodies indented by two spaces |
| 5 | Stand-alone links `link)`, cell decoration `deco` |
| 6 | Table `wid`, table position, px column widths, row `hei` |
| 7 | Body paragraphs: headings, lists, quotes, inline marks, `{…}`, `[[links]]`, `\` |
| 8 | Folding rows `fld` |
| 9 | Six heading levels and numbering, line alignment `{… - cnt}`, table `frm` |
| 10 | Footnotes `[* …]`, cell `top`/`mid`/`bot`, table `pad`, caption alignment |

A change in meaning gets a new version. Text written in an older version is never read with newer rules.
