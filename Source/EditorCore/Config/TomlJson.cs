using System.Buffers;
using System.Globalization;
using System.Text.Json;
using Tomlyn.Model;

namespace Sekani.EditorCore.Config;

internal static class TomlJson
{
	public static JsonElement ToJsonElement(TomlTable table)
	{
		var buffer = new ArrayBufferWriter<byte>();
		using (var writer = new Utf8JsonWriter(buffer))
		{
			WriteValue(writer, table);
		}
		using var document = JsonDocument.Parse(buffer.WrittenMemory);
		return document.RootElement.Clone();
	}

	private static void WriteValue(Utf8JsonWriter writer, object? value)
	{
		switch (value)
		{
			case null:
				writer.WriteNullValue();
				break;
			case TomlTable table:
				writer.WriteStartObject();
				foreach (var (key, item) in table)
				{
					writer.WritePropertyName(key);
					WriteValue(writer, item);
				}
				writer.WriteEndObject();
				break;
			case TomlTableArray tables:
				writer.WriteStartArray();
				foreach (var item in tables) WriteValue(writer, item);
				writer.WriteEndArray();
				break;
			case TomlArray array:
				writer.WriteStartArray();
				foreach (var item in array) WriteValue(writer, item);
				writer.WriteEndArray();
				break;
			case string s:
				writer.WriteStringValue(s);
				break;
			case bool b:
				writer.WriteBooleanValue(b);
				break;
			case long l:
				writer.WriteNumberValue(l);
				break;
			case int i:
				writer.WriteNumberValue(i);
				break;
			case ulong u:
				writer.WriteNumberValue(u);
				break;
			case double d:
				if (double.IsFinite(d)) writer.WriteNumberValue(d);
				else writer.WriteStringValue(d.ToString(CultureInfo.InvariantCulture));
				break;
			case float f:
				if (float.IsFinite(f)) writer.WriteNumberValue(f);
				else writer.WriteStringValue(f.ToString(CultureInfo.InvariantCulture));
				break;
			case decimal m:
				writer.WriteNumberValue(m);
				break;
			case DateTimeOffset dto:
				writer.WriteStringValue(dto);
				break;
			case DateTime dt:
				writer.WriteStringValue(dt);
				break;
			case DateOnly date:
				writer.WriteStringValue(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
				break;
			case TimeOnly time:
				writer.WriteStringValue(time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture));
				break;
			default:
				writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
				break;
		}
	}
}
