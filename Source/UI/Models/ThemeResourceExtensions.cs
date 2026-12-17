using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SekaniUI.Models;

internal static class ThemeResourceExtensions
{
	public static IDisposable OnThemeBrush(this Control control, UiResource resource, Action<IBrush> apply) =>
		control.GetResourceObservable(resource.Key).Subscribe(new BrushObserver(control, apply));

	public static IDisposable BindThemeBrush(this Control control, AvaloniaProperty property, UiResource resource) =>
		control.Bind(property, control.GetResourceObservable(resource.Key));

	private sealed class BrushObserver(Control control, Action<IBrush> apply) : IObserver<object?>
	{
		public void OnNext(object? value)
		{
			if (value is not IBrush brush) return;
			apply(brush);
			control.InvalidateVisual();
		}

		public void OnCompleted() { }

		public void OnError(Exception error) { }
	}
}
