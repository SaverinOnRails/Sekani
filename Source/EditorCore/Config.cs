namespace Sekani.EditorCore;

public sealed class ConfigManager
{
	private readonly string localApplicationDataFolder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

	public ConfigManager()
	{
		EnsureLanguageConfig();
	}

	public void EnsureLanguageConfig()
	{
		var configDir = Path.Join(localApplicationDataFolder, "Sekani");
		Directory.CreateDirectory(configDir);

		var targetFile = Path.Join(configDir, "languages.toml");
		if (File.Exists(targetFile))
			return;

		using var source = typeof(ConfigManager).Assembly.GetManifestResourceStream("Sekani.EditorCore.Assets.languages.toml")
			?? throw new InvalidOperationException("Embedded language configuration was not found.");
		using var destination = new FileStream(targetFile, FileMode.CreateNew, FileAccess.Write);
		source.CopyTo(destination);
	}
}
