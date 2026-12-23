using Sekani.EditorCore.Config;

namespace SekaniUI.Models;

public sealed record UiResource(string Key, string ThemeKey, UiStyleLayer Layer, bool Optional = false);

public static class UiResources
{
	public static class Window
	{
		public static readonly UiResource Background = new("Sekani.Window.Background", "background", UiStyleLayer.Background);
		public static readonly UiResource Text = new("Sekani.Window.Text", "text", UiStyleLayer.Foreground);
	}

	public static class Editor
	{
		public static readonly UiResource LineNumber = new("Sekani.Editor.LineNumber", "linenr", UiStyleLayer.Foreground);
		public static readonly UiResource LineNumberSelected = new("Sekani.Editor.LineNumber.Selected", "linenr.selected", UiStyleLayer.Foreground);
		public static readonly UiResource Selection = new("Sekani.Editor.Selection", "selection", UiStyleLayer.Background);
		public static readonly UiResource SelectionPrimary = new("Sekani.Editor.Selection.Primary", "selection.primary", UiStyleLayer.Background);
		public static readonly UiResource SelectionForeground = new("Sekani.Editor.Selection.Foreground", "selection", UiStyleLayer.Foreground, Optional: true);
		public static readonly UiResource SelectionPrimaryForeground = new("Sekani.Editor.Selection.Primary.Foreground", "selection.primary", UiStyleLayer.Foreground, Optional: true);
		public static readonly UiResource FocusBubble = new("Sekani.Editor.FocusBubble", "focusbubble", UiStyleLayer.Foreground);
		public static readonly UiResource ScrollBar = new("Sekani.Editor.ScrollBar", "scrollbar", UiStyleLayer.Foreground);
		public static readonly UiResource CursorLinePrimary = new("Sekani.Editor.CursorLine.Primary", "cursorline.primary", UiStyleLayer.Background);
		public static readonly UiResource CursorLineSecondary = new("Sekani.Editor.CursorLine.Secondary", "cursorline.secondary", UiStyleLayer.Background);
		public static readonly UiResource CursorBackground = new("Sekani.Editor.Cursor.Background", "cursor", UiStyleLayer.Background);
		public static readonly UiResource CursorForeground = new("Sekani.Editor.Cursor.Foreground", "cursor", UiStyleLayer.Foreground);
		public static readonly UiResource CursorPrimaryBackground = new("Sekani.Editor.Cursor.Primary.Background", "cursor.primary", UiStyleLayer.Background);
		public static readonly UiResource CursorPrimaryForeground = new("Sekani.Editor.Cursor.Primary.Foreground", "cursor.primary", UiStyleLayer.Foreground);
	}

	public static class StatusLine
	{
		public static readonly UiResource Background = new("Sekani.StatusLine.Background", "statusline", UiStyleLayer.Background);
		public static readonly UiResource Foreground = new("Sekani.StatusLine.Foreground", "statusline", UiStyleLayer.Foreground);
		public static readonly UiResource InactiveForeground = new("Sekani.StatusLine.Inactive.Foreground", "statusline.inactive", UiStyleLayer.Foreground);
		public static readonly UiResource NormalBackground = new("Sekani.StatusLine.Normal.Background", "statusline.normal", UiStyleLayer.Background);
		public static readonly UiResource NormalForeground = new("Sekani.StatusLine.Normal.Foreground", "statusline.normal", UiStyleLayer.Foreground);
		public static readonly UiResource InsertBackground = new("Sekani.StatusLine.Insert.Background", "statusline.insert", UiStyleLayer.Background);
		public static readonly UiResource InsertForeground = new("Sekani.StatusLine.Insert.Foreground", "statusline.insert", UiStyleLayer.Foreground);
		public static readonly UiResource SelectBackground = new("Sekani.StatusLine.Select.Background", "statusline.select", UiStyleLayer.Background);
		public static readonly UiResource SelectForeground = new("Sekani.StatusLine.Select.Foreground", "statusline.select", UiStyleLayer.Foreground);
	}

	public static class Diagnostics
	{
		public static readonly UiResource Hint = new("Sekani.Diagnostics.Hint", "hint", UiStyleLayer.Foreground);
		public static readonly UiResource Info = new("Sekani.Diagnostics.Info", "info", UiStyleLayer.Foreground);
		public static readonly UiResource Warning = new("Sekani.Diagnostics.Warning", "warning", UiStyleLayer.Foreground);
		public static readonly UiResource Error = new("Sekani.Diagnostics.Error", "error", UiStyleLayer.Foreground);
	}

	public static class Popup
	{
		public static readonly UiResource Background = new("Sekani.Popup.Background", "popup", UiStyleLayer.Background);
		public static readonly UiResource Foreground = new("Sekani.Popup.Foreground", "popup", UiStyleLayer.Foreground);
	}

	public static class Menu
	{
		public static readonly UiResource Background = new("Sekani.Menu.Background", "menu", UiStyleLayer.Background);
		public static readonly UiResource Foreground = new("Sekani.Menu.Foreground", "menu", UiStyleLayer.Foreground);
		public static readonly UiResource SelectedBackground = new("Sekani.Menu.Selected.Background", "menu.selected", UiStyleLayer.Background);
		public static readonly UiResource SelectedForeground = new("Sekani.Menu.Selected.Foreground", "menu.selected", UiStyleLayer.Foreground);
	}

	public static readonly UiResource[] All =
	[
		Window.Background, Window.Text,
		Editor.LineNumber, Editor.LineNumberSelected,
		Editor.Selection, Editor.SelectionPrimary,
		Editor.SelectionForeground, Editor.SelectionPrimaryForeground,
		Editor.FocusBubble, Editor.ScrollBar,
		Editor.CursorLinePrimary, Editor.CursorLineSecondary,
		Editor.CursorBackground, Editor.CursorForeground,
		Editor.CursorPrimaryBackground, Editor.CursorPrimaryForeground,
		StatusLine.Background, StatusLine.Foreground, StatusLine.InactiveForeground,
		StatusLine.NormalBackground, StatusLine.NormalForeground,
		StatusLine.InsertBackground, StatusLine.InsertForeground,
		StatusLine.SelectBackground, StatusLine.SelectForeground,
		Diagnostics.Hint, Diagnostics.Info, Diagnostics.Warning, Diagnostics.Error,
		Popup.Background, Popup.Foreground,
		Menu.Background, Menu.Foreground,
		Menu.SelectedBackground, Menu.SelectedForeground,
	];
}
