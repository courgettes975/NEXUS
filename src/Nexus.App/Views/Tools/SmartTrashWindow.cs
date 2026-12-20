// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nexus.Automation.Trash;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Recycle bin window: search, filter by date, restore, purge and automatic purge settings.
	/// </summary>
	internal static class SmartTrashWindow
	{
		private const int MaxShown = 1000;

		public static void Show()
			=> ToolWindow.Show("SmartTrash", Strings.SmartTrash.GetLocalizedResource(), Build, 900, 640);

		private static UIElement Build(WindowEx window)
		{
			List<TrashEntry> all = [];
			var search = new TextBox { PlaceholderText = Strings.SmartTrashSearch.GetLocalizedResource(), Width = 280 };
			var from = new CalendarDatePicker { PlaceholderText = Strings.SmartTrashFrom.GetLocalizedResource() };
			var to = new CalendarDatePicker { PlaceholderText = Strings.SmartTrashTo.GetLocalizedResource() };
			var summary = ToolUi.Text(string.Empty, secondary: true);
			var list = ToolUi.List(ListViewSelectionMode.Multiple);

			void Show()
			{
				var end = to.Date?.Date.AddDays(1);
				var shown = TrashPlanner.Filter(all, search.Text, from.Date?.Date, end).Take(MaxShown).ToList();
				list.Items.Clear();
				foreach (var entry in shown)
				{
					var line = ToolUi.Line(entry.IsFolder ? "\uE8B7" : "\uE8A5", entry.Name, $"{entry.DeletedAt.LocalDateTime:g}  -  {entry.Size.ToSizeString()}  -  {entry.OriginalPath}");
					line.Tag = entry;
					list.Items.Add(line);
				}

				summary.Text = Strings.SmartTrashCount.GetLocalizedFormatResource(shown.Count, shown.Sum(e => e.Size).ToSizeString());
			}

			async Task LoadAsync()
			{
				try
				{
					all = await SmartTrashService.ListAsync();
				}
				catch (Exception ex)
				{
					App.Logger.LogWarning(ex, "Could not list the recycle bin");
					all = [];
				}

				Show();
			}

			List<TrashEntry> Selected()
				=> list.SelectedItems.OfType<FrameworkElement>().Select(item => item.Tag).OfType<TrashEntry>().ToList();

			async Task RestoreAsync()
			{
				var selected = Selected();
				if (selected.Count == 0)
					return;

				var count = await SmartTrashService.RestoreAsync(selected);
				summary.Text = Strings.SmartTrashDone.GetLocalizedFormatResource(count);
				await LoadAsync();
			}

			async Task PurgeAsync()
			{
				var selected = Selected();
				if (selected.Count == 0 || !await ToolUi.ConfirmAsync(window.Content.XamlRoot, Strings.SmartTrash.GetLocalizedResource(), Strings.SmartTrashPurgeConfirm.GetLocalizedFormatResource(selected.Count), Strings.Delete.GetLocalizedResource()))
					return;

				await SmartTrashService.PurgeAsync(selected);
				await LoadAsync();
			}

			search.TextChanged += (_, _) => Show();
			from.DateChanged += (_, _) => Show();
			to.DateChanged += (_, _) => Show();

			// Automatic purge settings.
			var settings = Ioc.Default.GetRequiredService<IGeneralSettingsService>();
			var maxAge = new NumberBox { Header = Strings.SmartTrashMaxAge.GetLocalizedResource(), Minimum = 0, Maximum = 3650, Value = settings.SmartTrashMaxAgeDays, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
			var maxSize = new NumberBox { Header = Strings.SmartTrashMaxSize.GetLocalizedResource(), Minimum = 0, Maximum = 10000, Value = settings.SmartTrashMaxSizeGB, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
			maxAge.ValueChanged += (_, e) => settings.SmartTrashMaxAgeDays = double.IsNaN(e.NewValue) ? 0 : (int)e.NewValue;
			maxSize.ValueChanged += (_, e) => settings.SmartTrashMaxSizeGB = double.IsNaN(e.NewValue) ? 0 : (int)e.NewValue;
			var purgeNow = ToolUi.Button(Strings.SmartTrashPurgeNow.GetLocalizedResource(), "\uE74D", async () =>
			{
				var count = await SmartTrashService.AutoPurgeAsync();
				summary.Text = Strings.SmartTrashDone.GetLocalizedFormatResource(count);
				await LoadAsync();
			});
			purgeNow.VerticalAlignment = VerticalAlignment.Bottom;

			var layout = ToolUi.Layout(
			[
				ToolUi.Row(search, from, to, ToolUi.Button(Strings.Refresh.GetLocalizedResource(), "\uE72C", () => _ = LoadAsync())),
				ToolUi.Row(
					ToolUi.Button(Strings.SmartTrashRestoreSelected.GetLocalizedResource(), "\uE777", () => _ = RestoreAsync(), accent: true),
					ToolUi.Button(Strings.SmartTrashPurgeSelected.GetLocalizedResource(), "\uE74D", () => _ = PurgeAsync()),
					summary),
				new Expander
				{
					Header = Strings.SmartTrashAutoPurge.GetLocalizedResource(),
					HorizontalAlignment = HorizontalAlignment.Stretch,
					HorizontalContentAlignment = HorizontalAlignment.Left,
					Content = ToolUi.Row(maxAge, maxSize, purgeNow),
				},
			], list);

			_ = LoadAsync();
			return layout;
		}
	}
}
