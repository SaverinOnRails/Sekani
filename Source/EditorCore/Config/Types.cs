using System.IO.Enumeration;
using System.Text.Json;
using System.Text.Json.Serialization;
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
	//Will have default value
	public string Theme { get; set; } = "default";
}

internal sealed record ThemeConfig
{
	public TomlTable Syntax { get; set; } = new();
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

	public string? Subpath { get; init; }
}

[TomlSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.KebabCaseLower)]
[TomlSerializable(typeof(LanguageConfig))]
[TomlSerializable(typeof(EditorConfig))]
internal partial class SekaniTomlContext : TomlSerializerContext
{
}
