using System.Collections.Concurrent;
using System.Threading.Channels;
using StreamJsonRpc;

namespace Sekani.Integrations.LanguageServer;

public class LSPClient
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

	public LSPClient(string workspaceRoot, string serverProgram, string serverArguments = "")
	{
		_workspaceRoot = workspaceRoot;
		_process = new(serverProgram, serverArguments);

		_connection = _process.Connection;
		_connection.OnNotification<LogMessageParams>("window/logMessage", OnLogMessage);
		_connection.StartListening();
		_connection.Disconnected += Disconnected;

		_pump = PumpNotificationsAsync(InitAsync());
	}

	private async Task PumpNotificationsAsync(Task init)
	{
		await init;
		if (!Active)
		{
			_notifications.Writer.TryComplete();
			return;
		}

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
	}

	private void OnLogMessage(LogMessageParams @params)
	{
		Console.WriteLine(@params.Type);
		Console.WriteLine(@params.Message);
	}

	public void OpenTextDocument(string path, string text)
	{
		_notifications.Writer.TryWrite(async () =>
		{
			ThrowIfNotActive();
			if (_resolvedTextDocumentSyncOptions is null || _resolvedTextDocumentSyncOptions.OpenClose == false) return;
			Console.WriteLine("opening file");
			if (FileVersion.ContainsKey(path)) return; //already open
			FileVersion[path] = 1;
			var param = new DidOpenTextDocumentParams()
			{
				TextDocument = new()
				{
					Uri = new Uri(path),
					LanguageId = "csharp",
					Version = FileVersion[path],
					Text = text,
				}
			};
			await _connection.SendNotificationAsync(LSPMethod.DidOpen, param);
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
			Capabilities = new ClientCapabilities(),
			WorkspaceFolders = [new WorkspaceFolder { Uri = new Uri(_workspaceRoot), Name = Path.GetFileName(_workspaceRoot) }]
		};

		var result = await _connection.SendRequestAsync<InitializeParams, InitializeResult>(LSPMethod.Initialize, initParams);
		if (result is not null)
		{
			_serverCapabilities = result.Capabilities;
			 
			//Only support utf-16 for positions
			if (result.Capabilities.PositionEncodingKind is not null && result.Capabilities.PositionEncodingKind != "utf-16")
			{
				Console.WriteLine($"Unsupported position encoding kind from server : {result.Capabilities.PositionEncodingKind}");
				Active = false;
				return;
			}
			ResolveTextDocumentSyncOption(result.Capabilities.TextDocumentSync);
			await _connection.SendNotificationAsync(LSPMethod.Initialized);
			Active = true;
		}
	}

	private void ResolveTextDocumentSyncOption(TextDocumentSync? textDocumentSync)
	{
		if (textDocumentSync is null) return;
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
	}
}
public class LspServerNotActiveException : Exception;
