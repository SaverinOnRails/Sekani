using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Sekani.Integrations.LanguageServer;

[JsonSourceGenerationOptions(
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
	DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
	Converters = [typeof(LspUriConverter)])]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(StreamJsonRpc.RequestId))]
[JsonSerializable(typeof(InitializeParams))]
[JsonSerializable(typeof(DefinitionResult))]
[JsonSerializable(typeof(InitializedNotificationParams))]
[JsonSerializable(typeof(InitializeResult))]
[JsonSerializable(typeof(DefinitionRegistrationOptions))]
[JsonSerializable(typeof(DidOpenTextDocumentParams))]
[JsonSerializable(typeof(DidCloseTextDocumentParams))]
[JsonSerializable(typeof(DefinitionParams))]
[JsonSerializable(typeof(ReferenceParams))]
[JsonSerializable(typeof(HoverParams))]
[JsonSerializable(typeof(Hover))]
[JsonSerializable(typeof(HoverRegistrationOptions))]
[JsonSerializable(typeof(ReferenceContext))]
[JsonSerializable(typeof(ReferenceRegistrationOptions))]
[JsonSerializable(typeof(ReferenceClientCapabilities))]
[JsonSerializable(typeof(Location[]))]
[JsonSerializable(typeof(DidChangeTextDocumentParam))]
[JsonSerializable(typeof(PublishDiagnosticsParams))]
[JsonSerializable(typeof(DiagnosticRegistrationOptions))]
[JsonSerializable(typeof(DocumentDiagnosticParams))]
[JsonSerializable(typeof(DocumentDiagnosticReport))]
[JsonSerializable(typeof(TextDocumentItem))]
[JsonSerializable(typeof(Diagnostic))]
[JsonSerializable(typeof(LSPTextRange))]
[JsonSerializable(typeof(LSPTextPosition))]
[JsonSerializable(typeof(CodeDescription))]
[JsonSerializable(typeof(DiagnosticRelatedInformation))]
[JsonSerializable(typeof(Location))]
[JsonSerializable(typeof(LocationLink))]
[JsonSerializable(typeof(DiagnosticSeverity))]
[JsonSerializable(typeof(DiagnosticTag))]
[JsonSerializable(typeof(VersionedTextDocumentIdentifier))]
[JsonSerializable(typeof(TextDocumentIdentifier))]
[JsonSerializable(typeof(RegistrationParams))]
[JsonSerializable(typeof(TextDocumentRegistrationOptions))]
[JsonSerializable(typeof(TextDocumentChangeRegistrationOptions))]
[JsonSerializable(typeof(CompletionClientCapabilities))]
[JsonSerializable(typeof(CompletionItemClientCapabilities))]
[JsonSerializable(typeof(CompletionItemTagSupport))]
[JsonSerializable(typeof(CompletionItemResolveSupport))]
[JsonSerializable(typeof(InsertTextModeSupport))]
[JsonSerializable(typeof(CompletionItemKindSupport))]
[JsonSerializable(typeof(CompletionListClientCapabilities))]
[JsonSerializable(typeof(CompletionItemTag))]
[JsonSerializable(typeof(InsertTextMode))]
[JsonSerializable(typeof(CompletionItemKind))]
[JsonSerializable(typeof(IWorkDoneProgressOptions))]
[JsonSerializable(typeof(CompletionOptions))]
[JsonSerializable(typeof(CompletionItemOptions))]
[JsonSerializable(typeof(CompletionRegistrationOptions))]
[JsonSerializable(typeof(CompletionList))]
[JsonSerializable(typeof(CompletionItemDefaults))]
[JsonSerializable(typeof(InsertReplaceRange))]
[JsonSerializable(typeof(CompletionItemEditRange))]
[JsonSerializable(typeof(InsertTextFormat))]
[JsonSerializable(typeof(CompletionItem))]
[JsonSerializable(typeof(CompletionItemLabelDetails))]
[JsonSerializable(typeof(CompletionItemDocumentation))]
[JsonSerializable(typeof(CompletionItemTextEdit))]
[JsonSerializable(typeof(TextEdit))]
[JsonSerializable(typeof(InsertReplaceEdit))]
[JsonSerializable(typeof(MarkupContent))]
[JsonSerializable(typeof(LSPCommand))]
[JsonSerializable(typeof(ProgressToken))]
[JsonSerializable(typeof(DefinitionClientCapabilities))]
[JsonSerializable(typeof(CompletionTriggerKind))]
[JsonSerializable(typeof(CompletionContext))]
[JsonSerializable(typeof(CompletionParams))]
[JsonSerializable(typeof(CompletionResult))]
[JsonSerializable(typeof(WorkspaceClientCapabilities))]
[JsonSerializable(typeof(DidChangeConfigurationClientCapabilities))]
[JsonSerializable(typeof(DidChangeConfigurationParams))]
[JsonSerializable(typeof(ConfigurationParams))]
[JsonSerializable(typeof(ConfigurationItem))]
internal partial class LspJsonContext : JsonSerializerContext;

