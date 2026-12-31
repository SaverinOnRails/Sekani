using System.Buffers;
using System.Text.Json;
using System.Threading.Channels;
using StreamJsonRpc;
using Microsoft.Extensions.FileSystemGlobbing;
using System.Collections.Concurrent;

namespace Sekani.Integrations.LanguageServer;

public sealed class LSPClient
{
	private string _workspaceRoot;
	private LSPProcess _process;
	private LSPConnection _connection;
	public bool Active { get; private set; } = false;
	private ServerCapabilities? _serverCapabilities = null;
	private TextDocumentSyncOptions? _resolvedTextDocumentSyncOptions { get; set; }
	private Dictionary<string, int> FileVersion = [];
	private readonly Channel<Func<Task>> _notifications =
			Channel.CreateUnbounded<Func<Task>>(new UnboundedChannelOptions { SingleReader = true });
	private readonly Task _pump;
	private readonly TaskCompletionSource _firstRegistration = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private static readonly ConcurrentDictionary<string, Matcher> Matchers = new();


	public static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

	public bool Ready => _ready;
	private volatile bool _ready;

	public event Action? Exited;

	public event Action? StatusChanged;

	private volatile bool _initFinished;
	private volatile bool _disconnected;

	public int? ProcessId { get; }

	public LspClientStatus Status
	{
		get
		{
			if (_disconnected || _process.HasExited) return LspClientStatus.Inactive;
			if (_ready) return LspClientStatus.Running;
			if (_initFinished && !Active) return LspClientStatus.Inactive;
			return LspClientStatus.Starting;
		}
	}

	//Dynamic Registrations
	private readonly Lock _registrationsLock = new();
	private List<Registration<TextDocumentRegistrationOptions>> _textDocumentDidOpenDynamicRegistrations = [];
	private List<Registration<TextDocumentChangeRegistrationOptions>> _textDocumentDidChangeDynamicRegistrations = [];
	private List<Registration<CompletionRegistrationOptions>> _completionDynamicRegistrations = [];
	private List<Registration<DefinitionRegistrationOptions>> _definitionRegsitrationOptions = [];
	private List<Registration<ReferenceRegistrationOptions>> _referenceRegistrationOptions = [];
	private List<Registration<HoverRegistrationOptions>> _hoverRegistrationOptions = [];
	private List<Registration<DiagnosticRegistrationOptions>> _diagnosticRegistrationOptions = [];


	//Push and Pull Diagnostics
	public event Action<Uri>? DiagnosticsChanged;
	private const string PushSource = "push";
	private static readonly TimeSpan PullDelay = TimeSpan.FromMilliseconds(250);
	private readonly Lock _diagnosticsLock = new();
	private readonly Dictionary<Uri, Dictionary<string, Diagnostic[]>> _diagnosticSources = [];
	private readonly ConcurrentDictionary<Uri, IReadOnlyList<Diagnostic>> _diagnostics = [];
	private readonly Dictionary<string, CancellationTokenSource> _pulls = [];

	//Completions
	public event Action<Uri>? CompletionsChanged;
	private readonly ConcurrentDictionary<Uri, LSPCompletionContext> _completions = [];
	private readonly Lock _completionLock = new();
	private CompletionRequest? _activeCompletion;
	private CompletionRequest? _queuedCompletion;

	private sealed record CompletionRequest(Uri Uri, CompletionParams Params)
	{
		public CancellationTokenSource Cts { get; } = new();
	}
	private readonly JsonElement? _config;

