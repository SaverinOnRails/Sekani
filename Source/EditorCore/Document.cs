using Sekani.EditorCore.Config;
using Sekani.Integrations.LanguageServer;
using Sekani.Integrations.TreeSitter;

namespace Sekani.EditorCore;

public sealed class SekaniDocument : IDisposable
{
	public bool IsReadOnly { get; set; } = false;
	private CancellationTokenSource _searchCancellationToken = new();
	public static readonly string NEW_LINE = "\n";
	private readonly Clipboard? _clipboard = null!;
	private IToastManager? _toastManager = null;

	//TODO: Should be sourced from language config
	private static readonly Dictionary<string, string> _autoPairs = new()
	{
		["("] = ")",
		["{"] = "}",
		["["] = "]",
		["\""] = "\"",
		["'"] = "'",
	};
	public Coordinate PrimaryCursorPosition
	{
		get
		{
			var position = _pieceTable.GetCoordinate(PrimaryCursorRange.Head);
			position.TrailVisualLine = PrimaryCursorRange.TrailVisualLine;
			return position;
		}
	}
	private LineCache? _lineCache;
	private SyntaxCache? _syntaxCache;
	public SyntaxCache? Syntax => TreeSitterClientActive ? _syntaxCache : null;

	//TODO: This should have a cache limit.
	private readonly LineCache _nonWrappingLineCache;
	private readonly TextContext _textContext;
	private readonly LspManager? _lsp;
	private TreeSitterClient? _treeSitterClient;
	private bool _disposed;

	private SelectionSet _selections;
	public SelectionSet Selections
	{
		get => _selections;
		set
		{
			_selections = value;
			if (_pendingIndent is { } pending && !IsPendingIndentValid(value, pending))
				_pendingIndent = null;
			SelectionsChanged?.Invoke(this, EventArgs.Empty);
		}
	}
	public event EventHandler? SelectionsChanged;
	public event Action<DocumentEdit>? Edited;

	private readonly record struct PendingIndent(int Offset, string Text);
	private PendingIndent? _pendingIndent;

	private static bool IsPendingIndentValid(SelectionSet selections, PendingIndent pending) =>
		selections.Count == 1 && !selections[0].HasActiveSelection && selections[0].Head == pending.Offset;

	public string? GetPendingIndent(Range cursor) =>
		_pendingIndent is { } pending && Selections.Count == 1 && !cursor.HasActiveSelection && cursor.Head == pending.Offset
			? pending.Text
			: null;

	public void ClearPendingIndent() => _pendingIndent = null;

	private void CommitPendingIndent()
	{
		if (_pendingIndent is not { } pending) return;
		_pendingIndent = null;
		if (!IsPendingIndentValid(Selections, pending)) return;
		var written = _pieceTable.Insert(pending.Text, pending.Offset);
		Selections = new([new Range(pending.Offset + written)], 0);
	}

	private bool TryRemovePendingIndentUnit()
	{
		if (_pendingIndent is not { } pending || !IsPendingIndentValid(Selections, pending)) return false;

		var text = pending.Text;
		int remove;
		if (text[^1] == '\t')
		{
			remove = 1;
		}
		else
		{
			int spaces = 0;
			while (spaces < text.Length && text[text.Length - 1 - spaces] == ' ') spaces++;
			int tabSize = Math.Max(1, _nonWrappingLineCache.TabSize);
			remove = spaces % tabSize == 0 ? Math.Min(tabSize, spaces) : spaces % tabSize;
			if (remove == 0) remove = 1;
		}

		var remaining = text[..^remove];
		_pendingIndent = remaining.Length == 0 ? null : pending with { Text = remaining };
		SelectionsChanged?.Invoke(this, EventArgs.Empty);
		return true;
	}

	private bool IsAtLineEnd(int offset) =>
		offset >= BufferLength || GetBufferText(offset, 1) is "\n" or "\r";

	private void InsertLineWithPendingIndent(int insertAt, bool caretOnInsertedLine, string indent)
	{
		var written = _pieceTable.Insert(NEW_LINE, insertAt);
		var caret = caretOnInsertedLine ? insertAt : insertAt + written;
		Selections = new([new Range(caret)], 0);
		_pendingIndent = indent.Length > 0 ? new PendingIndent(caret, indent) : null;
		UpdatePreferredVisualColumn();
	}

	public bool IsModified { get; private set; }
	public event EventHandler? ModifiedChanged;

	public LineEnding LineEnding => _pieceTable.DefaultLineEnding;

	private void SetModified(bool modified)
	{
		if (IsModified == modified) return;
		IsModified = modified;
		ModifiedChanged?.Invoke(this, EventArgs.Empty);
	}


	public Range PrimaryCursorRange => Selections.Ranges[Selections.PrimaryIndex];
	public int LineCount => _pieceTable.LineFeedCount;
	public int BufferLength => _pieceTable.BufferLength;
	public bool TreeSitterClientActive => _useTreesitter && _treeSitterClient?.Active == true;
	private int _preferredVisualColumn = 0;
	private bool _useTreesitter = true;

	public IReadOnlyList<Diagnostic> Diagnostics
	{
		get
		{
			if (_filePath is null || _lsp is null) return [];
			return _lsp.GetDiagnostics(_filePath);
		}
	}

	public LSPCompletionContext? Completions
	{
		get
		{
			if (_filePath is null || _lsp is null) return null;
			return _lsp.GetCompletions(_filePath);
		}
	}


	public event EventHandler? DiagnosticsChanged;
	public event EventHandler? CompletionsChanged;

