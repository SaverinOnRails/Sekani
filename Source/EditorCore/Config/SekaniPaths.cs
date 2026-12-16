using Sekani.Integrations.TreeSitter;

namespace Sekani.EditorCore.Config;

internal sealed class SekaniPaths(string localApplicationData, string userApplicationData)
{
	public string LocalApplicationData => localApplicationData;
	public string UserApplicationData => userApplicationData;

	public string LanguagesConfig => Path.Join(localApplicationData, "languages.toml");

	public string TreeSitterSourceDir(string language) => Path.Join(localApplicationData, "sources", language);

	public string TreeSitterBuildDir(string language) => Path.Join(localApplicationData, "build", language);

	public string TreeSitterQueriesDir(string language) => Path.Join(localApplicationData, "queries", language);

	public string GrammarLibrary(string language)
	{
		var ext = OperatingSystem.IsWindows() ? ".dll" : OperatingSystem.IsMacOS() ? ".dylib" : ".so";
		return Path.Join(localApplicationData, "grammars", language + ext);
	}

	public SyntaxData SyntaxDataFor(string language) => new(
		GrammarLibrary(language),
		$"tree_sitter_{language.Replace('-', '_')}",
		Path.Join(TreeSitterQueriesDir(language), "highlights.scm"));
}
