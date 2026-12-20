// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Tools;
using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class SaveWorkspaceAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.SaveWorkspace.GetLocalizedResource();

		public string Description
			=> Strings.SaveWorkspaceDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.Open;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE74E");

		public bool IsExecutable
			=> true;

		public async Task ExecuteAsync(object? parameter = null)
		{
			var name = await ToolUi.PromptAsync(ToolUi.MainRoot, Strings.SaveWorkspace.GetLocalizedResource(), Strings.WorkspaceName.GetLocalizedResource(), Strings.Save.GetLocalizedResource());
			if (name is not null)
				WorkspaceService.Store.Save(name, WorkspaceService.CurrentTabs(), DateTimeOffset.Now);
		}
	}
}
