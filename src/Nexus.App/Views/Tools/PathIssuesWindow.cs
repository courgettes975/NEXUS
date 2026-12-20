// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nexus.Sync.Paths;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Finds paths that are too long and names Windows or the cloud refuse, and renames them.
	/// </summary>
	internal static class PathIssuesWindow
	{
		public static void Show(string folder)
			=> ToolWindow.Show("PathIssues|" + folder, $"{Strings.FixPathIssues.GetLocalizedResource()} - {SystemIO.Path.GetFileName(folder)}", window => Build(window, folder), 900, 620);

		private static string KindText(PathIssueKind kind)
			=> kind switch
			{
				PathIssueKind.PathTooLong => Strings.PathIssuePathTooLong.GetLocalizedResource(),
				PathIssueKind.NameTooLong => Strings.PathIssueNameTooLong.GetLocalizedResource(),
				PathIssueKind.ReservedName => Strings.PathIssueReservedName.GetLocalizedResource(),
				PathIssueKind.TrailingDotOrSpace => Strings.PathIssueTrailingDotOrSpace.GetLocalizedResource(),
				PathIssueKind.LeadingSpace => Strings.PathIssueLeadingSpace.GetLocalizedResource(),
				PathIssueKind.InvalidCharacter => Strings.PathIssueInvalidCharacter.GetLocalizedResource(),
				_ => Strings.PathIssueCloudUnsupported.GetLocalizedResource(),
			};

		private static UIElement Build(WindowEx window, string folder)
		{
			IReadOnlyList<PathIssue> issues = [];
			var cloud = new CheckBox { Content = Strings.PathIssueCheckCloud.GetLocalizedResource(), IsChecked = true };
			var status = ToolUi.Text(string.Empty);
			var progressRing = new ProgressRing { IsActive = false, Width = 20, Height = 20 };
			var list = ToolUi.List(ListViewSelectionMode.Multiple);
			Button fix = null!;

			async Task ScanAsync()
			{
				var checkCloud = cloud.IsChecked == true;
				progressRing.IsActive = true;
				fix.IsEnabled = false;
				try
				{
					issues = await Task.Run(() => PathIssueScanner.Scan(folder, checkCloud: checkCloud));
				}
				catch (Exception ex)
				{
					App.Logger.LogWarning(ex, "Path scan failed");
					issues = [];
					status.Text = ex.Message;
				}

				progressRing.IsActive = false;
				list.Items.Clear();
				foreach (var issue in issues)
				{
					var proposed = issue.ProposedName is null ? Strings.PathIssueNoFix.GetLocalizedResource() : Strings.PathIssueRenameTo.GetLocalizedFormatResource(issue.ProposedName);
					var line = ToolUi.Line(issue.IsFolder ? "\uE8B7" : "\uE8A5", SystemIO.Path.GetRelativePath(folder, issue.Path), $"{KindText(issue.Kind)}  -  {proposed}");
					line.Tag = issue;
					list.Items.Add(line);
				}

				list.SelectAll();
				status.Text = Strings.PathIssueCount.GetLocalizedFormatResource(issues.Count);
				fix.IsEnabled = issues.Any(i => i.ProposedName is not null);
			}

			async Task FixAsync()
			{
				var selected = list.SelectedItems.OfType<FrameworkElement>().Select(item => item.Tag).OfType<PathIssue>().Where(i => i.ProposedName is not null).ToList();
				if (selected.Count == 0 || !await ToolUi.ConfirmAsync(window.Content.XamlRoot, Strings.FixPathIssues.GetLocalizedResource(), Strings.PathIssueFixConfirm.GetLocalizedFormatResource(selected.Count), Strings.PathIssueFix.GetLocalizedResource()))
					return;

				var result = await Task.Run(() => PathIssueScanner.Fix(selected));
				await ScanAsync();
				status.Text = Strings.PathIssueFixed.GetLocalizedFormatResource(result.Renamed, result.Failures.Count);
				foreach (var (path, error) in result.Failures)
					list.Items.Add(ToolUi.Line("\uE783", path, error));
			}

			fix = ToolUi.Button(Strings.PathIssueFix.GetLocalizedResource(), "\uE70F", () => _ = FixAsync(), accent: true);
			fix.IsEnabled = false;
			_ = ScanAsync();
			return ToolUi.Layout(
			[
				ToolUi.Text(folder, secondary: true),
				ToolUi.Row(ToolUi.Button(Strings.PathIssueScan.GetLocalizedResource(), "\uE721", () => _ = ScanAsync()), fix, cloud, progressRing),
				status,
			], list);
		}
	}
}
