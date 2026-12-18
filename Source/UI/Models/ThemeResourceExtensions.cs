using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace SekaniUI.Models;

internal static class ThemeResourceExtensions
{
	public static IDisposable OnThemeBrush(this Control control, UiResource resource, Action<IBrush> apply) =>
		control.GetResourceObservable(resource.Key).Subscribe(new BrushObserver(control, apply));

	public static IDisposable BindThemeBrush(this Control control, AvaloniaProperty property, UiResource resource, double opacity = 1) =>
		control.Bind(property, opacity >= 1
			? control.GetResourceObservable(resource.Key)
			: control.GetResourceObservable(resource.Key, value => value is IBrush brush ? brush.WithOpacity(opacity) : value));

	public static IBrush WithOpacity(this IBrush brush, double opacity) =>
		brush is ISolidColorBrush solid ? new ImmutableSolidColorBrush(solid.Color, solid.Opacity * opacity) : brush;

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
