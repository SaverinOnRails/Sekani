using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Sekani.EditorCore;
using Sekani.Integrations.LanguageServer;
using SekaniUI.Models;
using Avalonia.Controls.Documents;

namespace SekaniUI.Controls;

internal sealed partial class StatusBar : Border
{
	[GeneratedStyledProperty]
	public partial Mode Mode { get; set; }

	[GeneratedStyledProperty]
	public partial DocumentView? DocumentView { get; set; }

	[GeneratedStyledProperty]
	public partial string? MotionCountBuffer { get; set; }

	[GeneratedStyledProperty]
	public partial LspManager? LspManager { get; set; }

	private static readonly IBrush SegmentBackground = Brush.Parse("#1a212c");
	private static readonly IBrush ModifiedBrush = Brush.Parse("#e0af68");
	private static readonly IBrush LspRunningBrush = Brush.Parse("#9ece6a");
	private static readonly IBrush LspStartingBrush = Brush.Parse("#e0af68");
	private static readonly IBrush LspStoppedBrush = Brush.Parse("#f7768e");
	private const double PopupMutedOpacity = 0.6;
	private static readonly IBrush PopupBorder = new SolidColorBrush(Colors.White, 0.08);
	private static readonly IBrush PopupSeparator = new SolidColorBrush(Colors.White, 0.06);
	private static readonly IBrush PopupCurrentRow = new SolidColorBrush(Colors.White, 0.04);
	private static readonly FontFamily BarFont = new("Cascadia Code");
	private static readonly IBrush PrimaryText = new SolidColorBrush(Color.Parse("#F3E6D5"));
	private static readonly IBrush MutedText = new SolidColorBrush(Color.Parse("#F3E6D5"), 0.55);

	private IBrush _normalBackground = null!;
	private IBrush _normalForeground = null!;
	private IBrush _insertBackground = null!;
	private IBrush _insertForeground = null!;
	private IBrush _selectBackground = null!;
	private IBrush _selectForeground = null!;

	private readonly Border _modeSegment;
	private readonly TextBlock _modeText;
	private readonly Border _motionSegment;
	private readonly TextBlock _motionText;
	private readonly TextBlock _fileNameText;
	private readonly TextBlock _fileDirectoryText;
	private readonly TextBlock _modifiedText;
	private readonly TextBlock _readOnlyText;
	private readonly Border _diagnosticsSegment;
	private readonly TextBlock _errorText;
	private readonly TextBlock _warningText;
	private readonly TextBlock _infoText;
	private readonly TextBlock _hintText;
	private readonly Border _cursorsSegment;
	private readonly TextBlock _cursorsText;
	private readonly TextBlock _fileTypeText;
	private readonly TextBlock _formatText;
	private readonly Border _positionSegment;
	private readonly TextBlock _positionText;
	private readonly Border _lspSegment;
	private readonly TextBlock _lspDot;
	private readonly TextBlock _lspText;
	private readonly ToolTip _lspToolTip;
	private readonly StackPanel _lspToolTipContent;

	private SekaniDocument? _subscribedDocument;
	private LspManager? _subscribedLspManager;
	private bool _refreshQueued;

