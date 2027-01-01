using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Sekani.EditorCore;
using Sekani.EditorCore.Config;
using Sekani.Integrations.LanguageServer;
using SekaniUI.Models;

namespace SekaniUI.Controls;

internal sealed partial class EditorView : Control
{
	public EditorMetrics _editorMetrics;
	private Typeface _editorFontFace = Typeface.Default;
	private IEditorContext _editorContext;
	private ThemeManager? _themeManager;
	private IBrush _mainBackgroundBrush = null!;
	private IBrush _selectionBrush = null!;
	private IBrush _primarySelectionBrush = null!;
	private IBrush _primaryCursorLineBrush = null!;
	private IBrush _secondaryCursorLineBrush = null!;
	private Typeface _normalLineNumberFontFace = Typeface.Default;
	private Typeface _focusedLineNumberTypeFace = Typeface.Default;
	private double _fontSize => Math.Clamp(_ui.FontSize, 6, 72);
	private LineCache _lineCache = null!;
	private bool HasDocument => DocumentView is not null && _lineCache is not null;
	private
	const float _baseLineNumberWidth = 20;
	private readonly DispatcherTimer _tooltipTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
	private List<Diagnostic> _hoveredDiagnostics = [];
	private LSPTextRange? _hoveredRange;
	private CancellationTokenSource? _tooltipCts;
	private Popup _hoverPopup = null!;
	private ScrollViewer _hoverScroll = null!;
	private CancellationTokenSource? _hoverPopupCts;
	private static readonly IBrush TooltipBorder = new SolidColorBrush(Colors.White, 0.08);
	private static readonly IBrush TooltipSeparator = new SolidColorBrush(Colors.White, 0.06);
	private const double MutedTextOpacity = 0.6;
	private IBrush _popupBackground = null!;
	private double _popupBackgroundOpacity = 0.99;
	private IBrush _popupForeground = null!;
	private IBrush _menuSelectedBackground = null!;
	private IBrush _menuSelectedForeground = null!;
	private const int _maxVisibleCompletionRows = 10;
	private Popup _completionPopup = null!;
	private ListBox _completionList = null!;
	private LSPCompletionContext? _shownCompletion;
	private Border _completionDetails = null!;
	private TextBlock _completionDetailText = null!;
	private TextBlock _completionDocumentationText = null!;
	private static readonly IBrush CompletionAccentBrush = Brush.Parse("#c4a82e");
	private static readonly IBrush CompletionCallableBrush = Brush.Parse("#00a66c");
	private static readonly IBrush CompletionValueBrush = Brush.Parse("#5c8ac4");
	private static readonly IBrush CompletionTypeBrush = Brush.Parse("#c4a82e");
	private static readonly IBrush CompletionConstantBrush = Brush.Parse("#d14358");
	private readonly BlockCursorDecorator _blockCursorDecorator = new();
	private readonly SelectionDecorator _selectionDecorator = new();
	private readonly ITextDecorator[] _textDecorators;
	private IBrush _cursorBrush = null!;
	private IBrush _diagnosticHintBrush = null!;
	private IBrush _diagnosticInfoBrush = null!;
	private IBrush _diagnosticWarningBrush = null!;
	private IBrush _diagnosticErrorBrush = null!;
	private Color _focusBubbleColor = Color.FromRgb(196, 168, 46);
	private IBrush _primaryCursorBrush = null!;
	internal const double DimOpacity = 0.6;
	private static readonly FontFamily BundledNerdFont = new("avares://SekaniUI/Assets/Fonts#JetBrainsMono Nerd Font");

	private double LineNumberSectDisplayWidth =>
	  _baseLineNumberWidth +
	  Math.Max(0, Math.Max(Document.LineCount.ToString().Length - 1, 7)) * _editorMetrics.CharAdvance;

	private UiConfig _ui = new();
	private double LineNumberSectWidth =>
	  _ui.LineNumbers ? LineNumberSectDisplayWidth : 0;
	private bool _drawDiagnosticGutter = true;
	private double DiagnosticGutterWidth =>
	  _drawDiagnosticGutter ? Math.Ceiling(_editorMetrics.CharAdvance * 2) : 0;
	private double GutterWidth => DiagnosticGutterWidth + LineNumberSectWidth;
	private bool _didScrollWithWheel;
	private CursorStyle _cursorStyle
	{
		get
		{
			switch (Mode)
			{
				case Mode.Insert:
					return CursorStyle.Bar;
				case Mode.Normal:
					return CursorStyle.Block;
				case Mode.Visual:
					return CursorStyle.Underline;
				default:
					return CursorStyle.Block;
			}
		}
	}
	private bool _extendSelection => Mode == Mode.Visual;
	private bool _useWideCursor => _cursorStyle != CursorStyle.Bar;
	private double _caretWidth = 2;
	private readonly double _defaultCaretWidth = 2;
	private bool _pointerPressedOnHorizontalScrollbar = false;
	private bool _pointerPressedOnVerticalScrollbar;
	private bool _shouldDrawCaretFocusBubble = false;
	private IBrush _mainTextBrush = null!;
	private IBrush _lineNumberBrush = null!;
	private readonly IBrush _lineNumberGutterBrush = new SolidColorBrush(Colors.White, 0.1);
	private IBrush _focusedLineNumberBrush = null!;
	private int _caretFocusBubbleRadius = 0;
	private double _caretFocusBubbleProgress = 0;
	private bool _pointerPressedOnCoordinate = false;
	private double _autoScrollMargin = 5;
	private double _scrollbarPointerStartX = 0;
	private double _scrollbarScrollStartX = 0;
	private bool _caretVisible = true;
	private double _scrollbarPointerStartY;
	private double _scrollbarScrollStartY;
	private bool _softWordWrap = true;
	private bool _canScrollX => !_softWordWrap && GetDocumentWidthInPixels() > EditorArea.Width;
	private bool _canScrollY => GetDocumentHeightInPixels() > EditorArea.Height;
	private IBrush _scrollBarBrush = new SolidColorBrush(Color.Parse("#BFC9D1"), 0.5);


	[GeneratedStyledProperty]
	public partial Mode Mode { get; set; }

	[GeneratedStyledProperty]
	public partial DocumentView? DocumentView { get; set; }

	[GeneratedStyledProperty]
	public partial string? MotionCountBuffer { get; set; }

	public SekaniDocument Document => DocumentView?.Document!;

	private readonly DispatcherTimer _caretBlinkTimer;
	private DispatcherTimer? _autoDragScrollTimer;
	private DispatcherTimer? _caretFocusBubbleTimer;
	private readonly Stopwatch _caretFocusBubbleStopwatch = new();
	private const double CaretFocusBubbleDurationMs = 360;
	private bool _isSmoothScrolling;
	private double _originalSmoothScrollDistance = 0;
	private TimeSpan _lastSmoothScrollFrameTime;
	private int _visualLineTreeVersion;
	private bool _retryCaretVisibilityAfterMeasure;
	private int _diagnosticRedrawQueued;

	private Rect DiagnosticGutterRect =>
	  new(
		new Point(0, 0),
		new Size(
		  DiagnosticGutterWidth,
		  EditorArea.Height
		));

	private Rect LineNumbersSectRect =>
	  new(
		new Point(DiagnosticGutterWidth, 0),
		new Size(
		  LineNumberSectWidth,
		  EditorArea.Height
		));

	public EditorView()
	{
		SetAvaloniaProperties();
		SetEditorMetrics();
		_caretBlinkTimer = new()
		{
			Interval = TimeSpan.FromMilliseconds(700)
		};
		TimeCaret();
		TimeTooltip();
		_textDecorators = [_selectionDecorator, _blockCursorDecorator];
		InitThemeResources();
		InitCompletionPopup();
		InitHoverPopup();
	}

	private void InitThemeResources()
	{
		this.OnThemeBrush(UiResources.Window.Background, brush => _mainBackgroundBrush = brush);
		this.OnThemeBrush(UiResources.Window.Text, brush => _mainTextBrush = brush);
		this.OnThemeBrush(UiResources.Editor.LineNumber, brush => _lineNumberBrush = brush);
		this.OnThemeBrush(UiResources.Editor.LineNumberSelected, brush => _focusedLineNumberBrush = brush);
		this.OnThemeBrush(UiResources.Editor.Selection, brush => _selectionBrush = brush);
		this.OnThemeBrush(UiResources.Editor.SelectionPrimary, brush => _primarySelectionBrush = brush);
		this.OnThemeBrush(UiResources.Editor.CursorLinePrimary, brush => _primaryCursorLineBrush = brush);
		this.OnThemeBrush(UiResources.Editor.CursorLineSecondary, brush => _secondaryCursorLineBrush = brush);
		this.OnThemeBrush(UiResources.Editor.CursorBackground, brush => _cursorBrush = brush);
		this.OnThemeBrush(UiResources.Editor.CursorPrimaryBackground, brush => _primaryCursorBrush = brush);
		this.OnThemeBrush(UiResources.Editor.CursorForeground, brush => _blockCursorDecorator.Foreground = brush);
		this.OnThemeBrush(UiResources.Editor.CursorPrimaryForeground, brush => _blockCursorDecorator.PrimaryForeground = brush);
		this.OnThemeBrush(UiResources.Editor.SelectionForeground, brush => _selectionDecorator.Foreground = brush);
		this.OnThemeBrush(UiResources.Editor.SelectionPrimaryForeground, brush => _selectionDecorator.PrimaryForeground = brush);
		this.OnThemeBrush(UiResources.Popup.Background, brush => _popupBackground = brush.WithOpacity(_popupBackgroundOpacity));
		this.OnThemeBrush(UiResources.Diagnostics.Hint, brush => _diagnosticHintBrush = brush);
		this.OnThemeBrush(UiResources.Diagnostics.Info, brush => _diagnosticInfoBrush = brush);
		this.OnThemeBrush(UiResources.Diagnostics.Warning, brush => _diagnosticWarningBrush = brush);
		this.OnThemeBrush(UiResources.Diagnostics.Error, brush => _diagnosticErrorBrush = brush);
		this.OnThemeBrush(UiResources.Editor.ScrollBar, brush => _scrollBarBrush = brush);
		this.OnThemeBrush(UiResources.Editor.FocusBubble, brush =>
		{
			if (brush is ISolidColorBrush solid)
				_focusBubbleColor = solid.Color;
		});
		this.OnThemeBrush(UiResources.Popup.Foreground, brush => { _popupForeground = brush; RefreshCompletionItemTheme(); });
		this.OnThemeBrush(UiResources.Menu.SelectedBackground, brush => { _menuSelectedBackground = brush; RefreshCompletionItemTheme(); });
		this.OnThemeBrush(UiResources.Menu.SelectedForeground, brush => { _menuSelectedForeground = brush; RefreshCompletionItemTheme(); });
	}

	private void TimeTooltip()
	{
		_tooltipTimer.Tick += (_, _) =>
		{
			_tooltipTimer.Stop();
			if (!IsPointerInteracting) _ = ShowTooltipAsync();
		};
	}

	private async Task ShowTooltipAsync()
	{
		var diagnostics = _hoveredDiagnostics;
		if (diagnostics.Count > 0) OpenTooltip(diagnostics, null);
		if (_hoveredRange is not { Start: var position }) return;

		var cts = _tooltipCts = new();
		var response = await RequestHoverAsync(position, cts.Token);
		if (cts.IsCancellationRequested || response is not { Content.Length: > 0 } hover) return;
		if (hover.Range is { } range && ContainsPosition(range, position.ToCoordinate())) _hoveredRange = range;
		OpenTooltip(diagnostics, hover.Content);
	}

	private void OpenTooltip(IReadOnlyList<Diagnostic> diagnostics, string? hover)
	{
		var content = CreateTooltipContent(diagnostics, hover);
		if (ToolTip.GetTip(this) is ToolTip current)
			current.Content = content;
		else
			ToolTip.SetTip(this, new ToolTip
			{
				Content = content,
				Background = _popupBackground,
				BorderBrush = TooltipBorder,
				BorderThickness = new Thickness(1),
				CornerRadius = new CornerRadius(4),
				Padding = new Thickness(0),
				MaxWidth = 560,
			});
		ToolTip.SetIsOpen(this, true);
	}

	private bool IsPointerInteracting =>
		_pointerPressedOnCoordinate || _pointerPressedOnHorizontalScrollbar || _pointerPressedOnVerticalScrollbar;

	private void HideTooltip()
	{
		_tooltipTimer.Stop();
		_tooltipCts?.Cancel();
		_tooltipCts = null;
		_hoveredDiagnostics = [];
		_hoveredRange = null;
		ToolTip.SetIsOpen(this, false);
		ToolTip.SetTip(this, null);
	}

	private Border CreateTooltipContent(IReadOnlyList<Diagnostic> diagnostics, string? hover)
	{
		var stack = CreateHoverStack(diagnostics, hover is null
			? null
			: new Border { MaxHeight = 320, ClipToBounds = true, Child = CreateHoverContent(hover) });

		var content = new Border { Padding = new Thickness(10, 8, 12, 8), Child = stack };
		if (diagnostics.Count > 0)
		{
			// content.BorderBrush = GetDiagnosticBrush(diagnostics.Min(d => d.Severity ?? DiagnosticSeverity.Error));
			// content.BorderThickness = new Thickness(2, 0, 0, 0);
		}
		return content;
	}

	private StackPanel CreateHoverStack(IReadOnlyList<Diagnostic> diagnostics, Control? hover)
	{
		var stack = new StackPanel();
		foreach (var diagnostic in diagnostics)
			AddTooltipEntry(stack, CreateDiagnosticTooltipEntry(diagnostic));
		if (hover is not null)
			AddTooltipEntry(stack, hover);
		return stack;
	}

	private static void AddTooltipEntry(StackPanel stack, Control entry)
	{
		if (stack.Children.Count > 0)
			stack.Children.Add(new Border { Height = 1, Background = TooltipSeparator, Margin = new Thickness(0, 6) });
		stack.Children.Add(entry);
	}

	private Control CreateHoverContent(string hover) => new SelectableTextBlock
	{
		Text = hover,
		Foreground = _popupForeground,
		FontFamily = _editorFontFace.FontFamily,
		FontSize = 15,
		TextWrapping = TextWrapping.Wrap,
	};

	private Task<HoverResponse?> RequestHoverAsync(LSPTextPosition position, CancellationToken ct) =>
		string.IsNullOrEmpty(Document.FilePath)
			? Task.FromResult<HoverResponse?>(null)
			: _editorContext.LspManager.HoverAsync(Document.FilePath, position, ct);

	private void InitHoverPopup()
	{
		_hoverScroll = new ScrollViewer
		{
			Focusable = false,
			IsScrollChainingEnabled = false,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Padding = new Thickness(12, 8),
			MaxWidth = 640,
			MaxHeight = 360,
		};
		var border = new Border
		{
			BorderBrush = TooltipBorder,
			BorderThickness = new Thickness(2),
			CornerRadius = new CornerRadius(6),
			ClipToBounds = true,
			Child = _hoverScroll,
		};
		border.BindThemeBrush(Border.BackgroundProperty, UiResources.Popup.Background, _popupBackgroundOpacity);
		border.PointerPressed += (_, e) => e.Handled = true;

		_hoverPopup = new Popup
		{
			PlacementTarget = this,
			Placement = PlacementMode.AnchorAndGravity,
			PlacementAnchor = PopupAnchor.BottomLeft,
			PlacementGravity = PopupGravity.BottomRight,
			PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipX
				| PopupPositionerConstraintAdjustment.FlipY
				| PopupPositionerConstraintAdjustment.SlideX
				| PopupPositionerConstraintAdjustment.SlideY,
			IsLightDismissEnabled = false,
			Child = border,
		};
		LogicalChildren.Add(_hoverPopup);
	}

