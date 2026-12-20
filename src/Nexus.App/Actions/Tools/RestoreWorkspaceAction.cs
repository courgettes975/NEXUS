// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class RestoreWorkspaceAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.Workspaces.GetLocalizedResource();

		public string Description
			=> Strings.WorkspacesDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.Open;

		// Needs a parameter given by the context menu.
		public bool IsAccessibleGlobally
			=> false;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE737");

		public bool IsExecutable
			=> true;

		public Task ExecuteAsync(object? parameter = null)
			=> parameter is string { Length: > 0 } name ? WorkspaceService.RestoreAsync(name) : Task.CompletedTask;
	}
}