	public StatusBar()
	{
		Height = 26;
		this.BindThemeBrush(BackgroundProperty, UiResources.StatusLine.Background);
		BorderBrush = new SolidColorBrush(Colors.White, 0.06);
		BorderThickness = new Thickness(0, 1, 0, 0);

		_modeText = CreateText(null);
		_modeSegment = CreateSegment(_modeText);
		_modeSegment.Padding = new Thickness(12, 0);

		_motionText = CreateText(ModifiedBrush);
		_motionSegment = CreateSegment(_motionText, SegmentBackground);

		_fileNameText = CreateText(PrimaryText);
		_fileDirectoryText = CreateText(MutedText);
		_modifiedText = CreateText(ModifiedBrush, "●");
		_readOnlyText = CreateText(MutedText, text: "[RO]");
		var fileSegment = CreateSegment(Row(_fileDirectoryText, _fileNameText, _modifiedText, _readOnlyText), null);

		_errorText = CreateText(null);
		_warningText = CreateText(null);
		_infoText = CreateText(null);
		_hintText = CreateText(null);
		_errorText.BindThemeBrush(TextBlock.ForegroundProperty, UiResources.Diagnostics.Error);
		_warningText.BindThemeBrush(TextBlock.ForegroundProperty, UiResources.Diagnostics.Warning);
		_infoText.BindThemeBrush(TextBlock.ForegroundProperty, UiResources.Diagnostics.Info);
		_hintText.BindThemeBrush(TextBlock.ForegroundProperty, UiResources.Diagnostics.Hint);
		_diagnosticsSegment = CreateSegment(Row(_errorText, _warningText, _infoText, _hintText));

		_cursorsText = CreateText(PrimaryText);
		_cursorsSegment = CreateSegment(_cursorsText, SegmentBackground);

		_fileTypeText = CreateText(PrimaryText);
		_formatText = CreateText(MutedText);
		var infoSegment = CreateSegment(Row(_fileTypeText, _formatText));

		_lspDot = CreateText(MutedText, "●");
		_lspText = CreateText(PrimaryText);
		_lspSegment = CreateSegment(Row(_lspDot, _lspText), SegmentBackground);
		_lspToolTipContent = new StackPanel();
		_lspToolTip = new ToolTip
		{
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0),
			Padding = new Thickness(0),
			MaxWidth = 720,
			Content = CreateLspToolTipBorder(new Border
			{
				BorderBrush = PopupBorder,
				BorderThickness = new Thickness(1),
				CornerRadius = new CornerRadius(4),
				ClipToBounds = true,
				MinWidth = 380,
				MaxWidth = 680,
				Padding = new Thickness(0, 0, 0, 4),
				Child = _lspToolTipContent,
			}),
		};
		ToolTip.SetTip(_lspSegment, _lspToolTip);
		ToolTip.SetPlacement(_lspSegment, PlacementMode.Top);
		ToolTip.SetVerticalOffset(_lspSegment, -4);
		ToolTip.AddToolTipOpeningHandler(_lspSegment, (_, _) => RebuildLspToolTip());

		_positionText = CreateText(null);
		_positionSegment = CreateSegment(_positionText);
		_positionSegment.Padding = new Thickness(12, 0);

