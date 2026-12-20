// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class SortDownloadsAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.SortDownloads.GetLocalizedResource();

		public string Description
			=> Strings.SortDownloadsDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE8CB");

		public bool IsExecutable
			=> true;

		public Task ExecuteAsync(object? parameter = null)
		{
			DownloadsSorterWindow.Show(ToolContext.TargetFolder() is { } folder && ToolContext.InRealFolder ? folder : Constants.UserEnvironmentPaths.DownloadsPath);
			return Task.CompletedTask;
		}
	}
}
