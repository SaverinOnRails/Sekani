using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Sekani.EditorCore;
using Sekani.EditorCore.Config;
using Avalonia.Styling;

namespace SekaniUI.Models;

public readonly record struct SyntaxPaint(
	IBrush? Foreground,
	FontWeight Weight,
	FontStyle Style,
	TextDecorationCollection? Decorations,
	bool Dim = false
	);

public sealed class ThemeManager : IThemeManager
{

	private readonly Dictionary<string, IBrush> _syntaxBrushes = new(StringComparer.Ordinal);
	private readonly Dictionary<string, SyntaxPaint?> _syntaxPaints = new(StringComparer.Ordinal);

	private ResourceDictionary? _uiResources;

	public Theme? ActiveTheme { get; private set; }

	//We'll use this eventually
	public event Action? ThemeChanged;

	public void LoadTheme(Theme theme, Theme? defaultTheme)
	{
		ActiveTheme = theme;
		Application.Current!.RequestedThemeVariant = theme.Type == ThemeType.Light ? ThemeVariant.Light : ThemeVariant.Dark;
		_syntaxBrushes.Clear();
		_syntaxPaints.Clear();
		LoadUiThemeResources(theme, defaultTheme);
		ThemeChanged?.Invoke();
	}

	private void LoadUiThemeResources(Theme theme, Theme? defaultTheme)
	{
		var resources = new ResourceDictionary();
		foreach (var resource in UiResources.All)
		{
			var themeDefinesKey = theme.Ui.ContainsKey(resource.ThemeKey);
			var hex = ResolveUiThemeValue(theme, resource);
			if (hex is null && defaultTheme is not null && !(resource.Optional && themeDefinesKey))
				hex = ResolveUiThemeValue(defaultTheme, resource);

			if (hex is not null)
				resources[resource.Key] = new ImmutableSolidColorBrush(Color.Parse(hex));
			else if (!resource.Optional)
				Console.WriteLine($"[theme] {theme.Name}: missing ui.\"{resource.ThemeKey}\" ({resource.Layer})");
		}

		var merged = Application.Current!.Resources.MergedDictionaries;
		if (_uiResources is not null)
			merged.Remove(_uiResources);
		merged.Add(resources);
		_uiResources = resources;
	}

	private static string? ResolveUiThemeValue(Theme theme, UiResource resource) =>
		theme.Ui.TryGetValue(resource.ThemeKey, out var style) ? style.Resolve(resource.Layer) : null;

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
			: GetBrush(style.Foreground);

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
			decorations,
			style.Has(TextModifiers.Dim));
	}

	private IBrush GetBrush(string hex)
	{
		if (!_syntaxBrushes.TryGetValue(hex, out var brush))
		{
			brush = new ImmutableSolidColorBrush(Color.Parse(hex));
			_syntaxBrushes[hex] = brush;
		}
		return brush;
	}
}