	private async Task ShowHoverPopupAsync()
	{
		HideTooltip();
		HideHoverPopup();
		var cursor = Document.PrimaryCursorPosition;
		var cts = _hoverPopupCts = new();

		var diagnostics = DiagnosticsAt(cursor);
		if (diagnostics.Count > 0) OpenHoverPopup(cursor, diagnostics, null);

		var response = await RequestHoverAsync(cursor.ToLspPosition(), cts.Token);
		if (cts.IsCancellationRequested) return;
		if (response is { Content.Length: > 0 } hover)
		{
			OpenHoverPopup(cursor, diagnostics, hover.Content);
			return;
		}
		if (diagnostics.Count > 0) return;

		HideHoverPopup();
		_editorContext.ToastManager.ShowSimpleToast("No hover information");
	}

	private void OpenHoverPopup(Coordinate cursor, IReadOnlyList<Diagnostic> diagnostics, string? hover)
	{
		if (GetCharRect(cursor) is not { } anchor)
		{
			HideHoverPopup();
			return;
		}

		_hoverScroll.Content = CreateHoverStack(diagnostics, hover is null ? null : CreateHoverContent(hover));
		if (!_hoverPopup.IsOpen) _hoverScroll.Offset = default;
		_hoverPopup.PlacementRect = anchor;
		_hoverPopup.IsOpen = true;
	}

	private void HideHoverPopup()
	{
		_hoverPopupCts?.Cancel();
		_hoverPopupCts = null;
		_hoverPopup.IsOpen = false;
	}

