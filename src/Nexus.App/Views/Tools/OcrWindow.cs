// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Reads the text of an image or a scanned PDF and shows it, ready to copy.
	/// </summary>
	internal static class OcrWindow
	{
		public static Task ReadAsync(string file)
		{
			ToolWindow.Close("Ocr");
			ToolWindow.Show("Ocr", $"{Strings.ExtractTextOcr.GetLocalizedResource()} - {SystemIO.Path.GetFileName(file)}", window => Build(window, file), 720, 600);
			return Task.CompletedTask;
		}

		private static UIElement Build(WindowEx window, string file)
		{
			var status = ToolUi.Text(Strings.OcrReading.GetLocalizedResource());
			var ring = new ProgressRing { IsActive = true, Width = 20, Height = 20 };
			var text = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
			ScrollViewer.SetVerticalScrollBarVisibility(text, ScrollBarVisibility.Auto);
			var copy = ToolUi.Button(Strings.Copy.GetLocalizedResource(), "\uE8C8", () => ToolUi.CopyText(text.Text), accent: true);
			copy.IsEnabled = false;
			var cancellation = new CancellationTokenSource();
			window.Closed += (_, _) => cancellation.Cancel();

			async Task RunAsync()
			{
				try
				{
					if (!OcrService.IsAvailable)
					{
						status.Text = Strings.OcrUnavailable.GetLocalizedResource();
						return;
					}

					text.Text = await OcrService.ReadAsync(file, cancellation.Token);
					status.Text = string.IsNullOrWhiteSpace(text.Text) ? Strings.OcrNoText.GetLocalizedResource() : Strings.OcrDone.GetLocalizedResource();
					copy.IsEnabled = text.Text.Length > 0;
				}
				catch (OperationCanceledException)
				{
				}
				catch (Exception ex)
				{
					App.Logger.LogWarning(ex, "OCR failed");
					status.Text = ex.Message;
				}
				finally
				{
					ring.IsActive = false;
				}
			}

			_ = RunAsync();
			return ToolUi.Layout([ToolUi.Row(ring, status), copy], text);
		}
	}
}
