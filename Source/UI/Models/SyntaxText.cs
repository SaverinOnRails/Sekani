using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia.Media;
using Sekani.EditorCore;

namespace SekaniUI.Models;

internal static class SyntaxText
{
	internal const double DimOpacity = 0.6;

	public static FormattedText Create(
		LineLayout layout,
		VisualLine visualLine,
		SyntaxLine? syntax,
		ThemeManager? theme,
		EditorFont font,
		IBrush foreground)
	{
		var text = new FormattedText(
			layout.VisualText.Substring(visualLine.VisualOffset, visualLine.VisualStringLength),
			CultureInfo.InvariantCulture,
			FlowDirection.LeftToRight,
			font.Typeface,
			font.Size,
			foreground);
		if (syntax is null || theme is null) return text;

		var map = LogicalToVisualMap(layout, visualLine);
		if (map.IsEmpty) return text;

		foreach (var span in syntax.SpansWithin(visualLine.LogicalOffset, visualLine.LogicalLength))
			if (theme.TryGetSyntaxPaint(span.Capture, out var paint))
				ApplyPaint(text, paint, span.Start, span.End, map, foreground);
		return text;
	}

	//Returns a span of logical positions in a visual line after expanding tabs to spaces
	public static ReadOnlySpan<int> LogicalToVisualMap(LineLayout layout, VisualLine visualLine) =>
		CollectionsMarshal.AsSpan((List<int>)layout.LogicalOffsetToVisualOffsetArena)
			.Slice(visualLine.ArenaStartIndex, visualLine.ArenaLength);

	public static (int Start, int Length) VisualSpan(int start, int end, ReadOnlySpan<int> map)
	{
		var visualStart = map[Math.Min(start, map.Length - 1)];
		var visualEnd = map[Math.Min(end, map.Length - 1)];
		return (visualStart, visualEnd - visualStart);
	}

	public static void ApplyPaint(FormattedText text, SyntaxPaint paint, int start, int end, ReadOnlySpan<int> map, IBrush defaultForeground)
	{
		var (visualStart, length) = VisualSpan(start, end, map);
		if (length <= 0) return;
		if (Foreground(paint, defaultForeground) is { } foreground) text.SetForegroundBrush(foreground, visualStart, length);
		if (paint.Weight != FontWeight.Normal) text.SetFontWeight(paint.Weight, visualStart, length);
		if (paint.Style != FontStyle.Normal) text.SetFontStyle(paint.Style, visualStart, length);
		if (paint.Decorations is not null) text.SetTextDecorations(paint.Decorations, visualStart, length);
	}

	public static IBrush? Foreground(SyntaxPaint paint, IBrush defaultForeground) =>
		paint.Dim ? (paint.Foreground ?? defaultForeground).WithOpacity(DimOpacity) : paint.Foreground;
}
