namespace Sekani.Integrations.LanguageServer;

using System.Diagnostics;
internal class LSPProcess : IDisposable
{
	private readonly Process _process;
	internal LSPConnection Connection;

	public LSPProcess(string program, IReadOnlyList<string> arguments, string workspaceRoot = "")
	{
		_process = new Process
		{
			StartInfo = new ProcessStartInfo
			{
				FileName = program,
				UseShellExecute = false,
				WorkingDirectory = workspaceRoot,
				RedirectStandardInput = true,
				RedirectStandardOutput = true,
				RedirectStandardError = false,
				CreateNoWindow = true
			}
		};
		foreach (var argument in arguments) _process.StartInfo.ArgumentList.Add(argument);
		_process.Start();
		Connection = new(_process.StandardInput.BaseStream, _process.StandardOutput.BaseStream);
	}

	public int? Id
	{
		get
		{
			try { return _process.Id; }
			catch (InvalidOperationException) { return null; }
		}
	}

	public bool HasExited
	{
		get
		{
			try { return _process.HasExited; }
			catch (InvalidOperationException) { return true; }
		}
	}

	public async Task WaitForExitAsync(TimeSpan timeout)
	{
		using var cts = new CancellationTokenSource(timeout);
		try { await _process.WaitForExitAsync(cts.Token); }
		catch (OperationCanceledException) { }
		catch (InvalidOperationException) { }
	}

	public void Dispose()
	{
		try
		{
			_process.Kill();
			Connection.Dispose();
			_process.Dispose();
		}
		catch { }
	}
}
