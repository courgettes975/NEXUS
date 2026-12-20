// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Nexus.Sync.Paths;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class NewDatedFolderAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.NewDatedFolder.GetLocalizedResource();

		public string Description
			=> Strings.NewDatedFolderDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.Create;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE8F4");

		public bool IsExecutable
			=> ToolContext.Page.PageType is ContentPageTypes.Folder or ContentPageTypes.CloudDrive;

		public NewDatedFolderAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.PageType))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		public Task ExecuteAsync(object? parameter = null)
		{
			if (ToolContext.CurrentFolder() is not { } folder)
				return Task.CompletedTask;

			try
			{
				SystemIO.Directory.CreateDirectory(PathNames.DatedFolderPath(folder, DateTime.Today));
				ToolContext.Refresh();
			}
			catch (Exception ex)
			{
				App.Logger.LogWarning(ex, "Could not create a dated folder");
			}

			return Task.CompletedTask;
		}
	}
}
