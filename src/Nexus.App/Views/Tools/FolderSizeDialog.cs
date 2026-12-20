// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.UI.Xaml.Controls;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Calculates the size of folders, with their largest subfolders.
	/// </summary>
	internal static class FolderSizeDialog
	{
		private static readonly SystemIO.EnumerationOptions Options = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = SystemIO.FileAttributes.ReparsePoint };

		public static async Task ShowAsync(IReadOnlyList<string> folders)
		{
			var content = new StackPanel { Spacing = 6, MinWidth = 460 };
			var status = ToolUi.Text(Strings.FolderSizeCalculating.GetLocalizedResource());
			var ring = new ProgressRing { IsActive = true, Width = 20, Height = 20 };
			content.Children.Add(ToolUi.Row(ring, status));
			var list = new StackPanel { Spacing = 2 };
			content.Children.Add(new ScrollViewer { Content = list, MaxHeight = 320 });

			var dialog = new ContentDialog
			{
				Title = Strings.ShowFolderSize.GetLocalizedResource(),
				Content = content,
				CloseButtonText = Strings.Close.GetLocalizedResource(),
				XamlRoot = ToolUi.MainRoot,
			};

			using var cancellation = new CancellationTokenSource();
			dialog.Closed += (_, _) => cancellation.Cancel();
			var shown = dialog.TryShowAsync();

			try
			{
				var token = cancellation.Token;
				var result = await Task.Run(() =>
				{
					long total = 0, files = 0;
					var children = new List<(string Path, long Size)>();
					foreach (var folder in folders)
					{
						var root = new SystemIO.DirectoryInfo(folder);
						foreach (var file in root.EnumerateFiles("*", new SystemIO.EnumerationOptions { IgnoreInaccessible = true }))
						{
							total += file.Length;
							files++;
						}

						foreach (var child in root.EnumerateDirectories("*", new SystemIO.EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = SystemIO.FileAttributes.ReparsePoint }))
						{
							long size = 0;
							foreach (var file in child.EnumerateFiles("*", Options))
							{
								token.ThrowIfCancellationRequested();
								size += file.Length;
								files++;
							}

							total += size;
							children.Add((child.FullName, size));
						}
					}

					return (total, files, children.OrderByDescending(c => c.Size).Take(15).ToList());
				}, token);

				status.Text = Strings.FolderSizeResult.GetLocalizedFormatResource(result.total.ToSizeString(), result.files);
				foreach (var (path, size) in result.Item3)
				{
					var share = result.total > 0 ? size * 100.0 / result.total : 0;
					list.Children.Add(ToolUi.Line("\uE8B7", SystemIO.Path.GetFileName(path), $"{size.ToSizeString()}  -  {share:0.#} %"));
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex)
			{
				status.Text = ex.Message;
			}

			ring.IsActive = false;
			await shown;
		}
	}
}
