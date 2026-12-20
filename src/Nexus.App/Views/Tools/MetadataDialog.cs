// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using Nexus.Security.Metadata;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Shows the hidden information found in photos and documents and removes it, in place or in a copy.
	/// </summary>
	internal static class MetadataDialog
	{
		public static async Task ShowAsync(IReadOnlyList<string> files)
		{
			var found = await Task.Run(() => files.Select(file =>
			{
				try
				{
					return (File: file, Kinds: MetadataCleaner.Inspect(file));
				}
				catch (Exception)
				{
					return (File: file, Kinds: MetadataKind.None);
				}
			}).ToList());

			var list = new StackPanel { Spacing = 4 };
			foreach (var (file, kinds) in found.Take(12))
				list.Children.Add(ToolUi.Line("\uE8A5", SystemIO.Path.GetFileName(file), Describe(kinds)));

			if (found.Count > 12)
				list.Children.Add(ToolUi.Text($"+ {found.Count - 12}", secondary: true));

			var copy = new RadioButton { Content = Strings.MetadataInCopy.GetLocalizedResource(), IsChecked = true, GroupName = "MetadataMode" };
			var inPlace = new RadioButton { Content = Strings.MetadataInPlace.GetLocalizedResource(), GroupName = "MetadataMode" };
			var content = new StackPanel { Spacing = 10, MinWidth = 420 };
			content.Children.Add(new ScrollViewer { Content = list, MaxHeight = 280 });
			content.Children.Add(copy);
			content.Children.Add(inPlace);

			var dialog = new ContentDialog
			{
				Title = Strings.CleanMetadata.GetLocalizedResource(),
				Content = content,
				PrimaryButtonText = Strings.CleanMetadata.GetLocalizedResource(),
				CloseButtonText = Strings.Cancel.GetLocalizedResource(),
				DefaultButton = ContentDialogButton.Primary,
				XamlRoot = ToolUi.MainRoot,
			};
			if (await dialog.TryShowAsync() != ContentDialogResult.Primary)
				return;

			var keepOriginal = copy.IsChecked == true;
			var (done, failed) = await Task.Run(() =>
			{
				int ok = 0, errors = 0;
				foreach (var file in files)
				{
					try
					{
						if (keepOriginal)
						{
							MetadataCleaner.Clean(file, MetadataCleaner.CleanCopyPath(file));
						}
						else
						{
							// Written next to the file first so that a failure leaves the original intact.
							var temp = file + ".nexus-tmp";
							MetadataCleaner.Clean(file, temp);
							SystemIO.File.Move(temp, file, true);
						}

						ok++;
					}
					catch (Exception ex)
					{
						errors++;
						App.Logger.LogWarning(ex, "Could not remove metadata from '{Path}'", LogPathHelper.RedactPath(file));
						SafetyExtensions.IgnoreExceptions(() => SystemIO.File.Delete(file + ".nexus-tmp"));
					}
				}

				return (ok, errors);
			});

			ToolNotifications.Show(Strings.CleanMetadata.GetLocalizedResource(), Strings.MetadataDone.GetLocalizedFormatResource(done, failed));
			Files.App.Actions.ToolContext.Refresh();
		}

		private static string Describe(MetadataKind kinds)
		{
			if (kinds == MetadataKind.None)
				return Strings.MetadataNone.GetLocalizedResource();

			var names = new List<string>();
			if (kinds.HasFlag(MetadataKind.Gps))
				names.Add(Strings.MetadataGps.GetLocalizedResource());
			if (kinds.HasFlag(MetadataKind.Camera))
				names.Add(Strings.MetadataCamera.GetLocalizedResource());
			if (kinds.HasFlag(MetadataKind.Date))
				names.Add(Strings.MetadataDate.GetLocalizedResource());
			if (kinds.HasFlag(MetadataKind.Author))
				names.Add(Strings.MetadataAuthor.GetLocalizedResource());
			if (kinds.HasFlag(MetadataKind.Comment))
				names.Add(Strings.MetadataComment.GetLocalizedResource());
			if (kinds.HasFlag(MetadataKind.Software))
				names.Add(Strings.MetadataSoftware.GetLocalizedResource());
			if (kinds.HasFlag(MetadataKind.Other))
				names.Add(Strings.MetadataOther.GetLocalizedResource());

			return string.Join(", ", names);
		}
	}
}
