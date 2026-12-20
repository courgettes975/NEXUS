// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nexus.Security.Integrity;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Saves the checksums of a folder and compares the folder with them later.
	/// </summary>
	internal static class IntegrityWindow
	{
		public static void Show(string folder)
			=> ToolWindow.Show("Integrity|" + folder, $"{Strings.VerifyIntegrity.GetLocalizedResource()} - {SystemIO.Path.GetFileName(folder)}", window => Build(window, folder), 820, 600);

		private static UIElement Build(WindowEx window, string folder)
		{
			var status = ToolUi.Text(string.Empty);
			var progressBar = new ProgressBar { Visibility = Visibility.Collapsed };
			var list = ToolUi.List();
			CancellationTokenSource? cancellation = null;
			Button create = null!, verify = null!, stop = null!;

			void UpdateStatus()
			{
				var manifest = IntegrityChecker.LoadManifest(folder);
				status.Text = manifest is null
					? Strings.IntegrityNoManifest.GetLocalizedResource()
					: Strings.IntegrityManifestInfo.GetLocalizedFormatResource(manifest.Files.Count, manifest.CreatedUtc.ToLocalTime().ToString("g"));
				verify.IsEnabled = manifest is not null;
			}

			IProgress<IntegrityProgress> Progress()
				=> new Progress<IntegrityProgress>(p =>
				{
					progressBar.IsIndeterminate = p.FilesTotal == 0;
					progressBar.Maximum = Math.Max(1, p.FilesTotal);
					progressBar.Value = p.FilesDone;
					status.Text = $"{p.FilesDone} / {p.FilesTotal}  -  {p.CurrentPath}";
				});

			async Task RunAsync(Func<CancellationToken, Task> work)
			{
				cancellation = new CancellationTokenSource();
				create.IsEnabled = verify.IsEnabled = false;
				stop.Visibility = progressBar.Visibility = Visibility.Visible;
				list.Items.Clear();
				try
				{
					await work(cancellation.Token);
				}
				catch (OperationCanceledException)
				{
					UpdateStatus();
				}
				catch (Exception ex)
				{
					App.Logger.LogWarning(ex, "Integrity check failed");
					status.Text = ex.Message;
				}
				finally
				{
					cancellation.Dispose();
					cancellation = null;
					create.IsEnabled = true;
					stop.Visibility = progressBar.Visibility = Visibility.Collapsed;
				}
			}

			Task CreateAsync()
				=> RunAsync(async token =>
				{
					var failures = await IntegrityChecker.CreateAsync(folder, Progress(), token);
					UpdateStatus();
					foreach (var (path, error) in failures)
						list.Items.Add(ToolUi.Line("\uE783", path, error));
				});

			Task VerifyAsync()
				=> RunAsync(async token =>
				{
					var report = await IntegrityChecker.VerifyAsync(folder, Progress(), token);
					verify.IsEnabled = true;
					status.Text = report.IsIntact
						? Strings.IntegrityIntact.GetLocalizedFormatResource(report.Checked)
						: Strings.IntegrityDifferences.GetLocalizedFormatResource(report.Checked, report.Count(IntegrityStatus.Modified), report.Count(IntegrityStatus.Corrupted), report.Count(IntegrityStatus.Missing), report.Count(IntegrityStatus.Added));
					foreach (var difference in report.Differences.OrderBy(d => d.Status).ThenBy(d => d.Path, StringComparer.OrdinalIgnoreCase))
					{
						var (glyph, label) = difference.Status switch
						{
							IntegrityStatus.Corrupted => ("\uE7BA", Strings.IntegrityCorrupted.GetLocalizedResource()),
							IntegrityStatus.Modified => ("\uE70F", Strings.IntegrityModified.GetLocalizedResource()),
							IntegrityStatus.Missing => ("\uE711", Strings.IntegrityMissing.GetLocalizedResource()),
							_ => ("\uE710", Strings.IntegrityAdded.GetLocalizedResource()),
						};
						list.Items.Add(ToolUi.Line(glyph, difference.Path, label));
					}

					foreach (var (path, error) in report.Failures)
						list.Items.Add(ToolUi.Line("\uE783", path, error));
				});

			create = ToolUi.Button(Strings.IntegrityCreate.GetLocalizedResource(), "\uE74E", () => _ = CreateAsync());
			verify = ToolUi.Button(Strings.VerifyIntegrity.GetLocalizedResource(), "\uE9D5", () => _ = VerifyAsync(), accent: true);
			stop = ToolUi.Button(Strings.Cancel.GetLocalizedResource(), "\uE711", () => cancellation?.Cancel());
			stop.Visibility = Visibility.Collapsed;
			UpdateStatus();
			window.Closed += (_, _) => cancellation?.Cancel();

			return ToolUi.Layout(
			[
				ToolUi.Text(folder, secondary: true),
				ToolUi.Row(verify, create, stop),
				status,
				progressBar,
			], list);
		}
	}
}