	private Control CreateDiagnosticTooltipEntry(Diagnostic diagnostic)
	{
		var severity = diagnostic.Severity ?? DiagnosticSeverity.Error;
		var header = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
		header.Children.Add(new SelectableTextBlock
		{
			Text = severity.ToString(),
			Foreground = GetDiagnosticBrush(severity),
			FontFamily = _editorFontFace.FontFamily,
			FontSize = 12,
		});
		var origin = string.Join(" ", new[] { diagnostic.Source, diagnostic.Code?.ToString() }.Where(p => !string.IsNullOrEmpty(p)));
		if (origin.Length > 0)
		{
			header.Children.Add(new SelectableTextBlock
			{
				Text = origin,
				Foreground = _popupForeground,
				Opacity = MutedTextOpacity,
				FontFamily = _editorFontFace.FontFamily,
				FontSize = 14,
			});
		}
		var message = new SelectableTextBlock
		{
			Text = diagnostic.Message,
			Foreground = _popupForeground,
			FontFamily = _editorFontFace.FontFamily,
			FontSize = 17,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0, 4, 0, 0),
		};
		var border = new Border() { BorderThickness = new(5,0,0,0) , BorderBrush = GetDiagnosticBrush(diagnostic.Severity), Padding = new(5) };
		var panel = new StackPanel { Children = { header, message } };
		border.Child = panel;
		return border;
	}

	protected override void OnDataContextChanged(EventArgs e)
	{
		base.OnDataContextChanged(e);
		_themeManager?.ThemeChanged -= OnThemeChanged;
		_editorContext = (IEditorContext)DataContext!;
		if (_editorContext is not null)
		{
			_ui = _editorContext.ConfigManager.Ui;
			SetEditorMetrics();
			_completionList.MaxHeight = _maxVisibleCompletionRows * (_editorMetrics.LineHeight + 6) + 8;
		}
		_editorContext?.PanelClosed += EditorInputPanelClosed;
		_themeManager = _editorContext?.ThemeManager as ThemeManager;
		_themeManager?.ThemeChanged += OnThemeChanged;
	}

	private void OnThemeChanged()
	{
		_lineCache?.ClearRenderCaches();
		Redraw();
	}

	private void EditorInputPanelClosed(object? sender, EventArgs e)
	{
		if (sender is SmallInputPromptSearchContext smallSearch)
		{
			if (smallSearch.Committed)
			{
				if (smallSearch.Type == SmallInputPromptSearchType.Buffer && smallSearch.SearchHits.Count > 0)
					_editorContext.DocumentManager.SaveJump(smallSearch.OriginalSelectionSet);
				DocumentView.SearchHits = smallSearch.SearchHits;
				DocumentView.SearchHintActiveIndex = smallSearch.SearchHitOriginalIndex;
			}
			else
			{
				Document.SetCursor(smallSearch.OriginalCaretRange);
				Document.Selections = smallSearch.OriginalSelectionSet;
				EnsureCaretVisible(verticalScrollToCenterOfPage: true);
			}
		}
		RevealCaretIfRequested();
		Focus();
		Redraw();
	}

	private void ClearMotionCountBuffer()
	{
		MotionCountBuffer = null;
	}

	//Correct scroll behind when measured size changes
	private void LineCacheVisualLineTreeUpdated(
		 object? _,
		 VisualLineTreeUpdatedParams e)
	{
		_visualLineTreeVersion++;
		var (firstLogicalLine, _, _) = ComputeVisibleText();
		if (e.lineIndex >= firstLogicalLine)
			return;

		var deltaPixels = e.delta * _editorMetrics.LineHeight;

		DocumentView.ScrollYOffset += deltaPixels;

		DocumentView.TargetScrollYOffset += deltaPixels;
	}

	private void SetLineCache()
	{
		_lineCache = Document.CreateLineCache(_editorMetrics.TabSize, _softWordWrap, MaxVisualColsPerLine);
		_lineCache.VisualLineTreeUpdated += LineCacheVisualLineTreeUpdated;
		// Document.SetCaret(0);
	}

	private bool _didMoveScrollBar;

	private void TimeCaret()
	{
		_caretBlinkTimer.Tick += (_, _) =>
		{
			if (_useWideCursor) return;
			_caretVisible = !_caretVisible;
			Redraw();
		};
		_caretBlinkTimer.Start();
	}

	private void SetAvaloniaProperties()
	{
		Focusable = true;
		HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
		VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);
		HideTooltip();
		HideHoverPopup();
		if (e.Key == Key.Escape)
		{
			HideCompletionPopup();
			DocumentView?.Document.ClearCompletions();
		}
		if (!HasDocument) return;
		if (TryHandleCompletionKey(e))
		{
			e.Handled = true;
			return;
		}
		HandleKeyInput(e);
	}

	private bool IsCaretVisibleVertical(
	  double offset,
	  out bool caretAboveViewport,
	  out double correctiveDistance,
	  bool shaveOffVerticallyFromBottom = false
)
	{
		caretAboveViewport = false;
		correctiveDistance = 0;

		var coord = Document.PrimaryCursorPosition;
		var lineLayout = _lineCache.GetOrCreate(coord.Line);
		if (lineLayout is null)
			return false;

		int caretVisualLine = lineLayout.GetVisualCoordinate(coord, _useWideCursor).VisualLine;

		// Number of visual lines belonging to logical lines before the caret's line.
		int visualLinesBeforeCaret = _lineCache.VisualLinesPrefixSum(coord.Line);

		// Absolute visual-line position of the caret.
		int absoluteCaretVisualLine =
		  visualLinesBeforeCaret + caretVisualLine;

		double caretY =
		  absoluteCaretVisualLine * _editorMetrics.LineHeight;

		double caretBottom =
		  caretY + _editorMetrics.LineHeight;

		double viewportTop = offset;

		//Scroll the target line into the middle of the page when we are searching
		double viewportBottom = offset + (shaveOffVerticallyFromBottom
			? EditorArea.Height - _editorMetrics.LineHeight * 2
			: EditorArea.Height);

		// Caret is completely above the viewport.
		if (caretY < viewportTop)
		{
			caretAboveViewport = true;
			correctiveDistance = viewportTop - caretY;
			return false;
		}

		// Caret is completely below the viewport.
		if (caretBottom > viewportBottom)
		{
			caretAboveViewport = false;
			correctiveDistance = caretBottom - viewportBottom;
			return false;
		}

		return true;
	}
	private bool IsCaretVisibleHorizontal(
	  out bool caretLeftOfViewport,
	  out double correctiveDistance)
	{
		caretLeftOfViewport = false;
		correctiveDistance = 0;

		var coord = Document.PrimaryCursorPosition;
		var layout = _lineCache.GetOrCreate(coord.Line);
		if (layout is null) return false;
		var visualCol = layout.GetVisualCoordinate(coord, _useWideCursor).VisualCol;
		visualCol += PendingIndentColumns(Document.PrimaryCursorRange, visualCol);
		double caretX =
		  visualCol * _editorMetrics.CharAdvance;

		double caretRight =
		  caretX + _caretWidth;

		double viewportLeft = DocumentView.ScrollXOffset;
		double viewportRight = DocumentView.ScrollXOffset + EditorArea.Width;

		// Caret is completely to the left of the viewport.
		if (caretX < viewportLeft)
		{
			caretLeftOfViewport = true;
			correctiveDistance = viewportLeft - caretX;
			return false;
		}

		// Caret is completely to the right of the viewport.
		if (caretRight > viewportRight)
		{
			caretLeftOfViewport = false;
			correctiveDistance = caretRight - viewportRight;
			return false;
		}

		return true;
	}
	private void EnsureCaretVisible(bool ensureVertical = true, bool ensureHorizontal = true, bool verticalScrollToCenterOfPage = false)
	{
		_retryCaretVisibilityAfterMeasure = true;
		if (!_isSmoothScrolling)
		{
			DocumentView.TargetScrollYOffset = DocumentView.ScrollYOffset;
		}
		if (!IsCaretVisibleVertical(
			DocumentView.TargetScrollYOffset,
			out bool caretAboveViewport,
			out double correctiveDistance,
			verticalScrollToCenterOfPage
			) && ensureVertical)
		{
			if (verticalScrollToCenterOfPage)
			{
				correctiveDistance += EditorArea.Height / 2;
			}
			if (caretAboveViewport)
				DocumentView.TargetScrollYOffset -= correctiveDistance;
			else
				DocumentView.TargetScrollYOffset += correctiveDistance;

			//only do this when we are not drag selecting
			if (correctiveDistance > _editorMetrics.LineHeight * 5 && _autoDragScrollTimer is null) StartDrawCaretFocusBubble();
		}

		if (!IsCaretVisibleHorizontal(
			out bool caretLeftOfViewport,
			out double xCorrectiveDistance) && ensureHorizontal)

		{
			if (caretLeftOfViewport)
				DocumentView.ScrollXOffset -= xCorrectiveDistance;
			else
				DocumentView.ScrollXOffset += xCorrectiveDistance;
			if (xCorrectiveDistance > _editorMetrics.CharAdvance && _autoDragScrollTimer is null) StartDrawCaretFocusBubble();
		}
		// CorrectScrollBarOffset();
		if (_ui.SmoothScroll)
			TryStartSmoothScroll();
		else
		{
			DocumentView.ScrollYOffset = DocumentView.TargetScrollYOffset;
			CorrectScrollBarOffset();
			Redraw();
		}
	}

	private void TryStartSmoothScroll()
	{
		if (DocumentView.ScrollYOffset == DocumentView.TargetScrollYOffset)
			return;
		if (_isSmoothScrolling)
			return;

		_isSmoothScrolling = true;
		_lastSmoothScrollFrameTime = TimeSpan.Zero;
		var diff = Math.Abs(DocumentView.TargetScrollYOffset - DocumentView.ScrollYOffset);
		_originalSmoothScrollDistance = diff;
		if (diff < EditorArea.Height / 2)
		{
			DocumentView.ScrollYOffset = DocumentView.TargetScrollYOffset;
			CorrectScrollBarOffset();
			StopSmoothScroll();
			Redraw();
			return;
		}
		RequestSmoothScrollFrame();
	}

	private void RequestSmoothScrollFrame()
	{
		var topLevel = TopLevel.GetTopLevel(this);
		if (topLevel is null)
		{
			_isSmoothScrolling = false;
			return;
		}
		topLevel.RequestAnimationFrame((t) => DoSmoothScroll(t));
	}

	private void DoSmoothScroll(TimeSpan frameTime)
	{
		if (!_isSmoothScrolling)
			return;

		var distance = DocumentView.TargetScrollYOffset - DocumentView.ScrollYOffset;
		double dt = (frameTime - _lastSmoothScrollFrameTime).TotalSeconds;
		_lastSmoothScrollFrameTime = frameTime;
		dt = Math.Min(dt, 0.1);

		if (Math.Abs(distance) < 0.5)
		{
			DocumentView.ScrollYOffset = DocumentView.TargetScrollYOffset;
			CorrectScrollBarOffset();
			StopSmoothScroll();
			Redraw();
			return;
		}
		double smoothing = _originalSmoothScrollDistance >= EditorArea.Height / 2 ? 45.0 : 14;
		double t = 1.0 - Math.Exp(-smoothing * dt);
		DocumentView.ScrollYOffset += distance * t;
		Redraw();
		RequestSmoothScrollFrame();
	}

	private void StopSmoothScroll()
	{
		_isSmoothScrolling = false;
		_originalSmoothScrollDistance = 0;
	}

	private void StartDrawCaretFocusBubble()
	{
		_caretFocusBubbleTimer?.Stop();
		_shouldDrawCaretFocusBubble = true;
		_caretFocusBubbleProgress = 0;
		_caretFocusBubbleStopwatch.Restart();
		_caretFocusBubbleTimer = new()
		{
			Interval = TimeSpan.FromMilliseconds(16),
		};
		_caretFocusBubbleTimer.Tick += (s, e) => Redraw();
		_caretFocusBubbleTimer.Start();
	}


	private void CorrectScrollBarOffset()
	{
		DocumentView.ScrollXOffset = Math.Clamp(
		  DocumentView.ScrollXOffset,
		  0,
		  Math.Max(0, GetDocumentWidthInPixels() - EditorArea.Width));

		DocumentView.ScrollYOffset = Math.Clamp(
		  DocumentView.ScrollYOffset,
		  0,
		  Math.Max(0, GetDocumentHeightInPixels() - EditorArea.Height));
	}
	private int MotionCount
	{
		get
		{
			if (MotionCountBuffer is null) return 1;
			return int.Parse(MotionCountBuffer);
		}
	}

	private void HandleKeyInput(KeyEventArgs e)
	{
		bool handled = false;
		// These work in all modes
		switch (e.Key)
		{
			case Key.Up:
				Document.CaretUp(MotionCount, _extendSelection);
				handled = true;
				break;

			case Key.Left:
				Document.CaretLeft(MotionCount, _extendSelection);
				handled = true;
				break;

			case Key.Right:
				Document.CaretRight(MotionCount, _extendSelection);
				handled = true;
				break;

			case Key.Down:
				Document.CaretDown(MotionCount, _extendSelection);
				handled = true;
				break;
		}

		if (Mode == Mode.Insert)
		{
			switch (e.Key)
			{
				case Key.Tab:
					Document.TypeChars("\t");
					handled = true;
					break;

				case Key.Return:
					Document.EnterNewLine();
					handled = true;
					break;

				case Key.Back:
					Document.BackSpace(Document.PrimaryCursorPosition);
					handled = true;
					break;
			}
		}
		else
		{
			switch (e.Key)
			{
				case Key.Space:
					EnterSpaceMode();
					break;
				case Key.O when e.KeyModifiers == KeyModifiers.Control:
					e.Handled = true;
					Jump(-1);
					return;
				case Key.I when e.KeyModifiers == KeyModifiers.Control:
					e.Handled = true;
					Jump(1);
					return;
			}
		}
		if (e.Key == Key.Escape)
		{
			ResetState();
			return;
		}

		if (handled)
		{
			ClearMotionCountBuffer();
			HoldCaretAndRedraw();
			EnsureCaretVisible();
		}
	}

	private void Jump(int direction = 1)
	{
		var jump = direction == 1 ? _editorContext.DocumentManager.JumpForward() : _editorContext.DocumentManager.JumpBack();
		if (jump)
			RevealJump();
		else
			_editorContext.ToastManager.ShowSimpleToast("Reached end of jumplist");
	}
	private bool TryHandleCompletionKey(KeyEventArgs e)
	{
		if (IsModifierKey(e.Key)) return false;

		if (Mode == Mode.Insert && _completionPopup.IsOpen && _shownCompletion is not null && _completionList.ItemCount > 0)
		{
			int step = e.Key switch
			{
				Key.Tab => e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1,
				Key.Down => 1,
				Key.Up => -1,
				_ => 0,
			};
			if (step != 0)
			{
				CycleCompletions(step);
				return true;
			}
		}

		//When 'return/enter', intercept and mark as handled so the event does not insert new line
		if (Document.IsCompletionPreviewActive)
		{
			if (e.Key == Key.Return)
			{
				//Hide and commit
				HideCompletionPopup();
				return true;
			}
		}

		//Any other key should commit the preview
		if (Document.IsCompletionPreviewActive)
			HideCompletionPopup();
		return false;
	}

	private static bool IsModifierKey(Key key) => key is
		Key.LeftShift or Key.RightShift or
		Key.LeftCtrl or Key.RightCtrl or
		Key.LeftAlt or Key.RightAlt or
		Key.LWin or Key.RWin;

	private void CycleCompletions(int step)
	{
		int count = _completionList.ItemCount;
		if (count == 0 || _shownCompletion is null) return;

		int current = _completionList.SelectedIndex;
		int next = current < 0
			? (step > 0 ? 0 : count - 1)
			: ((current + step) % count + count) % count;
		_completionList.SelectedIndex = next;
		_completionList.ScrollIntoView(next);

		if (_completionList.SelectedItem is not CompletionItem item) return;
		Document.PreviewCompletion(_shownCompletion, item);
		HoldCaretAndRedraw();
		EnsureCaretVisible();
	}

	private void ResetState()
	{
		EnterNormalMode();
		HoldCaretAndRedraw();
		ClearMotionCountBuffer();
		_editorContext.SmallInputPromptContext = null;
	}


	private void EnterNormalMode()
	{
		Mode = Mode.Normal;
	}


	private void EnterSpaceMode()
	{
		Mode = Mode.Space;
	}

	private void UpdateMotionCountBuffer(char buf)
	{
		if (MotionCountBuffer?.Length == 5) return;
		StringBuilder builder = new(MotionCountBuffer);
		builder.Append(buf);
		MotionCountBuffer = builder.ToString();
	}

	private void EnterInsertMode()
	{
		Mode = Mode.Insert;
	}

	private void EnterGotoMode()
	{
		Mode = Mode.Goto;
	}

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		Focus();
	}

	private int MaxVisualColsPerLine => (int)(EditorArea.Width / _editorMetrics.CharAdvance);

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
	{
		if (e.Property == BoundsProperty && HasDocument)
		{
			SaveScrollAnchor();
			if (_softWordWrap)
			{
				_lineCache.SetMaxVisualColsForWrap(MaxVisualColsPerLine);
			}
			_lineCache.BuildVisualLineTree();
			RestoreScrollAnchor();
			CorrectScrollBarOffset();
		}
		if (e.Property == IsVisibleProperty && e.GetNewValue<bool>())
		{
			Dispatcher.UIThread.Post(() => Focus(), DispatcherPriority.Loaded);
		}
		if (e.Property == ModeProperty)
		{
			if (e.GetNewValue<Mode>() != Mode.Insert) Document?.ClearPendingIndent();
			Document?.BeginTransaction();
			if (e.GetNewValue<Mode>() != Mode.Goto)
			{
				ClearMotionCountBuffer();
			}
		}
		if (e.Property == DocumentViewProperty)
		{
			OnDocumentViewChanged(e.OldValue, e.NewValue);
		}
		base.OnPropertyChanged(e);
	}

	private void OnDocumentViewChanged(object? oldValue, object? newValue)
	{

		if (oldValue is DocumentView oldView)
		{
			oldView.Document.DiagnosticsChanged -= DocumentDiagnosticsChanged;
			oldView.Document.CompletionsChanged -= DocumentCompletionsChanged;
			oldView.Document.CommitCompletionPreview();
			oldView.Document.ClearCompletions();
		}
		if (oldValue is DocumentView && _lineCache is not null)
		{
			_lineCache.VisualLineTreeUpdated -= LineCacheVisualLineTreeUpdated;
		}
		_isSmoothScrolling = false;
		HideTooltip();
		HideHoverPopup();
		HideCompletionPopup();
		if (newValue is DocumentView newView)
		{
			newView.Document.DiagnosticsChanged += DocumentDiagnosticsChanged;
			newView.Document.CompletionsChanged += DocumentCompletionsChanged;
			bool canReuseCache = newView.LineCache is not null &&
								 newView.LineCache.WordWrap == _softWordWrap &&
								 newView.LineCache.TabSize == _editorMetrics.TabSize;
			if (canReuseCache)
			{
				_lineCache = newView.LineCache!;
				if (_softWordWrap && _lineCache.MaxVisualColsPerLine != MaxVisualColsPerLine)
				{
					_lineCache.SetMaxVisualColsForWrap(MaxVisualColsPerLine);
					_lineCache.BuildVisualLineTree();
				}
			}
			else
			{
				_lineCache = Document.CreateLineCache(_editorMetrics.TabSize, _softWordWrap, MaxVisualColsPerLine);
				_lineCache.BuildVisualLineTree();
				newView.LineCache = _lineCache;
			}
			_lineCache.VisualLineTreeUpdated += LineCacheVisualLineTreeUpdated;
			CorrectScrollBarOffset();
			RevealCaretIfRequested();
			Focus();
			Redraw();
		}
		else
		{
			_lineCache = null!;
		}
	}


	private void RestoreScrollAnchor()
	{
		var visualLinesBefore = _lineCache.VisualLinesPrefixSum(DocumentView.FirstVisibleLogicalLineForRestore);
		DocumentView.ScrollYOffset = visualLinesBefore * _editorMetrics.LineHeight;
	}

	private void SaveScrollAnchor()
	{
		//Since visual lines will change, we need to retain the first visible logical line. 
		(int firstLogicalLine, int lastLogicalLine, double pixelOffset) = ComputeVisibleText();
		DocumentView.FirstVisibleLogicalLineForRestore = firstLogicalLine;
	}

	private void HoldCaretAndRedraw()
	{
		ResetCaretBlink();
		Redraw();
	}

	private void ResetCaretBlink()
	{
		_caretVisible = true;
		_caretBlinkTimer.Stop();
		_caretBlinkTimer.Start();
	}
	private void SetEditorMetrics()
	{
		_editorFontFace = ApplyConfigFontStyle(ResolveEditorFont().FontFamily);
		_normalLineNumberFontFace = new Typeface(
		_editorFontFace.FontFamily,
		_editorFontFace.Style,
		_editorFontFace.Weight);

		_focusedLineNumberTypeFace = new Typeface(
		_editorFontFace.FontFamily,
		_editorFontFace.Style,
		FontWeight.Bold);

		var text = MeasureText("#", _editorFontFace);

		var charAdvance = (float)text.WidthIncludingTrailingWhitespace;
		var lineHeight = text.Height * 1.15;
		var tabSize = 4;
		_editorMetrics = new(charAdvance, lineHeight, tabSize);
	}

	private Typeface ResolveEditorFont()
	{
		var bundled = new Typeface(BundledNerdFont);
		if (string.IsNullOrWhiteSpace(_ui.FontFamily)) return bundled;

		var name = _ui.FontFamily.Trim();
		if (!FontManager.Current.SystemFonts.Any(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)))
		{
			_editorContext.ToastManager.ShowWarningToast("Font not found", $"Font '{name}' can not be found, falling back to default font.");
			return bundled;
		}

		var typeface = new Typeface(name);
		if (IsMonospaced(typeface)) return typeface;

		_editorContext.ToastManager.ShowWarningToast("Unsupported font", $"Font '{name}' is not monospaced or could not be loaded, falling back to default font.");
		return bundled;
	}

	private Typeface ApplyConfigFontStyle(FontFamily family)
	{
		var style = FontStyle.Normal;
		var weight = FontWeight.Normal;
		foreach (var option in _ui.FontStyle)
		{
			switch (option.Trim().ToLowerInvariant())
			{
				case "normal" or "regular": break;
				case "italic": style = FontStyle.Italic; break;
				case "oblique": style = FontStyle.Oblique; break;
				case "thin": weight = FontWeight.Thin; break;
				case "extra-light": weight = FontWeight.ExtraLight; break;
				case "light": weight = FontWeight.Light; break;
				case "medium" or "medium-bold": weight = FontWeight.Medium; break;
				case "semi-bold": weight = FontWeight.SemiBold; break;
				case "bold": weight = FontWeight.Bold; break;
				case "extra-bold": weight = FontWeight.ExtraBold; break;
				case "black": weight = FontWeight.Black; break;
				default:
					_editorContext.ToastManager.ShowWarningToast("Invalid font style", $"'{option}' is not a valid font-style. Ignoring option.");
					break;
			}
		}
		return new Typeface(family, style, weight);
	}

	private bool IsMonospaced(Typeface typeface)
	{
		try
		{
			double narrow = MeasureText("i", typeface).Width;

			return Math.Abs(narrow - MeasureText("W", typeface).Width) < 0.01
				&& Math.Abs(narrow - MeasureText(".", typeface).Width) < 0.01;
		}
		catch
		{
			return false;
		}
	}

	private FormattedText MeasureText(string text, Typeface typeface) =>
		new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, _fontSize, Brushes.White);

	private double GetDocumentWidthInPixels()
	{
		return VisualToUI(new(_lineCache.Width, 0)).X;
	}

	private double GetDocumentHeightInPixels()
	{
		return _lineCache.TotalVisualLines() *
		  _editorMetrics.LineHeight + (EditorArea.Height - _editorMetrics.LineHeight);
	}
	private readonly float _editorHorizontalMargin = 10F;
	private readonly float _scrollBarDimension = 15;

	//Bounds of the actual textarea
	public Rect EditorArea =>
	  new(
		new Point(_editorHorizontalMargin + GutterWidth, 0),
		new Size(
		  Bounds.Width - 2 * _editorHorizontalMargin - _scrollBarDimension - GutterWidth,
		  Bounds.Height - _scrollBarDimension));

	public override void Render(DrawingContext context)
	{
		base.Render(context);
		if (!HasDocument) return;
		var visualLineTreeVersion = _visualLineTreeVersion;
		var visibleTextBounds = ComputeVisibleText();
		visibleTextBounds = ComputeVisibleText();
		DrawMainRectangle(context);

		//Don't flash this in the middle of a smooth scroll
		if (!_isSmoothScrolling)
		{
			DrawCursorLines(context);
			DrawSelection(context);
		}
		DrawCursor(context);
		DrawText(context, visibleTextBounds);
		DrawLineNumbers(context, visibleTextBounds);
		DrawDiagnosticGutter(context, visibleTextBounds);
		if (_ui.FocusBubble)
		{
			DrawCaretFocusBubble(context);
		}
		DrawHorizontalScrollbar(context);
		DrawVerticalScrollbar(context);
		DrawDiagnostics(context);

		// This is a hack to fix the weird bug where EnsureCaretVisible() undershoots for long distances because of newly measured lines
		// Drawing creates layouts for visible lines. If that changed the visual-line
		// prefix sums, re-check the caret against the now-measured viewport on the UI
		// dispatcher, after this render has finished.
		// should not do this when moving the scroll bar manually or scrolling with the wheel
		if (_retryCaretVisibilityAfterMeasure && visualLineTreeVersion != _visualLineTreeVersion && (_didMoveScrollBar == false && _didScrollWithWheel == false))
		{
			_retryCaretVisibilityAfterMeasure = false;
			Dispatcher.UIThread.Post(() => EnsureCaretVisible());
		}
		_didMoveScrollBar = false;
		_didScrollWithWheel = false;
	}

	private void DrawDiagnostics(DrawingContext context)
	{
		var diagnostics = Document.Diagnostics;
		//Bugs in the LSP server can crash us so we try catch here
		try
		{
			foreach (var diagnostic in diagnostics)
			{
				DrawDiagnosticsCore(context, diagnostic);
			}
		}
		catch { }
	}

	private void DrawDiagnosticsCore(DrawingContext context, Diagnostic diagnostic)
	{
		if (diagnostic.Severity == DiagnosticSeverity.Hint) return;
		var lspTextRange = diagnostic.Range;
		var lower = new Coordinate(lspTextRange.Start.Character, lspTextRange.Start.Line);
		var higher = new Coordinate(lspTextRange.End.Character, lspTextRange.End.Line);

		var firstLine = lower.Line;
		var lastLine = higher.Line;
		var VisibleTextBounds = ComputeVisibleText();
		firstLine = Math.Max(firstLine, VisibleTextBounds.firstLogicalLine);
		lastLine = Math.Min(lastLine, VisibleTextBounds.lastPossibleLogicalLine);
		if (firstLine > lastLine) return;
		var visualLineSum = _lineCache.VisualLinesPrefixSum(firstLine);
		for (int i = firstLine; i <= lastLine; i++)
		{
			var lineLayout = _lineCache.GetOrCreate(i);
			if (lineLayout is null) continue;
			if (i > firstLine)
				visualLineSum = _lineCache.VisualLinesPrefixSum(i);
			for (int j = 0; j < _lineCache.VisualLineCountAt(i); j++)
			{
				var startAtPixels = EditorArea.Left;
				var endOfVisualLine = lineLayout.VisualLines[j].CellCount;
				var endAtPixels = endOfVisualLine * _editorMetrics.CharAdvance + EditorArea.Left;
				if (i == lower.Line)
				{
					var startVisualCoord = lineLayout.GetVisualCoordinate(lower, _useWideCursor);
					if (j < startVisualCoord.VisualLine)
					{
						visualLineSum++;
						continue;
					}
					if (j == startVisualCoord.VisualLine)
					{
						startAtPixels = EditorArea.Left + startVisualCoord.VisualCol * _editorMetrics.CharAdvance;
					}
				}
				if (i == higher.Line)
				{
					var endVisualCoord = lineLayout.GetVisualCoordinate(higher, _useWideCursor);
					if (j > endVisualCoord.VisualLine)
					{
						break;
					}
					if (j == endVisualCoord.VisualLine)
					{
						endAtPixels = endVisualCoord.VisualCol * _editorMetrics.CharAdvance + EditorArea.Left;
					}
				}
				var point = new Point(startAtPixels - DocumentView!.ScrollXOffset, visualLineSum * _editorMetrics.LineHeight - DocumentView.ScrollYOffset);
				var width = endAtPixels - startAtPixels;
				// var size = new Size(endAtPixels - startAtPixels, _editorMetrics.LineHeight);
				// context.FillRectangle(new SolidColorBrush(Colors.Red, 0.25), new Rect(point, size));
				DrawDiagnosticSquiggle(context, point, point.WithX(point.X + width), diagnostic.Severity);
				visualLineSum++;
			}
		}
	}

	private void DrawDiagnosticSquiggle(DrawingContext context, Point startPoint, Point endPoint, DiagnosticSeverity? severity)
	{
		startPoint = startPoint.WithY(startPoint.Y + _editorMetrics.LineHeight);
		endPoint = endPoint.WithY(endPoint.Y + _editorMetrics.LineHeight);
		var startX = startPoint.X;
		var endX = endPoint.X;
		var totalWidth = endX - startX;
		if (totalWidth <= 0)
			return;
		var baseWaveWidth = _editorMetrics.CharAdvance * 0.5;
		var baseAmplitude = _editorMetrics.LineHeight * 0.12;
		var seed = HashCode.Combine((int)startX, (int)startPoint.Y, (int)endX);
		var rng = new Random(seed);
		var geometry = new StreamGeometry();
		using var ctx = geometry.Open();
		ctx.BeginFigure(startPoint, false);
		var x = startX;
		var up = true;
		var baseY = startPoint.Y;
		while (x < endX)
		{
			var stepWidth = baseWaveWidth * (0.8 + rng.NextDouble() * 0.5);
			var amplitude = baseAmplitude * (0.7 + rng.NextDouble() * 0.6);
			var nextX = Math.Min(x + stepWidth, endX);
			var midX = (x + nextX) / 2;
			var peakY = baseY + (up ? -amplitude : amplitude);
			ctx.QuadraticBezierTo(new Point(midX, peakY), new Point(nextX, baseY));
			x = nextX;
			up = !up;
		}
		ctx.EndFigure(false);
		var pen = new Pen(GetDiagnosticBrush(severity), 1.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
		context.DrawGeometry(null, pen, geometry);
	}

	private IBrush GetDiagnosticBrush(DiagnosticSeverity? severity) => (severity ?? DiagnosticSeverity.Error) switch
	{
		DiagnosticSeverity.Error => _diagnosticErrorBrush,
		DiagnosticSeverity.Warning => _diagnosticWarningBrush,
		DiagnosticSeverity.Information => _diagnosticInfoBrush,
		_ => _diagnosticHintBrush,
	};

	private void DrawDiagnosticGutter(DrawingContext context, VisibleTextBounds visibleTextBounds)
	{
		if (!_drawDiagnosticGutter || DiagnosticGutterWidth == 0) return;
		var diagnostics = Document.Diagnostics;
		if (diagnostics.Count == 0) return;

		var firstLine = visibleTextBounds.firstLogicalLine;
		var lastLine = Math.Min(visibleTextBounds.lastPossibleLogicalLine, Document.LineCount - 1);
		if (firstLine > lastLine) return;

		Dictionary<int, DiagnosticSeverity>? mostSevereByLine = null;
		foreach (var diagnostic in diagnostics)
		{
			var severity = diagnostic.Severity ?? DiagnosticSeverity.Error;
			if (severity == DiagnosticSeverity.Hint) continue;
			var line = diagnostic.Range.Start.Line;
			if (line < firstLine || line > lastLine) continue;
			mostSevereByLine ??= [];
			if (!mostSevereByLine.TryGetValue(line, out var existing) || severity < existing)
				mostSevereByLine[line] = severity;
		}
		if (mostSevereByLine is null) return;

		using var clip = context.PushClip(DiagnosticGutterRect);
		var radius = Math.Max(2, Math.Min(DiagnosticGutterWidth, _editorMetrics.LineHeight) * 0.2);
		var centerX = DiagnosticGutterRect.Center.X;
		var visualLine = 0;
		for (int i = firstLine; i <= lastLine; i++)
		{
			var lineLayout = _lineCache.GetOrCreate(i);
			if (lineLayout is null) continue;
			if (mostSevereByLine.TryGetValue(i, out var severity))
			{
				var centerY = visualLine * _editorMetrics.LineHeight - visibleTextBounds.pixelOffset + _editorMetrics.LineHeight / 2;
				context.DrawEllipse(GetDiagnosticBrush(severity), null, new Point(centerX, centerY), radius, radius);
			}
			visualLine += lineLayout.VisualLines.Count;
		}
	}
	private void DrawCaretFocusBubble(DrawingContext context)
	{
		if (!_shouldDrawCaretFocusBubble)
			return;

		var caretRect = GetCursorRect(Document.PrimaryCursorRange);
		if (caretRect is null)
			return;

		_caretFocusBubbleProgress = Math.Clamp(
			_caretFocusBubbleStopwatch.Elapsed.TotalMilliseconds
				/ CaretFocusBubbleDurationMs,
			0,
			1);

		if (_caretFocusBubbleProgress >= 1)
		{
			_caretFocusBubbleTimer?.Stop();
			_caretFocusBubbleTimer = null;
			_caretFocusBubbleStopwatch.Stop();
			_shouldDrawCaretFocusBubble = false;
			return;
		}
		var t = _caretFocusBubbleProgress;
		// Ease out.
		var eased = 1 - Math.Pow(1 - t, 3);

		var radius = 6 + eased * 74;
		var opacity = 1 - t;

		var color = Color.FromArgb(
			(byte)(_focusBubbleColor.A * opacity),
			_focusBubbleColor.R,
			_focusBubbleColor.G,
			_focusBubbleColor.B);

		context.DrawEllipse(
			Brushes.Transparent,
			new Pen(new SolidColorBrush(color), 4),
			caretRect.Value.Position,
			radius,
			radius);
	}
	private void DrawSelection(DrawingContext context)
	{
		var primary = Document.Selections.PrimaryIndex;
		for (int i = 0; i < Document.Selections.Count; i++)
		{
			var cursor = Document.Selections[i];
			DrawSelectionCore(context, cursor, i == primary ? _primarySelectionBrush : _selectionBrush);
		}
	}

	private void DrawCursorLines(DrawingContext context)
	{
		var primary = Document.Selections.PrimaryIndex;
		for (int i = 0; i < Document.Selections.Count; i++)
			if (i != primary)
				DrawCursorLine(context, Document.Selections[i], _secondaryCursorLineBrush);
		DrawCursorLine(context, Document.Selections[primary], _primaryCursorLineBrush);
	}

	private void DrawCursorLine(DrawingContext context, Sekani.EditorCore.Range range, IBrush brush)
	{
		var coord = Document.GetCoordinate(range.Head);
		var layout = _lineCache.GetOrCreate(coord.Line);
		if (layout is null) return;

		var visual = layout.GetVisualCoordinate(coord);
		var visualLine = _lineCache.VisualLinesPrefixSum(coord.Line) + visual.VisualLine;
		var y = visualLine * _editorMetrics.LineHeight - DocumentView!.ScrollYOffset;
		if (y + _editorMetrics.LineHeight < EditorArea.Top || y > EditorArea.Bottom) return;
		context.FillRectangle(brush, new Rect(0, y, Bounds.Width, _editorMetrics.LineHeight));
	}

	private const double SelectionCornerRadius = 6;
	private readonly List<Rect> _selectionRows = [];
	private readonly List<Point> _selectionOutline = [];

	private void DrawSelectionCore(DrawingContext context, Sekani.EditorCore.Range range, IBrush brush)
	{
		using
		var clip = context.PushClip(EditorArea);
		_selectionRows.Clear();
		if (Mode == Mode.Insert && !range.HasActiveSelection) return;
		var higher = Document.GetCoordinate(range.GetTextSpan(Document.GetPosAdvance).End);
		var lower = Document.GetCoordinate(range.From);

		var firstLine = lower.Line;
		var lastLine = higher.Line;
		var VisibleTextBounds = ComputeVisibleText();
		firstLine = Math.Max(firstLine, VisibleTextBounds.firstLogicalLine);
		lastLine = Math.Min(lastLine, VisibleTextBounds.lastPossibleLogicalLine);
		if (firstLine > lastLine) return;
		var visualLineSum = _lineCache.VisualLinesPrefixSum(firstLine);
		for (int i = firstLine; i <= lastLine; i++)
		{
			var lineLayout = _lineCache.GetOrCreate(i);
			if (lineLayout is null) continue;
			if (i > firstLine)
				visualLineSum = _lineCache.VisualLinesPrefixSum(i);
			for (int j = 0; j < _lineCache.VisualLineCountAt(i); j++)
			{
				var startAtPixels = EditorArea.Left;
				// var endOfVisualLine = lineLayout.VisualLines[j].VisualLength;
				var endOfVisualLine = lineLayout.VisualLines[j].CellCount;
				var endAtPixels = endOfVisualLine * _editorMetrics.CharAdvance + EditorArea.Left;
				if (i == lower.Line)
				{
					var startVisualCoord = lineLayout.GetVisualCoordinate(lower, _useWideCursor);
					if (j < startVisualCoord.VisualLine)
					{
						visualLineSum++;
						continue;
					}
					if (j == startVisualCoord.VisualLine)
					{
						startAtPixels = EditorArea.Left + startVisualCoord.VisualCol * _editorMetrics.CharAdvance;
					}
				}
				if (i == higher.Line)
				{
					var endVisualCoord = lineLayout.GetVisualCoordinate(higher, _useWideCursor);
					if (j > endVisualCoord.VisualLine)
					{
						break;
					}
					if (j == endVisualCoord.VisualLine)
					{
						endAtPixels = endVisualCoord.VisualCol * _editorMetrics.CharAdvance + EditorArea.Left;
					}
				}
				var point = new Point(startAtPixels - DocumentView.ScrollXOffset, visualLineSum * _editorMetrics.LineHeight - DocumentView.ScrollYOffset);
				var size = new Size(endAtPixels - startAtPixels, _editorMetrics.LineHeight);
				_selectionRows.Add(new Rect(point, size));
				visualLineSum++;
			}
		}
		FillSelectionRows(context, _selectionRows, brush);
	}

	//Yeah i have no clue how this fancy math works
	private void FillSelectionRows(DrawingContext context, List<Rect> rows, IBrush brush)
	{
		if (rows.Count > 0 && rows[^1].Width <= 0) rows.RemoveAt(rows.Count - 1);
		for (int i = 0; i < rows.Count; i++)
		{
			if (rows[i].Width <= 0)
				rows[i] = rows[i].WithWidth(_editorMetrics.CharAdvance);
		}

		int groupStart = 0;
		for (int i = 1; i <= rows.Count; i++)
		{
			bool continuesGroup = i < rows.Count &&
				rows[i].Left < rows[i - 1].Right &&
				rows[i - 1].Left < rows[i].Right;
			if (continuesGroup) continue;
			FillSelectionGroup(context, rows, groupStart, i - 1, brush);
			groupStart = i;
		}
	}

	private void FillSelectionGroup(DrawingContext context, List<Rect> rows, int first, int last, IBrush brush)
	{
		if (first > last) return;
		var outline = _selectionOutline;
		outline.Clear();

		outline.Add(rows[first].TopLeft);
		outline.Add(rows[first].TopRight);
		for (int i = first; i < last; i++)
		{
			outline.Add(new Point(rows[i].Right, rows[i].Bottom));
			outline.Add(new Point(rows[i + 1].Right, rows[i].Bottom));
		}
		outline.Add(rows[last].BottomRight);
		outline.Add(rows[last].BottomLeft);
		for (int i = last; i > first; i--)
		{
			outline.Add(new Point(rows[i].Left, rows[i].Top));
			outline.Add(new Point(rows[i - 1].Left, rows[i].Top));
		}
		RemoveRedundantOutlinePoints(outline);
		if (outline.Count < 3) return;

		var geometry = new StreamGeometry();
		using (var ctx = geometry.Open())
		{
			int n = outline.Count;
			var (_, firstExit) = RoundedCorner(outline, 0);
			ctx.BeginFigure(firstExit, isFilled: true);
			for (int k = 1; k <= n; k++)
			{
				int index = k % n;
				var (entry, exit) = RoundedCorner(outline, index);
				ctx.LineTo(entry);
				ctx.QuadraticBezierTo(outline[index], exit);
			}
			ctx.EndFigure(true);
		}
		context.DrawGeometry(brush, null, geometry);
	}

	private static (Point Entry, Point Exit) RoundedCorner(List<Point> outline, int index)
	{
		int n = outline.Count;
		var corner = outline[index];
		var previous = outline[(index - 1 + n) % n];
		var next = outline[(index + 1) % n];

		var toPrevious = previous - corner;
		var toNext = next - corner;
		double previousLength = Math.Sqrt(toPrevious.X * toPrevious.X + toPrevious.Y * toPrevious.Y);
		double nextLength = Math.Sqrt(toNext.X * toNext.X + toNext.Y * toNext.Y);
		double radius = Math.Min(SelectionCornerRadius, Math.Min(previousLength, nextLength) / 2);

		var entry = corner + toPrevious * (radius / previousLength);
		var exit = corner + toNext * (radius / nextLength);
		return (entry, exit);
	}

	private static void RemoveRedundantOutlinePoints(List<Point> outline)
	{
		bool removed = true;
		while (removed && outline.Count >= 3)
		{
			removed = false;
			for (int i = 0; i < outline.Count && outline.Count >= 3; i++)
			{
				var previous = outline[(i - 1 + outline.Count) % outline.Count];
				var current = outline[i];
				var next = outline[(i + 1) % outline.Count];
				bool duplicate = current == previous;
				bool collinear = (previous.X == current.X && current.X == next.X) ||
					(previous.Y == current.Y && current.Y == next.Y);
				if (duplicate || collinear)
				{
					outline.RemoveAt(i);
					removed = true;
					i--;
				}
			}
		}
	}
	private void DrawLineNumbers(DrawingContext context, VisibleTextBounds visibleTextBounds)
	{
		if (!_ui.LineNumbers || LineNumberSectWidth == 0)
			return;
		using
		var clip = context.PushClip(LineNumbersSectRect);
		using var textOptions = context.PushTextOptions(new TextOptions
		{
			BaselinePixelAlignment = BaselinePixelAlignment.Unaligned,
			TextHintingMode = TextHintingMode.None
		});

		// gutter
		context.DrawLine(
		  new Pen(_lineNumberGutterBrush),
		  new Point(LineNumbersSectRect.Right, 0),
		  new Point(LineNumbersSectRect.Right, LineNumbersSectRect.Height));

		int visualLine = 0;
		var lastLogicalLine = visibleTextBounds.lastPossibleLogicalLine + 5;
		lastLogicalLine += 5;
		for (int i = visibleTextBounds.firstLogicalLine; i < lastLogicalLine; i++)
		{
			if (i >= Document.LineCount) return;
			var lineLayout = _lineCache.GetOrCreate(i);
			if (lineLayout is null)
				continue;
			var caretLine = Document.PrimaryCursorPosition.Line;
			var number = _ui.LineNumberDisplay == LineNumberDisplay.Relative
				? (i == caretLine ? i + 1 : Math.Abs(i - caretLine))
				: i + 1;
			var ft = new FormattedText(
			  number.ToString(),
			  CultureInfo.InvariantCulture,
			  FlowDirection.LeftToRight,
			  i == Document.PrimaryCursorPosition.Line ? _focusedLineNumberTypeFace : _normalLineNumberFontFace,
			  _fontSize,
			  i == Document.PrimaryCursorPosition.Line ? _focusedLineNumberBrush : _lineNumberBrush
			);
			var x = LineNumbersSectRect.Right - ft.Width - 5;
			var point = new Point(
			  x,
			  visualLine * _editorMetrics.LineHeight - visibleTextBounds.pixelOffset);
			context.DrawText(ft, point);
			visualLine += lineLayout.VisualLines.Count;
		}
	}
	private void DrawHorizontalScrollbar(DrawingContext context)
	{
		if (!_canScrollX) return;
		var rect = GetHorizontalScrollbarRect();
		context.FillRectangle(_scrollBarBrush, rect);
	}

	private void DrawVerticalScrollbar(DrawingContext context)
	{
		if (!_canScrollY) return;
		var rect = GetVerticalScrollbarRect();
		context.FillRectangle(_scrollBarBrush, rect);
	}

	private void DrawMainRectangle(DrawingContext context)
	{
		var background = _mainBackgroundBrush.WithOpacity(Math.Clamp(_ui.EditorOpacity, 0, 1));
		context.DrawRectangle(background, new Pen(Brushes.Black, 1), Bounds);
	}

	protected override void OnPointerPressed(PointerPressedEventArgs e)
	{
		HideTooltip();
		HideHoverPopup();
		if (!HasDocument) return;
		HideCompletionPopup();
		Focus();
		StopSmoothScroll();
		base.OnPointerPressed(e);
		TryHittestScrollbars(e, out bool didHitTestScrollBars);
		if (didHitTestScrollBars) return;
		SetCursorToMousePos(e);
	}
	private Coordinate? MousePosToCursor(Point mousePoint)
	{

		if (_lineCache is null)
			return null;
		int targetVisualLine = Math.Max(
		  0,
		  (int)((mousePoint.Y - EditorArea.Top + DocumentView.ScrollYOffset) /
			_editorMetrics.LineHeight));

		int visualCol = Math.Max(
		  0,
		  (int)((mousePoint.X - EditorArea.Left + DocumentView.ScrollXOffset) /
			_editorMetrics.CharAdvance));

		// Find the logical line containing targetVisualLine.
		int logicalLineIndex = Math.Min(Document.LineCount, _lineCache.FindByPrefixSum(targetVisualLine, out int visualLineSum));
		var layout = _lineCache.GetOrCreate(
		  logicalLineIndex);

		if (layout is null)
			return null;

		int localVisualLine =
		  targetVisualLine - visualLineSum;

		var vpos = new VisualCoordinate(
		  visualCol,
		  localVisualLine);

		int logicalColumn =
		  layout.GetLogicalColumn(vpos);
		return new Coordinate(logicalColumn, logicalLineIndex);
	}
	private void SetCursorToMousePos(PointerPressedEventArgs e)
	{
		var pos = MousePosToCursor(e.GetPosition(this));
		if (pos is null) return;
		Document.BeginTransaction();
		CollapseCursors();
		Document.SetCursor(pos);
		_caretVisible = true;
		_pointerPressedOnCoordinate = true;
		Redraw();
	}

	private void TryHittestScrollbars(PointerEventArgs e, out bool didHitTestScrollBars)
	{
		var point = e.GetPosition(this);

		if (_canScrollX &&
		  GetHorizontalScrollbarRect().Contains(point))
		{
			e.Handled = true;

			_pointerPressedOnHorizontalScrollbar = true;
			_scrollbarPointerStartX = point.X;
			_scrollbarScrollStartX = DocumentView.ScrollXOffset;
			didHitTestScrollBars = true;
			return;
		}

		if (_canScrollY &&
		  GetVerticalScrollbarRect().Contains(point))
		{
			e.Handled = true;

			_pointerPressedOnVerticalScrollbar = true;
			_scrollbarPointerStartY = point.Y;
			_scrollbarScrollStartY = DocumentView.ScrollYOffset;
			didHitTestScrollBars = true;
			return;
		}
		didHitTestScrollBars = false;
	}

	protected override void OnPointerMoved(PointerEventArgs e)
	{
		base.OnPointerMoved(e);
		if (!HasDocument) return;
		TryMoveScrollbars(e, out bool didMoveScrollBars);
		if (didMoveScrollBars)
		{
			_didMoveScrollBar = true;
		}
		;
		TryDoDragSelection(e);
		TryDoAutoScrollForDragSelection(e);

		TryShowTooltip(e);
	}

	private void TryShowTooltip(PointerEventArgs e)
	{
		var point = e.GetPosition(this);
		if (IsPointerInteracting || _hoverPopupCts is not null || !EditorArea.Contains(point))
		{
			HideTooltip();
			return;
		}

		var pos = MousePosToCursor(point);
		var hovered = pos is null ? [] : DiagnosticsAt(pos);

		//See if hover pos is inside the range,
		var hoverTarget = pos is not null && IsOverText(pos, point) ? pos.ToLspPosition() : null;
		var sameTarget = _hoveredRange is { } range ? pos is not null && ContainsPosition(range, pos) : hoverTarget is null;
		if (sameTarget && hovered.Count == _hoveredDiagnostics.Count && hovered.SequenceEqual(_hoveredDiagnostics, ReferenceEqualityComparer.Instance))
			return;

		HideTooltip();
		if (hovered.Count == 0 && hoverTarget is null) return;
		_hoveredDiagnostics = hovered;

		//Set hovered range start and end to hovertarget only, Server might send us the resolved hovered symbol later.
		_hoveredRange = hoverTarget is null ? null : new() { Start = hoverTarget, End = hoverTarget };
		_tooltipTimer.Start();
	}

	private List<Diagnostic> DiagnosticsAt(Coordinate pos) =>
		[.. Document.Diagnostics.Where(d => d.Severity != DiagnosticSeverity.Hint && ContainsPosition(d.Range, pos))];

	private bool IsOverText(Coordinate pos, Point point)
	{
		if (GetCharRect(pos) is not { } rect || !rect.Contains(point)) return false;
		var text = _lineCache.GetOrCreate(pos.Line)?.LogicalText ?? "";
		return pos.Col < text.Length && !char.IsWhiteSpace(text[pos.Col]);
	}

	private static bool ContainsPosition(LSPTextRange range, Coordinate pos)
	{
		var start = (range.Start.Line, range.Start.Character);
		var end = (range.End.Line, range.End.Character);
		var point = (pos.Line, pos.Col);
		if (Compare(point, start) < 0) return false;
		if (Compare(start, end) == 0) return Compare(point, start) == 0;
		return Compare(point, end) < 0;

		static int Compare((int Line, int Col) a, (int Line, int Col) b) =>
			a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Col.CompareTo(b.Col);
	}

	protected override void OnPointerExited(PointerEventArgs e)
	{
		base.OnPointerExited(e);
		HideTooltip();
	}

	private void TryDoAutoScrollForDragSelection(PointerEventArgs e)
	{
		if (!_pointerPressedOnCoordinate) return;
		var point = e.GetPosition(this);
		if (point.Y < EditorArea.Top + _autoScrollMargin || point.Y > EditorArea.Bottom - _autoScrollMargin)
		{
			StartAutoDragScrollTimer(e);
			return;
		}
		_autoDragScrollTimer?.Stop();
		_autoDragScrollTimer = null;
	}

	private void StartAutoDragScrollTimer(PointerEventArgs e)
	{
		//if already dragging do nothing
		if (_autoDragScrollTimer is not null) return;

		var point = e.GetPosition(this);
		_autoDragScrollTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(16)
		};

		_autoDragScrollTimer.Tick += (_, _) =>
		{
			CollapseCursors();
			if (point.Y < EditorArea.Top + _autoScrollMargin)
			{
				//this is rough but just check if we can move the caret up vertically
				var layout = _lineCache.GetOrCreate(Document.PrimaryCursorPosition.Line);
				if (layout is null) return;
				var posInLine = layout.GetVisualCoordinate(Document.PrimaryCursorPosition);

				if (layout.VisualLines.Count > 1)
				{
					if (posInLine.VisualLine != 0)
					{
						var newVisualCoord = new VisualCoordinate(
						  DocumentView.PreferredDragScrollVisualColumn,
						  posInLine.VisualLine - 1);

						var newLogicalCol = layout.GetLogicalColumn(newVisualCoord);
						var offset = Document.GetOffset(new(newLogicalCol, Document.PrimaryCursorPosition.Line));
						Document.MoveHead(offset, Document.Selections.PrimaryIndex);
						EnsureCaretVisible();
						Redraw();
						return;
					}
				}

				if (Document.PrimaryCursorPosition.Line == 0) return;

				var layoutOfPrevLine = _lineCache.GetOrCreate(
				  Document.PrimaryCursorPosition.Line - 1);

				if (layoutOfPrevLine is null) return;

				var lastVisualLineOfPrevLine =
				  layoutOfPrevLine.VisualLines.Count - 1;

				var newVisualCoordOfLastLine = new VisualCoordinate(
				  DocumentView.PreferredDragScrollVisualColumn,
				  lastVisualLineOfPrevLine);

				var newLogicalColOfLastLine =
				  layoutOfPrevLine.GetLogicalColumn(
					newVisualCoordOfLastLine);

				Document.MoveHead(Document.GetOffset(new(newLogicalColOfLastLine, Document.PrimaryCursorPosition.Line - 1)), Document.Selections.PrimaryIndex);
				EnsureCaretVisible();
				Redraw();
			}

			if (point.Y > EditorArea.Bottom - _autoScrollMargin)
			{
				var layout = _lineCache.GetOrCreate(Document.PrimaryCursorPosition.Line);
				if (layout is null) return;

				var posInLine = layout.GetVisualCoordinate(Document.PrimaryCursorPosition);

				if (layout.VisualLines.Count > 1)
				{
					if (posInLine.VisualLine < layout.VisualLines.Count - 1)
					{
						var newVisualCoord = new VisualCoordinate(
						  DocumentView.PreferredDragScrollVisualColumn,
						  posInLine.VisualLine + 1);

						var newLogicalCol = layout.GetLogicalColumn(
						  newVisualCoord);
						Document.MoveHead(Document.GetOffset(new(newLogicalCol, Document.PrimaryCursorPosition.Line)), Document.Selections.PrimaryIndex);
						EnsureCaretVisible();
						Redraw();
						return;
					}
				}

				if (Document.PrimaryCursorPosition.Line >= Document.LineCount - 1)
					return;

				var layoutOfNextLine = _lineCache.GetOrCreate(
				  Document.PrimaryCursorPosition.Line + 1);

				if (layoutOfNextLine is null) return;

				var newVisualCoordOfFirstLine = new VisualCoordinate(
				  DocumentView.PreferredDragScrollVisualColumn,
				  0);

				var newLogicalColOfFirstLine =
				  layoutOfNextLine.GetLogicalColumn(
					newVisualCoordOfFirstLine);
				Document.MoveHead(Document.GetOffset(new(newLogicalColOfFirstLine, Document.PrimaryCursorPosition.Line + 1)), Document.Selections.PrimaryIndex);
				EnsureCaretVisible();
				Redraw();
			}
		};

		_autoDragScrollTimer.Start();
	}
	private void TryDoDragSelection(PointerEventArgs e)
	{
		if (!_pointerPressedOnCoordinate) return;
		EnsureCaretVisible(ensureHorizontal: true, ensureVertical: false);
		var pos = MousePosToCursor(e.GetPosition(this));
		if (pos is null) return;

		Document.MoveHead(Document.GetOffset(pos), Document.Selections.PrimaryIndex);
		var layout = _lineCache.GetOrCreate(pos.Line);
		if (layout is null) return;
		DocumentView.PreferredDragScrollVisualColumn = layout.GetVisualCoordinate(Document.PrimaryCursorPosition).VisualCol;
		Redraw();
	}

	private void TryMoveScrollbars(PointerEventArgs e, out bool didMoveScrollBars)
	{
		var point = e.GetPosition(this);
		didMoveScrollBars = false;
		if (_pointerPressedOnHorizontalScrollbar)
		{
			var pointerDelta = point.X - _scrollbarPointerStartX;

			var documentWidth = GetDocumentWidthInPixels();
			var thumbRect = GetHorizontalScrollbarRect();

			var maxScrollOffset =
			  Math.Max(0, documentWidth - EditorArea.Width);

			var maxThumbOffset =
			  EditorArea.Width - thumbRect.Width;

			if (maxThumbOffset > 0)
			{
				var scrollDelta =
				  pointerDelta / maxThumbOffset * maxScrollOffset;

				DocumentView.ScrollXOffset = Math.Clamp(
				  _scrollbarScrollStartX + scrollDelta,
				  0,
				  maxScrollOffset);
			}

			Redraw();
			didMoveScrollBars = true;
			return;
		}

		if (_pointerPressedOnVerticalScrollbar)
		{
			var pointerDelta = point.Y - _scrollbarPointerStartY;

			var documentHeight = GetDocumentHeightInPixels();
			var thumbRect = GetVerticalScrollbarRect();

			var maxScrollOffset =
			  Math.Max(0, documentHeight - EditorArea.Height);

			var maxThumbOffset =
			  EditorArea.Height - thumbRect.Height;

			if (maxThumbOffset > 0)
			{
				var scrollDelta =
				  pointerDelta / maxThumbOffset * maxScrollOffset;

				DocumentView.ScrollYOffset = Math.Clamp(
				  _scrollbarScrollStartY + scrollDelta,
				  0,
				  maxScrollOffset);
			}
			didMoveScrollBars = true;
			Redraw();
		}
	}

	private void Redraw() => InvalidateVisual();

	private void DocumentDiagnosticsChanged(object? sender, EventArgs e)
	{
		if (Interlocked.Exchange(ref _diagnosticRedrawQueued, 1) != 0)
			return;

		Dispatcher.UIThread.Post(() =>
		{
			Interlocked.Exchange(ref _diagnosticRedrawQueued, 0);
			HideTooltip();
			Redraw();
		}, DispatcherPriority.Render);
	}


	//TODO: fuzzy this
	protected override void OnPointerReleased(PointerReleasedEventArgs e)
	{
		ResetPointerPressed();
	}

	private void ResetPointerPressed()
	{
		_pointerPressedOnHorizontalScrollbar = false;
		_pointerPressedOnVerticalScrollbar = false;
		_pointerPressedOnCoordinate = false;
		_autoDragScrollTimer?.Stop();
		_autoDragScrollTimer = null;
		Cursor = new Cursor(StandardCursorType.Ibeam);
	}

	protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
	{
		base.OnPointerWheelChanged(e);
		HideTooltip();
		HideHoverPopup();
		HideCompletionPopup();
		if (!HasDocument) return;
		StopSmoothScroll();
		if (!_canScrollY)
			return;

		var maxScrollOffset = Math.Max(
		  0,
		  GetDocumentHeightInPixels() - EditorArea.Height);

		var scrollAmount = 20.0;

		DocumentView.ScrollYOffset = Math.Clamp(
		  DocumentView.ScrollYOffset - (e.Delta.Y * scrollAmount),
		  0,
		  maxScrollOffset);
		_didScrollWithWheel = true;

		Redraw();

		e.Handled = true;
	}

	private VisibleTextBounds ComputeVisibleText()
	{
		double startAt = Math.Max(
		  0,
		  (DocumentView.ScrollYOffset / _editorMetrics.LineHeight));

		int targetVisualLine = (int)startAt;

		int firstLogicalLine =
		  _lineCache.FindByPrefixSum(
			targetVisualLine,
			out int visualSum);
		double offset =
		  (startAt - visualSum) * _editorMetrics.LineHeight;
		//worst case, no matter how it wraps we don't ever need to draw more than this amount so this isnt really the last visible logical line
		int lastLogicalLine = (int)Math.Ceiling((EditorArea.Height + offset) / _editorMetrics.LineHeight) + firstLogicalLine;
		return new(firstLogicalLine, lastLogicalLine, offset);
	}
	private void DrawText(DrawingContext context, VisibleTextBounds visibleTextBounds)
	{
		using var textOptions = context.PushTextOptions(new TextOptions
		{
			BaselinePixelAlignment = BaselinePixelAlignment.Unaligned,
			TextHintingMode = TextHintingMode.None
		});

		int currentVisualLine = 0;
		int logicalLineToBeginCount = visibleTextBounds.firstLogicalLine;
		var lastLogicalLine = visibleTextBounds.lastPossibleLogicalLine + 5;

		_blockCursorDecorator.Active = _cursorStyle == CursorStyle.Block && _caretVisible;
		_selectionDecorator.IncludeEmpty = Mode != Mode.Insert;
		foreach (var decorator in _textDecorators)
			decorator.PrepareForFrame(Document, _themeManager, _mainTextBrush, logicalLineToBeginCount, visibleTextBounds.lastPossibleLogicalLine);
		var decorations = new List<LineDecoration>();

		using (var clip = context.PushClip(EditorArea))
		{
			for (int i = logicalLineToBeginCount; i <= visibleTextBounds.lastPossibleLogicalLine; i++)
			{
				// Console.WriteLine($"Line : {i + 1}");
				if (i >= Document.LineCount) break;
				if (i < 0) continue;
				var lineLayout = _lineCache.GetOrCreate(i);
				if (lineLayout is null) return;
				var syntaxLine = Document.Syntax?.GetOrCreate(i);
				for (int j = 0; j < lineLayout.VisualLines.Count; j++)
				{
					double x, y = 0;
					var visualLine = lineLayout.VisualLines[j];
					var text = lineLayout.VisualText.AsSpan(
					  visualLine.VisualOffset,
					  visualLine.VisualStringLength);

					FormattedText ft;
					if (lineLayout.VisualLineRenderCache[j] is RenderedVisualLine cached && ReferenceEquals(cached.Syntax, syntaxLine))
					{
						ft = cached.Text;
					}
					//This reallocates the formatted text even if only the syntax changed. Rare case but probably could be better.
					else
					{
						ft = new FormattedText(
						  text.ToString(),
						  CultureInfo.InvariantCulture,
						  FlowDirection.LeftToRight,
						  _editorFontFace,
						  _fontSize,
						  _mainTextBrush);
						if (syntaxLine is not null)
							ApplySyntax(ft, syntaxLine, lineLayout, visualLine);
						lineLayout.VisualLineRenderCache[j] = new RenderedVisualLine(ft, syntaxLine);
					}

					decorations.Clear();
					foreach (var decorator in _textDecorators)
						decorator.Decorate(i, visualLine, syntaxLine, decorations);
					if (decorations.Count > 0)
					{
						ft = new FormattedText(
						  text.ToString(),
						  CultureInfo.InvariantCulture,
						  FlowDirection.LeftToRight,
						  _editorFontFace,
						  _fontSize,
						  _mainTextBrush);
						if (syntaxLine is not null)
							ApplySyntax(ft, syntaxLine, lineLayout, visualLine);
						ApplyDecorations(ft, decorations, lineLayout, visualLine);
					}

					var expectedPixelWidth = _editorMetrics.CharAdvance * visualLine.VisualStringLength;
					var actualPixelWidth = ft.WidthIncludingTrailingWhitespace;

					if (text.Contains('\n'))
					{
						expectedPixelWidth -= _editorMetrics.CharAdvance; //linebreaks are not measured by avalonia
					}
					Point point = VisualToUI(
					  new VisualCoordinate(
						0,
						currentVisualLine));
					y = point.Y - visibleTextBounds.pixelOffset;
					x = point.X - DocumentView.ScrollXOffset;
					const double epsilon = 0.01;
					if (Math.Abs(expectedPixelWidth - actualPixelWidth) < epsilon)
					{
						point = point.WithY(y);
						point = point.WithX(x);
						context.DrawText(ft, point);
					}
					//Draw grapheme by grapheme and size to fit monospace
					else
					{
						var charBrushes = new IBrush[visualLine.LogicalLength];
						Array.Fill(charBrushes, _mainTextBrush);
						if (syntaxLine is not null && _themeManager is not null)
						{
							foreach (var span in syntaxLine.SpansWithin(visualLine.LogicalOffset, visualLine.LogicalLength))
							{
								if (!_themeManager.TryGetSyntaxPaint(span.Capture, out var paint) || SyntaxForeground(paint) is not { } brush) continue;
								for (int c = span.Start; c < span.End; c++)
									charBrushes[c] = brush;
							}
						}
						foreach (var decoration in decorations)
						{
							if (SyntaxForeground(decoration.Paint) is not { } brush) continue;
							for (int c = decoration.Start; c < decoration.End; c++)
								charBrushes[c] = brush;
						}
						var graphemeBoundaries = lineLayout.GraphemeBoundaries;
						var visualLineOffset = visualLine.LogicalOffset;
						var startIndex = lineLayout.GraphemeBoundaryIndexOf(visualLineOffset);
						var end = visualLine.LogicalOffset + visualLine.LogicalLength;
						int visualCol = 0;
						Point basePoint = VisualToUI(new VisualCoordinate(0, currentVisualLine));
						double baseY = basePoint.Y - visibleTextBounds.pixelOffset;
						double baseX = basePoint.X - DocumentView.ScrollXOffset;

						for (int k = startIndex; k < graphemeBoundaries.Count - 1; k++)
						{
							var offset = graphemeBoundaries[k];
							if (offset >= end) break;
							var next = graphemeBoundaries[k + 1];
							var grapheme = lineLayout.LogicalText.AsSpan(offset, next - offset);

							int relCharIndex = offset - visualLine.LogicalOffset;
							var glyphBrush = (relCharIndex >= 0 && relCharIndex < charBrushes.Length)
								? charBrushes[relCharIndex]
								: _mainTextBrush;

							var ftglyph = new FormattedText(
								grapheme.ToString(),
								CultureInfo.InvariantCulture,
								FlowDirection.LeftToRight,
								_editorFontFace,
								_fontSize,
								glyphBrush);

							var glyphPoint = new Point(
								baseX + visualCol * _editorMetrics.CharAdvance,
								baseY);
							context.DrawText(ftglyph, glyphPoint);
							visualCol += lineLayout.GraphemeWidth(grapheme, visualCol);
						}
					}
					currentVisualLine++;
					//true check whether we should draw this line
					if (y + _editorMetrics.LineHeight < EditorArea.Top) continue; //is bottom in viewport?
					if (y > EditorArea.Bottom) break;
				}
			}
		}
	}



	private void ApplySyntax(FormattedText ft, SyntaxLine syntaxLine, LineLayout lineLayout, VisualLine visualLine)
	{
		if (_themeManager is null) return;
		var map = LogicalToVisualMap(lineLayout, visualLine);
		if (map.IsEmpty) return;

		foreach (var span in syntaxLine.SpansWithin(visualLine.LogicalOffset, visualLine.LogicalLength))
			if (_themeManager.TryGetSyntaxPaint(span.Capture, out var paint))
				ApplyPaint(ft, paint, span.Start, span.End, map);
	}

	private void ApplyDecorations(FormattedText ft, List<LineDecoration> decorations, LineLayout lineLayout, VisualLine visualLine)
	{
		var map = LogicalToVisualMap(lineLayout, visualLine);
		if (map.IsEmpty) return;

		foreach (var decoration in decorations)
			ApplyPaint(ft, decoration.Paint, decoration.Start, decoration.End, map);
	}

	//Returns a span of logical positions in a visual line after expanding tabs to spaces
	private static ReadOnlySpan<int> LogicalToVisualMap(LineLayout lineLayout, VisualLine visualLine) =>
		CollectionsMarshal.AsSpan((List<int>)lineLayout.LogicalOffsetToVisualOffsetArena)
			.Slice(visualLine.ArenaStartIndex, visualLine.ArenaLength);

	private void ApplyPaint(FormattedText ft, SyntaxPaint paint, int start, int end, ReadOnlySpan<int> map)
	{
		var visualStart = map[Math.Min(start, map.Length - 1)];
		var visualEnd = map[Math.Min(end, map.Length - 1)];
		var length = visualEnd - visualStart;
		if (length <= 0) return;
		if (SyntaxForeground(paint) is { } foreground) ft.SetForegroundBrush(foreground, visualStart, length);
		if (paint.Weight != FontWeight.Normal) ft.SetFontWeight(paint.Weight, visualStart, length);
		if (paint.Style != FontStyle.Normal) ft.SetFontStyle(paint.Style, visualStart, length);
		if (paint.Decorations is not null) ft.SetTextDecorations(paint.Decorations, visualStart, length);
	}

	private IBrush? SyntaxForeground(SyntaxPaint paint) =>
		paint.Dim ? (paint.Foreground ?? _mainTextBrush).WithOpacity(DimOpacity) : paint.Foreground;

	private Rect? GetCursorRect(Sekani.EditorCore.Range cursor)
	{
		if (!_caretVisible) return null;

		var coord = Document.GetCoordinate(cursor.Head);
		(int firstLogicalLine, int lastLogicalLine, double pixelOffset) = ComputeVisibleText();
		if (coord.Line < firstLogicalLine || coord.Line > lastLogicalLine)
			return null;
		int visualLine = 0;
		for (int i = firstLogicalLine; i < coord.Line; i++)
		{
			var lineLayout = _lineCache.GetOrCreate(i);
			if (lineLayout is null) return null;
			visualLine += lineLayout.VisualLines.Count;
		}

		var caretLineLayout = _lineCache.GetOrCreate(coord.Line);
		if (caretLineLayout is null) return null;

		//force trail visual line when drawing a thick cursor
		var localVisualCoord = caretLineLayout.GetVisualCoordinate(coord, _useWideCursor);
		visualLine += localVisualCoord.VisualLine;

		var visualCol = localVisualCoord.VisualCol + PendingIndentColumns(cursor, localVisualCoord.VisualCol);
		var point = VisualToUI(new VisualCoordinate(visualCol, visualLine));
		point = point.WithY(point.Y - pixelOffset);
		point = point.WithX(point.X - DocumentView.ScrollXOffset);

		var advanceWidth = caretLineLayout.CellSize(localVisualCoord) * _editorMetrics.CharAdvance;
		var rect = GetCaretRectGeometry(point, advanceWidth);
		return rect;
	}

	private int PendingIndentColumns(Sekani.EditorCore.Range cursor, int startColumn)
	{
		if (Document.GetPendingIndent(cursor) is not { } indent) return 0;
		int tabSize = Math.Max(1, _editorMetrics.TabSize);
		int column = startColumn;
		foreach (var c in indent)
			column += c == '\t' ? tabSize - column % tabSize : 1;
		return column - startColumn;
	}

	private Rect GetCaretRectGeometry(Point point, double advanceWidth)
	{
		var caretHeight = _cursorStyle == CursorStyle.Underline ? _editorMetrics.LineHeight * 0.1 : _editorMetrics.LineHeight;
		var caretWidth = _useWideCursor ? advanceWidth : _defaultCaretWidth;
		if (_cursorStyle == CursorStyle.Underline)
		{
			var y = point.Y + (0.9 * _editorMetrics.LineHeight);
			point = point.WithY(y);
		}
		return new Rect(point, new Size(caretWidth, caretHeight));
	}

	private void DrawCursor(DrawingContext context)
	{
		using var clip = context.PushClip(EditorArea);
		var primary = Document.Selections.PrimaryIndex;
		for (int i = 0; i < Document.Selections.Count; i++)
		{
			var caretRect = GetCursorRect(Document.Selections[i]);
			if (caretRect is null) continue;
			context.FillRectangle(i == primary ? _primaryCursorBrush : _cursorBrush, caretRect.Value);
		}
	}

	private Point VisualToUI(VisualCoordinate visualCoord)
	{
		return new(visualCoord.VisualCol * _editorMetrics.CharAdvance + EditorArea.Left,
		  visualCoord.VisualLine * _editorMetrics.LineHeight
		);
	}

	protected override async void OnTextInput(TextInputEventArgs e)
	{
		base.OnTextInput(e);
		if (e.Text is null || !HasDocument) return;
		if (Mode == Mode.Normal || Mode == Mode.Visual)
		{
			await HandleNormalModeTextInput(e);
		}
		else if (Mode == Mode.Space)
		{
			HandleSpaceModeTextInput(e);
		}
		else if (Mode == Mode.Goto)
		{
			HandleGotoModeTextInput(e);
		}
		else if (Mode == Mode.Insert)
		{
			HandleInsertModeTextInput(e);
		}
	}

	private void HandleSpaceModeTextInput(TextInputEventArgs e)
	{
		if (e.Text is null) return;
		switch (e.Text)
		{
			case "b":
				_editorContext.HandleCommand(CommandNames.BufferPicker);
				break;
			case "f":
				_editorContext.HandleCommand(CommandNames.FilePicker);
				break;
			case "k":
				EnterNormalMode();
				_ = ShowHoverPopupAsync();
				break;
		}
	}

	private async Task GotoDefinitionAsync()
	{
		var document = Document;
		var path = document.FilePath;
		if (string.IsNullOrEmpty(path)) return;
		var origin = document.PrimaryCursorRange;
		var cursor = document.PrimaryCursorPosition;

		var locations = await _editorContext.LspManager.GotoDefinitionAsync(path, new() { Line = cursor.Line, Character = cursor.Col });
		if (!HasDocument || !ReferenceEquals(Document, document) || document.PrimaryCursorRange.Head != origin.Head || document.PrimaryCursorRange.Anchor != origin.Anchor) return;

		switch (locations.Count)
		{
			case 0:
				_editorContext.ToastManager.ShowSimpleToast("No definition found");
				break;
			case 1:
				var location = locations[0];
				if (_editorContext.DocumentManager.TryOpenLocation(location.Uri, location.Range))
					RevealCaretIfRequested();
				else
					_editorContext.ToastManager.ShowWarningToast("Cannot open location", location.Uri.ToString());
				break;
			default:
				_editorContext.BigInputPromptContext = new LocationPickerContext(locations, _editorContext);
				break;
		}
	}

	private async Task FindReferencesAsync()
	{
		var document = Document;
		var path = document.FilePath;
		if (string.IsNullOrEmpty(path)) return;
		var origin = document.PrimaryCursorRange;
		var cursor = document.PrimaryCursorPosition;

		var locations = await _editorContext.LspManager.FindReferencesAsync(path, new() { Line = cursor.Line, Character = cursor.Col });
		if (!HasDocument || !ReferenceEquals(Document, document) || document.PrimaryCursorRange.Head != origin.Head || document.PrimaryCursorRange.Anchor != origin.Anchor) return;

		if (locations.Count == 0)
			_editorContext.ToastManager.ShowSimpleToast("No references found");
		else
			_editorContext.BigInputPromptContext = new LocationPickerContext(locations, _editorContext);
	}

	private void RevealJump()
	{
		EnterNormalMode();
		ClearMotionCountBuffer();
		RevealCaretIfRequested();
	}

	private void RevealCaretIfRequested()
	{
		if (DocumentView is not { RevealCaret: true } view) return;
		view.RevealCaret = false;
		Dispatcher.UIThread.Post(() => EnsureCaretVisible(verticalScrollToCenterOfPage: true), DispatcherPriority.Loaded);
		_shouldDrawCaretFocusBubble = true;
		HoldCaretAndRedraw();
	}

	private void HandleGotoModeTextInput(TextInputEventArgs e)
	{
		if (e.Text is null) return;
		if (e.Text.Length == 1 && char.IsNumber(e.Text[0]))
		{
			UpdateMotionCountBuffer(e.Text[0]);
			return;
		}

		switch (e.Text)
		{
			case "g":
				_editorContext.DocumentManager.SaveJump();
				Document.GoToLine(MotionCount, _extendSelection);
				break;
			case "e":
				_editorContext.DocumentManager.SaveJump();
				Document.GoToLine(Document.LineCount + 1, _extendSelection);
				break;
			case "h":
				Document.PlaceCursorAtLineStart(_extendSelection);
				break;
			case "l":
				Document.PlaceCursorAtLineEnd(_extendSelection);
				break;
			case "d":
				_ = GotoDefinitionAsync();
				break;
			case "r":
				_ = FindReferencesAsync();
				break;
			default:
				return;
		}
		EnterNormalMode();
		HoldCaretAndRedraw();
		EnsureCaretVisible(verticalScrollToCenterOfPage: true);
	}

	private async Task HandleNormalModeTextInput(TextInputEventArgs e)
	{
		if (e.Text is null) return;
		if (e.Text.Length == 1 && char.IsNumber(e.Text[0]))
		{
			UpdateMotionCountBuffer(e.Text[0]);
			return;
		}
		switch (e.Text)
		{
			case "g":
				EnterGotoMode();
				break;
			case "i":
				Document.PlaceCursorBeforeSelection();
				EnterInsertMode();
				break;
			case "v":
				EnterVisualMode();
				break;
			case "I":
				Document.PlaceCursorAtLineStart(_extendSelection);
				EnterInsertMode();
				break;
			case "a":
				Document.PlaceCursorAfterSelection();
				EnterInsertMode();
				break;
			case "A":
				Document.PlaceCursorAtLineEnd(_extendSelection);
				EnterInsertMode();
				break;
			case "d":
				Document.DeleteSelection();
				break;
			case "c":
				Document.DeleteSelection(true);
				Document.HoldResetTransaction();
				EnterInsertMode();
				break;
			case "k":
				Document.CaretUp(MotionCount, _extendSelection);
				break;
			case "h":
				Document.CaretLeft(MotionCount, _extendSelection);
				break;
			case "l":
				Document.CaretRight(MotionCount, _extendSelection);
				break;
			case "j":
				Document.CaretDown(MotionCount, _extendSelection);
				break;
			case "o":
				Document.AddNewLineUnderSelection();
				Document.HoldResetTransaction();
				EnterInsertMode();
				break;
			case "O":
				Document.AddNewLineAboveSelection();
				Document.HoldResetTransaction();
				EnterInsertMode();
				break;
			case "w":
				Document.SelectToWordMotion(new(MotionKind.NextWordStart, MotionSubKind.Word), MotionCount, _extendSelection);
				break;
			case "e":
				Document.SelectToWordMotion(new(MotionKind.NextWordEnd, MotionSubKind.Word), MotionCount, _extendSelection);
				break;
			case "b":
				Document.SelectToWordMotion(new(MotionKind.CurrentWordStart, MotionSubKind.Word), MotionCount, _extendSelection);
				break;
			case "W":
				Document.SelectToWordMotion(new(MotionKind.NextWordStart, MotionSubKind.WORD), MotionCount, _extendSelection);
				break;
			case "E":
				Document.SelectToWordMotion(new(MotionKind.NextWordEnd, MotionSubKind.WORD), MotionCount, _extendSelection);
				break;
			case "B":
				Document.SelectToWordMotion(new(MotionKind.CurrentWordStart, MotionSubKind.WORD), MotionCount, _extendSelection);
				break;
			// case "p":
			// 	Document.PrintPieceTable();
			// 	break;
			case "%":
				Document.SelectAll();
				break;
			case "x":
				Document.SelectLine(MotionCount);
				break;
			case ":":
				{
					_editorContext.HandleCommand(CommandNames.CommandPalette);
					return;
				}
			case "u":
				Document.Undo(MotionCount);
				break;
			case "U":
				Document.Redo(MotionCount);
				break;
			case "y":
				e.Handled = true;
				try
				{
					await Document.YankSelection();
				}
				catch (Exception ex)
				{
					Console.WriteLine($"Failed to yank to clipboard: {ex.Message}");
				}
				HoldCaretAndRedraw();
				EnsureCaretVisible();
				ClearMotionCountBuffer();
				return;
			case "p":
			case "P":
				e.Handled = true;
				try
				{
					if (e.Text == "p")
						await Document.PasteAfterSelection(MotionCount);
					else
						await Document.PasteBeforeSelection(MotionCount);
				}
				catch (Exception ex)
				{
					Console.WriteLine($"Failed to paste from clipboard: {ex.Message}");
				}
				HoldCaretAndRedraw();
				EnsureCaretVisible();
				ClearMotionCountBuffer();
				return;
			case "/":
				Find(SmallInputPromptSearchType.Buffer);
				break;
			case "n":
				NextSearchHit();
				break;
			case "N":
				PrevSearchHit();
				break;
			case "C":
				Document.DuplicateRanges(MotionCount);
				break;
			case ",":
				CollapseCursors();
				break;
			case "s":
				Find(SmallInputPromptSearchType.Selection);
				break;
			default:
				return;
		}
		e.Handled = true;
		HoldCaretAndRedraw();
		EnsureCaretVisible();
		if (Mode != Mode.Goto)
			ClearMotionCountBuffer();
	}


	private void CollapseCursors() => Document.CollapseCursors();

	private void NavigateSearchHit(int direction)
	{
		if (DocumentView is null || DocumentView.SearchHits.Count == 0) return;

		DocumentView.SearchHintActiveIndex =
			(DocumentView.SearchHintActiveIndex + direction + DocumentView.SearchHits.Count)
			% DocumentView.SearchHits.Count;

		var hit = DocumentView.SearchHits[DocumentView.SearchHintActiveIndex];

		Document.SetAnchorAndHead(
			hit.Offset,
			hit.Offset + hit.Length - 1);

		EnsureCaretVisible(verticalScrollToCenterOfPage: true);
		Redraw();
	}

	private void NextSearchHit() => NavigateSearchHit(1);

	private void PrevSearchHit() => NavigateSearchHit(-1);

	private void Find(SmallInputPromptSearchType type)
	{
		var searchContext = new SmallInputPromptSearchContext(Document.PrimaryCursorRange, type, Document.Selections);
		_editorContext.SmallInputPromptContext = searchContext;
		searchContext.SearchTermUpdated += SearchContextSearchTermUpdated;
	}


	private async void SearchContextSearchTermUpdated(object? sender, string? e)
	{
		var context = (SmallInputPromptSearchContext)_editorContext.SmallInputPromptContext!;
		if (string.IsNullOrEmpty(e)) return;
		if (context.Type == SmallInputPromptSearchType.Buffer)
		{
			var (Hits, TargetIndex) = await Document.FindInDocumentAsync(e, Document.PrimaryCursorRange.From);
			context.SearchHits = Hits;
			context.SearchHitOriginalIndex = TargetIndex;
		}
		else
		{
			var hits = await Document.FindInSelection(e, context.OriginalSelectionSet);
			context.SearchHits = hits;
			context.SearchHitOriginalIndex = 0;
		}
		EnsureCaretVisible(verticalScrollToCenterOfPage: true);
		Redraw();
	}

	private void EnterVisualMode()
	{
		Mode = Mode.Visual;
	}

	private void HandleInsertModeTextInput(TextInputEventArgs e)
	{
		if (e.Text is null) return;
		if (Document.IsCompletionPreviewActive) HideCompletionPopup();
		Document.TypeChars(e.Text);
		HoldCaretAndRedraw();
		EnsureCaretVisible();
	}
	private Rect GetHorizontalScrollbarRect()
	{
		var height = _scrollBarDimension;
		var editorHeight = Bounds.Height;

		var documentWidth = GetDocumentWidthInPixels();

		var thumbWidth = documentWidth <= EditorArea.Width ?
		  EditorArea.Width :
		  (EditorArea.Width / documentWidth) * EditorArea.Width;

		var maxScrollOffset = Math.Max(0, documentWidth - EditorArea.Width);
		var maxThumbX = EditorArea.Width - thumbWidth;

		var x = maxScrollOffset <= 0 ?
		  0 :
		  (DocumentView.ScrollXOffset / maxScrollOffset) * maxThumbX;

		var y = editorHeight - height;

		return new Rect(x + EditorArea.Left - _editorHorizontalMargin, y, thumbWidth + _editorHorizontalMargin, height);
	}

	private
	const double _minVerticalScrollbarHeight = 20;

	private Rect GetVerticalScrollbarRect()
	{
		var width = _scrollBarDimension;
		var documentHeight = GetDocumentHeightInPixels();

		var thumbHeight = documentHeight <= EditorArea.Height ?
		  EditorArea.Height :
		  Math.Max(
			_minVerticalScrollbarHeight,
			(EditorArea.Height / documentHeight) * EditorArea.Height);

		thumbHeight = Math.Min(thumbHeight, EditorArea.Height);
		var maxScrollOffset = Math.Max(0, documentHeight - EditorArea.Height);
		var maxThumbY = EditorArea.Height - thumbHeight;

		var y = maxScrollOffset <= 0 ?
		  0 :
		  (DocumentView.ScrollYOffset / maxScrollOffset) * maxThumbY;

		var x = EditorArea.Right + _editorHorizontalMargin;

		return new Rect(x, y, width, thumbHeight);
	}


	private void InitCompletionPopup()
	{
		_completionList = new ListBox
		{
			Focusable = false,
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0),
			SelectedIndex = -1,
			Padding = new Thickness(0, 4),
			MaxWidth = 560,
			MaxHeight = _maxVisibleCompletionRows * (_editorMetrics.LineHeight + 6) + 8,
			ItemContainerTheme = CreateCompletionItemTheme(),
			ItemTemplate = new FuncDataTemplate<CompletionItem>((item, _) => CreateCompletionRow(item)),
		};
		ScrollViewer.SetHorizontalScrollBarVisibility(_completionList, ScrollBarVisibility.Disabled);
		_completionList.SelectionChanged += (_, _) => UpdateCompletionDetails();

		_completionDetailText = new TextBlock
		{
			Opacity = MutedTextOpacity,
			FontSize = 14,
			TextWrapping = TextWrapping.Wrap,
		};
		_completionDocumentationText = new TextBlock
		{
			FontSize = 15,
			TextWrapping = TextWrapping.Wrap,
			TextTrimming = TextTrimming.CharacterEllipsis,
			MaxHeight = 160,
		};
		_completionDetails = new Border
		{
			BorderBrush = TooltipSeparator,
			BorderThickness = new Thickness(0, 1, 0, 0),
			Padding = new Thickness(12, 8, 12, 8),
			IsVisible = false,
			MaxWidth = 300,
			Child = new StackPanel { Children = { _completionDetailText, _completionDocumentationText } },
		};
		_completionDetailText.BindThemeBrush(TextBlock.ForegroundProperty, UiResources.Popup.Foreground);
		_completionDocumentationText.BindThemeBrush(TextBlock.ForegroundProperty, UiResources.Popup.Foreground);

		var completionBorder = new Border
		{
			BorderBrush = TooltipBorder,
			BorderThickness = new Thickness(2),
			CornerRadius = new CornerRadius(6),
			ClipToBounds = true,
			IsHitTestVisible = false,
			Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _completionList, _completionDetails } },
		};
		completionBorder.BindThemeBrush(Border.BackgroundProperty, UiResources.Popup.Background);

		_completionPopup = new Popup
		{
			PlacementTarget = this,
			Placement = PlacementMode.AnchorAndGravity,
			PlacementAnchor = PopupAnchor.BottomLeft,
			PlacementGravity = PopupGravity.BottomRight,
			PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipX
				| PopupPositionerConstraintAdjustment.FlipY
				| PopupPositionerConstraintAdjustment.SlideX
				| PopupPositionerConstraintAdjustment.SlideY,
			IsLightDismissEnabled = false,
			Child = completionBorder,
		};
		LogicalChildren.Add(_completionPopup);
	}

	private void RefreshCompletionItemTheme()
	{
		if (_completionList is not null)
			_completionList.ItemContainerTheme = CreateCompletionItemTheme();
	}

	private ControlTheme CreateCompletionItemTheme()
	{
		var theme = new ControlTheme(typeof(ListBoxItem))
		{
			Setters =
			{
				new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
				new Setter(TemplatedControl.ForegroundProperty, _popupForeground),
				new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent),
				new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(2, 0, 0, 0)),
				new Setter(TemplatedControl.PaddingProperty, new Thickness(10, 3, 12, 3)),
				new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<ListBoxItem>((item, scope) => new Border
				{
					[!Border.BackgroundProperty] = item[!TemplatedControl.BackgroundProperty],
					[!Border.BorderBrushProperty] = item[!TemplatedControl.BorderBrushProperty],
					[!Border.BorderThicknessProperty] = item[!TemplatedControl.BorderThicknessProperty],
					Child = new ContentPresenter
					{
						Name = "PART_ContentPresenter",
						[!ContentPresenter.PaddingProperty] = item[!TemplatedControl.PaddingProperty],
						[!ContentPresenter.ContentProperty] = item[!ContentControl.ContentProperty],
						[!ContentPresenter.ContentTemplateProperty] = item[!ContentControl.ContentTemplateProperty],
					}.RegisterInNameScope(scope),
				})),
			},
		};
		theme.Children.Add(new Style(x => x.Nesting().Class(":selected"))
		{
			Setters =
			{
				new Setter(TemplatedControl.BackgroundProperty, _menuSelectedBackground),
				new Setter(TemplatedControl.ForegroundProperty, _menuSelectedForeground),
				//new Setter(TemplatedControl.BorderBrushProperty, CompletionAccentBrush),
			},
		});
		return theme;
	}

	private Control CreateCompletionRow(CompletionItem? item)
	{
		if (item is null) return new TextBlock();
		var kind = new TextBlock
		{
			Text = CompletionKindIcon(item.Kind),
			FontFamily = BundledNerdFont,
			FontSize = _fontSize,
			Width = 28,
			TextAlignment = TextAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
		};
		if (CompletionKindBrush(item.Kind) is { } kindBrush)
			kind.Foreground = kindBrush;
		else
			kind.Opacity = MutedTextOpacity;

		var label = new TextBlock
		{
			Text = item.Label,
			FontFamily = _editorFontFace.FontFamily,
			FontSize = _fontSize,
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center,
		};
		var row = new DockPanel { LastChildFill = true };
		DockPanel.SetDock(kind, Dock.Left);
		row.Children.Add(kind);

		if (!string.IsNullOrEmpty(item.Detail))
		{
			var detail = new TextBlock
			{
				Text = item.Detail,
				Opacity = MutedTextOpacity,
				FontFamily = _editorFontFace.FontFamily,
				FontSize = 13,
				MaxWidth = 200,
				Margin = new Thickness(16, 0, 0, 0),
				TextTrimming = TextTrimming.CharacterEllipsis,
				VerticalAlignment = VerticalAlignment.Center,
			};
			DockPanel.SetDock(detail, Dock.Right);
			row.Children.Add(detail);
		}
		row.Children.Add(label);
		return row;
	}

	private static IBrush? CompletionKindBrush(CompletionItemKind? kind) => kind switch
	{
		CompletionItemKind.Method or CompletionItemKind.Function or CompletionItemKind.Constructor
			or CompletionItemKind.Event or CompletionItemKind.Operator => CompletionCallableBrush,
		CompletionItemKind.Field or CompletionItemKind.Variable or CompletionItemKind.Property
			or CompletionItemKind.Value => CompletionValueBrush,
		CompletionItemKind.Class or CompletionItemKind.Struct or CompletionItemKind.Interface or CompletionItemKind.Enum
			or CompletionItemKind.Module or CompletionItemKind.TypeParameter => CompletionTypeBrush,
		CompletionItemKind.Constant or CompletionItemKind.EnumMember => CompletionConstantBrush,
		_ => null,
	};

	private void UpdateCompletionDetails()
	{
		if (_completionList.SelectedItem is not CompletionItem item)
		{
			_completionDetails.IsVisible = false;
			return;
		}

		string? documentation = null;
		if (item.Documentation is { } doc)
		{
			documentation = doc switch
			{
				string text => text,
				MarkupContent markup => markup.Value,
				_ => null,
			};
		}

		bool hasDetail = !string.IsNullOrWhiteSpace(item.Detail);
		bool hasDocumentation = !string.IsNullOrWhiteSpace(documentation);
		_completionDetailText.FontFamily = _editorFontFace.FontFamily;
		_completionDetailText.Text = item.Detail;
		_completionDetailText.IsVisible = hasDetail;
		_completionDocumentationText.Text = documentation;
		_completionDocumentationText.IsVisible = hasDocumentation;
		_completionDocumentationText.Margin = hasDetail ? new Thickness(0, 4, 0, 0) : new Thickness(0);
		_completionDetails.IsVisible = hasDetail || hasDocumentation;
	}

	private static string CompletionKindIcon(CompletionItemKind? kind) => kind switch
	{
		CompletionItemKind.Text => "\uEA93",
		CompletionItemKind.Method => "\uEA8C",
		CompletionItemKind.Function => "\uEA8C",
		CompletionItemKind.Constructor => "\uEA8C",
		CompletionItemKind.Field => "\uEB5F",
		CompletionItemKind.Variable => "\uEA88",
		CompletionItemKind.Class => "\uEB5B",
		CompletionItemKind.Interface => "\uEB61",
		CompletionItemKind.Module => "\uEA8B",
		CompletionItemKind.Property => "\uEB65",
		CompletionItemKind.Unit => "\uEA96",
		CompletionItemKind.Value => "\uEA95",
		CompletionItemKind.Enum => "\uEA95",
		CompletionItemKind.Keyword => "\uEB62",
		CompletionItemKind.Snippet => "\uEB66",
		CompletionItemKind.Color => "\uEB5C",
		CompletionItemKind.File => "\uEB60",
		CompletionItemKind.Reference => "\uEB36",
		CompletionItemKind.Folder => "\uEA83",
		CompletionItemKind.EnumMember => "\uEB5E",
		CompletionItemKind.Constant => "\uEB5D",
		CompletionItemKind.Struct => "\uEA91",
		CompletionItemKind.Event => "\uEA86",
		CompletionItemKind.Operator => "\uEB64",
		CompletionItemKind.TypeParameter => "\uEA92",
		_ => "\uEA93",
	};

	private Rect? GetCharRect(Coordinate coord)
	{
		if (!HasDocument) return null;
		var layout = _lineCache.GetOrCreate(coord.Line);
		if (layout is null) return null;

		var visual = layout.GetVisualCoordinate(coord, _useWideCursor);
		int visualLine = _lineCache.VisualLinesPrefixSum(coord.Line) + visual.VisualLine;

		double x = EditorArea.Left + visual.VisualCol * _editorMetrics.CharAdvance - DocumentView!.ScrollXOffset;
		double y = visualLine * _editorMetrics.LineHeight - DocumentView.ScrollYOffset;
		var rect = new Rect(x, y, _editorMetrics.CharAdvance, _editorMetrics.LineHeight);
		return EditorArea.Intersects(rect) ? rect : null;
	}

	private void DocumentCompletionsChanged(object? sender, EventArgs e)
	{
		Dispatcher.UIThread.Post(() =>
		{
			if (!HasDocument || Document.IsCompletionPreviewActive) return;
			if (Document.Completions is null)
			{
				HideCompletionPopup();
				return;
			}
			_shownCompletion = Document.Completions;
			RefreshCompletionPopup();
		});
	}

	private void RefreshCompletionPopup()
	{
		if (HasDocument && Document.IsCompletionPreviewActive) return;
		var completion = _shownCompletion;
		if (!HasDocument || completion is null)
		{
			HideCompletionPopup();
			return;
		}

		var startCoord = Document.GetCompletionQueryStart(completion);
		var cursor = Document.PrimaryCursorPosition;
		if (cursor.Line != startCoord.Line || cursor.Col < startCoord.Col)
		{
			HideCompletionPopup();
			return;
		}

		var startOffset = Document.GetOffset(startCoord);
		var query = Document.GetBufferText(startOffset, Document.PrimaryCursorRange.Head - startOffset);
		if (query.Any(char.IsWhiteSpace))
		{
			HideCompletionPopup();
			return;
		}

		var filtered = FilterCompletions(query, completion.CompletionList);
		if (filtered.Count == 0 || GetCharRect(startCoord) is not { } anchor)
		{
			HideCompletionPopup();
			return;
		}

		_completionPopup.PlacementRect = anchor;
		_completionList.ItemsSource = filtered;
		_completionList.SelectedIndex = -1;
		_completionList.ScrollIntoView(0);
		UpdateCompletionDetails();
		_completionPopup.IsOpen = true;
	}

	private void HideCompletionPopup()
	{
		if (HasDocument && Document.IsCompletionPreviewActive)
		{
			Document.CommitCompletionPreview();
			HoldCaretAndRedraw();
		}
		_shownCompletion = null;
		if (_completionPopup is null) return;
		_completionPopup.IsOpen = false;
		_completionList.ItemsSource = null;
	}

	private static List<CompletionItem> FilterCompletions(string query, IReadOnlyList<CompletionItem> items)
	{
		if (string.IsNullOrEmpty(query))
			return [.. items];
		return items
			.Where(p => (p.FilterText ?? p.Label).Contains(query, StringComparison.OrdinalIgnoreCase))
			.ToList();
	}
}

