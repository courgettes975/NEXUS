// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class FixPathIssuesAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.FixPathIssues.GetLocalizedResource();

		public string Description
			=> Strings.FixPathIssuesDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE7BA");

		public bool IsExecutable
			=> ToolContext.InRealFolder;

		public FixPathIssuesAction()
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
				PathIssuesWindow.Show(folder);

			return Task.CompletedTask;
		}
	}
}
