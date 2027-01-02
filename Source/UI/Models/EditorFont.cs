using System;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using Sekani.EditorCore;
using Sekani.EditorCore.Config;

namespace SekaniUI.Models;

public sealed record EditorFont(Typeface Typeface, double Size, double CharAdvance, double LineHeight)
{
	public static readonly FontFamily Bundled = new("avares://SekaniUI/Assets/Fonts#JetBrainsMono Nerd Font");

	public static EditorFont Resolve(UiConfig config, IToastManager? toasts = null)
	{
		var size = Math.Clamp(config.FontSize, 6, 72);
		var typeface = ApplyStyle(ResolveFamily(config, size, toasts), config, toasts);
		var text = Measure("#", typeface, size);
		return new(typeface, size, (float)text.WidthIncludingTrailingWhitespace, text.Height * 1.15);
	}

	private static FontFamily ResolveFamily(UiConfig config, double size, IToastManager? toasts)
	{
		if (string.IsNullOrWhiteSpace(config.FontFamily)) return Bundled;

		var name = config.FontFamily.Trim();
		if (!FontManager.Current.SystemFonts.Any(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)))
		{
			toasts?.ShowWarningToast("Font not found", $"Font '{name}' can not be found, falling back to default font.");
			return Bundled;
		}

		var typeface = new Typeface(name);
		if (IsMonospaced(typeface, size)) return typeface.FontFamily;

		toasts?.ShowWarningToast("Unsupported font", $"Font '{name}' is not monospaced or could not be loaded, falling back to default font.");
		return Bundled;
	}

	private static Typeface ApplyStyle(FontFamily family, UiConfig config, IToastManager? toasts)
	{
		var style = FontStyle.Normal;
		var weight = FontWeight.Normal;
		foreach (var option in config.FontStyle)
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
					toasts?.ShowWarningToast("Invalid font style", $"'{option}' is not a valid font-style. Ignoring option.");
					break;
			}
		}
		return new Typeface(family, style, weight);
	}

	private static bool IsMonospaced(Typeface typeface, double size)
	{
		try
		{
			double narrow = Measure("i", typeface, size).Width;

			return Math.Abs(narrow - Measure("W", typeface, size).Width) < 0.01
				&& Math.Abs(narrow - Measure(".", typeface, size).Width) < 0.01;
		}
		catch
		{
			return false;
		}
	}

	private static FormattedText Measure(string text, Typeface typeface, double size) =>
		new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, Brushes.White);
}
