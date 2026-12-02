namespace Sekani.Integrations.LanguageServer;

using System.Diagnostics;
internal class LSPProcess : IDisposable
{
	private readonly Process _process;
	internal LSPConnection Connection;

	public LSPProcess(string program, string arguments = "", string workspaceRoot = "")
	{
		_process = new Process
		{
			StartInfo = new ProcessStartInfo
			{
				FileName = program,
				Arguments = arguments,
				UseShellExecute = false,
				WorkingDirectory = workspaceRoot,
				RedirectStandardInput = true,
				RedirectStandardOutput = true,
				RedirectStandardError = false,
				CreateNoWindow = true
			}
		};
		_process.Start();
		Connection = new(_process.StandardInput.BaseStream, _process.StandardOutput.BaseStream);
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
