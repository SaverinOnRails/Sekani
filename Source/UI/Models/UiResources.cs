using Sekani.EditorCore.Config;

namespace SekaniUI.Models;

public sealed record UiResource(string Key, string ThemeKey, UiStyleLayer Layer);

public static class UiResources
{
	public static class Window
	{
		public static readonly UiResource Background = new("Sekani.Window.Background", "background", UiStyleLayer.Background);
		public static readonly UiResource Text = new("Sekani.Window.Text", "text", UiStyleLayer.Foreground);
	}

	public static class StatusLine
	{
		public static readonly UiResource Background = new("Sekani.StatusLine.Background", "statusline", UiStyleLayer.Background);
		public static readonly UiResource Foreground = new("Sekani.StatusLine.Foreground", "statusline", UiStyleLayer.Foreground);
		public static readonly UiResource NormalBackground = new("Sekani.StatusLine.Normal.Background", "statusline.normal", UiStyleLayer.Background);
		public static readonly UiResource NormalForeground = new("Sekani.StatusLine.Normal.Foreground", "statusline.normal", UiStyleLayer.Foreground);
		public static readonly UiResource InsertBackground = new("Sekani.StatusLine.Insert.Background", "statusline.insert", UiStyleLayer.Background);
		public static readonly UiResource InsertForeground = new("Sekani.StatusLine.Insert.Foreground", "statusline.insert", UiStyleLayer.Foreground);
		public static readonly UiResource SelectBackground = new("Sekani.StatusLine.Select.Background", "statusline.select", UiStyleLayer.Background);
		public static readonly UiResource SelectForeground = new("Sekani.StatusLine.Select.Foreground", "statusline.select", UiStyleLayer.Foreground);
	}

	public static class Popup
	{
		public static readonly UiResource Background = new("Sekani.Popup.Background", "popup", UiStyleLayer.Background);
		public static readonly UiResource Foreground = new("Sekani.Popup.Foreground", "popup", UiStyleLayer.Foreground);
	}

	public static readonly UiResource[] All =
	[
		Window.Background, Window.Text,
		StatusLine.Background, StatusLine.Foreground,
		StatusLine.NormalBackground, StatusLine.NormalForeground,
		StatusLine.InsertBackground, StatusLine.InsertForeground,
		StatusLine.SelectBackground, StatusLine.SelectForeground,
		Popup.Background, Popup.Foreground,
	];
}
