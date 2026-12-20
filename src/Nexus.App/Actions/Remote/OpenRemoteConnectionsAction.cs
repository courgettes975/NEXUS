// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Remote;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class OpenRemoteConnectionsAction : IAction
	{
		public string Label
			=> Strings.RemoteConnections.GetLocalizedResource();

		public string Description
			=> Strings.OpenRemoteConnectionsDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.Open;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE753");

		public Task ExecuteAsync(object? parameter = null)
		{
			RemoteConnectionsWindow.Show();
			return Task.CompletedTask;
		}
	}
}
