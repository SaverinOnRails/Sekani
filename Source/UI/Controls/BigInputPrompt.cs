using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Raffinert.FuzzySharp;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Sekani.EditorCore;
using System.Collections.Generic;
using Avalonia.Controls.Documents;
using SekaniUI.Models;

namespace SekaniUI.Controls;

public class BigInputPrompt : FocusablePromptControl
{
	private ListBox? _fileList;
	private TextPreview? _preview;
	private PreviewLoader? _previewLoader;
	private CancellationTokenSource? _previewCts;
	private int _filterRequestVersion;
	private IBrush _menuForeground = null!;
	private IBrush _menuSelectedBackground = null!;
	private IBrush _menuSelectedForeground = null!;

	public BigInputPrompt()
	{
		HorizontalAlignment = HorizontalAlignment.Stretch;
		VerticalAlignment = VerticalAlignment.Stretch;
		this.OnThemeBrush(UiResources.Menu.Foreground, brush => _menuForeground = brush);
		this.OnThemeBrush(UiResources.Menu.SelectedBackground, brush => _menuSelectedBackground = brush);
		this.OnThemeBrush(UiResources.Menu.SelectedForeground, brush => _menuSelectedForeground = brush);

		AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
	}

	private BigInputPromptListContext? _listContext => Context.BigInputPromptContext as BigInputPromptListContext;

