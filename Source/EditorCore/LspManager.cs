using Sekani.EditorCore.Config;
using Sekani.Integrations.LanguageServer;

namespace Sekani.EditorCore;

public readonly record struct LspServerKey(string Server, string RootDirectory);

// Snapshot of one spawned server, for UI
public sealed record LspServerInfo(
	LspServerKey Key,
	string CommandLine,
	int? ProcessId,
	LspClientStatus Status,
	int OpenFiles);

public sealed class LspManager
{
	private readonly ConfigManager _config;
	private readonly IToastManager _toasts;

	private readonly Lock _lock = new();
	private readonly Dictionary<LspServerKey, LSPClient> _clients = [];
	private readonly Dictionary<string, Attachment> _attachments = new(LspRootFinder.PathComparer);
	private readonly Dictionary<LspServerKey, HashSet<string>> _filesOf = [];
	private readonly HashSet<string> _failedServers = [];

	private readonly Dictionary<LspServerKey, string> _commandLines = [];
	private bool _shuttingDown;

	public event Action? ServersChanged;

	private readonly record struct Attachment(LspServerKey Key, Uri Uri);

	public event Action<Uri>? DiagnosticsChanged;

	public event Action<Uri>? CompletionsChanged;

	public LspManager(ConfigManager config, IToastManager toasts)
	{
		_config = config;
		_toasts = toasts;
	}

	//TODO: Ignore this for files not in any of the project roots, so we dont spawn LSPs for std gotos and so on.
	public void OpenDocument(string path, string text)
	{
		var launch = _config.GetLanguageServerFor(path);
		if (launch is null) return;
		var key = new LspServerKey(launch.Value.Name, LspRootFinder.Find(path, launch.Value.Roots));
		Exception? startError = null;
		bool attached = false;

		lock (_lock)
		{
			if (_shuttingDown || _attachments.ContainsKey(path)) return;

			if (!_clients.TryGetValue(key, out var client))
			{
				if (_failedServers.Contains(launch.Value.Name)) return;
				try
				{
					client = Start(key, launch.Value);
					_toasts.ShowSimpleToast($"Starting {launch.Value.Name} with command ({PrintLspCommand(launch.Value.Command, launch.Value.Args)}) at {key.RootDirectory}");
					_clients[key] = client;
				}
				catch (Exception e)
				{
					_failedServers.Add(launch.Value.Name);
					startError = e;
				}
			}

			if (client is not null)
			{
				Attach(path, key);
				client.OpenTextDocument(path, text, launch.Value.LanguageId);
				attached = true;
			}
		}

		if (attached) ServersChanged?.Invoke();

		if (startError is not null)
		{
			Console.WriteLine($"[lsp] failed to start '{launch.Value.Name}': {startError}");
			_toasts.ShowErrorToast("LSP Start failure", $"Failed to start {launch.Value.Name} with command ({PrintLspCommand(launch.Value.Command, launch.Value.Args)}) at {key.RootDirectory}");
		}
	}

	internal static string PrintLspCommand(string process, IReadOnlyList<string> args)
	{
		if (args.Count == 0) return QuoteArg(process);

		var parts = new string[args.Count + 1];
		parts[0] = QuoteArg(process);
		for (int i = 0; i < args.Count; i++)
			parts[i + 1] = QuoteArg(args[i]);

		return string.Join(' ', parts);
	}

