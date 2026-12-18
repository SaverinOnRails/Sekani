using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sekani.EditorCore.Config;

internal sealed class TreeSitterManifest
{
	public List<TreeSitterManifestGrammar> Grammars { get; init; } = [];

	public static TreeSitterManifest? TryLoad(string repoRoot)
	{
		var file = Path.Join(repoRoot, "tree-sitter.json");
		if (!File.Exists(file)) return null;
		return JsonSerializer.Deserialize(File.ReadAllText(file), TreeSitterJsonContext.Default.TreeSitterManifest);
	}

	public TreeSitterManifestGrammar? Find(string name) =>
		Grammars.FirstOrDefault(g => g.Name == name) ?? (Grammars.Count == 1 ? Grammars[0] : null);
}

internal sealed class TreeSitterManifestGrammar
{
	public string Name { get; init; } = "";

	public string Path { get; init; } = ".";

	public JsonElement? Highlights { get; init; }

	public JsonElement? Injections { get; init; }

	public JsonElement? Locals { get; init; }

	public IEnumerable<(string Kind, IReadOnlyList<string> Files)> Queries()
	{
		if (Highlights is { } highlights) yield return ("highlights", Flatten(highlights));
		if (Injections is { } injections) yield return ("injections", Flatten(injections));
		if (Locals is { } locals) yield return ("locals", Flatten(locals));
	}

	private static IReadOnlyList<string> Flatten(JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.String => [value.GetString()!],
		JsonValueKind.Array => [.. value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!)],
		_ => [],
	};
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.KebabCaseLower)]
[JsonSerializable(typeof(TreeSitterManifest))]
internal partial class TreeSitterJsonContext : JsonSerializerContext;