	public Control MainContainer()
	{
		var hasPreview = _listContext is { } listContext &&
			listContext.HasPreview;

		//Left and right are just empty spaces
		var wrapperGrid = new Grid() { ColumnDefinitions = new(hasPreview ? "10*,80*,10*" : "25*,50*,25*") };
		var mainGrid = new Grid() { Height = 700, RowDefinitions = new("70, *") };
		mainGrid.BindThemeBrush(Grid.BackgroundProperty, UiResources.Menu.Background);
		mainGrid.BindThemeBrush(TextElement.ForegroundProperty, UiResources.Menu.Foreground);
		// mainGrid.BackdropEffect = new BlurEffect() { Radius = 30 };
		Grid.SetColumn(mainGrid, 1);
		wrapperGrid.Children.Add(mainGrid);

		Grid.SetRow(_textBox!, 0);
		mainGrid.Children.Add(_textBox!);

		_fileList = new ListBox
		{
			ItemsSource = _listContext?.Entries,
			Margin = new Thickness(15, 0, 15, 15),
			Background = Brushes.Transparent,
			VerticalAlignment = VerticalAlignment.Stretch,
			Focusable = false,
			ItemTemplate = new FuncDataTemplate<BigInputPromptListEntry>((entry, _) => new TextBlock
			{
				Text = entry.Label,
				Padding = new Thickness(8, 6),
				VerticalAlignment = VerticalAlignment.Center,
				TextTrimming = TextTrimming.LeadingCharacterEllipsis,
			})
		};

		ScrollViewer.SetHorizontalScrollBarVisibility(_fileList, ScrollBarVisibility.Disabled);
		_fileList.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
		{
			Setters = {
				new Setter(FocusableProperty, false),
			}
		});
		_fileList.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
		{
			Setters = { new Setter(ListBoxItem.ForegroundProperty, _menuForeground) }
		});
		_fileList.Styles.Add(new Style(x => x.OfType<ListBoxItem>().Class(":selected"))
		{
			Setters = { new Setter(ListBoxItem.ForegroundProperty, _menuSelectedForeground) }
		});
		_fileList.Styles.Add(new Style(x => x.OfType<ListBoxItem>().Class(":selected").Template().OfType<Border>().Name("SelectionBackground"))
		{
			Setters = { new Setter(Border.BackgroundProperty, _menuSelectedBackground) }
		});
		_fileList.Styles.Add(new Style(x => x.OfType<ListBoxItem>().Class(":selected").Template().OfType<Border>().Name("SelectionBackground"))
		{
			Setters = { new Setter(Border.OpacityProperty, 1d) }
		});
		_fileList.Styles.Add(new Style(x => x.OfType<ListBoxItem>().Class(":selected").Template().OfType<PathIcon>().Name("CheckSelected"))
		{
			Setters = { new Setter(PathIcon.ForegroundProperty, _menuSelectedForeground) }
		});
		if (_listContext?.Entries.Count > 0)
			_fileList.SelectedIndex = 0;

		Grid.SetRow(_fileList, 1);
		mainGrid.Children.Add(_fileList);

		if (hasPreview) AddPreview(mainGrid, _fileList);

		return wrapperGrid;
	}

	private void AddPreview(Grid mainGrid, ListBox fileList)
	{
		mainGrid.ColumnDefinitions = new("2*,3*");
		_previewLoader = new PreviewLoader(Context.DocumentManager, Context.ConfigManager);
		_preview = new TextPreview(Context.ThemeManager as ThemeManager, EditorFont.Resolve(Context.ConfigManager.Ui))
		{
			Margin = new Thickness(0, 0, 15, 15),
		};

		//PreviewBorder
		Border previewBorder = new() { Padding = new(15), BorderThickness = new(1), Margin = new(5) };
		previewBorder.Child = _preview;
		previewBorder.BindThemeBrush(Border.BorderBrushProperty, UiResources.Editor.FocusBubble, 0.5);
		previewBorder.BindThemeBrush(Border.BackgroundProperty, UiResources.Window.Background);
		Grid.SetRow(_preview, 0);
		Grid.SetRowSpan(previewBorder, 2);
		Grid.SetColumn(previewBorder, 1);
		mainGrid.Children.Add(previewBorder);

		fileList.SelectionChanged += (_, _) => _ = UpdatePreviewAsync();
		_ = UpdatePreviewAsync();
	}

	private async Task UpdatePreviewAsync()
	{
		_previewCts?.Cancel();
		if (_fileList is not { } fileList || _preview is not { } preview || _previewLoader is not { } loader) return;

		if (fileList.SelectedItem is not BigInputPromptListEntry entry)
		{
			// Filtering clears the selection before reselecting, keep the old preview to avoid a flash
			if (fileList.ItemCount == 0) preview.Content = null;
			return;
		}
		if (_listContext?.PreviewFor(entry.ItemIndex) is not { } target)
		{
			preview.Content = null;
			return;
		}

		var cts = _previewCts = new CancellationTokenSource();
		try
		{
			var content = await loader.LoadAsync(target, cts.Token);
			if (!cts.IsCancellationRequested) preview.Content = content;
		}
		catch (OperationCanceledException) { }
	}

	private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
	{
		switch (e.Key)
		{
			case Key.Down:
				MoveSelection(1);
				e.Handled = true;
				break;
			case Key.Up:
				MoveSelection(-1);
				e.Handled = true;
				break;
			case Key.Enter:
				CommitSelection();
				e.Handled = true;
				break;
		}
	}

	private void MoveSelection(int delta)
	{
		if (_fileList is null || _fileList.ItemCount == 0) return;
		int count = _fileList.ItemCount;
		int index = _fileList.SelectedIndex < 0 ? 0 : (_fileList.SelectedIndex + delta + count) % count;
		_fileList.SelectedIndex = index;
		_fileList.ScrollIntoView(index);
	}

	private void CommitSelection()
	{
		if (_fileList?.SelectedItem is BigInputPromptListEntry selected && _listContext is { } listContext)
		{
			listContext.Commit(selected.ItemIndex);
		}
		CloseControl(this);
	}

	private void Build()
	{
		Content = MainContainer();
	}

	protected override void CloseControl(object? sender)
	{
		base.CloseControl(Context.BigInputPromptContext);
		Context.BigInputPromptContext = null;
	}

	protected override void OnActivated()
	{
		_textBox = new();
		_textBox.Margin = new(15);
		_textBox.TextChanged += TextBoxTextChanged;
		Build();
	}

	private async void TextBoxTextChanged(object? sender, TextChangedEventArgs e)
	{
		var source = (TextBox)e.Source!;
		await FilterListAsync(source.Text ?? string.Empty);
	}

	//TODO: CancellationToken style dismissal to kill previous search
	private async Task FilterListAsync(string? query)
	{
		var fileList = _fileList;
		var listContext = _listContext;
		if (fileList is null || listContext is null)
			return;

		var requestVersion = ++_filterRequestVersion;
		var entries = listContext.Entries;
		var filtered = string.IsNullOrWhiteSpace(query)
			? entries
			: entries
				.Where(entry => entry.Label.Contains(query, StringComparison.OrdinalIgnoreCase))
				.ToList();
		if (requestVersion != _filterRequestVersion ||
			!ReferenceEquals(_fileList, fileList) ||
			!ReferenceEquals(_listContext, listContext))
			return;

		fileList.ItemsSource = filtered;
		fileList.SelectedIndex = filtered.Count > 0 ? 0 : -1;

		if (fileList.SelectedIndex >= 0)
		{
			fileList.ScrollIntoView(fileList.SelectedIndex);
		}
	}
	protected override void OnDeactivated()
	{
		_filterRequestVersion++;
		_previewCts?.Cancel();
		_previewCts = null;
		_previewLoader?.Dispose();
		_previewLoader = null;
		_preview = null;
		_fileList = null;
	}
}
