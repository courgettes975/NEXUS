// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Tools;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nexus.Automation.Watch;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Folder watches with their options, and the latest alerts.
	/// </summary>
	internal static class FolderWatchWindow
	{
		private const long MB = 1024L * 1024;

		public static void Show(string? folder)
		{
			// The window is rebuilt so that the folder given fills the form.
			ToolWindow.Close("FolderWatch");
			ToolWindow.Show("FolderWatch", Strings.WatchFolder.GetLocalizedResource(), window => Build(window, folder), 900, 700);
		}

		private static UIElement Build(WindowEx window, string? initialFolder)
		{
			var service = Ioc.Default.GetRequiredService<FolderWatchService>();
			var dispatcher = DispatcherQueue.GetForCurrentThread();
			var folder = initialFolder;
			var folderText = ToolUi.Text(folder ?? Strings.WatchNoFolder.GetLocalizedResource(), secondary: true);
			var subfolders = new CheckBox { Content = Strings.WatchSubfolders.GetLocalizedResource() };
			var patterns = new TextBox { Header = Strings.WatchPatterns.GetLocalizedResource(), PlaceholderText = "*.pdf; *.docx", Width = 220 };
			var onCreated = new CheckBox { Content = Strings.WatchCreated.GetLocalizedResource(), IsChecked = true };
			var onChanged = new CheckBox { Content = Strings.WatchChanged.GetLocalizedResource() };
			var onDeleted = new CheckBox { Content = Strings.WatchDeleted.GetLocalizedResource() };
			var growth = new NumberBox { Header = Strings.WatchGrowthMB.GetLocalizedResource(), Minimum = 0, Maximum = 1_000_000, Value = 0, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
			var maxSize = new NumberBox { Header = Strings.WatchMaxFolderGB.GetLocalizedResource(), Minimum = 0, Maximum = 100_000, Value = 0, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
			var watches = ToolUi.List();
			var alerts = ToolUi.List();

			void LoadWatches()
			{
				watches.Items.Clear();
				foreach (var watch in service.Watches)
				{
					var toggle = new ToggleSwitch { IsOn = watch.Enabled, OnContent = null, OffContent = null, MinWidth = 0 };
					toggle.Toggled += (_, _) => service.AddOrUpdate(watch with { Enabled = toggle.IsOn });
					var detail = string.Join("  -  ", new[]
					{
						watch.IncludeSubfolders ? Strings.WatchSubfolders.GetLocalizedResource() : null,
						watch.Patterns.Length > 0 ? watch.Patterns : null,
						watch.GrowthAlertBytes > 0 ? $"{Strings.WatchGrew.GetLocalizedResource()} > {watch.GrowthAlertBytes.ToSizeString()}" : null,
						watch.MaxFolderBytes > 0 ? $"max {watch.MaxFolderBytes.ToSizeString()}" : null,
					}.Where(s => s is not null));
					watches.Items.Add(ToolUi.Line("\uE7B3", watch.Folder, detail, toggle, ToolUi.Button(Strings.Delete.GetLocalizedResource(), "\uE74D", () =>
					{
						service.Remove(watch.Id);
						LoadWatches();
					})));
				}
			}

			void AddAlert(WatchAlert alert)
				=> alerts.Items.Insert(0, ToolUi.Line("\uE7E7", alert.Path, $"{alert.TimeUtc.ToLocalTime():T}  -  {FolderWatchService.DescribeChange(alert.Change)}{(alert.Size > 0 ? "  -  " + alert.Size.ToSizeString() : string.Empty)}"));

			void Add()
			{
				if (folder is null || !SystemIO.Directory.Exists(folder))
					return;

				service.AddOrUpdate(new FolderWatch
				{
					Folder = folder,
					IncludeSubfolders = subfolders.IsChecked == true,
					Patterns = patterns.Text.Trim(),
					OnCreated = onCreated.IsChecked == true,
					OnChanged = onChanged.IsChecked == true,
					OnDeleted = onDeleted.IsChecked == true,
					GrowthAlertBytes = double.IsNaN(growth.Value) ? 0 : (long)(growth.Value * MB),
					MaxFolderBytes = double.IsNaN(maxSize.Value) ? 0 : (long)(maxSize.Value * 1024 * MB),
				});
				LoadWatches();
			}

			void OnAlert(object? sender, WatchAlert alert)
				=> dispatcher.TryEnqueue(() => AddAlert(alert));

			service.AlertRaised += OnAlert;
			window.Closed += (_, _) => service.AlertRaised -= OnAlert;
			LoadWatches();
			foreach (var alert in service.Alerts.Reverse())
				AddAlert(alert);

			var form = new StackPanel { Spacing = 8 };
			form.Children.Add(ToolUi.Row(ToolUi.Button(Strings.ChooseFolder.GetLocalizedResource(), "\uE8DA", () =>
			{
				if (ToolUi.PickFolder(window) is { } picked)
				{
					folder = picked;
					folderText.Text = picked;
				}
			}), folderText));
			form.Children.Add(ToolUi.Row(onCreated, onChanged, onDeleted, subfolders));
			var add = ToolUi.Button(Strings.WatchAdd.GetLocalizedResource(), "\uE710", Add, accent: true);
			add.VerticalAlignment = VerticalAlignment.Bottom;
			form.Children.Add(ToolUi.Row(patterns, growth, maxSize, add));

			var bottom = new Grid { RowSpacing = 8 };
			bottom.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
			bottom.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
			bottom.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.5, GridUnitType.Star) });
			bottom.Children.Add(watches);
			var alertsHeader = ToolUi.Row(ToolUi.Header(Strings.WatchAlerts.GetLocalizedResource()), ToolUi.Button(Strings.WatchClearAlerts.GetLocalizedResource(), null, () =>
			{
				service.ClearAlerts();
				alerts.Items.Clear();
			}));
			Grid.SetRow(alertsHeader, 1);
			bottom.Children.Add(alertsHeader);
			Grid.SetRow(alerts, 2);
			bottom.Children.Add(alerts);

			return ToolUi.Layout([ToolUi.Text(Strings.WatchFolderDescription.GetLocalizedResource(), secondary: true), form], bottom);
		}
	}
}
