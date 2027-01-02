using Sekani.EditorCore.Config;
using Sekani.Integrations.LanguageServer;
using Sekani.Integrations.TreeSitter;

namespace Sekani.EditorCore;

public sealed class PreviewLoader(DocumentManager documents, ConfigManager config) : IDisposable
{
	private const long MaxFileSize = 10 * 1024 * 1024;
	private const long MaxHighlightedFileSize = 1024 * 1024;
	private const int BinaryCheckLength = 1024;

	// Guards _source: its native tree must not be freed while a background load is reading it
	private readonly SemaphoreSlim _gate = new(1, 1);
	private RawTextPreviewSource? _source;
	private string? _sourcePath;
	private bool _disposed;

	public async Task<TextPreviewContent> LoadAsync(FilePreviewTarget target, CancellationToken ct)
	{
		//Check if target is an already open buffer
		if (documents.FindOpen(target.Path) is { } document)
			return TextPreviewContent.FromDocument(document, target.Focus);

		//Load the file off the UI thread
		await _gate.WaitAsync(ct);
		try
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
			return await Task.Run(() => LoadFile(target, ct), ct);
		}
		finally
		{
			_gate.Release();
		}
	}

	private TextPreviewContent LoadFile(FilePreviewTarget target, CancellationToken ct)
	{
		if (_source is null || _sourcePath != target.Path)
		{
			_source?.Dispose();
			_source = null;

			long size;
			string text;
			try
			{
				var file = new FileInfo(target.Path);
				if (!file.Exists) return TextPreviewContent.Message("File not found");
				size = file.Length;
				if (size > MaxFileSize) return TextPreviewContent.Message("File too large to preview");
				text = File.ReadAllText(target.Path);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				return TextPreviewContent.Message("File could not be read");
			}
			if (text.AsSpan(0, Math.Min(text.Length, BinaryCheckLength)).Contains('\0'))
				return TextPreviewContent.Message("Binary file");

			SyntaxData? syntaxData = null;
			if (size <= MaxHighlightedFileSize && config.GetSyntaxDataForLanguage(target.Path) is SyntaxData data)
				syntaxData = data;

			ct.ThrowIfCancellationRequested();
			_source = new RawTextPreviewSource(text, syntaxData);
			_sourcePath = target.Path;
		}

		var (first, end) = TextPreviewContent.WindowAround(target.Focus, _source.LineCount);
		return _source.Slice(first, end, target.Focus);
	}

	public void Dispose()
	{
		if (_disposed) return;
		_disposed = true;
		_ = DisposeSourceAsync();
	}

	private async Task DisposeSourceAsync()
	{
		await _gate.WaitAsync();
		_source?.Dispose();
		_source = null;
		_gate.Release();
	}
}

internal sealed class RawTextPreviewSource : IDisposable
{
	private readonly string _text;
	private readonly List<int> _lineStarts = [0];
	private readonly TreeSitterClient? _client;

	public int LineCount => _lineStarts.Count;

	public RawTextPreviewSource(string text, SyntaxData? syntaxData)
	{
		_text = PieceTable.NormalizeLineEndings(text);
		for (int i = 0; i < _text.Length; i++)
			if (_text[i] == '\n') _lineStarts.Add(i + 1);

		if (syntaxData is null) return;
		_client = new TreeSitterClient(ReadText, syntaxData);
		_client.ParseBuffer(_text);
	}

	public TextPreviewContent Slice(int first, int end, LSPTextRange? focus)
	{
		var highlights = _client is { Active: true }
			? _client.GetHighlights(LineStart(first), LineStart(end))
			: null;

		var lines = new List<PreviewLogicalLine>(end - first);
		for (int line = first; line < end; line++)
		{
			var lineStart = LineStart(line);
			var lineEnd = LineStart(line + 1);
			var syntax = highlights is null ? null : SyntaxLine.FromHighlights(highlights, lineStart, lineEnd);
			lines.Add(PreviewLogicalLine.Create(_text[lineStart..lineEnd], syntax));
		}
		return new(lines, first, focus);
	}

	private int LineStart(int line) => line < _lineStarts.Count ? _lineStarts[line] : _text.Length;

	private int ReadText(int offset, int length, Span<char> destination)
	{
		if (offset >= _text.Length) return 0;
		length = Math.Min(length, _text.Length - offset);
		_text.AsSpan(offset, length).CopyTo(destination);
		return length;
	}

	public void Dispose() => _client?.Dispose();
}