	public LSPClient(string workspaceRoot, string serverProgram, IReadOnlyList<string> serverArguments, JsonElement? config = null)
	{
		_workspaceRoot = workspaceRoot;
		_config = config;
		//Console.WriteLine($"LSP json config {_config}");
		_process = new(serverProgram, serverArguments, workspaceRoot);
		ProcessId = _process.Id;

		_connection = _process.Connection;
		_connection.OnNotification<LogMessageParams>("window/logMessage", OnLogMessage);

		//Requests
		_connection.OnNotification<RegistrationParams>(LSPMethod.RegisterCapability, OnRegisterCapability);
		_connection.OnNotification<PublishDiagnosticsParams>(LSPMethod.PublishDiagnostics, OnPublishDiagnostics);
		_connection.OnRequest<ConfigurationParams, JsonElement>(LSPMethod.WorkspaceConfiguration, OnWorkspaceConfiguration);
		_connection.OnRequest(LSPMethod.DiagnosticRefresh, PullOpenDocuments);
		_connection.StartListening();
		_connection.Disconnected += Disconnected;

		_pump = PumpNotificationsAsync(InitAsync());

	}

	private JsonElement OnWorkspaceConfiguration(ConfigurationParams @params)
	{
		var buffer = new ArrayBufferWriter<byte>();
		using (var writer = new Utf8JsonWriter(buffer))
		{
			writer.WriteStartArray();
			foreach (var item in @params.Items)
			{
				if (FindConfigSection(_config, item.Section) is { } section) section.WriteTo(writer);
				else writer.WriteNullValue();
			}
			writer.WriteEndArray();
		}
		using var document = JsonDocument.Parse(buffer.WrittenMemory);
		return document.RootElement.Clone();
	}

