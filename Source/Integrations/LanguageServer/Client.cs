using StreamJsonRpc;

namespace Sekani.Integrations.LanguageServer;

public class LSPClient
{
	private string _workspaceRoot;

	private LSPProcess _process;

	private LSPConnection _connection;

	public bool Active { get; private set; } = false;

	public LSPClient(string workspaceRoot, string serverProgram, string serverArguments = "")
	{
		_workspaceRoot = workspaceRoot;
		_process = new(serverProgram, serverArguments);

		_connection = _process.Connection;
		_connection.OnNotification<LogMessageParams>("window/logMessage", OnLogMessage);
		_connection.StartListening();
		_connection.Disconnected += Disconnected;

		_ = InitAsync();
	}

	private void Disconnected(object? sender, JsonRpcDisconnectedEventArgs e)
	{
		Console.WriteLine($"[lsp] disconnected: {e.Reason} {e.Description} {e.Exception}");
		Active = false;
	}

	private void OnLogMessage(LogMessageParams @params)
	{
		// Console.WriteLine(@params.Type);
		// Console.WriteLine(@params.Message);
	}

	private async Task InitAsync()
	{
		var initParams = new InitializedParams
		{
			ProcessId = Environment.ProcessId,
			ClientInfo = new ClientInfo { Name = "Sekani" },
			Capabilities = new ClientCapabilities(),
			WorkspaceFolders = [new WorkspaceFolder { Uri = new Uri(_workspaceRoot), Name = Path.GetFileName(_workspaceRoot) }]
		};

		var result = await _connection.SendRequestAsync<InitializedParams, InitializeResult>(LSPMethod.Initialize, initParams);
		if (result is not null)
		{
			await _connection.SendNotificationAsync(LSPMethod.Initialized, new InitializedNotificationParams());
			Active = true;
		}
	}
}
