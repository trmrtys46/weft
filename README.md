# Weft

Weft is a small markup language for wiki-style documents and infoboxes, with a reader and an editor for Godot 4 (C#).
The parser has no dependencies; the Godot controls ask the host game only for what they cannot know themselves.

## Usage

```csharp
using Weft;
using Weft.View;

var view = new WeftView();
scroll.AddChild(view);
view.SetDocument(WeftParser.Parse(source), photo => LoadTexture(photo.Value));
view.LinkActivated += link => Open(link.Value);
```

An editor is one control:

```csharp
using Hyphen.Editor;

var editor = new HyphenEditorPanel();
editor.SetSource(source);
editor.SourceChanged += () => Save(editor.Draft.Source, editor.Draft.Version);
```

The grammar is described in [SPEC.md](SPEC.md).

## Adding Weft to a Project

Copy this folder to `res://addons/weft/`, or add it as a git submodule, and leave the test runner out of the game's build:

```xml
<ItemGroup>
  <Compile Remove="addons/weft/tests/**" />
</ItemGroup>
```

To match the game's look and behaviour, subclass `WeftTheme` and `HyphenHost` and set them once at startup:

```csharp
WeftTheme.Current = new MyTheme();
HyphenHost.Current = new MyHost();
```

If you use the editor, release its cached Godot resources during shutdown to avoid orphan resource warnings:

```csharp
HyphenIcons.ReleaseCache();
HyphenPalette.ReleaseCache();
```

## Localization

All text the addon shows is English and passes through `WeftLocale.Translate`, keyed by the English text.
To show another language, set it once at startup, for example to Godot's translation server:

```csharp
WeftLocale.Translate = text => TranslationServer.Translate(text);
HyphenGuide.Pages = myTranslatedGuide;   // the grammar help, examples included
```

Text is translated when a control is built, so rebuild open views after switching languages.
To list every English key the addon passes to `WeftLocale`:

```
dotnet run --project addons/weft/tests -- --strings
```

## Layout

| Folder | Namespace | Contents | Godot |
|---|---|---|---|
| `core/` | `Weft` | Parser, styles, layout math, `.weft` files | No |
| `hyphen/` | `Hyphen` | Editing drafts, undo, formatting tools | No |
| `view/` | `Weft.View` | `WeftView`, `WeftTheme` | Yes |
| `editor/` | `Hyphen.Editor` | `HyphenEditorPanel`, `HyphenHost` | Yes |
| `tests/` | `Weft.Tests` | Shared grammar cases and their runner | No |

## Source Stability

Every source is read with an explicit grammar version, so text written for an older grammar keeps its meaning.
A change in meaning gets a new grammar version; older text is never reinterpreted.
Store the version with the source (`WeftFile` does this for `.weft` files).

The cases in `tests/cases` pin the parse result of each sample byte for byte. To check them:

```
dotnet run --project addons/weft/tests
```

## Requirements

| Weft | Grammar | .NET | Godot |
|---|---|---|---|
| 1.1 | 1–10 | 10 | 4.8 (.NET) |

Changes are listed in [CHANGELOG.md](CHANGELOG.md).

## Licensing

Weft is released under the [MIT License](LICENSE).
