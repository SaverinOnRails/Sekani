using System.Collections.Frozen;
using System.Globalization;
using Tomlyn.Model;

namespace Sekani.EditorCore.Config;

internal static class ThemeResolver
{
	public static Theme Resolve(string name, ThemeConfig config)
	{
		var palette = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var (key, value) in config.Palette)
		{
			if (value is string hex && TryNormalizeHex(hex, out var normalized))
				palette[key] = normalized;
			else
				Console.WriteLine($"[theme] {name}: palette.{key} is not a valid hex color");
		}

		//Resolve syntax
		var syntax = new Dictionary<string, SyntaxStyle>(StringComparer.Ordinal);
		foreach (var (capture, value) in config.Syntax)
		{
			if (TryResolveSyntaxStyle(value, palette, out var style))
				syntax[capture] = style;
			else
				Console.WriteLine($"[theme] {name}: could not resolve syntax.\"{capture}\"");
		}

		//Resolve ui
		var ui = new Dictionary<string, UiStyle>(StringComparer.Ordinal);
		foreach (var (key, value) in config.Ui)
		{
			if (TryResolveUiStyle(value, palette, out var style))
				ui[key] = style;
			else
				Console.WriteLine($"[theme] {name}: could not resolve ui.\"{key}\"");
		}
		var type = config.Type.Trim().ToLowerInvariant() switch
		{
			"dark" or "Dark" => ThemeType.Dark,
			"light" or "Light" => ThemeType.Light,
			_ => ThemeType.Dark
		};
		return new Theme(name, type, syntax.ToFrozenDictionary(StringComparer.Ordinal), ui.ToFrozenDictionary(StringComparer.Ordinal));
	}


	private static bool TryResolveSyntaxStyle(object value, Dictionary<string, string> palette, out SyntaxStyle style)
	{
		style = default;

		if (value is string color)
		{
			if (!TryResolvecolor(color, palette, out var fg))
				return false;
			style = new SyntaxStyle(fg, TextModifiers.None);
			return true;
		}

		if (value is not TomlTable table)
			return false;

		string? foreground = null;
		if (table.TryGetValue("fg", out var rawFg) &&
			(rawFg is not string fgName || !TryResolvecolor(fgName, palette, out foreground)))
			return false;

		var modifiers = TextModifiers.None;
		if (table.TryGetValue("modifiers", out var rawModifiers) && rawModifiers is TomlArray array)
			foreach (var item in array)
				if (item is string modifier)
					modifiers |= ParseModifier(modifier);

		style = new SyntaxStyle(foreground, modifiers);
		return true;
	}

	private static bool TryResolveUiStyle(object value, Dictionary<string, string> palette, out UiStyle style)
	{
		style = default;
		if (value is string color)
		{
			if (!TryResolvecolor(color, palette, out var fallback))
				return false;
			style = new UiStyle(fallback);
			return true;
		}
		if (value is not TomlTable table)
			return false;

		string? foreground = null;
		if (table.TryGetValue("fg", out var rawFg) &&
			(rawFg is not string fgName || !TryResolvecolor(fgName, palette, out foreground)))
			return false;

		string? background = null;
		if (table.TryGetValue("bg", out var rawBg) &&
			(rawBg is not string bgName || !TryResolvecolor(bgName, palette, out background)))
			return false;

		style = new UiStyle(foreground, background);
		return true;
	}

	private static bool TryResolvecolor(string value, Dictionary<string, string> palette, out string? color)
	{
		if (value.StartsWith('#'))
		{
			var ok = TryNormalizeHex(value, out var hex);
			color = ok ? hex : null;
			return ok;
		}

		var found = palette.TryGetValue(value, out var resolved);
		color = resolved;
		return found;
	}

	private static bool TryNormalizeHex(string value, out string hex)
	{
		hex = value.ToUpperInvariant();
		return value.Length is 7 or 9 &&
			value[0] == '#' &&
			uint.TryParse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);
	}

	private static TextModifiers ParseModifier(string modifier) => modifier switch
	{
		"bold" => TextModifiers.Bold,
		"dim" => TextModifiers.Dim,
		"italic" => TextModifiers.Italic,
		"underlined" => TextModifiers.Underlined,
		"reversed" => TextModifiers.Reversed,
		"hidden" => TextModifiers.Hidden,
		"crossed_out" => TextModifiers.CrossedOut,
		_ => TextModifiers.None,
	};
}