internal record InitializeParams
{
	public int ProcessId { get; set; }
	public ClientInfo? ClientInfo { get; set; }
	public string? Locale { get; set; }
	public JsonElement? InitializationOptions { get; set; }
	public Uri? RootUri { get; set; }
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
	public WorkspaceClientCapabilities? Workspace { get; set; }
	public TextDocumentClientCapabilities? TextDocument { get; set; }
}

internal record WorkspaceClientCapabilities
{
	public bool? Configuration { get; set; }
	public DidChangeConfigurationClientCapabilities? DidChangeConfiguration { get; set; }
	public DiagnosticWorkspaceClientCapabilities? Diagnostics { get; set; }
}

internal record DiagnosticWorkspaceClientCapabilities
{
	public bool? RefreshSupport { get; set; }
}

internal record DefinitionClientCapabilities
{
	public bool? DynamicRegistration { get; set; }
	public bool? LinkSupport { get; set; }
}
internal record DefinitionParams : ITextDocumentPositionParams, IWorkDoneProgressParams, IPartialResultParams
{
	public required TextDocumentIdentifier TextDocument { get; set; }
	public required LSPTextPosition Position { get; set; }
	public ProgressToken? WorkDoneToken { get; set; }
	public ProgressToken? PartialResultToken { get; set; }
}
internal record DefinitionRegistrationOptions : IWorkDoneProgressOptions, ITextDocumentRegistrationOptions
{
	public bool? WorkDoneProgress { get; set; }
	public DocumentFilter[]? DocumentSelector { get; set; }
}

internal record ReferenceClientCapabilities
{
	public bool? DynamicRegistration { get; set; }
}

internal record ReferenceContext
{
	public required bool IncludeDeclaration { get; set; }
}

internal record ReferenceParams : ITextDocumentPositionParams, IWorkDoneProgressParams, IPartialResultParams
{
	public required TextDocumentIdentifier TextDocument { get; set; }
	public required LSPTextPosition Position { get; set; }
	public required ReferenceContext Context { get; set; }
	public ProgressToken? WorkDoneToken { get; set; }
	public ProgressToken? PartialResultToken { get; set; }
}

internal record ReferenceOptions : IWorkDoneProgressOptions
{
	public bool? WorkDoneProgress { get; set; }
}

internal record ReferenceRegistrationOptions : IWorkDoneProgressOptions, ITextDocumentRegistrationOptions
{
	public bool? WorkDoneProgress { get; set; }
	public DocumentFilter[]? DocumentSelector { get; set; }
}

internal record HoverClientCapabilities
{
	public bool? DynamicRegistration { get; set; }
	public string[]? ContentFormat { get; set; }
}

internal record HoverParams : ITextDocumentPositionParams
{
	public required TextDocumentIdentifier TextDocument { get; set; }
	public required LSPTextPosition Position { get; set; }
}

internal record HoverOptions : IWorkDoneProgressOptions
{
	public bool? WorkDoneProgress { get; set; }
}

internal record HoverRegistrationOptions : HoverOptions, ITextDocumentRegistrationOptions
{
	public DocumentFilter[]? DocumentSelector { get; set; }
}

internal record Hover
{
	public required JsonElement Contents { get; set; }

	public LSPTextRange? Range { get; set; }
}

public readonly record struct HoverResponse(string Content, LSPTextRange? Range);


internal interface TextDocumentRegsitrationOptions
{
}

internal record DidChangeConfigurationClientCapabilities
{
	public bool? DynamicRegistration { get; set; }
}

internal record DidChangeConfigurationParams
{
	public required JsonElement Settings { get; set; }
}

internal record ConfigurationParams
{
	public required ConfigurationItem[] Items { get; set; }
}

internal record ConfigurationItem
{
	public string? ScopeUri { get; set; }
	public string? Section { get; set; }
}

