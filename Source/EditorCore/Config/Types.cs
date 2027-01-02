using System.Collections.Frozen;
using System.IO.Enumeration;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Sekani.Integrations.TreeSitter;
using Tomlyn.Model;
using Tomlyn.Serialization;

namespace Sekani.EditorCore.Config;

public sealed record NoLanguage;
public sealed record GrammarMissing(string Language);

public sealed record GrammarError(string Message);
public union SyntaxLookup(SyntaxData, NoLanguage, GrammarMissing);
public union GrammarInstallResult(SyntaxData, GrammarError);

internal sealed record LanguageConfig
{
	[TomlPropertyName("language")]
	public List<Language> Languages { get; init; } = [];

	[TomlPropertyName("grammar")]
	public List<Grammar> Grammars { get; init; } = [];

	[TomlPropertyName("language-server")]
	public TomlTable ServerDefinitions { get; init; } = new();
}

internal sealed record EditorConfig
{
	public string Theme { get; init; } = "Default";

	public UiConfig Ui { get; init; } = new();
}

public sealed record UiConfig
{
	public bool LineNumbers { get; init; } = false;
	public bool SmoothScroll { get; init; } = true;
	public LineNumberDisplay LineNumberDisplay { get; init; } = LineNumberDisplay.Absolute;
	public double EditorOpacity { get; init; } = 0.9;
	public string? FontFamily { get; set; } = null;
	public double FontSize { get; init; } = 15;
	public List<string> FontStyle { get; init; } = ["semi-bold"];
	public bool FocusBubble { get; init; } = true;
}

public enum LineNumberDisplay
{
	Absolute,
	Relative
}

internal sealed record ThemeConfig
{
	public string Type { get; init; } = "dark";

	public TomlTable Syntax { get; init; } = new();

	public TomlTable Ui { get; init; } = new();

	public TomlTable Palette { get; init; } = new();
}

[Flags]
public enum TextModifiers : ushort
{
	None = 0,
	Bold = 1 << 0,
	Dim = 1 << 1,
	Italic = 1 << 2,
	Underlined = 1 << 3,
	Reversed = 1 << 4,
	Hidden = 1 << 5,
	CrossedOut = 1 << 6,
}

//Tree Sitter syntax style, foreground hex color and text modifiers
public readonly record struct SyntaxStyle(string? Foreground, TextModifiers Modifiers)
{
	public bool Has(TextModifiers modifier) => (Modifiers & modifier) == modifier;
}

public enum UiStyleLayer
{
	Foreground,
	Background,
}

public readonly record struct UiStyle
{
	private readonly string? _fallback;
	private readonly string? _background;
	private readonly string? _foreground;

	public UiStyle(string? foreground, string? background)
	{
		_foreground = foreground;
		_background = background;
	}

	public UiStyle(string? fallback)
	{
		_fallback = fallback;
	}

	//Resolve a ui style given the layer, return the fallback if the table did not contain a table but a single value.
	public string? Resolve(UiStyleLayer layer) => layer switch
	{
		UiStyleLayer.Foreground => _foreground ?? _fallback,
		UiStyleLayer.Background => _background ?? _fallback,
		_ => _fallback
	};
}


public enum ThemeType
{
	Dark,
	Light,
}

public sealed class Theme
{
	//Map of capture -> SyntaxStyle
	private readonly FrozenDictionary<string, SyntaxStyle>.AlternateLookup<ReadOnlySpan<char>> _lookup;

	public string Name { get; }

	public ThemeType Type { get; }

	public FrozenDictionary<string, SyntaxStyle> Syntax { get; }
	public FrozenDictionary<string, UiStyle> Ui { get; }

	internal Theme(string name, ThemeType type, FrozenDictionary<string, SyntaxStyle> syntax, FrozenDictionary<string, UiStyle> ui)
	{
		Name = name;
		Type = type;
		Syntax = syntax;
		Ui = ui;
		_lookup = syntax.GetAlternateLookup<ReadOnlySpan<char>>();
	}

	//Dot Fallback for captures
	public bool TryGetSyntaxStyle(ReadOnlySpan<char> capture, out SyntaxStyle style)
	{
		while (true)
		{
			if (_lookup.TryGetValue(capture, out style))
				return true;

			var dot = capture.LastIndexOf('.');
			if (dot < 0)
				return false;

			capture = capture[..dot];
		}
	}
}

internal readonly record struct LanguageServerLaunch(
	string Name,
	string Command,
	IReadOnlyList<string> Args,
	IReadOnlyList<string> Roots,
	string LanguageId,
	JsonElement? Config);

internal sealed class Language
{
	public string Name { get; init; } = "";

	public string Scope { get; init; } = "";

	public string? InjectionRegex { get; init; }

	public TomlArray FileTypes { get; init; } = new();

	public List<string> Roots { get; init; } = [];

	public List<string> CommentTokens { get; init; } = [];

	public List<string> LanguageServers { get; init; } = [];

	public bool NameMatches(string name) =>
		string.Equals(Name, name, StringComparison.OrdinalIgnoreCase) ||
		FileTypeMatches($"file.{name}") ||
		(InjectionRegex is { } pattern && Regex.IsMatch(name, $"^(?:{pattern})$", RegexOptions.IgnoreCase));

	public bool FileTypeMatches(string path)
	{
		var fileName = Path.GetFileName(path);
		var extension = Path.GetExtension(fileName).TrimStart('.');

		foreach (var entry in FileTypes)
		{
			if (entry is string fileType &&
				string.Equals(extension, fileType, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}

			if (entry is TomlTable table &&
				table.TryGetValue("glob", out var value) &&
				value is string glob &&
				(FileSystemName.MatchesSimpleExpression(glob, path, ignoreCase: true) ||
				 FileSystemName.MatchesSimpleExpression(glob, fileName, ignoreCase: true)))
			{
				return true;
			}
		}
		return false;
	}
}

internal sealed class Grammar
{
	public string Name { get; init; } = "";

	public GrammarSource Source { get; init; } = new();
}

internal sealed class GrammarSource
{
	public string Git { get; init; } = "";

	public string Rev { get; init; } = "";
}

[TomlSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.KebabCaseLower)]
[TomlSerializable(typeof(LanguageConfig))]
[TomlSerializable(typeof(EditorConfig))]
[TomlSerializable(typeof(ThemeConfig))]
[TomlSerializable(typeof(UiConfig))]
internal partial class SekaniTomlContext : TomlSerializerContext
{
}
