using Sekani.Integrations.TreeSitter;

namespace Sekani.EditorCore.Config;

internal sealed class SekaniPaths(string root)
{
	public string Root => root;

	public string LanguagesConfig => Path.Join(root, "languages.toml");

	public string SourceDir(string language) => Path.Join(root, "sources", language);

	public string BuildDir(string language) => Path.Join(root, "build", language);

	public string QueriesDir(string language) => Path.Join(root, "queries", language);

	public string GrammarLibrary(string language)
	{
		var ext = OperatingSystem.IsWindows() ? ".dll" : OperatingSystem.IsMacOS() ? ".dylib" : ".so";
		return Path.Join(root, "grammars", language + ext);
	}

	public SyntaxData SyntaxDataFor(string language) => new(
		GrammarLibrary(language),
		$"tree_sitter_{language.Replace('-', '_')}",
		Path.Join(QueriesDir(language), "highlights.scm"));
}