		var left = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6,
			Children = { _modeSegment, _motionSegment, fileSegment }
		};
		var right = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6,
			HorizontalAlignment = HorizontalAlignment.Right,
			Children = { _diagnosticsSegment, _cursorsSegment, infoSegment, _lspSegment, _positionSegment }
		};
		var grid = new Grid { ColumnDefinitions = new("*,Auto"), ClipToBounds = true };
		Grid.SetColumn(right, 1);
		grid.Children.Add(left);
		grid.Children.Add(right);
		Child = grid;

		foreach (var text in new[] { _fileNameText, _cursorsText, _fileTypeText })
			text.BindThemeBrush(TextBlock.ForegroundProperty, UiResources.StatusLine.Foreground);
		foreach (var text in new[] { _fileDirectoryText, _readOnlyText, _formatText })
			text.BindThemeBrush(TextBlock.ForegroundProperty, UiResources.StatusLine.InactiveForeground);

		this.OnThemeBrush(UiResources.StatusLine.NormalBackground, brush => { _normalBackground = brush; QueueRefresh(); });
		this.OnThemeBrush(UiResources.StatusLine.NormalForeground, brush => { _normalForeground = brush; QueueRefresh(); });
		this.OnThemeBrush(UiResources.StatusLine.InsertBackground, brush => { _insertBackground = brush; QueueRefresh(); });
		this.OnThemeBrush(UiResources.StatusLine.InsertForeground, brush => { _insertForeground = brush; QueueRefresh(); });
		this.OnThemeBrush(UiResources.StatusLine.SelectBackground, brush => { _selectBackground = brush; QueueRefresh(); });
		this.OnThemeBrush(UiResources.StatusLine.SelectForeground, brush => { _selectForeground = brush; QueueRefresh(); });

		BoxShadow = new BoxShadows(new BoxShadow
		{
			OffsetX = 0,
			OffsetY = -4,
			Blur = 16,
			Spread = -4,
			Color = Colors.Black,
		});

		Refresh();
	}

	private static Border CreateLspToolTipBorder(Border border)
	{
		border.BindThemeBrush(Border.BackgroundProperty, UiResources.Popup.Background);
		border.BindThemeBrush(TextElement.ForegroundProperty, UiResources.Popup.Foreground);
		return border;
	}

	private static TextBlock CreatePopupText(string? text, bool muted = false)
	{
		var block = CreateText(null, text);
		if (muted) block.Opacity = PopupMutedOpacity;
		return block;
	}

	private static TextBlock CreateText(IBrush? foreground, string? text = null)
	{
		var block = new TextBlock
		{
			FontFamily = BarFont,
			FontSize = 14.5,
			VerticalAlignment = VerticalAlignment.Center,
			Text = text,
		};
		if (foreground is not null)
			block.Foreground = foreground;
		return block;
	}

	private static Border CreateSegment(Control content, IBrush? background = null) => new()
	{
		Background = background,
		Padding = new Thickness(8, 0),
		VerticalAlignment = VerticalAlignment.Stretch,
		Child = content,
	};

	private static StackPanel Row(params Control[] children)
	{
		var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
		panel.Children.AddRange(children);
		return panel;
	}

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
	{
		base.OnPropertyChanged(e);
		if (e.Property == DocumentViewProperty)
		{
			Subscribe((e.NewValue as DocumentView)?.Document);
			QueueRefresh();
		}
		else if (e.Property == LspManagerProperty)
		{
			SubscribeLsp(e.NewValue as LspManager);
			QueueRefresh();
		}
		else if (e.Property == ModeProperty || e.Property == MotionCountBufferProperty)
		{
			QueueRefresh();
		}
	}

	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnDetachedFromVisualTree(e);
		Subscribe(null);
		SubscribeLsp(null);
	}

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		Subscribe(DocumentView?.Document);
		SubscribeLsp(LspManager);
		QueueRefresh();
	}

	private void Subscribe(SekaniDocument? document)
	{
		if (ReferenceEquals(_subscribedDocument, document)) return;
		if (_subscribedDocument is not null)
		{
			_subscribedDocument.SelectionsChanged -= DocumentStateChanged;
			_subscribedDocument.ModifiedChanged -= DocumentStateChanged;
			_subscribedDocument.DiagnosticsChanged -= DocumentStateChanged;
		}
		_subscribedDocument = document;
		if (document is not null)
		{
			document.SelectionsChanged += DocumentStateChanged;
			document.ModifiedChanged += DocumentStateChanged;
			document.DiagnosticsChanged += DocumentStateChanged;
		}
	}

	private void DocumentStateChanged(object? sender, EventArgs e) => QueueRefresh();

	private void SubscribeLsp(LspManager? manager)
	{
		if (ReferenceEquals(_subscribedLspManager, manager)) return;
		if (_subscribedLspManager is not null) _subscribedLspManager.ServersChanged -= LspServersChanged;
		_subscribedLspManager = manager;
		if (manager is not null) manager.ServersChanged += LspServersChanged;
	}

	private void LspServersChanged() => Dispatcher.UIThread.Post(() =>
	{
		QueueRefresh();
		if (ToolTip.GetIsOpen(_lspSegment)) RebuildLspToolTip();
	});

	private void QueueRefresh()
	{
		if (_refreshQueued) return;
		_refreshQueued = true;
		Dispatcher.UIThread.Post(() =>
		{
			_refreshQueued = false;
			Refresh();
		}, DispatcherPriority.Background);
	}

	private void Refresh()
	{
		RefreshMode();
		var document = DocumentView?.Document;
		RefreshFile(document);
		RefreshDiagnostics(document);
		RefreshCursors(document);
		RefreshInfo(document);
		RefreshLsp(document);
	}

	private void RefreshMode()
	{
		var (label, background, foreground) = Mode switch
		{
			Mode.Insert => ("INSERT", _insertBackground, _insertForeground),
			Mode.Visual => ("VISUAL", _selectBackground, _selectForeground),
			Mode.Goto => ("GOTO", _normalBackground, _normalForeground),
			Mode.Space => ("SPACE", _normalBackground, _normalForeground),
			_ => ("NORMAL", _normalBackground, _normalForeground),
		};
		_modeText.Text = label;
		_modeText.Foreground = foreground;
		_positionText.Foreground = foreground;
		_modeSegment.Background = background;
		_positionSegment.Background = background;

		_motionText.Text = MotionCountBuffer;
		_motionSegment.IsVisible = !string.IsNullOrEmpty(MotionCountBuffer);
	}

	private void RefreshFile(SekaniDocument? document)
	{
		var path = document?.FilePath;
		if (document is null)
		{
			_fileNameText.Text = "";
			_fileDirectoryText.Text = "";
		}
		else if (path is null)
		{
			_fileNameText.Text = "[No Name]";
			_fileDirectoryText.Text = "";
		}
		else
		{
			_fileNameText.Text = Path.GetFileName(path);
			_fileDirectoryText.Text = ShortenDirectory(Path.GetDirectoryName(path));
		}
		_fileDirectoryText.IsVisible = !string.IsNullOrEmpty(_fileDirectoryText.Text);
		_modifiedText.IsVisible = document?.IsModified == true;
		_readOnlyText.IsVisible = document?.IsReadOnly == true;
	}

	private static string ShortenDirectory(string? directory)
	{
		if (string.IsNullOrEmpty(directory)) return "";
		var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		if (!string.IsNullOrEmpty(home) && directory.StartsWith(home, StringComparison.Ordinal))
			directory = "~" + directory[home.Length..];

		var parts = directory.Split(Path.DirectorySeparatorChar);
		if (parts.Length > 4)
			directory = "…" + Path.DirectorySeparatorChar + string.Join(Path.DirectorySeparatorChar, parts[^3..]);
		return directory + Path.DirectorySeparatorChar;
	}

	private void RefreshDiagnostics(SekaniDocument? document)
	{
		int errors = 0, warnings = 0, infos = 0, hints = 0;
		if (document is not null)
		{
			foreach (var diagnostic in document.Diagnostics)
			{
				switch (diagnostic.Severity ?? DiagnosticSeverity.Error)
				{
					case DiagnosticSeverity.Error: errors++; break;
					case DiagnosticSeverity.Warning: warnings++; break;
					case DiagnosticSeverity.Information: infos++; break;
					case DiagnosticSeverity.Hint: hints++; break;
				}
			}
		}
		SetCount(_errorText, "Errors", errors);
		SetCount(_warningText, "Warnings", warnings);
		SetCount(_infoText, "Infos", infos);
		SetCount(_hintText, "Hints", hints);
		_diagnosticsSegment.IsVisible = errors + warnings + infos + hints > 0;
	}

	private static void SetCount(TextBlock text, string prefix, int count)
	{
		text.Text = $"● {prefix}:{count}";
		text.IsVisible = count > 0;
	}

	private void RefreshCursors(SekaniDocument? document)
	{
		var count = document?.Selections.Count ?? 0;
		_cursorsText.Text = $"{count} selections";
		_cursorsSegment.IsVisible = count > 1;
	}

	private void RefreshInfo(SekaniDocument? document)
	{
		if (document is null)
		{
			_fileTypeText.Text = "";
			_formatText.Text = "";
			_positionText.Text = "";
			_positionSegment.IsVisible = false;
			return;
		}

		_fileTypeText.Text = FileTypeName(document.FilePath);
		_formatText.Text = $"{(document.LineEnding == LineEnding.CRLF ? "CRLF" : "LF")}";

		var position = document.PrimaryCursorPosition;
		var line = position.Line + 1;
		var lineCount = Math.Max(1, document.LineCount + 1);

		//TODO: Col is utf-16 code units and not user percieved character
		_positionText.Text = $"{line}:{position.Col + 1}";
		_positionSegment.IsVisible = true;
	}

	private void RefreshLsp(SekaniDocument? document)
	{
		var manager = LspManager;
		var server = document?.FilePath is { } path ? manager?.GetServerFor(path) : null;
		if (server is not null)
		{
			_lspText.Text = server.Key.Server;
			_lspText.Foreground = PrimaryText;
			_lspDot.Foreground = StatusBrush(server.Status);
			_lspSegment.IsVisible = true;
		}
		else if (manager?.HasServers == true)
		{
			_lspText.Text = "None";
			_lspText.Foreground = MutedText;
			_lspDot.Foreground = MutedText;
			_lspSegment.IsVisible = true;
		}
		else
		{
			_lspSegment.IsVisible = false;
		}
	}

	private void RebuildLspToolTip()
	{
		_lspToolTipContent.Children.Clear();
		_lspToolTipContent.Children.Add(new Border
		{
			BorderBrush = PopupSeparator,
			BorderThickness = new Thickness(0, 0, 0, 1),
			Padding = new Thickness(12, 6),
			Margin = new Thickness(0, 0, 0, 4),
			Child = CreatePopupText("Language servers", muted: true),
		});

		var servers = LspManager?.GetServers() ?? [];
		if (servers.Count == 0)
		{
			var empty = CreatePopupText("No language servers spawned", muted: true);
			empty.Margin = new Thickness(12, 4);
			_lspToolTipContent.Children.Add(empty);
			return;
		}

		var currentPath = DocumentView?.Document.FilePath;
		var current = currentPath is null ? null : LspManager?.GetServerFor(currentPath);
		foreach (var server in servers)
			_lspToolTipContent.Children.Add(CreateServerRow(server, server.Key == current?.Key && server.Status != LspClientStatus.Inactive));
	}

	private static Control CreateServerRow(LspServerInfo server, bool isCurrent)
	{
		var statusBrush = StatusBrush(server.Status);

		var dot = CreateText(statusBrush, "●");
		dot.VerticalAlignment = VerticalAlignment.Top;
		dot.Margin = new Thickness(0, 0, 10, 0);

		var name = CreatePopupText($"{server.Key.Server}({server.CommandLine})");
		if (isCurrent) name.FontWeight = FontWeight.SemiBold;

		var detail = CreatePopupText($"{ShortenDirectory(server.Key.RootDirectory)}", muted: true);
		detail.FontSize = 12.5;
		detail.TextTrimming = TextTrimming.CharacterEllipsis;

		var pid = CreatePopupText(server.ProcessId is { } id ? $"{id}" : "–", muted: true);
		pid.VerticalAlignment = VerticalAlignment.Top;
		pid.Margin = new Thickness(16, 0, 0, 0);
		pid.MinWidth = 90;
		pid.TextAlignment = TextAlignment.Right;

		var grid = new Grid { ColumnDefinitions = new("Auto,*,Auto,Auto") };
		var text = new StackPanel { Spacing = 2, Children = { name, detail } };
		Grid.SetColumn(text, 1);
		Grid.SetColumn(pid, 3);
		grid.Children.AddRange([dot, text, pid]);

		return new Border
		{
			Background = isCurrent ? PopupCurrentRow : null,
			Padding = new Thickness(12, 5),
			Child = grid,
		};
	}

	private static IBrush StatusBrush(LspClientStatus status) => status switch
	{
		LspClientStatus.Running => LspRunningBrush,
		LspClientStatus.Starting => LspStartingBrush,
		_ => LspStoppedBrush,
	};

	private static readonly Dictionary<string, string> FileTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		["cs"] = "C#",
		["csx"] = "C# Script",
		["csproj"] = "MSBuild",
		["slnx"] = "Solution",
		["axaml"] = "XAML",
		["xaml"] = "XAML",
		["xml"] = "XML",
		["json"] = "JSON",
		["md"] = "Markdown",
		["go"] = "Go",
		["rs"] = "Rust",
		["py"] = "Python",
		["js"] = "JavaScript",
		["ts"] = "TypeScript",
		["tsx"] = "TSX",
		["kt"] = "Kotlin",
		["java"] = "Java",
		["c"] = "C",
		["h"] = "C",
		["cpp"] = "C++",
		["hpp"] = "C++",
		["sh"] = "Shell",
		["toml"] = "TOML",
		["yaml"] = "YAML",
		["yml"] = "YAML",
		["sql"] = "SQL",
		["txt"] = "Text",
	};

	private static string FileTypeName(string? path)
	{
		if (path is null) return "Text";
		if (Path.GetFileName(path).Equals("justfile", StringComparison.OrdinalIgnoreCase)) return "Just";
		var extension = Path.GetExtension(path).TrimStart('.');
		if (extension.Length == 0) return "Text";
		return FileTypes.TryGetValue(extension, out var name) ? name : extension.ToLowerInvariant();
	}
}
