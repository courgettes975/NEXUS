// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class VerifyIntegrityAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.VerifyIntegrity.GetLocalizedResource();

		public string Description
			=> Strings.VerifyIntegrityDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE9D5");

		public bool IsExecutable
			=> ToolContext.InRealFolder;

		public VerifyIntegrityAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.SelectedItems) or nameof(IContentPageContext.PageType) or nameof(IContentPageContext.ShellPage))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		public Task ExecuteAsync(object? parameter = null)
		{
			if (ToolContext.TargetFolder() is { } folder)
				IntegrityWindow.Show(folder);

			return Task.CompletedTask;
		}
	}
}
