// Copyright (c) NEXUS
// Licensed under the MIT License.

using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class WatchFolderAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.WatchFolder.GetLocalizedResource();

		public string Description
			=> Strings.WatchFolderDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE7B3");

		public bool IsExecutable
			=> true;

		public Task ExecuteAsync(object? parameter = null)
		{
			FolderWatchWindow.Show(ToolContext.InRealFolder ? ToolContext.TargetFolder() : null);
			return Task.CompletedTask;
		}
	}
}
