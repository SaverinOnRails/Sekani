using Sekani.Integrations.TreeSitter;

namespace Sekani.EditorCore;

public sealed record SyntaxLine(TreeSitterHighlightSpan[] Spans)
{
	public static SyntaxLine FromHighlights(List<TreeSitterHighlightSpan> highlights, int start, int end)
	{
		var spans = new List<TreeSitterHighlightSpan>();
		foreach (var span in highlights)
		{
			var s = Math.Max(span.Start, start) - start;
			var e = Math.Min(span.End, end) - start;
			if (e > s)
				spans.Add(span with { Start = s, End = e });
		}
		return new SyntaxLine([.. spans]);
	}

	public IEnumerable<TreeSitterHighlightSpan> SpansWithin(int offset, int length)
	{
		var end = offset + length;
		foreach (var span in Spans)
		{
			var s = Math.Max(span.Start, offset);
			var e = Math.Min(span.End, end);
			if (e > s)
				yield return span with { Start = s - offset, End = e - offset };
		}
	}
}

public sealed class SyntaxCache : IDisposable
{
	private readonly PieceTable _pieceTable;
	private readonly TreeSitterClient _client;
	 
	//No weak reference here, Syntax line is not too heavy, worth keeping this longer with less cache misses
	private readonly List<SyntaxLine?> _cache = [];

	internal SyntaxCache(PieceTable pieceTable, TreeSitterClient client)
	{
		_pieceTable = pieceTable;
		_client = client;
		_pieceTable.BufferLineChangedEvent += PieceTableLineChanged;
		_client.SyntaxChanged += Invalidate;
	}

	public SyntaxLine? GetOrCreate(int line)
	{
		if (line < 0 || line >= _pieceTable.LineFeedCount) return null;

		_client.MaybeReparse();

		while (_cache.Count <= line)
			_cache.Add(null);

		if (_cache[line] is { } cached)
			return cached;

		var start = LineStart(line);
		var end = LineStart(line + 1);
		var syntaxLine = SyntaxLine.FromHighlights(_client.GetHighlights(start, end), start, end);
		_cache[line] = syntaxLine;
		return syntaxLine;
	}

	private int LineStart(int line) =>
		line < _pieceTable.LineFeedCount ? _pieceTable.GetOffset(new Coordinate(0, line)) : _pieceTable.BufferLength;

	private void Invalidate(int firstLine, int lastLine)
	{
		var last = Math.Min(lastLine, _cache.Count - 1);
		for (int i = Math.Max(firstLine, 0); i <= last; i++)
			_cache[i] = null;
	}

	private void PieceTableLineChanged(object? sender, BufferLineChangeData e)
	{
		var first = e.Range.First;
		var last = e.Range.Last ?? first;
		var count = last - first + 1;

		switch (e.Kind)
		{
			case BufferLineChangeKind.LineChanged:
				Invalidate(first, last);
				break;
			case BufferLineChangeKind.LineAdded:
				if (first <= _cache.Count)
					_cache.InsertRange(first, Enumerable.Repeat<SyntaxLine?>(null, count));
				break;
			case BufferLineChangeKind.LineRemoved:
				if (first < _cache.Count)
					_cache.RemoveRange(first, Math.Min(count, _cache.Count - first));
				break;
		}
	}

	public void Dispose()
	{
		_pieceTable.BufferLineChangedEvent -= PieceTableLineChanged;
		_client.SyntaxChanged -= Invalidate;
	}
}
