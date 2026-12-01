namespace Sekani.Integrations.LanguageServer;

using StreamJsonRpc;

internal sealed class LSPConnection : IDisposable
{
	private JsonRpc _jsonRpc;

	public event EventHandler<JsonRpcDisconnectedEventArgs> Disconnected;

	public LSPConnection(Stream output, Stream input)
	{
		var handler = new HeaderDelimitedMessageHandler(output, input, CreateFormatter());
		_jsonRpc = new JsonRpc(handler);

		_jsonRpc.Disconnected += JsonRpcDisconnectedFunc;
	}

	private void JsonRpcDisconnectedFunc(object? sender, JsonRpcDisconnectedEventArgs e)
	{
		Disconnected.Invoke(this, e);
	}

	private static SystemTextJsonFormatter CreateFormatter() => new()
	{
		JsonSerializerOptions = LspJsonContext.Default.Options
	};

	public void OnNotification<T>(string method, Action<T> handler) =>
		_jsonRpc.AddLocalRpcMethod(handler.Method, handler.Target,
			new JsonRpcMethodAttribute(method) { UseSingleObjectParameterDeserialization = true });

	public void OnRequest<TParams, TResult>(
		string method,
		Func<TParams, Task<TResult>> handler) =>
		_jsonRpc.AddLocalRpcMethod(
			handler.Method,
			handler.Target,
			new JsonRpcMethodAttribute(method)
			{
				UseSingleObjectParameterDeserialization = true
			});

	public void StartListening()
	{
		_jsonRpc.StartListening();
	}

	public void Dispose()
	{
		_jsonRpc.Dispose();
	}

	public Task<TResult> SendRequestAsync<TParam, TResult>(string method, TParam param, CancellationToken ctx = default)
	{
		return _jsonRpc.InvokeWithParameterObjectAsync<TResult>(method, param, ctx);
	}

	public Task SendNotificationAsync<TParam>(string target, TParam param)
	{
		return _jsonRpc.NotifyWithParameterObjectAsync(target, param);
	}

	public Task SendNotificationAsync(string target)
	{
		return _jsonRpc.NotifyAsync(target);
	}
}
