// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Small builders shared by the tool windows, whose content is made in code.
	/// </summary>
	internal static class ToolUi
	{
		public static Button Button(string text, string? glyph, Action click, bool accent = false)
		{
			object content = text;
			if (glyph is not null)
			{
				var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
				panel.Children.Add(new FontIcon { Glyph = glyph, FontSize = 14 });
				panel.Children.Add(new TextBlock { Text = text });
				content = panel;
			}

			var button = new Button { Content = content };
			if (accent)
				button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];

			button.Click += (_, _) => click();
			return button;
		}

		public static StackPanel Row(params UIElement[] children)
		{
			var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
			foreach (var child in children)
				row.Children.Add(child);

			return row;
		}

		public static TextBlock Text(string text, bool secondary = false, bool wrap = true)
		{
			var block = new TextBlock { Text = text, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
			if (secondary)
				block.Opacity = 0.7;

			return block;
		}

		public static TextBlock Header(string text)
			=> new() { Text = text, Style = (Style)Application.Current.Resources["App.Theme.BodyStrongTextBlockStyle"] };

		/// <summary>Root layout: fixed top rows, then a stretched last element.</summary>
		public static Grid Layout(UIElement[] top, UIElement fill)
		{
			var grid = new Grid { Padding = new Thickness(16, 4, 16, 16), RowSpacing = 10 };
			for (var i = 0; i < top.Length; i++)
			{
				grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
				Grid.SetRow((FrameworkElement)top[i], i);
				grid.Children.Add(top[i]);
			}

			grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
			Grid.SetRow((FrameworkElement)fill, top.Length);
			grid.Children.Add(fill);
			return grid;
		}

		public static ListView List(ListViewSelectionMode mode = ListViewSelectionMode.None)
			=> new() { SelectionMode = mode, BorderThickness = new Thickness(1), BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"], CornerRadius = new CornerRadius(6) };

		/// <summary>One list line: a glyph, a title, a detail line and optional buttons on the right.</summary>
		public static Grid Line(string? glyph, string title, string? detail, params UIElement[] right)
		{
			var grid = new Grid { ColumnSpacing = 10, Padding = new Thickness(0, 4, 0, 4) };
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			if (glyph is not null)
				grid.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16, VerticalAlignment = VerticalAlignment.Center });

			var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
			texts.Children.Add(Text(title, wrap: false));
			if (!string.IsNullOrEmpty(detail))
				texts.Children.Add(Text(detail, secondary: true, wrap: false));

			Grid.SetColumn(texts, 1);
			grid.Children.Add(texts);
			var buttons = Row(right);
			Grid.SetColumn(buttons, 2);
			grid.Children.Add(buttons);
			return grid;
		}

		public static string? PickFolder(Window window)
		{
			var dialogs = Ioc.Default.GetRequiredService<ICommonDialogService>();
			return dialogs.Open_FileOpenDialog(ToolWindow.HandleOf(window), true, [], Environment.SpecialFolder.UserProfile, out var folder) && !string.IsNullOrEmpty(folder)
				? folder
				: null;
		}

		public static async Task<bool> ConfirmAsync(XamlRoot root, string title, string content, string primary)
		{
			var dialog = new ContentDialog
			{
				Title = title,
				Content = new TextBlock { Text = content, TextWrapping = TextWrapping.Wrap },
				PrimaryButtonText = primary,
				CloseButtonText = Strings.Cancel.GetLocalizedResource(),
				DefaultButton = ContentDialogButton.Close,
				XamlRoot = root,
			};
			return await dialog.TryShowAsync() == ContentDialogResult.Primary;
		}

		public static async Task MessageAsync(XamlRoot root, string title, UIElement content)
		{
			var dialog = new ContentDialog
			{
				Title = title,
				Content = content,
				CloseButtonText = Strings.Close.GetLocalizedResource(),
				XamlRoot = root,
			};
			await dialog.TryShowAsync();
		}

		/// <summary>Asks for a short text; null when cancelled or empty.</summary>
		public static async Task<string?> PromptAsync(XamlRoot root, string title, string placeholder, string primary, string initial = "")
		{
			var box = new TextBox { PlaceholderText = placeholder, Text = initial, MinWidth = 320 };
			var dialog = new ContentDialog
			{
				Title = title,
				Content = box,
				PrimaryButtonText = primary,
				CloseButtonText = Strings.Cancel.GetLocalizedResource(),
				DefaultButton = ContentDialogButton.Primary,
				XamlRoot = root,
			};
			return await dialog.TryShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text)
				? box.Text.Trim()
				: null;
		}

		public static void CopyText(string text)
		{
			SafetyExtensions.IgnoreExceptions(() =>
			{
				var data = new DataPackage();
				data.SetText(text);
				Clipboard.SetContent(data);
				Clipboard.Flush();
			});
		}

		public static XamlRoot MainRoot
			=> MainWindow.Instance.Content.XamlRoot;
	}
}
