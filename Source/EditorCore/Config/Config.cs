using System.Text.Json;
using Tomlyn;
using Tomlyn.Model;

namespace Sekani.EditorCore.Config;

public sealed class ConfigManager
{
	private readonly SekaniPaths _paths = new(
		Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sekani"),
		Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "sekani")
	);
	private readonly GrammarInstaller _grammarInstaller;
	private LanguageConfig _languageConfig = null!;
	private EditorConfig _editorConfig = null!;
	private const string ThemeResourcePrefix = "Sekani.EditorCore.Assets.Themes.";
	private const string DefaultThemeName = "Default";

	public UiConfig Ui => _editorConfig.Ui;

	public string? EditorConfigError { get; private set; }

	public ConfigManager()
	{
		_grammarInstaller = new(_paths);
		EnsureLanguageConfig();
		CreateEditorConfig();
	}

	private void CreateEditorConfig()
	{
		var configFile = Path.Join(_paths.UserApplicationData, "config.toml");
		if (File.Exists(configFile))
		{
			try
			{
				_editorConfig = TomlSerializer.Deserialize(File.ReadAllText(configFile), SekaniTomlContext.Default.EditorConfig)!;
			}
			catch (Exception e)
			{
				_editorConfig = new();
				EditorConfigError = e.Message;
			}
		}
		else
		{
			_editorConfig = new();
		}
	}

	private void EnsureLanguageConfig()
	{
		Directory.CreateDirectory(_paths.LocalApplicationData);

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
			_languageConfig = TomlSerializer.Deserialize(File.ReadAllText(targetFile), SekaniTomlContext.Default.LanguageConfig)!;
		}
		catch
		{
			//TODO: report parse errors to user
			throw;
		}
	}

	internal SyntaxLookup GetSyntaxDataForLanguage(string file)
	{
		var language = _languageConfig.Languages.FirstOrDefault(p => p.FileTypeMatches(file));
		if (language is null) return new NoLanguage(); // No language configured for this file.
		return LocateSyntaxData(language.Name);
	}

	internal SyntaxLookup GetSyntaxDataByName(string name)
	{
		Console.WriteLine($"getting syntax data for name {name}");
		var language = _languageConfig.Languages.FirstOrDefault(p => p.NameMatches(name));
		if (language is null) return new NoLanguage();
		return LocateSyntaxData(language.Name);
	}

	internal LanguageServerLaunch? GetLanguageServerFor(string file)
	{
		var language = _languageConfig.Languages.FirstOrDefault(p => p.FileTypeMatches(file));
		if (language is null || language.LanguageServers.Count == 0) return null;

		var name = language.LanguageServers[0];
		if (!_languageConfig.ServerDefinitions.TryGetValue(name, out var value) ||
			value is not TomlTable server ||
			!server.TryGetValue("command", out var commandValue) ||
			commandValue is not string command ||
			string.IsNullOrWhiteSpace(command))
		{
			Console.WriteLine($"[lsp] language '{language.Name}' uses '{name}' but [language-server].{name} has no command");
			return null;
		}

		List<string> args = [];
		if (server.TryGetValue("args", out var argsValue) && argsValue is TomlArray argsArray)
			foreach (var arg in argsArray)
				if (arg is string s) args.Add(s);

		JsonElement? config = server.TryGetValue("config", out var configValue) && configValue is TomlTable configTable
			? TomlJson.ToJsonElement(configTable)
			: null;

		return new LanguageServerLaunch(name, command, args, language.Roots, language.Name, config);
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


	public Theme? GetTheme() => LoadTheme(_editorConfig.Theme);

	public Theme? GetDefaultTheme() => LoadTheme(DefaultThemeName);

	private static Theme? LoadTheme(string name)
	{
		name = name.Trim();
		if (name.EndsWith(".toml", StringComparison.OrdinalIgnoreCase))
			name = name[..^5];

		if (string.IsNullOrWhiteSpace(name))
			return null;

		var assembly = typeof(ConfigManager).Assembly;
		var targetResource = $"{ThemeResourcePrefix}{name}.toml";

		//TODO look in a standard theme collection including user config themes
		var resourceName = assembly.GetManifestResourceNames()
			.FirstOrDefault(r => string.Equals(r, targetResource, StringComparison.OrdinalIgnoreCase));

		if (resourceName is null)
			return null;

		using var stream = assembly.GetManifestResourceStream(resourceName);
		if (stream is null)
			return null;

		using var reader = new StreamReader(stream);
		var toml = reader.ReadToEnd();
		try
		{
			var config = TomlSerializer.Deserialize(toml, SekaniTomlContext.Default.ThemeConfig);
			return config is null ? null : ThemeResolver.Resolve(name, config);
		}
		catch
		{
			//TODO: report parse errors to user
			return null;
		}
	}
}
