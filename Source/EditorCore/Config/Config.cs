using Sekani.Integrations.TreeSitter;
using Tomlyn;

namespace Sekani.EditorCore.Config;

public sealed class ConfigManager
{
	private readonly string localApplicationDataFolder = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sekani");
	private LanguageConfig _languageConfig = null!;

	public ConfigManager()
	{
		EnsureLanguageConfig();
	}

	private void EnsureLanguageConfig()
	{
		Directory.CreateDirectory(localApplicationDataFolder);

		var targetFile = Path.Join(localApplicationDataFolder, "languages.toml");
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
	public SyntaxDataResolution GetSyntaxDataForLanguage(string file)
	{
		var language = _languageConfig.Languages.FirstOrDefault(p => p.FileTypeMatches(file));
		if (language is null) return new(null, null); // No language configured for this file.
		return LocateSyntaxData(language.Name);
	}

	private SyntaxDataResolution LocateSyntaxData(string language)
	{
		var grammar = Path.Join(localApplicationDataFolder, "grammars", $"{language}.so");
		var highlight = Path.Join(localApplicationDataFolder, "queries", language, "highlights.scm");
		var entryPointSymbol = $"tree_sitter_{language.Replace('-', '_')}";

		var missingAssets = new List<string>();
		if (!File.Exists(grammar)) missingAssets.Add(grammar);
		if (!File.Exists(highlight)) missingAssets.Add(highlight);
		if (missingAssets.Count > 0)
		{
			return new(null,
				$"Language '{language}' is configured, but grammars are not installed. Treesitter is disabled.");
		}

		return new(new(grammar, entryPointSymbol, highlight), null);
	}

	public void FetchAndInstallGrammar(string language) {
		
	}
}
