using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sekani.Integrations.LanguageServer;


internal sealed class DefinitionResultClassifier : JsonTypeClassifierFactory<DefinitionResult>
{
	public override JsonTypeClassifier CreateJsonClassifier(
		JsonTypeClassifierContext context, JsonSerializerOptions options) => Classify;

	private static Type? Classify(ref Utf8JsonReader reader)
	{
		if (reader.TokenType == JsonTokenType.StartObject)
			return typeof(Location);

		if (reader.TokenType != JsonTokenType.StartArray)
			return null;

		var probe = reader;

		if (probe.Read() && probe.TokenType == JsonTokenType.StartObject)
		{
			while (probe.Read() && probe.TokenType == JsonTokenType.PropertyName)
			{
				if (probe.ValueTextEquals("targetUri"u8))
					return typeof(LocationLink[]);

				if (!probe.TrySkip())
					break;
			}
		}

		return typeof(Location[]);
	}
}
