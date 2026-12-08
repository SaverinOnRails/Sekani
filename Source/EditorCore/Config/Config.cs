using Tomlyn;

namespace Sekani.EditorCore.Config;

public sealed class ConfigManager
{
	private readonly SekaniPaths _paths = new(
		Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sekani"));
	private readonly GrammarInstaller _grammarInstaller;
	private LanguageConfig _languageConfig = null!;

	public ConfigManager()
	{
		_grammarInstaller = new(_paths);
		EnsureLanguageConfig();
	}

	private void EnsureLanguageConfig()
	{
		Directory.CreateDirectory(_paths.Root);

		var targetFile = _paths.LanguagesConfig;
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

	public SyntaxLookup GetSyntaxDataForLanguage(string file)
	{
		var language = _languageConfig.Languages.FirstOrDefault(p => p.FileTypeMatches(file));
		if (language is null) return new NoLanguage(); // No language configured for this file.
		return LocateSyntaxData(language.Name);
	}

	private SyntaxLookup LocateSyntaxData(string language)
	{
		var data = _paths.SyntaxDataFor(language);
		if (!File.Exists(data.LibraryPath) || !File.Exists(data.QueryPath))
			return new GrammarMissing(language);
		return data;
	}

	public Task<GrammarInstallResult> FetchAndInstallGrammarAsync(string language, CancellationToken ct = default)
	{
		var grammar = _languageConfig.Grammars.FirstOrDefault(g => g.Name == language);
		if (grammar is null)
			return Task.FromResult<GrammarInstallResult>(
				new GrammarError($"No [[grammar]] named '{language}' in languages.toml."));
		return _grammarInstaller.InstallAsync(grammar, ct);
	}
}
