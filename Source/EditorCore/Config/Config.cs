using Sekani.Integrations.TreeSitter;
using Tomlyn;

namespace Sekani.EditorCore.Config;

public sealed class ConfigManager
{
	private readonly string localApplicationDataFolder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
	private LanguageConfig _languageConfig = null!;

	public ConfigManager()
	{
		EnsureLanguageConfig();
	}

	private void EnsureLanguageConfig()
	{
		var configDir = Path.Join(localApplicationDataFolder, "Sekani");
		Directory.CreateDirectory(configDir);

		var targetFile = Path.Join(configDir, "languages.toml");
		if (!File.Exists(targetFile))
		{
			using var source = typeof(ConfigManager).Assembly.GetManifestResourceStream("Sekani.EditorCore.Assets.languages.toml")
			?? throw new InvalidOperationException("Embedded language configuration was not found.");
			using var destination = new FileStream(targetFile, FileMode.CreateNew, FileAccess.Write);
			source.CopyTo(destination);
		}
		try
		{
			_languageConfig = TomlSerializer.Deserialize(File.ReadAllText(targetFile), LanguagesTomlContext.Default.LanguageConfig)!;
		}
		catch
		{
			//TODO: report parse errors to user
			throw;
		}
	}
	public SyntaxData? GetSyntaxDataForLanguage(string file)
	{
		var language = _languageConfig.Languages.FirstOrDefault(p => p.FileTypeMatches(file));
		if (language is null) return null; //not configured
		return LocateSyntaxData(language.Name);
	}

	private SyntaxData? LocateSyntaxData(string language)
	{
		var grammar = Path.Join(localApplicationDataFolder, "grammars", $"{language}.so");
		var highlight = Path.Join(localApplicationDataFolder, "queries", language, "highlights.scm");
		var entryPointSymbol = $"tree_sitter_{language.Replace('-', '_')}";

		if (!File.Exists(grammar) || !File.Exists(highlight)) return null; //configured but not installed, notify user
		return new(language, grammar, entryPointSymbol, highlight, []);
	}
}
