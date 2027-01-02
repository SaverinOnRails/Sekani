using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Sekani.EditorCore;
using Sekani.Integrations.LanguageServer;
using SekaniUI.Models;

namespace SekaniUI.Controls;

public sealed class TextPreview : Control
{
	private readonly ThemeManager? _theme;
	private readonly EditorFont _font;
	private FormattedText?[] _rows = [];
	private IBrush _foreground = Brushes.White;
	private IBrush _focusLineBrush = Brushes.Transparent;
	private IBrush _focusRangeBrush = Brushes.Transparent;

	public TextPreviewContent? Content
	{
		get;
		set
		{
			field = value;
			_rows = new FormattedText?[value?.Lines.Count ?? 0];
			InvalidateMeasure();
			InvalidateVisual();
		}
	}

	public TextPreview(ThemeManager? theme, EditorFont font)
	{
		_theme = theme;
		_font = font;
		ClipToBounds = true;
		this.OnThemeBrush(UiResources.Window.Text, brush => { _foreground = brush; Array.Clear(_rows); });
		this.OnThemeBrush(UiResources.Editor.CursorLinePrimary, brush => _focusLineBrush = brush);
		this.OnThemeBrush(UiResources.Editor.Selection, brush => _focusRangeBrush = brush);
	}

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		if (_theme is not null) _theme.ThemeChanged += OnThemeChanged;
	}

	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnDetachedFromVisualTree(e);
		if (_theme is not null) _theme.ThemeChanged -= OnThemeChanged;
	}

	private void OnThemeChanged()
	{
		Array.Clear(_rows);
		InvalidateVisual();
	}

	protected override Size MeasureOverride(Size availableSize)
	{
		if (Content is not { } content) return default;
		var columns = content.Lines.Max(line => line.Layout.VisualLines[0].CellCount);
		return new Size(
			Math.Min(columns * _font.CharAdvance, availableSize.Width),
			Math.Min(content.Lines.Count * _font.LineHeight, availableSize.Height));
	}

	public override void Render(DrawingContext context)
	{
		if (Content is not { } content) return;

		var rowCount = (int)Math.Ceiling(Bounds.Height / _font.LineHeight);
		var focusRow = content.Focus is { } focus ? focus.Start.Line - content.FirstLine : 0;
		var top = Math.Max(0, focusRow - rowCount / 2);
		var end = Math.Min(top + rowCount, content.Lines.Count);

		for (int i = top; i < end; i++)
		{
			var line = content.Lines[i];
			var visualLine = line.Layout.VisualLines[0];
			var text = _rows[i] ??= SyntaxText.Create(line.Layout, visualLine, line.Syntax, _theme, _font, _foreground);
			var origin = new Point(0, (i - top) * _font.LineHeight);
			if (content.Focus is not null)
				DrawFocus(context, content.Focus, content.FirstLine + i, line.Layout, text, origin);
			context.DrawText(text, origin);
		}
	}

	private void DrawFocus(DrawingContext context, LSPTextRange focus, int line, LineLayout layout, FormattedText text, Point origin)
	{
		if (line < focus.Start.Line || line > focus.End.Line) return;
		context.FillRectangle(_focusLineBrush, new Rect(origin, new Size(Bounds.Width, _font.LineHeight)));

		// A definition's range can cover its whole body, the line tint is enough there
		if (focus.Start.Line != focus.End.Line) return;
		var map = SyntaxText.LogicalToVisualMap(layout, layout.VisualLines[0]);
		var (start, length) = SyntaxText.VisualSpan(focus.Start.Character, focus.End.Character, map);
		if (length > 0 && text.BuildHighlightGeometry(origin, start, length) is { } geometry)
			context.DrawGeometry(_focusRangeBrush, null, geometry);
	}
}