	private static JsonElement? FindConfigSection(JsonElement? config, string? section)
	{
		if (config is not { } node) return null;
		if (string.IsNullOrEmpty(section)) return node;
		foreach (var part in section.Split('.'))
		{
			if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(part, out node))
				return null;
		}
		return node;
	}

	private void OnPublishDiagnostics(PublishDiagnosticsParams @params) =>
		SetDiagnostics(@params.Uri, PushSource, @params.Diagnostics);

	private void SetDiagnostics(Uri uri, string source, Diagnostic[] items, CancellationToken ct = default)
	{
		lock (_diagnosticsLock)
		{
			if (ct.IsCancellationRequested) return;
			if (!_diagnosticSources.TryGetValue(uri, out var sources))
				_diagnosticSources[uri] = sources = [];
			sources[source] = items;
			_diagnostics[uri] = [.. sources.Values.SelectMany(d => d)];
		}
		DiagnosticsChanged?.Invoke(uri);
	}

	private void ClearPulledDiagnostics(Uri uri)
	{
		lock (_diagnosticsLock)
		{
			if (!_diagnosticSources.TryGetValue(uri, out var sources)) return;
			foreach (var source in sources.Keys.Where(s => s != PushSource).ToList())
				sources.Remove(source);
			_diagnostics[uri] = [.. sources.Values.SelectMany(d => d)];
		}
		DiagnosticsChanged?.Invoke(uri);
	}

	private void PullOpenDocuments() =>
		_notifications.Writer.TryWrite(() =>
		{
			foreach (var path in FileVersion.Keys) SchedulePull(path);
			return Task.CompletedTask;
		});

	private void SchedulePull(string path)
	{
		CancelPull(path);
		var identifiers = DiagnosticIdentifiers(path);
		if (identifiers.Count == 0) return;

		var cts = _pulls[path] = new();
		_ = PullDiagnosticsAsync(new Uri(path), identifiers, cts.Token);
	}

	private void CancelPull(string path)
	{
		if (_pulls.Remove(path, out var cts)) cts.Cancel();
	}

	private async Task PullDiagnosticsAsync(Uri uri, HashSet<string?> identifiers, CancellationToken ct)
	{
		try
		{
			await Task.Delay(PullDelay, ct);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		await Task.WhenAll(identifiers.Select(identifier => PullDiagnosticsAsync(uri, identifier, ct)));
	}

	private async Task PullDiagnosticsAsync(Uri uri, string? identifier, CancellationToken ct)
	{
		var @params = new DocumentDiagnosticParams
		{
			TextDocument = new() { Uri = uri },
			Identifier = identifier,
		};
		var report = await EnqueueRequestAsync<DocumentDiagnosticParams, DocumentDiagnosticReport>(LSPMethod.Diagnostic, @params, ct);
		if (report?.Items is { } items)
			SetDiagnostics(uri, $"pull:{identifier}", items, ct);
	}

	private HashSet<string?> DiagnosticIdentifiers(string path)
	{
		var identifiers = new HashSet<string?>();
		lock (_registrationsLock)
		{
			foreach (var registration in _diagnosticRegistrationOptions)
			{
				if (MatchesSelector(registration.RegisterOptions.DocumentSelector, path))
					identifiers.Add(registration.RegisterOptions.Identifier);
			}
		}
		if (_serverCapabilities?.DiagnosticProvider is { } provider)
			identifiers.Add(provider.Identifier);
		return identifiers;
	}

	public IReadOnlyList<Diagnostic> GetDiagnostics(Uri uri)
	{
		return _diagnostics.TryGetValue(uri, out IReadOnlyList<Diagnostic>? diagnostics) && diagnostics is not null
			? diagnostics
			: [];
	}
	public LSPCompletionContext? GetCompletions(Uri uri)
	{
		return _completions.TryGetValue(uri, out LSPCompletionContext? completionContext) && completionContext is not null
			? completionContext
			: null;
	}

	public void ClearCompletions(Uri uri)
	{
		lock (_completionLock)
		{
			if (_activeCompletion?.Uri == uri) CancelActiveCompletion();
			_completions.TryRemove(uri, out _);
		}
	}

	private void CancelActiveCompletion()
	{
		_activeCompletion?.Cts.Cancel();
		_activeCompletion = null;
		_queuedCompletion = null;
	}

	private void OnRegisterCapability(RegistrationParams @params)
	{
		lock (_registrationsLock)
		{
			for (int i = 0; i < @params.Registrations.Length; i++)
			{
				var registration = @params.Registrations[i];
				if (registration.Method == LSPMethod.DidOpen)
				{
					var registerOptions = JsonSerializer.Deserialize(registration.RegisterOptions, LspJsonContext.Default.TextDocumentRegistrationOptions);
					_textDocumentDidOpenDynamicRegistrations.Add(new() { Id = registration.Id, RegisterOptions = registerOptions! });
				}
				else if (registration.Method == LSPMethod.DidChange)
				{
					var registerOptions = JsonSerializer.Deserialize(registration.RegisterOptions, LspJsonContext.Default.TextDocumentChangeRegistrationOptions);
					_textDocumentDidChangeDynamicRegistrations.Add(new() { Id = registration.Id, RegisterOptions = registerOptions! });
				}
				else if (registration.Method == LSPMethod.Completion)
				{
					var registerOptions = JsonSerializer.Deserialize(registration.RegisterOptions, LspJsonContext.Default.CompletionRegistrationOptions);
					_completionDynamicRegistrations.Add(new() { Id = registration.Id, RegisterOptions = registerOptions! });
				}
				else if (registration.Method == LSPMethod.Definition)
				{
					var registerOptions = JsonSerializer.Deserialize(registration.RegisterOptions, LspJsonContext.Default.DefinitionRegistrationOptions);
					_definitionRegsitrationOptions.Add(new() { Id = registration.Id, RegisterOptions = registerOptions! });
				}
				else if (registration.Method == LSPMethod.References)
				{
					var registerOptions = JsonSerializer.Deserialize(registration.RegisterOptions, LspJsonContext.Default.ReferenceRegistrationOptions);
					_referenceRegistrationOptions.Add(new() { Id = registration.Id, RegisterOptions = registerOptions! });
				}
				else if (registration.Method == LSPMethod.Hover)
				{
					var registerOptions = JsonSerializer.Deserialize(registration.RegisterOptions, LspJsonContext.Default.HoverRegistrationOptions);
					_hoverRegistrationOptions.Add(new() { Id = registration.Id, RegisterOptions = registerOptions! });
				}
				else if (registration.Method == LSPMethod.Diagnostic)
				{
					var registerOptions = JsonSerializer.Deserialize(registration.RegisterOptions, LspJsonContext.Default.DiagnosticRegistrationOptions);
					_diagnosticRegistrationOptions.Add(new() { Id = registration.Id, RegisterOptions = registerOptions ?? new() });
				}
			}
		}
		_firstRegistration.TrySetResult();
		if (@params.Registrations.Any(r => r.Method == LSPMethod.Diagnostic)) PullOpenDocuments();
	}

	//TODO
	private void OnDeregisterCapability(RegistrationParams @params)
	{

	}

	private async Task PumpNotificationsAsync(Task init)
	{
		try
		{
			await init;
		}
		catch (Exception e)
		{
			Active = false;
			// Console.WriteLine(e);
		}
		_initFinished = true;
		if (!Active)
		{
			Console.WriteLine("LSP SERVER NOT ACTIVE");
			_notifications.Writer.TryComplete();
			StatusChanged?.Invoke();
			return;
		}

		//Wait a little for any dynamic registrations before handling initial queued work
		await Task.WhenAny(_firstRegistration.Task, Task.Delay(TimeSpan.FromSeconds(2)));
		_ready = true;
		StatusChanged?.Invoke();
		await foreach (var work in _notifications.Reader.ReadAllAsync())
		{
			try
			{
				await work();
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[lsp] notification failed: {ex}");
			}
		}
	}

	private void Disconnected(object? sender, JsonRpcDisconnectedEventArgs e)
	{
		Console.WriteLine($"[lsp] disconnected: {e.Reason} {e.Description} {e.Exception}");
		Active = false;
		_ready = false;
		_disconnected = true;
		_notifications.Writer.TryComplete();
		StatusChanged?.Invoke();
		Exited?.Invoke();
	}

	public void MaybeRequestCompletions(string path, string typed, LSPTextPosition cursor)
	{
		bool isWordChar = IsWordChar(typed[^1]);
		if (!CanComplete(path, typed, isWordChar)) return;

		var uri = new Uri(path);
		RequestCompletions(new CompletionRequest(uri, new()
		{
			TextDocument = new() { Uri = uri },
			Position = cursor,
			Context = new()
			{
				TriggerKind = isWordChar ? CompletionTriggerKind.Invoked : CompletionTriggerKind.TriggerCharacter,
				TriggerCharacter = isWordChar ? null : typed,
			}
		}));
	}

	private bool CanComplete(string path, string typed, bool isWordChar)
	{
		bool Accepts(CompletionOptions options) =>
			isWordChar || options.TriggerCharacters?.Contains(typed) == true;

		lock (_registrationsLock)
		{
			if (_completionDynamicRegistrations.Any(r =>
				MatchesSelector(r.RegisterOptions.DocumentSelector, path) && Accepts(r.RegisterOptions)))
				return true;
		}
		return _serverCapabilities?.CompletionProvider is { } provider && Accepts(provider);
	}

	private void RequestCompletions(CompletionRequest request)
	{
		lock (_completionLock)
		{
			if (_activeCompletion?.Uri == request.Uri)
			{
				_queuedCompletion = request;
				return;
			}
			CancelActiveCompletion();
			_activeCompletion = request;
		}
		_ = RunCompletionRequestAsync(request);
	}

	private async Task RunCompletionRequestAsync(CompletionRequest request)
	{
		var result = await EnqueueRequestAsync<CompletionParams, CompletionResult>(LSPMethod.Completion, request.Params, request.Cts.Token);
		var cursor = request.Params.Position;
		LSPCompletionContext? context = result switch
		{
			CompletionItem[] items => new(items, GetCompletionQueryStart(null, items), cursor, items.Length > 0),
			CompletionList list => new(list.Items, GetCompletionQueryStart(list.ItemDefaults, list.Items), cursor, !list.IsIncomplete && list.Items.Length > 0),
			_ => null,
		};

		CompletionRequest? next;
		lock (_completionLock)
		{
			if (_activeCompletion != request) return;
			next = _queuedCompletion;
			_queuedCompletion = null;
			if (next is not null && context?.CanFilterTo(next.Params.Position) == true) next = null;
			_activeCompletion = next;
			if (context is not null) _completions[request.Uri] = context;
		}

		if (context is not null) CompletionsChanged?.Invoke(request.Uri);
		if (next is not null) _ = RunCompletionRequestAsync(next);
	}

	public async Task<IReadOnlyList<LspLocation>> GotoDefinitionAsync(string path, LSPTextPosition position, CancellationToken ct = default)
	{
		if (!Active || !SupportsDefinition(path)) return [];

		var @params = new DefinitionParams
		{
			TextDocument = new() { Uri = new Uri(path) },
			Position = position,
		};
		return ParseLocations(await EnqueueRequestAsync<DefinitionParams, DefinitionResult>(LSPMethod.Definition, @params, ct));
	}

	public async Task<IReadOnlyList<LspLocation>> FindReferencesAsync(string path, LSPTextPosition position, bool includeDeclaration, CancellationToken ct = default)
	{
		if (!Active || !SupportsReferences(path)) return [];

		var @params = new ReferenceParams
		{
			TextDocument = new() { Uri = new Uri(path) },
			Position = position,
			Context = new() { IncludeDeclaration = includeDeclaration },
		};
		return ParseLocations(await EnqueueRequestAsync<ReferenceParams, Location[]>(LSPMethod.References, @params, ct));
	}

	public async Task<HoverResponse?> HoverAsync(string path, LSPTextPosition position, CancellationToken ct = default)
	{
		if (!Active || !SupportsHover(path)) return null;

		var @params = new HoverParams
		{
			TextDocument = new() { Uri = new Uri(path) },
			Position = position,
		};
		var hover = await EnqueueRequestAsync<HoverParams, Hover>(LSPMethod.Hover, @params, ct);
		return hover is null ? null : new(HoverText(hover.Contents).Trim(), hover.Range);
	}

	//MarkupContent is the only form that is not deprectated, will leave this in for backwards compatibility
	private static string HoverText(JsonElement contents) => contents.ValueKind switch
	{
		JsonValueKind.String => contents.GetString()!,
		JsonValueKind.Object => contents.TryGetProperty("value", out var value) ? value.GetString() ?? "" : "",
		JsonValueKind.Array => string.Join("\n\n", contents.EnumerateArray().Select(HoverText)),
		_ => "",
	};

	private Task<TResult?> EnqueueRequestAsync<TParams, TResult>(string method, TParams @params, CancellationToken ct)
	{
		var tcs = new TaskCompletionSource<TResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
		var queued = _notifications.Writer.TryWrite(() =>
		{
			_ = SendAsync();
			return Task.CompletedTask;
		});
		if (!queued) tcs.TrySetResult(default);
		return tcs.Task;

		async Task SendAsync()
		{
			try
			{
				ThrowIfNotActive();
				tcs.TrySetResult(await _connection.SendRequestAsync<TParams, TResult>(method, @params, ct));
			}
			catch (Exception ex)
			{
				if (ex is not OperationCanceledException)
					Console.WriteLine($"[lsp] {method} failed: {ex.Message}");
				tcs.TrySetResult(default);
			}
		}
	}

	private static IReadOnlyList<LspLocation> ParseLocations(Location[]? locations) =>
		locations is null ? [] : locations.Select(l => new LspLocation(l.Uri, l.Range)).ToList();

	private static IReadOnlyList<LspLocation> ParseLocations(DefinitionResult result)
	{
		return result switch
		{
			Location location => [new LspLocation(location.Uri, location.Range)],
			Location[] locations => locations.Select(l => new LspLocation(l.Uri, l.Range)).ToList(),
			LocationLink[] locationLinks => locationLinks.Select(l => new LspLocation(l.TargetUri, l.TargetRange)).ToList(),
			_ => []
		};
	}

	private bool SupportsDefinition(string path)
	{
		if (MatchesRegistration(_definitionRegsitrationOptions, path)) return true;
		var provider = _serverCapabilities?.DefinitionProvider;
		if (provider is null) return false;
		return provider.Value is not bool enabled || enabled;
	}

	private bool SupportsReferences(string path)
	{
		if (MatchesRegistration(_referenceRegistrationOptions, path)) return true;
		var provider = _serverCapabilities?.ReferencesProvider;
		if (provider is null) return false;
		return provider.Value is not bool enabled || enabled;
	}

	private bool SupportsHover(string path)
	{
		if (MatchesRegistration(_hoverRegistrationOptions, path)) return true;
		var provider = _serverCapabilities?.HoverProvider;
		if (provider is null) return false;
		return provider.Value is not bool enabled || enabled;
	}

	private bool MatchesRegistration<TOptions>(List<Registration<TOptions>> registrations, string path)
		where TOptions : ITextDocumentRegistrationOptions
	{
		lock (_registrationsLock)
		{
			foreach (var registration in registrations)
			{
				if (MatchesSelector(registration.RegisterOptions.DocumentSelector, path)) return true;
			}
		}
		return false;
	}

	private static bool MatchesSelector(DocumentFilter[]? filters, string path) =>
		filters is null || filters.Any(f => f.Pattern is null || MatchesPattern(f.Pattern, path));

	static LSPTextPosition? StartOf(CompletionItemEditRange range) => range switch
	{
		LSPTextRange r => r.Start,
		InsertReplaceRange ir => ir.Insert.Start,
		_ => null,
	};

	static LSPTextPosition? StartOf(CompletionItemTextEdit edit) => edit switch
	{
		TextEdit te => te.Range.Start,
		InsertReplaceEdit ir => ir.Insert.Start,
		_ => null,
	};

	static LSPTextPosition? GetCompletionQueryStart(CompletionItemDefaults? defaults, IReadOnlyList<CompletionItem> items)
	{
		if (defaults?.EditRange is { } def)
			return StartOf(def);

		foreach (var item in items)
			if (item.TextEdit is { } edit)
				return StartOf(edit);
		return null;
	}

	private bool CanOpenDocument(string path)
	{
		lock (_registrationsLock)
		{
			//is this really necessary since we do a hard file/glob check before we even get here?
			foreach (var registration in _textDocumentDidOpenDynamicRegistrations)
			{
				//TODO: Scheme Matching
				var filters = registration.RegisterOptions.DocumentSelector;
				if (filters is null) continue;
				foreach (var filter in filters)
				{
					if (filter.Pattern is null) continue;
					if (MatchesPattern(filter.Pattern, path))
					{
						return true;
					}
				}
			}
		}
		// The manager only routes files of languages this server is configured for.
		return _resolvedTextDocumentSyncOptions?.OpenClose is not false;
	}

	public bool CanChangeDocument(string path, out TextDocumentSyncKind syncKind)
	{
		syncKind = TextDocumentSyncKind.None;
		lock (_registrationsLock)
		{
			foreach (var registration in _textDocumentDidChangeDynamicRegistrations)
			{
				var filters = registration.RegisterOptions.DocumentSelector;
				if (filters is null) continue;
				foreach (var filter in filters)
				{
					if (filter.Pattern is null) continue;
					if (MatchesPattern(filter.Pattern, path))
					{
						syncKind = registration.RegisterOptions.SyncKind;
						return true;
					}
				}
			}
		}
		var syncOptions = _resolvedTextDocumentSyncOptions;
		if (syncOptions?.Change is { } change &&
			change != TextDocumentSyncKind.None)
		{
			syncKind = change;
			return true;
		}
		return false;
	}

	private void OnLogMessage(LogMessageParams @params)
	{
		Console.WriteLine(@params.Type);
		Console.WriteLine(@params.Message);
	}

	public void OpenTextDocument(string path, string text, string languageId)
	{
		_notifications.Writer.TryWrite(async () =>
		{
			ThrowIfNotActive();
			if (!CanOpenDocument(path))
			{
				Console.WriteLine("LSP cannot open this document type");
				return;
			}
			if (_resolvedTextDocumentSyncOptions?.OpenClose == false) return;
			if (FileVersion.ContainsKey(path)) return; //already open
			FileVersion[path] = 1;
			var param = new DidOpenTextDocumentParams()
			{
				TextDocument = new()
				{
					Uri = new Uri(path),
					LanguageId = languageId,
					Version = FileVersion[path],
					Text = text,
				}
			};
			await _connection.SendNotificationAsync(LSPMethod.DidOpen, param);
			SchedulePull(path);
		});
	}

	public void ChangeTextDocument(string path, TextDocumentContentChangedEvent change)
	{
		_notifications.Writer.TryWrite(() => SendChangeAsync(path, change));
	}

	public void ChangeTextDocument(string path, TextDocumentContentChangedEvent incremental, string fullText)
	{
		_notifications.Writer.TryWrite(async () =>
		{
			if (!CanChangeDocument(path, out var syncKind)) return;
			TextDocumentContentChangedEvent change = incremental;
			if (syncKind == TextDocumentSyncKind.Full)
				change = new TextDocumentContentChangeFullEvent { Text = fullText };
			await SendChangeAsync(path, change);
		});
	}

	private async Task SendChangeAsync(string path, TextDocumentContentChangedEvent change)
	{
		ThrowIfNotActive();
		if (!FileVersion.ContainsKey(path))
		{
			Console.WriteLine("Trying to edit a document that has not been opened");
			return;
		}
		FileVersion[path]++;
		var param = new DidChangeTextDocumentParam()
		{
			TextDocument = new()
			{
				Uri = new Uri(path),
				Version = FileVersion[path],
			},
			ContentChanges = [change]
		};
		await _connection.SendNotificationAsync(LSPMethod.DidChange, param);
		SchedulePull(path);
	}

	public async Task ShutdownAsync(TimeSpan timeout)
	{
		_notifications.Writer.TryComplete();
		try
		{
			await Task.WhenAny(_pump, Task.Delay(timeout));
			if (Active)
			{
				using var cts = new CancellationTokenSource(timeout);
				await _connection.SendRequestAsync(LSPMethod.Shutdown, cts.Token);
				await _connection.SendNotificationAsync(LSPMethod.Exit);
				await _process.WaitForExitAsync(timeout);
			}
		}
		catch (Exception e)
		{
			Console.WriteLine($"[lsp] shutdown failed: {e.Message}");
		}
		finally
		{
			Active = false;
			_ready = false;
			_disconnected = true;
			_process.Dispose();
			StatusChanged?.Invoke();
		}
	}

	public void CloseTextDocument(string path)
	{
		_notifications.Writer.TryWrite(async () =>
		{
			ThrowIfNotActive();
			if (!FileVersion.Remove(path)) return; //only close documents we opened
			CancelPull(path);
			ClearPulledDiagnostics(new Uri(path));

			var param = new DidCloseTextDocumentParams()
			{
				TextDocument = new()
				{
					Uri = new Uri(path),
				}
			};
			await _connection.SendNotificationAsync(LSPMethod.DidClose, param);
		});
	}


	private void ThrowIfNotActive()
	{
		if (!Active) throw new LspServerNotActiveException();
	}

	private async Task InitAsync()
	{
		var initParams = new InitializeParams
		{
			ProcessId = Environment.ProcessId,
			ClientInfo = new ClientInfo { Name = "Sekani" },
			InitializationOptions = _config,
			Capabilities = new ClientCapabilities()
			{
				Workspace = new()
				{
					Configuration = true,
					DidChangeConfiguration = new() { DynamicRegistration = false },
					Diagnostics = new() { RefreshSupport = true },
				},
				TextDocument = new()
				{
					Synchronization = new()
					{
						DynamicRegistration = true,
					},
					Definition = new()
					{
						DynamicRegistration = true,
						LinkSupport = true
					},
					References = new()
					{
						DynamicRegistration = true,
					},
					Hover = new()
					{
						DynamicRegistration = true,
						ContentFormat = [MarkupKind.PlainText], //TODO: Have not implemented a markdown renderer yet
					},
					Diagnostic = new()
					{
						DynamicRegistration = true,
					},
					PublishDiagnostics = new()
					{
						RelatedInformation = true,
						TagSupport = new()
						{
							ValueSet = [DiagnosticTag.Unnecessary, DiagnosticTag.Deprecated],
						},
						VersionSupport = true,
						CodeDescriptionSupport = true,
						DataSupport = true,
					},
					Completion = new()
					{
						DynamicRegistration = true,
						ContextSupport = true,
						CompletionItem = new()
						{
							SnippetSupport = false,
							CommitCharactersSupport = false,
							DocumentationFormat = [MarkupKind.PlainText], //TODO: Have not implemented a markdown renderer yet
							DeprecatedSupport = false,
							PreselectSupport = false,
							TagSupport = null,
							InsertReplaceSupport = true,
							ResolveSupport = null,
							InsertTextModeSupport = null,
							LabelDetailsSupport = false,
						},
						CompletionItemKind = new()
						{
							ValueSet = [CompletionItemKind.Text, CompletionItemKind.Method, CompletionItemKind.Function, CompletionItemKind.Constructor, CompletionItemKind.Field, CompletionItemKind.Variable],
						},
						CompletionList = new()
						{
							ItemDefaults = ["editRange"]
						}
					}
				}
			},
			//This should be deprected but apparently some older servers won't work without it 
			RootUri = new Uri(_workspaceRoot),
			WorkspaceFolders = [new WorkspaceFolder { Uri = new Uri(_workspaceRoot), Name = Path.GetFileName(_workspaceRoot) }]
		};

		var result = await _connection.SendRequestAsync<InitializeParams, InitializeResult>(LSPMethod.Initialize, initParams);
		if (result is not null)
		{
			_serverCapabilities = result.Capabilities;
			//Only support utf-16 for positions
			if (result.Capabilities.PositionEncoding is not null && result.Capabilities.PositionEncoding != "utf-16")
			{
				Console.WriteLine($"Unsupported position encoding kind from server : {result.Capabilities.PositionEncoding}");
				Active = false;
				return;
			}
			ResolveTextDocumentSyncOption(result.Capabilities.TextDocumentSync);
			await _connection.SendNotificationAsync(LSPMethod.Initialized, new InitializedNotificationParams());
			if (_config is { } settings)
				await _connection.SendNotificationAsync(LSPMethod.DidChangeConfiguration, new DidChangeConfigurationParams { Settings = settings });
			Active = true;
		}
	}


	private static bool MatchesPattern(string pattern, string path)
	{
		var matcher = Matchers.GetOrAdd(pattern, p => new Matcher(StringComparison.OrdinalIgnoreCase).AddInclude(p));
		return matcher.Match(Path.GetPathRoot(path)!, path).HasMatches;
	}
	private bool ResolveTextDocumentSyncOption(TextDocumentSync? textDocumentSync)
	{
		if (textDocumentSync is null)
		{
			return false;
		}
		if (textDocumentSync.Value is TextDocumentSyncKind kind)
		{
			if (kind is TextDocumentSyncKind.None)
			{
				_resolvedTextDocumentSyncOptions = new() { OpenClose = false, Change = TextDocumentSyncKind.None, Save = null };
			}
			else
			{
				_resolvedTextDocumentSyncOptions = new() { OpenClose = true, Change = kind, Save = new SaveOptions() { IncludeText = true } };
			}
		}
		else if (textDocumentSync.Value is TextDocumentSyncOptions opts)
		{
			_resolvedTextDocumentSyncOptions = opts;
		}
		return true;
	}
}
public class LspServerNotActiveException : Exception;

public enum LspClientStatus
{
	Starting,
	Running,
	Inactive,
}

public record LSPCompletionContext(IReadOnlyList<CompletionItem> CompletionList, LSPTextPosition? QueryStart, LSPTextPosition RequestPosition, bool IsComplete)
{
	public bool CanFilterTo(LSPTextPosition cursor) =>
		IsComplete && cursor.Line == RequestPosition.Line && cursor.Character >= RequestPosition.Character;
}