	private static string QuoteArg(string arg)
	{
		if (arg.Length == 0) return "\"\"";
		bool needsQuotes = false;
		foreach (char c in arg)
		{
			if (char.IsWhiteSpace(c) || c == '"')
			{
				needsQuotes = true;
				break;
			}
		}
		if (!needsQuotes) return arg;
		return $"\"{arg.Replace("\"", "\\\"")}\"";
	}

	//Incremental is fairly cheap to compute, Fulltext is sent as a callback so that it is only invoked when necessary
	public void ChangeDocument(string path, TextDocumentContentChangedEvent incremental, Func<string> fullText)
	{
		if (!TryGetClient(path, out var client, out _)) return;

		if (!client.Ready)
		{
			// Sync kind not known yet: let the client pick once it is.
			client.ChangeTextDocument(path, incremental, fullText());
			return;
		}

		if (!client.CanChangeDocument(path, out var syncKind)) return;
		switch (syncKind)
		{
			case TextDocumentSyncKind.Incremental:
				client.ChangeTextDocument(path, incremental);
				break;
			case TextDocumentSyncKind.Full:
				TextDocumentContentChangedEvent full = new TextDocumentContentChangeFullEvent { Text = fullText() };
				client.ChangeTextDocument(path, full);
				break;
		}
	}

	public void CloseDocument(string path)
	{
		LSPClient? client;
		Attachment attachment;
		lock (_lock)
		{
			if (!_attachments.Remove(path, out attachment)) return;
			if (_filesOf.TryGetValue(attachment.Key, out var files))
			{
				files.Remove(path);
				if (files.Count == 0) _filesOf.Remove(attachment.Key);
			}
			_clients.TryGetValue(attachment.Key, out client);
		}

		ServersChanged?.Invoke();
		if (client is null) return;
		client.ClearCompletions(attachment.Uri);
		client.CloseTextDocument(path);
	}

	public LspServerInfo? GetServerFor(string path)
	{
		lock (_lock)
		{
			if (!_attachments.TryGetValue(path, out var attachment)) return null;
			return _clients.TryGetValue(attachment.Key, out var client) ? Describe(attachment.Key, client) : null;
		}
	}

	public bool HasServers
	{
		get { lock (_lock) return _clients.Count > 0; }
	}

	public IReadOnlyList<LspServerInfo> GetServers()
	{
		lock (_lock)
		{
			var servers = new List<LspServerInfo>(_clients.Count);
			foreach (var (key, client) in _clients) servers.Add(Describe(key, client));
			return servers;
		}
	}

	private LspServerInfo Describe(LspServerKey key, LSPClient client) => new(
		key,
		_commandLines.TryGetValue(key, out var commandLine) ? commandLine : key.Server,
		client.ProcessId,
		client.Status,
		_filesOf.TryGetValue(key, out var files) ? files.Count : 0);


	public void MaybeRequestCompletions(string path, string typed, LSPTextPosition cursor)
	{
		if (TryGetClient(path, out var client, out _))
			client.MaybeRequestCompletions(path, typed, cursor);
	}

	public LSPCompletionContext? GetCompletions(string path) =>
		TryGetClient(path, out var client, out var uri) ? client.GetCompletions(uri) : null;

	public void ClearCompletions(string path)
	{
		if (TryGetClient(path, out var client, out var uri))
			client.ClearCompletions(uri);
	}

	public Task<IReadOnlyList<LspLocation>> GotoDefinitionAsync(string path, LSPTextPosition position, CancellationToken ct = default) =>
		TryGetClient(path, out var client, out _)
			? client.GotoDefinitionAsync(path, position, ct)
			: Task.FromResult<IReadOnlyList<LspLocation>>([]);

	public Task<IReadOnlyList<LspLocation>> FindReferencesAsync(string path, LSPTextPosition position, bool includeDeclaration = true, CancellationToken ct = default) =>
		TryGetClient(path, out var client, out _)
			? client.FindReferencesAsync(path, position, includeDeclaration, ct)
			: Task.FromResult<IReadOnlyList<LspLocation>>([]);

	public Task<HoverResponse?> HoverAsync(string path, LSPTextPosition position, CancellationToken ct = default) =>
		TryGetClient(path, out var client, out _)
			? client.HoverAsync(path, position, ct)
			: Task.FromResult<HoverResponse?>(null);

	public IReadOnlyList<Diagnostic> GetDiagnostics(string path) =>
		TryGetClient(path, out var client, out var uri) ? client.GetDiagnostics(uri) : [];


	private LSPClient Start(LspServerKey key, LanguageServerLaunch launch)
	{
		Console.WriteLine($"[lsp] starting '{launch.Name}' at {key.RootDirectory}");
		var client = new LSPClient(key.RootDirectory, launch.Command, launch.Args, launch.Config);
		client.DiagnosticsChanged += uri => DiagnosticsChanged?.Invoke(uri);
		client.CompletionsChanged += uri => CompletionsChanged?.Invoke(uri);
		client.StatusChanged += () => ServersChanged?.Invoke();
		// client.StatusChanged += () => OnLspStatusChanged(key, client);
		client.Exited += () => OnServerExited(key, client);
		_commandLines[key] = PrintLspCommand(launch.Command, launch.Args);
		return client;
	}

	private void OnLspStatusChanged(LspServerKey key, LSPClient client)
	{
		Console.WriteLine("status changed");
		if (!client.Active)
		{
			_toasts.ShowErrorToast("LSP InActive", $"LSP {key.Server} at {key.RootDirectory} is inactive. Please check its config");
		}
		else
		{
			_toasts.ShowSuccessToast("LSP started", $"LSP {key.Server} at {key.RootDirectory} is running");
		}
	}
	private void OnServerExited(LspServerKey key, LSPClient client)
	{
		Uri[] orphaned;
		lock (_lock)
		{
			if (_shuttingDown) return;
			if (!_clients.TryGetValue(key, out var current) || current != client) return;
			_clients.Remove(key);

			orphaned = [];
			if (_filesOf.Remove(key, out var files))
			{
				orphaned = new Uri[files.Count];
				int i = 0;
				foreach (var path in files)
				{
					orphaned[i++] = _attachments[path].Uri;
					_attachments.Remove(path);
				}
			}
		}

		_toasts.ShowWarningToast("LSP Disconnected", $"LSP {key.Server} at  {key.RootDirectory} has been disconnected");
		// The files now report no diagnostics/completions; tell listeners to repaint.
		foreach (var uri in orphaned)
		{
			DiagnosticsChanged?.Invoke(uri);
			CompletionsChanged?.Invoke(uri);
		}
		ServersChanged?.Invoke();
		// Crash restart + didOpen replay goes here later.
	}

	public async Task ShutdownAsync(TimeSpan timeout)
	{
		LSPClient[] clients;
		lock (_lock)
		{
			if (_shuttingDown) return;
			_shuttingDown = true;
			clients = [.. _clients.Values];
			_clients.Clear();
			_attachments.Clear();
			_filesOf.Clear();
		}
		await Task.WhenAll(clients.Select(c => c.ShutdownAsync(timeout)));
	}

	public void Shutdown(TimeSpan timeout)
	{
		try
		{
			Task.Run(() => ShutdownAsync(timeout)).Wait(timeout + TimeSpan.FromSeconds(1));
		}
		catch (Exception e)
		{
			Console.WriteLine($"[lsp] shutdown failed: {e}");
		}
	}

	private void Attach(string path, LspServerKey key)
	{
		_attachments[path] = new Attachment(key, new Uri(path));
		if (!_filesOf.TryGetValue(key, out var files))
			_filesOf[key] = files = new HashSet<string>(LspRootFinder.PathComparer);
		files.Add(path);
	}

	private bool TryGetClient(string path, out LSPClient client, out Uri uri)
	{
		lock (_lock)
		{
			if (_attachments.TryGetValue(path, out var attachment) &&
				_clients.TryGetValue(attachment.Key, out var found))
			{
				client = found;
				uri = attachment.Uri;
				return true;
			}
		}
		client = null!;
		uri = null!;
		return false;
	}
}

