using System.Globalization;

namespace Weft;

/// <summary>
/// Every user-facing string in the addon is English and goes through <see cref="Translate"/>, keyed by that English text.
/// The default returns it unchanged. A game sets its own function once at startup, for example a table per language
/// or <c>s => TranslationServer.Translate(s)</c> for Godot's translation files.
/// Text is translated when it is built, so a control made before a language change keeps its old text until it is rebuilt.
/// </summary>
public static class WeftLocale
{
    private static Func<string, string> _translate = static s => s;

    public static Func<string, string> Translate
    {
        get => _translate;
        set => _translate = value ?? (static s => s);
    }

    /// <summary>Translates <paramref name="english"/>.</summary>
    public static string T(string english) => _translate(english) is { Length: > 0 } text ? text : english;

    /// <summary>Translates a composite format string, then fills it in with the current culture.</summary>
    public static string F(string english, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(english), args);

    /// <summary>Marks text that is stored now and translated where it is shown (through <see cref="T"/>).</summary>
    public static string N(string english) => english;
}
