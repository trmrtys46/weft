# Changelog

## 1.1.1

### Fixed
- `HyphenEditorPanel` builds again in projects with implicit `System` usings: typing undo now uses `System.Environment.TickCount64` instead of the ambiguous `Environment`.

## 1.1.0

### Added
- Italic toolbar button and shortcut (`Ctrl+I`) in `HyphenEditorPanel`, working on both inline text and selected objects.
- `HyphenTableEdits.ToggleFold` and the `Toggle folding row` table menu item (`(row) - fld`).
- Proportional source-to-preview scroll synchronization in side-by-side mode (`HyphenEditorPanel.SyncScroll`).
- Word-grouped typing undo coalescing (`coalesce` option on `HyphenDraft.SetText` / `Replace`), `HyphenDraft.ClearHistory()`, and caret restoration on Undo/Redo (`HyphenDraft.Caret`).
- `WeftPhotoLayout.HasPadding` helper and tight photo border fitting: without positive `pad`, `frm` hugs the drawn picture (`Destination`) while keeping center alignment intact.
- `WeftLocale` key exporter (`dotnet run --project tests -- --strings`) and unit test suite (`WeftUnitTests`) covering layout, files, upgrades, writer, references and editing helpers.
- GitHub Actions CI workflow (`.github/workflows/test.yml`).

### Fixed
- `WeftDecoration.Calculate` no longer hardcodes grammar version 5, fixing rendering when cells combine `deco` with grammar 10 vertical alignment (`top`/`mid`/`bot`).
- `WeftUpgrade.ToCurrent` now validates grammar version bounds and preserves older grammars (1–9), including pre-paragraph text, cell/caption literals, code fences, deep headings (`####`–`######`) and footnotes.
- `HyphenEdits.Style` now replaces `bg #RRGGBB` attributes cleanly instead of failing with `WEFT_DUPLICATE`, and toggles `b`, `i` and `u` cleanly without stray spaces.
- `HyphenFormat.Group` no longer throws `ArgumentOutOfRangeException` on empty documents or at the end of a line; `HyphenFormat.Style` quotes values containing quotes or `-` separators and recognizes compact `-b` attributes; `HyphenFormat.Align` preserves accurate selection bounds when toggling alignment off.
- `HyphenOutline.Tokens` now highlights caption commands (`("`), indented cell-body commands, compact `-attr` settings and compact inline styles.
- `HyphenGuideDialog` resizes via the parent viewport's `SizeChanged` signal instead of every frame in `_Process`, allowing the dialog to be moved and resized.
- `HyphenEditorPanel.SetSource` preserves bound reference spans across CRLF normalization without creating an initial undo step.
- `WeftView` now applies `LinkUnderline` consistently to paragraph and footnote inline links, opens folded table rows when returning to a footnote inside them, and updates heading/contents fold tooltips between `Collapse` and `Expand`.

## 1.0.0

First release.

- Weft grammar 10: paragraphs, headings, lists, quotes, inline marks, links, footnotes, photo groups and tables.
- `WeftView` reader and `HyphenEditorPanel` editor for Godot 4.8 (.NET).
- `.weft` files, grammar upgrades and source-position references.
- English text, translatable through `WeftLocale`.
- Shared grammar cases and their runner.
