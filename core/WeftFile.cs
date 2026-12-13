using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using static Weft.WeftLocale;

namespace Weft;

public sealed record WeftFileContent(string Source, int Version, bool HadVersion);

/// <summary>Standalone .weft file: a small ZIP holding the unchanged source and, out of the text, its grammar version.
/// Plain UTF-8 text (optionally starting with a "weft N" line) is still read. No stable IDs, no file I/O.</summary>
public static class WeftFile
{
	public const string Extension = ".weft";
	public const int MaximumBytes = 8 * 1024 * 1024;
	public const int CurrentFormat = 1;
	private const string SourceEntry = "source.txt", InfoEntry = "weft.json";
	private const int MaximumEntries = 64, MaximumInfoBytes = 64 * 1024;
	private static readonly UTF8Encoding Strict = new(false, true);
	private sealed record Info(string Kind, int Format, int Grammar);
	private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

	public static byte[] Encode(string source, int version)
	{
		ArgumentNullException.ThrowIfNull(source);
		if (version is < 1 or > WeftParser.CurrentVersion) throw new ArgumentOutOfRangeException(nameof(version));
		if (source.Length > WeftParser.MaximumCharacters) throw new ArgumentException(T("The text is too long."), nameof(source));
		using var memory = new MemoryStream();
		using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true))
		{
			void Add(string name, byte[] bytes) { using var entry = archive.CreateEntry(name, CompressionLevel.Optimal).Open(); entry.Write(bytes); }
			Add(InfoEntry, JsonSerializer.SerializeToUtf8Bytes(new Info("weft", CurrentFormat, version), Json));
			Add(SourceEntry, Strict.GetBytes(source));
		}
		if (memory.Length > MaximumBytes) throw new ArgumentException(T("The file is too large."), nameof(source));
		return memory.ToArray();
	}

	/// <summary>Throws FormatException for damaged or newer files, invalid UTF-8 and oversized input.</summary>
	public static WeftFileContent Decode(ReadOnlySpan<byte> bytes)
	{
		if (bytes.Length > MaximumBytes) throw new FormatException(T("The file is too large."));
		if (bytes.StartsWith("PK\u0003\u0004"u8)) return DecodeArchive(bytes.ToArray());
		if (bytes.StartsWith(Encoding.UTF8.Preamble)) bytes = bytes[Encoding.UTF8.Preamble.Length..];
		return DecodeText(Text(bytes));
	}

	private static string Text(ReadOnlySpan<byte> bytes)
	{
		try { return Strict.GetString(bytes); }
		catch (DecoderFallbackException) { throw new FormatException(T("The file is not valid UTF-8 text.")); }
	}

	private static WeftFileContent DecodeArchive(byte[] bytes)
	{
		try
		{
			using var archive = new ZipArchive(new MemoryStream(bytes, false), ZipArchiveMode.Read);
			if (archive.Entries.Count > MaximumEntries) throw new FormatException(T("The file layout is invalid."));
			byte[] Read(string name, int limit)
			{
				var entries = archive.Entries.Where(e => e.FullName == name).ToArray();
				if (entries.Length != 1) throw new FormatException(T("The file layout is invalid."));
				using var stream = entries[0].Open(); using var copy = new MemoryStream();
				var buffer = new byte[81920]; int read;
				// The declared entry length is not trusted; stop at the limit while decompressing.
				while ((read = stream.Read(buffer)) > 0) { if (copy.Length + read > limit) throw new FormatException(T("The file is too large.")); copy.Write(buffer, 0, read); }
				return copy.ToArray();
			}
			var info = JsonSerializer.Deserialize<Info>(Read(InfoEntry, MaximumInfoBytes), Json) ?? throw new FormatException(T("The file information is missing."));
			if (info.Kind != "weft") throw new FormatException(T("This is not a Weft file."));
			if (info.Format > CurrentFormat || info.Grammar > WeftParser.CurrentVersion) throw new FormatException(T("The file was made by a newer version. Update the program."));
			if (info.Format < 1 || info.Grammar < 1) throw new FormatException(T("The file information is invalid."));
			string source = Text(Read(SourceEntry, MaximumBytes));
			if (source.Length > WeftParser.MaximumCharacters) throw new FormatException(T("The text is too long."));
			return new(source, info.Grammar, true);
		}
		catch (Exception error) when (error is InvalidDataException or JsonException or IOException)
		{ throw new FormatException(T("The Weft file is damaged.")); }
	}

	// Hand-written text: an optional "weft N" first line pins the grammar, otherwise the current one is used.
	public static WeftFileContent DecodeText(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		int newline = text.IndexOf('\n');
		string first = (newline < 0 ? text : text[..newline]).TrimEnd('\r');
		int version = WeftParser.CurrentVersion; bool header = false; string source = text;
		if (first.StartsWith("weft ", StringComparison.Ordinal) && first.Length > 5 && first.AsSpan(5).IndexOfAnyExceptInRange('0', '9') < 0)
		{
			if (!int.TryParse(first.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out version) || version < 1)
				throw new FormatException(T("The grammar version line is invalid."));
			if (version > WeftParser.CurrentVersion) throw new FormatException(T("The file was made by a newer version. Update the program."));
			header = true; source = newline < 0 ? "" : text[(newline + 1)..];
		}
		if (source.Length > WeftParser.MaximumCharacters) throw new FormatException(T("The text is too long."));
		return new(source, version, header);
	}
}
