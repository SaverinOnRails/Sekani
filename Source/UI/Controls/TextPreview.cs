using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Sekani.EditorCore;
using Sekani.Integrations.LanguageServer;
using SekaniUI.Models;

namespace SekaniUI.Controls;

public sealed class TextPreview : Control
{
	private const int TabSize = 4;
	private readonly ThemeManager? _theme;
	private readonly EditorFont _font;
	private LineLayout?[] _layouts = [];
	private FormattedText?[]?[] _rows = [];
	private int _maxVisualCols;
	private IBrush _foreground = Brushes.White;
	private IBrush _focusLineBrush = Brushes.Transparent;
	private IBrush _focusRangeBrush = Brushes.Transparent;

	public TextPreviewContent? Content
	{
		get;
		set
		{
			field = value;
			var lineCount = value?.Lines.Count ?? 0;
			_layouts = new LineLayout?[lineCount];
			_rows = new FormattedText?[]?[lineCount];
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
		SetWrapWidth(availableSize.Width);

		var widest = 0;
		double height = 0;
		for (int i = 0; i < content.Lines.Count && height < availableSize.Height; i++)
		{
			var visualLines = LayoutOf(i).VisualLines;
			height += visualLines.Count * _font.LineHeight;
			foreach (var visualLine in visualLines)
				widest = Math.Max(widest, visualLine.CellCount);
		}

		var width = double.IsInfinity(availableSize.Width)
			? Math.Ceiling(widest * _font.CharAdvance)
			: availableSize.Width;
		return new Size(width, Math.Min(height, availableSize.Height));
	}

	public override void Render(DrawingContext context)
	{
		if (Content is not { } content) return;
		SetWrapWidth(Bounds.Width);

		var (line, row) = FindTop(content);
		double y = 0;
		for (; line < content.Lines.Count && y < Bounds.Height; line++, row = 0)
		{
			var layout = LayoutOf(line);
			var rows = _rows[line] ??= new FormattedText?[layout.VisualLines.Count];
			for (; row < rows.Length && y < Bounds.Height; row++, y += _font.LineHeight)
			{
				var visualLine = layout.VisualLines[row];
				var text = rows[row] ??= SyntaxText.Create(layout, visualLine, content.Lines[line].Syntax, _theme, _font, _foreground);
				var origin = new Point(0, y);
				if (content.Focus is not null)
					DrawFocus(context, content.Focus, content.FirstLine + line, layout, visualLine, text, origin);
				context.DrawText(text, origin);
			}
		}
	}

	private void SetWrapWidth(double width)
	{
		var columns = double.IsInfinity(width) ? int.MaxValue : Math.Max(1, (int)(width / _font.CharAdvance));
		if (columns == _maxVisualCols) return;
		_maxVisualCols = columns;
		Array.Clear(_layouts);
		Array.Clear(_rows);
	}

	private LineLayout LayoutOf(int line) =>
		_layouts[line] ??= new LineLayout(Content!.Lines[line].Text, TabSize, wrap: true, _maxVisualCols);

	private (int Line, int Row) FindTop(TextPreviewContent content)
	{
		if (content.Focus is not { } focus) return (0, 0);

		var line = Math.Clamp(focus.Start.Line - content.FirstLine, 0, content.Lines.Count - 1);
		var rowsAbove = (int)(Bounds.Height / _font.LineHeight / 2);
		var row = RowOf(LayoutOf(line), focus.Start.Character) - rowsAbove;
		while (row < 0 && line > 0)
			row += LayoutOf(--line).VisualLines.Count;
		return (line, Math.Max(0, row));
	}

	private static int RowOf(LineLayout layout, int column)
	{
		var row = layout.VisualLines.Count - 1;
		while (row > 0 && layout.VisualLines[row].LogicalOffset > column) row--;
		return row;
	}

	private void DrawFocus(DrawingContext context, LSPTextRange focus, int line, LineLayout layout, VisualLine visualLine, FormattedText text, Point origin)
	{
		if (line < focus.Start.Line || line > focus.End.Line) return;
		context.FillRectangle(_focusLineBrush, new Rect(origin, new Size(Bounds.Width, _font.LineHeight)));

		// A definition's range can cover its whole body, the line tint is enough there
		if (focus.Start.Line != focus.End.Line) return;
		var from = Math.Max(focus.Start.Character - visualLine.LogicalOffset, 0);
		var to = Math.Min(focus.End.Character - visualLine.LogicalOffset, visualLine.LogicalLength);
		if (to <= from) return;
		var (start, length) = SyntaxText.VisualSpan(from, to, SyntaxText.LogicalToVisualMap(layout, visualLine));
		if (length > 0 && text.BuildHighlightGeometry(origin, start, length) is { } geometry)
			context.DrawGeometry(_focusRangeBrush, null, geometry);
	}
}