	public void SetCursor(Coordinate pos)
	{
		Selections = Selections.WithPrimaryRange(new(_pieceTable.GetOffset(pos)));
	}

	public void GoToLine(int target, bool extendSelection)
	{
		var line = Math.Clamp(target - 1, 0, LineCount);
		if (extendSelection)
			MoveHead(GetOffset(new Coordinate(0, line)), Selections.PrimaryIndex);
		else
			SetCursor(new Coordinate(0, line));

	}

	public void PlaceCursorAtLineStart()
	{
		var line = PrimaryCursorPosition.Line;
		SetCursor(new Coordinate(0, line));
	}
	public void SetCursor(Range range)
	{
		Selections = Selections.WithPrimaryRange(range);
	}
	public void SetCursor(int anchor, int index, bool trailVisualLine = false)
	{
		Selections = Selections.WithRange(index, new(anchor, trailVisualLine));
	}

	public void SetCursor(List<Range> workingRanges, int anchor, int index, bool trailVisualLine = false)
	{
		workingRanges[index] = new(anchor, trailVisualLine);
	}

	public void MoveHead(int pos, int index, bool trailVisualLine = false)
	{
		Selections = Selections.WithHead(index, pos, GetPosAdvance, trailVisualLine);
	}

	private void MoveHead(List<Range> workingRanges, int pos, int index, bool trailVisualLine = false)
	{
		workingRanges[index] = workingRanges[index].MoveHead(pos, GetPosAdvance, trailVisualLine);
	}

	public void SetAnchorAndHead(int anchor, int head, bool trailVisualLine = false)
	{
		Selections = Selections.WithPrimaryRange(new(anchor, head, trailVisualLine));
	}
	public List<TreeSitterHighlightSpan> GetHighlights(int start, int end)
	{
		return _treeSitterClient?.GetHighlights(start, end) ?? [];
	}

	public int GetOffset(Coordinate pos) => _pieceTable.GetOffset(pos);
	public Coordinate GetCoordinate(int offset) => _pieceTable.GetCoordinate(offset);
	private string? _filePath = null;
	private Uri? _fileUri;
	public string FilePath => _filePath!;

	//piece table stuff;
	private readonly PieceTable _pieceTable;
	private bool _holdResetTransaction = false;

	void InitialSelection()
	{
		Selections = new([new(0)], 0);
	}

