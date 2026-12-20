// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class ShowOwnershipAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.ShowOwnership.GetLocalizedResource();

		public string Description
			=> Strings.ShowOwnershipDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE72E");

		public bool IsExecutable
			=> ToolContext.Page.HasSelection && ToolContext.Page.SelectedItems.Count == 1;

		public ShowOwnershipAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.SelectedItems) or nameof(IContentPageContext.HasSelection) or nameof(IContentPageContext.PageType))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		public Task ExecuteAsync(object? parameter = null)
			=> ToolContext.SelectedPaths() is [var path] ? OwnershipDialog.ShowAsync(path) : Task.CompletedTask;
	}
}
