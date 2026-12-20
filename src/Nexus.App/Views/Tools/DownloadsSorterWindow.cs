// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nexus.Automation.Sorting;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Sorts a folder (the downloads by default) by type, date or source, after a preview.
	/// </summary>
	internal static class DownloadsSorterWindow
	{
		public static void Show(string folder)
			=> ToolWindow.Show("SortDownloads", Strings.SortDownloads.GetLocalizedResource(), window => Build(window, folder), 860, 620);

		private static UIElement Build(WindowEx window, string initialFolder)
		{
			var folder = initialFolder;
			IReadOnlyList<SortMove> plan = [];
			var folderText = ToolUi.Text(folder, secondary: true);
			var mode = new ComboBox { Header = Strings.SortDownloadsMode.GetLocalizedResource(), MinWidth = 220 };
			mode.Items.Add(Strings.SortByType.GetLocalizedResource());
			mode.Items.Add(Strings.SortByTypeThenMonth.GetLocalizedResource());
			mode.Items.Add(Strings.SortByMonth.GetLocalizedResource());
			mode.Items.Add(Strings.SortBySource.GetLocalizedResource());
			mode.SelectedIndex = 0;
			var olderThan = new NumberBox { Header = Strings.SortOlderThan.GetLocalizedResource(), Minimum = 0, Maximum = 3650, Value = 0, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
			var status = ToolUi.Text(string.Empty);
			var list = ToolUi.List();
			Button apply = null!;

			static string? SourceOf(string path)
			{
				try
				{
					var zone = path + ":Zone.Identifier";
					return SystemIO.File.Exists(zone) ? DownloadsSorter.HostOf(SystemIO.File.ReadAllText(zone)) : null;
				}
				catch (Exception)
				{
					return null;
				}
			}

			async Task PreviewAsync()
			{
				var options = new SortOptions { Mode = (SortMode)Math.Max(0, mode.SelectedIndex), OlderThanDays = double.IsNaN(olderThan.Value) ? 0 : (int)olderThan.Value };
				var current = folder;
				try
				{
					plan = await Task.Run(() => DownloadsSorter.Plan(current, options, DateTime.UtcNow, SourceOf));
				}
				catch (Exception ex)
				{
					App.Logger.LogWarning(ex, "Could not plan the sort");
					plan = [];
					status.Text = ex.Message;
				}

				list.Items.Clear();
				foreach (var group in plan.GroupBy(move => move.Group).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
				{
					list.Items.Add(ToolUi.Header($"{group.Key}  ({group.Count()})"));
					foreach (var move in group)
						list.Items.Add(ToolUi.Line("\uE8A5", SystemIO.Path.GetFileName(move.Source), SystemIO.Path.GetRelativePath(current, move.Target)));
				}

				status.Text = Strings.SortPreviewCount.GetLocalizedFormatResource(plan.Count);
				apply.IsEnabled = plan.Count > 0;
			}

			async Task ApplyAsync()
			{
				var moves = plan;
				apply.IsEnabled = false;
				var result = await Task.Run(() => DownloadsSorter.Apply(moves));
				plan = [];
				list.Items.Clear();
				foreach (var (path, error) in result.Failures)
					list.Items.Add(ToolUi.Line("\uE783", path, error));

				status.Text = Strings.SortDone.GetLocalizedFormatResource(result.Moved, result.Failures.Count);
			}

			var choose = ToolUi.Button(Strings.ChooseFolder.GetLocalizedResource(), "\uE8DA", () =>
			{
				if (ToolUi.PickFolder(window) is { } picked)
				{
					folder = picked;
					folderText.Text = picked;
					_ = PreviewAsync();
				}
			});
			var preview = ToolUi.Button(Strings.SortPreview.GetLocalizedResource(), "\uE7B3", () => _ = PreviewAsync());
			preview.VerticalAlignment = VerticalAlignment.Bottom;
			apply = ToolUi.Button(Strings.SortApply.GetLocalizedResource(), "\uE8CB", () => _ = ApplyAsync(), accent: true);
			apply.IsEnabled = false;
			apply.VerticalAlignment = VerticalAlignment.Bottom;
			mode.SelectionChanged += (_, _) => apply.IsEnabled = false;

			_ = PreviewAsync();
			return ToolUi.Layout(
			[
				ToolUi.Row(choose, folderText),
				ToolUi.Row(mode, olderThan, preview, apply),
				status,
			], list);
		}
	}
}
