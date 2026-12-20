// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Tools;
using Nexus.Security.Metadata;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class CleanMetadataAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.CleanMetadata.GetLocalizedResource();

		public string Description
			=> Strings.CleanMetadataDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE8D7");

		public bool IsExecutable
			=> ToolContext.Page.HasSelection && ToolContext.Page.SelectedItems.Any(item => MetadataCleaner.CanClean(item.ItemPath ?? string.Empty));

		public CleanMetadataAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.SelectedItems) or nameof(IContentPageContext.HasSelection) or nameof(IContentPageContext.PageType))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		public Task ExecuteAsync(object? parameter = null)
		{
			var files = ToolContext.SelectedPaths().Where(MetadataCleaner.CanClean).ToList();
			return files.Count == 0 ? Task.CompletedTask : MetadataDialog.ShowAsync(files);
		}
	}
}
