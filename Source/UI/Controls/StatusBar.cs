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

namespace SekaniUI.Controls;

internal sealed partial class StatusBar : Border
{
	[GeneratedStyledProperty]
	public partial Mode Mode { get; set; }

	[GeneratedStyledProperty]
	public partial DocumentView? DocumentView { get; set; }

	[GeneratedStyledProperty]
	public partial string? MotionCountBuffer { get; set; }

	private static readonly IBrush BarBackground = Brush.Parse("#0f141c");
	private static readonly IBrush SegmentBackground = Brush.Parse("#1a212c");
	private static readonly IBrush PrimaryText = Brush.Parse("#F3E6D5");
	private static readonly IBrush MutedText = new SolidColorBrush(Color.Parse("#F3E6D5"), 0.55);
	private static readonly IBrush ModeText = Brush.Parse("#0c1017");
	private static readonly IBrush ModifiedBrush = Brush.Parse("#e0af68");
	private static readonly IBrush ErrorBrush = Brushes.Red;
	private static readonly IBrush WarningBrush = Brushes.Yellow;
	private static readonly IBrush InfoBrush = Brushes.SkyBlue;
	private static readonly IBrush HintBrush = new SolidColorBrush(Colors.White, 0.5);
	private static readonly FontFamily BarFont = new("Jetbrains Mono");
	private static readonly Dictionary<string, IBrush> ModeBrushes = [];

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

	private SekaniDocument? _subscribedDocument;
	private bool _refreshQueued;

	public StatusBar()
	{
		Height = 26;
		Background = BarBackground;
		BorderBrush = new SolidColorBrush(Colors.White, 0.06);
		BorderThickness = new Thickness(0, 1, 0, 0);

		_modeText = CreateText(ModeText);
		_modeSegment = CreateSegment(_modeText);
		_modeSegment.Padding = new Thickness(12, 0);

		_motionText = CreateText(ModifiedBrush);
		_motionSegment = CreateSegment(_motionText, SegmentBackground);

		_fileNameText = CreateText(PrimaryText);
		_fileDirectoryText = CreateText(MutedText);
		_modifiedText = CreateText(ModifiedBrush, "●");
		_readOnlyText = CreateText(MutedText, text: "[RO]");
		var fileSegment = CreateSegment(Row(_fileDirectoryText, _fileNameText, _modifiedText, _readOnlyText), null);

		_errorText = CreateText(ErrorBrush);
		_warningText = CreateText(WarningBrush);
		_infoText = CreateText(InfoBrush);
		_hintText = CreateText(HintBrush);
		_diagnosticsSegment = CreateSegment(Row(_errorText, _warningText, _infoText, _hintText));

		_cursorsText = CreateText(PrimaryText);
		_cursorsSegment = CreateSegment(_cursorsText, SegmentBackground);

		_fileTypeText = CreateText(PrimaryText);
		_formatText = CreateText(MutedText);
		var infoSegment = CreateSegment(Row(_fileTypeText, _formatText));

		_positionText = CreateText(ModeText);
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
			Children = { _diagnosticsSegment, _cursorsSegment, infoSegment, _positionSegment }
		};
		var grid = new Grid { ColumnDefinitions = new("*,Auto"), ClipToBounds = true };
		Grid.SetColumn(right, 1);
		grid.Children.Add(left);
		grid.Children.Add(right);
		Child = grid;

		Refresh();
	}

	private static TextBlock CreateText(IBrush foreground, string? text = null) => new()
	{
		Foreground = foreground,
		FontFamily = BarFont,
		FontSize = 14.5,
		// FontWeight = weight ?? FontWeight.Normal,
		VerticalAlignment = VerticalAlignment.Center,
		Text = text,
	};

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
		else if (e.Property == ModeProperty || e.Property == MotionCountBufferProperty)
		{
			QueueRefresh();
		}
	}

	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnDetachedFromVisualTree(e);
		Subscribe(null);
	}

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		Subscribe(DocumentView?.Document);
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
	}

	private void RefreshMode()
	{
		var (label, color) = Mode switch
		{
			Mode.Insert => ("INSERT", "#9ece6a"),
			Mode.Visual => ("VISUAL", "#bb9af7"),
			Mode.Space => ("SPACE", "#e0af68"),
			_ => ("NORMAL", "#7aa2f7"),
		};
		var brush = ModeBrushes.TryGetValue(color, out var cached) ? cached : ModeBrushes[color] = Brush.Parse(color);
		_modeText.Text = label;
		_modeSegment.Background = brush;
		_positionSegment.Background = brush;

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
		SetCount(_errorText, "Errs", errors);
		SetCount(_warningText, "Warns", warnings);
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