public readonly record struct EditorMetrics(
  double CharAdvance,
  double LineHeight,
  int TabSize);

public readonly record struct VisibleTextBounds(int firstLogicalLine, int lastPossibleLogicalLine, double pixelOffset);
public sealed record RenderedVisualLine(FormattedText Text, SyntaxLine? Syntax);
internal sealed record LineDecoration(SyntaxPaint Paint, int Start, int End);

internal enum CursorStyle
{
	Bar,
	Block,
	Underline,
}

internal interface ITextDecorator
{
	void PrepareForFrame(SekaniDocument document, ThemeManager? themeManager, IBrush defaultForeground, int firstLine, int lastLine);

	//NOTE: Decorations do not stack, this is most consequential for dim which needs an existing brush to dim, it takes the syntax line and ignored decorations applied after that
	void Decorate(int line, VisualLine visualLine, SyntaxLine? syntaxLine, List<LineDecoration> output);
}

// TODO: Should support LSP decorators generally
// internal sealed class LSPUnnecessaryDecorator : ITextDecorator
// {
// 	private readonly List<LSPTextRange> _ranges = [];
// 	private ThemeManager? _themeManager;
// 	private IBrush _dimmedDefault = null!;

// 	public void PrepareForFrame(SekaniDocument document, ThemeManager? themeManager, IBrush defaultForeground, int firstLine, int lastLine)
// 	{
// 		_themeManager = themeManager;
// 		_dimmedDefault = defaultForeground.WithOpacity(EditorView.DimOpacity);
// 		_ranges.Clear();
// 		foreach (var diagnostic in document.Diagnostics)
// 		{
// 			if (diagnostic.Tags is not { } tags || !tags.Contains(DiagnosticTag.Unnecessary)) continue;
// 			if (diagnostic.Range.End.Line < firstLine || diagnostic.Range.Start.Line > lastLine) continue;
// 			_ranges.Add(diagnostic.Range);
// 		}
// 	}