internal record TextDocumentClientCapabilities
{
	public TextDocumentSyncClientCapabilities? Synchronization { get; set; }
	public PublishDiagnosticsClientCapabilities? PublishDiagnostics { get; set; }
	public CompletionClientCapabilities? Completion { get; set; }
	public DefinitionClientCapabilities? Definition { get; set; }
	public ReferenceClientCapabilities? References { get; set; }
	public HoverClientCapabilities? Hover { get; set; }
	public DiagnosticClientCapabilities? Diagnostic { get; set; }
}

internal record PublishDiagnosticsClientCapabilities
{
	public bool? RelatedInformation { get; set; }
	public DiagnosticTagSupport? TagSupport { get; set; }
	public bool? VersionSupport { get; set; }
	public bool? CodeDescriptionSupport { get; set; }
	public bool? DataSupport { get; set; }
}

internal record DiagnosticTagSupport
{
	public DiagnosticTag[]? ValueSet { get; set; }
}

public enum DiagnosticTag
{
	Unnecessary = 1,
	Deprecated = 2,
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
	public const string DidClose = "textDocument/didClose";
	public const string DidChange = "textDocument/didChange";
	public const string Completion = "textDocument/completion";
	public const string Definition = "textDocument/definition";
	public const string References = "textDocument/references";
	public const string Hover = "textDocument/hover";
	public const string PublishDiagnostics = "textDocument/publishDiagnostics";
	public const string Diagnostic = "textDocument/diagnostic";
	public const string DiagnosticRefresh = "workspace/diagnostic/refresh";
	public const string RegisterCapability = "client/registerCapability";
	public const string WorkspaceConfiguration = "workspace/configuration";
	public const string DidChangeConfiguration = "workspace/didChangeConfiguration";
	public const string UnregisterCapability = "client/unregisterCapability";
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

internal union CompletionResult(CompletionItem[], CompletionList);

[JsonUnion(TypeClassifier = typeof(DefinitionResultClassifier))]
internal union DefinitionResult(Location, Location[], LocationLink[]);

internal record ServerCapabilities
{
	public string? PositionEncoding { get; set; }
	public TextDocumentSync? TextDocumentSync { get; set; }
	public CompletionOptions? CompletionProvider { get; set; }
	public MaybeBool<DefinitionOptions>? DefinitionProvider { get; set; }
	public MaybeBool<ReferenceOptions>? ReferencesProvider { get; set; }
	public MaybeBool<HoverOptions>? HoverProvider { get; set; }
	public DiagnosticOptions? DiagnosticProvider { get; set; }

}
internal record DefinitionOptions : IWorkDoneProgressOptions
{
	public bool? WorkDoneProgress { get; set; }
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

internal record DidCloseTextDocumentParams
{
	public TextDocumentIdentifier? TextDocument { get; set; }
}

internal record DidChangeTextDocumentParam
{
	public VersionedTextDocumentIdentifier? TextDocument { get; set; }
	public List<TextDocumentContentChangedEvent>? ContentChanges { get; set; }
}

internal record DiagnosticClientCapabilities
{
	public bool? DynamicRegistration { get; set; }
}

internal record DiagnosticOptions : IWorkDoneProgressOptions
{
	public string? Identifier { get; set; }
	public bool? WorkDoneProgress { get; set; }
}

internal record DiagnosticRegistrationOptions : DiagnosticOptions, ITextDocumentRegistrationOptions
{
	public DocumentFilter[]? DocumentSelector { get; set; }
}

internal record DocumentDiagnosticParams
{
	public required TextDocumentIdentifier TextDocument { get; set; }
	public string? Identifier { get; set; }
}

internal record DocumentDiagnosticReport
{
	public Diagnostic[]? Items { get; set; }
}

internal record PublishDiagnosticsParams
{
	public required Uri Uri { get; set; }
	public int? Version { get; set; }
	public required Diagnostic[] Diagnostics { get; set; }
}

public record Diagnostic
{
	public required LSPTextRange Range { get; set; }
	public DiagnosticSeverity? Severity { get; set; }
	public JsonNode? Code { get; set; }
	public CodeDescription? CodeDescription { get; set; }
	public string? Source { get; set; }
	public required string Message { get; set; }
	public DiagnosticTag[]? Tags { get; set; }
	public DiagnosticRelatedInformation[]? RelatedInformation { get; set; }
	public JsonNode? Data { get; set; }
}

public enum DiagnosticSeverity
{
	Error = 1,
	Warning = 2,
	Information = 3,
	Hint = 4,
}

public record CodeDescription
{
	public required Uri Href { get; set; }
}

public record DiagnosticRelatedInformation
{
	public required Location Location { get; set; }
	public required string Message { get; set; }
}

public record Location
{
	public required Uri Uri { get; set; }
	public required LSPTextRange Range { get; set; }
}

internal record LocationLink
{
	public LSPTextRange? OriginSelectionRange { get; set; }
	public required Uri TargetUri { get; set; }
	public required LSPTextRange TargetRange { get; set; }
	public required LSPTextRange TargetSelectionRange { get; set; }
}

public readonly record struct LspLocation(Uri Uri, LSPTextRange Range);

public record LSPTextRange
{
	public required LSPTextPosition Start { get; set; }
	public required LSPTextPosition End { get; set; }
}

internal record TextDocumentIdentifier
{
	public Uri? Uri { get; set; }
}

internal record VersionedTextDocumentIdentifier : TextDocumentIdentifier
{
	public int? Version { get; set; }
}

[JsonUnion(TypeClassifier = typeof(JsonUnionTypeStructuralClassifier))]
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

public record LSPTextPosition
{
	public required int Line { get; set; }
	public required int Character { get; set; }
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

internal interface ITextDocumentRegistrationOptions
{
	public DocumentFilter[]? DocumentSelector { get; set; }
}
internal record TextDocumentRegistrationOptions : ITextDocumentRegistrationOptions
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

internal record CompletionClientCapabilities
{
	public bool? DynamicRegistration { get; set; }
	public CompletionItemClientCapabilities? CompletionItem { get; set; }
	public CompletionItemKindSupport? CompletionItemKind { get; set; }
	public bool? ContextSupport { get; set; }
	public InsertTextMode? InsertTextMode { get; set; }
	public CompletionListClientCapabilities? CompletionList { get; set; }
}

internal record CompletionItemClientCapabilities
{
	public bool? SnippetSupport { get; set; }
	public bool? CommitCharactersSupport { get; set; }
	public string[]? DocumentationFormat { get; set; }
	public bool? DeprecatedSupport { get; set; }
	public bool? PreselectSupport { get; set; }
	public CompletionItemTagSupport? TagSupport { get; set; }
	public bool? InsertReplaceSupport { get; set; }
	public CompletionItemResolveSupport? ResolveSupport { get; set; }
	public InsertTextModeSupport? InsertTextModeSupport { get; set; }
	public bool? LabelDetailsSupport { get; set; }
}

internal record CompletionItemTagSupport
{
	public required CompletionItemTag[] ValueSet { get; set; }
}

internal record CompletionItemResolveSupport
{
	public required string[] Properties { get; set; }
}

internal record InsertTextModeSupport
{
	public required InsertTextMode[] ValueSet { get; set; }
}

internal record CompletionItemKindSupport
{
	public CompletionItemKind[]? ValueSet { get; set; }
}

internal record CompletionListClientCapabilities
{
	public string[]? ItemDefaults { get; set; }
}

internal static class MarkupKind
{
	public const string PlainText = "plaintext";
	public const string Markdown = "markdown";
}

public enum CompletionItemTag
{
	Deprecated = 1,
}

public enum InsertTextMode
{
	AsIs = 1,
	AdjustIndentation = 2,
}

public enum CompletionItemKind
{
	Text = 1,
	Method = 2,
	Function = 3,
	Constructor = 4,
	Field = 5,
	Variable = 6,
	Class = 7,
	Interface = 8,
	Module = 9,
	Property = 10,
	Unit = 11,
	Value = 12,
	Enum = 13,
	Keyword = 14,
	Snippet = 15,
	Color = 16,
	File = 17,
	Reference = 18,
	Folder = 19,
	EnumMember = 20,
	Constant = 21,
	Struct = 22,
	Event = 23,
	Operator = 24,
	TypeParameter = 25,
}

internal interface IWorkDoneProgressOptions
{
	public bool? WorkDoneProgress { get; set; }
}

internal record CompletionOptions : IWorkDoneProgressOptions
{
	public string[]? TriggerCharacters { get; set; }
	public string[]? AllCommitCharacters { get; set; }
	public bool? ResolveProvider { get; set; }
	public CompletionItemOptions? CompletionItem { get; set; }
	public bool? WorkDoneProgress { get; set; }
}

internal record CompletionItemOptions
{
	public bool? LabelDetailsSupport { get; set; }
}

internal record CompletionRegistrationOptions : CompletionOptions, ITextDocumentRegistrationOptions
{
	public DocumentFilter[]? DocumentSelector { get; set; }
}

internal record CompletionList
{
	public required bool IsIncomplete { get; set; }
	public CompletionItemDefaults? ItemDefaults { get; set; }
	public required CompletionItem[] Items { get; set; }
}

internal record CompletionItemDefaults
{
	public string[]? CommitCharacters { get; set; }
	public CompletionItemEditRange? EditRange { get; set; }
	public InsertTextFormat? InsertTextFormat { get; set; }
	public InsertTextMode? InsertTextMode { get; set; }
	public JsonNode? Data { get; set; }
}

[JsonUnion(TypeClassifier = typeof(JsonUnionTypeStructuralClassifier))]
internal union CompletionItemEditRange(LSPTextRange, InsertReplaceRange);

public record InsertReplaceRange
{
	public required LSPTextRange Insert { get; set; }
	public required LSPTextRange Replace { get; set; }
}

public enum InsertTextFormat
{
	PlainText = 1,
	Snippet = 2,
}

public union CompletionItemDocumentation(string, MarkupContent);

[JsonUnion(TypeClassifier = typeof(JsonUnionTypeStructuralClassifier))]
public union CompletionItemTextEdit(TextEdit, InsertReplaceEdit);

public record CompletionItem
{
	public required string Label { get; set; }
	public CompletionItemLabelDetails? LabelDetails { get; set; }
	public CompletionItemKind? Kind { get; set; }
	public CompletionItemTag[]? Tags { get; set; }
	public string? Detail { get; set; }
	public CompletionItemDocumentation? Documentation { get; set; }
	public bool? Deprecated { get; set; }
	public bool? Preselect { get; set; }
	public string? SortText { get; set; }
	public string? FilterText { get; set; }
	public string? InsertText { get; set; }
	public InsertTextFormat? InsertTextFormat { get; set; }
	public InsertTextMode? InsertTextMode { get; set; }
	public CompletionItemTextEdit? TextEdit { get; set; }
	public string? TextEditText { get; set; }
	public TextEdit[]? AdditionalTextEdits { get; set; }
	public string[]? CommitCharacters { get; set; }
	public LSPCommand? Command { get; set; }
	public JsonNode? Data { get; set; }
}

public record CompletionItemLabelDetails
{
	public string? Detail { get; set; }
	public string? Description { get; set; }
}

public record TextEdit
{
	public required LSPTextRange Range { get; set; }
	public required string NewText { get; set; }
}

public record InsertReplaceEdit
{
	public required string NewText { get; set; }
	public required LSPTextRange Insert { get; set; }
	public required LSPTextRange Replace { get; set; }
}

public record MarkupContent
{
	public required string Kind { get; set; }
	public required string Value { get; set; }
}

public record LSPCommand
{
	public required string Title { get; set; }
	[JsonPropertyName("command")]
	public required string CommandId { get; set; }
	public JsonNode[]? Arguments { get; set; }
}

internal union ProgressToken(int, string);

internal enum CompletionTriggerKind
{
	Invoked = 1,
	TriggerCharacter = 2,
	TriggerForIncompleteCompletions = 3,
}

internal interface ITextDocumentPositionParams
{
	public TextDocumentIdentifier TextDocument { get; set; }
	public LSPTextPosition Position { get; set; }
}

internal interface IWorkDoneProgressParams
{
	public ProgressToken? WorkDoneToken { get; set; }
}

internal interface IPartialResultParams
{
	public ProgressToken? PartialResultToken { get; set; }
}

internal record CompletionContext
{
	public required CompletionTriggerKind TriggerKind { get; set; }
	public string? TriggerCharacter { get; set; }
}

internal record CompletionParams : ITextDocumentPositionParams, IWorkDoneProgressParams, IPartialResultParams
{
	public required TextDocumentIdentifier TextDocument { get; set; }
	public required LSPTextPosition Position { get; set; }
	public ProgressToken? WorkDoneToken { get; set; }
	public ProgressToken? PartialResultToken { get; set; }
	public CompletionContext? Context { get; set; }
}

internal sealed class LspUriConverter : JsonConverter<Uri>
{
	public override Uri Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
		new(reader.GetString()!);

	public override void Write(Utf8JsonWriter writer, Uri value, JsonSerializerOptions options) =>
		writer.WriteStringValue(value.IsAbsoluteUri ? value.AbsoluteUri : value.OriginalString);
}
