// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Tools;
using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class ExtractTextOcrAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.ExtractTextOcr.GetLocalizedResource();

		public string Description
			=> Strings.ExtractTextOcrDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE8C1");

		public bool IsExecutable
			=> ToolContext.Page.HasSelection && ToolContext.Page.SelectedItems.Count == 1 && OcrService.CanRead(ToolContext.Page.SelectedItems[0].ItemPath ?? string.Empty);

		public ExtractTextOcrAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.SelectedItems) or nameof(IContentPageContext.HasSelection) or nameof(IContentPageContext.PageType))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		public Task ExecuteAsync(object? parameter = null)
			=> ToolContext.SelectedPaths() is [var file] ? OcrWindow.ReadAsync(file) : Task.CompletedTask;
	}
}
