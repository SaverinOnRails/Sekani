using System.Collections.Generic;
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Sekani.EditorCore;

namespace SekaniUI.Controls;

internal sealed partial class ModeHintsControl : Border
{
	private sealed record Hint(string Key, string Description);

	private static readonly IBrush PanelBackground = new SolidColorBrush(Color.Parse("#131922"), 0.8);
	private static readonly IBrush PanelBorder = new SolidColorBrush(Colors.White, 0.12);
	private static readonly IBrush PrimaryText = Brush.Parse("#F3E6D5");
	private static readonly IBrush MutedText = new SolidColorBrush(Color.Parse("#F3E6D5"), 0.65);
	private static readonly IBrush KeyBackground = new SolidColorBrush(Colors.White, 0.08);
	private static readonly IBrush KeyBorder = new SolidColorBrush(Colors.White, 0.12);
	private static readonly FontFamily HintFont = new("Cascadia Code");
	private static readonly double FontSize = 17;

	//TODO: Single source of truth for these values
	private static readonly IReadOnlyDictionary<Mode, (string Title, IReadOnlyList<Hint> Hints)> ModeHints =
		new Dictionary<Mode, (string, IReadOnlyList<Hint>)>
		{
			[Mode.Goto] = ("GOTO", [
				new("g", "_determined_dynamically_"), //Determined dynamically, hint defined here does not matter
				new("e", "Last line"),
				new("h", "Line start"),
				new("l", "Line end"),
				new("d" , "Definition under cursor"),
				new("r" , "References under cursor")
			]),
			[Mode.Space] = ("SPACE", [
				new("b", "Open buffers"),
				new("f", "Open project files"),
			]),
		};

	[GeneratedStyledProperty]
	public partial Mode Mode { get; set; }

	[GeneratedStyledProperty]
	public partial string? MotionCountBuffer { get; set; }

	[GeneratedStyledProperty]
	public partial DocumentView? ActiveDocumentView{ get; set; }


	private readonly TextBlock _title;
	private readonly StackPanel _hintList;

	public ModeHintsControl()
	{
		Background = PanelBackground;
		BorderBrush = PanelBorder;
		BorderThickness = new Thickness(1);
		CornerRadius = new CornerRadius(6);
		Padding = new Thickness(12, 10);
		MinWidth = 220;
		IsVisible = false;

		_title = new TextBlock
		{
			Foreground = PrimaryText,
			FontFamily = HintFont,
			FontSize = FontSize,
			FontWeight = FontWeight.SemiBold,
			Margin = new Thickness(0, 0, 0, 8),
		};
		_hintList = new StackPanel { Spacing = 5 };
		Child = new StackPanel { Children = { _title, _hintList } };
	}

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
	{
		base.OnPropertyChanged(e);
		if (e.Property == ModeProperty || e.Property == MotionCountBufferProperty || e.Property == ActiveDocumentViewProperty)
			RefreshHints();
	}

	private string ClampBufferLineNumberFromMotionCount()
	{
		if (ActiveDocumentView is null) return "1";
		var doc = ActiveDocumentView.Document;
		var motionCount = int.TryParse(MotionCountBuffer, out var count) ? count : 1;
		var clampedLine = Math.Clamp(motionCount, 1, doc.LineCount);
		return $"{clampedLine}";
	}

	private void RefreshHints()
	{
		_hintList.Children.Clear();
		if (!ModeHints.TryGetValue(Mode, out var modeHints))
		{
			IsVisible = false;
			return;
		}

		_title.Text = modeHints.Title;
		foreach (var hint in modeHints.Hints)
		{
			var displayHint = Mode == Mode.Goto && hint.Key == "g"
				? new Hint("g", $"Line {ClampBufferLineNumberFromMotionCount()}")
				: hint;

			var key = new Border
			{
				Background = KeyBackground,
				BorderBrush = KeyBorder,
				BorderThickness = new Thickness(1),
				CornerRadius = new CornerRadius(3),
				Padding = new Thickness(5, 2),
				MinWidth = 28,
				Child = new TextBlock
				{
					Text = displayHint.Key,
					Foreground = PrimaryText,
					FontFamily = HintFont,
					FontSize = FontSize,
					HorizontalAlignment = HorizontalAlignment.Center,
				},
			};
			var description = new TextBlock
			{
				Text = displayHint.Description,
				Foreground = MutedText,
				FontFamily = HintFont,
				FontSize = FontSize,
				VerticalAlignment = VerticalAlignment.Center,
			};
			_hintList.Children.Add(new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Spacing = 20,
				Children = { key, description },
			});
		}
		IsVisible = true;
	}
}