// 	public void Decorate(int line, VisualLine visualLine, SyntaxLine? syntaxLine, List<LineDecoration> output)
// 	{
// 		var windowStart = visualLine.LogicalOffset;
// 		var windowEnd = windowStart + visualLine.LogicalLength;

// 		foreach (var range in _ranges)
// 		{
// 			if (line < range.Start.Line || line > range.End.Line) continue;
// 			var start = Math.Max(line == range.Start.Line ? range.Start.Character : 0, windowStart);
// 			var end = Math.Min(line == range.End.Line ? range.End.Character : windowEnd, windowEnd);
// 			if (end <= start) continue;
// 			start -= windowStart;
// 			end -= windowStart;

// 			output.Add(new LineDecoration(new SyntaxPaint(_dimmedDefault, FontWeight.Normal, FontStyle.Normal, null), start, end));
// 			if (syntaxLine is null || _themeManager is null) continue;

// 			foreach (var span in syntaxLine.SpansWithin(visualLine.LogicalOffset, visualLine.LogicalLength))
// 			{
// 				var s = Math.Max(span.Start, start);
// 				var e = Math.Min(span.End, end);
// 				if (e <= s || !_themeManager.TryGetSyntaxPaint(span.Capture, out var paint) || paint.Foreground is null) continue;
// 				output.Add(new LineDecoration(paint with { Foreground = paint.Foreground.WithOpacity(EditorView.DimOpacity), Dim = false }, s, e));
// 			}
// 		}
// 	}
// }