public static class LspRootFinder
{
	public static readonly StringComparer PathComparer =
		OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
			? StringComparer.OrdinalIgnoreCase
			: StringComparer.Ordinal;

	// Priority is root markers(from left to right as provided in config) then git root then just immediate parent of file if all else fails
	public static string Find(string filePath, IReadOnlyList<string> markers)
	{
		var start = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
		var home = Path.TrimEndingDirectorySeparator(
			Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

		var chain = new List<string>();
		string? gitRoot = null;
		for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
		{
			chain.Add(dir.FullName);
			if (Exists(dir.FullName, ".git")) { gitRoot = dir.FullName; break; }
			if (PathComparer.Equals(Path.TrimEndingDirectorySeparator(dir.FullName), home)) break;
		}

		//Reverse the chain so ancestors closer to home or git root are looked at first
		chain.Reverse();
		foreach (var marker in markers)
			foreach (var dir in chain)
				if (Exists(dir, marker))
					return dir;

		return gitRoot ?? start;
	}

	private static bool Exists(string dir, string marker)
	{
		try
		{
			if (marker.Contains('*') || marker.Contains('?'))
				return Directory.EnumerateFileSystemEntries(dir, marker).Any();
			var path = Path.Join(dir, marker);
			return File.Exists(path) || Directory.Exists(path);
		}
		catch { return false; }
	}
}
