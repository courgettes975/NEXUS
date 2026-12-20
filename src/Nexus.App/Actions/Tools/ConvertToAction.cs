// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class ConvertToAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.ConvertTo.GetLocalizedResource();

		public string Description
			=> Strings.ConvertToDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		// Needs a parameter given by the context menu.
		public bool IsAccessibleGlobally
			=> false;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE8AB");

		public bool IsExecutable
			=> ToolContext.Page.HasSelection;

		public ConvertToAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.SelectedItems) or nameof(IContentPageContext.HasSelection) or nameof(IContentPageContext.PageType))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		public Task ExecuteAsync(object? parameter = null)
			=> parameter is string { Length: > 0 } target ? ConvertService.ConvertSelectionAsync(ToolContext.SelectedPaths(), target) : Task.CompletedTask;
	}
}