internal sealed class BlockCursorDecorator : ITextDecorator
{
	private readonly List<(int Line, int Col, bool Primary)> _cursors = [];

	public bool Active { get; set; }

	public IBrush Foreground { get; set; } = null!;

	public IBrush PrimaryForeground { get; set; } = null!;

	public void PrepareForFrame(SekaniDocument document, ThemeManager? themeManager, IBrush defaultForeground, int firstLine, int lastLine)
	{
		_cursors.Clear();
		if (!Active) return;
		var selections = document.Selections;
		for (int i = 0; i < selections.Count; i++)
		{
			var position = document.GetCoordinate(selections[i].Head);
			if (position.Line >= firstLine && position.Line <= lastLine)
				_cursors.Add((position.Line, position.Col, i == selections.PrimaryIndex));
		}
	}

	public void Decorate(int line, VisualLine visualLine, SyntaxLine? _, List<LineDecoration> output)
	{
		foreach (var cursor in _cursors)
		{
			if (cursor.Line != line) continue;
			var start = cursor.Col - visualLine.LogicalOffset;
			if (start < 0 || start >= visualLine.LogicalLength) continue;
			var foreground = cursor.Primary ? PrimaryForeground : Foreground;
			output.Add(new LineDecoration(new SyntaxPaint(foreground, FontWeight.Normal, FontStyle.Normal, null), start, start + 1));
		}
	}
}

