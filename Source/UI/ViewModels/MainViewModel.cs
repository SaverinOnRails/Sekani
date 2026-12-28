using System;
using System.IO;
using Avalonia.Input.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using Sekani.EditorCore;
using Sekani.EditorCore.Config;
using SekaniUI.Models;
namespace SekaniUI.ViewModels;

public partial class MainViewModel : ViewModelBase, IEditorContext
{
    public Sekani.EditorCore.Clipboard Clipboard { get; set; } = null!;
    public event EventHandler? PanelClosed;

    public DocumentManager DocumentManager { get; }
    public ProjectManager ProjectManager { get; }

    private readonly EditorCommands _commands;

    public MainViewModel(IClipboard? clipboard, string? initialPath = null)
    {
        CreateClipboard(clipboard);

        //Managers 
        DocumentManager = new(this);
        ProjectManager = new();
        ToastManager = new ToastManager(ShadToastManager);
        ConfigManager = new ConfigManager();
        Jumplist = new Jumplist();
        if (ConfigManager.EditorConfigError is { } configError)
            ToastManager.ShowErrorToast("Invalid config.toml, using defaults", configError);
        LspManager = new LspManager(ConfigManager, ToastManager);
        ThemeManager = new ThemeManager();
        _commands = new(this);

        //Initial file / project state
        if (!string.IsNullOrWhiteSpace(initialPath))
        {
            var fullPath = Path.GetFullPath(initialPath);
            if (Directory.Exists(fullPath))
            {
                ProjectManager.OpenProject(fullPath);
            }
            else if (File.Exists(fullPath))
            {
                DocumentManager.OpenDocument(fullPath);
            }
        }

        //Load theme
        var theme = ConfigManager.GetTheme();
        if (theme is not null)
        {
            ThemeManager.LoadTheme(theme, ConfigManager.GetDefaultTheme());
        }
        // Console.WriteLine(ConfigManager.GetTheme()?.Syntax.Count);
    }

    private void CreateClipboard(IClipboard? clipboard)
    {
        if (clipboard is null) throw new InvalidOperationException("No clipboard provider for platform?");
        Clipboard = new(clipboard.TryGetTextAsync, clipboard.SetTextAsync);
    }


    public void HandleCommand(string? command)
    {
        if (string.IsNullOrEmpty(command)) return;
        _commands.Execute(command);
    }

    public void RaisePanelClosed(object? sender)
    {
        PanelClosed?.Invoke(sender, new());
    }

    [ObservableProperty]
    public partial string Greeting { get; set; } = "Welcome to Sekani!";

    [ObservableProperty]
    private DocumentView? _activeDocumentView;

    [ObservableProperty]
    private ISmallInputPromptContext? _smallInputPromptContext = null;

    [ObservableProperty]
    private IBigInputPromptContext? _bigInputPromptContext = null;


    [ObservableProperty]
    private Mode _mode = Mode.Normal;

    [ObservableProperty]
    private string? _motionCountBuffer = null;

    public ShadUI.ToastManager ShadToastManager { get; } = new();

    public IToastManager ToastManager { get; }

    public ConfigManager ConfigManager { get; }

    public LspManager LspManager { get; }

    public IThemeManager ThemeManager { get; }

    public Jumplist Jumplist { get; }
}