	public SekaniDocument(Clipboard? clipboard = null)
	{
		_pieceTable = new("");
		_nonWrappingLineCache = new(_pieceTable, tabSize: 4);
		_textContext = new(_pieceTable, _nonWrappingLineCache);
		_clipboard = clipboard;
		InitialSelection();
		BeginTransaction();
		SubscribeToEvents();
	}


	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}


	private void Dispose(bool disposing)
	{
		if (_disposed) return;
		_disposed = true;
		if (_lsp is not null)
		{
			_lsp.DiagnosticsChanged -= OnLspDiagnosticsChanged;
			_lsp.CompletionsChanged -= OnLspCompletionsChanged;
		}

		_syntaxCache?.Dispose();
		_syntaxCache = null;
		_treeSitterClient?.Dispose();
		_treeSitterClient = null;

		if (disposing)
		{
			_searchCancellationToken.Cancel();
			_searchCancellationToken.Dispose();
		}
	}

	public SekaniDocument(string filePath, ConfigManager configManager, Clipboard? clipboard, IToastManager toastManager, LspManager? lsp = null)
	{
		_lsp = lsp;
		_filePath = filePath;
		_fileUri = new Uri(filePath);
		var buffer = File.ReadAllText(filePath);
		InitialSelection();
		_pieceTable = new(buffer);
		_nonWrappingLineCache = new(_pieceTable, tabSize: 4);
		_textContext = new(_pieceTable, _nonWrappingLineCache);
		_clipboard = clipboard;
		_toastManager = toastManager;
		BeginTransaction();
		if (_useTreesitter)
		{
			switch (configManager.GetSyntaxDataForLanguage(filePath))
			{
				case SyntaxData syntaxData:
					_treeSitterClient = new(_pieceTable.Slice, syntaxData);
					_treeSitterClient.ParseBuffer(string.Concat(_pieceTable.OriginalBuffer)); //send normalised line endings
					if(_treeSitterClient.Active)
						_syntaxCache = new(_pieceTable,_treeSitterClient);
					break;
				case GrammarMissing missing:
					toastManager.ShowWarningToast("Syntax highlighting unavailable",
						$"Grammar for '{missing.Language}' is not installed. Treesitter is disabled.");
					break;
				case NoLanguage:
					break;
			}
		}
		SubscribeToEvents();
		_lsp?.OpenDocument(filePath, buffer);
	}

	private void OnLspDiagnosticsChanged(Uri uri)
	{
		if (_fileUri == uri)
		{
			DiagnosticsChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	public void BeginTransaction()
	{
		if (_holdResetTransaction)
		{
			_holdResetTransaction = false;
			return;
		}
		_pieceTable.BeginNewTransaction(Selections);
	}

	public void HoldResetTransaction()
	{
		_holdResetTransaction = true;
	}

	public void CommitTransaction()
	{
		_pieceTable.CommitTransaction(Selections);
	}

	private void SubscribeToEvents()
	{
		_pieceTable.BufferNetChangedEvent += BufferNetChanged;
		if (_lsp is not null)
		{
			_lsp.DiagnosticsChanged += OnLspDiagnosticsChanged;
			_lsp.CompletionsChanged += OnLspCompletionsChanged;
		}
	}

	private void OnLspCompletionsChanged(Uri uri)
	{
		if (_fileUri == uri)
		{
			CompletionsChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	private void BufferNetChanged(object? sender, BufferNetChangeData e)
	{
		_pendingIndent = null;
		SetModified(true);
		EditTreeSitter(e);
		//TODO: This does this per cursor when LSP specifies a way to do it per edit so it's kinda slow when we have many cursors
		EditLspDocument(e);
		Edited?.Invoke(new(e.StartOffset, e.Operation == BufferOperation.Insertion ? e.Length : -e.Length));
	}

	//inform the Language Server of changed to the buffer in memory
	private void EditLspDocument(BufferNetChangeData e)
	{
		if (_filePath is null || _lsp is null) return;
		_lsp.ChangeDocument(_filePath, CreateIncrementalLspChange(e), () => GetBufferText(0, BufferLength));
	}

	private TextDocumentContentChangedEvent CreateIncrementalLspChange(BufferNetChangeData e)
	{
		var start = GetCoordinate(e.StartOffset);
		var startPosition = new LSPTextPosition { Line = start.Line, Character = start.Col };

		TextDocumentContentChangedEvent change;
		if (e.Operation == BufferOperation.Insertion)
		{
			change = new TextDocumentContentChangeRangeEvent
			{
				Range = new() { Start = startPosition, End = startPosition },
				Text = GetBufferText(e.StartOffset, e.Length)
			};
		}
		else
		{
			var oldEnd = e.OldEndPointBeforeDelete!;
			change = new TextDocumentContentChangeRangeEvent
			{
				Range = new() { Start = startPosition, End = new LSPTextPosition { Line = oldEnd.Line, Character = oldEnd.Col } },
				Text = ""
			};
		}
		return change;
	}

	public string GetBufferText(int offset, int length)
	{
		if (length <= 0) return "";
		var buffer = new char[length];
		var written = _pieceTable.Slice(offset, length, buffer);
		return new string(buffer, 0, written);
	}

	//inform tree-sitter of changes to the buffer in memory
	private void EditTreeSitter(BufferNetChangeData e)
	{
		//convert all offsets to bytes
		if (!TreeSitterClientActive) return;
		TSInputEdit edit;
		if (e.Operation == BufferOperation.Insertion)
		{
			var start_byte = e.StartOffset * sizeof(ushort);
			var old_end_byte = start_byte;
			var new_end_byte = start_byte + e.Length * sizeof(ushort);

			var start_coord = GetCoordinate(e.StartOffset);
			var start_point = new TSPoint((uint)start_coord.Line, (uint)start_coord.Col * sizeof(ushort));
			var old_end_point = start_point;
			var new_end_coord = GetCoordinate(e.StartOffset + e.Length);
			var new_end_point = new TSPoint((uint)new_end_coord.Line, (uint)new_end_coord.Col * sizeof(ushort));

			edit = new()
			{
				start_byte = (uint)start_byte,
				old_end_byte = (uint)old_end_byte,
				new_end_byte = (uint)new_end_byte,

				start_point = start_point,
				old_end_point = old_end_point,
				new_end_point = new_end_point
			};
		}
		else
		{
			var start_byte = e.StartOffset * sizeof(ushort);
			var old_end_byte = start_byte + (e.Length * sizeof(ushort));
			var new_end_byte = start_byte;

			var start_coord = GetCoordinate(e.StartOffset);
			var start_point = new TSPoint((uint)start_coord.Line, (uint)start_coord.Col * sizeof(ushort));
			var old_end_coord = e.OldEndPointBeforeDelete;
			var old_end_point = new TSPoint((uint)old_end_coord!.Line, (uint)old_end_coord.Col * sizeof(ushort));
			var new_end_point = start_point;
			edit = new()
			{
				start_byte = (uint)start_byte,
				old_end_byte = (uint)old_end_byte,
				new_end_byte = (uint)new_end_byte,

				start_point = start_point,
				old_end_point = old_end_point,
				new_end_point = new_end_point
			};
		}
		_treeSitterClient?.ApplyEdit(edit);
	}

	public void TypeChars(string text)
	{
		CommitPendingIndent();
		int delta = 0;
		ForEachCursor((workingRanges, index) =>
		{
			TypeCharsCore(workingRanges, index, text, ref delta);
		});
		MaybeRequestCompletions(text, PrimaryCursorPosition);
	}

	private int? _completionWordStart;

	private void MaybeRequestCompletions(string text, Coordinate cursor)
	{
		if (string.IsNullOrEmpty(text) || _filePath is null) return;

		var wordStart = WordStart(PrimaryCursorRange.Head);
		if (wordStart != _completionWordStart || !text.All(LSPClient.IsWordChar))
		{
			ClearCompletions();
			_completionWordStart = wordStart;
		}
		RefreshCompletions(text, cursor);
	}

	private void UpdateCompletionsAfterDelete()
	{
		if (_completionWordStart is not { } wordStart) return;

		var head = PrimaryCursorRange.Head;
		if (head == 0 || WordStart(head) != wordStart)
		{
			CloseCompletions();
			return;
		}

		var cursor = PrimaryCursorPosition;
		if (head == wordStart && Completions?.RequestPosition.Character != cursor.Col)
		{
			ClearCompletions();
			_completionWordStart = wordStart;
		}
		RefreshCompletions(GetBufferText(head - 1, 1), cursor);
	}

	private void RefreshCompletions(string typed, Coordinate cursor)
	{
		CompletionsChanged?.Invoke(this, EventArgs.Empty);
		var position = new LSPTextPosition { Line = cursor.Line, Character = cursor.Col };
		if (Completions?.CanFilterTo(position) == true) return;
		_lsp?.MaybeRequestCompletions(_filePath!, typed, position);
	}

	private void CloseCompletions()
	{
		ClearCompletions();
		CompletionsChanged?.Invoke(this, EventArgs.Empty);
	}

	public void ClearCompletions()
	{
		_completionWordStart = null;
		if (_filePath is null || _lsp is null) return;
		_lsp.ClearCompletions(_filePath);
	}

	private sealed class CompletionRegion
	{
		public required int Caret { get; set; }
		public required int Start { get; set; }
		public required string OriginalText { get; init; }
		public int CurrentLength { get; set; }
		public int NewCaret { get; set; }

		public int OriginalEnd => Start + OriginalText.Length;

		public void Shift(int amount)
		{
			Caret += amount;
			Start += amount;
		}
	}

	private sealed class CompletionPreview
	{
		public required LSPCompletionContext Context { get; init; }
		public required int PrimaryCaret { get; init; }
		public required int PrimaryIndex { get; init; }
		public required List<CompletionRegion> Regions { get; init; }
		public required int[] CursorRegion { get; init; }
		public CompletionItem? Item { get; set; }
	}

	private CompletionPreview? _completionPreview;

	public bool IsCompletionPreviewActive => _completionPreview is not null;

	public void PreviewCompletion(LSPCompletionContext context, CompletionItem item)
	{
		var preview = _completionPreview ??= BeginCompletionPreview(context);
		RestoreCompletionRegions(preview);
		var (before, after, text) = ResolveRelativeCompletionEdit(preview, item);
		ApplyCompletionToRegions(preview, before, after, text);
		preview.Item = item;
	}

	public void CommitCompletionPreview()
	{
		var preview = _completionPreview;
		if (preview is null) return;
		_completionPreview = null;

		// TODO:HANDLE RESOLVE
		// Thanks Claude
		if (preview.Item is { AdditionalTextEdits: { Length: > 0 } additional } item)
		{
			Console.WriteLine("has additional edits");
			RestoreCompletionRegions(preview);
			var (before, after, text) = ResolveRelativeCompletionEdit(preview, item);

			var edits = additional
				.Select(e => (Start: GetOffset(e.Range.Start.ToCoordinate()), End: GetOffset(e.Range.End.ToCoordinate()), e.NewText))
				.Where(e => !preview.Regions.Any(r => e.Start < r.OriginalEnd && e.End > r.Start))
				.OrderByDescending(e => e.Start)
				.ToList();

			foreach (var (editStart, editEnd, editText) in edits)
			{
				var written = ReplaceText(editStart, editEnd, editText);
				int change = written - (editEnd - editStart);
				foreach (var region in preview.Regions)
				{
					if (region.Start >= editEnd) region.Shift(change);
				}
			}
			ApplyCompletionToRegions(preview, before, after, text);
		}

		ClearCompletions();
		BeginTransaction();
	}

	private CompletionPreview BeginCompletionPreview(LSPCompletionContext context)
	{
		var primaryCaret = PrimaryCursorRange.Head;
		int primaryStart = WordStart(primaryCaret);
		int primaryEnd = WordEnd(primaryCaret);
		foreach (var candidate in context.CompletionList)
		{
			var (candidateStart, candidateEnd, _) = ResolveCompletionEdit(context, candidate, primaryCaret);
			primaryStart = Math.Min(primaryStart, candidateStart);
			primaryEnd = Math.Max(primaryEnd, candidateEnd);
		}
		int before = primaryCaret - primaryStart;
		int after = primaryEnd - primaryCaret;

		var regions = new List<CompletionRegion>();
		var cursorRegion = new int[Selections.Count];
		for (int i = 0; i < Selections.Count; i++)
		{
			var caret = Selections[i].Head;
			var line = GetCoordinate(caret).Line;
			var lineStart = GetOffset(new Coordinate(0, line));
			var lineEnd = lineStart + _pieceTable.PrintCleanLine(line).TrimEnd('\r', '\n').Length;
			var start = Math.Max(lineStart, caret - before);
			var end = Math.Max(caret, Math.Min(lineEnd, caret + after));

			if (regions.Count > 0 && start < regions[^1].OriginalEnd)
			{
				cursorRegion[i] = regions.Count - 1;
				continue;
			}
			cursorRegion[i] = regions.Count;
			regions.Add(new CompletionRegion
			{
				Caret = caret,
				Start = start,
				OriginalText = GetBufferText(start, end - start),
				CurrentLength = end - start,
			});
		}

		BeginTransaction();
		return new CompletionPreview
		{
			Context = context,
			PrimaryCaret = primaryCaret,
			PrimaryIndex = Selections.PrimaryIndex,
			Regions = regions,
			CursorRegion = cursorRegion,
		};
	}

	private (int Before, int After, string Text) ResolveRelativeCompletionEdit(CompletionPreview preview, CompletionItem item)
	{
		var (start, end, text) = ResolveCompletionEdit(preview.Context, item, preview.PrimaryCaret);
		return (preview.PrimaryCaret - start, end - preview.PrimaryCaret, text);
	}

	private void RestoreCompletionRegions(CompletionPreview preview)
	{
		if (preview.Item is null) return;
		foreach (var region in preview.Regions)
		{
			ReplaceText(region.Start, region.Start + region.CurrentLength, region.OriginalText);
			region.CurrentLength = region.OriginalText.Length;
		}
	}

	private void ApplyCompletionToRegions(CompletionPreview preview, int before, int after, string text)
	{
		int delta = 0;
		foreach (var region in preview.Regions)
		{
			int start = Math.Clamp(region.Caret - before, region.Start, region.Caret);
			int end = Math.Clamp(region.Caret + after, region.Caret, region.OriginalEnd);
			var written = ReplaceText(start + delta, end + delta, text);
			int change = written - (end - start);
			region.CurrentLength = region.OriginalText.Length + change;
			region.NewCaret = start + delta + written;
			delta += change;
		}

		var ranges = new List<Range>(preview.CursorRegion.Length);
		foreach (var regionIndex in preview.CursorRegion)
		{
			ranges.Add(new Range(preview.Regions[regionIndex].NewCaret));
		}
		Selections = new SelectionSet(ranges, preview.PrimaryIndex);
		UpdatePreferredVisualColumn();
	}

	private (int Start, int End, string Text) ResolveCompletionEdit(LSPCompletionContext context, CompletionItem item, int caretOffset)
	{
		var caret = GetCoordinate(caretOffset);
		var req = context.RequestPosition;
		int typedSinceRequest = caret.Line == req.Line ? caret.Col - req.Character : 0;

		string text = item.TextEditText ?? item.InsertText ?? item.Label;
		LSPTextRange? range = null;
		if (item.TextEdit is { } edit)
		{
			switch (edit)
			{
				case Integrations.LanguageServer.TextEdit te:
					range = te.Range;
					text = te.NewText;
					break;
				case InsertReplaceEdit ir:
					range = ir.Replace;
					text = ir.NewText;
					break;
			}
		}

		int start;
		int end;
		if (range is not null)
		{
			start = GetOffset(range.Start.ToCoordinate());
			end = Math.Max(caretOffset, GetOffset(range.End.ToCoordinate()) + typedSinceRequest);
		}
		else
		{
			start = context.QueryStart is { } queryStart ? GetOffset(queryStart.ToCoordinate()) : WordStart(caretOffset);
			end = WordEnd(caretOffset);
		}
		start = Math.Clamp(start, 0, caretOffset);
		end = Math.Clamp(end, caretOffset, BufferLength);
		return (start, end, text);
	}

	private int ReplaceText(int start, int end, string text)
	{
		if (end > start) _pieceTable.Delete(start, end - start);
		return _pieceTable.Insert(text, start);
	}

	public Coordinate GetCompletionQueryStart(LSPCompletionContext context)
	{
		if (context.QueryStart is { } start)
			return new Coordinate(start.Character, start.Line);
		var requestOffset = Math.Min(GetOffset(context.RequestPosition.ToCoordinate()), PrimaryCursorRange.Head);
		return GetCoordinate(WordStart(requestOffset));
	}

	//Perform guess work for completion word boundary
	private int WordStart(int offset)
	{
		while (offset > 0 && LSPClient.IsWordChar(GetBufferText(offset - 1, 1)[0])) offset--;
		return offset;
	}

	private int WordEnd(int offset)
	{
		var length = BufferLength;
		while (offset < length && LSPClient.IsWordChar(GetBufferText(offset, 1)[0])) offset++;
		return offset;
	}

	public void UpdatePreferredVisualColumn()
	{
		if (_lineCache is null)
			return;
		var pos = _pieceTable.GetCoordinate(PrimaryCursorRange.Head);
		var layout = _lineCache.GetOrCreate(pos.Line);

		if (layout is null)
			return;

		var visual = layout.GetVisualCoordinate(PrimaryCursorPosition);

		_preferredVisualColumn = visual.VisualCol;
	}

	public void CaretRight(int count, bool extendSelection) =>
		MoveCaretHorizontal(count, extendSelection);

	public void CaretLeft(int count, bool extendSelection) =>
		MoveCaretHorizontal(-count, extendSelection);

	private void MoveCaretHorizontal(int count, bool extendSelection)
	{
		BeginTransaction();
		MoveCursors(range => Movement.Horizontal(_textContext, range, count, extendSelection));
		UpdatePreferredVisualColumn();
	}

	private void DeleteCharsCore(List<Range> workingRanges, int cursorIndex, int startOffset, int length, ref int delta)
	{
		var deletePos = startOffset - delta;
		//delete auto pair from the inside 
		if (length == 1 &&
			GetBufferText(deletePos, 1) is var curr &&
			_autoPairs.TryGetValue(curr, out string? pair) &&
			pair is not null &&
			deletePos + 1 + pair.Length <= BufferLength &&
			GetBufferText(deletePos + 1, pair.Length) == pair)
		{
			length += pair.Length;
		}
		if (length > 0)
		{
			_pieceTable.Delete(deletePos, length);
			SetCursor(workingRanges, deletePos, cursorIndex);
			delta += length;
		}
	}
	public void DeleteSelection(bool noHistoryCommit = false)
	{
		BeginTransaction();
		var spans = new (int Start, int Length)[Selections.Count];
		for (int i = 0; i < Selections.Count; i++)
		{
			var textspan = Selections[i].GetTextSpan(GetPosAdvance);
			var start = textspan.Start;
			var end = Math.Min(textspan.End, BufferLength);
			spans[i] = (start, Math.Max(0, end - start));
		}
		int delta = 0;
		ForEachCursor((workingRanges, index) =>
		{
			var (start, length) = spans[index];
			DeleteCharsCore(workingRanges, index, start, length, ref delta);
		});
		if (!noHistoryCommit)
			CommitTransaction();
	}

	public void BackSpace(Coordinate pos)
	{
		if (TryRemovePendingIndentUnit()) return;
		int delta = 0;
		var spans = new (int Start, int Length)[Selections.Count];
		for (int i = 0; i < Selections.Count; i++)
		{
			var head = Selections[i].Head;
			if (head == 0)
			{
				spans[i] = (-1, -1);
				continue;
			}
			var start = PrevGraphemeBoundary(head);
			var length = head - start;
			spans[i] = (start, length);

		}
		ForEachCursor((workingRanges, index) =>
		{
			var (start, length) = spans[index];
			if (start != -1)
			{
				DeleteCharsCore(workingRanges, index, start, length, ref delta);
			}
		});
		UpdatePreferredVisualColumn();
		UpdateCompletionsAfterDelete();
	}

	public void CaretUp(int count, bool extendSelection) =>
		MoveCaretVertical(count, CaretVerticalDirection.Up, extendSelection);

	public void CaretDown(int count, bool extendSelection) =>
		MoveCaretVertical(count, CaretVerticalDirection.Down, extendSelection);

	private void MoveCaretVertical(int count, CaretVerticalDirection direction, bool extendSelection)
	{
		if (_lineCache is null) throw new InvalidOperationException();
		BeginTransaction();
		var context = new TextContext(_pieceTable, _lineCache);
		MoveCursors(range => Movement.Vertical(context, range, direction, _preferredVisualColumn, count, extendSelection));
	}

	private void MoveCursors(Func<Range, Range> move) => Selections = Selections.Transform(move);

	public int GetPosAdvance(int offset, int count) => Movement.Advance(_textContext, offset, count);

	public int NextGraphemeBoundary(int offset) => Movement.NextGraphemeBoundary(_textContext, offset);

	public int PrevGraphemeBoundary(int offset) => Movement.PrevGraphemeBoundary(_textContext, offset);

	public void SelectToWordMotion(WordSelectMotion motion, int count, bool extendSelection) =>
		MoveCursors(range => Movement.Word(_textContext, range, motion, count, extendSelection));

	public LineCache CreateLineCache(int tabSize, bool wordWrap, int maxVisualColsPerLine)
	{
		_lineCache = new LineCache(_pieceTable, tabSize, wordWrap, maxVisualColsPerLine);
		_nonWrappingLineCache.TabSize = tabSize;
		return _lineCache;
	}

	public void SelectAll()
	{
		var head = BufferLength;
		Selections = new([new(0, head)]);
	}

	public void Undo(int motionCount)
	{
		_pieceTable.DoUndo(out SelectionSet? selectionSet);
		if (selectionSet is not null)
		{
			Selections = new(selectionSet.Value);
		}
		else {
			_toastManager!.ShowSimpleToast("Already at oldest change");
		}
	}

	public void Redo(int motionCount)
	{
		_pieceTable.DoRedo(out SelectionSet? selectionSet);
		if (selectionSet is not null)
		{
			Selections = new(selectionSet.Value);
		}
		else {
			_toastManager!.ShowSimpleToast("Already at newest change");
		}
	}
	public void AddNewLineUnderSelection()
	{
		BeginTransaction();
		if (Selections.Count == 1)
		{
			var line = GetCoordinate(Selections[0].To).Line;
			var lineEnd = GetOffset(new Coordinate(0, line)) + _nonWrappingLineCache.GetOrCreate(line)!.LastGraphemeOffset();
			if (!IsDelimiterSandwich(lineEnd))
			{
				InsertLineWithPendingIndent(lineEnd, caretOnInsertedLine: false, ComputeIndentRelative(lineEnd, 0));
				return;
			}
		}
		var insertions = new (int Offset, NewLineIndent Plan)[Selections.Count];
		for (int i = 0; i < Selections.Count; i++)
		{
			var cursor = Selections[i];
			var coord = GetCoordinate(cursor.To);
			var line = coord.Line;
			var lineStartOffset = GetOffset(new Coordinate(0, line));
			var endOfLine = _nonWrappingLineCache.GetOrCreate(line)!.LastGraphemeOffset();
			var offset = lineStartOffset + endOfLine;
			insertions[i] = (offset, ComputeIndent(offset, 0));
		}
		int delta = 0;
		ForEachCursor((workingRanges, index) =>
		{
			var (offset, plan) = insertions[index];
			InsertAtWithCursor(
				workingRanges,
				index,
				offset,
				plan.BeforeCursor + plan.AfterCursor,
				plan.BeforeCursor.Length,
				ref delta);
		});
		UpdatePreferredVisualColumn();
	}

	private void TypeCharsCore(List<Range> workingRanges,
								int cursorIndex,
								string text,
								ref int delta)
	{
		var insertOffset = workingRanges[cursorIndex].Head;
		TypeCharsCore(workingRanges, cursorIndex, insertOffset, text, ref delta);
	}

	private void TypeCharsCore(List<Range> workingRanges,
								int cursorIndex,
								int insertOffset,
								string text,
								ref int delta)
	{
		var insertPos = insertOffset + delta;

		bool canPairNextChar = insertPos >= BufferLength ||
			(GetBufferText(insertPos, 1)[0] is var next &&
			!char.IsLetterOrDigit(next) && next != '_');

		bool shouldAutoPair = _autoPairs.TryGetValue(text, out string? pair) &&
			pair is not null &&
			canPairNextChar;

		if (shouldAutoPair)
		{
			text += pair;
		}

		var written = _pieceTable.Insert(text, insertPos);
		var cursorHead = insertPos + written;
		if (shouldAutoPair)
		{
			cursorHead -= pair!.Length; //put cursor before the pair end
		}
		workingRanges[cursorIndex] = new(cursorHead);
		delta += written;
		UpdatePreferredVisualColumn();
	}


	public void TrySave()
	{
		if (_filePath is null) TryCreateFileAndSave();
		else
		{
			SaveCore();
		}
	}

	private void TryCreateFileAndSave()
	{
		throw new NotImplementedException();
	}

	private void SaveCore()
	{
		if (_filePath is null) return;
		var text = _pieceTable.Print();
		File.WriteAllText(_filePath, text);
		SetModified(false);
	}

	public void PlaceCursorBeforeSelection()
	{
		ForEachCursor((workingRanges, index) =>
		{
			var cursor = workingRanges[index];
			var lower = cursor.From;
			var higher = cursor.To;
			if (!cursor.HasActiveSelection) return;
			workingRanges[index] = new(higher, lower);
		});
	}

	private void ForEachCursor(Action<List<Range>, int> action)
	{
		//cursors are already sorted
		List<Range> workingRanges = [.. Selections.Ranges];
		for (int i = 0; i < workingRanges.Count; i++)
		{
			action(workingRanges, i);
		}
		Selections = new SelectionSet(workingRanges, Selections.PrimaryIndex);
	}

	public void PlaceCursorAfterSelection()
	{
		// var lower = CaretRange.Lower;
		// var sethigh = GetHigherEnd(CaretRange);
		// MoveHead(sethigh);
	}

	public void PlaceCursorAtLineStart(bool extendSelection) =>
		MoveCursors(range => Movement.LineStart(_textContext, range, extendSelection));

	public void PlaceCursorAtLineEnd(bool extendSelection) =>
		MoveCursors(range => Movement.LineEnd(_textContext, range, extendSelection));

	public void SelectLine(int count) =>
		MoveCursors(range => Movement.SelectLine(_textContext, range, count));

	public void AddNewLineAboveSelection()
	{
		BeginTransaction();
		if (Selections.Count == 1)
		{
			var line = GetCoordinate(Selections[0].From).Line;
			var lineStart = GetOffset(new Coordinate(0, line));
			InsertLineWithPendingIndent(lineStart, caretOnInsertedLine: true, ComputeIndentRelative(lineStart, 0));
			return;
		}
		var insertions = new (int Offset, string Indent)[Selections.Count];
		for (int i = 0; i < Selections.Count; i++)
		{
			var cursor = Selections[i];
			var coord = GetCoordinate(cursor.From);
			var line = coord.Line;
			var lineStartOffset = GetOffset(new Coordinate(0, line));
			insertions[i] = (lineStartOffset, ComputeIndentRelative(lineStartOffset, 0));
		}
		int delta = 0;
		ForEachCursor((workingRanges, index) =>
		{
			var (offset, indent) = insertions[index];
			InsertAtWithCursor(
				workingRanges,
				index,
				offset,
				indent + NEW_LINE,
				indent.Length,
				ref delta);
		});
		UpdatePreferredVisualColumn();
	}


	//For tests
	internal string Print()
	{
		return _pieceTable.Print();
	}

	public async Task YankSelection()
	{
		if (_clipboard is null) return;
		var textspanend = PrimaryCursorRange.GetTextSpan(GetPosAdvance).End;
		int width = textspanend - PrimaryCursorRange.From;
		var buf = new char[textspanend - PrimaryCursorRange.From];
		var written = _pieceTable.Slice(PrimaryCursorRange.From, width, buf.AsSpan());
		var text = buf.AsSpan()[..written];
		await _clipboard.Yank(text.ToString());
	}

	public Task YankSelectionAsync() => YankSelection();

	public Task PasteAfterSelection(int count = 1) => Paste(after: true, count);

	public Task PasteBeforeSelection(int count = 1) => Paste(after: false, count);

	private async Task Paste(bool after, int count)
	{
		if (_clipboard is null) return;
		var text = await _clipboard.Paste();
		if (string.IsNullOrEmpty(text)) return;
		text = PieceTable.NormalizeLineEndings(text);
		if (count > 1) text = string.Concat(Enumerable.Repeat(text, count));
		bool linewise = text.EndsWith('\n');

		var insertions = new (int Offset, string Text)[Selections.Count];
		for (int i = 0; i < Selections.Count; i++)
			insertions[i] = GetPasteInsertion(Selections[i], text, linewise, after);

		BeginTransaction();
		int delta = 0;
		ForEachCursor((workingRanges, index) =>
		{
			var (offset, insert) = insertions[index];
			var insertPos = offset + delta;
			_pieceTable.Insert(insert, insertPos);
			var lastCharLength = insert.Length > 1 && char.IsSurrogatePair(insert[^2], insert[^1]) ? 2 : 1;
			workingRanges[index] = new(insertPos, insertPos + insert.Length - lastCharLength);
			delta += insert.Length;
		});
		CommitTransaction();
		UpdatePreferredVisualColumn();
	}

	private (int Offset, string Text) GetPasteInsertion(Range range, string text, bool linewise, bool after)
	{
		var span = range.GetTextSpan(GetPosAdvance);
		var start = Math.Min(span.Start, BufferLength);
		var end = Math.Min(span.End, BufferLength);
		if (!linewise) return (after ? end : start, text);

		if (!after) return (GetOffset(new Coordinate(0, GetCoordinate(start).Line)), text);

		var line = GetCoordinate(Math.Max(start, end - 1)).Line;
		if (line + 1 < LineCount) return (GetOffset(new Coordinate(0, line + 1)), text);
		if (GetOffset(new Coordinate(0, line)) == BufferLength) return (BufferLength, text);
		return (BufferLength, "\n" + text[..^1]);
	}

	public async Task<List<SearchHit>> FindInSelection(string text, SelectionSet originalSelectionSet)
	{
		_searchCancellationToken.Cancel();
		_searchCancellationToken.Dispose();
		_searchCancellationToken = new CancellationTokenSource();
		var token = _searchCancellationToken.Token;
		try
		{
			var searchTasks = new List<Task<List<SearchHit>>>(originalSelectionSet.Count);
			for (int i = 0; i < originalSelectionSet.Count; i++)
			{
				var cursor = originalSelectionSet[i];
				var textspan = cursor.GetTextSpan(GetPosAdvance);
				searchTasks.Add(_pieceTable.SearchAsync(text, textspan.Start, textspan.End, token));
			}
			IEnumerable<SearchHit>[] results = await Task.WhenAll(searchTasks);
			var searchHits = new List<SearchHit>();
			foreach (var hits in results)
			{
				searchHits.AddRange(hits);
			}

			// Create a selection for each result
			var newranges = new List<Range>(searchHits.Count);
			foreach (var p in searchHits)
			{
				var prev = PrevGraphemeBoundary(p.Offset + p.Length);
				newranges.Add(new Range(p.Offset, prev));
			}
			if (newranges.Count > 0)
			{
				Selections = new(newranges);
			}
			return searchHits;
		}
		catch (OperationCanceledException)
		{
			return [];
		}
	}
	//Search the whole document for the query
	public async Task<(List<SearchHit> Hits, int TargetIndex)> FindInDocumentAsync(
		string text,
		int offset)
	{
		_searchCancellationToken.Cancel();
		_searchCancellationToken.Dispose();
		_searchCancellationToken = new();
		try
		{
			var hits = await _pieceTable.SearchAsync(
				text, 0, BufferLength, _searchCancellationToken.Token);

			if (hits.Count == 0)
				return ([], 0);

			int targetIndex = hits.FindIndex(p => p.Offset >= offset);
			if (targetIndex == -1)
				targetIndex = 0;

			var targetHit = hits[targetIndex];
			var prev = PrevGraphemeBoundary(targetHit.Offset + targetHit.Length);
			SetAnchorAndHead(
				targetHit.Offset,
				prev);

			return (hits, targetIndex);
		}
		catch (OperationCanceledException)
		{
			return ([], 0);
		}
	}


	public void DuplicateRanges(int count = 1, CaretVerticalDirection direction = CaretVerticalDirection.Down)
	{
		if (count <= 0) return;
		Selections = Movement.DuplicateRanges(_textContext, Selections, count, direction);
	}

	public void CollapseCursors()
	{
		List<Range> ranges = [];
		for (int i = 0; i < Selections.Count; i++)
		{
			var range = Selections[i];
			if (i != Selections.PrimaryIndex) continue;
			ranges.Add(range);
		}
		Selections = new(ranges);
	}
	public void Close()
	{
		CommitCompletionPreview();
		ClearCompletions();
		if (_filePath is not null)
		{
			_lsp?.CloseDocument(_filePath);
		}
	}

	private readonly record struct NewLineIndent(string BeforeCursor, string AfterCursor);

	private bool IsDelimiterSandwich(int offset)
	{
		if (offset <= 0 || offset >= BufferLength) return false;
		return GetBufferText(offset - 1, 2) is "{}" or "()" or "[]";
	}

	private string ComputeIndentRelative(int offset, int direction)
	{
		var line = GetCoordinate(offset).Line;
		var refLine = line + direction;
		if (refLine < 0) return "";
		if (refLine >= LineCount) return "";
		var text = _pieceTable.PrintCleanLine(refLine);
		int len = 0;
		while (len < text.Length && (text[len] == ' ' || text[len] == '\t'))
			len++;
		return text[..len];
	}

	private NewLineIndent ComputeIndent(int offset, int direction = 0)
	{
		var relative = ComputeIndentRelative(offset, direction);
		if (IsDelimiterSandwich(offset))
		{
			return new(
				BeforeCursor: NEW_LINE + relative + "\t",
				AfterCursor: NEW_LINE + relative);
		}

		return new(
			BeforeCursor: NEW_LINE + relative,
			AfterCursor: "");
	}

	private void InsertAtWithCursor(
		List<Range> workingRanges,
		int cursorIndex,
		int baseOffset,
		string text,
		int cursorOffsetInText,
		ref int delta)
	{
		var insertPos = baseOffset + delta;
		var written = _pieceTable.Insert(text, insertPos);
		workingRanges[cursorIndex] = new(insertPos + cursorOffsetInText);
		delta += written;
	}

	public void EnterNewLine()
	{
		CloseCompletions();
		BeginTransaction();
		if (Selections.Count == 1 && !Selections[0].HasActiveSelection)
		{
			var head = Selections[0].Head;
			if (_pendingIndent is { } pending && pending.Offset == head)
			{
				InsertLineWithPendingIndent(head, caretOnInsertedLine: false, pending.Text);
				return;
			}
			if (IsAtLineEnd(head) && !IsDelimiterSandwich(head))
			{
				InsertLineWithPendingIndent(head, caretOnInsertedLine: false, ComputeIndentRelative(head, 0));
				return;
			}
		}
		int delta = 0;
		ForEachCursor((workingRanges, index) =>
		{
			var baseOffset = workingRanges[index].Head;
			var plan = ComputeIndent(baseOffset + delta, 0);
			InsertAtWithCursor(
				workingRanges,
				index,
				baseOffset,
				plan.BeforeCursor + plan.AfterCursor,
				plan.BeforeCursor.Length,
				ref delta);
		});
		UpdatePreferredVisualColumn();
	}
}

public readonly record struct DocumentEdit(int Offset, int Delta);
