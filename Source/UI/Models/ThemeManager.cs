using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Sekani.EditorCore;
using Sekani.EditorCore.Config;

namespace SekaniUI.Models;

public readonly record struct SyntaxPaint(
	IBrush? Foreground,
	FontWeight Weight,
	FontStyle Style,
	TextDecorationCollection? Decorations);

public sealed class ThemeManager : IThemeManager
{
	private const double DimOpacity = 0.6;

	private readonly Dictionary<(string Hex, bool Dim), IBrush> _syntaxBrushes = new();
	private readonly Dictionary<string, SyntaxPaint?> _syntaxPaints = new(StringComparer.Ordinal);

	private ResourceDictionary? _uiResources;

	public Theme? ActiveTheme { get; private set; }

	//We'll use this eventually
	public event Action? ThemeChanged;

	public void LoadTheme(Theme theme)
	{
		ActiveTheme = theme;
		_syntaxBrushes.Clear();
		_syntaxPaints.Clear();
		LoadUiThemeResources(theme);
		ThemeChanged?.Invoke();
	}

	private void LoadUiThemeResources(Theme theme)
	{
		var resources = new ResourceDictionary();
		foreach (var resource in UiResources.All)
		{
			if (theme.Ui.TryGetValue(resource.ThemeKey, out var style) && style.Resolve(resource.Layer) is { } hex)
				resources[resource.Key] = new ImmutableSolidColorBrush(Color.Parse(hex));
			else
				Console.WriteLine($"[theme] {theme.Name}: missing ui.\"{resource.ThemeKey}\" ({resource.Layer})");
		}

		var merged = Application.Current!.Resources.MergedDictionaries;
		if (_uiResources is not null)
			merged.Remove(_uiResources);
		merged.Add(resources);
		_uiResources = resources;
	}

	public bool TryGetSyntaxPaint(string capture, out SyntaxPaint paint)
	{
		if (!_syntaxPaints.TryGetValue(capture, out var cached))
		{
			cached = ActiveTheme is not null && ActiveTheme.TryGetSyntaxStyle(capture, out var style)
				? ToPaint(style)
				: null;
			_syntaxPaints[capture] = cached;
		}

		paint = cached.GetValueOrDefault();
		return cached.HasValue;
	}

	private SyntaxPaint ToPaint(SyntaxStyle style)
	{
		var foreground = style.Foreground is null
			? null
			: GetBrush(style.Foreground, style.Has(TextModifiers.Dim));

		TextDecorationCollection? decorations = null;
		if (style.Has(TextModifiers.Underlined) || style.Has(TextModifiers.CrossedOut))
		{
			decorations = [];
			if (style.Has(TextModifiers.Underlined))
				decorations.AddRange(TextDecorations.Underline);
			if (style.Has(TextModifiers.CrossedOut))
				decorations.AddRange(TextDecorations.Strikethrough);
		}

		return new SyntaxPaint(
			foreground,
			style.Has(TextModifiers.Bold) ? FontWeight.Bold : FontWeight.Normal,
			style.Has(TextModifiers.Italic) ? FontStyle.Italic : FontStyle.Normal,
			decorations);
	}

	private IBrush GetBrush(string hex, bool dim)
	{
		if (!_syntaxBrushes.TryGetValue((hex, dim), out var brush))
		{
			brush = new ImmutableSolidColorBrush(Color.Parse(hex), dim ? DimOpacity : 1);
			_syntaxBrushes[(hex, dim)] = brush;
		}
		return brush;
	}
}
