using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Sekani.Integrations.LanguageServer;

[JsonSourceGenerationOptions(
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
	DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(InitializeParams))]
[JsonSerializable(typeof(InitializedNotificationParams))]
[JsonSerializable(typeof(InitializeResult))]
[JsonSerializable(typeof(DidOpenTextDocumentParams))]
[JsonSerializable(typeof(DidChangeTextDocumentParam))]
[JsonSerializable(typeof(VersionedTextDocumentIdentifier))]
[JsonSerializable(typeof(TextDocumentIdentifier))]
[JsonSerializable(typeof(RegistrationParams))]
[JsonSerializable(typeof(TextDocumentRegistrationOptions))]
[JsonSerializable(typeof(TextDocumentChangeRegistrationOptions))]
internal partial class LspJsonContext : JsonSerializerContext;

internal record InitializeParams
{
	public int ProcessId { get; set; }
	public ClientInfo? ClientInfo { get; set; }
	public string? Locale { get; set; }
	// public T? InitializationOptions { get; set; }
	public ClientCapabilities? Capabilities { get; set; }
	public WorkspaceFolder[]? WorkspaceFolders { get; set; }
}

internal record ClientInfo
{
	public string? Name { get; set; }
	public string? Version { get; set; }
}

internal record ClientCapabilities
{
	public TextDocumentClientCapabilities? TextDocument { get; set; }
}

internal record TextDocumentClientCapabilities
{
	public TextDocumentSyncClientCapabilities? Synchronization { get; set; }
}

internal record WorkspaceFolder
{
	public required Uri Uri { get; set; }
	public required string Name { get; set; }
}

internal record TextDocumentSyncClientCapabilities
{
	public bool? DynamicRegistration { get; set; }

	public bool? WillSave { get; set; }

	public bool? WillSaveWaitUntil { get; set; }

	public bool? DidSave { get; set; }
}

internal static class LSPMethod
{
	public const string Initialize = "initialize";
	public const string Initialized = "initialized";
	public const string Shutdown = "shutdown";
	public const string Exit = "exit";
	public const string DidOpen = "textDocument/didOpen";
	public const string DidChange = "textDocument/didChange";
	public const string RegisterCapability = "client/registerCapability";
	public const string UnregisterCapability = "client/unregister/Capability";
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
	public required MessageType Type { get; set; }
	public required string Message { get; set; }
}

internal record InitializeResult
{
	public required ServerCapabilities Capabilities { get; set; }
	public ServerInfo? ServerInfo { get; set; }
}

internal union TextDocumentSync(TextDocumentSyncOptions, TextDocumentSyncKind);

internal record ServerCapabilities
{
	public string? PositionEncodingKind { get; set; }
	public TextDocumentSync? TextDocumentSync { get; set; }
}

internal union MaybeBool<T>(bool, T);

internal record TextDocumentSyncOptions
{
	public bool? OpenClose { get; set; }
	public TextDocumentSyncKind? Change { get; set; }
	public bool? WillSave { get; set; }
	public bool? WillSaveWaitUntil { get; set; }
	public MaybeBool<SaveOptions>? Save { get; set; }
}

internal record SaveOptions
{
	public bool? IncludeText { get; set; }
}
public enum TextDocumentSyncKind
{
	None = 0,
	Full = 1,
	Incremental = 2
};

internal record ServerInfo
{
	public required string Name { get; set; }
	public string? Version { get; set; }
}

internal record InitializedNotificationParams;

internal record TextDocumentItem
{
	public Uri? Uri { get; set; }
	public string? LanguageId { get; set; }
	public int? Version { get; set; }
	public string? Text { get; set; }
}

internal record DidOpenTextDocumentParams
{
	public TextDocumentItem? TextDocument { get; set; }
}

internal record DidChangeTextDocumentParam
{
	public VersionedTextDocumentIdentifier? TextDocument { get; set; }
	public List<TextDocumentContentChangedEvent>? ContentChanges { get; set; }
}

internal record TextDocumentIdentifier
{
	public Uri? Uri { get; set; }
}

internal record VersionedTextDocumentIdentifier : TextDocumentIdentifier
{
	public int? Version { get; set; }
}

public union TextDocumentContentChangedEvent(TextDocumentContentChangeRangeEvent, TextDocumentContentChangeFullEvent);

public record TextDocumentContentChangeRangeEvent
{
	public required LSPTextRange Range { get; set; }

	public uint? RangeLength { get; set; }

	public required string Text { get; set; }
}

public record TextDocumentContentChangeFullEvent
{
	public required string Text { get; set; }
}

public record LSPTextRange
{
	public Position? Start { get; set; }
	public Position? End { get; set; }
}

public record Position
{
	public int? Line { get; set; }
	public int? Character { get; set; }
}

internal record RegistrationParams
{
	public required Registration[] Registrations { get; set; }
}

internal record Registration
{
	public required string Id { get; set; }
	public required string Method { get; set; }
	public JsonObject? RegisterOptions { get; set; }
}
internal record Registration<T>
{
	public required string Id { get; set; }
	public required T RegisterOptions { get; set; }
}

internal record UnregistrationParams
{
	public required Unregistration[] Unregisterations { get; set; }
}

internal record Unregistration
{
	public required string Id { get; set; }
	public required string Method { get; set; }
}

internal record TextDocumentRegistrationOptions
{
	public DocumentFilter[]? DocumentSelector { get; set; }
}
internal record TextDocumentChangeRegistrationOptions : TextDocumentRegistrationOptions
{
	public required TextDocumentSyncKind SyncKind { get; set; }
}

internal record DocumentFilter
{
	public string? Language { get; set; }
	public string? Scheme { get; set; }
	public string? Pattern { get; set; }
}
