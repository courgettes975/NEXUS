// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class CreateShareLinkAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.CreateShareLink.GetLocalizedResource();

		public string Description
			=> Strings.CreateShareLinkDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE71B");

		public bool IsExecutable
			=> ToolContext.Page.HasSelection && ToolContext.Page.SelectedItems.Count == 1 && !ToolContext.Page.SelectedItems[0].IsFolder;

		public CreateShareLinkAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.SelectedItems) or nameof(IContentPageContext.HasSelection) or nameof(IContentPageContext.PageType))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		public Task ExecuteAsync(object? parameter = null)
			=> ToolContext.SelectedPaths() is [var file] && SystemIO.File.Exists(file) ? ShareLinksWindow.CreateAsync(file) : Task.CompletedTask;
	}
}
