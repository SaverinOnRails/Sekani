using System.Text.Json.Serialization;

namespace Sekani.Integrations.LanguageServer;

[JsonSourceGenerationOptions(
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
	DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(InitializedParams))]
[JsonSerializable(typeof(LogMessageParams))]
[JsonSerializable(typeof(InitializeResult))]
internal partial class LspJsonContext : JsonSerializerContext;

internal record InitializedParams
{
	[JsonPropertyName("processId")]
	public int ProcessId { get; set; }
	[JsonPropertyName("clientInfo")]
	public ClientInfo? ClientInfo { get; set; }
	[JsonPropertyName("locale")]
	public string? Locale { get; set; }

	// public T? InitializationOptions { get; set; }

	[JsonPropertyName("capabilities")]
	public ClientCapabilities? Capabilities { get; set; }
	[JsonPropertyName("workspaceFolders")]
	public WorkspaceFolder[]? WorkspaceFolders { get; set; }
}

internal record ClientInfo
{
	[JsonPropertyName("name")]
	public string? Name { get; set; }
	[JsonPropertyName("version")]
	public string? Version { get; set; }
}

internal record ClientCapabilities;

internal record WorkspaceFolder
{
	[JsonPropertyName("uri")]
	public required Uri Uri { get; set; }
	[JsonPropertyName("name")]
	public required string Name { get; set; }
}


internal static class LSPMethod
{
	public const string Initialize = "initialize";
	public const string Initialized = "initialized";
	public const string Shutdown = "shutdown";
	public const string Exit = "exit";
}

internal enum MessageType
{
	Error = 1,
	Warning = 2,
	Info = 3,
	Log = 4,
	Debug = 5,
}

internal record LogMessageParams
{
	[JsonPropertyName("type")]
	public required MessageType Type { get; set; }

	[JsonPropertyName("message")]
	public required string Message { get; set; }
}

internal record InitializeResult
{
	[JsonPropertyName("capabilities")]
	public required ServerCapabilities Capabilities { get; set; }

	[JsonPropertyName("serverInfo")]
	public ServerInfo? ServerInfo{ get; set; }
}

internal record ServerCapabilities;
internal record ServerInfo
{
	[JsonPropertyName("name")]
	public required string Name { get; set; }
	[JsonPropertyName("version")]
	public string? Version { get; set; }
}

internal record InitializedNotificationParams;
