// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class OpenWorkspacesAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.ManageWorkspaces.GetLocalizedResource();

		public string Description
			=> Strings.WorkspacesDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.Open;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE737");

		public bool IsExecutable
			=> true;

		public Task ExecuteAsync(object? parameter = null)
		{
			WorkspacesWindow.Show();
			return Task.CompletedTask;
		}
	}
}