internal sealed class SelectionDecorator : ITextDecorator
{
	private readonly List<(Coordinate Start, Coordinate End, bool Primary)> _ranges = [];

	public bool IncludeEmpty { get; set; }

	public IBrush? Foreground { get; set; }

	public IBrush? PrimaryForeground { get; set; }

	public void PrepareForFrame(SekaniDocument document, ThemeManager? themeManager, IBrush defaultForeground, int firstLine, int lastLine)
	{
		_ranges.Clear();
		var selections = document.Selections;
		for (int i = 0; i < selections.Count; i++)
		{
			var range = selections[i];
			var primary = i == selections.PrimaryIndex;
			if ((primary ? PrimaryForeground : Foreground) is null) continue;
			if (!IncludeEmpty && !range.HasActiveSelection) continue;

			var start = document.GetCoordinate(range.From);
			var end = document.GetCoordinate(range.GetTextSpan(document.GetPosAdvance).End);
			if (end.Line < firstLine || start.Line > lastLine) continue;
			_ranges.Add((start, end, primary));
		}
	}

	public void Decorate(int line, VisualLine visualLine, SyntaxLine? _, List<LineDecoration> output)
	{
		var windowStart = visualLine.LogicalOffset;
		var windowEnd = windowStart + visualLine.LogicalLength;

		foreach (var (rangeStart, rangeEnd, primary) in _ranges)
		{
			if (line < rangeStart.Line || line > rangeEnd.Line) continue;
			var start = Math.Max(line == rangeStart.Line ? rangeStart.Col : 0, windowStart);
			var end = Math.Min(line == rangeEnd.Line ? rangeEnd.Col : windowEnd, windowEnd);
			if (end <= start) continue;

			var foreground = primary ? PrimaryForeground : Foreground;
			output.Add(new LineDecoration(new SyntaxPaint(foreground, FontWeight.Normal, FontStyle.Normal, null), start - windowStart, end - windowStart));
		}
	}
}
