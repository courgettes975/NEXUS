// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class ShowFolderSizeAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.ShowFolderSize.GetLocalizedResource();

		public string Description
			=> Strings.ShowFolderSizeDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uEDA2");

		public bool IsExecutable
			=> ToolContext.InRealFolder;

		public ShowFolderSizeAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.SelectedItems) or nameof(IContentPageContext.PageType) or nameof(IContentPageContext.ShellPage))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		public Task ExecuteAsync(object? parameter = null)
		{
			var paths = ToolContext.SelectedPaths().Where(SystemIO.Directory.Exists).ToList();
			if (paths.Count == 0 && ToolContext.CurrentFolder() is { } folder)
				paths.Add(folder);

			return paths.Count == 0 ? Task.CompletedTask : FolderSizeDialog.ShowAsync(paths);
		}
	}
}
