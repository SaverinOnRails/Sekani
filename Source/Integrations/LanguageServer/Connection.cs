namespace Sekani.Integrations.LanguageServer;

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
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

		//log stuff
		// var trace = new TraceSource("LSP JSON-RPC", SourceLevels.Verbose);
		// trace.Listeners.Clear();
		// trace.Listeners.Add(new TextWriterTraceListener(Console.Error));
		// // trace.AutoFlush = true;
		// _jsonRpc.TraceSource = trace;
	}

	private void JsonRpcDisconnectedFunc(object? sender, JsonRpcDisconnectedEventArgs e)
	{
		Disconnected.Invoke(this, e);
	}

	[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Using the Json source generator.")]
	[UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Using the Json source generator.")]
	private static SystemTextJsonFormatter CreateFormatter() => new()
	{
		JsonSerializerOptions = LspJsonContext.Default.Options
	};

	public void OnNotification<T>(string method, Action<T> handler) =>
		_jsonRpc.AddLocalRpcMethod(handler.Method, handler.Target,
			new JsonRpcMethodAttribute(method) { UseSingleObjectParameterDeserialization = true });

	public void OnRequest<TParams, TResult>(string method, Func<TParams, TResult> handler) =>
		_jsonRpc.AddLocalRpcMethod(handler.Method, handler.Target,
			new JsonRpcMethodAttribute(method) { UseSingleObjectParameterDeserialization = true });

	public void OnRequest(string method, Action handler) =>
		_jsonRpc.AddLocalRpcMethod(handler.Method, handler.Target, new JsonRpcMethodAttribute(method));

	// public void OnRequest<TParams, TResult>(
	// 	string method,
	// 	Func<TParams, Task<TResult>> handler) =>
	// 	_jsonRpc.AddLocalRpcMethod(
	// 		handler.Method,
	// 		handler.Target,
	// 		new JsonRpcMethodAttribute(method)
	// 		{
	// 			UseSingleObjectParameterDeserialization = true
	// 		});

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
		var (args, types) = ToNamedArgs(param);
		return _jsonRpc.InvokeWithParameterObjectAsync<TResult>(method, args, types, ctx);
	}

	public Task SendRequestAsync(string method, CancellationToken ctx = default) =>
		_jsonRpc.InvokeWithParameterObjectAsync(method, argument: null, cancellationToken: ctx);

	public Task SendNotificationAsync<TParam>(string target, TParam param)
	{
		var (args, types) = ToNamedArgs(param);
		return _jsonRpc.NotifyWithParameterObjectAsync(target, args, types);
	}

	private static (Dictionary<string, object?> Args, Dictionary<string, Type> Types) ToNamedArgs<T>(T param)
	{
		var typeInfo = (JsonTypeInfo<T>)LspJsonContext.Default.GetTypeInfo(typeof(T))!;
		var element = JsonSerializer.SerializeToElement(param, typeInfo);

		var args = new Dictionary<string, object?>();
		var types = new Dictionary<string, Type>();
		foreach (var property in element.EnumerateObject())
		{
			args[property.Name] = property.Value;
			types[property.Name] = typeof(JsonElement);
		}
		return (args, types);
	}
	public Task SendNotificationAsync(string target)
	{
		return _jsonRpc.NotifyAsync(target);
	}
}
