using Sekani.Integrations.LanguageServer;

namespace Sekani.EditorCore;

public class DocumentManager
{
	private readonly IEditorContext _context;
	public DocumentManager(IEditorContext context)
	{
		_context = context;
	}
	private List<DocumentView> _documentViews = [];

	public void OpenDocument(string path)
	{
		if (_context.ActiveDocumentView?.Document.FilePath != path) SaveJump();
		Activate(path);
	}

	private void Activate(string path)
	{
		var _view = _documentViews.FirstOrDefault(p => p.Document.FilePath == path);
		if (_view is not null)
		{
			SetActive(_view);
			return;
		}
		var document = new SekaniDocument(path, _context.ConfigManager, _context.Clipboard, _context.ToastManager, _context.LspManager);
		document.Edited += (documentEdit) => _context.Jumplist.ShiftForEdit(path, documentEdit.Offset, documentEdit.Delta);
		var view = new DocumentView(document);
		_documentViews.Add(view);
		SetActive(view);
	}

	public void SaveJump()
	{
		if (CurrentJump is { } jump) _context.Jumplist.Save(jump);
	}

	public void SaveJump(SelectionSet selections)
	{
		if (CurrentJump is { } jump) _context.Jumplist.Save(jump with { Selections = selections });
	}

	public bool JumpBack() => CurrentJump is { } current && GoTo(_context.Jumplist.Back(current));

	public bool JumpForward() => GoTo(_context.Jumplist.Next());

	private Jump? CurrentJump =>
		_context.ActiveDocumentView?.Document is { FilePath: { } path } document
			? new Jump(path, document.Selections)
			: null;

	private bool GoTo(Jump? jump)
	{
		if (jump is null || !File.Exists(jump.Path)) return false;
		Activate(jump.Path);
		if (_context.ActiveDocumentView is not { } view) return false;
		view.Document.Selections = jump.Selections.MapOffsets(offset => Math.Min(offset, view.Document.BufferLength));
		view.Document.UpdatePreferredVisualColumn();
		view.RevealCaret = true;
		return true;
	}

	public bool TryOpenLocation(Uri uri, LSPTextRange range)
	{
		if (!uri.IsFile || !File.Exists(uri.LocalPath)) return false;
		var path = uri.LocalPath;
		SaveJump();
		Activate(path);
		if (_context.ActiveDocumentView is not { } view || view.Document.FilePath != path) return false;
		var document = view.Document;
		var start = document.GetOffset(range.Start.ToCoordinate());
		var end = document.PrevGraphemeBoundary(document.GetOffset(range.End.ToCoordinate()));
		view.Document.SetAnchorAndHead(start, end);
		view.RevealCaret = true;
		return true;
	}

	public void CloseDocument(string path)
	{
		var view = _documentViews.FirstOrDefault(p => p.Document.FilePath == path);
		if (view is null) return;
		view.Close();
		_documentViews.Remove(view);

		if (_context.ActiveDocumentView == view)
		{
			SetActive(_documentViews.Count > 0 ? _documentViews[^1] : null);
		}
		_context.Jumplist.Clear(path);
		view.Document.Dispose();
	}


	private void SetActive(DocumentView? view)
	{
		_context.ActiveDocumentView = view;
	}

	//This will contain a lot more details eventually
	public List<string> GetOpenDocuments()
	{
		List<string> docs = [.. _documentViews.Select(p => p.Document.FilePath)];
		if (_context.ActiveDocumentView?.Document.FilePath is string activeFile)
		{
			var idx = docs.IndexOf(activeFile);
			if (idx > 0)
			{
				docs.RemoveAt(idx);
				docs.Insert(0, activeFile);
			}
		}
		return docs;
	}
}

public class DocumentView
{
	public SekaniDocument Document { get; init; }

	public LineCache? LineCache { get; set; }

	// View state
	public double ScrollXOffset { get; set; } = 0;
	public double ScrollYOffset { get; set; } = 0;
	public double TargetScrollYOffset { get; set; } = 0;
	public int FirstVisibleLogicalLineForRestore { get; set; } = 0;
	public int PreferredDragScrollVisualColumn { get; set; } = 0;
	public bool RevealCaret { get; set; }


	// Search state
	public IReadOnlyList<SearchHit> SearchHits { get; set; } = [];
	public int SearchHintActiveIndex { get; set; } = 0;

	public DocumentView(SekaniDocument document)
	{
		Document = document;
	}

	public void Close()
	{
		Document.Close();
	}
}
