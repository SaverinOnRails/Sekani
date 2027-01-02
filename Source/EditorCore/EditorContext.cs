namespace Sekani.EditorCore;

using Sekani.EditorCore.Config;
using Sekani.Integrations.LanguageServer;

public interface IEditorContext
{
    public string? MotionCountBuffer { get; }

    public void HandleCommand(string command);

    public Mode Mode { get; set; }

    public Clipboard Clipboard { get; }

    public ISmallInputPromptContext? SmallInputPromptContext { get; set; }

    public IBigInputPromptContext? BigInputPromptContext { get; set; }

    void RaisePanelClosed(object? sender);

    event EventHandler? PanelClosed;

    public DocumentView? ActiveDocumentView { get; set; }

    public DocumentManager DocumentManager { get; }

    public ProjectManager ProjectManager { get; }

    public ConfigManager ConfigManager { get; }

    public IToastManager ToastManager { get; }

    public LspManager LspManager { get; }

    //Does this really belong on the EditorContext?
    public IThemeManager ThemeManager { get; }

    public Jumplist Jumplist { get; }

}


public interface ISmallInputPromptContext
{
    public void Commit();
}

public interface IBigInputPromptContext
{
    public void Commit(int index);
}

public readonly record struct BigInputPromptListEntry(int ItemIndex, string Label);

public abstract class BigInputPromptListContext : IBigInputPromptContext
{
    public abstract IReadOnlyList<BigInputPromptListEntry> Entries { get; }
    protected readonly IEditorContext _editorContext;
    public virtual bool HasPreview { get; } = true;

    protected BigInputPromptListContext(IEditorContext context)
    {
        _editorContext = context;
    }

    public virtual FilePreviewTarget? PreviewFor(int index) => null;

    public abstract void Commit(int index);
}

public abstract class BigInputPromptListContext<T> : BigInputPromptListContext
{
    public IReadOnlyList<T> Items { get; }
    public override IReadOnlyList<BigInputPromptListEntry> Entries { get; }

    protected BigInputPromptListContext(IReadOnlyList<T> items, Func<T, string> label, IEditorContext context)
        : base(context)
    {
        Items = items;
        Entries = [.. items.Select((item, index) => new BigInputPromptListEntry(index, label(item)))];
    }

    // public T? Selected => SelectedIndex >= 0 && SelectedIndex < Items.Count ? Items[SelectedIndex] : default;
}

public class BigInputPrompBufferPickerContext : BigInputPromptListContext<string>
{
    public BigInputPrompBufferPickerContext(IReadOnlyList<string> openDocuments, IEditorContext context)
        : base(openDocuments, path => path, context) { }

    public override FilePreviewTarget? PreviewFor(int index) => new FilePreviewTarget(Items[index]);

    public override void Commit(int index)
    {
        var selected = Items[index];
        if (selected is { } path) _editorContext.DocumentManager.OpenDocument(path);
    }
}

public class CommandPaletteContext : BigInputPromptListContext<string>
{
    public CommandPaletteContext(IReadOnlyList<string> commands, IEditorContext context)
        : base(commands, command => command, context) { }

    public override bool HasPreview { get; } = false;

    public override void Commit(int index)
    {
        var selected = Items[index];
        if (selected is { } command) _editorContext.HandleCommand(command);
    }
}

public class LocationPickerContext : BigInputPromptListContext<LspLocation>
{
    public LocationPickerContext(IReadOnlyList<LspLocation> locations, IEditorContext context)
        : base(locations, Describe, context) { }

    private static string Describe(LspLocation location)
    {
        var start = location.Range.Start;
        return $"{location.Uri.LocalPath}:{start.Line + 1}:{start.Character + 1}";
    }

    public override FilePreviewTarget? PreviewFor(int index)
    {
        var location = Items[index];
        return location.Uri.IsFile ? new FilePreviewTarget(location.Uri.LocalPath, location.Range) : null;
    }

    public override void Commit(int index)
    {
        if (index < 0 || index >= Items.Count) return;
        var location = Items[index];
        if (!_editorContext.DocumentManager.TryOpenLocation(location.Uri, location.Range))
            _editorContext.ToastManager.ShowWarningToast("Cannot open location", location.Uri.ToString());
    }
}

public class SmallInputPromptSearchContext : ISmallInputPromptContext
{
    public SmallInputPromptSearchContext(Range originalRange, SmallInputPromptSearchType type, SelectionSet originalSelectionSet)
    {
        OriginalCaretRange = originalRange;
        Type = type;
        OriginalSelectionSet = originalSelectionSet;
    }
    public string? SearchTerm { get; set; }

    public SmallInputPromptSearchType Type { get; init; }

    public event EventHandler<string?>? SearchTermUpdated;

    public void RaiseSearchTermUpdated() => SearchTermUpdated?.Invoke(this, SearchTerm);

    public void Commit()
    {
        Committed = true;
    }

    public Range OriginalCaretRange { get; private set; }

    public SelectionSet OriginalSelectionSet { get; private set; }

    public event EventHandler? SearchHitsUpdated;

    public bool Committed { get; private set; } = false;

    private List<SearchHit> _searchHits = [];
    public List<SearchHit> SearchHits
    {
        get => _searchHits;
        set
        {
            _searchHits = value;
            SearchHitsUpdated?.Invoke(this, EventArgs.Empty);
        }
    }
    public int SearchHitOriginalIndex { get; set; }
}

public enum SmallInputPromptSearchType
{
    Buffer,
    Selection
}


